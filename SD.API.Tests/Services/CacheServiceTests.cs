using Microsoft.Extensions.Caching.Distributed;
using SD.API.Core;
using SD.API.Tests.Fakes;
using SD.Common.Models.News;
using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Json;

namespace SD.API.Tests.Services;

[TestFixture]
public class CacheServiceTests
{
    private const string CacheKey = "news_compact_movie";

    [Test]
    public async Task GetNewsCache_CreatesAndPersistsDocument_WhenNoCacheExists()
    {
        var repository = new FakeCacheRepository();
        var distributedCache = new FakeDistributedCache();
        var handler = new FakeNewsHandler();
        var service = new CacheService(distributedCache, repository, new FakeHttpClientFactory(handler));

        var result = await service.GetNewsCache("compact", "movie", CancellationToken.None);

        Assert.That(result, Is.Not.Null);
        Assert.That(result!.Id, Is.EqualTo(CacheKey));
        Assert.That(result.Data!.Items, Has.Count.EqualTo(1));
        Assert.That(result.Data.Items.Single().title, Is.EqualTo("Test article"));
        Assert.That(handler.RequestCount, Is.EqualTo(1));

        var persisted = await repository.ReadItemAsync<NewsCache>(new CacheIdentity(CacheKey), CancellationToken.None);
        Assert.That(persisted, Is.Not.Null);
        Assert.That(persisted!.Data!.Items.Single().title, Is.EqualTo("Test article"));

        var cachedBytes = await distributedCache.GetAsync(CacheKey);
        Assert.That(cachedBytes, Is.Not.Null.And.Not.Empty);
    }

    [Test]
    public async Task GetNewsCache_UsesPersistentDocument_WhenDistributedCacheIsEmpty()
    {
        var repository = new FakeCacheRepository();
        var distributedCache = new FakeDistributedCache();
        var handler = new FakeNewsHandler();
        var service = new CacheService(distributedCache, repository, new FakeHttpClientFactory(handler));
        var existing = CreateNewsCache("Persisted article");

        await repository.UpsertItemAsync(existing);

        var result = await service.GetNewsCache("compact", "movie", CancellationToken.None);

        Assert.That(result, Is.SameAs(existing));
        Assert.That(result!.Data!.Items.Single().title, Is.EqualTo("Persisted article"));
        Assert.That(handler.RequestCount, Is.Zero);

        var cachedBytes = await distributedCache.GetAsync(CacheKey);
        Assert.That(cachedBytes, Is.Not.Null.And.Not.Empty);

        var cached = JsonSerializer.Deserialize<NewsCache>(cachedBytes!);
        Assert.That(cached, Is.Not.Null);
        Assert.That(cached!.Data!.Items.Single().title, Is.EqualTo("Persisted article"));
    }

    [Test]
    public async Task GetNewsCache_UsesDistributedCache_WhenEntryAlreadyExists()
    {
        var repository = new FakeCacheRepository();
        var distributedCache = new FakeDistributedCache();
        var handler = new FakeNewsHandler();
        var service = new CacheService(distributedCache, repository, new FakeHttpClientFactory(handler));

        await distributedCache.SetAsync(
            CacheKey,
            JsonSerializer.SerializeToUtf8Bytes(CreateNewsCache("Distributed article")),
            new DistributedCacheEntryOptions());

        var result = await service.GetNewsCache("compact", "movie", CancellationToken.None);

        Assert.That(result, Is.Not.Null);
        Assert.That(result!.Data!.Items.Single().title, Is.EqualTo("Distributed article"));
        Assert.That(handler.RequestCount, Is.Zero);

        var persisted = await repository.ReadItemAsync<NewsCache>(new CacheIdentity(CacheKey), CancellationToken.None);
        Assert.That(persisted, Is.Null);
    }

    private static NewsCache CreateNewsCache(string title)
    {
        return new NewsCache(CacheKey, new NewsModel
        {
            Items = [new NewsModelItem("test-id", title, null, "https://example.com/article", DateTime.UtcNow)]
        });
    }

    private sealed class FakeDistributedCache : IDistributedCache
    {
        private readonly ConcurrentDictionary<string, byte[]> _entries = new();

        public byte[]? Get(string key)
        {
            return _entries.TryGetValue(key, out var value) ? value.ToArray() : null;
        }

        public Task<byte[]?> GetAsync(string key, CancellationToken token = default)
        {
            token.ThrowIfCancellationRequested();
            return Task.FromResult(Get(key));
        }

        public void Refresh(string key)
        {
        }

        public Task RefreshAsync(string key, CancellationToken token = default)
        {
            token.ThrowIfCancellationRequested();
            return Task.CompletedTask;
        }

        public void Remove(string key)
        {
            _entries.TryRemove(key, out _);
        }

        public Task RemoveAsync(string key, CancellationToken token = default)
        {
            token.ThrowIfCancellationRequested();
            Remove(key);
            return Task.CompletedTask;
        }

        public void Set(string key, byte[] value, DistributedCacheEntryOptions options)
        {
            _entries[key] = value.ToArray();
        }

        public Task SetAsync(string key, byte[] value, DistributedCacheEntryOptions options, CancellationToken token = default)
        {
            token.ThrowIfCancellationRequested();
            Set(key, value, options);
            return Task.CompletedTask;
        }
    }

    private sealed class FakeHttpClientFactory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name)
        {
            return new HttpClient(handler, disposeHandler: false);
        }
    }

    private sealed class FakeNewsHandler : HttpMessageHandler
    {
        private int _requestCount;

        public int RequestCount => Volatile.Read(ref _requestCount);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _requestCount);

            const string json = """
                {
                  "data": {
                    "news": {
                      "edges": [
                        {
                          "node": {
                            "id": "news-1",
                            "articleTitle": { "plainText": "Test article" },
                            "image": { "url": "https://example.com/image@._V1_.jpg" },
                            "externalUrl": "https://example.com/article",
                            "date": "2026-12-30T10:00:00Z"
                          }
                        }
                      ]
                    }
                  }
                }
                """;

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            });
        }
    }
}
