using Clerk.BackendAPI;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using System.Net.Http.Json;

namespace SD.API.Functions.External;

internal class PaymentWebhookFunction(WebhookService webhookService)
{
    [Function("PostAppleWebhook")]
    public async Task PostAppleWebhook(
        [HttpTrigger(AuthorizationLevel.Anonymous, Method.Post, Route = "public/apple/webhook")] HttpRequestData req, CancellationToken cancellationToken)
    {
        var body = await req.ReadFromJsonAsync<Dictionary<string, string>>(cancellationToken) ?? throw new InvestigationException("body null");
        var ip = req.GetUserIP(includePort: true);

        await webhookService.AppleWebhook(CreateClerkClient(), new SD.API.Core.AppleJwtDecoder(), body, ip, cancellationToken);
    }

    [Function("PostStripeWebhook")]
    public async Task<HttpResponseData> PostStripeWebhook(
        [HttpTrigger(AuthorizationLevel.Anonymous, Method.Post, Route = "public/stripe/webhook")] HttpRequestData req, CancellationToken cancellationToken)
    {
        var ip = req.GetUserIP(includePort: true);
        var body = await new StreamReader(req.Body).ReadToEndAsync(cancellationToken);

        req.Headers.TryGetValues("Stripe-Signature", out var Signature);

        return await webhookService.StripeWebhook(CreateClerkClient(), new HttpResponseFactory(req), body, ip, Signature, cancellationToken);
    }

    private static ClerkBackendApi CreateClerkClient()
    {
        var secretKey = ApiStartup.Configurations.ClerkAuth?.SecretKey ?? throw new InvalidOperationException("Clerk SecretKey is not configured");

        return new ClerkBackendApi(bearerAuth: secretKey);
    }
}
