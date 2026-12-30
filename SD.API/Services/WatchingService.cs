using SD.Common.Core.Requests;
using SD.Common.Core.Types;
using System.Linq.Expressions;
using SD.API.Repository;

namespace SD.API.Services
{
    internal class WatchingService(IMainRepository repo)
    {
        public async Task<WatchingList?> Get(string userId, CancellationToken cancellationToken)
        {
            return await repo.ReadItemAsync<WatchingList>(new MainIdentity(MainType.WatchingList, userId), cancellationToken);
        }

        public async Task<IReadOnlyCollection<WatchingList>> ListUsers(Expression<Func<WatchingList, bool>>? predicate, CancellationToken cancellationToken)
        {
            return await repo.Query(MainType.WatchingList, predicate, p => p.Take(100), cancellationToken);
        }

        public async Task<WatchingList?> AddItem(string userId, string mediaType, WatchingListItem? item, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(item);

            var obj = await repo.ReadItemAsync<WatchingList>(new MainIdentity(MainType.WatchingList, userId), cancellationToken);

            obj ??= new WatchingList(userId);

            obj.AddItem(mediaType.ParseToEnum<MediaType>(), item);

            return await repo.UpsertItemAsync(obj);
        }

        public async Task<WatchingList?> RemoveItem(string userId, RemoveRequest? request, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(request);

            var obj = await repo.ReadItemAsync<WatchingList>(new MainIdentity(MainType.WatchingList, userId), cancellationToken);

            obj ??= new WatchingList(userId);

            obj.RemoveItem(request.Param1.ParseToEnum<MediaType>(), request.Param2, string.Equals(request.Param3, "null", StringComparison.OrdinalIgnoreCase) ? null : request.Param3);

            return await repo.UpsertItemAsync(obj);
        }
    }
}