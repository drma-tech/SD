using SD.API.Repository.Core;
using SD.Common.Core.Types;
using System.Linq.Expressions;

namespace SD.API.Repository
{
    public interface IMainRepository : IBaseRepository<MainDocument, MainIdentity>
    {
        Task<IReadOnlyCollection<T>> Query<T>(MainType type, Expression<Func<T, bool>>? predicate, Func<IQueryable<T>, IQueryable<T>>? transform, CancellationToken cancellationToken)
            where T : MainDocument;
    }
}