using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using SD.Common.Core.Requests;
using SD.Common.Core.Types;

namespace SD.API.Functions.Auth;

internal class BaseFunction(CosmosMainRepository repo, LoginService loginService, EventService eventService, UserService userService)
{
    [Function("DocRemove")]
    public async Task<HttpResponseData?> DocRemove(
         [HttpTrigger(AuthorizationLevel.Anonymous, Method.Post, Route = "base/remove/{doc}")] HttpRequestData req, string doc, CancellationToken cancellationToken)
    {
        var userId = await req.GetUserIdAsync();

        if (doc == "principal")
        {
            await userService.DeleteUser(userId, deleteClerk: true, cancellationToken);
            await eventService.DeleteEvents(userId);
            await loginService.DeleteLogins(userId);
        }
        else if (doc == "clerk")
        {
            await userService.DeleteClerkUser(userId);
        }
        else if (doc == "wishlist")
        {
            var request = await req.GetRequest<RemoveRequest>(cancellationToken);
            var obj = await repo.ReadItemAsync<WishList>(new MainIdentity(MainType.WishList, userId), cancellationToken);

            obj ??= new WishList(userId);

            obj.RemoveItem(request.Param1.ParseToEnum<MediaType>(), request.Param2);

            obj = await repo.UpsertItemAsync(obj);

            return await req.CreateResponse(obj, TtlCache.OneHour, CacheMode.Private, cancellationToken);
        }
        else if (doc == "watchinglist")
        {
            var request = await req.GetRequest<RemoveRequest>(cancellationToken);
            var obj = await repo.ReadItemAsync<WatchingList>(new MainIdentity(MainType.WatchingList, userId), cancellationToken);

            obj ??= new WatchingList(userId);

            obj.RemoveItem(request.Param1.ParseToEnum<MediaType>(), request.Param2, string.Equals(request.Param3, "null", StringComparison.OrdinalIgnoreCase) ? null : request.Param3);

            obj = await repo.UpsertItemAsync(obj);

            return await req.CreateResponse(obj, TtlCache.OneHour, CacheMode.Private, cancellationToken);
        }
        else if (doc == "my-providers")
        {
            var request = await req.GetRequest<RemoveRequest>(cancellationToken);
            var obj = await repo.ReadItemAsync<MyProviders>(new MainIdentity(MainType.MyProvider, userId), cancellationToken);

            obj ??= new MyProviders(userId);

            obj.RemoveItem(request.Param1);

            obj = await repo.UpsertItemAsync(obj);

            return await req.CreateResponse(obj, TtlCache.OneHour, CacheMode.Private, cancellationToken);
        }

        return null;
    }
}
