namespace SD.API.Repository.Core
{
    public interface IBaseRepository<TData, TId>
        where TData : CosmosDocument
        where TId : ICosmosIdentity
    {
        Task<T?> ReadItemAsync<T>(TId id, CancellationToken cancellationToken) where T : TData;

        Task<T> CreateItemAsync<T>(T item) where T : TData;

        Task<T> UpsertItemAsync<T>(T item) where T : TData;

        Task<bool> DeleteItemAsync<T>(TId id) where T : TData;
    }
}