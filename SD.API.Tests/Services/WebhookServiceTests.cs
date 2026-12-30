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