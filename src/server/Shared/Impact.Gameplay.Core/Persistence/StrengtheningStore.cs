using Impact.Server.Domain;
using Impact.Persistence.Contracts;

namespace Impact.Server.Persistence;

public sealed partial class StrengtheningStore(BusinessDatabaseTarget databasePath, InventoryStore inventory,
    Func<uint, StrengthEquipmentDefinition?> equipmentDefinitions,
    Func<uint, StrengthMaterialDefinition?> materialDefinitions, StrengtheningConfiguration configuration,
    Func<int>? rollBasisPoints = null)
{
    internal BusinessDatabaseTarget DatabasePath => databasePath;
    internal int SessionInitialGold => checked((int)configuration.Current.InitialGold);
    public CharacterInitialProfile EnsureInitialGold(long accountId, long characterId)
    {
        if (databasePath.Archive is { } remote)
            return remote.Invoke<CharacterInitialProfile>(ArchiveBusinessOperation.StrengtheningInitialGold,
                new { initialGold = SessionInitialGold }, accountId, characterId);
        using var connection = BusinessDatabase.OpenForCharacter(databasePath, characterId);
        using var transaction = connection.BeginTransaction(deferred: false);
        BusinessDatabase.RequireOwner(connection, transaction, accountId, characterId);
        var profile = ReadProfile(connection, transaction, characterId);
        profile = EnsureInitialGold(connection, transaction, characterId, profile);
        transaction.Commit();
        return profile;
    }

    internal CharacterInitialProfile EnsureInitialGold(BusinessConnection connection, BusinessTransaction transaction,
        long characterId, CharacterInitialProfile profile)
        => EnsureInitialGold(connection, transaction, characterId, profile, SessionInitialGold);

    internal static CharacterInitialProfile EnsureInitialGold(BusinessConnection connection, BusinessTransaction transaction,
        long characterId, CharacterInitialProfile profile, int initialGold)
    {
        if (initialGold < 0) throw new InvalidDataException("Session initial currency policy cannot be negative.");
        using var insert = Command(connection, transaction, """
            INSERT INTO character_strengthening_initialization(character_id,initial_gold) VALUES(@character,@gold)
            ON CONFLICT(character_id) DO NOTHING;
            """, characterId);
        insert.Parameters.AddWithValue("@gold", initialGold);
        if (insert.ExecuteNonQuery() == 1)
        {
            var existing = CharacterCurrencyStore.Read(connection, transaction, characterId, 1);
            // This is one local test grant; never replace or duplicate a saved balance.
            if (existing > (ulong)(int.MaxValue - initialGold)) Reject(StrengtheningError.InvalidProfile);
            CharacterCurrencyStore.Credit(connection, transaction, characterId, 1, checked((ulong)initialGold), int.MaxValue);
            profile = CharacterCurrencyStore.Hydrate(connection, transaction, characterId, profile);
        }
        return profile;
    }

    public StrengtheningResult Strengthen(long accountId, long characterId, InventorySlot equipmentSlot,
        InventorySlot materialSlot, int quantity, int targetLevel = 0)
        => StrengthenResolved(accountId, characterId, _ => (equipmentSlot, materialSlot), quantity, targetLevel);

    internal StrengtheningResult StrengthenResolved(long accountId, long characterId,
        Func<InventorySnapshot, (InventorySlot Equipment, InventorySlot Material)> resolve,
        int quantity, int targetLevel = 0, PlayerWeaponResourceStore? attributes = null,
        Func<CharacterInitialProfile, uint>? healthProjection = null,
        WeaponAttributePercentages? activeAttributePercentages = null)
    {
        RequireAttributesTarget(attributes);
        using var connection = BusinessDatabase.OpenForCharacter(databasePath, characterId);
        using var transaction = connection.BeginTransaction(deferred: false);
        var state = new CharacterAssetReadContext(connection, transaction, accountId, characterId);
        CharacterInitialProfile profile;
        try { profile = state.Profile; }
        catch (InvalidDataException) { throw new StrengtheningOperationException(StrengtheningError.InvalidProfile); }
        var plan = Calculate(characterId, state.Inventory, profile, resolve, quantity, targetLevel);
        var result = plan.Result;
        var updated = result.Equipment;
        InventoryConsumptionStore.ConsumeInstance(connection, transaction, characterId, plan.Material, result.Attempts);
        using (var update = Command(connection, transaction, """
            UPDATE inventory_items SET strength_level=@level,strength_potential=@potential,
                strength_multiplier=@multiplier,bind_flags=@bind WHERE character_id=@character AND instance_id=@instance;
            """, characterId))
        {
            update.Parameters.AddWithValue("@instance", updated.InstanceId);
            update.Parameters.AddWithValue("@level", updated.StrengthLevel);
            update.Parameters.AddWithValue("@potential", updated.StrengthPotential);
            update.Parameters.AddWithValue("@multiplier", updated.StrengthMultiplier);
            update.Parameters.AddWithValue("@bind", updated.BindFlags);
            if (update.ExecuteNonQuery() != 1) throw new InvalidDataException("Strengthening equipment disappeared.");
        }
        CharacterCurrencyStore.DebitKnownBalance(connection, transaction, characterId, 1,
            profile.ExtendedProperties.GetValueOrDefault((ushort)1), checked((ulong)result.GoldSpent));
        SaveReceipts(connection, transaction, characterId, [plan.Audit]);
        state.AfterInventoryWrite(result.After);
        state.AfterProfileWrite(result.Profile);
        var equipmentReceipt = attributes?.RecalculateInTransaction(state, activeAttributePercentages, healthProjection);
        transaction.Commit();
        return result with { Profile = equipmentReceipt?.Profile ?? result.Profile, EquipmentReceipt = equipmentReceipt };
    }

    private static InventoryItem Find(InventorySnapshot snapshot, InventorySlot slot, bool material)
    {
        var container = snapshot.Containers.SingleOrDefault(value => value.Id == slot.ContainerId);
        if (container is null || slot.Slot >= container.Capacity ||
            (material && container.Kind != InventoryContainerKind.Bag) ||
            (!material && container.Kind == InventoryContainerKind.Equipment && container.GroupId != 0))
            throw new StrengtheningOperationException(StrengtheningError.InvalidSlot);
        return snapshot.Items.SingleOrDefault(value => value.ContainerId == slot.ContainerId && value.Slot == slot.Slot)
            ?? throw new StrengtheningOperationException(StrengtheningError.EmptySlot);
    }
    private static CharacterInitialProfile ReadProfile(BusinessConnection connection, BusinessTransaction transaction, long characterId)
    {
        try { return CharacterAssetReadContext.ReadProfile(connection, transaction, characterId); }
        catch (InvalidDataException) { throw new StrengtheningOperationException(StrengtheningError.InvalidProfile); }
    }
    private static BusinessCommand Command(BusinessConnection connection, BusinessTransaction transaction, string sql, long characterId)
    {
        var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        command.Parameters.AddWithValue("@character", characterId);
        return command;
    }
    [System.Diagnostics.CodeAnalysis.DoesNotReturn]
    private static void Reject(StrengtheningError error) => throw new StrengtheningOperationException(error);
}
