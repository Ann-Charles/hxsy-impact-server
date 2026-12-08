using Impact.Server.Domain;

namespace Impact.Server.Persistence;

public sealed partial class PlayerWeaponResourceStore
{
    private CharacterAssetSnapshot ReadArchiveSource(long account, long character)
        => databasePath.Assets?.TryRead(account, character, out var state) == true ? state!
            : throw new CharacterAssetUnavailableException("Combat resource memory owner is not ready.");

    private PlayerWeaponResourceReceipt ValidateArchiveWeapon(long account, long character,
        MainWeaponCombatCapability expected, WeaponAttributePercentages? active, bool skill, uint? mask,
        Func<CharacterInitialProfile, uint>? healthProjection)
    {
        var state = ReadArchiveSource(account, character);
        var qualified = RequireQualifiedWeaponSnapshot(state.Profile, state.Inventory,
            expected, active, skill, mask, healthProjection);
        return new(state.Inventory, state.Inventory, qualified.Profile, qualified.Capability, false, false)
        { EquipmentProjection = qualified.Projection, ActiveAttributePercentages = active };
    }

    private PlayerWeaponResourceReceipt ValidateArchiveUnarmed(long account, long character,
        PlayerUnarmedCombatCapability expected, WeaponAttributePercentages? active,
        Func<CharacterInitialProfile, uint>? healthProjection)
    {
        var state = ReadArchiveSource(account, character);
        RequireExpectedGear(state.Inventory, expected.EquipmentContributions, expected.Profile.ActiveEquipmentGroup);
        var snapshot = ProjectSnapshot(state.Profile, state.Inventory, active);
        var qualified = snapshot.UnarmedCapability;
        if (qualified is null || qualified.SourceCache != expected.SourceCache || qualified.DefensiveCache != expected.DefensiveCache
            || qualified.Attacker != expected.Attacker || qualified.ActionId != expected.ActionId
            || qualified.EffectiveBaseRange != expected.EffectiveBaseRange || qualified.AttackComposition != expected.AttackComposition)
            throw new InvalidDataException("The current unarmed memory source no longer qualifies combat.");
        RequireDurableProfile(state.Profile, state.Inventory, healthProjection);
        RequireExpectedProfile(qualified.Profile, expected.Profile, expected.SourceCache);
        return healthProjection is null ? snapshot : ProjectSnapshotHealth(snapshot, healthProjection);
    }
}
