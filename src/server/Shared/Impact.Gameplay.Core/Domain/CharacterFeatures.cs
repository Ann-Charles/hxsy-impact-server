namespace Impact.Server.Domain;

// Local durable feature keys. These are not native capability IDs or bits.
public static class CharacterFeatures
{
    public const string WeaponGems = "weapon-gems";
    public const string DungeonEntry = "dungeon-entry";
    public static bool Known(string feature) => feature is WeaponGems or DungeonEntry;
    public static bool Has(CharacterInitialProfile profile, string feature) => profile.UnlockedFeatures.Contains(feature, StringComparer.Ordinal);
    public static CharacterInitialProfile Grant(CharacterInitialProfile profile, string feature)
    {
        if (!Known(feature)) throw new InvalidDataException($"Unknown character feature reward: {feature}.");
        return Has(profile, feature) ? profile : profile with
        { UnlockedFeatures = Array.AsReadOnly(profile.UnlockedFeatures.Append(feature).Order(StringComparer.Ordinal).ToArray()) };
    }
}

// Internal ownership address only; the native gem cache has a separate protocol.
public static class WeaponGemInventory
{
    public const ushort ContainerId = 4;
    public static InventoryContainer Container(ushort capacity) => new(ContainerId, capacity, InventoryContainerKind.WeaponGem);
}
