namespace Impact.Server.Domain;

public sealed partial class CandidateCombatEffectRuntime
{
    // Reuse the cast-scope ledger for staged self effects. Only permanent new
    // instances belong to this cast: timed Once children keep their real graph
    // lifetime. A previous unrelated permanent instance cannot be refreshed or
    // removed and then silently claimed by this scope.
    public CandidateEffectBatchProposal PrepareTransientSelfEffectStage(CombatEffectEntity caster, Guid scope,
        IReadOnlyList<uint> effects, ushort level, CurrentTargetedSkillDefinition spell, TimeSpan now)
        => PrepareBatchCore([], now, work =>
        {
            if (scope == Guid.Empty || level == 0 || !work.Owners.ContainsKey(caster))
                throw new Gap("transient-self-stage-owner-unavailable");
            var owner = work.Write(caster);
            var owned = owner.TransientEffectScopes.GetValueOrDefault(scope)?.ToHashSet() ?? [];
            var first = work.Changes.Count;
            foreach (var id in effects)
            {
                var outcome = ApplyRoot(work, new(id, caster, caster, level, 1, -2) { SpellSource = spell }, now);
                if (!outcome.Accepted)
                    throw new Gap(outcome.Reason ?? "transient-self-stage-root-refused");
            }
            foreach (var transition in work.Changes.Skip(first))
            {
                var change = transition.Change;
                var previous = change.Before;
                var current = change.After ?? previous;
                if (previous.ExpiresAt is not null && current.ExpiresAt is not null) continue;
                if (transition.Owner != caster) throw new Gap("transient-self-stage-foreign-permanent-change");
                if (change.Kind == CandidateEffectChangeKind.Added)
                {
                    if (previous.ExpiresAt is null) owned.Add(previous.InstanceId);
                }
                else
                {
                    if (!owned.Contains(previous.InstanceId))
                        throw new Gap("transient-self-stage-existing-permanent-overlap");
                    owned.Remove(previous.InstanceId);
                    if (change.Kind == CandidateEffectChangeKind.Refreshed && current.ExpiresAt is null)
                        owned.Add(current.InstanceId);
                }
            }
            owner = work.Write(caster);
            owner.TransientEffectScopes[scope] = Array.AsReadOnly(owned.ToArray());
        });
}
