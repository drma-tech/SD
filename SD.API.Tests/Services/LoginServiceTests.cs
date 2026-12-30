using SD.API.Tests.Fakes;
using SD.Common.Core.Types;
using SD.Common.Models.Auth;

namespace SD.API.Tests.Services;

[TestFixture]
public class LoginServiceTests
{
    private FakeColdRepository _repository = null!;
    private LoginService _service = null!;

    [SetUp]
    public void SetUp()
    {
        _repository = new FakeColdRepository();
        _service = new LoginService(_repository);
    }

    [Test]
    public void GetLogin_ThrowsInvestigationException_WhenUserIdIsEmpty()
    {
        Assert.ThrowsAsync<InvestigationException>(
            () => _service.GetLogin("", CancellationToken.None));
    }

    [Test]
    public async Task GetLogin_ReturnsNull_WhenLoginDoesNotExist()
    {
        var result = await _service.GetLogin("user-1", CancellationToken.None);

        Assert.That(result, Is.Null);
    }

    [Test]
    public async Task GetLogin_ReturnsPersistedLogin()
    {
        var login = new AuthLogin("user-1");
        login.Accesses.Add(new Access
        {
            Date = DateTimeOffset.UtcNow.AddHours(-2),
            Platform = "web",
            Ip = "127.0.0.1",
            Country = "US"
        });
        await _repository.UpsertItemAsync(login);

        var result = await _service.GetLogin("user-1", CancellationToken.None);

        Assert.That(result, Is.Not.Null);
        Assert.That(result!.Accesses, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task AddLogin_CreatesLoginAndPersistsAccess_WhenLoginDoesNotExist()
    {
        await _service.AddLogin("user-1", "ios", "BR", "127.0.0.1", CancellationToken.None);

        var persisted = await _repository.ReadItemAsync<AuthLogin>(
            new ColdIdentity(ColdType.Login, "user-1"), CancellationToken.None);

        Assert.That(persisted, Is.Not.Null);
        Assert.That(persisted!.UserId, Is.EqualTo("user-1"));
        Assert.That(persisted.Accesses, Has.Count.EqualTo(1));

        var access = persisted.Accesses.Single();
        Assert.That(access.Platform, Is.EqualTo("ios"));
        Assert.That(access.Country, Is.EqualTo("BR"));
        Assert.That(access.Ip, Is.EqualTo("127.0.0.1"));
    }

    [Test]
    public async Task AddLogin_DoesNotAddAccess_WhenLastAccessWasLessThanOneHourAgo()
    {
        var login = new AuthLogin("user-1");
        login.Accesses.Add(new Access
        {
            Date = DateTimeOffset.UtcNow.AddMinutes(-10),
            Platform = "web",
            Ip = "127.0.0.1",
            Country = "US"
        });
        await _repository.UpsertItemAsync(login);

        await _service.AddLogin("user-1", "ios", "BR", "127.0.0.2", CancellationToken.None);

        var persisted = await _repository.ReadItemAsync<AuthLogin>(
            new ColdIdentity(ColdType.Login, "user-1"), CancellationToken.None);

        Assert.That(persisted, Is.Not.Null);
        Assert.That(persisted!.Accesses, Has.Count.EqualTo(1));
        Assert.That(persisted.Accesses.Single().Platform, Is.EqualTo("web"));
    }

    [Test]
    public async Task AddLogin_AddsAccessAndRemovesEntriesOlderThanSixMonths()
    {
        var login = new AuthLogin("user-1");
        login.Accesses.Add(new Access
        {
            Date = DateTimeOffset.UtcNow.AddMonths(-7),
            Platform = "old",
            Ip = "127.0.0.1",
            Country = "US"
        });
        login.Accesses.Add(new Access
        {
            Date = DateTimeOffset.UtcNow.AddHours(-2),
            Platform = "web",
            Ip = "127.0.0.2",
            Country = "US"
        });
        await _repository.UpsertItemAsync(login);

        await _service.AddLogin("user-1", "ios", "BR", "127.0.0.3", CancellationToken.None);

        var persisted = await _repository.ReadItemAsync<AuthLogin>(
            new ColdIdentity(ColdType.Login, "user-1"), CancellationToken.None);

        Assert.That(persisted, Is.Not.Null);
        Assert.That(persisted!.Accesses, Has.Count.EqualTo(2));
        Assert.That(persisted.Accesses.All(x => x.Platform != "old"), Is.True);
        Assert.That(persisted.Accesses.Any(x => x.Platform == "ios"), Is.True);
    }

    [Test]
    public async Task ListUsers_AppliesPredicate()
    {
        var first = new AuthLogin("user-1");
        var second = new AuthLogin("user-2");
        await _repository.UpsertItemAsync(first);
        await _repository.UpsertItemAsync(second);

        var result = await _service.ListUsers(x => x.UserId == "user-2", CancellationToken.None);

        Assert.That(result, Has.Count.EqualTo(1));
        Assert.That(result.Single().UserId, Is.EqualTo("user-2"));
    }

    [Test]
    public async Task DeleteLogins_RemovesPersistedDocument()
    {
        await _service.AddLogin("user-1", "web", "US", "127.0.0.1", CancellationToken.None);

        await _service.DeleteLogins("user-1");

        var persisted = await _repository.ReadItemAsync<AuthLogin>(
            new ColdIdentity(ColdType.Login, "user-1"), CancellationToken.None);

        Assert.That(persisted, Is.Null);
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    public void AddLogin_ThrowsInvestigationException_WhenUserIdIsEmpty(string? userId)
    {
        Assert.ThrowsAsync<InvestigationException>(
            () => _service.AddLogin(userId, "web", "US", "127.0.0.1", CancellationToken.None));
    }
}
