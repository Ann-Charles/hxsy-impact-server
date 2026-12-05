using Impact.Persistence.Contracts;

namespace Impact.Server.Persistence.Archive;

public interface IArchiveBusinessGateway : IAsyncDisposable
{
    Guid GameInstanceId { get; }
    string StorageIdentity { get; }
    ArchiveStoreKind Store { get; }
    int PersistenceWorkers { get; }
    int ForegroundCapacity { get; }
    int MaximumQueued { get; }
    ICharacterAssetPersistence CharacterPersistence { get; }
    IArchiveBusinessGateway ForStore(ArchiveStoreKind store);
    void ClearFailedSessionOperations(long account, long character);
    void RequireResolvedRoleOperations(long account, long character,
        ArchiveBusinessOperation? resumingOperation = null);
    void PrepareSessionInitialization(long account, long character, System.Text.Json.JsonElement arguments)
        => throw new NotSupportedException("The Archive gateway does not support owned cold initialization.");
    T Invoke<T>(ArchiveBusinessOperation operation, object arguments, long account = 0, long character = 0);
    void Invoke(ArchiveBusinessOperation operation, object arguments, long account = 0, long character = 0);
}
