using Clerk.BackendAPI;
using Microsoft.Azure.Functions.Worker.Http;
using Microsoft.Extensions.Hosting;
using SD.API.Core;
using SD.API.Core.Models;
using SD.Common.Core.Types;
using SD.Common.Models.Auth;
using Svix.Exceptions;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace SD.API.Services
{
    internal partial class WebhookService(IHostEnvironment hostEnvironment, IMainRepository repo, EventService eventService, UserService userService, LoginService loginService)
    {
        public async Task AppleWebhook(ClerkBackendApi clerk, IAppleJwtDecoder appleJwtDecoder, Dictionary<string, string> body, string? ip, CancellationToken cancellationToken)
        {
            if (!body.TryGetValue("signedPayload", out var signedPayload)) throw new InvestigationException("signedPayload null");

            var expectedEnvironment = hostEnvironment.IsProduction() ? "Production" : "Sandbox";
            var appleConfig = ApiStartup.Configurations.Apple ?? throw new InvestigationException("Apple configuration missing");
            var notification = appleJwtDecoder.DecodeServerNotification(signedPayload, appleConfig, expectedEnvironment);

            var info = notification.Data;

            var transaction = appleJwtDecoder.DecodeTransaction(info.SignedTransactionInfo, info.BundleId, info.Environment);

            var originalTransactionId = transaction.OriginalTransactionId;

            var results = await repo.Query<AuthPrincipal>(MainType.Principal, x => x.Subscriptions.Any(p => p.SubscriptionId == originalTransactionId), transform: null, cancellationToken);

            var client = results.LastOrDefault() ?? throw new InvestigationException($"AuthPrincipal null - originalTransactionId:{originalTransactionId}");
            var sub = client.GetSubscription(originalTransactionId, PaymentProvider.Apple);

            if (string.Equals(notification.NotificationType, "REFUND", StringComparison.OrdinalIgnoreCase) || string.Equals(notification.NotificationType, "REVOKE", StringComparison.OrdinalIgnoreCase))
            {
                sub.ExpiresDate = DateTimeOffset.UtcNow; //disable immediately
            }
            else
            {
                var newExpires = DateTimeOffset.FromUnixTimeMilliseconds(transaction.ExpiresDate);
                if (sub.ExpiresDate == null || newExpires > sub.ExpiresDate)
                {
                    sub.ExpiresDate = newExpires;
                }
            }

            var product = transaction.ProductId ?? throw new InvestigationException("product not available");
            sub.Cycle = product.Contains("yearly", StringComparison.OrdinalIgnoreCase) ? AccountCycle.Yearly : AccountCycle.Monthly;

            client.UpdateSubscription(sub);

            await eventService.AddEvent(client.UserId ?? throw new InvestigationException("Apple subscription user id is missing"), "Apple (Webhooks)", $"SubscriptionId = {originalTransactionId}, Cycle = {sub.Cycle}, Type = {notification.NotificationType}, Subtype = {notification.Subtype}, expiresDate = {sub.ExpiresDate}", ip, cancellationToken);

            await repo.UpsertItemAsync(client);
            await SyncClerkAccountDeletionAsync(clerk, client.UserId ?? throw new InvestigationException("Apple subscription user id is missing"), client.GetActiveSubscription() is not null);
        }

        public async Task<HttpResponseData> StripeWebhook(ClerkBackendApi clerk, IHttpResponseFactory factory, string body, string? ip, IEnumerable<string>? signature, CancellationToken cancellationToken)
        {
            if (string.IsNullOrEmpty(signature?.First())) throw new InvestigationException("Stripe signature missing");
            var stripeEvent = Stripe.EventUtility.ConstructEvent(body, signature?.First(), ApiStartup.Configurations.Stripe?.SigningSecret ?? throw new InvestigationException("Stripe SigningSecret not configured"), throwOnApiVersionMismatch: false);

            if (stripeEvent.Type.StartsWith("customer.subscription", StringComparison.OrdinalIgnoreCase)) //created, updated, deleted, paused, resumed, trial_will_end, pending_update_applied, pending_update_expired
            {
                (bool success, HttpResponseData? value) = await ProcessCustomerSubscription(clerk, factory, stripeEvent, ip, cancellationToken);

                if (!success)
                {
                    return value!;
                }
            }
            else if (string.Equals(stripeEvent.Type, "customer.deleted", StringComparison.OrdinalIgnoreCase))
            {
                (bool success, HttpResponseData? value) = await ProcessCustomerDeleted(factory, stripeEvent, cancellationToken);

                if (!success)
                {
                    return value!;
                }
            }

            return await factory.CreateResponse(HttpStatusCode.OK, "webhook received", cancellationToken);
        }

        public async Task<HttpResponseData> ClerkWebhook(IHttpResponseFactory factory, string body, string id, string timestamp, string signature, CancellationToken cancellationToken)
        {
            var signingSecret = ApiStartup.Configurations.ClerkAuth?.SigningSecret ?? throw new InvalidOperationException("Clerk Signing secret is not configured");

            // Headers do Svix/Clerk
            var headers = new WebHeaderCollection { { "svix-id", id }, { "svix-timestamp", timestamp }, { "svix-signature", signature } };

            try
            {
                var wh = new Svix.Webhook(signingSecret);
                wh.Verify(body, headers);
            }
            catch (WebhookVerificationException)
            {
                return await factory.CreateResponse(HttpStatusCode.Unauthorized, "Invalid webhook signature", cancellationToken);
            }

            var obj = JsonSerializer.Deserialize<ClerkWebhook>(body);

            if (string.Equals(obj?.type, "user.deleted", StringComparison.OrdinalIgnoreCase) && obj?.data?.deleted == true)
            {
                await userService.DeleteUser(obj.data.id, deleteClerk: false, cancellationToken);
                await eventService.DeleteEvents(obj.data.id);
                await loginService.DeleteLogins(obj.data.id);
            }

            return await factory.CreateResponse(HttpStatusCode.OK, "webhook received", cancellationToken);
        }

        public async Task<HttpResponseData> UserjotWebhook(IHttpResponseFactory factory, string userId, string userEmail, CancellationToken cancellationToken)
        {
            var projectId = ApiStartup.Configurations.UserJot?.ProjectId;
            var secret = ApiStartup.Configurations.UserJot?.Secret;

            if (string.IsNullOrWhiteSpace(projectId) || string.IsNullOrWhiteSpace(secret))
            {
                throw new InvalidOperationException("UserJot signed identity is not configured.");
            }

            var now = DateTimeOffset.UtcNow;
            var payload = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
            {
                ["sub"] = userId,
                ["iss"] = projectId,
                ["aud"] = "userjot",
                ["iat"] = now.ToUnixTimeSeconds(),
                ["exp"] = now.AddMinutes(10).ToUnixTimeSeconds(),
            };

            //todo: is it really necessary to include the email in the payload? see also to delete the current users
            payload["email"] = userEmail;

            var encodedHeader = ExtensionMethods.SimpleEncrypt(new { alg = "HS256", typ = "JWT" });
            var encodedPayload = ExtensionMethods.SimpleEncrypt(payload);
            var signingInput = $"{encodedHeader}.{encodedPayload}";
            var signature = HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.ASCII.GetBytes(signingInput));
            var token = $"{signingInput}.{ExtensionMethods.SimpleEncrypt(signature)}";

            return await factory.CreateJsonResponse(HttpStatusCode.OK, new { token },
                new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["Cache-Control"] = "no-store",
                    ["Pragma"] = "no-cache",
                }, cancellationToken);
        }
    }
}
