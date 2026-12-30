using Clerk.BackendAPI;
using Clerk.BackendAPI.Utils;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using SD.API.Core;
using SD.API.Tests.Fakes;
using Stripe;

namespace SD.API.Tests.Services;

[TestFixture]
public class WebhookServiceTests
{
    private WebhookService _service = null!;
    private ClerkBackendApi _clerk = null!;

    [SetUp]
    public void SetUp()
    {
        ApiStartup.Configurations = new Configurations();
        _clerk = new ClerkBackendApi(bearerAuth: "test", client: new FakeClerkHttpClient());

        var mainRepository = new FakeMainRepository();
        var coldRepository = new FakeColdRepository();

        var loginService = new LoginService(coldRepository);
        var eventService = new API.Services.EventService(coldRepository);
        var emailService = new EmailService(new StubHttpClientFactory());
        var userService = new UserService(mainRepository, loginService, eventService, emailService);

        _service = new WebhookService(new StubHostEnvironment(), mainRepository, eventService, userService, loginService);
    }

    [Test]
    public async Task AppleWebhook_ThrowsInvestigationException_WhenSignedPayloadIsMissing()
    {
        var body = new Dictionary<string, string>();

        await Assert.ThrowsAsync<InvestigationException>(() => _service.AppleWebhook(_clerk, body, null, CancellationToken.None));
    }

    [Test]
    public async Task AppleWebhook_ThrowsInvestigationException_WhenAppleConfigurationIsMissing()
    {
        var body = new Dictionary<string, string>
        {
            ["signedPayload"] = "invalid-payload"
        };

        await Assert.ThrowsAsync<InvestigationException>(() => _service.AppleWebhook(_clerk, body, null, CancellationToken.None));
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

    private sealed class FakeClerkHttpClient : ISpeakeasyHttpClient
    {
        public Task<HttpResponseMessage> SendAsync(HttpRequestMessage request)
        {
            throw new InvalidOperationException("No Clerk HTTP request is expected in these tests.");
        }

        public Task<HttpRequestMessage> CloneAsync(HttpRequestMessage request)
        {
            throw new InvalidOperationException("No Clerk HTTP request is expected in these tests.");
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