namespace Impact.Server.Domain;

public sealed partial class SharedSceneInstance
{
    private sealed class PendingAreaChild(CandidateCombatEffectRuntime runtime, CandidateCombatEffectApplication application,
        bool ownedBirth = false, int? aiStage = null)
    {
        public CandidateCombatEffectRuntime Runtime { get; } = runtime;
        public CandidateCombatEffectApplication Application { get; } = application;
        public CandidateEffectBatchProposal? Proposal { get; set; }
        public bool OwnedBirth { get; } = ownedBirth;
        public int? AiStage { get; } = aiStage;
    }
    private readonly Queue<PendingAreaChild> pendingAreaChildren = new();
    private bool advancingAreaChildren;

    private void AdvanceAreaChildEffects(ScenePlayerLease? retiringOwner = null)
    {
        if (advancingAreaChildren) return;
        advancingAreaChildren = true;
        try
        {
            // Children may enqueue more children. Bound each scene pass and
            // leave them to the next pass; never recursively hold attribute commits.
            var count = retiringOwner is null ? Math.Min(pendingAreaChildren.Count, 256) : pendingAreaChildren.Count;
            var admitted = 0;
            for (var i = 0; i < count; i++)
            {
                var pending = pendingAreaChildren.Dequeue();
                var application = pending.Application;
                if (retiringOwner is { } owner && (admitted >= 256
                    || !MapRetirementIncludes(owner, application.Caster, application.Target)))
                { pendingAreaChildren.Enqueue(pending); continue; }
                admitted++;
                if (!TryControlOwner(application.Caster, out var caster) || !caster!.Actor.IsAlive
                    || !TryControlOwner(application.Target, out var target) || !target!.Actor.IsAlive) continue;
                if (ActorClockReserved(caster) || ActorClockReserved(target)
                    || pending.Runtime.IsOwnerReserved(application.Caster) || pending.Runtime.IsOwnerReserved(application.Target))
                { pendingAreaChildren.Enqueue(pending); continue; }
                try
                {
                    if (!pending.Runtime.RegisteredOwners.Contains(application.Target))
                    {
                        if (!target.KnownEnchants.IsComplete || target.KnownEnchants.Stacks.Count != 0
                            || !TryEnsureCombatEffectOwners(pending.Runtime, [application.Caster, application.Target]))
                            throw new InvalidDataException("area-child-target-baseline-unavailable");
                        if (!spellBuffSourceKeys.ContainsKey(application.Target))
                            spellBuffSourceKeys.Add(application.Target, checked(++nextSpellBuffSourceKey));
                        pending.Runtime.UpdatePassiveMarkers(application.Target, target.Actor.Attributes);
                    }
                    pending.Proposal ??= pending.Runtime.PrepareBatch([application], elapsed);
                    if (!pending.Proposal.Result.Accepted)
                        throw new InvalidDataException(pending.Proposal.Result.Reason ?? "area-child-effect-unavailable");
                    if (!TryCommitCombatEffectStateCore(pending.Proposal, null, null, false))
                        throw new InvalidDataException("area-child-commit-rejected");
                    if (pending.AiStage is { } stage) target.MonsterSkillSchedule.CompleteStageEffect(stage, committed: true);
                }
                catch (Exception error) when (Impact.Server.Persistence.StorageFailure.IsBusy(error))
                { pendingAreaChildren.Enqueue(pending); }
                catch (Exception error) when (error is ArgumentException or InvalidDataException or InvalidOperationException or OverflowException)
                {
                    if (pending.AiStage is { } stage) target.MonsterSkillSchedule.CompleteStageEffect(stage, committed: false);
                    if (pending.OwnedBirth && target.Summon is not null) RetireOwnedSummon(target);
                    var reason = $"area-child-rejected: effect={application.EffectId}, target=0x{application.Target.ActorId:X8}, "
                        + $"biology={target.Actor.BiologyId}, reason={error.Message}";
                    combatEffectFaults.Enqueue(new(++combatEffectFaultSequence, elapsed, reason)
                        { Owners = [application.Caster, application.Target] });
                    while (combatEffectFaults.Count > 256) combatEffectFaults.Dequeue();
                    Console.WriteLine($"[{DateTimeOffset.Now:O}] local {reason}");
                }
            }
        }
        finally { advancingAreaChildren = false; }
    }
}
