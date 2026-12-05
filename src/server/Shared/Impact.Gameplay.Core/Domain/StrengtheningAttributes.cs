namespace Impact.Server.Domain;

// Current .58 1404BE550 independently confirms level bits11..16 and signed
// addition-rate bits1..10. Percentage bytes +136/+140 are separate factors.
public readonly record struct StrengtheningAttributeFactors(byte Level, byte QualityPercent, short AdditionPercent)
{
    public uint PackedState => ((uint)Level << 11) | ((uint)AdditionPercent << 1);

    // Local policy: the existing configured multiplier expresses the total
    // strengthening bonus, not an independent native quality roll. Quantize once
    // to the whole-percent native rate; preserve the separate instance qualities.
    public static StrengtheningAttributeFactors FromLocalInstance(InventoryItem item)
        => FromLocalInstance(item, (item.AttributeQuality ?? ItemAttributeQuality.Baseline).Attack);

    public static StrengtheningAttributeFactors FromLocalInstance(InventoryItem item, StrengthEquipmentKind kind)
    {
        var quality = item.AttributeQuality ?? ItemAttributeQuality.Baseline;
        return FromLocalInstance(item, kind switch
        {
            StrengthEquipmentKind.Weapon => quality.Attack,
            StrengthEquipmentKind.Armor => quality.Defence,
            // Accessory increments use the independent formula basis and apply
            // instance quality only at the common per-axis stage afterwards.
            StrengthEquipmentKind.Accessory => 100,
            _ => throw new InvalidDataException("Unsupported strengthened main attribute.")
        });
    }

    public static StrengtheningAttributeFactors FromLocalInstance(InventoryItem item, byte mainQualityPercent)
    {
        if (item.StrengthLevel > 30 || item.StrengthPotential > 32767
            || !float.IsFinite(item.StrengthMultiplier) || item.StrengthMultiplier is < 1f or > 2.55f
            || (item.StrengthLevel == 0 && item.StrengthMultiplier != 1f))
            throw new InvalidDataException("Invalid local strengthening attribute state.");
        var rate = item.StrengthLevel == 0 ? (short)0 : checked((short)(MathF.Round(item.StrengthMultiplier * 100f) - 100f));
        return new(item.StrengthLevel, mainQualityPercent, rate);
    }

    public int MainAttributeIncrement(int templateValue)
    {
        if (Level > 30 || AdditionPercent is < 0 or > 511 || templateValue < 0)
            throw new InvalidDataException("Invalid strengthening factors.");
        if (Level == 0 || AdditionPercent == 0) return 0;
        // V15 4AAAAA/4AAB54; current 1404BE714..1404BE86D matches
        // the factor/rounding chain. Never strengthen the already-added affixes.
        float quality = QualityPercent == 0 ? 1f : ((QualityPercent - 100f) * 0.01f) + 1f;
        float value = templateValue * quality;
        value *= AdditionPercent;
        value *= 0.01f;
        return checked((int)MathF.Round(value, MidpointRounding.AwayFromZero));
    }

    public EquipmentAttributeValues AccessoryIncrement(int attackBasis, int hpBasis, short typePercent)
    {
        if (Level > 30 || AdditionPercent is < 0 or > 511 || attackBasis < 0 || hpBasis < 0 || typePercent < 0)
            throw new InvalidDataException("Invalid accessory strengthening factors.");
        if (Level == 0 || AdditionPercent == 0) return EquipmentAttributeValues.Zero;
        float addition = AdditionPercent * 0.01f;
        float type = typePercent * 0.01f;
        int Increment(int basis) => checked((int)MathF.Round((basis * addition) * type, MidpointRounding.AwayFromZero));
        return new(Increment(attackBasis), 0, 0, Increment(hpBasis), 0, 0);
    }
}

public sealed record EquipmentAttributeValues(int Attack, int Critical, int Speed, int MaxHp, int Defence, int Dodge)
{
    public static EquipmentAttributeValues Zero { get; } = new(0, 0, 0, 0, 0, 0);
    public static EquipmentAttributeValues operator +(EquipmentAttributeValues a, EquipmentAttributeValues b) =>
        new(checked(a.Attack + b.Attack), checked(a.Critical + b.Critical), checked(a.Speed + b.Speed),
            checked(a.MaxHp + b.MaxHp), checked(a.Defence + b.Defence), checked(a.Dodge + b.Dodge));

    // Current .58 1404BADC0: quality is a separate, per-axis additive stage,
    // after strengthening. Required-level <=75 uses the strengthened values;
    // above75 uses the original normalized base vector as the increment basis.
    public EquipmentAttributeValues ApplyQuality(ItemAttributeQuality quality, EquipmentAttributeValues? incrementBasis = null)
        => ApplyQuality(quality.Attack, quality.Critical, quality.Speed, quality.MaxHp, quality.Defence, quality.Dodge, incrementBasis);

    public EquipmentAttributeValues ApplyQuality(byte attack, byte critical, byte speed, byte maxHp, byte defence, byte dodge,
        EquipmentAttributeValues? incrementBasis = null)
    {
        var basis = incrementBasis ?? this;
        return new(Apply(Attack, basis.Attack, attack), Apply(Critical, basis.Critical, critical),
            Apply(Speed, basis.Speed, speed), Apply(MaxHp, basis.MaxHp, maxHp),
            Apply(Defence, basis.Defence, defence), Apply(Dodge, basis.Dodge, dodge));

        static int Apply(int value, int source, byte quality)
        {
            if (quality is 0 or 100) return value;
            float delta = (quality - 100f) * 0.01f;
            float increment = source * delta;
            return checked(value + (int)MathF.Round(increment, MidpointRounding.AwayFromZero));
        }
    }
}

public sealed record EquipmentEffectMacro(uint EffectId, int MacroId, IReadOnlyList<float> Arguments);
public sealed record UnappliedEquipmentEffect(long InstanceId, EquipmentEffectMacro Macro)
{
    public uint? SetId { get; init; }
    public int? RequiredPieces { get; init; }
    public uint? RewardItemId { get; init; }
}
public sealed record StrengthenedEquipmentDefinition(uint ItemId, StrengthEquipmentKind Kind,
    EquipmentAttributeValues BaseAttributes, IReadOnlyList<EquipmentEffectMacro> BaseEffects,
    IReadOnlyList<(byte Level, EquipmentEffectMacro Macro)> Milestones, string Provenance);
public sealed record StrengthenedItemContribution(InventoryItem Item, StrengthenedEquipmentDefinition Definition,
    StrengtheningAttributeFactors Factors, EquipmentAttributeValues Attributes, IReadOnlyList<EquipmentEffectMacro> Effects,
    bool Active)
{
    public IReadOnlyList<EquipmentQualityComboContribution> QualityContributions { get; init; } = [];
    public ushort AttackAttribute { get; init; }
}

public sealed record StrengtheningAttributeProjection(CharacterInitialProfile Profile,
    PlayerOffensiveCacheSnapshot OffensiveCache, PlayerCombatCacheSnapshot DefensiveCache,
    MainWeaponCombatCapability? MainWeapon, IReadOnlyList<StrengthenedItemContribution> Contributions,
    IReadOnlyList<UnappliedEquipmentEffect> UnappliedEffects, string Provenance)
{
    public IReadOnlyList<EquipmentEffectEvent> EquipmentEvents { get; init; } = [];
    public PlayerEquipmentAttributeBaseline? AttributeBaseline { get; init; }
    public IReadOnlyList<EquipmentSetAttributeContribution> SetContributions { get; init; } = [];
}
public sealed record StrengtheningAttributeReceipt(InventorySnapshot Inventory,
    StrengtheningAttributeProjection Projection, bool AttributesChanged);
