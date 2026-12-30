using SD.Common.Core.Requests;
using SD.Common.Core.Types;
using SD.API.Repository;

namespace SD.API.Services
{
    internal class WishListService(IMainRepository repo)
    {
        public async Task<WishList?> Get(string userId, CancellationToken cancellationToken)
        {
            return await repo.ReadItemAsync<WishList>(new MainIdentity(MainType.WishList, userId), cancellationToken);
        }

        public async Task<WishList?> AddItem(string userId, string type, WishListItem? item, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(item);

            var obj = await repo.ReadItemAsync<WishList>(new MainIdentity(MainType.WishList, userId), cancellationToken);

            obj ??= new WishList(userId);

            obj.AddItem(type.ParseToEnum<MediaType>(), item);

            return await repo.UpsertItemAsync(obj);
        }

        public async Task<WishList?> RemoveItem(string userId, RemoveRequest? request, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(request);

            var obj = await repo.ReadItemAsync<WishList>(new MainIdentity(MainType.WishList, userId), cancellationToken);

            obj ??= new WishList(userId);

            obj.RemoveItem(request.Param1.ParseToEnum<MediaType>(), request.Param2);

            return await repo.UpsertItemAsync(obj);
        }
    }
}