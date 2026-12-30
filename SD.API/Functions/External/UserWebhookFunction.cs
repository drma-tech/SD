using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using System.Net;

namespace SD.API.Functions.External;

internal class UserWebhookFunction(WebhookService webhookService)
{
    [Function("PostClerkWebhook")]
    public async Task<HttpResponseData> PostClerkWebhook(
        [HttpTrigger(AuthorizationLevel.Anonymous, Method.Post, Route = "public/clerk/webhook")] HttpRequestData req, CancellationToken cancellationToken)
    {
        var json = await new StreamReader(req.Body).ReadToEndAsync(cancellationToken);

        if (!req.Headers.TryGetValues("svix-id", out var idValues) 
            || !req.Headers.TryGetValues("svix-timestamp", out var timestampValues) 
            || !req.Headers.TryGetValues("svix-signature", out var signatureValues))
        {
            return await req.CreateResponse(HttpStatusCode.Unauthorized, "Missing Svix headers", cancellationToken);
        }

        return await webhookService.ClerkWebhook(new HttpResponseFactory(req), json, idValues.First(), timestampValues.First(), signatureValues.First(), cancellationToken);
    }

    [Function("UserJotSignedIdentity")]
    public async Task<HttpResponseData> CreateSignedIdentity(
        [HttpTrigger(AuthorizationLevel.Anonymous, Method.Post, Route = "public/userjot/identity")] HttpRequestData req, CancellationToken cancellationToken)
    {
        var userId = await req.GetUserIdAsync();
        var userEmail = await req.GetUserEmailAsync();

        return await webhookService.UserjotWebhook(new HttpResponseFactory(req), userId, userEmail, cancellationToken);
    }
}