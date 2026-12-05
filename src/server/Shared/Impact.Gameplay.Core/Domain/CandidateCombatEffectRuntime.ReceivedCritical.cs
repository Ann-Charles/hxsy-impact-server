namespace Impact.Server.Domain;

public sealed partial class CandidateCombatEffectRuntime
{
    internal IReadOnlyList<uint> CapturePassiveAttackSources(CombatEffectEntity entity)
        => owners.TryGetValue(entity, out var owner) ? Array.AsReadOnly(owner.PassiveMarkers.ToArray()) : [];

    // A real committed critical supplies this hook. The captured
    // source set prevents a newly applied child reacting to that same hit.
    // Current2148 describes chance/child/tenths; side/extra controls stay gaps.
    internal CandidateEffectBatchProposal PrepareReceivedCritical(CombatEffectEntity bearer,
        IReadOnlyList<CandidateCombatEffectInstance> captured, IReadOnlyList<uint> passive, TimeSpan now)
    {
        RequireNoBatchCommit();
        var work = Fork(); work.Now = now;
        var expected = revision;
        try
        {
            PrepareOperationTime(work, now);
            if (!work.Owners.TryGetValue(bearer, out var owner)) throw new Gap("received-critical-owner-unavailable");
            var definitions = captured.Where(instance => owner.Effects.TryGetInstance(instance.InstanceId, out _))
                .Select(instance => (instance.Definition, instance.Level))
                .Concat(passive.Where(owner.PassiveMarkers.Contains).Select(id =>
                    (programs(id).Program?.Definition ?? throw new Gap("received-critical-passive-source-unavailable"), owner.ActorLevel)))
                .ToArray();
            foreach (var (definition, level) in definitions)
                foreach (var macro in definition.OrdinaryMacros.Where(macro => macro.Kind == 2148))
                {
                    var p = AttackParameters(macro);
                    if (p[0] is < 1 or > 100 || p[1] is < 1 or > uint.MaxValue
                        || p[2] is < 1 or > int.MaxValue / 100 || p.Skip(3).Any(value => value != 0))
                        throw new Gap("received-critical-child-parameters-unqualified");
                    var child = programs((uint)p[1]);
                    if (child.Program is not { Gaps.Count: 0 })
                        throw new Gap("received-critical-child-program-unavailable: " + child.Reason);
                    if (Draw(100) >= p[0]) continue;
                    var applied = Apply(work, (uint)p[1], bearer, bearer, level, 1, (int)p[2], now);
                    // Existing repeat/conflict admission owns the once window
                    // and End-child cooldown. These known refusals spend no
                    // HP or instance and do not invalidate independent sources.
                    if (!applied.Accepted && !applied.Suppressed
                        && applied.Reason is not ("effect-definition-rejects-repeat" or "effect-conflict-has-higher-priority-or-level"))
                        throw new Gap(applied.Reason ?? "received-critical-child-refused");
                }
            return CreateProposal(work, expected, []);
        }
        catch (Gap error) { return RejectedProposal(error.Message); }
    }
}
