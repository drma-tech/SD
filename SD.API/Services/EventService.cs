using SD.Common.Core.Types;
using SD.Common.Models.Auth;

namespace SD.API.Services
{
    internal class EventService(CosmosColdRepository repo)
    {
        public async Task AddEvent(string? userId, string? source, string? description, string? ip, CancellationToken cancellationToken)
        {
            if (userId.Empty()) throw new InvestigationException("UserId is empty");

            var doc = await repo.ReadItemAsync<AuthEvent>(new ColdIdentity(ColdType.Event, userId), cancellationToken);

            doc ??= new AuthEvent(userId);

            doc.Events.Add(new EventItem(source, description, ip));

            await repo.UpsertItemAsync(doc);
        }

        public async Task DeleteEvents(string? userId)
        {
            await repo.DeleteItemAsync<AuthEvent>(new ColdIdentity(ColdType.Event, userId));
        }
    }
}