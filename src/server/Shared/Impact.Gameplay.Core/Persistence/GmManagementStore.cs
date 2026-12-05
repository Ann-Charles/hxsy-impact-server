using System.Globalization;
using System.Text.Json;
using Impact.Server.Domain;
using Impact.Persistence.Contracts;

namespace Impact.Server.Persistence;

// IDs are strings at the HTTP boundary to preserve SQLite's full 64-bit identities in JavaScript.
public sealed record GmAccountRow(string AccountId, string LoginName, bool HasPassword, string CreatedUtc, int CharacterCount);
public sealed record GmCharacterRow(string CharacterId, string AccountId, string LoginName, string Name,
    int Slot, int ClassMask, int? Level, long? CurrentHp, long? MaxHp, int ItemCount);
public sealed record GmPage<T>(IReadOnlyList<T> Items, long Total, int Page, int PageSize);
public sealed record GmCharacterDetail(GmCharacterRow Character, CharacterInitialProfile? Profile,
    IReadOnlyList<InventoryContainer> Containers, IReadOnlyList<InventoryItem> Items);

public sealed class GmManagementStore(BusinessDatabaseTarget databasePath)
{
    public GmPage<GmAccountRow> Accounts(string keyword = "", int page = 1, int pageSize = 25)
    {
        Validate(keyword, page, pageSize);
        if (databasePath.Archive is { } archive)
            return archive.Invoke<GmPage<GmAccountRow>>(ArchiveBusinessOperation.GmAccountList, new { keyword, page, pageSize });
        using var connection = Open();
        using var transaction = connection.BeginTransaction(deferred: true, readOnly: true);
        using var query = connection.CreateCommand(); query.Transaction = transaction;
        var from = connection.IsPostgres ? """
            FROM accounts a LEFT JOIN local_account_credentials l ON l.account_id=a.id
            WHERE @keyword='' OR strpos(lower(coalesce(l.login_name,a.login)),lower(@keyword))>0
            OR cast(a.id AS TEXT)=@keyword OR EXISTS(SELECT 1 FROM characters c WHERE c.account_id=a.id
                AND (strpos(lower(c.name),lower(@keyword))>0 OR cast(c.id AS TEXT)=@keyword))
            """ : """
            FROM accounts a LEFT JOIN local_account_credentials l ON l.account_id=a.id
            WHERE @keyword='' OR instr(lower(coalesce(l.login_name,a.login)),lower(@keyword))>0
            OR cast(a.id AS TEXT)=@keyword OR EXISTS(SELECT 1 FROM characters c WHERE c.account_id=a.id
                AND (instr(lower(c.name),lower(@keyword))>0 OR cast(c.id AS TEXT)=@keyword))
            """;
        query.Parameters.AddWithValue("@keyword", keyword.Trim());
        query.CommandText = "SELECT count(*) " + from;
        var total = (long)query.ExecuteScalar()!;
        page = ClampPage(page, pageSize, total);
        query.CommandText = """
            SELECT a.id,coalesce(l.login_name,a.login),l.account_id IS NOT NULL,a.created_utc,
                (SELECT count(*) FROM characters c WHERE c.account_id=a.id)
            """ + from + " ORDER BY a.id DESC LIMIT @size OFFSET @offset;";
        query.Parameters.AddWithValue("@size", pageSize); query.Parameters.AddWithValue("@offset", (long)(page - 1) * pageSize);
        using var reader = query.ExecuteReader(); var items = new List<GmAccountRow>();
        while (reader.Read()) items.Add(new(Id(reader.GetInt64(0)), reader.GetString(1), reader.GetBoolean(2), reader.GetString(3), reader.GetInt32(4)));
        return new(items, total, page, pageSize);
    }

    public GmPage<GmCharacterRow> Characters(string keyword = "", long? accountId = null, int page = 1, int pageSize = 25)
    {
        Validate(keyword, page, pageSize);
        if (accountId is <= 0) throw new ArgumentException("账号 ID 无效。");
        if (databasePath.Archive is { } archive)
            return archive.Invoke<GmPage<GmCharacterRow>>(ArchiveBusinessOperation.GmCharacterList,
                new { keyword, accountId, page, pageSize }, accountId ?? 0);
        using var connection = Open(); using var transaction = connection.BeginTransaction(deferred: true, readOnly: true);
        using var query = connection.CreateCommand(); query.Transaction = transaction;
        var from = connection.IsPostgres ? """
            FROM characters c JOIN accounts a ON a.id=c.account_id
            LEFT JOIN local_account_credentials l ON l.account_id=a.id
            LEFT JOIN character_progress p ON p.character_id=c.id
            LEFT JOIN character_vitals v ON v.character_id=c.id
            WHERE (@account IS NULL OR c.account_id=@account) AND
                (@keyword='' OR strpos(lower(c.name),lower(@keyword))>0
                 OR strpos(lower(coalesce(l.login_name,a.login)),lower(@keyword))>0
                 OR cast(c.id AS TEXT)=@keyword OR cast(c.account_id AS TEXT)=@keyword)
            """ : """
            FROM characters c JOIN accounts a ON a.id=c.account_id
            LEFT JOIN local_account_credentials l ON l.account_id=a.id
            LEFT JOIN character_progress p ON p.character_id=c.id
            LEFT JOIN character_vitals v ON v.character_id=c.id
            WHERE (@account IS NULL OR c.account_id=@account) AND
                (@keyword='' OR instr(lower(c.name),lower(@keyword))>0
                 OR instr(lower(coalesce(l.login_name,a.login)),lower(@keyword))>0
                 OR cast(c.id AS TEXT)=@keyword OR cast(c.account_id AS TEXT)=@keyword)
            """;
        query.Parameters.AddWithValue("@keyword", keyword.Trim()); query.Parameters.AddNullableInt64("@account", accountId);
        query.CommandText = "SELECT count(*) " + from; var total = (long)query.ExecuteScalar()!;
        page = ClampPage(page, pageSize, total);
        query.CommandText = Projection() + from + " ORDER BY c.account_id DESC,c.slot LIMIT @size OFFSET @offset;";
        query.Parameters.AddWithValue("@size", pageSize); query.Parameters.AddWithValue("@offset", (long)(page - 1) * pageSize);
        using var reader = query.ExecuteReader(); var items = new List<GmCharacterRow>();
        while (reader.Read()) items.Add(CharacterRow(reader));
        return new(items, total, page, pageSize);
    }

    public GmCharacterDetail? Character(long characterId)
    {
        if (characterId <= 0) throw new ArgumentException("角色 ID 无效。");
        if (databasePath.Archive is { } archive)
            return archive.Invoke<GmCharacterDetail?>(ArchiveBusinessOperation.GmCharacterDetail, new { characterId }, character: characterId);
        using var connection = Open(); using var transaction = connection.BeginTransaction(deferred: true, readOnly: true);
        using var query = connection.CreateCommand(); query.Transaction = transaction;
        query.CommandText = Projection() + """
            FROM characters c JOIN accounts a ON a.id=c.account_id
            LEFT JOIN local_account_credentials l ON l.account_id=a.id
            LEFT JOIN character_progress p ON p.character_id=c.id
            LEFT JOIN character_vitals v ON v.character_id=c.id WHERE c.id=@id;
            """;
        query.Parameters.AddWithValue("@id", characterId);
        GmCharacterRow character;
        using (var reader = query.ExecuteReader()) { if (!reader.Read()) return null; character = CharacterRow(reader); }
        query.CommandText = "SELECT profile_json FROM character_profile_snapshots WHERE character_id=@id;";
        var json = query.ExecuteScalar() as string;
        var profile = json is null ? null : JsonSerializer.Deserialize<CharacterInitialProfile>(json)
            ?? throw new InvalidDataException("角色属性存储无效。");
        // Reading a GM detail must never create a profile, starter inventory or wallet.
        query.CommandText = query.IsPostgres ? "SELECT source_schema_version FROM runtime_migration WHERE singleton=1 AND status='ready';" : "PRAGMA user_version;";
        var schema = Convert.ToInt32(query.ExecuteScalar());
        if (profile is not null && schema >= 15) profile = CharacterCurrencyStore.Hydrate(connection, transaction, characterId, profile);
        var inventory = InventoryStore.ReadPersistedSnapshot(connection, transaction, characterId, schema >= 8);
        return new(character, profile, inventory.Containers, inventory.Items);
    }

    private static string Projection() => """
        SELECT c.id,c.account_id,coalesce(l.login_name,a.login),c.name,c.slot,c.class_id,
            p.level,v.current_hp,v.max_hp,(SELECT count(*) FROM inventory_items i WHERE i.character_id=c.id)
        """;

    private static GmCharacterRow CharacterRow(BusinessDataReader r) => new(Id(r.GetInt64(0)), Id(r.GetInt64(1)),
        r.GetString(2), r.GetString(3), r.GetInt32(4), r.GetInt32(5), r.IsDBNull(6) ? null : r.GetInt32(6),
        r.IsDBNull(7) ? null : r.GetInt64(7), r.IsDBNull(8) ? null : r.GetInt64(8), r.GetInt32(9));
    private static string Id(long value) => value.ToString(CultureInfo.InvariantCulture);
    private static int ClampPage(int page, int pageSize, long total) => (int)Math.Min(page, Math.Max(1, (total + pageSize - 1) / pageSize));
    private static void Validate(string keyword, int page, int pageSize)
    {
        if (keyword is null || keyword.Length > 100 || page < 1 || pageSize is < 1 or > 100)
            throw new ArgumentException("查询参数无效。");
    }
    private BusinessConnection Open()
    {
        var connection = BusinessDatabase.Open(databasePath, readOnly: true);
        try
        {
            using var check = connection.CreateCommand(); check.CommandText = connection.IsPostgres
                ? "SELECT source_schema_version FROM runtime_migration WHERE singleton=1 AND status='ready';" : "PRAGMA user_version;";
            var version = Convert.ToInt32(check.ExecuteScalar());
            if (version is < 6 || version > BusinessDatabase.SchemaVersion)
                throw new InvalidDataException("账号库版本不匹配，请通过游戏服更新业务库。");
            return connection;
        }
        catch { connection.Dispose(); throw; }
    }
}
