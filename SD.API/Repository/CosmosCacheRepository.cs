using Microsoft.Azure.Cosmos;
using Microsoft.Extensions.Logging;
using SD.API.Repository.Core;

namespace SD.API.Repository;

/// <summary>
/// low write / high read (by ID)
/// 
/// includedPaths": [],
/// </summary>
/// <param name="client"></param>
/// <param name="logger"></param>
public class CosmosCacheRepository(CosmosClient client, ILogger<CosmosCacheRepository> logger)
     : BaseRepository<CosmosCacheRepository, CacheDocument, CacheIdentity>(client, logger, "cache"), ICacheRepository
{
}