using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using SD.Common.Core.Types;

namespace SD.API.Functions.Auth;

public class WatchingListFunction(CosmosMainRepository repo)
{
    [Function("WatchingListGet")]
    public async Task<HttpResponseData?> WatchingListGet(
        [HttpTrigger(AuthorizationLevel.Anonymous, Method.Get, Route = "watchinglist/get")] HttpRequestData req, CancellationToken cancellationToken)
    {
        var userId = await req.GetUserIdAsync();

        var doc = await repo.ReadItemAsync<WatchingList>(new MainIdentity(MainType.WatchingList, userId), cancellationToken);

        return await req.CreateResponse(doc, TtlCache.OneHour, CacheMode.Private, cancellationToken);
    }

    [Function("WatchingListAdd")]
    public async Task<WatchingList?> WatchingListAdd(
        [HttpTrigger(AuthorizationLevel.Anonymous, Method.Post, Route = "watchinglist/add/{MediaType}")] HttpRequestData req,
        string mediaType, CancellationToken cancellationToken)
    {
        var userId = await req.GetUserIdAsync();

        var obj = await repo.ReadItemAsync<WatchingList>(new MainIdentity(MainType.WatchingList, userId), cancellationToken);
        var newItem = await req.GetBody<WatchingListItem>(cancellationToken);

        obj ??= new WatchingList(userId);

        obj.AddItem(mediaType.ParseToEnum<MediaType>(), newItem);

        return await repo.UpsertItemAsync(obj);
    }
}