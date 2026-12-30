namespace SD.API.Tests.Fakes;

public sealed class FakeCacheRepository : InMemoryRepository<CacheDocument, CacheIdentity>, ICacheRepository
{
}