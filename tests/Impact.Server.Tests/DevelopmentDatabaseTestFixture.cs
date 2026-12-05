using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Persistence.Postgres;
using Npgsql;

// Tests share the selected development schemas. Only this run's explicitly
// named accounts and their dependants are removed; schema/data cloning is absent.
internal sealed class DevelopmentDatabaseTestFixture : IAsyncDisposable
{
    private static readonly AsyncLocal<DevelopmentDatabaseTestFixture?> ambient = new();
    private readonly BusinessRuntimeSettings settings;
    private readonly ConcurrentDictionary<string, byte> accountNames = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<long, string> recordedAccounts = new();
    internal BusinessDatabaseTarget Target => settings.Business;
    internal BusinessDatabaseTarget Mall => settings.Mall;
    internal PostgresDatabaseOptions Options => Target.Pool!.Options;
    internal string Schema => Target.Schema!;
    internal string Prefix { get; private init; } = "rg" + Guid.NewGuid().ToString("N")[..12];
    private DevelopmentDatabaseTestFixture(BusinessRuntimeSettings settings) => this.settings = settings;
    internal static Task<DevelopmentDatabaseTestFixture> CreateAsync(string label)
    {
        var selected = BusinessRuntimeSettings.Load(Directory.GetCurrentDirectory());
        if (!selected.Business.IsPostgres)
        {
            selected.DisposeAsync().AsTask().GetAwaiter().GetResult();
            throw new InvalidOperationException("PG regression requires the selected PostgreSQL development database.");
        }
        return Task.FromResult(new DevelopmentDatabaseTestFixture(selected));
    }
    internal static async Task CleanupRecordedRunAsync(string prefix, int count)
    {
        if (prefix.Length != 14 || !prefix.StartsWith("rg", StringComparison.Ordinal)
            || prefix[2..].Any(c => !Uri.IsHexDigit(c)) || count is < 1 or > 100)
            throw new ArgumentException("Select one recorded live-test prefix and its actual player count.");
        var selected = BusinessRuntimeSettings.Load(Directory.GetCurrentDirectory());
        var fixture = new DevelopmentDatabaseTestFixture(selected) { Prefix = prefix };
        for (var index = 0; index < count; index++) fixture.AccountName("native" + index);
        // A recorded run is a cleanup scope, never authority to clear a live
        // writer. The existing destructor is used only after this narrow proof.
        using (var db = BusinessDatabase.Open(fixture.Target, readOnly: true))
        using (var command = db.CreateCommand())
        {
            command.CommandText = "SELECT count(*) FROM character_asset_state s JOIN characters c ON c.id=s.character_id JOIN accounts a ON a.id=c.account_id WHERE a.login=ANY(@names::text[]) AND s.owner_token IS NOT NULL";
            command.Parameters.AddWithValue("@names", fixture.accountNames.Keys.SelectMany(name => new[] { name, LocalAccountStore.LegacyLogin(name) }).ToArray());
            if (Convert.ToInt64(command.ExecuteScalar()) != 0)
                throw new InvalidOperationException("The recorded test run still has actual owned writers; resolve them first.");
        }
        await fixture.DisposeAsync();
    }
    internal static async Task InspectRecordedRunAsync(string prefix, int count, bool cleanupReleased,
        IReadOnlyList<string>? accountLabels = null)
    {
        if (prefix.Length != 14 || !prefix.StartsWith("rg", StringComparison.Ordinal)
            || prefix[2..].Any(c => !Uri.IsHexDigit(c)) || count is < 1 or > 100)
            throw new ArgumentException("Select one recorded live-test prefix and its actual player count.");
        var selected = BusinessRuntimeSettings.Load(Directory.GetCurrentDirectory());
        var fixture = new DevelopmentDatabaseTestFixture(selected) { Prefix = prefix };
        var settingsDisposed = false;
        try
        {
            if (accountLabels is not null && (accountLabels.Count != count || accountLabels.Distinct().Count() != count))
                throw new ArgumentException("Recorded account labels must cover exactly the selected run.");
            foreach (var label in accountLabels ?? Enumerable.Range(0, count).Select(index => "native" + index).ToArray())
                fixture.AccountName(label);
            var rows = new List<(string Login, long Character, long Version, long Epoch, bool Owned, long SavedPrefix)>();
            using (var db = BusinessDatabase.Open(fixture.Target, readOnly: true))
            using (var command = db.CreateCommand())
            {
                command.CommandText = """
                    SELECT a.login,c.id,s.asset_version,s.owner_epoch,s.owner_token IS NOT NULL,
                        COALESCE((SELECT max(b.last_sequence) FROM character_asset_batches b
                            WHERE b.character_id=c.id AND b.owner_epoch=s.owner_epoch),0)
                    FROM accounts a JOIN characters c ON c.account_id=a.id
                    JOIN character_asset_state s ON s.character_id=c.id
                    WHERE a.login=ANY(@names::text[]) ORDER BY c.id
                    """;
                command.Parameters.AddWithValue("@names", fixture.accountNames.Keys.SelectMany(name => new[] { name, LocalAccountStore.LegacyLogin(name) }).ToArray());
                using var reader = command.ExecuteReader();
                while (reader.Read()) rows.Add((reader.GetString(0), reader.GetInt64(1), reader.GetInt64(2),
                    reader.GetInt64(3), reader.GetBoolean(4), reader.GetInt64(5)));
            }
            Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(new
            {
                Prefix = prefix, ExpectedPlayers = count, ObservedPlayers = rows.Count,
                Rows = rows.Select(row => new { row.Character, row.Version, row.Epoch, row.Owned, row.SavedPrefix })
            }));
            if (!cleanupReleased) return;
            var ownedAccounts = rows.Where(row => row.Owned).Select(row => row.Login).ToHashSet(StringComparer.Ordinal);
            foreach (var name in fixture.accountNames.Keys)
                if (ownedAccounts.Contains(name) || ownedAccounts.Contains(LocalAccountStore.LegacyLogin(name)))
                    fixture.accountNames.TryRemove(name, out _);
            await fixture.DisposeAsync();
            settingsDisposed = true;
            Console.WriteLine($"Recorded run retained {rows.Count(row => row.Owned)} still-owned characters; no owner token was cleared.");
        }
        finally { if (!settingsDisposed) await selected.DisposeAsync(); }
    }
    internal static string Qualify(string name) => ambient.Value?.Name(name) ?? name;
    internal static string QualifyAccount(string name) => ambient.Value?.AccountName(name) ?? name;
    internal static BusinessDatabaseTarget CompanionMall(BusinessDatabaseTarget fallback) => ambient.Value?.Mall ?? fallback;
    internal IDisposable Enter()
    {
        var previous = ambient.Value; ambient.Value = this;
        return new AmbientScope(() => ambient.Value = previous);
    }
    internal string Name(string label) => Prefix[..8] + Digest(label)[..8];
    internal string AccountName(string label)
    {
        var name = Prefix + "a" + Digest(label)[..16];
        accountNames.TryAdd(name, 0);
        return name;
    }
    internal long CreateAccount(string label)
    {
        var name = AccountName(label);
        var id = new CharacterStore(Target).GetOrCreateLocalAccount(name);
        RecordAccount(id, name); return id;
    }
    internal Character CreateCharacter(long accountId, int slot, string label, int classId = 4, byte[]? appearance = null)
        => new CharacterStore(Target).Create(accountId, slot, Name(label), classId, appearance ?? new byte[32]);
    internal void RecordAccount(long accountId, string login)
    {
        if (!accountNames.ContainsKey(login)) throw new InvalidOperationException("Account is outside the fixture namespace.");
        recordedAccounts.TryAdd(accountId, login);
    }
    internal static IDisposable ApplyPolicy(ServerRuntimeConfiguration configuration,
        Func<ServerRuntimePolicy, ServerRuntimePolicy> change, string reason)
    {
        var previous = configuration.Current.Runtime;
        var applied = configuration.Update(new(configuration.Current.Revision, change(previous), reason));
        return new AmbientScope(() =>
        {
            configuration.Reload();
            var current = configuration.Current;
            if (current.Runtime == applied.Runtime)
                configuration.Update(new(current.Revision, previous, "restore concentrated regression policy"));
            else Console.WriteLine("Runtime policy changed independently; regression restoration preserved the later edit.");
        });
    }
    internal static async Task<int> CleanupEquipmentShopMarkerAsync()
    {
        await using var selected = BusinessRuntimeSettings.Load(Directory.GetCurrentDirectory());
        if (!selected.Business.IsPostgres) throw new InvalidOperationException("Marker cleanup requires the selected development PG target.");
        var target = selected.Business;
        var candidates = new List<(long Character, long Account)>();
        using (var db = BusinessDatabase.Open(target, readOnly: true))
        using (var command = db.CreateCommand())
        {
            command.CommandText = """
                SELECT c.id,c.account_id FROM characters c JOIN character_progress p ON p.character_id=c.id
                WHERE p.profile_json->'FutureEquipmentShopField'='73'::jsonb
                    AND c.name NOT LIKE 'rg%' ORDER BY c.id;
                """;
            using var reader = command.ExecuteReader();
            while (reader.Read()) candidates.Add((reader.GetInt64(0), reader.GetInt64(1)));
        }
        var removed = 0;
        foreach (var candidate in candidates)
        {
            using var db = BusinessDatabase.Open(target); using var tx = db.BeginTransaction();
            BusinessDatabase.RequireOwner(db, tx, candidate.Account, candidate.Character);
            using var command = db.CreateCommand(); command.Transaction = tx;
            command.CommandText = "SELECT asset_version,owner_token,owner_lease_until_utc_ms FROM character_asset_state WHERE character_id=@id FOR UPDATE;";
            command.Parameters.AddWithValue("@id", candidate.Character);
            long? version = null; string? token = null; long expiry = 0;
            using (var reader = command.ExecuteReader())
                if (reader.Read())
                {
                    version = reader.GetInt64(0);
                    token = reader.IsDBNull(1) ? null : reader.GetString(1);
                    expiry = reader.GetInt64(2);
                }
            if (token is not null)
            {
                if (expiry <= DateTimeOffset.UtcNow.ToUnixTimeMilliseconds())
                    throw new InvalidOperationException($"Equipment shop test marker retained on expired owner {candidate.Character}; cleanup must not bypass its lease.");
                PostgresCharacterAssetPersistence.Authorize(db, tx, candidate.Character, token);
            }
            command.CommandText = """
                UPDATE character_progress SET profile_json=profile_json-'FutureEquipmentShopField'
                WHERE character_id=@id AND profile_json->'FutureEquipmentShopField'='73'::jsonb;
                """;
            var changed = command.ExecuteNonQuery();
            if (changed != 0 && version is { } before)
            {
                // Removing this test-only unknown key changes no business state.
                // Undo only its trigger increment while this exact role is locked,
                // keeping a running owner's otherwise valid snapshot/version.
                command.CommandText = "UPDATE character_asset_state SET asset_version=@version WHERE character_id=@id AND asset_version=@next;";
                command.Parameters.AddWithValue("@version", before); command.Parameters.AddWithValue("@next", checked(before + 1));
                if (command.ExecuteNonQuery() != 1) throw new InvalidDataException("Test marker cleanup changed an unexpected asset version.");
            }
            tx.Commit(); removed += changed;
        }
        Console.WriteLine($"Removed equipment-shop test marker from {removed} existing development characters; role versions and other fields preserved.");
        return removed;
    }
    private static string Digest(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value))).ToLowerInvariant();
    public async ValueTask DisposeAsync()
    {
        // Release every in-memory owner before deleting only its known rows.
        if (Target.Assets is { } assets) await assets.DisposeAsync();
        try
        {
            using var native = new NpgsqlConnection(Options.Build(Schema).ConnectionString);
            await native.OpenAsync();
            using var db = new BusinessConnection(native, Target, owns: false);
            using var tx = db.BeginTransaction();
            var logins = accountNames.Keys.SelectMany(name => new[] { name, LocalAccountStore.LegacyLogin(name) }).ToArray();
            using var find = db.CreateCommand(); find.Transaction = tx;
            find.CommandText = "SELECT id,login FROM accounts WHERE login=ANY(@names::text[]) ORDER BY id FOR UPDATE;";
            find.Parameters.AddWithValue("@names", logins);
            var accounts = new List<long>();
            using (var reader = find.ExecuteReader())
                while (reader.Read())
                {
                    var id = reader.GetInt64(0); var login = reader.GetString(1);
                    if (!logins.Contains(login, StringComparer.Ordinal)) throw new InvalidOperationException("Cleanup owner name differs.");
                    if (recordedAccounts.TryGetValue(id, out var recorded) && login != recorded && login != LocalAccountStore.LegacyLogin(recorded))
                        throw new InvalidOperationException("Cleanup owner identity differs.");
                    accounts.Add(id);
                }
            if (accounts.Count == 0) { tx.Commit(); return; }
            using var chars = db.CreateCommand(); chars.Transaction = tx;
            chars.CommandText = "SELECT id FROM characters WHERE account_id=ANY(@accounts::bigint[]) ORDER BY id FOR UPDATE;";
            chars.Parameters.AddWithValue("@accounts", accounts.ToArray());
            var characterIds = new List<long>();
            using (var reader = chars.ExecuteReader()) while (reader.Read()) characterIds.Add(reader.GetInt64(0));
            // A fixture namespace proves which rows belong to this run, never
            // that another live service has released its actual writer.
            using var owners = db.CreateCommand(); owners.Transaction = tx;
            owners.CommandText = "SELECT character_id,owner_token FROM character_asset_state WHERE character_id=ANY(@ids::bigint[]) AND owner_token IS NOT NULL;";
            owners.Parameters.AddWithValue("@ids", characterIds.ToArray());
            var tokens = new List<(long Id, string Token)>();
            using (var reader = owners.ExecuteReader()) while (reader.Read()) tokens.Add((reader.GetInt64(0), reader.GetString(1)));
            if (tokens.Count != 0)
                throw new InvalidOperationException("Fixture cleanup retains still-owned characters until their original Archive writer releases: "
                    + string.Join(',', tokens.Select(owner => owner.Id)));
            var tables = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
            using var schema = db.CreateCommand(); schema.Transaction = tx;
            schema.CommandText = "SELECT c.table_name,c.column_name FROM information_schema.columns c JOIN information_schema.tables t ON t.table_schema=c.table_schema AND t.table_name=c.table_name WHERE c.table_schema=current_schema() AND t.table_type='BASE TABLE';";
            using (var reader = schema.ExecuteReader())
                while (reader.Read())
                {
                    var table = reader.GetString(0);
                    if (!tables.TryGetValue(table, out var columns)) tables[table] = columns = [];
                    columns.Add(reader.GetString(1));
                }
            var children = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            schema.CommandText = "SELECT child.relname,parent.relname FROM pg_constraint f JOIN pg_class child ON child.oid=f.conrelid JOIN pg_class parent ON parent.oid=f.confrelid JOIN pg_namespace n ON n.oid=child.relnamespace WHERE f.contype='f' AND n.nspname=current_schema();";
            using (var reader = schema.ExecuteReader())
                while (reader.Read())
                {
                    var parent = reader.GetString(1);
                    if (!children.TryGetValue(parent, out var list)) children[parent] = list = [];
                    list.Add(reader.GetString(0));
                }
            var visited = new HashSet<string>(StringComparer.Ordinal); var order = new List<string>();
            void Visit(string table)
            {
                if (!visited.Add(table)) return;
                if (children.TryGetValue(table, out var list)) foreach (var child in list) Visit(child);
                order.Add(table);
            }
            Visit("accounts"); foreach (var table in tables.Keys) Visit(table);
            foreach (var table in order)
            {
                if (!tables.TryGetValue(table, out var columns)) continue;
                var predicates = new List<string>();
                foreach (var column in new[] { "character_id", "owner_character_id", "claimed_character_id" })
                    if (columns.Contains(column)) predicates.Add($"\"{column}\"=ANY(@characters::bigint[])");
                if (columns.Contains("account_id")) predicates.Add("account_id=ANY(@accounts::bigint[])");
                if (table == "accounts") predicates.Add("id=ANY(@accounts::bigint[])");
                if (predicates.Count == 0) continue;
                if (table.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '_')) throw new InvalidDataException("Unexpected cleanup table name.");
                using var remove = db.CreateCommand(); remove.Transaction = tx;
                remove.CommandText = $"DELETE FROM \"{table}\" WHERE {string.Join(" OR ", predicates)};";
                remove.Parameters.AddWithValue("@characters", characterIds.ToArray()); remove.Parameters.AddWithValue("@accounts", accounts.ToArray());
                remove.ExecuteNonQuery();
            }
            tx.Commit();
            Console.WriteLine($"Development PG fixture cleaned {accounts.Count} owned accounts / {characterIds.Count} characters ({Prefix}).");
        }
        finally { await settings.DisposeAsync(); }
    }
    private sealed class AmbientScope(Action dispose) : IDisposable { public void Dispose() => dispose(); }
}
