using SD.Common.Core.Types;
using SD.Common.Models.Auth;

namespace SD.API.Services
{
    internal static class LoginService
    {
        public static async Task AddLogin(CosmosColdRepository repo, string? userId, string? platform, string? country, string? ip, CancellationToken cancellationToken)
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

        public static async Task DeleteLogins(CosmosColdRepository repo, string? userId)
        {
            await repo.DeleteItemAsync<AuthLogin>(new ColdIdentity(ColdType.Login, userId));
        }
    }
}