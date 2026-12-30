using SD.Common.Core.Types;
using SD.Common.Models.Auth;
using System.Linq.Expressions;
using SD.API.Repository;

namespace SD.API.Services
{
    internal class LoginService(IColdRepository repo)
    {
        public async Task<AuthLogin?> GetLogin(string? userId, CancellationToken cancellationToken)
        {
            if (userId.Empty()) throw new InvestigationException("UserId is empty");

            return await repo.ReadItemAsync<AuthLogin>(new ColdIdentity(ColdType.Login, userId), cancellationToken);
        }

        public async Task AddLogin(string? userId, string? platform, string? country, string? ip, CancellationToken cancellationToken)
        {
            if (userId.Empty()) throw new InvestigationException("UserId is empty");

            var login = await repo.ReadItemAsync<AuthLogin>(new ColdIdentity(ColdType.Login, userId), cancellationToken);
            var now = DateTimeOffset.UtcNow;

            login ??= new AuthLogin(userId);

            var minInterval = TimeSpan.FromHours(1);
            var lastAccess = login.Accesses.OrderByDescending(a => a.Date).FirstOrDefault();

            if (lastAccess != null && now - lastAccess.Date < minInterval)
            {
                return;
            }

            var cutoff = DateTimeOffset.UtcNow.AddMonths(-6); //Keep access history for the last 6 months (required by law)

            login.Accesses = new HashSet<Access>([.. login.Accesses
                .Where(a => a.Date >= cutoff)
                .Union([new Access { Date = now, Platform = platform, Ip = ip, Country = country }]),
             ]);

            await repo.UpsertItemAsync(login);
        }

        public async Task<IReadOnlyCollection<AuthLogin>> ListUsers(Expression<Func<AuthLogin, bool>>? predicate, CancellationToken cancellationToken)
        {
            return await repo.Query(ColdType.Login, predicate, p => p.Take(100), cancellationToken);
        }

        public async Task DeleteLogins(string? userId)
        {
            await repo.DeleteItemAsync<AuthLogin>(new ColdIdentity(ColdType.Login, userId));
        }
    }
}