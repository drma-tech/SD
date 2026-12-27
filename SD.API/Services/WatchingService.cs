using SD.Common.Core.Types;
using System.Linq.Expressions;

namespace SD.API.Services
{
    internal class WatchingService(CosmosMainRepository repo)
    {
        public async Task<IReadOnlyCollection<WatchingList>> ListUsers(Expression<Func<WatchingList, bool>>? predicate, CancellationToken cancellationToken)
        {
            return await repo.Query(MainType.WatchingList, predicate, p => p.Take(100), cancellationToken);
        }
    }
}