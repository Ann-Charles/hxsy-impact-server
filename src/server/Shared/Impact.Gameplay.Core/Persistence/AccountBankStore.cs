using Impact.Persistence.Contracts;
using Impact.Server.Domain;
using Impact.Server.Persistence.Archive;

namespace Impact.Server.Persistence;

// Emitted only for an Archive receipt that proves a rolled-back rejection.
public sealed class AccountBankRejectedException(string reason) : Exception(reason);

public sealed class AccountBankStore(BusinessDatabaseTarget target)
{
    public AccountBankSnapshot Read(long account, long character) => target.Archive is { } remote
        ? remote.Invoke<AccountBankSnapshot>(ArchiveBusinessOperation.AccountBankRead, new { }, account, character)
        : ReadLocal(account, character);

    private AccountBankSnapshot ReadLocal(long account, long character)
    {
        using var db = BusinessDatabase.Open(target, readOnly: true);
        using var tx = db.BeginTransaction(deferred: true, readOnly: true);
        BusinessDatabase.RequireOwner(db, tx, account, character);
        var value = Load(db, tx, account, false); tx.Commit(); return value;
    }

    private static AccountBankSnapshot Load(BusinessConnection db, BusinessTransaction tx, long account, bool write)
    {
        using var read = db.CreateCommand(); read.Transaction = tx;
        read.CommandText = "SELECT version,snapshot_json FROM account_bank_state WHERE account_id=@account" + (write ? " FOR UPDATE;" : ";");
        read.Parameters.AddWithValue("@account", account);
        using var r = read.ExecuteReader();
        if (!r.Read()) return AccountBankInventory.Empty();
        var value = new AccountBankSnapshot(r.GetInt64(0), ArchiveDomainJson.Decode<InventorySnapshot>(
            System.Text.Json.JsonDocument.Parse(r.GetString(1)).RootElement));
        AccountBankInventory.Validate(value.Inventory); return value;
    }

    public AccountBankCommit Commit(long account, long character, AccountBankPrepared plan)
    {
        if (target.Archive is { } remote)
            return remote.Invoke<AccountBankCommit>(ArchiveBusinessOperation.AccountBankTransferPrepared, plan, account, character);
        using var db = BusinessDatabase.OpenForCharacter(target, character); using var tx = db.BeginTransaction();
        BusinessDatabase.RequireOwner(db, tx, account, character);
        // The account-bank row is the serial point for every role, including
        // simultaneous first deposits. Do not lock unrelated account services.
        using (var serial = db.CreateCommand())
        {
            serial.Transaction = tx; serial.CommandText = """
                INSERT INTO account_bank_state(account_id,version,snapshot_json) VALUES(@account,0,@empty)
                ON CONFLICT(account_id) DO NOTHING;
                """;
            serial.Parameters.AddWithValue("@account", account);
            serial.Parameters.AddJson("@empty", ArchiveDomainJson.Encode(AccountBankInventory.Empty().Inventory).GetRawText());
            serial.ExecuteNonQuery();
        }
        var beforeAccount = Load(db, tx, account, true);
        var before = InventoryStore.ReadSnapshot(db, tx, character);
        if (beforeAccount.Version != plan.BeforeAccount.Version
            || ArchiveInventoryCommitValues.Hash(beforeAccount.Inventory) != ArchiveInventoryCommitValues.Hash(plan.BeforeAccount.Inventory)
            || ArchiveInventoryCommitValues.Hash(before) != ArchiveInventoryCommitValues.Hash(plan.Before))
            throw new InvalidOperationException("Account bank or role inventory changed; refresh before retry.");
        AccountBankInventory.Validate(plan.AfterAccount);
        static bool Fixed(InventoryContainer c) => c.Kind == InventoryContainerKind.AccountBankExpansion || c.GroupId % 10 == 0;
        if (!beforeAccount.Inventory.Containers.Where(Fixed).OrderBy(c => c.Id)
            .SequenceEqual(plan.AfterAccount.Containers.Where(Fixed).OrderBy(c => c.Id)))
            throw new InvalidDataException("Account transfer changed a base capacity or attachment declaration.");
        var beforeItems = before.Items.Concat(beforeAccount.Inventory.Items).ToArray();
        var afterItems = plan.After.Items.Concat(plan.AfterAccount.Items).ToArray();
        var attachmentIds = plan.AfterAccount.Containers.Where(c => c.Kind == InventoryContainerKind.AccountBankExpansion).Select(c => c.Id).ToHashSet();
        foreach (var original in beforeItems)
            if (afterItems.SingleOrDefault(a => a.InstanceId == original.InstanceId) is { } a && a.BindFlags != original.BindFlags
                && (a.CharacterId != 0 || !attachmentIds.Contains(a.ContainerId) || a.BindFlags != (original.BindFlags | 0x10)))
                throw new InvalidDataException("Only an installed bank bag may acquire the native bind flag.");
        static InventoryItem Key(InventoryItem i) => i with { InstanceId = 0, CharacterId = 0, ContainerId = 0, Slot = 0, Quantity = 0 };
        var oldQuantities = beforeItems.GroupBy(Key).ToDictionary(g => g.Key, g => g.Sum(i => (long)i.Quantity));
        var newQuantities = afterItems.GroupBy(Key).ToDictionary(g => g.Key, g => g.Sum(i => (long)i.Quantity));
        // Installing a qualified bag can add only native instance bind bit0x10.
        if (oldQuantities.Count != newQuantities.Count || oldQuantities.Any(p => newQuantities.GetValueOrDefault(p.Key) != p.Value))
        {
            static InventoryItem BindingKey(InventoryItem i) => Key(i) with { BindFlags = (byte)(i.BindFlags & ~0x10) };
            var oldBound = beforeItems.GroupBy(BindingKey).ToDictionary(g => g.Key, g => g.Sum(i => (long)i.Quantity));
            var newBound = afterItems.GroupBy(BindingKey).ToDictionary(g => g.Key, g => g.Sum(i => (long)i.Quantity));
            if (oldBound.Count != newBound.Count || oldBound.Any(p => newBound.GetValueOrDefault(p.Key) != p.Value)
                || beforeItems.Any(i => afterItems.SingleOrDefault(a => a.InstanceId == i.InstanceId) is { } a
                    && (a.BindFlags | i.BindFlags) != a.BindFlags))
                throw new InvalidDataException("Account bank transfer changed conserved item values.");
        }
        if (afterItems.Select(i => i.InstanceId).Distinct().Count() != afterItems.Length)
            throw new InvalidDataException("Account bank duplicated an item instance.");
        InventoryStore.ApplyAssetSnapshot(db, tx, character, before, plan.After);
        var after = new AccountBankSnapshot(checked(beforeAccount.Version + 1), plan.AfterAccount);
        using var save = db.CreateCommand(); save.Transaction = tx;
        save.CommandText = """
            INSERT INTO account_bank_state(account_id,version,snapshot_json) VALUES(@account,@version,@snapshot)
            ON CONFLICT(account_id) DO UPDATE SET version=excluded.version,snapshot_json=excluded.snapshot_json;
            """;
        save.Parameters.AddWithValue("@account", account); save.Parameters.AddWithValue("@version", after.Version);
        save.Parameters.AddJson("@snapshot", ArchiveDomainJson.Encode(after.Inventory).GetRawText()); save.ExecuteNonQuery();
        tx.Commit(); return new(before, plan.After, after, plan.Reply);
    }
}
