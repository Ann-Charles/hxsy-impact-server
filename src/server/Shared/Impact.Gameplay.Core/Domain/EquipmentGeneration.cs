namespace Impact.Server.Domain;

public readonly record struct EquipmentQualityRange(byte Minimum, byte MaximumInclusive);

// Only quality/affix generation. Binding, expiry, reward selection and crafting
// remain the caller's source-specific transaction policy.
public sealed record EquipmentGenerationPolicy(ushort QualityCode,
    EquipmentQualityRange Attack, EquipmentQualityRange Critical, EquipmentQualityRange Speed,
    EquipmentQualityRange MaxHp, EquipmentQualityRange Defence, EquipmentQualityRange Dodge,
    IReadOnlyList<ItemQualityComboCandidate> Category0, IReadOnlyList<ItemQualityComboCandidate> Category1,
    byte Category0DrawCount, byte Category1DrawCount, byte ComboRatioMin, byte ComboRatioMaxExclusive)
{
    // Non-random template families can still draw current combo references.
    // Their native six quality bytes stay zero, never a made-up 100% roll.
    public bool GenerateAttributeQuality { get; init; } = true;

    public static EquipmentGenerationPolicy FromNpcShop(NpcShopEquipmentCreationPolicy policy)
    {
        if (policy.QualityCode is not (0 or 4))
            throw new InvalidDataException("Unsupported NPC equipment quality policy.");
        var range = new EquipmentQualityRange(policy.AttributeMin, policy.AttributeMax);
        return new(policy.QualityCode, range, range, range, range, range, range,
            policy.Category0, policy.Category1, policy.Category0DrawCount, policy.Category1DrawCount,
            policy.ComboRatioMin, policy.ComboRatioMaxExclusive);
    }
}

public sealed record EquipmentGenerationDefinition(uint TemplateId, int ItemType, byte RequiredLevel,
    EquipmentGenerationPolicy Policy, IReadOnlyList<uint> FixedEffectIds);
