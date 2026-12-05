namespace Impact.Server.Domain;

// Current template inputs, shared six-axis contributions and a local final-stat
// policy. Rebuilt by the source factory, never by scanning Buffs during combat.
public sealed record BiologyCombatAttributeCore(int Attack, int Critical, int Speed,
    uint MaxHp, int Defence, int Dodge, int CriticalDamage, int HitRate)
{
    public static BiologyCombatAttributeCore Compile(CandidateBiologyAttributes baseline,
        int dodge, uint maxHp, IReadOnlyList<PlayerAttributeTotal> totals)
    {
        double Read(string key) => totals.SingleOrDefault(t => t.Definition.Id == key)?.Value ?? 0;
        int Axis(string name, int value, int maximum) => Math.Clamp(CombatDamageMath.Round(
            MathF.Max(0f, (float)value + (float)Read("basic.flat." + name))
            * MathF.Max(0f, 100f + (float)Read("basic.rate." + name)) / 100f
            * MathF.Max(0f, 100f + (float)Read("basic.total-rate." + name)) / 100f), 0, maximum);
        return new(Axis("attack", baseline.FinalAttack, 99999999), Axis("critical", baseline.FinalCritical, 99999),
            Axis("speed", baseline.FinalRecover, 99999), checked((uint)Math.Max(1, Axis("hp", checked((int)maxHp), int.MaxValue))),
            Axis("defence", baseline.FinalDefence, 99999), Axis("dodge", dodge, 99999),
            CombatDamageMath.Round(baseline.FinalCriticalDamagePercent + (float)Read("core.critical-damage")),
            checked((int)CandidateHitRatePolicy.Compose(CombatDamageMath.Round(baseline.FinalHitRatePercent
                + (float)Read("core.hit")), Read(CandidateHitRatePolicy.CapExtraChannel))));
    }
}
