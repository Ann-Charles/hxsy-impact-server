using Impact.Server.Domain;

namespace Impact.Server.Persistence;

// One owner-checked observation inside one transaction. Never reuse across a
// read preview/write revalidation or after commit; writes supply explicit new state.
internal sealed class CharacterAssetReadContext
{
    internal BusinessConnection Connection { get; }
    internal BusinessTransaction Transaction { get; }
    internal long CharacterId { get; }
    private InventorySnapshot? inventory;
    private CharacterInitialProfile? profile;

    internal CharacterAssetReadContext(BusinessConnection connection, BusinessTransaction transaction,
        long accountId, long characterId)
    {
        if (transaction.Connection != connection) throw new ArgumentException("Asset transaction connection differs.");
        BusinessDatabase.RequireOwner(connection, transaction, accountId, characterId);
        Connection = connection; Transaction = transaction; CharacterId = characterId;
    }

    internal InventorySnapshot Inventory
    {
        get { Transaction.RequireActive(); return inventory ??= InventoryStore.ReadSnapshot(Connection, Transaction, CharacterId); }
    }
    internal CharacterInitialProfile Profile
    {
        get { Transaction.RequireActive(); return profile ??= ReadProfile(Connection, Transaction, CharacterId); }
    }

    internal void AfterInventoryWrite(InventorySnapshot committedInput)
    {
        Transaction.RequireActive();
        if (Transaction.ReadOnly) throw new InvalidOperationException("Inventory writes require a write context.");
        inventory = committedInput;
    }
    internal void AfterProfileWrite(CharacterInitialProfile committedInput)
    {
        Transaction.RequireActive();
        if (Transaction.ReadOnly) throw new InvalidOperationException("Profile writes require a write context.");
        profile = committedInput;
    }

    internal static CharacterInitialProfile ReadProfile(BusinessConnection connection, BusinessTransaction transaction, long characterId)
    {
        var current = CharacterProfilePersistence.Read(connection, transaction, characterId)
            ?? throw new InvalidDataException("Missing current character asset profile.");
        return CharacterCurrencyStore.Hydrate(connection, transaction, characterId, current);
    }
}
