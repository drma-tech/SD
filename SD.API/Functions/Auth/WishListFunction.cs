using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;

namespace SD.API.Functions.Auth;

internal class WishListFunction(WishListService wishListService)
{
    [Function("WishListGet")]
    public async Task<HttpResponseData?> WishListGet(
        [HttpTrigger(AuthorizationLevel.Anonymous, Method.Get, Route = "wishlist/get")] HttpRequestData req, CancellationToken cancellationToken)
    {
        var userId = await req.GetUserIdAsync();

        var doc = await wishListService.Get(userId, cancellationToken);

        return await req.CreateResponse(doc, TtlCache.OneHour, CacheMode.Private, cancellationToken);
    }

    [Function("WishListAdd")]
    public async Task<WishList?> WishListAdd(
        [HttpTrigger(AuthorizationLevel.Anonymous, Method.Post, Route = "wishlist/add/{type}")] HttpRequestData req, string type, CancellationToken cancellationToken)
    {
        var userId = await req.GetUserIdAsync();
        var newItem = await req.GetBody<WishListItem>(cancellationToken);

        return await wishListService.AddItem(userId, type, newItem, cancellationToken);
    }
}