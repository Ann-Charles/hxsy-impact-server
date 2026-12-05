namespace Impact.Server.Domain;

public sealed record CandidateCasterEffectCast(uint GainEffectId, int GainDurationTenths, byte Probability,
    uint RemoveEffectId, ushort Level, IReadOnlyList<CandidateCombatEffectInstance> Expected,
    string Provenance);

public sealed partial class CandidateCombatEffectRuntime
{
    internal bool CanCastCasterEffects(CombatEffectEntity caster, CandidateCasterEffectCast cast)
        => owners.TryGetValue(caster, out var owner) && !IsOwnerReserved(caster)
            && owner.Effects.Snapshot.SequenceEqual(cast.Expected) && cast.Level > 0
            && cast.Probability is >= 1 and <= 100 && cast.GainEffectId != 0;

    internal CandidateEffectBatchProposal PrepareCasterEffectCast(IEnumerable<CandidateCombatEffectApplication> applications,
        TimeSpan now, CombatEffectEntity caster, CandidateCasterEffectCast cast, CurrentTargetedSkillDefinition spell)
        => PrepareBatchCore(applications, now, work =>
        {
            if (!work.Owners.TryGetValue(caster, out var owner) || !owner.Effects.Snapshot.SequenceEqual(cast.Expected))
                throw new Gap("caster-effect-source-state-stale");
            work.SpellSource = spell; work.SkillOrigin = CandidateEffectSkillOrigin.From(spell);
            if (cast.RemoveEffectId != 0)
            {
                owner = work.Write(caster);
                var instances = owner.Effects.Snapshot.Where(instance => instance.Definition.EffectId == cast.RemoveEffectId).ToArray();
                if (instances.Length > 1 || instances.Any(instance => instance.Caster != caster)
                    || owner.External.Stacks.GetValueOrDefault(cast.RemoveEffectId) > instances.Sum(instance => instance.Stack))
                    throw new Gap("caster-effect-decrement-instance-owner-unavailable");
                if (instances is [var previous])
                {
                    // A negative layer changes only the existing source. Its
                    // exact deadline/clock and prior Once children survive.
                    var change = owner.Effects.DiminishStack(previous.InstanceId, 1);
                    if (change.Kind == CandidateEffectChangeKind.Removed) Cleanup(work, caster, owner, [change]);
                    else work.Changes.Add(new(caster, change));
                }
            }
            if (Draw(100) < cast.Probability)
            {
                var result = Apply(work, cast.GainEffectId, caster, caster, cast.Level, 1, cast.GainDurationTenths, now);
                if (!result.Accepted) throw new Gap(result.Reason ?? "caster-effect-gain-refused");
            }
        });
}
