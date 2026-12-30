using SD.API.Repository.Core;
using SD.Common.Core.Types;
using System.Linq.Expressions;

namespace SD.API.Repository
{
    public interface IColdRepository : IBaseRepository<ColdDocument, ColdIdentity>
    {
        Task<IReadOnlyCollection<T>> Query<T>(ColdType type, Expression<Func<T, bool>>? predicate, Func<IQueryable<T>, IQueryable<T>>? transform, CancellationToken cancellationToken)
            where T : ColdDocument;
    }
}