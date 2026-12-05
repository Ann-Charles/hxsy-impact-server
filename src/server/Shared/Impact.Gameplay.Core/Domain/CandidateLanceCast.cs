namespace Impact.Server.Domain;

public sealed record CandidateLanceCastDefinition(uint Selector, CandidateSpellPairedChargeEffects Markers,
    ushort FirstRequired, ushort SecondRequired, string Provenance);
public sealed record CandidateLanceChargeState(ushort First, ushort Second);
public sealed record CandidateLanceCast(CandidateLanceCastDefinition Definition, CandidateLanceChargeState Expected);

public sealed partial class CandidateCombatEffectRuntime
{
    public CandidateLanceChargeState? ReadLanceCharges(CombatEffectEntity caster, CandidateSpellPairedChargeEffects markers)
    {
        if (!owners.TryGetValue(caster, out var owner) || (owner.ProfessionMask & 16384) == 0) return null;
        try { return LanceCharges(owner, caster, markers); }
        catch (Gap) { return null; }
    }

    private static CandidateLanceChargeState LanceCharges(Owner owner, CombatEffectEntity caster,
        CandidateSpellPairedChargeEffects markers)
    {
        var existing = owner.Effects.Snapshot.Where(instance => instance.Definition.EffectId == markers.FirstEffect
            || instance.Definition.EffectId == markers.SecondEffect).ToArray();
        if (existing.Any(instance => instance.Caster != caster || instance.Level != 1)
            || existing.GroupBy(instance => instance.Definition.EffectId).Any(group => group.Count() > 1)
            || existing.Sum(instance => instance.Stack) > markers.Capacity)
            throw new Gap("lance-marker-instance-or-capacity-unavailable");
        var first = checked((ushort)existing.Where(instance => instance.Definition.EffectId == markers.FirstEffect).Sum(instance => instance.Stack));
        var second = checked((ushort)existing.Where(instance => instance.Definition.EffectId == markers.SecondEffect).Sum(instance => instance.Stack));
        if (owner.External.Stacks.GetValueOrDefault(markers.FirstEffect) > first
            || owner.External.Stacks.GetValueOrDefault(markers.SecondEffect) > second)
            throw new Gap("lance-external-marker-owner-unavailable");
        return new(first, second);
    }

    internal bool CanCastLance(CombatEffectEntity caster, CandidateLanceCast cast)
        => ReadLanceCharges(caster, cast.Definition.Markers) is { } state && state == cast.Expected
            && (cast.Definition.Selector == 10 || cast.Definition.Selector == 27
                && state.First == cast.Definition.FirstRequired && state.Second == cast.Definition.SecondRequired);

    internal CandidateEffectBatchProposal PrepareLanceCast(IEnumerable<CandidateCombatEffectApplication> applications,
        TimeSpan now, CombatEffectEntity caster, CandidateLanceCast cast)
        => PrepareBatchCore(applications, now, work =>
        {
            if (!work.Owners.TryGetValue(caster, out var owner) || (owner.ProfessionMask & 16384) == 0
                || LanceCharges(owner, caster, cast.Definition.Markers) != cast.Expected)
                throw new Gap("lance-cast-resource-stale");
            if (cast.Definition.Selector == 10)
            {
                // Reuse the same total-capacity owner used by current1999
                // paired-charge children; the ordinary hit is never replayed.
                ApplyPairedCharge(work, caster, cast.Definition.Markers, now);
                return;
            }
            if (cast.Definition.Selector != 27 || cast.Expected.First != cast.Definition.FirstRequired
                || cast.Expected.Second != cast.Definition.SecondRequired)
                throw new Gap("lance-release-marker-combination-unavailable");
            owner = work.Write(caster);
            foreach (var marker in new[] { cast.Definition.Markers.FirstEffect, cast.Definition.Markers.SecondEffect })
            {
                var instance = owner.Effects.Snapshot.SingleOrDefault(value => value.Definition.EffectId == marker);
                if (instance is null) continue;
                // Duration-1 is the direct Once-command branch and cannot
                // consume an indexed marker. Reuse exact owned-layer removal:
                // retire its clock/contributions/End in this same proposal.
                var change = owner.Effects.DiminishStack(instance.InstanceId, instance.Stack);
                Cleanup(work, caster, owner, [change]);
            }
        });
}
