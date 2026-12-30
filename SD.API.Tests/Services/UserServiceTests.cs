using SD.API.Core;
using SD.API.Tests.Fakes;
using SD.Common.Core.Types;
using SD.Common.Models.Auth;

namespace SD.API.Tests.Services;

[TestFixture]
public class UserServiceTests
{
    private FakeMainRepository _mainRepository = null!;
    private FakeColdRepository _coldRepository = null!;
    private UserService _service = null!;

    [SetUp]
    public void SetUp()
    {
        ApiStartup.Configurations = new Configurations
        {
            ZeptoMail = new ZeptoMail { ApiKey = "test-api-key" }
        };

        _mainRepository = new FakeMainRepository();
        _coldRepository = new FakeColdRepository();

        var loginService = new LoginService(_coldRepository);
        var eventService = new EventService(_coldRepository);
        var emailService = new EmailService(new StubHttpClientFactory());

        _service = new UserService(_mainRepository, loginService, eventService, emailService);
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    public async Task GetPrincipal_ThrowsInvestigationException_WhenUserIdIsEmpty(string? userId)
    {
        await Assert.ThrowsAsync<InvestigationException>(
            () => _service.GetPrincipal(userId, CancellationToken.None));
    }

    [Test]
    public async Task GetPrincipal_ReturnsNull_WhenPrincipalDoesNotExist()
    {
        var result = await _service.GetPrincipal("user-1", CancellationToken.None);

        Assert.That(result, Is.Null);
    }

    [Test]
    public async Task GetPrincipal_ReturnsPersistedPrincipal()
    {
        await _mainRepository.CreateItemAsync(new AuthPrincipal("user-1"));

        var result = await _service.GetPrincipal("user-1", CancellationToken.None);

        Assert.That(result, Is.Not.Null);
        Assert.That(result!.UserId, Is.EqualTo("user-1"));
    }

    [Test]
    public async Task CreatePrincipal_PersistsPrincipalLoginAndRegistrationEvent()
    {
        var result = await _service.CreatePrincipal(
            "user-1",
            email: "",
            displayName: "Test User",
            platform: "web",
            country: "BR",
            ip: "127.0.0.1",
            CancellationToken.None);

        var principal = await _mainRepository.ReadItemAsync<AuthPrincipal>(
            new MainIdentity(MainType.Principal, "user-1"),
            CancellationToken.None);
        var login = await _coldRepository.ReadItemAsync<AuthLogin>(
            new ColdIdentity(ColdType.Login, "user-1"),
            CancellationToken.None);
        var authEvent = await _coldRepository.ReadItemAsync<AuthEvent>(
            new ColdIdentity(ColdType.Event, "user-1"),
            CancellationToken.None);

        Assert.That(result.UserId, Is.EqualTo("user-1"));
        Assert.That(principal, Is.Not.Null);
        Assert.That(principal!.UserId, Is.EqualTo("user-1"));

        Assert.That(login, Is.Not.Null);
        Assert.That(login!.Accesses, Has.Count.EqualTo(1));
        Assert.That(login.Accesses.Single().Platform, Is.EqualTo("web"));
        Assert.That(login.Accesses.Single().Country, Is.EqualTo("BR"));
        Assert.That(login.Accesses.Single().Ip, Is.EqualTo("127.0.0.1"));

        Assert.That(authEvent, Is.Not.Null);
        Assert.That(authEvent!.Events, Has.Count.EqualTo(1));
        Assert.That(authEvent.Events.Single().Origin, Is.EqualTo("User Registration"));
        Assert.That(authEvent.Events.Single().Description, Is.EqualTo("Terms of use accepted"));
        Assert.That(authEvent.Events.Single().Ip, Is.EqualTo("127.0.0.1"));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    public async Task DeleteUser_ThrowsInvestigationException_WhenUserIdIsEmpty(string? userId)
    {
        await Assert.ThrowsAsync<InvestigationException>(
            () => _service.DeleteUser(userId, deleteClerk: false, CancellationToken.None));
    }

    [Test]
    public async Task DeleteUser_DeletesPrincipalAndRelatedRecords_WhenClerkDeletionIsDisabled()
    {
        await _mainRepository.CreateItemAsync(new AuthPrincipal("user-1"));
        await _mainRepository.CreateItemAsync(new MyProviders("user-1"));
        await _mainRepository.CreateItemAsync(new WatchingList("user-1"));
        await _mainRepository.CreateItemAsync(new WishList("user-1"));

        await _service.DeleteUser("user-1", deleteClerk: false, CancellationToken.None);

        Assert.That(
            await _mainRepository.ReadItemAsync<AuthPrincipal>(
                new MainIdentity(MainType.Principal, "user-1"),
                CancellationToken.None),
            Is.Null);
        Assert.That(
            await _mainRepository.ReadItemAsync<MyProviders>(
                new MainIdentity(MainType.MyProvider, "user-1"),
                CancellationToken.None),
            Is.Null);
        Assert.That(
            await _mainRepository.ReadItemAsync<WatchingList>(
                new MainIdentity(MainType.WatchingList, "user-1"),
                CancellationToken.None),
            Is.Null);
        Assert.That(
            await _mainRepository.ReadItemAsync<WishList>(
                new MainIdentity(MainType.WishList, "user-1"),
                CancellationToken.None),
            Is.Null);
    }

    private sealed class StubHttpClientFactory : IHttpClientFactory
    {
        public HttpClient CreateClient(string name)
        {
            throw new InvalidOperationException("No HTTP request is expected in these tests.");
        }
    }
}
