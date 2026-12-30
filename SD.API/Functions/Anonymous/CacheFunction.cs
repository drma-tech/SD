using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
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

namespace SD.API.Functions.Anonymous;

internal class CacheFunction(CacheService cacheService)
{
    [Function("CacheNews")]
    public async Task<HttpResponseData?> CacheNews([HttpTrigger(AuthorizationLevel.Anonymous, Method.Get, Route = "public/cache/news")]
        HttpRequestData req, CancellationToken cancellationToken)
    {
        var mode = req.GetQueryParameter("mode", allowedValues: ["compact", "full"]);
        var category = req.GetQueryParameter("category", allowedValues: ["movie", "tv"]);

        var doc = await cacheService.GetNewsCache(mode, category, cancellationToken);

        return await req.CreateResponse(doc, TtlCache.HalfDay, CacheMode.Public, cancellationToken);
    }

    [Function("CacheTrailers")]
    public async Task<HttpResponseData?> CacheTrailers(
        [HttpTrigger(AuthorizationLevel.Anonymous, Method.Get, Route = "public/cache/trailers")] HttpRequestData req, CancellationToken cancellationToken)
    {
        var mode = req.GetQueryParameter("mode", allowedValues: ["compact", "full"]);

        var doc = await cacheService.GetTrailersCache(mode, cancellationToken);

        return await req.CreateResponse(doc, TtlCache.SixHours, CacheMode.Public, cancellationToken);
    }

    [Function("ImdbPopular")]
    public async Task<HttpResponseData?> ImdbPopular(
        [HttpTrigger(AuthorizationLevel.Anonymous, Method.Get, Route = "public/cache/imdb-popular")] HttpRequestData req, CancellationToken cancellationToken)
    {
        var type = req.GetQueryParameter("type", allowedValues: ["movies", "tv"]);
        var mode = req.GetQueryParameter("mode", allowedValues: ["compact", "full"]);

        var doc = await cacheService.GetPopularCache(type, mode, cancellationToken);

        return await req.CreateResponse(doc, TtlCache.TwoDays, CacheMode.Public, cancellationToken);
    }

    [Function("CacheRatings")]
    public async Task<HttpResponseData?> CacheRatings(
        [HttpTrigger(AuthorizationLevel.Anonymous, Method.Get, Route = "public/cache/ratings")] HttpRequestData req, CancellationToken cancellationToken)
    {
        var type = req.GetQueryParameter("type", allowedValues: ["movie", "tv"]);
        var typeEnum = EnumHelper.ParseToEnum<MediaType>(type);

        var id = req.GetQueryParameter("id", pattern: @"^tt\d+$", required: false);
        var tmdbId = req.GetQueryParameter("tmdb_id", positiveInteger: true, required: typeEnum == MediaType.tv);
        var tmdbRating = req.GetQueryParameter("tmdb_rating", required: false);
        if (typeEnum == MediaType.movie && id.Empty() && tmdbId.Empty()) throw new NotificationException("Missing required query parameters. Provide either 'id' (IMDb ID) or 'tmdb_id'.");

        _ = DateTime.TryParseExact(req.GetQueryParameter("release_date", required: false), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var releaseDate);

        if (releaseDate > DateTime.Now.AddDays(-7)) return null; //don't get ratings for new releases (first week of launch)

        var doc = await cacheService.GetRatingsCache(id, tmdbId, tmdbRating, releaseDate, typeEnum, cancellationToken);

        return await req.CreateResponse(doc, TtlCache.OneDay, CacheMode.Public, cancellationToken);
    }

    [Function("CacheMovieReviews")]
    public async Task<HttpResponseData?> CacheMovieReviews(
        [HttpTrigger(AuthorizationLevel.Anonymous, Method.Get, Route = "public/cache/reviews")] HttpRequestData req, CancellationToken cancellationToken)
    {
        var id = req.GetQueryParameter("id", pattern: @"^tt\d+$");

        _ = DateTime.TryParseExact(req.GetQueryParameter("release_date", required: false), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var releaseDate);

        if (releaseDate > DateTime.Now.AddDays(-14)) return null; //don't get reviews for new releases (first two weeks of launch)

        var doc = await cacheService.GetReviewsCache(id, releaseDate, cancellationToken);

        return await req.CreateResponse(doc, TtlCache.OneWeek, CacheMode.Public, cancellationToken);
    }

    [Function("CacheFranchise")]
    public async Task<HttpResponseData?> CacheFranchise(
        [HttpTrigger(AuthorizationLevel.Anonymous, Method.Get, Route = "public/cache/franchise")] HttpRequestData req, CancellationToken cancellationToken)
    {
        var doc = await cacheService.GetFranchiseCache(cancellationToken);

        return await req.CreateResponse(doc, TtlCache.OneWeek, CacheMode.Public, cancellationToken);
    }
}