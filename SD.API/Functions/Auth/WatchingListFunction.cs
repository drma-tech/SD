using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;

namespace SD.API.Functions.Auth;

internal class WatchingListFunction(WatchingService watchingService)
{
    [Function("WatchingListGet")]
    public async Task<HttpResponseData?> WatchingListGet(
        [HttpTrigger(AuthorizationLevel.Anonymous, Method.Get, Route = "watchinglist/get")] HttpRequestData req, CancellationToken cancellationToken)
    {
        var userId = await req.GetUserIdAsync();

        var doc = await watchingService.Get(userId, cancellationToken);

        return await req.CreateResponse(doc, TtlCache.OneHour, CacheMode.Private, cancellationToken);
    }

    [Function("WatchingListAdd")]
    public async Task<WatchingList?> WatchingListAdd(
        [HttpTrigger(AuthorizationLevel.Anonymous, Method.Post, Route = "watchinglist/add/{MediaType}")] HttpRequestData req, string mediaType, CancellationToken cancellationToken)
    {
        var userId = await req.GetUserIdAsync();
        var newItem = await req.GetBody<WatchingListItem>(cancellationToken);

        return await watchingService.AddItem(userId, mediaType, newItem, cancellationToken);
    }
}