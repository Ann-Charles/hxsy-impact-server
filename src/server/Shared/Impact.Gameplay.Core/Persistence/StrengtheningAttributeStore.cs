using System.Text.Json;
using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;

namespace Impact.Server.Persistence;

public sealed class StrengtheningAttributeStore(BusinessDatabaseTarget databasePath, ClientStrengtheningAttributeCatalog catalog)
{
    // Login/equipment-change recovery. No account seeding and no configuration edits.
    public StrengtheningAttributeReceipt Recalculate(long accountId, long characterId)
    {
        using var connection = BusinessDatabase.OpenForCharacter(databasePath, characterId);
        using var transaction = connection.BeginTransaction(deferred: false);
        var result = RecalculateInTransaction(connection, transaction, accountId, characterId);
        transaction.Commit();
        return result;
    }

    // Integrate inside the existing strengthening/move/durability transaction,
    // after instance writes and before commit. The caller owns the transaction.
    // Publish Profile to the shared scene only after the outer commit succeeds.
    public StrengtheningAttributeReceipt RecalculateInTransaction(BusinessConnection connection,
        BusinessTransaction transaction, long accountId, long characterId)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(transaction);
        if (transaction.Connection != connection) throw new ArgumentException("Transaction connection differs.", nameof(transaction));
        var state = new CharacterAssetReadContext(connection, transaction, accountId, characterId);
        // Read the actual six qualities inside this transaction; only derived
        // profile fields are written below. Never regenerate/replace instance
        // quality, combinations, strengthening, potential or binding on rebuild.
        var inventory = state.Inventory;
        var before = state.Profile;
        var projection = catalog.Rebuild(before, inventory);
        var after = projection.Profile;
        var changed = before.EquipmentAttributeBaseline != after.EquipmentAttributeBaseline
            || before.DerivedAttributePercentages != after.DerivedAttributePercentages
            || !databasePath.RuntimeHealth.IsTracked(characterId) && before.CurrentHp != after.CurrentHp
            || before.MaxHp != after.MaxHp
            || before.DerivedField32 != after.DerivedField32 || before.DerivedField36 != after.DerivedField36
            || before.DerivedField40 != after.DerivedField40 || before.DerivedField48 != after.DerivedField48
            || before.DerivedField52 != after.DerivedField52 || before.DerivedField56 != after.DerivedField56
            || before.DerivedField60 != after.DerivedField60 || before.DerivedField72 != after.DerivedField72
            || before.DerivedField76 != after.DerivedField76 || before.DerivedField80 != after.DerivedField80
            || before.PacketField180 != after.PacketField180;
        if (changed) PlayerWeaponResourceStore.SaveAttributes(connection, transaction, characterId, after);
        return new(inventory, projection, changed);
    }
}
