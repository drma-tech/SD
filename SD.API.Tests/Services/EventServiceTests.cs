using SD.API.Tests.Fakes;
using SD.Common.Core.Types;
using SD.Common.Models.Auth;

namespace SD.API.Tests.Services;

[TestFixture]
public class EventServiceTests
{
    private FakeColdRepository _repository = null!;
    private EventService _service = null!;

    [SetUp]
    public void SetUp()
    {
        _repository = new FakeColdRepository();
        _service = new EventService(_repository);
    }

    [Test]
    public async Task AddEvent_CreatesEventDocument_WhenItDoesNotExist()
    {
        await _service.AddEvent("user-1", "web", "Signed in", "127.0.0.1", CancellationToken.None);

        var persisted = await _repository.ReadItemAsync<AuthEvent>(
            new ColdIdentity(ColdType.Event, "user-1"), CancellationToken.None);

        Assert.That(persisted, Is.Not.Null);
        Assert.That(persisted!.UserId, Is.EqualTo("user-1"));
        Assert.That(persisted.Events, Has.Count.EqualTo(1));

        var item = persisted.Events.Single();
        Assert.That(item.Origin, Is.EqualTo("web"));
        Assert.That(item.Description, Is.EqualTo("Signed in"));
        Assert.That(item.Ip, Is.EqualTo("127.0.0.1"));
    }

    [Test]
    public async Task AddEvent_AppendsEventToExistingDocument()
    {
        await _service.AddEvent("user-1", "web", "Signed in", "127.0.0.1", CancellationToken.None);
        await _service.AddEvent("user-1", "ios", "Viewed profile", "127.0.0.2", CancellationToken.None);

        var persisted = await _repository.ReadItemAsync<AuthEvent>(
            new ColdIdentity(ColdType.Event, "user-1"), CancellationToken.None);

        Assert.That(persisted, Is.Not.Null);
        Assert.That(persisted!.Events, Has.Count.EqualTo(2));
        Assert.That(persisted.Events.Select(x => x.Origin), Is.EquivalentTo(new[] { "web", "ios" }));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    public void AddEvent_ThrowsInvestigationException_WhenUserIdIsEmpty(string? userId)
    {
        Assert.ThrowsAsync<InvestigationException>(
            () => _service.AddEvent(userId, "web", "Signed in", "127.0.0.1", CancellationToken.None));
    }

    [Test]
    public async Task DeleteEvents_RemovesPersistedDocument()
    {
        await _service.AddEvent("user-1", "web", "Signed in", "127.0.0.1", CancellationToken.None);

        await _service.DeleteEvents("user-1");

        var persisted = await _repository.ReadItemAsync<AuthEvent>(
            new ColdIdentity(ColdType.Event, "user-1"), CancellationToken.None);

        Assert.That(persisted, Is.Null);
    }
}
