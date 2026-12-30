using Microsoft.Extensions.Hosting;
using SD.API.Core.Models;
using SD.Common.Core.Types;
using SD.Common.Models.Auth;
using Stripe.Checkout;
using System.Globalization;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using SD.API.Repository;

namespace SD.API.Services
{
    internal class PaymentService(IMainRepository repo, EventService eventService, IHttpClientFactory factory, IHostEnvironment hostEnvironment)
    {
        private const string APP_CODE = "sd";
        private const string APP = "app";
        private const string USERID = "userId";

        private async Task<AppleResponseReceipt?> VerifyReceipt(string? endpoint, string? receipt, CancellationToken cancellationToken)
        {
            var http = factory.CreateClient("apple");
            using var request = new HttpRequestMessage(HttpMethod.Post, $"{endpoint}verifyReceipt");
            var payload = JsonSerializer.Serialize(new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
            {
                ["receipt-data"] = receipt,
                ["password"] = ApiStartup.Configurations.Apple?.SharedSecret,
                ["exclude-old-transactions"] = true,
            });
            request.Content = new StringContent(payload, Encoding.UTF8, "application/json");
            var response = await http.SendAsync(request, cancellationToken);
            return await response.Content.ReadFromJsonAsync<AppleResponseReceipt>(cancellationToken);
        }

        public async Task AppleVerify(string userId, string? ip, string? raw, CancellationToken cancellationToken)
        {
            AuthPrincipal? client = null;

            try
            {
                client = await repo.ReadItemAsync<AuthPrincipal>(new MainIdentity(MainType.Principal, userId), cancellationToken) ?? throw new InvestigationException("principal null");

                var receipt = JsonSerializer.Deserialize<string>(raw ?? throw new InvestigationException("body not present"));

                var bundleId = ApiStartup.Configurations.Apple?.BundleId;

                var result = await VerifyReceipt(ApiStartup.Configurations.Apple?.Endpoint, receipt, cancellationToken) ?? throw new InvestigationException("AppleResponseReceipt null");
                if (result.status == 21007 && !hostEnvironment.IsProduction())
                {
                    //when tested with TestFlight
                    result = await VerifyReceipt("https://sandbox.itunes.apple.com/", receipt, cancellationToken) ?? throw new InvestigationException("AppleResponseReceipt null");
                }

                if (result.status != 0) throw new InvestigationException(string.Create(CultureInfo.InvariantCulture, $"invalid status: {result.status}"));
                if (!string.Equals(result.receipt!.bundle_id, bundleId, StringComparison.OrdinalIgnoreCase)) throw new InvestigationException("invalid receipt");

                var purchase = result.latest_receipt_info[^1];

                var originalTransactionId = purchase.original_transaction_id ?? throw new InvestigationException("original_transaction_id missing");
                var existingSubscriptions = await repo.Query<AuthPrincipal>(MainType.Principal,
                    x => x.Subscriptions.Any(p => p.SubscriptionId == originalTransactionId), transform: null, cancellationToken);

                if (existingSubscriptions.Any(x => !string.Equals(x.UserId, client.UserId, StringComparison.Ordinal)))
                {
                    throw new NotificationException("This Apple subscription is already linked to another account.");
                }

                var sub = new AuthSubscription
                {
                    Provider = PaymentProvider.Apple,
                    Product = AccountProduct.Premium,
                    Cycle = purchase.product_id!.Contains("yearly", StringComparison.OrdinalIgnoreCase) ? AccountCycle.Yearly : AccountCycle.Monthly,
                    SessionId = receipt, //save receipt before cause it may fail
                    SubscriptionId = originalTransactionId,
                    ExpiresDate = DateTimeOffset.FromUnixTimeMilliseconds(long.Parse(purchase.expires_date_ms ?? "0", CultureInfo.InvariantCulture)),
                };

                client.AddSubscription(sub);

                //https://developer.apple.com/documentation/appstorereceipts/status
                await eventService.AddEvent(userId, "Apple", string.Create(CultureInfo.InvariantCulture, $"Subscription created with status = {result.status} and id = {purchase.original_transaction_id}"), ip, cancellationToken);
            }
            finally
            {
                if (client != null) await repo.UpsertItemAsync(client);
            }
        }

        public async Task<AuthPrincipal> StripeCreateCustomer(string userId, string? ip, string email, string displayName, CancellationToken cancellationToken)
        {
            var principal = await repo.ReadItemAsync<AuthPrincipal>(new MainIdentity(MainType.Principal, userId), cancellationToken) ?? throw new InvestigationException("principal null");

            if (!principal.StripeCustomerId.Empty()) throw new InvestigationException("Stripe customer already exists");

            var customer = await new Stripe.CustomerService().CreateAsync(new Stripe.CustomerCreateOptions
            {
                Name = displayName,
                Email = email,
                Metadata = new Dictionary<string, string>(StringComparer.Ordinal) {
                    { APP, APP_CODE },
                    { USERID, principal.UserId! },
                },
            }, cancellationToken: cancellationToken);

            principal.StripeCustomerId = customer.Id;

            await eventService.AddEvent(userId, "Stripe", $"User registered with id:{customer.Id}", ip, cancellationToken);

            return await repo.UpsertItemAsync(principal);
        }

        public async Task<string> StripeCreateSession(string userId, string? ip, string priceId, string? url, CancellationToken cancellationToken)
        {
            AccountCycle? cycle = null;
            if (string.Equals(priceId, ApiStartup.Configurations.Stripe!.Premium!.PriceMonth, StringComparison.OrdinalIgnoreCase))
                cycle = AccountCycle.Monthly;
            else if (string.Equals(priceId, ApiStartup.Configurations.Stripe.Premium.PriceYear, StringComparison.OrdinalIgnoreCase))
                cycle = AccountCycle.Yearly;

            if (cycle is null) throw new NotificationException("Invalid Stripe price.");

            var principal = await repo.ReadItemAsync<AuthPrincipal>(new MainIdentity(MainType.Principal, userId), cancellationToken) ?? throw new InvestigationException("principal null");

            if (principal.StripeCustomerId.Empty()) throw new InvestigationException("Stripe customer not available");

            var options = new SessionCreateOptions
            {
                Customer = principal.StripeCustomerId,

                LineItems = [new() { Price = priceId, Quantity = 1, },],
                Mode = "subscription",
                SuccessUrl = url + "?stripe_session_id={CHECKOUT_SESSION_ID}",
                Metadata = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                    { APP, APP_CODE },
                    { USERID, principal.UserId! },
                },
                SubscriptionData = new SessionSubscriptionDataOptions
                {
                    Metadata = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                        { APP, APP_CODE },
                        { USERID, principal.UserId! },
                    },
                },
            };

            options.AddExtraParam("managed_payments[enabled]", value: true);

            var service = new SessionService();
            Session session = await service.CreateAsync(options, cancellationToken: cancellationToken);

            var sub = new AuthSubscription()
            {
                Provider = PaymentProvider.Stripe,
                Product = AccountProduct.Premium,
                Cycle = cycle,
                SessionId = session.Id,
            };

            principal.AddSubscription(sub);

            await eventService.AddEvent(userId, "Stripe", $"Session created with cycle = {cycle} and SessionId = {session.Id}", ip, cancellationToken);

            await repo.UpsertItemAsync(principal);

            return session.Url;
        }

        public async Task<string> StripeGetPortalLink(string userId, string? url, CancellationToken cancellationToken)
        {
            var principal = await repo.ReadItemAsync<AuthPrincipal>(new MainIdentity(MainType.Principal, userId), cancellationToken) ?? throw new InvestigationException("principal null");

            var options = new Stripe.BillingPortal.SessionCreateOptions
            {
                Customer = principal.StripeCustomerId,
                ReturnUrl = url,
            };
            var service = new Stripe.BillingPortal.SessionService();
            var session = await service.CreateAsync(options, cancellationToken: cancellationToken);

            return session.Url;
        }
    }
}