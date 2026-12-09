using SD.Common.Core.Requests;
using SD.WEB.Api.Core;
using System.Text.Json.Serialization.Metadata;

namespace SD.WEB.Api.Modules.Cosmos.Authenticated;

public class MyProvidersApi(IHttpClientFactory factory) : ApiCosmos<MyProviders>(factory, ApiType.Authenticated, "my-providers", [], ApiContext.Default.MyProviders)
{
    public async Task<MyProviders?> Get(RenderControlState<MyProviders?>[] states, CancellationToken cancellationToken)
    {
        return await GetAsync("my-providers", setNewVersion: false, states, cancellationToken);
    }

    public async Task<MyProviders?> Add(MyProviders? obj, MyProvidersItem? item, RenderControlState<MyProviders?>[] states, AccountProduct? product, JsonTypeInfo<MyProvidersItem?> requestTypeInfo, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(item);
        SubscriptionHelper.ValidateFavoriteProviders(product, (obj?.Items.Count ?? 0) + 1);

        return await PostAsync("my-providers/add", item, requestTypeInfo, states, cancellationToken);
    }

    public async Task<MyProviders?> Update(MyProviders? obj, RenderControlState<MyProviders?>[] states, AccountProduct? product, bool validatePlan, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(obj);
        if (validatePlan) SubscriptionHelper.ValidateFavoriteProviders(product, obj.Items.Count + 1);

        return await PostAsync("my-providers/update", obj, states, cancellationToken);
    }

    public async Task<MyProviders?> Remove(string? id, RenderControlState<MyProviders?>[] states, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(id);

        var request = new RemoveRequest() { Param1 = id };

        return await PostAsync($"base/remove/my-providers", request, ApiContext.Default.RemoveRequest, states: states, cancellationToken);
    }
}