using SD.API.Repository;
using SD.Common.Core.Models;
using SD.Common.Core.Types;
using System.Linq.Expressions;

namespace SD.API.Tests.Fakes;

public sealed class FakeColdRepository : InMemoryRepository<ColdDocument, ColdIdentity>, IColdRepository
{
    public Task<IReadOnlyCollection<T>> Query<T>(
        ColdType type,
        Expression<Func<T, bool>>? predicate,
        Func<IQueryable<T>, IQueryable<T>>? transform,
        CancellationToken cancellationToken)
        where T : ColdDocument
    {
        cancellationToken.ThrowIfCancellationRequested();

        IQueryable<T> query = QueryItems<T>().Where(item => item.Type == type);

        if (predicate is not null)
        {
            query = query.Where(predicate);
        }

        if (transform is not null)
        {
            query = transform(query);
        }

        return Task.FromResult<IReadOnlyCollection<T>>(query.ToArray());
    }
}
