namespace Impact.Server.Domain;

// V15 OnEnhanceDamage A34BB0, called from biology GetHurt 945009 after
// ordinary/skill damage including critical. Target received arrays are empty.
public sealed record CandidatePlayerOutgoingDamage(float RatePercent, float LimitPercent)
{
    public void Validate()
    {
        if (!float.IsFinite(RatePercent) || !float.IsFinite(LimitPercent) || LimitPercent < 0)
            throw new InvalidDataException("outgoing-damage-rate-or-limit-unavailable");
    }
    internal int Apply(int damage)
    {
        Validate();
        if (RatePercent == 0) return damage;
        float factor = (MathF.Min(LimitPercent, RatePercent) + 100f) / 100f;
        return Math.Max(0, CombatDamageMath.Round((float)damage * factor));
    }
}
