namespace Impact.Server.Domain;

// A source identity, not an Enchant ID. Separate weapon rows/columns retain
// their own cast admission and cooldown even when their Enchant ID matches.
public sealed record WeaponInfusionEventSource(uint ClassMask, ushort Slot, ushort Tier,
    uint PartnerId, byte Star, uint SoulRowId)
{
    public string Identity => $"weapon-infusion/{ClassMask}/{Slot}/{Tier}/{PartnerId}/{SoulRowId}";
    public void Validate()
    {
        if (!CharacterClassRules.IsClassMask(ClassMask) || Slot >= 8 || Tier >= 3 || PartnerId is 0 or > ushort.MaxValue
            || Star is < 1 or > 4 || SoulRowId == 0)
            throw new InvalidDataException("weapon-infusion-event-source-invalid");
    }
}

public sealed record WeaponInfusionEffectProjection(IReadOnlyList<PlayerAttributeSourceUpdate> Sources,
    IReadOnlyList<EquipmentEffectEvent> Events);

public sealed record WeaponInfusionRowAssessment(uint PartnerId, byte SourceStar, uint RowId,
    bool Supported, string Diagnostic);
