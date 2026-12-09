using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using SD.Common.Core.Types;
using SD.Common.Models.Auth;

namespace SD.API.Functions.Auth;

public class PrincipalFunction(CosmosMainRepository repo, CosmosColdRepository coldRepo, IHttpClientFactory factory)
{
    //[Function("TransferColdData")]
    //public async Task TransferColdData(
    //   [HttpTrigger(AuthorizationLevel.Anonymous, Method.Post, Route = "principal/transfer-cold-data")] HttpRequestData req, CancellationToken cancellationToken)
    //{
    //    var logins = await repo.Query<AuthLoginOld>(MainType.Login, predicate: null, transform: null, cancellationToken);

    //    foreach (var doc in logins)
    //    {
    //        var id = doc.Identity.RawId!;
    //        var authLogin = new AuthLogin(id)
    //        {
    //            UserId = doc.UserId,
    //            Notified = doc.Notified,
    //            Accesses = doc.Accesses,
    //        };

    //        await coldRepo.CreateItemAsync(authLogin);
    //    }

    //    var principals = await repo.Query<AuthPrincipal>(MainType.Principal, predicate: null, transform: null, cancellationToken);

    //    foreach (var doc in principals)
    //    {
    //        var id = doc.Identity.RawId!;
    //        var authEvent = new AuthEvent(id)
    //        {
    //            Events = doc.Events,
    //        };

    //        await coldRepo.CreateItemAsync(authEvent);
    //    }
    //}

    //[Function("DeleteOldData")]
    //public async Task DeleteOldData(
    //   [HttpTrigger(AuthorizationLevel.Anonymous, Method.Post, Route = "principal/delete-old-data")] HttpRequestData req, CancellationToken cancellationToken)
    //{
    //    var logins = await repo.Query<AuthLoginOld>(MainType.Login, predicate: null, transform: null, cancellationToken);

    //    foreach (var doc in logins)
    //    {
    //        var id = doc.Identity.RawId!;

    //        await repo.DeleteItemAsync<AuthLoginOld>(new MainIdentity(MainType.Login, id));
    //    }

    //    var principals = await repo.Query<AuthPrincipal>(MainType.Principal, predicate: null, transform: null, cancellationToken);

    //    foreach (var doc in principals)
    //    {
    //        await repo.UpsertItemAsync(doc);
    //    }
    //}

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

        await LoginService.AddLogin(coldRepo, userId, platform, country, ip, cancellationToken);
        await EventService.AddEvent(coldRepo, userId, "User Registration", "Terms of use accepted", ip, cancellationToken);

        return principal;
    }

    [Function("PrincipalRemove")]
    public async Task PrincipalRemove(
        [HttpTrigger(AuthorizationLevel.Anonymous, Method.Delete, Route = "principal/remove")] HttpRequestData req, CancellationToken cancellationToken)
    {
        var userId = await req.GetUserIdAsync();

        await UserService.DeleteUser(repo, userId, deleteClerk: true, cancellationToken);
        await EventService.DeleteEvents(coldRepo, userId);
        await LoginService.DeleteLogins(coldRepo, userId);
    }

    [Function("PrincipalRemoveClerk")]
    public async Task PrincipalRemoveClerk(
        [HttpTrigger(AuthorizationLevel.Anonymous, Method.Delete, Route = "principal/remove/clerk")] HttpRequestData req)
    {
        var userId = await req.GetUserIdAsync();

        await UserService.DeleteClerkUser(userId);
    }
}