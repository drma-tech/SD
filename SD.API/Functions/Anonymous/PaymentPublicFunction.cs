using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using SD.Common.Models.Subscription;
using Stripe.Checkout;
using System.Net;

namespace SD.API.Functions.Anonymous;

internal class PaymentPublicFunction
{
    [Function("PaymentConfigurations")]
    public static PaymentConfigurations PaymentConfigurations(
       [HttpTrigger(AuthorizationLevel.Anonymous, Method.Get, Route = "public/payment/configurations")] HttpRequestData req)
    {
        var valid = Enum.TryParse(req.GetQueryParameter("provider"), out PaymentProvider provider);
        if (!valid) throw new InvestigationException("Invalid payment provider.");

        if (provider == PaymentProvider.Apple)
        {
            return new PaymentConfigurations
            {
                PricePremiumMonth = ApiStartup.Configurations.Apple?.Premium?.PriceMonth,
                PricePremiumYear = ApiStartup.Configurations.Apple?.Premium?.PriceYear,
            };
        }

        if (provider == PaymentProvider.Stripe)
        {
            return new PaymentConfigurations
            {
                PricePremiumMonth = ApiStartup.Configurations.Stripe?.Premium?.PriceMonth,
                PricePremiumYear = ApiStartup.Configurations.Stripe?.Premium?.PriceYear,
            };
        }

        throw new InvestigationException("The selected payment provider is not supported.");
    }

    [Function("StripeValidateSession")]
    public static async Task<HttpResponseData> StripeValidateSession(
        [HttpTrigger(AuthorizationLevel.Anonymous, Method.Get, Route = "public/stripe/validate-session/{id}")] HttpRequestData req, string id, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(id))
            return await req.CreateResponse(HttpStatusCode.OK, value: false, cancellationToken);

        var service = new SessionService();

        var session = await service.GetAsync(id, cancellationToken: cancellationToken);

        var result = session != null && string.Equals(session.PaymentStatus, "paid", StringComparison.OrdinalIgnoreCase) && string.Equals(session.Status, "complete", StringComparison.OrdinalIgnoreCase);

        return await req.CreateResponse(HttpStatusCode.OK, result, cancellationToken);
    }
}