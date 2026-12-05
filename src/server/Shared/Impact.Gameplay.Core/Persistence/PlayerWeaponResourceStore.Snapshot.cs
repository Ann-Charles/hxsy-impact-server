using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;

namespace Impact.Server.Persistence;

public sealed partial class PlayerWeaponResourceStore
{
    // Routing uses the same configured wear policy as the actual resource
    // algorithm. A possible first-hit cost is a real asset dependency even if
    // its eventual RNG draw causes no decrement.
    internal bool MayCommitDurability => durabilityDecrementPercent > 0;
    // Online sessions supply their committed state. This projection performs no
    // business database access; the session caches it until its inputs change.
    public PlayerWeaponResourceReceipt ProjectSnapshot(CharacterInitialProfile profile,
        InventorySnapshot inventory, WeaponAttributePercentages? active = null)
    {
        var (calculated, capability, projection) = Calculate(profile, inventory, active);
        PlayerUnarmedCombatCapability? unarmed = null;
        if (capability is null)
            weapons.TryCreateUnarmed(calculated, inventory, active, out unarmed, out _);
        return new(inventory, inventory, calculated, capability, false, false)
        { EquipmentProjection = projection, UnarmedCapability = unarmed, ActiveAttributePercentages = active };
    }

    // Mutable HP is projected at use time, never retained as combat authority in
    // the equipment cache. Reuse all precomputed equipment/attribute channels.
    public static PlayerWeaponResourceReceipt ProjectSnapshotHealth(PlayerWeaponResourceReceipt snapshot,
        Func<CharacterInitialProfile, uint> project)
    {
        var current = snapshot.Profile with { CurrentHp = project(snapshot.Profile) };
        return snapshot with
        {
            Profile = current,
            Capability = snapshot.Capability is { } main ? main with { Profile = current } : null,
            UnarmedCapability = snapshot.UnarmedCapability is { } unarmed ? unarmed with { Profile = current } : null,
            EquipmentProjection = snapshot.EquipmentProjection is { } equipment ? equipment with
            { Profile = current, MainWeapon = snapshot.Capability is { } weapon ? weapon with { Profile = current } : null } : null
        };
    }

    public PlayerWeaponResourceReceipt CommitSnapshotSkill(long accountId, long characterId,
        PlayerWeaponResourceReceipt snapshot, WeaponAttributePercentages? active, uint requiredMask,
        Func<CharacterInitialProfile, uint> healthProjection, uint consumeItemTemplate = 0)
    {
        var weapon = RequireSnapshotWeapon(snapshot, requiredMask);
        if (databasePath.Assets is { } assets && consumeItemTemplate != 0)
        {
            // Live health belongs to the scene. Read it before taking the role
            // partition; old strict scene callbacks can acquire asset scopes.
            var hp = healthProjection(snapshot.Profile);
            return assets.Mutate<PlayerWeaponResourceReceipt>(accountId, characterId, context =>
                PlanFixedSnapshotSkill(context, snapshot, active, requiredMask, hp, consumeItemTemplate));
        }
        // A real asset mutation still rechecks the complete persisted source in
        // the existing transaction, and consumes through the common entrance.
        return consumeItemTemplate == 0 ? ProjectSnapshotHealth(snapshot, healthProjection)
            : CommitSkill(accountId, characterId, weapon, active, requiredMask, healthProjection, consumeItemTemplate);
    }

    public PlayerWeaponResourceReceipt CommitSnapshotWear(long accountId, long characterId,
        PlayerWeaponResourceReceipt snapshot, ICandidateOrdinaryMeleeRandom random,
        WeaponAttributePercentages? active, bool skill, uint? requiredMask,
        Func<CharacterInitialProfile, uint> healthProjection)
    {
        var weapon = RequireSnapshotWeapon(snapshot, skill ? requiredMask!.Value : 0);
        if (durabilityDecrementPercent is < 0 or > 100)
            throw new InvalidOperationException("The explicit durability chance must be in 0..100.");
        var roll = random.Next(100);
        if (roll is < 0 or >= 100) throw new InvalidOperationException("Durability RNG returned an invalid roll.");
        if (roll >= durabilityDecrementPercent || weapon.Weapon.Durability == 0)
            return ProjectSnapshotHealth(snapshot, healthProjection);
        if (databasePath.Assets is { } assets)
        {
            var hp = healthProjection(snapshot.Profile);
            return assets.Mutate<PlayerWeaponResourceReceipt>(accountId, characterId, context =>
                PlanFixedSnapshotWear(context, snapshot, roll, active, skill, requiredMask, hp));
        }
        // The draw is made once. A real decrement is one write transaction,
        // retaining owner, gear, permanent profile and source validation.
        using var connection = BusinessDatabase.OpenForCharacter(databasePath, characterId);
        using var transaction = connection.BeginTransaction();
        var receipt = CommitWeaponWearInTransaction(connection, transaction, accountId, characterId,
            weapon, () => roll, active, skill, requiredMask, healthProjection, save: true);
        transaction.Commit();
        return receipt;
    }

    // One pure resource algorithm for the old same-process entrance and the
    // Game/Map prepared proposal. Fixed RNG and observed HP are inert values;
    // neither method owns SQL, scene callbacks or actual inventory acceptance.
    public CharacterAssetMutation<PlayerWeaponResourceReceipt> PlanFixedSnapshotSkill(CharacterAssetMutationContext context,
        PlayerWeaponResourceReceipt snapshot, WeaponAttributePercentages? active, uint requiredMask,
        uint observedHp, uint consumeItemTemplate)
    {
        var state = context.State; var weapon = RequireSnapshotWeapon(snapshot, requiredMask);
        uint ProjectHealth(CharacterInitialProfile proposed) => Math.Min(observedHp, proposed.MaxHp);
        RequireQualifiedWeaponSnapshot(state.Profile, state.Inventory, weapon, active, true, requiredMask, ProjectHealth);
        if (consumeItemTemplate == 0)
            return new(state.Inventory, state.Profile, ProjectSnapshotHealth(snapshot, ProjectHealth)) { Changed = false };
        var consumption = InventoryConsumptionStore.PlanByTemplate(state.Inventory.Items, state.Owner.CharacterId,
            consumeItemTemplate, 1, new HashSet<ushort> { 0 }).ToDictionary(plan => plan.Before.InstanceId);
        var after = new InventorySnapshot(state.Inventory.Containers, state.Inventory.Items
            .Where(item => !consumption.TryGetValue(item.InstanceId, out var plan) || plan.Remaining != 0)
            .Select(item => consumption.TryGetValue(item.InstanceId, out var plan) ? item with { Quantity = plan.Remaining } : item).ToArray());
        var projected = Calculate(state.Profile, after, active, ProjectHealth);
        var receipt = new PlayerWeaponResourceReceipt(state.Inventory, after, projected.Profile, projected.Capability, false, false)
        { EquipmentProjection = projected.Projection, ActiveAttributePercentages = active };
        return new(after, state.Profile, receipt);
    }

    public CharacterAssetMutation<PlayerWeaponResourceReceipt> PlanFixedSnapshotWear(CharacterAssetMutationContext context,
        PlayerWeaponResourceReceipt snapshot, int fixedRoll, WeaponAttributePercentages? active, bool skill,
        uint? requiredMask, uint observedHp)
    {
        if (fixedRoll is < 0 or >= 100 || durabilityDecrementPercent is < 0 or > 100)
            throw new InvalidDataException("The original fixed wear roll/policy is invalid.");
        var state = context.State; var weapon = RequireSnapshotWeapon(snapshot, skill ? requiredMask!.Value : 0);
        uint ProjectHealth(CharacterInitialProfile proposed) => Math.Min(observedHp, proposed.MaxHp);
        RequireQualifiedWeaponSnapshot(state.Profile, state.Inventory, weapon, active, skill, requiredMask, ProjectHealth);
        if (fixedRoll >= durabilityDecrementPercent || weapon.Weapon.Durability == 0)
            return new(state.Inventory, state.Profile, ProjectSnapshotHealth(snapshot, ProjectHealth)) { Changed = false };
        var after = new InventorySnapshot(state.Inventory.Containers, state.Inventory.Items.Select(item => item.InstanceId == weapon.Weapon.InstanceId
            ? item with { Durability = checked((ushort)(item.Durability - 1)) } : item).ToArray());
        var projected = Calculate(state.Profile, after, active, ProjectHealth);
        var durable = Calculate(state.Profile, after, null).Profile;
        var receipt = new PlayerWeaponResourceReceipt(state.Inventory, after, projected.Profile, projected.Capability, true,
            AttributesDiffer(state.Profile, projected.Profile, ignoreCurrentHp: true))
        {
            EquipmentProjection = projected.Projection, ActiveAttributePercentages = active,
            PersistentAttributesChanged = AttributesDiffer(state.Profile, durable, ignoreCurrentHp: true)
        };
        return new(after, durable, receipt);
    }

    private static MainWeaponCombatCapability RequireSnapshotWeapon(PlayerWeaponResourceReceipt snapshot, uint mask)
    {
        if (snapshot.Capability is not { CanResolveOutgoingCombat: true } weapon
            || !weapon.MeetsSkillWeapon(mask, snapshot.Profile.Level))
            throw new InvalidDataException("The committed combat equipment snapshot does not qualify the weapon.");
        return weapon;
    }
}
