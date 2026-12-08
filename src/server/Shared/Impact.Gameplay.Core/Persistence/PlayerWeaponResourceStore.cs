using System.Text.Json;
using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Persistence.Archive;

namespace Impact.Server.Persistence;

// The V15 P20=3 chance is an explicit candidate policy. Current key20 is absent;
// it is never treated as an implicit zero. No account receives a weapon here.
public sealed partial class PlayerWeaponResourceStore(BusinessDatabaseTarget databasePath, ClientMainWeaponCatalog weapons,
    int durabilityDecrementPercent = 3)
{
    internal BusinessDatabaseTarget DatabasePath => databasePath;
    internal int DurabilityDecrementPercent => durabilityDecrementPercent;
    public PlayerWeaponResourceReceipt Recalculate(long accountId, long characterId,
        WeaponAttributePercentages? activeAttributePercentages = null,
        Func<CharacterInitialProfile, uint>? healthProjection = null)
    {
        if (databasePath.IsArchive)
        {
            if (databasePath.Assets?.Commands.CurrentExecution is null)
                return ArchiveMemoryOperation.Run(databasePath, accountId, characterId,
                    () => Recalculate(accountId, characterId, activeAttributePercentages, healthProjection));
            return databasePath.Assets!.Mutate(accountId, characterId, source =>
            {
                var projected = RecalculateSnapshot(source.State.Profile, source.State.Inventory,
                    source.State.Inventory, activeAttributePercentages, healthProjection);
                return new CharacterAssetMutation<PlayerWeaponResourceReceipt>(source.State.Inventory,
                    projected.PersistentProfile, projected.Receipt) { Changed = projected.Receipt.PersistentAttributesChanged };
            });
        }
        return BusinessDatabaseTransactions.CommitIfChanged(databasePath,
            (connection, transaction) =>
            {
                var candidate = RecalculateCore(connection, transaction, accountId, characterId,
                    activeAttributePercentages, healthProjection, save: false);
                return (candidate, candidate.PersistentAttributesChanged);
            },
            (connection, transaction) => RecalculateInTransaction(connection, transaction,
                accountId, characterId, activeAttributePercentages, healthProjection));
    }

    // Equipment/strengthening callers write the instance and currency first,
    // then rebuild all caches before their own outer transaction commits.
    public PlayerWeaponResourceReceipt RecalculateInTransaction(BusinessConnection connection,
        BusinessTransaction transaction, long accountId, long characterId,
        WeaponAttributePercentages? activeAttributePercentages = null,
        Func<CharacterInitialProfile, uint>? healthProjection = null)
        => RecalculateCore(connection, transaction, accountId, characterId,
            activeAttributePercentages, healthProjection, save: true);

    private PlayerWeaponResourceReceipt RecalculateCore(BusinessConnection connection,
        BusinessTransaction transaction, long accountId, long characterId,
        WeaponAttributePercentages? activeAttributePercentages,
        Func<CharacterInitialProfile, uint>? healthProjection, bool save)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(transaction);
        if (transaction.Connection != connection) throw new ArgumentException("Transaction connection differs.", nameof(transaction));
        return RecalculateInTransaction(new CharacterAssetReadContext(connection, transaction, accountId, characterId),
            activeAttributePercentages, healthProjection, save);
    }

    internal PlayerWeaponResourceReceipt RecalculateInTransaction(CharacterAssetReadContext state,
        WeaponAttributePercentages? activeAttributePercentages = null,
        Func<CharacterInitialProfile, uint>? healthProjection = null, bool save = true)
    {
        var connection = state.Connection;
        var transaction = state.Transaction;
        var characterId = state.CharacterId;
        var before = state.Inventory;
        var profile = state.Profile;
        if (profile.MaxHp == 0) throw new InvalidDataException("Weapon resources require a valid current maximum HP.");
        var (calculated, capability, projection) = Calculate(profile, before, activeAttributePercentages, healthProjection);
        var durable = activeAttributePercentages is null ? calculated
            : Calculate(profile, before, null, healthProjection).Profile;
        var persistentChanged = AttributesDiffer(profile, durable, databasePath.RuntimeHealth.IsTracked(characterId));
        if (persistentChanged && save)
        {
            SaveAttributes(connection, transaction, characterId, durable);
            state.AfterProfileWrite(durable);
        }
        return new(before, before, calculated, capability, false, AttributesDiffer(profile, calculated))
        { EquipmentProjection = projection, PersistentAttributesChanged = persistentChanged, ActiveAttributePercentages = activeAttributePercentages };
    }

    // Temporary effect transitions use the same attribute algorithm, without
    // saving effect percentages or forcing a health checkpoint.
    public PlayerWeaponResourceReceipt Project(long accountId, long characterId,
        WeaponAttributePercentages? active = null, Func<CharacterInitialProfile, uint>? healthProjection = null)
    {
        if (databasePath.IsArchive)
        {
            if (databasePath.Assets?.TryRead(accountId, characterId, out var state) == true)
            {
                var projected = ProjectSnapshot(state!.Profile, state.Inventory, active);
                return healthProjection is null ? projected : ProjectSnapshotHealth(projected, healthProjection);
            }
            return ArchiveMemoryOperation.Run(databasePath, accountId, characterId,
                () => Project(accountId, characterId, active, healthProjection));
        }
        using var connection = BusinessDatabase.Open(databasePath, readOnly: true);
        using var transaction = connection.BeginTransaction(deferred: true, readOnly: true);
        var result = RecalculateCore(connection, transaction, accountId, characterId, active, healthProjection, save: false);
        transaction.Commit();
        return result;
    }

    // Current supported target skills have no mapped resource columns35..37.
    // This validates the entire source before committing a no-mutation receipt;
    // skill weapon wear is not inferred from the ordinary-attack path.
    public PlayerWeaponResourceReceipt CommitSkill(long accountId, long characterId,
        MainWeaponCombatCapability expected, WeaponAttributePercentages? activeAttributePercentages,
        uint? requiredWeaponMask = null, Func<CharacterInitialProfile, uint>? healthProjection = null,
        uint consumeItemTemplate = 0)
    {
        ArgumentNullException.ThrowIfNull(expected);
        if (!expected.CanResolveOutgoingCombat)
            throw new InvalidDataException(ClientMainWeaponCatalog.DescribeUnappliedEffects(expected.UnappliedEffects));
        if (databasePath.IsArchive)
            return ArchiveMemoryOperation.Run(databasePath, accountId, characterId, () =>
            {
                var preparedMask = requiredWeaponMask ?? expected.Definition.WeaponClassMask;
                var snapshot = ValidateArchiveWeapon(accountId, characterId, expected, activeAttributePercentages, true, preparedMask, healthProjection);
                return CommitSnapshotSkill(accountId, characterId, snapshot, activeAttributePercentages, preparedMask,
                    healthProjection ?? (p => p.CurrentHp), consumeItemTemplate);
            });
        using var connection = BusinessDatabase.OpenForCharacter(databasePath, characterId, readOnly: consumeItemTemplate == 0);
        using var transaction = connection.BeginTransaction(deferred: consumeItemTemplate == 0, readOnly: consumeItemTemplate == 0);
        BusinessDatabase.RequireOwner(connection, transaction, accountId, characterId);
        var inventory = InventoryStore.ReadSnapshot(connection, transaction, characterId);
        var profile = ReadProfile(connection, transaction, characterId);
        RequireExpectedGear(inventory, expected.EquipmentContributions, expected.Profile.ActiveEquipmentGroup);
        var (calculated, capability, projection) = Calculate(profile, inventory, activeAttributePercentages, healthProjection);
        RequireDurableProfile(profile, inventory, healthProjection);
        RequireExpectedProfile(calculated, expected.Profile, expected.SourceCache);
        uint mask = requiredWeaponMask ?? expected.Definition.WeaponClassMask;
        if (capability is null || !capability.CanResolveOutgoingCombat
            || capability.Weapon != expected.Weapon || capability.SourceCache != expected.SourceCache
            || capability.Attacker != expected.Attacker || capability.FinalMagicDamage != expected.FinalMagicDamage
            || capability.ActionId != expected.ActionId || capability.EffectiveBaseRange != expected.EffectiveBaseRange
            || capability.AttackComposition != expected.AttackComposition
            || !capability.MeetsSkillWeapon(mask, profile.Level))
            throw new InvalidDataException("The complete current weapon/profile/effect snapshot no longer qualifies the skill.");
        if (consumeItemTemplate != 0)
            InventoryConsumptionStore.ConsumeByTemplate(connection, transaction, characterId, consumeItemTemplate, 1,
                new HashSet<ushort> { 0 });
        var after = consumeItemTemplate == 0 ? inventory : InventoryStore.ReadSnapshot(connection, transaction, characterId);
        transaction.Commit();
        return new(inventory, after, calculated, capability, false, false)
        { EquipmentProjection = projection, ActiveAttributePercentages = activeAttributePercentages };
    }

    // Explicit current empty main hand has no durability mutation. Changed
    // armor/potential/bind data still invalidates its whole equipment receipt.
    public PlayerWeaponResourceReceipt CommitUnarmed(long accountId, long characterId,
        PlayerUnarmedCombatCapability expected, WeaponAttributePercentages? activeAttributePercentages,
        Func<CharacterInitialProfile, uint>? healthProjection = null)
    {
        ArgumentNullException.ThrowIfNull(expected);
        if (expected.UnappliedEffects.Count > 0)
            throw new InvalidDataException(ClientMainWeaponCatalog.DescribeUnappliedEffects(expected.UnappliedEffects));
        if (databasePath.IsArchive)
            return ArchiveMemoryOperation.Run(databasePath, accountId, characterId, () =>
                ValidateArchiveUnarmed(accountId, characterId, expected, activeAttributePercentages, healthProjection));
        using var connection = BusinessDatabase.Open(databasePath);
        using var transaction = connection.BeginTransaction(deferred: true, readOnly: true);
        BusinessDatabase.RequireOwner(connection, transaction, accountId, characterId);
        var inventory = InventoryStore.ReadSnapshot(connection, transaction, characterId);
        var profile = ReadProfile(connection, transaction, characterId);
        RequireExpectedGear(inventory, expected.EquipmentContributions, expected.Profile.ActiveEquipmentGroup);
        if (!weapons.TryCreateUnarmed(profile, inventory, activeAttributePercentages, out var qualified, out var reason)
            || qualified.SourceCache != expected.SourceCache || qualified.DefensiveCache != expected.DefensiveCache
            || qualified.Attacker != expected.Attacker || qualified.ActionId != expected.ActionId
            || qualified.EffectiveBaseRange != expected.EffectiveBaseRange
            || qualified.AttackComposition != expected.AttackComposition)
            throw new InvalidDataException(reason ?? "The complete unarmed profile/effect snapshot no longer qualifies combat.");
        RequireDurableProfile(profile, inventory, healthProjection);
        RequireExpectedProfile(qualified.Profile, expected.Profile, expected.SourceCache);
        if (!weapons.TryRebuildEquipment(profile, inventory, activeAttributePercentages, out var projection, out reason))
            throw new InvalidDataException(reason);
        if (healthProjection is not null)
        {
            qualified = qualified with { Profile = qualified.Profile with { CurrentHp = healthProjection(qualified.Profile) } };
            projection = projection with { Profile = qualified.Profile };
        }
        transaction.Commit();
        return new(inventory, inventory, qualified.Profile, null, false, false)
        { EquipmentProjection = projection, UnarmedCapability = qualified, ActiveAttributePercentages = activeAttributePercentages };
    }

    // Called synchronously under the scene's qualification gate, before hit RNG.
    // Rechecks the actual instance and complete offensive cache inside SQLite.
    public PlayerWeaponResourceReceipt ValidateOrdinary(long accountId, long characterId,
        MainWeaponCombatCapability expected, WeaponAttributePercentages? activeAttributePercentages = null,
        Func<CharacterInitialProfile, uint>? healthProjection = null)
    {
        ArgumentNullException.ThrowIfNull(expected);
        if (!expected.CanResolveOutgoingCombat)
            throw new InvalidDataException(ClientMainWeaponCatalog.DescribeUnappliedEffects(expected.UnappliedEffects));
        if (durabilityDecrementPercent is < 0 or > 100)
            throw new InvalidOperationException("The explicit durability chance must be in 0..100.");
        if (databasePath.IsArchive)
            return ArchiveMemoryOperation.Run(databasePath, accountId, characterId, () =>
                ValidateArchiveWeapon(accountId, characterId, expected, activeAttributePercentages, false, null, healthProjection));
        using var connection = BusinessDatabase.Open(databasePath);
        using var transaction = connection.BeginTransaction(deferred: true, readOnly: true);
        BusinessDatabase.RequireOwner(connection, transaction, accountId, characterId);
        var inventory = InventoryStore.ReadSnapshot(connection, transaction, characterId);
        var profile = ReadProfile(connection, transaction, characterId);
        var (qualifiedProfile, capability, projection) = RequireQualifiedWeaponSnapshot(profile, inventory,
            expected, activeAttributePercentages, false, null, healthProjection);
        transaction.Commit();
        return new(inventory, inventory, qualifiedProfile, capability, false, false)
        { EquipmentProjection = projection, ActiveAttributePercentages = activeAttributePercentages };
    }

    // Only the actual Character.Attack phase consumes durability. Validation
    // above can precede Fury, which may kill the victim and end that attack.
    public PlayerWeaponResourceReceipt CommitOrdinary(long accountId, long characterId,
        MainWeaponCombatCapability expected, ICandidateOrdinaryMeleeRandom random,
        WeaponAttributePercentages? activeAttributePercentages = null, Func<CharacterInitialProfile, uint>? healthProjection = null)
        => CommitWeaponWear(accountId, characterId, expected, random, activeAttributePercentages, false, null, healthProjection);

    // Invoke once on the qualified first native skill hit, not on cast start.
    // V15 A9A3AD passes skill=true. Complete 981AF0 assembly proves that bool is
    // unused and both paths read P20; the absent current key stays candidate3.
    public PlayerWeaponResourceReceipt CommitSkillHit(long accountId, long characterId,
        MainWeaponCombatCapability expected, ICandidateOrdinaryMeleeRandom random,
        WeaponAttributePercentages? activeAttributePercentages, uint requiredWeaponMask, Func<CharacterInitialProfile, uint>? healthProjection = null)
        => CommitWeaponWear(accountId, characterId, expected, random, activeAttributePercentages, true, requiredWeaponMask, healthProjection);

    private PlayerWeaponResourceReceipt CommitWeaponWear(long accountId, long characterId,
        MainWeaponCombatCapability expected, ICandidateOrdinaryMeleeRandom random,
        WeaponAttributePercentages? activeAttributePercentages, bool skill, uint? requiredWeaponMask,
        Func<CharacterInitialProfile, uint>? healthProjection)
    {
        ArgumentNullException.ThrowIfNull(expected);
        ArgumentNullException.ThrowIfNull(random);
        if (!expected.CanResolveOutgoingCombat)
            throw new InvalidDataException(ClientMainWeaponCatalog.DescribeUnappliedEffects(expected.UnappliedEffects));
        if (durabilityDecrementPercent is < 0 or > 100)
            throw new InvalidOperationException("The explicit durability chance must be in 0..100.");
        if (databasePath.IsArchive)
            return ArchiveMemoryOperation.Run(databasePath, accountId, characterId, () =>
            {
                var snapshot = ValidateArchiveWeapon(accountId, characterId, expected, activeAttributePercentages,
                    skill, requiredWeaponMask, healthProjection);
                return CommitSnapshotWear(accountId, characterId, snapshot, random, activeAttributePercentages,
                    skill, requiredWeaponMask, healthProjection ?? (p => p.CurrentHp));
            });
        int roll = -1;
        return BusinessDatabaseTransactions.CommitIfChanged(databasePath,
            (connection, transaction) =>
            {
                var candidate = CommitWeaponWearInTransaction(connection, transaction, accountId, characterId,
                    expected, () => roll = random.Next(100), activeAttributePercentages, skill,
                    requiredWeaponMask, healthProjection, save: false);
                return (candidate, candidate.DurabilityChanged || candidate.PersistentAttributesChanged);
            },
            (connection, transaction) => CommitWeaponWearInTransaction(connection, transaction,
                accountId, characterId, expected, () => roll, activeAttributePercentages, skill,
                requiredWeaponMask, healthProjection, save: true));
    }

    private PlayerWeaponResourceReceipt CommitWeaponWearInTransaction(BusinessConnection connection,
        BusinessTransaction transaction, long accountId, long characterId, MainWeaponCombatCapability expected,
        Func<int> draw, WeaponAttributePercentages? activeAttributePercentages, bool skill,
        uint? requiredWeaponMask, Func<CharacterInitialProfile, uint>? healthProjection, bool save)
    {
        BusinessDatabase.RequireOwner(connection, transaction, accountId, characterId);
        var before = InventoryStore.ReadSnapshot(connection, transaction, characterId);
        var profile = ReadProfile(connection, transaction, characterId);
        var (qualifiedProfile, _, _) = RequireQualifiedWeaponSnapshot(profile, before, expected,
            activeAttributePercentages, skill, requiredWeaponMask, healthProjection);
        int roll = draw();
        if (roll is < 0 or >= 100) throw new InvalidOperationException("Durability RNG returned an invalid roll.");
        var decrement = durabilityDecrementPercent > roll && expected.Weapon.Durability > 0;
        if (decrement && save)
        {
            SaveDurability(connection, transaction, characterId, expected.Weapon, checked((ushort)(expected.Weapon.Durability - 1)));
        }
        var after = decrement && save ? InventoryStore.ReadSnapshot(connection, transaction, characterId) : before;
        var (committed, capability, projection) = Calculate(qualifiedProfile, after, activeAttributePercentages, healthProjection);
        var durable = activeAttributePercentages is null ? committed : Calculate(profile, after, null, healthProjection).Profile;
        var persistentChanged = AttributesDiffer(profile, durable, databasePath.RuntimeHealth.IsTracked(characterId));
        if (persistentChanged && save) SaveAttributes(connection, transaction, characterId, durable);
        return new(before, after, committed, capability, decrement, AttributesDiffer(profile, committed))
        { EquipmentProjection = projection, PersistentAttributesChanged = persistentChanged, ActiveAttributePercentages = activeAttributePercentages };
    }

    private (CharacterInitialProfile Profile, MainWeaponCombatCapability Capability,
        StrengtheningAttributeProjection? Projection) RequireQualifiedWeaponSnapshot(
        CharacterInitialProfile profile, InventorySnapshot before, MainWeaponCombatCapability expected,
        WeaponAttributePercentages? activeAttributePercentages, bool skill, uint? requiredWeaponMask,
        Func<CharacterInitialProfile, uint>? healthProjection)
    {
        var (qualifiedProfile, qualified, projection) = Calculate(profile, before, activeAttributePercentages, healthProjection);
        if (weapons.RebuildsFullEquipment)
        {
            RequireDurableProfile(profile, before, healthProjection);
            RequireExpectedProfile(qualifiedProfile, expected.Profile, expected.SourceCache);
            RequireExpectedGear(before, expected.EquipmentContributions, expected.Profile.ActiveEquipmentGroup);
        }
        if (!PlayerOffensiveCacheSnapshot.TryCreate(qualifiedProfile, out var cache) || cache != expected.SourceCache
            || profile.Level != expected.Profile.Level || qualifiedProfile.DerivedField60 != expected.Profile.DerivedField60
            || before.Items.SingleOrDefault(item => item.ContainerId == expected.Weapon.ContainerId
                && item.Slot == expected.Weapon.Slot) != expected.Weapon)
            throw new InvalidDataException("The weapon or offensive profile changed before durability commit.");
        if (qualified is null || qualified.Weapon != expected.Weapon
            || !qualified.CanResolveOutgoingCombat || qualified.SourceCache != expected.SourceCache
            || qualified.Attacker != expected.Attacker || qualified.AttackComposition != expected.AttackComposition
            || (skill && !qualified.MeetsSkillWeapon(requiredWeaponMask!.Value, profile.Level)))
            throw new InvalidDataException("The latest weapon definition no longer qualifies the attack.");
        return (qualifiedProfile, qualified, projection);
    }

    private void RequireDurableProfile(CharacterInitialProfile profile, InventorySnapshot inventory,
        Func<CharacterInitialProfile, uint>? healthProjection)
    {
        if (AttributesDiffer(profile, Calculate(profile, inventory, null, healthProjection).Profile, healthProjection is not null))
            throw new InvalidDataException("The persisted permanent equipment/profile snapshot no longer qualifies combat.");
    }

    private (CharacterInitialProfile Profile, MainWeaponCombatCapability? Capability, StrengtheningAttributeProjection? Projection) Calculate(
        CharacterInitialProfile profile, InventorySnapshot inventory, WeaponAttributePercentages? activeAttributePercentages,
        Func<CharacterInitialProfile, uint>? healthProjection = null)
        => PlayerCombatEquipmentProjection.Calculate(weapons, profile, inventory,
            activeAttributePercentages, healthProjection);

    private static bool AttributesDiffer(CharacterInitialProfile before, CharacterInitialProfile after, bool ignoreCurrentHp = false) =>
        before.WeaponExpert != after.WeaponExpert
        || before.WeaponInfusion != after.WeaponInfusion
        ||
        before.EquipmentAttributeBaseline != after.EquipmentAttributeBaseline
        || before.DerivedAttributePercentages != after.DerivedAttributePercentages
        || !ignoreCurrentHp && before.CurrentHp != after.CurrentHp || before.MaxHp != after.MaxHp
        || before.DerivedField32 != after.DerivedField32 || before.DerivedField36 != after.DerivedField36
        || before.DerivedField40 != after.DerivedField40 || before.DerivedField48 != after.DerivedField48
        || before.DerivedField52 != after.DerivedField52 || before.DerivedField56 != after.DerivedField56
        || before.DerivedField60 != after.DerivedField60 || before.DerivedField68 != after.DerivedField68
        || before.DerivedField72 != after.DerivedField72 || before.DerivedField76 != after.DerivedField76
        || before.DerivedField80 != after.DerivedField80 || before.PacketField180 != after.PacketField180;

    private static void RequireExpectedProfile(CharacterInitialProfile observed, CharacterInitialProfile expected,
        PlayerOffensiveCacheSnapshot expectedCache)
    {
        if (!PlayerOffensiveCacheSnapshot.TryCreate(observed, out var cache) || cache != expectedCache
            || !PlayerCombatCacheSnapshot.TryCreate(observed, out var defense)
            || !PlayerCombatCacheSnapshot.TryCreate(expected, out var expectedDefense) || defense != expectedDefense
            || observed.EquipmentAttributeBaseline != expected.EquipmentAttributeBaseline
            || observed.DerivedAttributePercentages != expected.DerivedAttributePercentages
            || observed.MaxHp != expected.MaxHp || observed.PacketField176 != expected.PacketField176
            || observed.SurvivalGhostMode != expected.SurvivalGhostMode)
            throw new InvalidDataException("The complete current offensive/defensive profile changed before resource validation.");
        // Current HP is read afresh; a legal HP change does not alter this
        // equipment/offensive qualification and is never overwritten by expected.
    }

    private void RequireExpectedGear(InventorySnapshot inventory, IReadOnlyList<StrengthenedItemContribution> expected, ushort activeEquipmentGroup = 0)
    {
        if (!weapons.RebuildsFullEquipment)
            throw new InvalidDataException("Complete current equipment snapshot validation requires its mapped adapter.");
        var groups = inventory.Containers.Where(c => InventoryEquipmentScope.ContributesAttributes(c, activeEquipmentGroup)).ToArray();
        var groupIds = groups.Select(group => group.Id).ToHashSet();
        if (groups.Count(group => group.Kind == InventoryContainerKind.Equipment && group.GroupId == activeEquipmentGroup) != 1
            || groups.Count(group => group.Kind == InventoryContainerKind.Equipment && group.GroupId == 1) > 1
            || !inventory.Items.Where(i => groupIds.Contains(i.ContainerId)).OrderBy(i => i.InstanceId)
            .SequenceEqual(expected.Select(c => c.Item).OrderBy(i => i.InstanceId)))
            throw new InvalidDataException("The complete equipped instance snapshot changed before resource validation.");
    }

    private static CharacterInitialProfile ReadProfile(BusinessConnection connection, BusinessTransaction transaction, long id)
    {
        var profile = CharacterAssetReadContext.ReadProfile(connection, transaction, id);
        if (profile.MaxHp == 0) throw new InvalidDataException("Weapon resources require a valid current maximum HP.");
        return profile;
    }

    internal static void SaveAttributes(BusinessConnection connection, BusinessTransaction transaction,
        long characterId, CharacterInitialProfile profile)
    {
        // Preserve currencies, progress and future unknown metadata while
        // atomically updating permanent attributes. The common patch boundary
        // excludes online HP; its scene publication remains the caller's job.
        CharacterProfilePersistence.Patch(connection, transaction, characterId, new Dictionary<string, object?>
        {
            [nameof(CharacterInitialProfile.CurrentHp)] = profile.CurrentHp,
            [nameof(CharacterInitialProfile.WeaponExpert)] = profile.WeaponExpert,
            [nameof(CharacterInitialProfile.MaxHp)] = profile.MaxHp,
            [nameof(CharacterInitialProfile.DerivedField32)] = profile.DerivedField32,
            [nameof(CharacterInitialProfile.DerivedField36)] = profile.DerivedField36,
            [nameof(CharacterInitialProfile.DerivedField40)] = profile.DerivedField40,
            [nameof(CharacterInitialProfile.DerivedField48)] = profile.DerivedField48,
            [nameof(CharacterInitialProfile.DerivedField52)] = profile.DerivedField52,
            [nameof(CharacterInitialProfile.DerivedField56)] = profile.DerivedField56,
            [nameof(CharacterInitialProfile.DerivedField60)] = profile.DerivedField60,
            [nameof(CharacterInitialProfile.DerivedField68)] = profile.DerivedField68,
            [nameof(CharacterInitialProfile.DerivedField72)] = profile.DerivedField72,
            [nameof(CharacterInitialProfile.DerivedField76)] = profile.DerivedField76,
            [nameof(CharacterInitialProfile.DerivedField80)] = profile.DerivedField80,
            [nameof(CharacterInitialProfile.PacketField180)] = profile.PacketField180,
            [nameof(CharacterInitialProfile.EquipmentAttributeBaseline)] = profile.EquipmentAttributeBaseline,
            [nameof(CharacterInitialProfile.DerivedAttributePercentages)] = profile.DerivedAttributePercentages
        });
    }

    private static BusinessCommand Command(BusinessConnection connection, BusinessTransaction transaction, string sql, long characterId)
    {
        var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        command.Parameters.AddWithValue("@character", characterId);
        return command;
    }

    internal static void SaveDurability(BusinessConnection connection, BusinessTransaction transaction,
        long characterId, InventoryItem before, ushort after)
    {
        using var update = Command(connection, transaction, """
            UPDATE inventory_items SET durability=@after
            WHERE character_id=@character AND instance_id=@instance AND container_id=@container
                AND slot=@slot AND template_id=@template AND durability=@durability AND quantity=@quantity;
            """, characterId);
        update.Parameters.AddWithValue("@instance", before.InstanceId);
        update.Parameters.AddWithValue("@container", before.ContainerId); update.Parameters.AddWithValue("@slot", before.Slot);
        update.Parameters.AddWithValue("@template", (long)before.TemplateId); update.Parameters.AddWithValue("@durability", before.Durability);
        update.Parameters.AddWithValue("@quantity", before.Quantity); update.Parameters.AddWithValue("@after", after);
        if (update.ExecuteNonQuery() != 1) throw new InvalidDataException("Durability update lost its qualified instance.");
    }
}
