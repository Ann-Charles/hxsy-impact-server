namespace Impact.Server.Domain;

public sealed partial class CandidateCombatEffectRuntime
{
    private CandidateEffectRandomReplay? activeRandomReplay;
    internal IDisposable ReplayRandom(CandidateEffectRandomReplay replay)
    {
        RequireNoBatchCommit();
        if (activeRandomReplay is not null) throw new InvalidOperationException("Effect random replay cannot reenter another cut.");
        replay.BeginAttempt(); activeRandomReplay = replay;
        return new MapScope(() => activeRandomReplay = null);
    }
}
