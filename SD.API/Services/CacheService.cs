using Microsoft.Extensions.Caching.Distributed;
using SD.API.Core.Scraping;
using SD.Common.Models.Franchise;
using SD.Common.Models.List;
using SD.Common.Models.List.Imdb;
using SD.Common.Models.List.Tmdb;
using SD.Common.Models.News;
using SD.Common.Models.Popular;
using SD.Common.Models.Reviews;
using SD.Common.Models.Trailers;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using SD.API.Repository;

namespace SD.API.Services
{
    internal partial class CacheService(IDistributedCache cache, ICacheRepository cacheRepo, IHttpClientFactory factory)
    {
        [GeneratedRegex("^(?:10[1-9]|1[1-9]\\d|[2-9]\\d{2,})K\\b|^\\d+(?:\\.\\d+)?M\\b", RegexOptions.Compiled, 1000)]
        private static partial Regex IsPopular();

        private static TtlCache CalculateTtl(DateTime releaseDate)
        {
            if (releaseDate > DateTime.Now.AddDays(-7)) // 1 week launch or future releases
            {
                return TtlCache.HalfWeek;
            }

            if (releaseDate > DateTime.Now.AddDays(-30)) // less than 1 month launch
            {
                return TtlCache.TwoWeeks;
            }

            if (releaseDate > DateTime.Now.AddDays(-60)) // less than 2 months launch
            {
                return TtlCache.OneMonth;
            }

            return TtlCache.SixMonths; // older then one month
        }

        private async Task SaveCache<TData>(CacheDocumentData<TData>? doc, string cacheKey, TtlCache ttl, CancellationToken cancellationToken) where TData : class, new()
        {
            if (doc != null)
            {
                var bytes = JsonSerializer.SerializeToUtf8Bytes(doc);
                await cache.SetAsync(cacheKey, bytes, new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds((int)ttl) }, cancellationToken);
            }
        }

        private async Task TrySaveCertifiedSd(CacheDocumentData<Ratings>? doc, DateTime releaseDate, int listId, string? tmdbId, MediaType type, IHttpClientFactory factory, CancellationToken cancellationToken)
        {
            if (tmdbId.Empty()) return;

            if (doc?.Data != null && releaseDate < DateTime.Now.AddDays(-15)) // at least 2 weeks launch
            {
                var rating = doc.Data;

                var imdbOk = GetRating(rating.imdb, out var imdb);
                var tmdbOk = GetRating(rating.tmdb, out var tmdb);
                var metaOk = GetRating(rating.metacritic, out var meta);
                var tracOk = GetRating(rating.trakt, out var trac);
                var rotoOk = GetRating(rating.rottenTomatoes, out var roto);
                var fiafOk = GetRating(rating.filmAffinity, out var fiaf);
                var lettOk = GetRating(rating.letterboxd, out var lett);

                var count = 0;
                var value = 7.95f;

                if (imdbOk && imdb >= value) count++;
                if (tmdbOk && tmdb >= value) count++;
                if (metaOk && meta >= value) count++;
                if (tracOk && trac >= value && trac <= 10) count++; //new scale 0-10
                if (rotoOk && roto >= value && roto <= 10) count++; //new scale 0-10
                if (fiafOk && fiaf >= value) count++;
                if (lettOk && lett >= value) count++; //scale changed to 0-10

                if (count >= 4) //if there is at least 4 green ratings
                {
                    await CommitCertifiedSd(listId, tmdbId, type, factory, cancellationToken);
                }
            }
        }

        private static bool GetRating(string? rating, out float result)
        {
            return float.TryParse(rating?.Replace(",", ".", StringComparison.OrdinalIgnoreCase), NumberStyles.Any, CultureInfo.InvariantCulture, out result);
        }

        private async Task CommitCertifiedSd(int listId, string tmdbId, MediaType type, IHttpClientFactory factory, CancellationToken cancellationToken)
        {
            var tmdbWriteToken = ApiStartup.Configurations.TMDB?.WriteToken;
            var client = factory.CreateClient("tmdb");
            try
            {
                await client.AddTmdbListItem(listId, int.Parse(tmdbId, CultureInfo.InvariantCulture), type, tmdbWriteToken, cancellationToken);

                if (type == MediaType.movie)
                {
                    var cacheKey = "franchise";

                    var parameter = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                        {
                            { "api_key", TmdbOptions.ApiKey },
                            { "language", "en-US" },
                            { "page", "1" },
                        };

                    var dataCache = await cacheRepo.ReadItemAsync<FranchiseCache>(new CacheIdentity(cacheKey), cancellationToken);
                    var data = dataCache?.Data ?? throw new NotificationException("Failed to retrieve franchise data.");

                    await PopulateFranchiseItem(client, tmdbId, data, parameter, cancellationToken);

                    data.FranchiseItems = data.FranchiseItems.OrderByDescending(x => x.LastReleaseDate).ToHashSet();

                    await cacheRepo.UpsertItemAsync(new FranchiseCache("franchise", data));
                }
            }
            catch (Exception)
            {
                //if the item is already in the list
            }
        }

        private static async Task PopulateFranchiseItem(HttpClient client, string? tmdbId, FranchiseData? data, IDictionary<string, string> parameter, CancellationToken cancellationToken)
        {
            if (data == null) return;
            if (tmdbId.Empty()) return;

            var movieUrl = $"{TmdbOptions.BaseUri3}movie/{tmdbId.ConfigureParameters(parameter)}";
            var movie = await client.GetJsonFromApi<MovieDetail>(movieUrl, cancellationToken);

            if (movie?.belongs_to_collection != null)
            {
                var collectionUrl = $"{TmdbOptions.BaseUri3}collection/{movie?.belongs_to_collection.id.ToString(CultureInfo.InvariantCulture).ConfigureParameters(parameter)}";
                var collection = await client.GetJsonFromApi<TmdbSeasonFranchise>(collectionUrl, cancellationToken) ?? throw new NotificationException("Failed to retrieve collection data");

                data.FranchiseItems.Add(new FranchiseItem
                {
                    Id = collection.id.ToString(CultureInfo.InvariantCulture),
                    Name = collection.name,
                    Poster = collection.poster_path.Empty() ? null : $"{TmdbOptions.SmallPosterPath}{collection.poster_path}",
                    LastReleaseDate = collection.parts.Max(x => x.release_date.GetDate()),
                });
            }
        }

        public async Task<NewsCache?> GetNewsCache(string? mode, string? category, CancellationToken cancellationToken)
        {
            var cacheKey = $"news_{mode}_{category}";

            return await KeyedAsyncLock.GetOrCreateAsync(
                cacheKey,
                async cancellationToken => await cache.Get<NewsCache>(cacheKey, cancellationToken),
                async cancellationToken => await cacheRepo.ReadItemAsync<NewsCache>(new CacheIdentity(cacheKey), cancellationToken),
                async cancellationToken =>
                {
                    var client = factory.CreateClient("rapidapi");
                    var obj = await client.GetNewsByImdb8<NewsJson>(category, cancellationToken);

                    var compactModels = new NewsModel();

                    var nodes = obj?.data?.news?.edges?.Select(s => s.node) ?? [];

                    foreach (var item in nodes.Take(string.Equals(mode, "compact", StringComparison.OrdinalIgnoreCase) ? 10 : 30) ?? [])
                    {
                        if (item == null) continue;
                        compactModels.Items.Add(new NewsModelItem(item.id,
                            item.articleTitle?.plainText,
                            item.image?.url?.Replace("@._V1_.jpg", "@._V1_UY500_.jpg", StringComparison.OrdinalIgnoreCase), //force height to 500px
                            item.externalUrl,
                            item.date));
                    }

                    return await cacheRepo.CreateItemAsync(new NewsCache(cacheKey, compactModels));
                },
                async (value, cancellationToken) => await SaveCache(value, cacheKey, TtlCache.HalfDay, cancellationToken),
                cancellationToken);
        }

        public async Task<YoutubeCache?> GetTrailersCache(string? mode, CancellationToken cancellationToken)
        {
            var cacheKey = $"trailers_{mode}";

            return await KeyedAsyncLock.GetOrCreateAsync(
                cacheKey,
                async cancellationToken => await cache.Get<YoutubeCache>(cacheKey, cancellationToken),
                async cancellationToken => await cacheRepo.ReadItemAsync<YoutubeCache>(new CacheIdentity(cacheKey), cancellationToken),
                async cancellationToken =>
                {
                    var client = factory.CreateClient("rapidapi");
                    var obj = await client.GetTrailersByYoutubeSearch<Youtube>(cancellationToken);

                    var compactModels = new TrailerModel();

                    foreach (var item in obj?.contents?.Take(string.Equals(mode, "compact", StringComparison.OrdinalIgnoreCase) ? 18 : 100).Select(s => s.video) ?? [])
                    {
                        if (item == null) continue;
                        compactModels.Items.Add(new TrailerModelItem(item.videoId, item.title,
                            item.thumbnails.ElementAtIndex(0)?.url, item.publishedTimeText, item.publishedTimeText.ParseRelativeDate(), IsPopular().IsMatch(item.viewCountText ?? "")));
                    }

                    return await cacheRepo.CreateItemAsync(new YoutubeCache(cacheKey, compactModels));
                },
                async (value, cancellationToken) => await SaveCache(value, cacheKey, TtlCache.SixHours, cancellationToken),
                cancellationToken);
        }

        public async Task<MostPopularDataCache?> GetPopularCache(string? type, string? mode, CancellationToken cancellationToken)
        {
            var cacheKey = $"popular-{type}-{mode}";

            return await KeyedAsyncLock.GetOrCreateAsync(
                cacheKey,
                async cancellationToken => await cache.Get<MostPopularDataCache>(cacheKey, cancellationToken),
                async cancellationToken => await cacheRepo.ReadItemAsync<MostPopularDataCache>(new CacheIdentity(cacheKey), cancellationToken),
                async cancellationToken =>
                {
                    var client = factory.CreateClient("rapidapi");
                    var obj = await client.GetMostPopular<List<PopularScraping>>($"most-popular-{type}", cancellationToken);

                    var compactModels = new MostPopularData();

                    foreach (var item in obj?.Take(string.Equals(mode, "compact", StringComparison.OrdinalIgnoreCase) ? 20 : 50) ?? [])
                    {
                        if (item == null) continue;

                        var image = item.thumbnails != null && item.thumbnails.Length > 1 ? item.thumbnails[1].url : null;

                        compactModels.Items.Add(new MostPopularDataDetail
                        {
                            Id = item.id,
                            Title = item.primaryTitle,
                            Image = image?.Replace("@._V1_QL75_UX280_CR0,0,280,414_.jpg", "@._V1_QL75_UX130_.jpg", StringComparison.OrdinalIgnoreCase),
                            Year = item.startYear?.ToString(CultureInfo.InvariantCulture),
                            IMDbRating = item.averageRating?.ToString("0.0", CultureInfo.InvariantCulture),
                        });
                    }

                    return await cacheRepo.CreateItemAsync(new MostPopularDataCache(cacheKey, compactModels));
                },
                async (value, cancellationToken) => await SaveCache(value, cacheKey, TtlCache.TwoDays, cancellationToken),
                cancellationToken);
        }

        public async Task<RatingsCache?> GetRatingsCache(string? id, string? tmdbId, string? tmdbRating, DateTime releaseDate, MediaType typeEnum, CancellationToken cancellationToken)
        {
            var cacheKey = $"rating_{(id.NotEmpty() ? id : tmdbId)}";
            var ttl = TtlCache.OneDay;

            return await KeyedAsyncLock.GetOrCreateAsync(
                cacheKey,
                async cancellationToken => await cache.Get<RatingsCache>(cacheKey, cancellationToken),
                async cancellationToken => await cacheRepo.ReadItemAsync<RatingsCache>(new CacheIdentity(cacheKey), cancellationToken),
                async cancellationToken =>
                {
                    var ratings = new Ratings()
                    {
                        imdbId = id,
                        tmdbId = tmdbId,
                        type = typeEnum,
                        tmdb = tmdbRating,
                    };

                    await cache.ExecuteWithCooldownAsync("filmshow", () => factory.ProcessApiFilmShowRatings(ratings, cancellationToken), cancellationToken);

                    //https://rapidapi.com/jpbermoy/api/movie-database-api1 rotten tomatoes

                    await cache.ExecuteWithCooldownAsync("moviesratings2", () => factory.ProcessApiMoviesRatings2(ratings, cancellationToken), cancellationToken);

                    ttl = CalculateTtl(releaseDate);

                    var doc = await cacheRepo.CreateItemAsync(new RatingsCache(id.NotEmpty() ? id : tmdbId, ratings, ttl));

                    await TrySaveCertifiedSd(doc, releaseDate, typeEnum == MediaType.movie ? 8498673 : 8498675, tmdbId, typeEnum, factory, cancellationToken);

                    return doc;
                },
                async (value, cancellationToken) => await SaveCache(value, cacheKey, ttl, cancellationToken),
                cancellationToken);
        }

        public async Task<MetaCriticCache?> GetReviewsCache(string? id, DateTime releaseDate, CancellationToken cancellationToken)
        {
            var cacheKey = $"review_{id}";
            var ttl = TtlCache.OneWeek;

            return await KeyedAsyncLock.GetOrCreateAsync(
                cacheKey,
                async cancellationToken => await cache.Get<MetaCriticCache>(cacheKey, cancellationToken),
                async cancellationToken => await cacheRepo.ReadItemAsync<MetaCriticCache>(new CacheIdentity(cacheKey), cancellationToken),
                async cancellationToken =>
                {
                    var client = factory.CreateClient("rapidapi");
                    var obj = await client.GetReviewsByImdb8<RootMetacritic>(id, cancellationToken);
                    if (obj == null) return null;

                    var newModel = new ReviewModel();

                    foreach (var node in obj.data?.title?.metacritic?.reviews?.edges.Select(s => s.node) ?? [])
                    {
                        newModel.Items.Add(new ReviewModelItem(node?.site, node?.url, node?.reviewer, node?.score, node?.quote?.value));
                    }

                    ttl = CalculateTtl(releaseDate);

                    return await cacheRepo.CreateItemAsync(new MetaCriticCache($"review_{id}", newModel, ttl));
                },
                async (value, cancellationToken) => await SaveCache(value, cacheKey, ttl, cancellationToken),
                cancellationToken);
        }

        public async Task<FranchiseCache?> GetFranchiseCache(CancellationToken cancellationToken)
        {
            var cacheKey = "franchise";

            var doc = await cache.Get<FranchiseCache>(cacheKey, cancellationToken);

            if (doc == null)
            {
                doc = await cacheRepo.ReadItemAsync<FranchiseCache>(new CacheIdentity(cacheKey), cancellationToken);

                await SaveCache(doc, cacheKey, TtlCache.OneWeek, cancellationToken);
            }

            return doc;
        }
    }
}