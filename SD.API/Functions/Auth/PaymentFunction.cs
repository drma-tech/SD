using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using SD.Common.Models.Auth;

namespace SD.API.Functions.Auth;

internal class PaymentFunction(PaymentService paymentService)
{
    [Function("PostAppleVerify")]
    public async Task PostAppleVerify(
        [HttpTrigger(AuthorizationLevel.Anonymous, Method.Post, Route = "apple/verify")] HttpRequestData req, CancellationToken cancellationToken)
    {
        var userId = await req.GetUserIdAsync();
        var ip = req.GetUserIP(includePort: true);
        var raw = await req.ReadAsStringAsync();

        await paymentService.AppleVerify(userId, ip, raw, cancellationToken);
    }

    [Function("StripeCreateCustomer")]
    public async Task<AuthPrincipal> StripeCreateCustomer(
        [HttpTrigger(AuthorizationLevel.Anonymous, Method.Get, Route = "stripe/customer")] HttpRequestData req, CancellationToken cancellationToken)
    {
        var userId = await req.GetUserIdAsync();
        var ip = req.GetUserIP(includePort: true);
        var email = await req.GetUserEmailAsync();
        var displayName = await req.GetDisplayNameAsync();

        return await paymentService.StripeCreateCustomer(userId, ip, email, displayName, cancellationToken);
    }

    [Function("CreateCheckoutSession")]
    public async Task<string> CreateCheckoutSession(
        [HttpTrigger(AuthorizationLevel.Anonymous, Method.Post, Route = "stripe/create-checkout-session/{priceId}")] HttpRequestData req, string priceId, CancellationToken cancellationToken)
    {
        var userId = await req.GetUserIdAsync();
        var ip = req.GetUserIP(includePort: true);
        var url = req.GetQueryParameter("url");

        return await paymentService.StripeCreateSession(userId, ip, priceId, url, cancellationToken);
    }

    [Function("StripeGePortalLink")]
    public async Task<string> StripeGePortalLink(
        [HttpTrigger(AuthorizationLevel.Anonymous, Method.Get, Route = "stripe/portal-link")] HttpRequestData req, CancellationToken cancellationToken)
    {
        var userId = await req.GetUserIdAsync();
        var url = req.GetQueryParameter("url", required: false);

        return await paymentService.StripeGetPortalLink(userId, url, cancellationToken);
    }
}