using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using SD.Common.Core.Types;
using SD.Common.Models.Auth;

namespace SD.API.Functions.Auth;

internal class PrincipalFunction(CosmosMainRepository repo, IHttpClientFactory factory, LoginService loginService, EventService eventService)
{
    [Function("PrincipalGet")]
    public async Task<HttpResponseData?> PrincipalGet(
        [HttpTrigger(AuthorizationLevel.Anonymous, Method.Get, Route = "principal/get")] HttpRequestData req, CancellationToken cancellationToken)
    {
        var userId = await req.GetUserIdAsync();

        var model = await repo.ReadItemAsync<AuthPrincipal>(new MainIdentity(MainType.Principal, userId), cancellationToken);

        return await req.CreateResponse(model, TtlCache.OneHour, CacheMode.Private, cancellationToken);
    }

    [Function("PrincipalAdd")]
    public async Task<AuthPrincipal?> PrincipalAdd(
        [HttpTrigger(AuthorizationLevel.Anonymous, Method.Post, Route = "principal/add")] HttpRequestData req, CancellationToken cancellationToken)
    {
        //note: its called once per user (first access)

        var userId = await req.GetUserIdAsync();
        var email = await req.GetUserEmailAsync();
        var displayName = await req.GetDisplayNameAsync();
        var body = await req.GetBody<AuthPrincipal>(cancellationToken);

        await req.ValidateUser(body.UserId, cancellationToken);

        var zepto = new ZeptoMailClient(factory, ApiStartup.Configurations.ZeptoMail!.ApiKey!);
        if (email.NotEmpty()) _ = zepto.SendWelcomeTemplate(userId, email, displayName, cancellationToken);

        var principal = new AuthPrincipal(userId);

        principal = await repo.CreateItemAsync(principal);

        var platform = req.GetQueryParameter("platform", required: false);
        var country = req.GetQueryParameter("country", required: false);
        var ip = req.GetUserIP(includePort: false) ?? throw new InvestigationException("Failed to retrieve IP");

        await loginService.AddLogin(userId, platform, country, ip, cancellationToken);
        await eventService.AddEvent(userId, "User Registration", "Terms of use accepted", ip, cancellationToken);

        return principal;
    }
}