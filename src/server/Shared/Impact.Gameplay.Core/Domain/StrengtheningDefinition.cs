namespace Impact.Server.Domain;

public enum StrengthMaterialKind { Ordinary, Blessing, Apprentice, Potential }
public enum StrengthEquipmentKind { Weapon, Armor, Accessory, Costume, Mount }
public sealed record StrengthEquipmentDefinition(uint ItemId, StrengthEquipmentKind Kind);
public sealed record StrengthMaterialDefinition(uint ItemId, StrengthMaterialKind Kind,
    StrengthEquipmentKind? EquipmentKind, int MinimumLevel, int MaximumLevel, int GuaranteedLevel = 0,
    uint MinimumItemId = 0, uint MaximumItemId = 0);
public sealed record StrengthLevelRule(int TargetLevel, int SuccessBasisPoints, int PotentialGain,
    int PotentialThreshold, long GoldCost, int MultiplierBasisPoints);
public sealed record StrengtheningPolicy(long Revision, bool Enabled, int MaximumLevel, int MaximumBatch,
    long InitialGold, byte BindFlag, IReadOnlyDictionary<int, StrengthLevelRule> Levels);
public enum StrengtheningError
{
    Disabled, InvalidRequest, InvalidSlot, EmptySlot, UnsupportedEquipment, UnsupportedMaterial,
    WrongMaterial, InvalidEquipmentState, LevelLimit, NotEnoughMaterial, NotEnoughGold, InvalidProfile
}
public sealed class StrengtheningOperationException(StrengtheningError error) : Exception($"Strengthening rejected: {error}.")
{
    public StrengtheningError Error { get; } = error;
}
public sealed record StrengtheningResult(InventorySnapshot Before, InventorySnapshot After,
    CharacterInitialProfile Profile, InventoryItem Equipment, int Attempts, int Promotions, long GoldSpent,
    long ConfigurationRevision)
{
    public PlayerWeaponResourceReceipt? EquipmentReceipt { get; init; }
}
