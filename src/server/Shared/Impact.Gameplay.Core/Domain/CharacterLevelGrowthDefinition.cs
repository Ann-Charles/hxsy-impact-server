namespace Impact.Server.Domain;

// Current C_Level fields consumed by the actual EquipmentWnd preview helpers.
// These are level inputs, before points/equipment/effects and cross-stat terms;
// possessing a row alone does not qualify a character's final combat attributes.
public sealed record CharacterLevelGrowthDefinition(ushort Level, EquipmentAttributeValues Attributes,
    string SourceSha256, string Provenance)
{
    // Original column2, current LevelRecord+8; the normal player UI queries Level+1.
    public ulong NormalExperienceThreshold { get; init; }
    public IReadOnlyList<byte> AttackPointProgress { get; init; } = [];
    public IReadOnlyList<byte> DefencePointProgress { get; init; } = [];
    public short StatPointDemandDivisor { get; init; }
}
