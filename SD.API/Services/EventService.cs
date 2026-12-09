using SD.Common.Core.Types;
using SD.Common.Models.Auth;

namespace SD.API.Services
{
    internal static class EventService
    {
        public static async Task AddEvent(CosmosColdRepository repo, string? userId, string? source, string? description, string? ip, CancellationToken cancellationToken)
        {
            if (userId.Empty()) throw new InvestigationException("UserId is empty");

            var doc = await repo.ReadItemAsync<AuthEvent>(new ColdIdentity(ColdType.Event, userId), cancellationToken);

            doc ??= new AuthEvent(userId);

            doc.Events.Add(new EventItem(source, description, ip));

            await repo.UpsertItemAsync(doc);
        }

        public static async Task DeleteEvents(CosmosColdRepository repo, string? userId)
        {
            await repo.DeleteItemAsync<AuthEvent>(new ColdIdentity(ColdType.Event, userId));
        }
    }
}