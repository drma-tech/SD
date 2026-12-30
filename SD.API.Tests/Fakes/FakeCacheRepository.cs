using SD.API.Repository;
using SD.Common.Core.Models;

namespace SD.API.Tests.Fakes;

public sealed class FakeCacheRepository : InMemoryRepository<CacheDocument, CacheIdentity>, ICacheRepository
{
}
