using SD.Common.Core.Requests;
using SD.Common.Core.Types;
using SD.API.Repository;

namespace SD.API.Services
{
    internal class MyProvidersService(IMainRepository repo)
    {
        public async Task<MyProviders?> Get(string userId, CancellationToken cancellationToken)
        {
            return await repo.ReadItemAsync<MyProviders>(new MainIdentity(MainType.MyProvider, userId), cancellationToken);
        }

        public async Task<MyProviders?> Add(string userId, MyProvidersItem item, CancellationToken cancellationToken)
        {
            var obj = await repo.ReadItemAsync<MyProviders>(new MainIdentity(MainType.MyProvider, userId), cancellationToken);

            obj ??= new MyProviders(userId);

            obj.AddItem(new HashSet<MyProvidersItem>([item]));

            return await repo.UpsertItemAsync(obj);
        }

        public async Task<MyProviders?> Update(MyProviders body, CancellationToken cancellationToken)
        {
            return await repo.UpsertItemAsync(body);
        }

        public async Task<MyProviders?> RemoveItem(string userId, RemoveRequest? request, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(request);

            var obj = await repo.ReadItemAsync<MyProviders>(new MainIdentity(MainType.MyProvider, userId), cancellationToken);

            obj ??= new MyProviders(userId);

            obj.RemoveItem(request.Param1);

            return await repo.UpsertItemAsync(obj);
        }
    }
}