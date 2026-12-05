namespace Impact.Server.Domain;

public sealed partial class CandidateCombatEffectRuntime
{
    private void ApplyPairedCharge(Work work, CombatEffectEntity caster, CandidateSpellPairedChargeEffects pair, TimeSpan now)
    {
        var owner = work.Owners[caster];
        uint selected = pair.FirstDurationTenths > 0 ? pair.FirstEffect : pair.SecondEffect;
        uint opposite = selected == pair.FirstEffect ? pair.SecondEffect : pair.FirstEffect;
        int duration = selected == pair.FirstEffect ? pair.FirstDurationTenths : pair.SecondDurationTenths;
        var existing = owner.Effects.Snapshot.Where(i => i.Caster == caster
            && (i.Definition.EffectId == selected || i.Definition.EffectId == opposite)).ToArray();
        foreach (var marker in new[] { selected, opposite })
            if (owner.External.Stacks.GetValueOrDefault(marker) > existing.Where(i => i.Definition.EffectId == marker).Sum(i => i.Stack))
                throw new Gap("paired-charge-external-marker-owner-unavailable");
        if (existing.Any(i => i.Level != 1) || existing.GroupBy(i => i.Definition.EffectId).Any(g => g.Count() > 1))
            throw new Gap("paired-charge-marker-instance-or-level-unqualified");
        // V15 A9BAEA/A9BC31: the two markers share a total capacity. At
        // capacity replace one opposite layer; preserve its remaining time.
        if (existing.Sum(i => i.Stack) >= pair.Capacity)
        {
            var previous = existing.SingleOrDefault(i => i.Definition.EffectId == opposite);
            if (previous is null) return;
            var remaining = previous.ExpiresAt is { } end ? checked((int)((end - now).Ticks / TimeSpan.TicksPerMillisecond / 100)) : -2;
            var removal = Apply(work, opposite, caster, caster, 1, -1, remaining, now);
            if (!removal.Accepted) throw new Gap(removal.Reason ?? "paired-charge-layer-removal-refused");
        }
        // Native charge operation is a self effect at level1/stack1, without
        // another normal root probability roll or inherited spell context.
        var mutation = ApplyRoot(work, new(selected, caster, caster, 1, 1, duration), now);
        if (!mutation.Accepted && !mutation.Suppressed) throw new Gap(mutation.Reason ?? "paired-charge-root-refused");
    }
}
