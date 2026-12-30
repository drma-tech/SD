using SD.API.Tests.Fakes;
using SD.Common.Core.Requests;
using SD.Common.Enums;
using SD.Common.Models;

namespace SD.API.Tests.Services;

[TestFixture]
public class WishListServiceTests
{
    private FakeMainRepository _repository = null!;
    private WishListService _service = null!;

    [SetUp]
    public void SetUp()
    {
        _repository = new FakeMainRepository();
        _service = new WishListService(_repository);
    }

    [Test]
    public async Task Get_ReturnsNull_WhenWishlistDoesNotExist()
    {
        var result = await _service.Get("user-1", CancellationToken.None);

        Assert.That(result, Is.Null);
    }

    [Test]
    public async Task Get_ReturnsPersistedWishlist()
    {
        var wishlist = new WishList("user-1");
        wishlist.AddItem(MediaType.movie, new WishListItem("movie-1", "Movie", null, 120));
        await _repository.UpsertItemAsync(wishlist);

        var result = await _service.Get("user-1", CancellationToken.None);

        Assert.That(result, Is.Not.Null);
        Assert.That(result!.Movies, Has.Count.EqualTo(1));
        Assert.That(result.Movies.Single().id, Is.EqualTo("movie-1"));
    }

    [Test]
    public async Task AddItem_CreatesWishlistAndPersistsMovie_WhenWishlistDoesNotExist()
    {
        var item = new WishListItem("movie-1", "Movie", "logo.png", 120);

        var result = await _service.AddItem("user-1", "movie", item, CancellationToken.None);

        Assert.That(result, Is.Not.Null);
        Assert.That(result!.Id, Is.EqualTo("WishList:user-1"));
        Assert.That(result.Movies, Has.Count.EqualTo(1));
        Assert.That(result.Movies.Single(), Is.EqualTo(item));

        var persisted = await _repository.ReadItemAsync<WishList>(
            new MainIdentity(MainType.WishList, "user-1"),
            CancellationToken.None);

        Assert.That(persisted, Is.Not.Null);
        Assert.That(persisted!.Movies, Has.Count.EqualTo(1));
        Assert.That(persisted.Movies.Single(), Is.EqualTo(item));
    }

    [Test]
    public async Task AddItem_AddsShowWithoutChangingMovies()
    {
        var wishlist = new WishList("user-1");
        wishlist.AddItem(MediaType.movie, new WishListItem("movie-1", "Movie", null, 120));
        await _repository.UpsertItemAsync(wishlist);

        var show = new WishListItem("show-1", "Show", null, 8);

        var result = await _service.AddItem("user-1", "tv", show, CancellationToken.None);

        Assert.That(result, Is.Not.Null);
        Assert.That(result!.Movies.Select(x => x.id), Is.EqualTo(new[] { "movie-1" }));
        Assert.That(result.Shows.Select(x => x.id), Is.EqualTo(new[] { "show-1" }));
    }

    [Test]
    public async Task AddItem_DoesNotDuplicateAnExistingItem()
    {
        var original = new WishListItem("movie-1", "Original title", null, 120);
        await _service.AddItem("user-1", "movie", original, CancellationToken.None);

        var duplicate = new WishListItem("movie-1", "Updated title", "new-logo.png", 130);
        var result = await _service.AddItem("user-1", "movie", duplicate, CancellationToken.None);

        Assert.That(result, Is.Not.Null);
        Assert.That(result!.Movies, Has.Count.EqualTo(1));
        Assert.That(result.Movies.Single().name, Is.EqualTo("Original title"));
    }

    [Test]
    public async Task RemoveItem_RemovesOnlyTheRequestedMovie()
    {
        var wishlist = new WishList("user-1");
        wishlist.AddItem(MediaType.movie, new WishListItem("movie-1", "Movie", null, 120));
        wishlist.AddItem(MediaType.tv, new WishListItem("show-1", "Show", null, 8));
        await _repository.UpsertItemAsync(wishlist);

        var request = new RemoveRequest { Param1 = "movie", Param2 = "movie-1" };

        var result = await _service.RemoveItem("user-1", request, CancellationToken.None);

        Assert.That(result, Is.Not.Null);
        Assert.That(result!.Movies, Is.Empty);
        Assert.That(result.Shows.Select(x => x.id), Is.EqualTo(new[] { "show-1" }));

        var persisted = await _repository.ReadItemAsync<WishList>(
            new MainIdentity(MainType.WishList, "user-1"),
            CancellationToken.None);

        Assert.That(persisted!.Movies, Is.Empty);
        Assert.That(persisted.Shows, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task RemoveItem_CreatesAnEmptyWishlist_WhenWishlistDoesNotExist()
    {
        var request = new RemoveRequest { Param1 = "movie", Param2 = "movie-1" };

        var result = await _service.RemoveItem("user-1", request, CancellationToken.None);

        Assert.That(result, Is.Not.Null);
        Assert.That(result!.Movies, Is.Empty);
        Assert.That(result.Shows, Is.Empty);

        var persisted = await _repository.ReadItemAsync<WishList>(
            new MainIdentity(MainType.WishList, "user-1"),
            CancellationToken.None);

        Assert.That(persisted, Is.Not.Null);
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

    [Test]
    public void AddItem_ThrowsArgumentException_WhenMediaTypeIsInvalid()
    {
        var item = new WishListItem("movie-1", "Movie", null, 120);

        Assert.ThrowsAsync<ArgumentException>(
            () => _service.AddItem("user-1", "invalid", item, CancellationToken.None));
    }
}
