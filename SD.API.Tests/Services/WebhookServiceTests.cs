using Clerk.BackendAPI;
using Clerk.BackendAPI.Utils;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using SD.API.Core;
using SD.API.Tests.Fakes;
using SD.Common.Core.Types;
using SD.Common.Models.Auth;
using Stripe;
using System.Net;
using System.Text;

namespace SD.API.Tests.Services;

[TestFixture]
public class WebhookServiceTests
{
    private WebhookService _service = null!;
    private ClerkBackendApi _clerk = null!;
    private FakeClerkHttpClient _clerkHttpClient = null!;
    private FakeAppleJwtDecoder _appleJwtDecoder = null!;
    private FakeMainRepository _mainRepository = null!;

    [SetUp]
    public void SetUp()
    {
        ApiStartup.Configurations = new Configurations();
        _clerkHttpClient = new FakeClerkHttpClient();
        _clerk = new ClerkBackendApi(bearerAuth: "test", client: _clerkHttpClient);
        _appleJwtDecoder = new FakeAppleJwtDecoder();

        _mainRepository = new FakeMainRepository();
        var coldRepository = new FakeColdRepository();

        var loginService = new LoginService(coldRepository);
        var eventService = new API.Services.EventService(coldRepository);
        var emailService = new EmailService(new StubHttpClientFactory());
        var userService = new UserService(_mainRepository, loginService, eventService, emailService);

        _service = new WebhookService(new StubHostEnvironment(), _mainRepository, eventService, userService, loginService);
    }

    [Test]
    public async Task AppleWebhook_ThrowsInvestigationException_WhenSignedPayloadIsMissing()
    {
        var body = new Dictionary<string, string>();

        await Assert.ThrowsAsync<InvestigationException>(() => _service.AppleWebhook(_clerk, _appleJwtDecoder, body, null, CancellationToken.None));
    }

    [Test]
    public async Task AppleWebhook_ThrowsInvestigationException_WhenAppleConfigurationIsMissing()
    {
        var body = new Dictionary<string, string>
        {
            ["signedPayload"] = "invalid-payload"
        };

        await Assert.ThrowsAsync<InvestigationException>(() => _service.AppleWebhook(_clerk, new AppleJwtDecoder(), body, null, CancellationToken.None));
    }

    [Test]
    public async Task AppleWebhook_UpdatesSubscriptionAndSyncsClerk_WhenNotificationIsValid()
    {
        const string userId = "user-1";
        const string originalTransactionId = "original-transaction-1";
        const string bundleId = "com.streamingdiscovery";
        var expiresDate = DateTimeOffset.UtcNow.AddDays(30);

        ApiStartup.Configurations.Apple = new Core.Apple { BundleId = bundleId };

        _appleJwtDecoder.Notification = new AppleNotification
        {
            NotificationType = "DID_RENEW",
            Data = new AppleNotificationData
            {
                BundleId = bundleId,
                Environment = "Sandbox",
                SignedTransactionInfo = "fake-transaction"
            }
        };

        _appleJwtDecoder.Transaction = new AppleTransactionInfo
        {
            BundleId = bundleId,
            Environment = "Sandbox",
            OriginalTransactionId = originalTransactionId,
            ProductId = "premium_yearly",
            ExpiresDate = expiresDate.ToUnixTimeMilliseconds()
        };

        var principal = new AuthPrincipal(userId);
        principal.Subscriptions.Add(new AuthSubscription
        {
            SubscriptionId = originalTransactionId,
            Provider = PaymentProvider.Apple,
            Product = AccountProduct.Premium,
            Cycle = AccountCycle.Monthly,
            ExpiresDate = DateTimeOffset.UtcNow.AddDays(-1)
        });

        await _mainRepository.UpsertItemAsync(principal);

        var body = new Dictionary<string, string>
        {
            ["signedPayload"] = "fake-signed-payload"
        };

        await _service.AppleWebhook(_clerk, _appleJwtDecoder, body, "127.0.0.1", CancellationToken.None);

        var updatedPrincipal = await _mainRepository.ReadItemAsync<AuthPrincipal>(
            new MainIdentity(MainType.Principal, userId), CancellationToken.None);

        Assert.That(updatedPrincipal, Is.Not.Null);

        var updatedSubscription = updatedPrincipal!.Subscriptions.Single();
        Assert.That(updatedSubscription.ExpiresDate, Is.EqualTo(DateTimeOffset.FromUnixTimeMilliseconds(expiresDate.ToUnixTimeMilliseconds())));
        Assert.That(updatedSubscription.Cycle, Is.EqualTo(AccountCycle.Yearly));

        var clerkRequest = _clerkHttpClient.Requests.Single();
        Assert.That(clerkRequest.Uri?.AbsolutePath, Does.Contain(userId));
        Assert.That(clerkRequest.Body, Does.Contain("false"));
    }

    [Test]
    public async Task AppleWebhook_UpdatesSubscription_WhenNewSubscriptionIsReceived()
    {
        const string userId = "user-subscribed";
        const string transactionId = "transaction-subscribed";
        var expiresDate = DateTimeOffset.UtcNow.AddDays(30);

        await SeedAppleSubscription(userId, transactionId, DateTimeOffset.UtcNow.AddDays(-1));
        ConfigureAppleNotification("SUBSCRIBED", null, transactionId, "premium_monthly", expiresDate);

        await ProcessAppleNotification();

        var updatedPrincipal = await ReadPrincipal(userId);
        var subscription = updatedPrincipal.Subscriptions.Single();

        Assert.That(subscription.ExpiresDate, Is.EqualTo(ToAppleDate(expiresDate)));
        Assert.That(subscription.Cycle, Is.EqualTo(AccountCycle.Monthly));
        Assert.That(_clerkHttpClient.Requests.Single().Body, Does.Contain("false"));
    }

    [Test]
    public async Task AppleWebhook_ExtendsSubscription_WhenRenewalIsReceived()
    {
        const string userId = "user-renewed";
        const string transactionId = "transaction-renewed";
        var currentExpiry = DateTimeOffset.UtcNow.AddDays(10);
        var renewedExpiry = DateTimeOffset.UtcNow.AddDays(40);

        await SeedAppleSubscription(userId, transactionId, currentExpiry);
        ConfigureAppleNotification("DID_RENEW", null, transactionId, "premium_monthly", renewedExpiry);

        await ProcessAppleNotification();

        var updatedPrincipal = await ReadPrincipal(userId);
        Assert.That(updatedPrincipal.Subscriptions.Single().ExpiresDate, Is.EqualTo(ToAppleDate(renewedExpiry)));
    }

    [TestCase("AUTO_RENEW_DISABLED")]
    [TestCase("AUTO_RENEW_ENABLED")]
    public async Task AppleWebhook_PreservesCurrentAccess_WhenRenewalStatusChanges(string subtype)
    {
        const string userId = "user-renewal-status";
        const string transactionId = "transaction-renewal-status";
        var currentExpiry = DateTimeOffset.UtcNow.AddDays(20);

        await SeedAppleSubscription(userId, transactionId, currentExpiry);
        ConfigureAppleNotification("DID_CHANGE_RENEWAL_STATUS", subtype, transactionId, "premium_monthly", currentExpiry);

        await ProcessAppleNotification();

        var updatedPrincipal = await ReadPrincipal(userId);
        Assert.That(updatedPrincipal.Subscriptions.Single().ExpiresDate, Is.EqualTo(currentExpiry));
        Assert.That(updatedPrincipal.GetActiveSubscription(), Is.Not.Null);
        Assert.That(_clerkHttpClient.Requests.Single().Body, Does.Contain("false"));
    }

    [Test]
    public async Task AppleWebhook_ChangesSubscriptionCycle_WhenPlanChanges()
    {
        const string userId = "user-plan-changed";
        const string transactionId = "transaction-plan-changed";
        var currentExpiry = DateTimeOffset.UtcNow.AddDays(10);
        var newExpiry = DateTimeOffset.UtcNow.AddDays(365);

        await SeedAppleSubscription(userId, transactionId, currentExpiry, AccountCycle.Monthly);
        ConfigureAppleNotification("DID_CHANGE_RENEWAL_PREF", "UPGRADE", transactionId, "premium_yearly", newExpiry);

        await ProcessAppleNotification();

        var updatedPrincipal = await ReadPrincipal(userId);
        var subscription = updatedPrincipal.Subscriptions.Single();

        Assert.That(subscription.Cycle, Is.EqualTo(AccountCycle.Yearly));
        Assert.That(subscription.ExpiresDate, Is.EqualTo(ToAppleDate(newExpiry)));
    }

    [Test]
    public async Task AppleWebhook_KeepsSubscriptionInactive_WhenExpirationIsReceived()
    {
        const string userId = "user-expired";
        const string transactionId = "transaction-expired";
        var expiredDate = DateTimeOffset.UtcNow.AddDays(-1);

        await SeedAppleSubscription(userId, transactionId, expiredDate);
        ConfigureAppleNotification("EXPIRED", null, transactionId, "premium_monthly", expiredDate);

        await ProcessAppleNotification();

        var updatedPrincipal = await ReadPrincipal(userId);
        Assert.That(updatedPrincipal.GetActiveSubscription(), Is.Null);
        Assert.That(_clerkHttpClient.Requests.Single().Body, Does.Contain("true"));
    }

    [TestCase("REFUND")]
    [TestCase("REVOKE")]
    public async Task AppleWebhook_SetsExpirationToNow_WhenSubscriptionIsRefundedOrRevoked(string notificationType)
    {
        const string userId = "user-revoked";
        const string transactionId = "transaction-revoked";
        var previousExpiry = DateTimeOffset.UtcNow.AddDays(20);

        await SeedAppleSubscription(userId, transactionId, previousExpiry);
        ConfigureAppleNotification(notificationType, null, transactionId, "premium_monthly", previousExpiry);

        var beforeWebhook = DateTimeOffset.UtcNow;
        await ProcessAppleNotification();
        var afterWebhook = DateTimeOffset.UtcNow;

        var updatedPrincipal = await ReadPrincipal(userId);
        var actualExpiry = updatedPrincipal.Subscriptions.Single().ExpiresDate;

        Assert.That(actualExpiry, Is.Not.Null);
        Assert.That(actualExpiry, Is.InRange(beforeWebhook, afterWebhook));
    }

    [Test]
    public async Task AppleWebhook_ThrowsInvestigationException_WhenPrincipalDoesNotExist()
    {
        ConfigureAppleNotification(
            "DID_RENEW",
            null,
            "transaction-without-principal",
            "premium_monthly",
            DateTimeOffset.UtcNow.AddDays(30));

        await Assert.ThrowsAsync<InvestigationException>(() => ProcessAppleNotification());

        Assert.That(_clerkHttpClient.Requests, Is.Empty);
    }

    [Test]
    public async Task AppleWebhook_ThrowsInvestigationException_WhenProductIdIsMissing()
    {
        const string userId = "user-without-product";
        const string transactionId = "transaction-without-product";

        await SeedAppleSubscription(userId, transactionId, DateTimeOffset.UtcNow.AddDays(10));
        ConfigureAppleNotification(
            "DID_RENEW",
            null,
            transactionId,
            "premium_monthly",
            DateTimeOffset.UtcNow.AddDays(30));
        _appleJwtDecoder.Transaction.ProductId = null!;

        await Assert.ThrowsAsync<InvestigationException>(() => ProcessAppleNotification());

        var principal = await ReadPrincipal(userId);
        Assert.That(principal.Subscriptions.Single().Cycle, Is.EqualTo(AccountCycle.Monthly));
        Assert.That(_clerkHttpClient.Requests, Is.Empty);
    }

    [Test]
    public async Task AppleWebhook_DoesNotShortenSubscription_WhenOlderExpirationIsReceived()
    {
        const string userId = "user-stale-renewal";
        const string transactionId = "transaction-stale-renewal";
        var currentExpiry = DateTimeOffset.UtcNow.AddDays(40);
        var staleExpiry = DateTimeOffset.UtcNow.AddDays(10);

        await SeedAppleSubscription(userId, transactionId, currentExpiry);
        ConfigureAppleNotification("DID_RENEW", null, transactionId, "premium_monthly", staleExpiry);

        await ProcessAppleNotification();

        var principal = await ReadPrincipal(userId);

        Assert.That(principal.Subscriptions.Single().ExpiresDate, Is.EqualTo(currentExpiry));
        Assert.That(principal.GetActiveSubscription(), Is.Not.Null);
        Assert.That(_clerkHttpClient.Requests.Single().Body, Does.Contain("false"));
    }

    [Test]
    public async Task StripeWebhook_ThrowsInvestigationException_WhenSignatureIsMissing()
    {
        await Assert.ThrowsAsync<InvestigationException>(() => _service.StripeWebhook(_clerk, null!, "{}", null, null, CancellationToken.None));
    }

    [Test]
    public async Task StripeWebhook_ThrowsInvestigationException_WhenSigningSecretIsMissing()
    {
        var signature = new[]
        {
            $"t={DateTimeOffset.UtcNow.ToUnixTimeSeconds()},v1=invalid"
        };

        await Assert.ThrowsAsync<InvestigationException>(() => _service.StripeWebhook(_clerk, null!, "{}", null, signature, CancellationToken.None));
    }

    [Test]
    public async Task StripeWebhook_ThrowsStripeException_WhenSignatureIsInvalid()
    {
        ApiStartup.Configurations.Stripe = new Core.Stripe
        {
            SigningSecret = "whsec_test"
        };

        var signature = new[]
        {
            $"t={DateTimeOffset.UtcNow.ToUnixTimeSeconds()},v1=invalid"
        };

        await Assert.ThrowsAsync<StripeException>(() => _service.StripeWebhook(_clerk, null!, "{}", null, signature, CancellationToken.None));
    }

    [Test]
    public async Task UserjotWebhook_ThrowsInvalidOperationException_WhenConfigurationIsMissing()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() => _service.UserjotWebhook(null!, "user-1", "user@example.com", CancellationToken.None));
    }

    [Test]
    public async Task UserjotWebhook_ThrowsInvalidOperationException_WhenProjectIdIsMissing()
    {
        ApiStartup.Configurations.UserJot = new UserJot
        {
            Secret = "test-secret"
        };

        await Assert.ThrowsAsync<InvalidOperationException>(() => _service.UserjotWebhook(null!, "user-1", "user@example.com", CancellationToken.None));
    }

    private async Task SeedAppleSubscription(
        string userId,
        string transactionId,
        DateTimeOffset expiresDate,
        AccountCycle cycle = AccountCycle.Monthly)
    {
        var principal = new AuthPrincipal(userId);
        principal.Subscriptions.Add(new AuthSubscription
        {
            SubscriptionId = transactionId,
            Provider = PaymentProvider.Apple,
            Product = AccountProduct.Premium,
            Cycle = cycle,
            ExpiresDate = expiresDate
        });

        await _mainRepository.UpsertItemAsync(principal);
    }

    private void ConfigureAppleNotification(
        string notificationType,
        string? subtype,
        string transactionId,
        string productId,
        DateTimeOffset expiresDate)
    {
        const string bundleId = "com.streamingdiscovery";

        ApiStartup.Configurations.Apple = new Core.Apple { BundleId = bundleId };
        _appleJwtDecoder.Notification = new AppleNotification
        {
            NotificationType = notificationType,
            Subtype = subtype,
            Data = new AppleNotificationData
            {
                BundleId = bundleId,
                Environment = "Sandbox",
                SignedTransactionInfo = "fake-transaction"
            }
        };

        _appleJwtDecoder.Transaction = new AppleTransactionInfo
        {
            BundleId = bundleId,
            Environment = "Sandbox",
            OriginalTransactionId = transactionId,
            ProductId = productId,
            ExpiresDate = expiresDate.ToUnixTimeMilliseconds()
        };
    }

    private Task ProcessAppleNotification()
    {
        return _service.AppleWebhook(
            _clerk,
            _appleJwtDecoder,
            new Dictionary<string, string> { ["signedPayload"] = "fake-signed-payload" },
            "127.0.0.1",
            CancellationToken.None);
    }

    private async Task<AuthPrincipal> ReadPrincipal(string userId)
    {
        return await _mainRepository.ReadItemAsync<AuthPrincipal>(
            new MainIdentity(MainType.Principal, userId),
            CancellationToken.None) ?? throw new AssertionException("Principal was not found.");
    }

    private static DateTimeOffset ToAppleDate(DateTimeOffset value)
    {
        return DateTimeOffset.FromUnixTimeMilliseconds(value.ToUnixTimeMilliseconds());
    }

    private sealed class FakeAppleJwtDecoder : IAppleJwtDecoder
    {
        public AppleNotification Notification { get; set; } = new();
        public AppleTransactionInfo Transaction { get; set; } = new();

        public AppleNotification DecodeServerNotification(string signedPayload, Apple config, string expectedEnvironment)
        {
            return Notification;
        }

        public AppleTransactionInfo DecodeTransaction(string signedTransactionInfo, string bundleId, string environment)
        {
            return Transaction;
        }
    }

    private sealed class FakeClerkHttpClient : ISpeakeasyHttpClient
    {
        public List<(HttpMethod Method, Uri? Uri, string? Body)> Requests { get; } = [];

        public async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request)
        {
            var body = request.Content is null ? null : await request.Content.ReadAsStringAsync();

            Requests.Add((request.Method, request.RequestUri, body));

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{}", Encoding.UTF8, "application/json")
            };
        }

        public async Task<HttpRequestMessage> CloneAsync(HttpRequestMessage request)
        {
            var clone = new HttpRequestMessage(request.Method, request.RequestUri)
            {
                Version = request.Version,
                VersionPolicy = request.VersionPolicy
            };

            foreach (var header in request.Headers)
            {
                clone.Headers.TryAddWithoutValidation(header.Key, header.Value);
            }

            if (request.Content is not null)
            {
                var content = new ByteArrayContent(await request.Content.ReadAsByteArrayAsync());

                foreach (var header in request.Content.Headers)
                {
                    content.Headers.TryAddWithoutValidation(header.Key, header.Value);
                }

                clone.Content = content;
            }

            return clone;
        }
    }

    private sealed class StubHttpClientFactory : IHttpClientFactory
    {
        public HttpClient CreateClient(string name)
        {
            throw new InvalidOperationException("No HTTP request is expected in these tests.");
        }
    }

    private sealed class StubHostEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = Environments.Development;
        public string ApplicationName { get; set; } = "SD.API.Tests";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}