using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.DependencyInjection;
using SD.API.Core;
using SD.API.Tests.Fakes;
using SD.Common.Models.Franchise;
using SD.Common.Models.List;
using SD.Common.Models.List.Imdb;
using SD.Common.Models.News;
using SD.Common.Models.Reviews;
using SD.Common.Models.Trailers;
using System.Net;
using System.Text;
using System.Text.Json;

namespace SD.API.Tests.Services;

[TestFixture]
public class CacheServiceTests
{
    private const string NewsKey = "news_compact_movie";

    [SetUp]
    public void SetUp()
    {
        ApiStartup.Configurations = new Configurations();
    }

    [Test]
    public async Task GetNewsCache_CreatesAndPersistsDocument_WhenNoCacheExists()
    {
        var repository = new FakeCacheRepository();
        var cache = CreateDistributedCache();
        var handler = new FakeApiHandler();
        var service = CreateService(cache, repository, handler);

        var result = await service.GetNewsCache("compact", "movie", CancellationToken.None);

        Assert.That(result, Is.Not.Null);
        Assert.That(result!.Id, Is.EqualTo(NewsKey));
        Assert.That(result.Data!.Items, Has.Count.EqualTo(1));
        Assert.That(result.Data.Items.Single().title, Is.EqualTo("Test article"));
        Assert.That(handler.RequestCount, Is.EqualTo(1));

        var persisted = await repository.ReadItemAsync<NewsCache>(new CacheIdentity(NewsKey), CancellationToken.None);
        Assert.That(persisted, Is.Not.Null);
        Assert.That(persisted!.Data!.Items.Single().title, Is.EqualTo("Test article"));
        Assert.That(await cache.GetAsync(NewsKey), Is.Not.Null);
    }

    [Test]
    public async Task GetNewsCache_UsesPersistentDocument_WhenDistributedCacheIsEmpty()
    {
        var repository = new FakeCacheRepository();
        var cache = CreateDistributedCache();
        var handler = new FakeApiHandler();
        var service = CreateService(cache, repository, handler);
        var existing = new NewsCache(NewsKey, new NewsModel
        {
            Items = [new NewsModelItem("news-1", "Persisted article", null, null, DateTime.UtcNow)]
        });

        await repository.UpsertItemAsync(existing);

        var result = await service.GetNewsCache("compact", "movie", CancellationToken.None);

        Assert.That(result, Is.SameAs(existing));
        Assert.That(result!.Data!.Items.Single().title, Is.EqualTo("Persisted article"));
        Assert.That(handler.RequestCount, Is.Zero);
        Assert.That(await cache.GetAsync(NewsKey), Is.Not.Null);
    }

    [Test]
    public async Task GetNewsCache_UsesDistributedCache_WhenEntryAlreadyExists()
    {
        var repository = new FakeCacheRepository();
        var cache = CreateDistributedCache();
        var handler = new FakeApiHandler();
        var service = CreateService(cache, repository, handler);
        var existing = new NewsCache(NewsKey, new NewsModel
        {
            Items = [new NewsModelItem("news-1", "Cached article", null, null, DateTime.UtcNow)]
        });

        await SetCached(cache, NewsKey, existing);

        var result = await service.GetNewsCache("compact", "movie", CancellationToken.None);

        Assert.That(result!.Data!.Items.Single().title, Is.EqualTo("Cached article"));
        Assert.That(handler.RequestCount, Is.Zero);
        Assert.That(await repository.ReadItemAsync<NewsCache>(new CacheIdentity(NewsKey), CancellationToken.None), Is.Null);
    }

    [Test]
    public async Task GetTrailersCache_CreatesAndPersistsDocument_WhenNoCacheExists()
    {
        var repository = new FakeCacheRepository();
        var cache = CreateDistributedCache();
        var handler = new FakeApiHandler();
        var service = CreateService(cache, repository, handler);

        var result = await service.GetTrailersCache("compact", CancellationToken.None);

        Assert.That(result, Is.Not.Null);
        Assert.That(result!.Id, Is.EqualTo("trailers_compact"));
        Assert.That(result.Data!.Items, Has.Count.EqualTo(1));
        Assert.That(result.Data.Items.Single().title, Is.EqualTo("Test trailer"));
        Assert.That(result.Data.Items.Single().id, Is.EqualTo("video-1"));
        Assert.That(handler.RequestCount, Is.EqualTo(1));
        Assert.That(await repository.ReadItemAsync<YoutubeCache>(new CacheIdentity("trailers_compact"), CancellationToken.None), Is.Not.Null);
        Assert.That(await cache.GetAsync("trailers_compact"), Is.Not.Null);
    }

    [Test]
    public async Task GetPopularCache_CreatesAndPersistsDocument_WhenNoCacheExists()
    {
        var repository = new FakeCacheRepository();
        var cache = CreateDistributedCache();
        var handler = new FakeApiHandler();
        var service = CreateService(cache, repository, handler);

        var result = await service.GetPopularCache("movie", "compact", CancellationToken.None);

        Assert.That(result, Is.Not.Null);
        Assert.That(result!.Id, Is.EqualTo("popular-movie-compact"));
        Assert.That(result.Data!.Items, Has.Count.EqualTo(1));
        Assert.That(result.Data.Items.Single().Title, Is.EqualTo("Popular title"));
        Assert.That(result.Data.Items.Single().Id, Is.EqualTo("tt123"));
        Assert.That(handler.RequestCount, Is.EqualTo(1));
        Assert.That(await repository.ReadItemAsync<MostPopularDataCache>(new CacheIdentity("popular-movie-compact"), CancellationToken.None), Is.Not.Null);
        Assert.That(await cache.GetAsync("popular-movie-compact"), Is.Not.Null);
    }

    [Test]
    public async Task GetRatingsCache_CreatesAndPersistsDocument_WhenNoCacheExists()
    {
        var repository = new FakeCacheRepository();
        var cache = CreateDistributedCache();
        var handler = new FakeApiHandler();
        var service = CreateService(cache, repository, handler);
        ApiStartup.Configurations = new Configurations();

        var result = await service.GetRatingsCache(
            "tt123",
            "123",
            "7.5",
            DateTime.UtcNow.AddYears(-1),
            MediaType.movie,
            CancellationToken.None);

        Assert.That(result, Is.Not.Null);
        Assert.That(result!.Id, Is.EqualTo("rating_tt123"));
        Assert.That(result.Data!.imdbId, Is.EqualTo("tt123"));
        Assert.That(result.Data.tmdbId, Is.EqualTo("123"));
        Assert.That(result.Data.tmdb, Is.EqualTo("7.5"));
        Assert.That(handler.RequestCount, Is.EqualTo(2));
        Assert.That(await repository.ReadItemAsync<RatingsCache>(new CacheIdentity("rating_tt123"), CancellationToken.None), Is.Not.Null);
        Assert.That(await cache.GetAsync("rating_tt123"), Is.Not.Null);
    }

    [Test]
    public async Task GetReviewsCache_CreatesAndPersistsDocument_WhenNoCacheExists()
    {
        var repository = new FakeCacheRepository();
        var cache = CreateDistributedCache();
        var handler = new FakeApiHandler();
        var service = CreateService(cache, repository, handler);

        var result = await service.GetReviewsCache("tt123", DateTime.UtcNow.AddYears(-1), CancellationToken.None);

        Assert.That(result, Is.Not.Null);
        Assert.That(result!.Id, Is.EqualTo("review_tt123"));
        Assert.That(result.Data!.Items, Has.Count.EqualTo(1));
        Assert.That(result.Data.Items.Single().reviewer, Is.EqualTo("Test reviewer"));
        Assert.That(result.Data.Items.Single().quote, Is.EqualTo("Test review"));
        Assert.That(handler.RequestCount, Is.EqualTo(1));
        Assert.That(await repository.ReadItemAsync<MetaCriticCache>(new CacheIdentity("review_tt123"), CancellationToken.None), Is.Not.Null);
        Assert.That(await cache.GetAsync("review_tt123"), Is.Not.Null);
    }

    [Test]
    public async Task GetFranchiseCache_LoadsPersistentDocument_AndPopulatesDistributedCache()
    {
        var repository = new FakeCacheRepository();
        var cache = CreateDistributedCache();
        var handler = new FakeApiHandler();
        var service = CreateService(cache, repository, handler);
        var existing = new FranchiseCache("franchise", new FranchiseData
        {
            FranchiseItems = new HashSet<FranchiseItem> { new() { Id = "collection-1", Name = "Test collection" } }
        });

        await repository.UpsertItemAsync(existing);

        var result = await service.GetFranchiseCache(CancellationToken.None);

        Assert.That(result, Is.SameAs(existing));
        Assert.That(result!.Data!.FranchiseItems.Single().Name, Is.EqualTo("Test collection"));
        Assert.That(await cache.GetAsync("franchise"), Is.Not.Null);
        Assert.That(handler.RequestCount, Is.Zero);
    }

    [Test]
    public async Task GetFranchiseCache_UsesDistributedCache_WhenEntryAlreadyExists()
    {
        var repository = new FakeCacheRepository();
        var cache = CreateDistributedCache();
        var handler = new FakeApiHandler();
        var service = CreateService(cache, repository, handler);
        var existing = new FranchiseCache("franchise", new FranchiseData
        {
            FranchiseItems = new HashSet<FranchiseItem> { new() { Id = "collection-1", Name = "Cached collection" } }
        });

        await SetCached(cache, "franchise", existing);

        var result = await service.GetFranchiseCache(CancellationToken.None);

        Assert.That(result!.Data!.FranchiseItems.Single().Name, Is.EqualTo("Cached collection"));
        Assert.That(await repository.ReadItemAsync<FranchiseCache>(new CacheIdentity("franchise"), CancellationToken.None), Is.Null);
        Assert.That(handler.RequestCount, Is.Zero);
    }

    private static IDistributedCache CreateDistributedCache()
    {
        var services = new ServiceCollection();
        services.AddDistributedMemoryCache();

        var provider = services.BuildServiceProvider();
        return provider.GetRequiredService<IDistributedCache>();
    }

    private static CacheService CreateService(IDistributedCache cache, FakeCacheRepository repository, FakeApiHandler handler)
    {
        return new CacheService(cache, repository, new FakeHttpClientFactory(handler));
    }

    private static Task SetCached<T>(IDistributedCache cache, string key, T value)
    {
        return cache.SetAsync(key, JsonSerializer.SerializeToUtf8Bytes(value), new DistributedCacheEntryOptions());
    }

    private sealed class FakeHttpClientFactory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name)
        {
            return new HttpClient(handler, disposeHandler: false);
        }
    }

    private sealed class FakeApiHandler : HttpMessageHandler
    {
        private int _requestCount;

        public int RequestCount => Volatile.Read(ref _requestCount);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _requestCount);

            var uri = request.RequestUri?.ToString() ?? string.Empty;
            var json = uri.Contains("youtube-search-and-download", StringComparison.OrdinalIgnoreCase)
                ? """
                  {
                    "contents": [
                      {
                        "video": {
                          "videoId": "video-1",
                          "title": "Test trailer",
                          "thumbnails": [{ "url": "https://example.com/trailer.jpg" }],
                          "publishedTimeText": "2 days ago",
                          "viewCountText": "1M views"
                        }
                      }
                    ]
                  }
                  """
                : uri.Contains("imdb236", StringComparison.OrdinalIgnoreCase)
                    ? """
                      [
                        {
                          "id": "tt123",
                          "primaryTitle": "Popular title",
                          "startYear": 2024,
                          "averageRating": 8.2,
                          "thumbnails": [
                            { "url": "https://example.com/first.jpg" },
                            { "url": "https://example.com/second.jpg" }
                          ]
                        }
                      ]
                      """
                    : uri.Contains("get-metacritic", StringComparison.OrdinalIgnoreCase)
                        ? """
                          {
                            "data": {
                              "title": {
                                "metacritic": {
                                  "reviews": {
                                    "edges": [
                                      {
                                        "node": {
                                          "site": "Test site",
                                          "url": "https://example.com/review",
                                          "reviewer": "Test reviewer",
                                          "score": 90,
                                          "quote": { "value": "Test review" }
                                        }
                                      }
                                    ]
                                  }
                                }
                              }
                            }
                          }
                          """
                        : uri.Contains("news/v2", StringComparison.OrdinalIgnoreCase)
                            ? """
                              {
                                "data": {
                                  "news": {
                                    "edges": [
                                      {
                                        "node": {
                                          "id": "news-1",
                                          "articleTitle": { "plainText": "Test article" },
                                          "image": { "url": "https://example.com/image@._V1_.jpg" },
                                          "externalUrl": "https://example.com/article",
                                          "date": "2026-12-30T10:00:00Z"
                                        }
                                      }
                                    ]
                                  }
                                }
                              }
                              """
                            : "{}";

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            });
        }
    }
}