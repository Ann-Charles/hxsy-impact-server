namespace Impact.Server.Domain;

public enum CandidateFuryIncomingBranch
{
    Unknown,
    OrdinaryMobMeleeToNormalPlayerKnownFuryOnly
}

public sealed record CandidateFuryReceivedDamageResult(int BeforeDamage,
    short DefinitionPercent, short AppliedPercent, int CommittedDamage);

/// <summary>V15 ILifeEntity.OnEnhanceDamage@A34BB0, after the ordinary
/// damage/critical result and before each GetHurt HP commit. The caller proves
/// all other enhancement channels empty; this is not a general effects engine.</summary>
internal static class CandidateFuryReceivedDamage
{
    public static CandidateFuryReceivedDamageResult ApplyOrdinaryMobCut(int damage,
        CandidateFuryReceivedRates rates, CandidateFuryIncomingBranch branch)
    {
        ArgumentNullException.ThrowIfNull(rates);
        if (branch != CandidateFuryIncomingBranch.OrdinaryMobMeleeToNormalPlayerKnownFuryOnly
            || rates.AttributeIndex != 0)
            throw new InvalidOperationException("Explicit ordinary-melee/Fury-only enhancement qualification is required.");
        if (damage < 0) throw new ArgumentOutOfRangeException(nameof(damage));
        // Macro2034 p1 writes HurtType masks1 and2; a normal mob melee uses
        // mask1/channel0. p2 writes mask8/channel3 and does not participate here.
        // With the separately known empty minimum-extension channel, the
        // native lower bound is -75 (A34FB6..A34D1D).
        var applied = checked((short)Math.Max(-75, (int)rates.Mask3Percent));
        float numerator = (float)applied + 100f;
        float receivedFactor = numerator / 100f;
        // A34D90 multiplies the known identity outgoing factor first, then
        // the product of received factors. The other known-empty factors are
        // exact 1; no intermediate integer rounding or minimum-damage reroll.
        float scaled = (float)damage * receivedFactor;
        var rounded = CombatDamageMath.Round(scaled);
        return new(damage, rates.Mask3Percent, applied, Math.Max(0, rounded));
    }
}
