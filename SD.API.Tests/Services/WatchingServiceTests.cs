using SD.API.Tests.Fakes;
using SD.Common.Core.Requests;
using SD.Common.Core.Types;

namespace SD.API.Tests.Services;

[TestFixture]
public class WatchingServiceTests
{
    private FakeMainRepository _repository = null!;
    private WatchingService _service = null!;

    [SetUp]
    public void SetUp()
    {
        _repository = new FakeMainRepository();
        _service = new WatchingService(_repository);
    }

    [Test]
    public async Task Get_ReturnsNull_WhenListDoesNotExist()
    {
        var result = await _service.Get("user-1", CancellationToken.None);

        Assert.That(result, Is.Null);
    }

    [Test]
    public async Task Get_ReturnsPersistedList()
    {
        var list = CreateList("user-1", CreateCollection("collection-1", "Episode 1", "Episode 2"));
        await _repository.UpsertItemAsync(list);

        var result = await _service.Get("user-1", CancellationToken.None);

        Assert.That(result, Is.Not.Null);
        Assert.That(result!.Movies, Has.Count.EqualTo(1));
        Assert.That(result.Movies.Single().watched, Is.EquivalentTo(new[] { "Episode 1", "Episode 2" }));
    }

    [Test]
    public async Task AddItem_CreatesListAndPersistsCollection_WhenListDoesNotExist()
    {
        var collection = CreateCollection("collection-1", "Episode 1");

        var result = await _service.AddItem("user-1", "movie", collection, CancellationToken.None);

        Assert.That(result, Is.Not.Null);
        Assert.That(result!.Movies, Has.Count.EqualTo(1));
        Assert.That(result.Movies.Single(), Is.EqualTo(collection));

        var persisted = await _repository.ReadItemAsync<WatchingList>(
            new MainIdentity(MainType.WatchingList, "user-1"), CancellationToken.None);

        Assert.That(persisted, Is.Not.Null);
        Assert.That(persisted!.Movies.Single().watched, Is.EquivalentTo(new[] { "Episode 1" }));
    }

    [Test]
    public async Task AddItem_MergesWatchedItems_WhenCollectionAlreadyExists()
    {
        var existing = CreateCollection("collection-1", "Episode 1");
        var list = CreateList("user-1", existing);
        await _repository.UpsertItemAsync(list);

        var updated = CreateCollection("collection-1", "Episode 2");
        updated.maxItems = 12;

        var result = await _service.AddItem("user-1", "movie", updated, CancellationToken.None);

        Assert.That(result, Is.Not.Null);
        Assert.That(result!.Movies, Has.Count.EqualTo(1));
        Assert.That(result.Movies.Single().watched, Is.EquivalentTo(new[] { "Episode 1", "Episode 2" }));
        Assert.That(result.Movies.Single().maxItems, Is.EqualTo(12));
    }

    [Test]
    public async Task AddItem_KeepsMoviesAndShowsSeparate()
    {
        var list = CreateList("user-1", CreateCollection("movie-1", "1"));
        await _repository.UpsertItemAsync(list);

        var result = await _service.AddItem("user-1", "tv", CreateCollection("show-1", "S1E1"), CancellationToken.None);

        Assert.That(result, Is.Not.Null);
        Assert.That(result!.Movies.Select(x => x.id), Is.EquivalentTo(new[] { "movie-1" }));
        Assert.That(result.Shows.Select(x => x.id), Is.EquivalentTo(new[] { "show-1" }));
    }

    [Test]
    public async Task RemoveItem_RemovesOnlyRequestedWatchedItem()
    {
        var list = CreateList("user-1", CreateCollection("collection-1", "Episode 1", "Episode 2"));
        await _repository.UpsertItemAsync(list);

        var request = new RemoveRequest { Param1 = "movie", Param2 = "collection-1", Param3 = "Episode 1" };

        var result = await _service.RemoveItem("user-1", request, CancellationToken.None);

        Assert.That(result, Is.Not.Null);
        Assert.That(result!.Movies, Has.Count.EqualTo(1));
        Assert.That(result.Movies.Single().watched, Is.EquivalentTo(new[] { "Episode 2" }));

        var persisted = await _repository.ReadItemAsync<WatchingList>(
            new MainIdentity(MainType.WatchingList, "user-1"), CancellationToken.None);

        Assert.That(persisted!.Movies.Single().watched, Is.EquivalentTo(new[] { "Episode 2" }));
    }

    [Test]
    public async Task RemoveItem_RemovesCollection_WhenNoWatchedItemsRemain()
    {
        var list = CreateList("user-1", CreateCollection("collection-1", "Episode 1"));
        await _repository.UpsertItemAsync(list);

        var request = new RemoveRequest { Param1 = "movie", Param2 = "collection-1", Param3 = "Episode 1" };

        var result = await _service.RemoveItem("user-1", request, CancellationToken.None);

        Assert.That(result, Is.Not.Null);
        Assert.That(result!.Movies, Is.Empty);
    }

    [Test]
    public async Task RemoveItem_ClearsCollection_WhenItemIdIsNullLiteral()
    {
        var list = CreateList("user-1", CreateCollection("collection-1", "Episode 1", "Episode 2"));
        await _repository.UpsertItemAsync(list);

        var request = new RemoveRequest { Param1 = "movie", Param2 = "collection-1", Param3 = "null" };

        var result = await _service.RemoveItem("user-1", request, CancellationToken.None);

        Assert.That(result, Is.Not.Null);
        Assert.That(result!.Movies, Is.Empty);
    }

    [Test]
    public void AddItem_ThrowsArgumentNullException_WhenItemIsNull()
    {
        Assert.ThrowsAsync<ArgumentNullException>(
            () => _service.AddItem("user-1", "movie", null, CancellationToken.None));
    }

    [Test]
    public void RemoveItem_ThrowsArgumentNullException_WhenRequestIsNull()
    {
        Assert.ThrowsAsync<ArgumentNullException>(
            () => _service.RemoveItem("user-1", null, CancellationToken.None));
    }

    private static WatchingList CreateList(string userId, params WatchingListItem[] items)
    {
        var list = new WatchingList(userId);
        foreach (var item in items)
        {
            list.AddItem(MediaType.movie, item);
        }

        return list;
    }

    private static WatchingListItem CreateCollection(string id, params string[] watched)
    {
        return new WatchingListItem(id, "Collection", null, 10, new HashSet<string>(watched));
    }
}
