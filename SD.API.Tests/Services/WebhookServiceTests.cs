using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using Azure.Core.Serialization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using SD.API.Core;
using SD.API.Tests.Fakes;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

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

        _service = new WebhookService(new StubHostEnvironment(), mainRepository, eventService, userService, loginService);
    }

    [Test]
    public async Task AppleWebhook_ThrowsInvestigationException_WhenSignedPayloadIsMissing()
    {
        var body = new Dictionary<string, string>();

        await Assert.ThrowsAsync<InvestigationException>(() => _service.AppleWebhook(body, null, CancellationToken.None));
    }

    [Test]
    public async Task AppleWebhook_ThrowsInvestigationException_WhenAppleConfigurationIsMissing()
    {
        var body = new Dictionary<string, string>
        {
            ["signedPayload"] = "invalid-payload"
        };

        await Assert.ThrowsAsync<InvestigationException>(() => _service.AppleWebhook(body, null, CancellationToken.None));
    }

    [Test]
    public async Task StripeWebhook_ThrowsInvestigationException_WhenSignatureIsMissing()
    {
        await Assert.ThrowsAsync<InvestigationException>(() => _service.StripeWebhook(null!, "{}", null, null, CancellationToken.None));
    }

    [Test]
    public async Task StripeWebhook_ThrowsInvestigationException_WhenSigningSecretIsMissing()
    {
        var signature = new[]
        {
            $"t={DateTimeOffset.UtcNow.ToUnixTimeSeconds()},v1=invalid"
        };

        await Assert.ThrowsAsync<InvestigationException>(() => _service.StripeWebhook(null!, "{}", null, signature, CancellationToken.None));
    }

    [Test]
    public async Task StripeWebhook_ThrowsStripeException_WhenSignatureIsInvalid()
    {
        ApiStartup.Configurations.Stripe = new SD.API.Core.Stripe
        {
            SigningSecret = "whsec_test"
        };

        var signature = new[]
        {
            $"t={DateTimeOffset.UtcNow.ToUnixTimeSeconds()},v1=invalid"
        };

        await Assert.ThrowsAsync<global::Stripe.StripeException>(() => _service.StripeWebhook(null!, "{}", null, signature, CancellationToken.None));
    }

    [Test]
    public async Task UserjotWebhook_ThrowsInvalidOperationException_WhenConfigurationIsMissing()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() => _service.UserjotWebhook(null!, "user-1", "user@example.com", CancellationToken.None));
    }

    [Test]
    public async Task UserjotWebhook_ReturnsSignedIdentityResponse_WhenConfigurationIsValid()
    {
        const string projectId = "project-1";
        const string secret = "test-secret";
        const string userId = "user-1";
        const string userEmail = "user@example.com";

        ApiStartup.Configurations.UserJot = new UserJot
        {
            ProjectId = projectId,
            Secret = secret
        };

        var factory = new FakeHttpResponseFactory();

        var response = await _service.UserjotWebhook(factory, userId, userEmail, CancellationToken.None);

        Assert.That(response, Is.SameAs(factory.Response));
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(response.Headers.TryGetValues("Cache-Control", out var cacheControl), Is.True);
        Assert.That(cacheControl, Does.Contain("no-store"));
        Assert.That(response.Headers.TryGetValues("Pragma", out var pragma), Is.True);
        Assert.That(pragma, Does.Contain("no-cache"));

        response.Body.Position = 0;
        using var document = await JsonDocument.ParseAsync(response.Body);
        var token = document.RootElement.GetProperty("token").GetString();

        Assert.That(token, Is.Not.Null);

        var parts = token!.Split('.');
        Assert.That(parts, Has.Length.EqualTo(3));

        using var payload = JsonDocument.Parse(DecodeBase64Url(parts[1]));
        var claims = payload.RootElement;

        Assert.That(claims.GetProperty("sub").GetString(), Is.EqualTo(userId));
        Assert.That(claims.GetProperty("iss").GetString(), Is.EqualTo(projectId));
        Assert.That(claims.GetProperty("aud").GetString(), Is.EqualTo("userjot"));
        Assert.That(claims.GetProperty("email").GetString(), Is.EqualTo(userEmail));

        var issuedAt = claims.GetProperty("iat").GetInt64();
        var expiresAt = claims.GetProperty("exp").GetInt64();
        Assert.That(expiresAt - issuedAt, Is.EqualTo(TimeSpan.FromMinutes(10).TotalSeconds));

        var signingInput = $"{parts[0]}.{parts[1]}";
        var expectedSignature = EncodeBase64Url(
            HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.ASCII.GetBytes(signingInput)));
        Assert.That(parts[2], Is.EqualTo(expectedSignature));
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

    private static byte[] DecodeBase64Url(string value)
    {
        var padded = value.Replace('-', '+').Replace('_', '/');
        padded = padded.PadRight(padded.Length + (4 - padded.Length % 4) % 4, '=');
        return Convert.FromBase64String(padded);
    }

    private static string EncodeBase64Url(byte[] value)
    {
        return Convert.ToBase64String(value).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    private sealed class FakeHttpResponseFactory : IHttpResponseFactory
    {
        public FakeHttpResponseData? Response { get; private set; }

        public async Task<HttpResponseData> CreateResponse(HttpStatusCode status, string? message, CancellationToken cancellationToken)
        {
            Response = new FakeHttpResponseData { StatusCode = status };
            if (!string.IsNullOrWhiteSpace(message)) await Response.WriteStringAsync(message, cancellationToken);
            return Response;
        }

        public async Task<HttpResponseData> CreateJsonResponse(HttpStatusCode status, object value, IReadOnlyDictionary<string, string>? headers, CancellationToken cancellationToken)
        {
            Response = new FakeHttpResponseData { StatusCode = status };
            if (headers is not null)
            {
                foreach (var header in headers) Response.Headers.Add(header.Key, header.Value);
            }
            await Response.WriteAsJsonAsync(value, cancellationToken);
            return Response;
        }
    }

    private sealed class FakeHttpResponseData : HttpResponseData
    {
        public FakeHttpResponseData() : base(new FakeFunctionContext()) { }
        public override HttpStatusCode StatusCode { get; set; }
        public override HttpHeadersCollection Headers { get; set; } = new();
        public override Stream Body { get; set; } = new MemoryStream();
        public override HttpCookies Cookies => null!;
    }

    private sealed class FakeFunctionContext : FunctionContext
    {
        public override string InvocationId => "test-invocation";
        public override string FunctionId => "test-function";
        public override TraceContext TraceContext => null!;
        public override BindingContext BindingContext => null!;
        public override RetryContext RetryContext => null!;
        public override IServiceProvider InstanceServices { get; set; } = new ServiceCollection()
            .Configure<WorkerOptions>(options => options.Serializer = new JsonObjectSerializer())
            .BuildServiceProvider();
        public override FunctionDefinition FunctionDefinition => null!;
        public override IDictionary<object, object> Items { get; set; } = new Dictionary<object, object>();
        public override IInvocationFeatures Features => null!;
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