namespace Impact.Server.Domain;

internal sealed class CandidateEffectCommitReservation(
    IReadOnlyList<CombatEffectEntity> participants,
    Func<CandidateEffectBatchProposal?> rebase, Action release) : IDisposable
{
    private bool disposed;
    internal IReadOnlyList<CombatEffectEntity> Participants { get; } = participants;
    internal CandidateEffectBatchProposal? Rebase() => disposed ? null : rebase();
    public void Dispose() { if (disposed) return; disposed = true; release(); }
}
