using System.Collections.Concurrent;
using SD.Common.Core;

namespace SD.API.Tests.Fakes;

public abstract class InMemoryRepository<TData, TId>
    where TData : CosmosDocument
    where TId : ICosmosIdentity
{
    private readonly ConcurrentDictionary<string, TData> _items = new();

    public Task<T?> ReadItemAsync<T>(TId id, CancellationToken cancellationToken)
        where T : TData
    {
        cancellationToken.ThrowIfCancellationRequested();

        return Task.FromResult(
            _items.TryGetValue(id.Id, out var item) ? item as T : null);
    }

    public Task<T> CreateItemAsync<T>(T item)
        where T : TData
    {
        if (!_items.TryAdd(item.Id, item))
        {
            throw new InvalidOperationException($"An item with ID '{item.Id}' already exists.");
        }

        return Task.FromResult(item);
    }

    public Task<T> UpsertItemAsync<T>(T item)
        where T : TData
    {
        _items[item.Id] = item;
        return Task.FromResult(item);
    }

    public Task<bool> DeleteItemAsync<T>(TId id)
        where T : TData
    {
        _items.TryRemove(id.Id, out _);
        return Task.FromResult(true);
    }

    protected IQueryable<T> QueryItems<T>()
        where T : TData
    {
        return _items.Values.OfType<T>().AsQueryable();
    }
}
