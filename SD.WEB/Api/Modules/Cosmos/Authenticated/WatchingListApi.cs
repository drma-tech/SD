using SD.Common.Core.Requests;
using SD.WEB.Api.Core;

namespace SD.WEB.Api.Modules.Cosmos.Authenticated;

public class WatchingListApi(IHttpClientFactory factory) : ApiCosmos<WatchingList>(factory, ApiType.Authenticated, "watchinglist", [], ApiContext.Default.WatchingList)
{
    public async Task<WatchingList?> Get(RenderControlState<WatchingList?>[] states, CancellationToken cancellationToken)
    {
        return await GetAsync("watchinglist/get", setNewVersion: false, states, cancellationToken);
    }

    public async Task<WatchingList?> Add(MediaType? mediaType, WatchingList? obj, WatchingListItem? item, AccountProduct? product, CancellationToken cancellationToken)
    {
        if (!mediaType.HasValue)
        {
            throw new ArgumentNullException(nameof(mediaType));
        }

        ArgumentNullException.ThrowIfNull(item);
        SubscriptionHelper.ValidateWatching(product, (obj?.Items(mediaType).Count ?? 0) + 1);

        return await PostAsync($"watchinglist/add/{mediaType}", item, ApiContext.Default.WatchingListItem, states: [], cancellationToken);
    }

    public async Task<WatchingList?> Remove(MediaType? mediaType, string? collectionId, string? tmdbId = "null", CancellationToken cancellationToken = default)
    {
        if (!mediaType.HasValue)
        {
            throw new ArgumentNullException(nameof(mediaType));
        }

        ArgumentNullException.ThrowIfNull(collectionId);

        var request = new RemoveRequest() { Param1 = mediaType.ToString()!, Param2 = collectionId, Param3 = tmdbId };

        return await PostAsync($"base/remove/watchinglist", request, ApiContext.Default.RemoveRequest, states: [], cancellationToken);
    }
}