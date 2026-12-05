using Impact.Server.Domain;
using System.Text.Json.Serialization;
using Impact.Persistence.Contracts;

namespace Impact.Server.Persistence;

public sealed record GmItemGrantRequest(string RequestId, [property: JsonNumberHandling(JsonNumberHandling.AllowReadingFromString)] long CharacterId, string Source, string ClientKey,
    uint ItemClientId, int Quantity, string Reason);
public sealed record GmItemGrantResult(string RequestId, [property: JsonNumberHandling(JsonNumberHandling.WriteAsString | JsonNumberHandling.AllowReadingFromString)] long CharacterId, string Source, string ClientKey,
    uint ItemClientId, string ItemName, int Quantity, string Reason, string CommittedUtc,
    bool Replayed = false, string SyncStatus = "pending");
public sealed record GmItemGrantDefinition(ItemDefinition Item, Func<long, InventoryItem> Create, bool Individual);
public sealed record GmItemGrantCommit(GmItemGrantResult Result, InventorySnapshot Before, InventorySnapshot After);
public sealed record GmItemGrantPreparedRequest(GmItemGrantRequest Request, InventoryItem[] Prototypes);

// The successful order and all bag mutations share one transaction. No failed/partial delivery is recorded.
public sealed class GmItemGrantStore(BusinessDatabaseTarget path, InventoryStore inventory,
    Func<string, string, uint, GmItemGrantDefinition> resolve)
{
    internal const string Schema = """
        CREATE TABLE gm_item_grants (
            id INTEGER PRIMARY KEY AUTOINCREMENT,
            request_id TEXT NOT NULL UNIQUE CHECK(length(request_id)=36),
            account_id INTEGER NOT NULL REFERENCES accounts(id),
            character_id INTEGER NOT NULL REFERENCES characters(id),
            source TEXT NOT NULL CHECK(source IN ('C_Item.ini','C_ItemMall.ini')),
            client_key TEXT NOT NULL,
            item_client_id INTEGER NOT NULL CHECK(item_client_id BETWEEN 1 AND 4294967295),
            item_name TEXT NOT NULL,
            quantity INTEGER NOT NULL CHECK(quantity BETWEEN 1 AND 65535),
            reason TEXT NOT NULL CHECK(length(reason) BETWEEN 1 AND 200),
            committed_utc TEXT NOT NULL
        );
        CREATE INDEX gm_item_grants_character ON gm_item_grants(character_id,id);
        """;

    public static void Validate(GmItemGrantRequest request)
    {
        if (!Guid.TryParseExact(request.RequestId, "D", out var uuid) || uuid == Guid.Empty
            || uuid.ToString("D") != request.RequestId || request.CharacterId <= 0 || request.ItemClientId == 0
            || request.Source is not ("C_Item.ini" or "C_ItemMall.ini")
            || string.IsNullOrWhiteSpace(request.ClientKey) || request.ClientKey.Length > 40
            || request.Quantity is < 1 or > ushort.MaxValue || string.IsNullOrWhiteSpace(request.Reason)
            || request.Reason.Length > 200 || request.Reason != request.Reason.Trim()
            || request.Reason.Any(char.IsControl))
            throw new ArgumentException("发放单无效：需要唯一单号、角色、原始物品来源、1–65535 数量及操作原因。");
    }

    public GmItemGrantResult? FindReplay(GmItemGrantRequest request)
    {
        Validate(request);
        if (path.Archive is { } remote)
            return remote.Invoke<GmItemGrantResult?>(ArchiveBusinessOperation.GmGrantReplay, new { request });
        using var db = BusinessDatabase.Open(path);
        return ReadReplay(db, null, request);
    }

    public IReadOnlyList<GmItemGrantResult> History()
    {
        if (path.Archive is { } remote)
            return remote.Invoke<GmItemGrantResult[]>(ArchiveBusinessOperation.GmGrantHistory, new { });
        using var db = BusinessDatabase.Open(path);
        using var command = db.CreateCommand();
        command.CommandText = "SELECT request_id,character_id,source,client_key,item_client_id,item_name,quantity,reason,committed_utc FROM gm_item_grants ORDER BY id DESC LIMIT 50;";
        using var reader = command.ExecuteReader();
        var records = new List<GmItemGrantResult>();
        while (reader.Read()) records.Add(Read(reader));
        return records;
    }

    public GmItemGrantCommit Grant(long accountId, GmItemGrantRequest request)
    {
        Validate(request);
        if (path.Archive is { } remote)
        {
            // A public replay first avoids rerolling an already committed GM order.
            if (FindReplay(request) is { } replay)
            {
                var snapshot = inventory.Get(accountId, request.CharacterId);
                return new(replay, snapshot, snapshot);
            }
            var definition = resolve(request.Source, request.ClientKey, request.ItemClientId);
            var count = definition.Individual ? request.Quantity : 1;
            var proposed = inventory.Get(accountId, request.CharacterId);
            var prototypes = new List<InventoryItem>(Math.Min(count, 256));
            long temporaryIdentity = 0;
            for (var index = 0; index < count; index++)
            {
                var prototype = definition.Create(request.CharacterId);
                // Capacity preflight stops impossible large grants before retaining
                // thousands of random instances. Temporary IDs never cross IPC.
                proposed = InventoryDeliveryPlanner.Plan(proposed, definition.Item,
                    definition.Individual ? 1 : request.Quantity, prototype, inventory.GetDefinition,
                    () => --temporaryIdentity).After;
                prototypes.Add(prototype);
            }
            return remote.Invoke<GmItemGrantCommit>(ArchiveBusinessOperation.GmGrantPrepared,
                new GmItemGrantPreparedRequest(request, prototypes.ToArray()), accountId, request.CharacterId);
        }
        return GrantCore(accountId, request, null);
    }

    internal GmItemGrantCommit GrantPrepared(long accountId, GmItemGrantPreparedRequest prepared)
        => GrantCore(accountId, prepared.Request, prepared.Prototypes);

    private GmItemGrantCommit GrantCore(long accountId, GmItemGrantRequest request, IReadOnlyList<InventoryItem>? prototypes)
    {
        Validate(request);
        using var db = BusinessDatabase.OpenForCharacter(path, request.CharacterId);
        using var transaction = db.BeginTransaction();
        BusinessDatabase.RequireOwner(db, transaction, accountId, request.CharacterId);
        var before = InventoryStore.ReadSnapshot(db, transaction, request.CharacterId);
        if (ReadReplay(db, transaction, request) is { } replay)
            return new(replay, before, before);
        var definition = resolve(request.Source, request.ClientKey, request.ItemClientId);
        if (definition.Item.Id != request.ItemClientId) throw new InvalidDataException("发放定义与原始物品 ID 不一致。");
        if (prototypes is not null && (prototypes.Count != (definition.Individual ? request.Quantity : 1)
            || prototypes.Any(p => p.CharacterId != request.CharacterId || p.TemplateId != request.ItemClientId
                || p.InstanceId != 0 || p.ContainerId != 0 || p.Slot != 0 || p.Quantity != 1)))
            throw new InvalidDataException("Fixed GM prototypes differ from their canonical delivery source and quantity.");
        var after = before;
        if (definition.Individual)
        {
            for (var i = 0; i < request.Quantity; i++)
                after = inventory.AddItems(db, transaction, request.CharacterId, 1, prototypes?[i] ?? definition.Create(request.CharacterId));
        }
        else after = inventory.AddItems(db, transaction, request.CharacterId, request.Quantity, prototypes?[0] ?? definition.Create(request.CharacterId));
        var result = new GmItemGrantResult(request.RequestId, request.CharacterId, request.Source, request.ClientKey,
            request.ItemClientId, definition.Item.Name ?? request.ClientKey, request.Quantity, request.Reason,
            DateTimeOffset.UtcNow.ToString("O"));
        using var insert = db.CreateCommand();
        insert.Transaction = transaction;
        insert.CommandText = """
            INSERT INTO gm_item_grants(request_id,account_id,character_id,source,client_key,item_client_id,item_name,quantity,reason,committed_utc)
            VALUES(@request,@account,@character,@source,@key,@item,@name,@quantity,@reason,@utc);
            """;
        insert.Parameters.AddWithValue("@request", result.RequestId);
        insert.Parameters.AddWithValue("@account", accountId);
        insert.Parameters.AddWithValue("@character", result.CharacterId);
        insert.Parameters.AddWithValue("@source", result.Source);
        insert.Parameters.AddWithValue("@key", result.ClientKey);
        insert.Parameters.AddWithValue("@item", (long)result.ItemClientId);
        insert.Parameters.AddWithValue("@name", result.ItemName);
        insert.Parameters.AddWithValue("@quantity", result.Quantity);
        insert.Parameters.AddWithValue("@reason", result.Reason);
        insert.Parameters.AddWithValue("@utc", result.CommittedUtc);
        insert.ExecuteNonQuery();
        transaction.Commit();
        return new(result, before, after);
    }

    private static GmItemGrantResult? ReadReplay(BusinessConnection db, BusinessTransaction? transaction, GmItemGrantRequest request)
    {
        using var command = db.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT request_id,character_id,source,client_key,item_client_id,item_name,quantity,reason,committed_utc FROM gm_item_grants WHERE request_id=@request;";
        command.Parameters.AddWithValue("@request", request.RequestId);
        using var reader = command.ExecuteReader();
        if (!reader.Read()) return null;
        var result = Read(reader);
        if (result.CharacterId != request.CharacterId || result.Source != request.Source || result.ClientKey != request.ClientKey
            || result.ItemClientId != request.ItemClientId || result.Quantity != request.Quantity || result.Reason != request.Reason)
            throw new InvalidDataException("发放单号已用于另一笔操作，请重新预览生成新单号。");
        return result with { Replayed = true, SyncStatus = "replayed" };
    }

    private static GmItemGrantResult Read(BusinessDataReader reader) => new(reader.GetString(0), reader.GetInt64(1),
        reader.GetString(2), reader.GetString(3), checked((uint)reader.GetInt64(4)), reader.GetString(5), reader.GetInt32(6),
        reader.GetString(7), reader.GetString(8));
}
