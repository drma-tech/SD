using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;

namespace SD.API.Functions.External;

internal class UserWebhookFunction(WebhookService webhookService)
{
    [Function("PostClerkWebhook")]
    public async Task<HttpResponseData> PostClerkWebhook(
        [HttpTrigger(AuthorizationLevel.Anonymous, Method.Post, Route = "public/clerk/webhook")] HttpRequestData req, CancellationToken cancellationToken)
    {
        var json = await new StreamReader(req.Body).ReadToEndAsync(cancellationToken);

        return await webhookService.ClerkWebhook(req, json, cancellationToken);
    }

    [Function("UserJotSignedIdentity")]
    public async Task<HttpResponseData> CreateSignedIdentity(
        [HttpTrigger(AuthorizationLevel.Anonymous, Method.Post, Route = "public/userjot/identity")] HttpRequestData req, CancellationToken cancellationToken)
    {
        var userId = await req.GetUserIdAsync();
        var userEmail = await req.GetUserEmailAsync();

        return await webhookService.UserjotWebhook(req, userId, userEmail, cancellationToken);
    }
}