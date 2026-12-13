using Impact.Persistence.Contracts;
using Impact.Server.Domain;
using Impact.Server.Persistence.Archive;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

namespace Impact.Server.Persistence;

public sealed record CardItemUse(InventoryAddress Source, uint TemplateId, ushort Level, uint ClassMask, long NowUtcMs);
public sealed record AccountCardCommit(AccountCardCollection BeforeCards, AccountCardCollection AfterCards,
    InventorySnapshot? Before = null, InventorySnapshot? After = null);

// All writes execute under the existing strict role operation/Archive root.
// The account row serializes different characters; inventory and acquisition
// share the same physical Archive transaction and its durable result receipt.
public sealed class AccountCardStore(BusinessDatabaseTarget target, ClientResourceCatalog resources,
    Func<uint, ItemDefinition?> items)
{
    public AccountCardCollection Read(long account, long character)
    {
        if (target.Archive is { } remote)
            return remote.Invoke<AccountCardCollection>(ArchiveBusinessOperation.AccountCardRead, new { }, account, character);
        using var db = BusinessDatabase.Open(target, readOnly: true); using var tx = db.BeginTransaction(deferred: true, readOnly: true);
        BusinessDatabase.RequireOwner(db, tx, account, character);
        var state = Load(db, tx, account, false); tx.Commit(); return state;
    }

    private static AccountCardCollection Load(BusinessConnection db, BusinessTransaction tx, long account, bool write)
    {
        if (write)
        {
            using var ensure = db.CreateCommand(); ensure.Transaction = tx;
            ensure.CommandText = "INSERT INTO account_card_state(account_id,state_json) VALUES(@account,@empty) ON CONFLICT DO NOTHING;";
            ensure.Parameters.AddWithValue("@account", account);
            ensure.Parameters.AddJson("@empty", ArchiveDomainJson.Encode(AccountCardCollection.Empty(account)).GetRawText()); ensure.ExecuteNonQuery();
        }
        using var command = db.CreateCommand(); command.Transaction = tx;
        command.CommandText = "SELECT state_json FROM account_card_state WHERE account_id=@account" + (write ? " FOR UPDATE;" : ";");
        command.Parameters.AddWithValue("@account", account);
        var json = command.ExecuteScalar();
        var value = json is string text ? ArchiveDomainJson.Decode<AccountCardCollection>(System.Text.Json.JsonDocument.Parse(text).RootElement)
            : AccountCardCollection.Empty(account);
        value.Validate();
        if (value.AccountId != account) throw new InvalidDataException("card-account-owner-mismatch");
        return value.Freeze();
    }

    private static void Save(BusinessConnection db, BusinessTransaction tx, AccountCardCollection state)
    {
        using var save = db.CreateCommand(); save.Transaction = tx;
        save.CommandText = "UPDATE account_card_state SET state_json=@state WHERE account_id=@account;";
        save.Parameters.AddWithValue("@account", state.AccountId);
        save.Parameters.AddJson("@state", ArchiveDomainJson.Encode(state.Freeze()).GetRawText());
        if (save.ExecuteNonQuery() != 1) throw new InvalidDataException("card-account-state-disappeared");
    }

    public AccountCardCommit Learn(long account, long character, CardItemUse use)
    {
        if (target.Archive is { } remote)
            return remote.Invoke<AccountCardCommit>(ArchiveBusinessOperation.AccountCardLearn, use, account, character);
        using var db = BusinessDatabase.OpenForCharacter(target, character); using var tx = db.BeginTransaction();
        BusinessDatabase.RequireOwner(db, tx, account, character);
        var beforeCards = Load(db, tx, account, true);
        var before = InventoryStore.ReadSnapshot(db, tx, character);
        var container = before.Containers.SingleOrDefault(c => c.Kind == InventoryContainerKind.Bag && c.GroupId == use.Source.Group);
        var item = container is null ? null : before.Items.SingleOrDefault(i => i.ContainerId == container.Id && i.Slot == use.Source.Slot);
        var definition = items(use.TemplateId) ?? throw new InvalidDataException("card-item-definition-missing");
        if (use.Source.Kind != 0 || item is null || item.TemplateId != use.TemplateId || item.Quantity <= 0
            || use.NowUtcMs <= 0 || item.ExpiresUtcSeconds != 0 && item.ExpiresUtcSeconds <= use.NowUtcMs / 1000
            || use.Level < definition.RequiredLevel || definition.MaximumLevel != 0 && use.Level > definition.MaximumLevel
            || definition.RequiredClassMask != 0 && (definition.RequiredClassMask & use.ClassMask) == 0)
            throw new InvalidDataException("card-item-owner-source-or-requirement-invalid");
        var card = new ClientCardCatalog(resources).ForItem(definition);
        if (card.IsExperienceMaterial) throw new InvalidDataException("card-material-requires-upgrade");
        var afterCards = beforeCards.Acquire(account, card.Id, card.InitialLevel);
        InventoryConsumptionStore.ConsumeInstance(db, tx, character, item, 1);
        var after = InventoryStore.ReadSnapshot(db, tx, character);
        Save(db, tx, afterCards); tx.Commit(); return new(beforeCards, afterCards, before, after);
    }

    public AccountCardCommit Edit(long account, long character, CardDeckEdit edit)
    {
        if (target.Archive is { } remote)
            return remote.Invoke<AccountCardCommit>(ArchiveBusinessOperation.AccountCardEdit, edit, account, character);
        using var db = BusinessDatabase.OpenForCharacter(target, character); using var tx = db.BeginTransaction();
        BusinessDatabase.RequireOwner(db, tx, account, character);
        var before = Load(db, tx, account, true); var catalog = new ClientCardCatalog(resources);
        var after = before.Edit(account, edit, id => !catalog.Get(id).IsExperienceMaterial && catalog.Get(id).BattleModel.Length != 0);
        Save(db, tx, after); tx.Commit(); return new(before, after);
    }
}
