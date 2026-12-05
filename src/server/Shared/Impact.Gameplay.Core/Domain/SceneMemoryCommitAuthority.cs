namespace Impact.Server.Domain;

public enum SceneMemoryCommitRejection { Busy, StaleDependency }
public enum SceneMemoryCommitState { Prepared, Invoked, Committed, RejectedBeforeAcceptance, FaultedBeforeAcceptance, FaultedAfterAcceptance }

// Values identify the actual scene/player captured for this proposal. The scene
// version is deliberately absent: another player's work is not a dependency.
public sealed record SceneMemoryCommitIdentity(Guid ProposalId, string Kind, SceneInstanceKey Scene,
    ScenePlayerLease Player, Guid ActorIncarnation, long CombatCacheRevision,
    long OffensiveCacheRevision, long AttributeRevision, Guid AttributeGeneration);
public sealed record SceneMemoryCommitReceipt(SceneMemoryCommitIdentity Identity, long CommitSequence);

public sealed class SceneMemoryCommitRejectedException(SceneMemoryCommitRejection rejection, string diagnostic)
    : InvalidOperationException(diagnostic)
{
    public SceneMemoryCommitRejection Rejection { get; } = rejection;
}

// The callback-shaped migration API delegates to this capability. Invocation is
// consumed before scene preflight; acceptance cannot be retried after an error.
// Only the owning synchronous proposal may use it. It does not authorize SQL.
public sealed class SceneMemoryCommitAuthority : IDisposable
{
    private readonly int thread = Environment.CurrentManagedThreadId;
    private readonly Func<SceneMemoryCommitAuthority, Action, SceneMemoryCommitReceipt> execute;
    private readonly Action<SceneMemoryCommitIdentity> fault;
    private bool active = true;
    public SceneMemoryCommitIdentity Identity { get; }
    public SceneMemoryCommitState State { get; private set; }
    public SceneMemoryCommitReceipt? Receipt { get; private set; }
    internal bool AcceptanceStarted { get; private set; }

    internal SceneMemoryCommitAuthority(SceneMemoryCommitIdentity identity,
        Func<SceneMemoryCommitAuthority, Action, SceneMemoryCommitReceipt> execute,
        Action<SceneMemoryCommitIdentity> fault)
    {
        Identity = identity; this.execute = execute; this.fault = fault;
    }

    public void CommitAssetProposal(Action acceptAssets)
    {
        ArgumentNullException.ThrowIfNull(acceptAssets);
        if (!active || thread != Environment.CurrentManagedThreadId || State != SceneMemoryCommitState.Prepared)
            throw new InvalidOperationException("Scene proposal capability is closed, consumed or owned by another thread.");
        State = SceneMemoryCommitState.Invoked;
        try
        {
            Receipt = execute(this, () =>
            {
                if (AcceptanceStarted) throw new InvalidOperationException("A common scene proposal accepts assets once.");
                AcceptanceStarted = true;
                acceptAssets();
            });
            if (!AcceptanceStarted || Receipt.Identity != Identity)
                throw new InvalidDataException("Scene commit did not return its exact accepted common receipt.");
            State = SceneMemoryCommitState.Committed;
        }
        catch (SceneMemoryCommitRejectedException) when (!AcceptanceStarted)
        {
            State = SceneMemoryCommitState.RejectedBeforeAcceptance;
            throw;
        }
        catch
        {
            // Unexpected failures are not ordinary rejections. In particular,
            // owner acceptance may already have installed a lasting result.
            State = AcceptanceStarted ? SceneMemoryCommitState.FaultedAfterAcceptance : SceneMemoryCommitState.FaultedBeforeAcceptance;
            fault(Identity);
            throw;
        }
    }

    public void Dispose()
    {
        if (!active) return;
        if (thread != Environment.CurrentManagedThreadId)
            throw new InvalidOperationException("Scene proposal capability thread differs.");
        active = false;
    }
}
