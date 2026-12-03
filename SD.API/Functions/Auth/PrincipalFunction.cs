using Clerk.BackendAPI;
using Clerk.BackendAPI.Models.Operations;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using SD.Common.Core.Types;
using SD.Common.Models.Auth;

namespace SD.API.Functions.Auth;

public class PrincipalFunction(CosmosMainRepository repo, IHttpClientFactory factory)
{
    [Function("PrincipalGet")]
    public async Task<HttpResponseData?> PrincipalGet(
        [HttpTrigger(AuthorizationLevel.Anonymous, Method.Get, Route = "principal/get")] HttpRequestData req, CancellationToken cancellationToken)
    {
        var userId = await req.GetUserIdAsync();

        var model = await repo.ReadItemAsync<AuthPrincipal>(new MainIdentity(MainType.Principal, userId), cancellationToken);

        return await req.CreateResponse(model, TtlCache.OneHour, isPublic: false, cancellationToken);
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
        var platform = req.GetQueryParameter("platform", required: false);
        var country = req.GetQueryParameter("country", required: false);

        await req.ValidateUser(body.UserId, cancellationToken);

        var ip = req.GetUserIP(includePort: false) ?? throw new InvestigationException("Failed to retrieve IP");

        foreach (var item in body.Events.Where(w => w.Ip.Empty()))
        {
            item.Ip = ip;
        }

        var zepto = new ZeptoMailClient(factory, ApiStartup.Configurations.ZeptoMail!.ApiKey!);
        if (email.NotEmpty()) _ = zepto.SendWelcomeTemplate(userId, email, displayName, cancellationToken);

        var principal = new AuthPrincipal(userId)
        {
            Events = body.Events,
        };

        principal = await repo.CreateItemAsync(principal);

        if (platform.NotEmpty())
        {
            var newLogin = new AuthLogin(userId)
            {
                UserId = userId,
                Accesses = new HashSet<Access> { new() { Date = DateTimeOffset.UtcNow, Platform = platform, Ip = ip, Country = country } },
            };

            await repo.CreateItemAsync(newLogin);
        }

        return principal;
    }

    [Function("PrincipalEvent")]
    public async Task<AuthPrincipal> PrincipalEvent(
       [HttpTrigger(AuthorizationLevel.Anonymous, Method.Post, Route = "principal/event")] HttpRequestData req, CancellationToken cancellationToken)
    {
        var userId = await req.GetUserIdAsync();
        var ip = req.GetUserIP(includePort: true);

        var principal = await repo.ReadItemAsync<AuthPrincipal>(new MainIdentity(MainType.Principal, userId), cancellationToken) ?? throw new InvestigationException("Client null");

        var app = req.GetQueryParameter("app", required: false);
        var msg = req.GetQueryParameter("msg", required: false);

        principal.Events.Add(new EventItem(app, msg, ip));

        if (principal.Events.Count > 10)
        {
            SentrySdk.CaptureMessage("Too many events for principal. Investigation needed.");
        }

        return await repo.UpsertItemAsync(principal);
    }

    [Function("PrincipalRemove")]
    public async Task PrincipalRemove(
        [HttpTrigger(AuthorizationLevel.Anonymous, Method.Delete, Route = "principal/remove")] HttpRequestData req, CancellationToken cancellationToken)
    {
        var userId = await req.GetUserIdAsync();

        await PrincipalHelper.DeleteUser(repo, userId, deleteClerk: true, cancellationToken);
    }

    [Function("PrincipalRemoveClerk")]
    public async Task PrincipalRemoveClerk(
        [HttpTrigger(AuthorizationLevel.Anonymous, Method.Delete, Route = "principal/remove/clerk")] HttpRequestData req)
    {
        var userId = await req.GetUserIdAsync();

        await PrincipalHelper.DeleteClerkUser(userId);
    }
}

public static class PrincipalHelper
{
    public static async Task DeleteUser(CosmosMainRepository repo, string? userId, bool deleteClerk, CancellationToken cancellationToken)
    {
        if (userId.Empty()) throw new InvestigationException("UserId is empty");

        var principal = await repo.ReadItemAsync<AuthPrincipal>(new MainIdentity(MainType.Principal, userId), cancellationToken);

        if (principal != null && principal.StripeCustomerId.NotEmpty())
        {
            var service = new Stripe.CustomerService();
            await service.DeleteAsync(principal.StripeCustomerId, cancellationToken: cancellationToken);
        }

        await repo.DeleteItemAsync<AuthPrincipal>(new MainIdentity(MainType.Principal, userId));
        await repo.DeleteItemAsync<AuthLogin>(new MainIdentity(MainType.Login, userId));
        await repo.DeleteItemAsync<MyProviders>(new MainIdentity(MainType.MyProvider, userId));
        await repo.DeleteItemAsync<WatchingList>(new MainIdentity(MainType.WatchingList, userId));
        await repo.DeleteItemAsync<WishList>(new MainIdentity(MainType.WishList, userId));

        if (deleteClerk)
        {
            await DeleteClerkUser(userId);
        }
    }

    public static async Task DeleteClerkUser(string userId)
    {
        var sdk = new ClerkBackendApi(bearerAuth: ApiStartup.Configurations.ClerkAuth!.SecretKey);
        await sdk.Users.DeleteAsync(userId);
    }

#pragma warning disable MA0016 // Prefer using collection abstraction instead of implementation
    public static async Task<GetUserListResponse> ListClerkUsers(List<string>? userIds)
#pragma warning restore MA0016 // Prefer using collection abstraction instead of implementation
    {
        var sdk = new ClerkBackendApi(bearerAuth: ApiStartup.Configurations.ClerkAuth!.SecretKey);

        var request = new GetUserListRequest() { UserId = userIds, Limit = 100 };
        return await sdk.Users.ListAsync(request);
    }
}