using SD.API.Tests.Fakes;
using SD.Common.Core.Requests;
using SD.Common.Core.Types;

namespace SD.API.Tests.Services;

[TestFixture]
public class MyProvidersServiceTests
{
    private FakeMainRepository _repository = null!;
    private MyProvidersService _service = null!;

    [SetUp]
    public void SetUp()
    {
        _repository = new FakeMainRepository();
        _service = new MyProvidersService(_repository);
    }

    [Test]
    public async Task Get_ReturnsNull_WhenProvidersDoNotExist()
    {
        var result = await _service.Get("user-1", CancellationToken.None);

        Assert.That(result, Is.Null);
    }

    [Test]
    public async Task Get_ReturnsPersistedProviders()
    {
        var providers = CreateProviders("user-1", CreateProvider("netflix", "Netflix"));
        await _repository.UpsertItemAsync(providers);

        var result = await _service.Get("user-1", CancellationToken.None);

        Assert.That(result, Is.Not.Null);
        Assert.That(result!.Items, Has.Count.EqualTo(1));
        Assert.That(result.Items.Single().id, Is.EqualTo("netflix"));
    }

    [Test]
    public async Task Add_CreatesProvidersAndPersistsItem_WhenDocumentDoesNotExist()
    {
        var provider = CreateProvider("netflix", "Netflix");

        var result = await _service.Add("user-1", provider, CancellationToken.None);

        Assert.That(result, Is.Not.Null);
        Assert.That(result!.Items, Has.Count.EqualTo(1));
        Assert.That(result.Items.Single(), Is.EqualTo(provider));

        var persisted = await _repository.ReadItemAsync<MyProviders>(
            new MainIdentity(MainType.MyProvider, "user-1"), CancellationToken.None);

        Assert.That(persisted, Is.Not.Null);
        Assert.That(persisted!.Items.Single().id, Is.EqualTo("netflix"));
    }

    [Test]
    public async Task Add_DoesNotDuplicateExistingProvider()
    {
        await _service.Add("user-1", CreateProvider("netflix", "Netflix"), CancellationToken.None);

        var result = await _service.Add("user-1", CreateProvider("netflix", "Updated Netflix"), CancellationToken.None);

        Assert.That(result, Is.Not.Null);
        Assert.That(result!.Items, Has.Count.EqualTo(1));
        Assert.That(result.Items.Single().name, Is.EqualTo("Netflix"));
    }

    [Test]
    public async Task Add_PreservesExistingProviders()
    {
        await _service.Add("user-1", CreateProvider("netflix", "Netflix"), CancellationToken.None);

        var result = await _service.Add("user-1", CreateProvider("prime", "Prime Video"), CancellationToken.None);

        Assert.That(result, Is.Not.Null);
        Assert.That(result!.Items.Select(x => x.id), Is.EquivalentTo(new[] { "netflix", "prime" }));
    }

    [Test]
    public async Task Update_PersistsProvidedDocument()
    {
        var providers = CreateProviders("user-1", CreateProvider("netflix", "Netflix"));
        providers.Items.Add(CreateProvider("prime", "Prime Video"));

        var result = await _service.Update(providers, CancellationToken.None);

        Assert.That(result, Is.SameAs(providers));

        var persisted = await _repository.ReadItemAsync<MyProviders>(
            new MainIdentity(MainType.MyProvider, "user-1"), CancellationToken.None);

        Assert.That(persisted, Is.Not.Null);
        Assert.That(persisted!.Items.Select(x => x.id), Is.EquivalentTo(new[] { "netflix", "prime" }));
    }

    [Test]
    public async Task RemoveItem_RemovesOnlyRequestedProvider()
    {
        var providers = CreateProviders(
            "user-1",
            CreateProvider("netflix", "Netflix"),
            CreateProvider("prime", "Prime Video"));
        await _repository.UpsertItemAsync(providers);

        var result = await _service.RemoveItem(
            "user-1",
            new RemoveRequest { Param1 = "netflix" },
            CancellationToken.None);

        Assert.That(result, Is.Not.Null);
        Assert.That(result!.Items.Select(x => x.id), Is.EquivalentTo(new[] { "prime" }));

        var persisted = await _repository.ReadItemAsync<MyProviders>(
            new MainIdentity(MainType.MyProvider, "user-1"), CancellationToken.None);

        Assert.That(persisted!.Items.Select(x => x.id), Is.EquivalentTo(new[] { "prime" }));
    }

    [Test]
    public async Task RemoveItem_CreatesEmptyDocument_WhenProvidersDoNotExist()
    {
        var result = await _service.RemoveItem(
            "user-1",
            new RemoveRequest { Param1 = "netflix" },
            CancellationToken.None);

        Assert.That(result, Is.Not.Null);
        Assert.That(result!.Items, Is.Empty);
    }

    [Test]
    public void RemoveItem_ThrowsArgumentNullException_WhenRequestIsNull()
    {
        Assert.ThrowsAsync<ArgumentNullException>(
            () => _service.RemoveItem("user-1", null, CancellationToken.None));
    }

    private static MyProviders CreateProviders(string userId, params MyProvidersItem[] items)
    {
        var providers = new MyProviders(userId);
        foreach (var item in items)
        {
            providers.Items.Add(item);
        }

        return providers;
    }

    private static MyProvidersItem CreateProvider(string id, string name)
    {
        return new MyProvidersItem { id = id, name = name, region = Country.BR };
    }
}
