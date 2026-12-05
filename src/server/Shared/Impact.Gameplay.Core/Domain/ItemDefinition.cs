namespace Impact.Server.Domain;

public sealed record ItemDefinition(uint Id, int MaxStack, ushort InitialDurability,
    ushort? EquipmentSlot, bool? Usable, string Name)
{
    public int ItemType { get; init; }
    // Type56/part13 parameter0; item Quantity remains one. Native +56 is capacity.
    public ushort BagExpansionCapacity { get; init; }
    // Original column11 is the native QWORD +392; retain high bits for all consumers.
    public ulong StaticFlags { get; init; }
    public string IconReference { get; init; } = "";
    public string SourceName { get; init; } = "";
    public ushort ListingBodyTypeMask { get; init; } = ushort.MaxValue;
    // Equipment kind1 uses separate groups. A slot is meaningful only inside its group.
    // Ordinary equipment defaults to group0; confirmed costume definitions use group1.
    public ushort EquipmentGroup { get; init; }
    // Current .58 part12 permits two trophy slots; ordinary weapon placement
    // additionally depends on the character's primary/secondary class masks.
    public ushort? AlternateEquipmentSlot { get; init; }
    public string? EquipmentIssue { get; init; }
    public bool AllowsEquipmentSlot(ushort slot) => EquipmentSlot == slot ||
        EquipmentSlot is not null && AlternateEquipmentSlot == slot;
    public bool AllowsEquipmentQuantity(int quantity) => quantity == 1 ||
        EquipmentGroup == 2 && ItemType == 7002 && quantity > 0 && quantity <= MaxStack;
    public bool WireUsesDurability { get; init; }
    public byte RequiredLevel { get; init; }
    public byte MaximumLevel { get; init; }
    public ushort QualityCode { get; init; }
    public bool HasUnmappedGrowthLevel { get; init; }
    public ushort LifetimeUnit { get; init; }
    public uint LifetimeValue { get; init; }
    // Current definition+408/+412: -1 equipment score, positive partner ID and its score.
    public int ScoreQualificationReference { get; init; }
    public int RequiredQualificationScore { get; init; }
    public int RequiredTotalEidolonScore { get; init; }
    // Costume +404 is a four-body-type mask, not a male/female boolean.
    public ushort? BodyTypeMask { get; init; }
    // Type31 parameter0 may restrict the main weapon class; zero means unrestricted.
    // Checked against the persisted primary/secondary class state.
    public uint CostumeWeaponClassMask { get; init; }
    // Current type31 parameter1 is independent of original69. Nonzero skips
    // the native weapon-family equip gate; do not reapply a generic class gate.
    public int WeaponCostumeMode { get; init; }
    public bool HasCrossClassWeaponCostumeDisplay => EquipmentGroup == 1 && ItemType == 31 && WeaponCostumeMode != 0;
    public uint RequiredClassMask => HasCrossClassWeaponCostumeDisplay ? 0 : ClassMask;
    // Preserve original69 verbatim; its role is qualified by item family/mode.
    public uint ClassMask { get; init; }
    public IReadOnlyList<uint> EffectIds { get; init; } = Array.Empty<uint>();
}
