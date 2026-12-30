using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using SD.Common.Core.Requests;

namespace SD.API.Functions.Auth;

internal class BaseFunction(LoginService loginService, EventService eventService, UserService userService, WatchingService watchingService, WishListService wishListService, MyProvidersService myProvidersService)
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

            var obj = await wishListService.RemoveItem(userId, request, cancellationToken);

            return await req.CreateResponse(obj, TtlCache.OneHour, CacheMode.Private, cancellationToken);
        }
        else if (doc == "watchinglist")
        {
            var request = await req.GetRequest<RemoveRequest>(cancellationToken);

            var obj = await watchingService.RemoveItem(userId, request, cancellationToken);

            return await req.CreateResponse(obj, TtlCache.OneHour, CacheMode.Private, cancellationToken);
        }
        else if (doc == "my-providers")
        {
            var request = await req.GetRequest<RemoveRequest>(cancellationToken);

            var obj = await myProvidersService.RemoveItem(userId, request, cancellationToken);

            return await req.CreateResponse(obj, TtlCache.OneHour, CacheMode.Private, cancellationToken);
        }

        return null;
    }
}