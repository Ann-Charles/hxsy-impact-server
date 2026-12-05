namespace Impact.Server.Domain;

public sealed partial class CandidateCombatEffectRuntime
{
    // Called when the queued real critical receipt is processed, after its
    // ordinary attack event has committed. Read the live instances here so
    // the stack created by this same critical cannot survive a stale capture.
    internal CandidateEffectBatchProposal PrepareOutgoingCritical(CombatEffectEntity source, TimeSpan now)
    {
        RequireNoBatchCommit();
        var work = Fork(); work.Now = now;
        try
        {
            PrepareOperationTime(work, now);
            if (!work.Owners.ContainsKey(source)) throw new Gap("outgoing-critical-owner-unavailable");
            var owner = work.Write(source);
            foreach (var instance in owner.Effects.Snapshot.Where(instance => instance.Definition.IsEventProjection
                && (instance.ExpiresAt is null || instance.ExpiresAt > now)
                && ProgramOf(instance)?.ConsumeOnOutgoingCritical == true).ToArray())
            {
                var program = ProgramOf(instance);
                if (instance.Caster != source || program is null
                    || !CandidateEffectEventCapabilities.IsCriticalConsumedAttributeStack(program))
                    throw new Gap("outgoing-critical-owned-attribute-stack-unqualified");
                var changes = owner.Effects.RemoveInstance(instance.InstanceId);
                if (changes is not [{ Kind: CandidateEffectChangeKind.Removed }])
                    throw new Gap("outgoing-critical-exact-instance-removal-unavailable");
                // Common cleanup retires all contributions/clock, then executes
                // the same qualified End graph exactly once for this instance.
                Cleanup(work, source, owner, changes);
                owner = work.Write(source);
            }
            return CreateProposal(work, revision, []);
        }
        catch (Gap error) { return RejectedProposal(error.Message); }
    }
}
