using Impact.Persistence.Contracts;

namespace Impact.PersistenceHost;

internal sealed record ArchiveServiceState(bool PersistenceReady, string ReadinessReason,
    ArchiveCapability[] Capabilities, int SchemaRevision = 0, string? CatalogSha256 = null,
    string? ResourceIndexSha256 = null, string? PolicyVersion = null, bool AdmitsNewWork = true);

internal sealed record ArchiveExecutionSnapshot(int Pending, long RetainedBytes,
    int MaximumPending, long MaximumRetainedBytes, long OldestAgeMilliseconds,
    int UnresolvedOperations, int UnresolvedColdOperations, bool Draining, bool Closed);

// This is local process composition, never a callback/transaction in an IPC DTO.
// TryDispatch only reserves bounded execution capacity; PG belongs to the
// dispatcher workers. A completion callback only admits an owned output value.
internal interface IArchiveRequestDispatcher
{
    ArchiveServiceState State { get; }

    bool TryDispatch(ArchiveEnvelope request, Func<ArchiveEnvelope, ValueTask> completion,
        out ArchiveFailure? failure);

    void BeginDrain();

    Task<int> DrainCommittedAsync(CancellationToken cancellationToken = default);

    bool TrySealDrain();

    void ResumeRecoveryAfterFailedSeal();

    Task DrainAsync(CancellationToken cancellationToken = default);
}
