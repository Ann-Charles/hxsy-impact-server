namespace Impact.Server.Domain;

public sealed record CandidateDragonStaffBalance(uint EffectId, int Delta, int DurationTenths);
public sealed record CandidateDragonStaffDefinition(uint Selector, uint ClassMask, int Delta,
    uint RequiredEffect, ushort BaseSkill, IReadOnlyList<ushort> Variants,
    IReadOnlyList<CandidateDragonStaffBalance> Balances, int Capacity, string Provenance);
public sealed record CandidateDragonStaffCast(CandidateDragonStaffDefinition Definition, int ExpectedPower,
    CandidateDragonStaffBalance? Balance);

public sealed partial class CandidateCombatEffectRuntime
{
    internal bool CanCastDragonStaff(CombatEffectEntity caster, CandidateDragonStaffCast cast)
        => owners.TryGetValue(caster, out var owner) && !IsOwnerReserved(caster)
            && DragonStaffCastMatches(owner, caster, cast);

    private static bool DragonStaffCastMatches(Owner owner, CombatEffectEntity caster, CandidateDragonStaffCast cast)
    {
        if ((owner.ProfessionMask & cast.Definition.ClassMask) == 0 || owner.DragonPower != cast.ExpectedPower
            || cast.Definition.RequiredEffect != 0 && !owner.Effects.Snapshot.Any(instance =>
                instance.Caster == caster && instance.Definition.EffectId == cast.Definition.RequiredEffect)) return false;
        var selected = cast.Definition.Balances.Where(choice => Math.Sign(choice.Delta) == -Math.Sign(owner.DragonPower)
            && Math.Abs((long)choice.Delta) <= Math.Abs((long)owner.DragonPower))
            .OrderByDescending(choice => Math.Abs((long)choice.Delta)).FirstOrDefault();
        return selected == cast.Balance;
    }

    internal CandidateEffectBatchProposal PrepareDragonStaffCast(IEnumerable<CandidateCombatEffectApplication> applications,
        TimeSpan now, CombatEffectEntity caster, CandidateDragonStaffCast cast, CurrentTargetedSkillDefinition spell)
        => PrepareBatchCore(applications, now, work =>
        {
            if (!work.Owners.TryGetValue(caster, out var owner) || !DragonStaffCastMatches(owner, caster, cast))
                throw new Gap("dragon-staff-cast-resource-or-marker-stale");
            work.SpellSource = spell; work.SkillOrigin = CandidateEffectSkillOrigin.From(spell);
            owner = work.Write(caster);
            if (cast.Definition.Selector == 31)
            {
                if (cast.Balance is not { } balance) return; // Unbalanced remainder is retained.
                var result = Apply(work, balance.EffectId, caster, caster, spell.FormulaKey, 1, balance.DurationTenths, now);
                if (!result.Accepted || result.Suppressed) throw new Gap(result.Reason ?? "dragon-staff-balance-effect-unavailable");
                owner = work.Write(caster);
                owner.DragonPower = checked(cast.ExpectedPower + balance.Delta);
            }
            else owner.DragonPower = (int)Math.Clamp((long)cast.ExpectedPower + cast.Definition.Delta,
                -cast.Definition.Capacity, cast.Definition.Capacity);
        });
}
