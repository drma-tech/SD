using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using SD.Common.Models.Auth;

namespace SD.API.Functions.Auth;

internal class PrincipalFunction(UserService userService)
{
    [Function("PrincipalGet")]
    public async Task<HttpResponseData?> PrincipalGet(
        [HttpTrigger(AuthorizationLevel.Anonymous, Method.Get, Route = "principal/get")] HttpRequestData req, CancellationToken cancellationToken)
    {
        var userId = await req.GetUserIdAsync();

        var doc = await userService.GetPrincipal(userId, cancellationToken);

        return await req.CreateResponse(doc, TtlCache.OneHour, CacheMode.Private, cancellationToken);
    }

    [Function("PrincipalAdd")]
    public async Task<AuthPrincipal?> PrincipalAdd(
        [HttpTrigger(AuthorizationLevel.Anonymous, Method.Post, Route = "principal/add")] HttpRequestData req, CancellationToken cancellationToken)
    {
        //note: its called once per user (first access)

        var userId = await req.GetUserIdAsync();
        var email = await req.GetUserEmailAsync();
        var displayName = await req.GetDisplayNameAsync();
        var platform = req.GetQueryParameter("platform", required: false);
        var country = req.GetQueryParameter("country", required: false);
        var ip = req.GetUserIP(includePort: false);

        return await userService.CreatePrincipal(userId, email, displayName, platform, country, ip, cancellationToken);
    }
}