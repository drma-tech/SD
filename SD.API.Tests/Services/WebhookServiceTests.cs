using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using SD.API.Core;
using SD.API.Tests.Fakes;

namespace SD.API.Tests.Services;

[TestFixture]
public class WebhookServiceTests
{
    private WebhookService _service = null!;

    [SetUp]
    public void SetUp()
    {
        ApiStartup.Configurations = new Configurations();

        var mainRepository = new FakeMainRepository();
        var coldRepository = new FakeColdRepository();

        var loginService = new LoginService(coldRepository);
        var eventService = new EventService(coldRepository);
        var emailService = new EmailService(new StubHttpClientFactory());
        var userService = new UserService(mainRepository, loginService, eventService, emailService);

        _service = new WebhookService(
            new StubHostEnvironment(),
            mainRepository,
            eventService,
            userService,
            loginService);
    }

    [Test]
    public void AppleWebhook_ThrowsInvestigationException_WhenSignedPayloadIsMissing()
    {
        var body = new Dictionary<string, string>();

        Assert.ThrowsAsync<InvestigationException>(
            () => _service.AppleWebhook(body, null, CancellationToken.None));
    }

    [Test]
    public void AppleWebhook_ThrowsInvestigationException_WhenAppleConfigurationIsMissing()
    {
        var body = new Dictionary<string, string>
        {
            ["signedPayload"] = "invalid-payload"
        };

        Assert.ThrowsAsync<InvestigationException>(
            () => _service.AppleWebhook(body, null, CancellationToken.None));
    }

    [Test]
    public void StripeWebhook_ThrowsInvestigationException_WhenSignatureIsMissing()
    {
        Assert.ThrowsAsync<InvestigationException>(
            () => _service.StripeWebhook(null!, "{}", null, CancellationToken.None));
    }

    [Test]
    public void StripeWebhook_ThrowsInvestigationException_WhenSigningSecretIsMissing()
    {
        var signature = new[]
        {
            $"t={DateTimeOffset.UtcNow.ToUnixTimeSeconds()},v1=invalid"
        };

        Assert.ThrowsAsync<InvestigationException>(
            () => _service.StripeWebhook(null!, "{}", signature, CancellationToken.None));
    }

    [Test]
    public void StripeWebhook_ThrowsStripeException_WhenSignatureIsInvalid()
    {
        ApiStartup.Configurations.Stripe = new SD.API.Core.Stripe
        {
            SigningSecret = "whsec_test"
        };

        var signature = new[]
        {
            $"t={DateTimeOffset.UtcNow.ToUnixTimeSeconds()},v1=invalid"
        };

        Assert.ThrowsAsync<global::Stripe.StripeException>(
            () => _service.StripeWebhook(null!, "{}", signature, CancellationToken.None));
    }

    [Test]
    public void UserjotWebhook_ThrowsInvalidOperationException_WhenConfigurationIsMissing()
    {
        Assert.ThrowsAsync<InvalidOperationException>(
            () => _service.UserjotWebhook(null!, "user-1", "user@example.com", CancellationToken.None));
    }

    [Test]
    public void UserjotWebhook_ThrowsInvalidOperationException_WhenProjectIdIsMissing()
    {
        ApiStartup.Configurations.UserJot = new UserJot
        {
            Secret = "test-secret"
        };

        Assert.ThrowsAsync<InvalidOperationException>(
            () => _service.UserjotWebhook(null!, "user-1", "user@example.com", CancellationToken.None));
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
