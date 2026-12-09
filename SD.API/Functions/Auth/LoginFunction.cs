using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using SD.Common.Core.Types;
using SD.Common.Models.Auth;

namespace SD.API.Functions.Auth;

public class LoginFunction(CosmosColdRepository repo)
{
    [Function("LoginGet")]
    public async Task<AuthLogin?> LoginGet(
        [HttpTrigger(AuthorizationLevel.Anonymous, Method.Get, Route = "login/get")] HttpRequestData req, CancellationToken cancellationToken)
    {
        var userId = await req.GetUserIdAsync();

        return await repo.ReadItemAsync<AuthLogin>(new ColdIdentity(ColdType.Login, userId), cancellationToken);
    }

    [Function("LoginAdd")]
    public async Task LoginAdd(
        [HttpTrigger(AuthorizationLevel.Anonymous, Method.Post, Route = "login/add")] HttpRequestData req, CancellationToken cancellationToken)
    {
        var platform = req.GetQueryParameter("platform", required: false) ?? "error";
        var country = req.GetQueryParameter("country", required: false) ?? "error";
        var ip = req.GetUserIP(includePort: true);
        var userId = await req.GetUserIdAsync();

        await LoginService.AddLogin(repo, userId, platform, country, ip, cancellationToken);
    }
}