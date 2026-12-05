using System.Diagnostics.CodeAnalysis;

namespace Impact.Server.Domain;

// Current .58 S8825 -> PlayerData -> EquipmentWnd, verified independently of V15.
// These are persisted local baseline cache values. Weapon selection, effect formulas,
// percentage caps, HitRateExt and attack duration are separately qualified inputs.
public sealed record PlayerOffensiveCacheSnapshot
{
    private PlayerOffensiveCacheSnapshot(CharacterInitialProfile profile)
    {
        Level = profile.Level;
        WeaponDamage1Raw = profile.DerivedField72;
        WeaponDamage2Raw = profile.DerivedField76;
        CriticalRaw = profile.DerivedField32;
        SpeedRaw = profile.DerivedField80;
        AttackClockTenths = profile.DerivedField60;
        CriticalDamagePercentBits = BitConverter.SingleToUInt32Bits(profile.DerivedField48);
        HitRatePercentBits = BitConverter.SingleToUInt32Bits(profile.DerivedField52);
        HealingPercentBits = BitConverter.SingleToUInt32Bits(profile.DerivedField56);
        ProfileProvenance = profile.Provenance;
        AttributeBaseline = profile.EquipmentAttributeBaseline;
    }

    public ushort Level { get; }
    public uint WeaponDamage1Raw { get; }
    public uint WeaponDamage2Raw { get; }
    public uint CriticalRaw { get; }
    public uint SpeedRaw { get; }
    public ushort AttackClockTenths { get; }
    public int WeaponDamage1 => checked((int)WeaponDamage1Raw);
    public int WeaponDamage2 => checked((int)WeaponDamage2Raw);
    public int Critical => checked((int)CriticalRaw);
    public int Speed => checked((int)SpeedRaw);
    public uint CriticalDamagePercentBits { get; }
    public uint HitRatePercentBits { get; }
    public uint HealingPercentBits { get; }
    public float CriticalDamagePercent => BitConverter.UInt32BitsToSingle(CriticalDamagePercentBits);
    public float HitRatePercent => BitConverter.UInt32BitsToSingle(HitRatePercentBits);
    public float HealingPercent => BitConverter.UInt32BitsToSingle(HealingPercentBits);
    public string ProfileProvenance { get; }
    public PlayerEquipmentAttributeBaseline? AttributeBaseline { get; }

    public static bool TryCreate(CharacterInitialProfile profile,
        [NotNullWhen(true)] out PlayerOffensiveCacheSnapshot? snapshot)
    {
        ArgumentNullException.ThrowIfNull(profile);
        snapshot = null;
        if (!(profile.ClassMask == 4 && profile.Level == 1
            && profile.Provenance == PlayerCombatCacheSnapshot.SupportedProfileProvenance)
            && !PlayerEquipmentAttributeBaseline.HasQualifiedCapturedBaseline(profile))
            return false;
        if (profile.EquipmentAttributeBaseline is not null
            && !PlayerEquipmentAttributeBaseline.HasQualifiedCapturedBaseline(profile))
            return false;
        if (profile.DerivedField72 > int.MaxValue || profile.DerivedField76 > int.MaxValue
            || profile.DerivedField32 > int.MaxValue || profile.DerivedField80 > int.MaxValue
            || !ValidPercent(profile.DerivedField48) || !ValidPercent(profile.DerivedField52)
            || !ValidPercent(profile.DerivedField56))
            return false;
        snapshot = new(profile);
        return true;
    }

    public static bool TryCreate(CharacterInitialProfile profile, PlayerEquipmentAttributeBaseline baseline,
        [NotNullWhen(true)] out PlayerOffensiveCacheSnapshot? snapshot)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(baseline);
        return TryCreate(profile with { EquipmentAttributeBaseline = baseline }, out snapshot);
    }

    private static bool ValidPercent(float value) => float.IsFinite(value) && value >= 0;
}
