using System.Buffers.Binary;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Persistence.Postgres;

namespace Impact.Server.Persistence;

public sealed record DevelopmentRosterItem(string Source, string ClientKey, uint ClientId, string Name,
    ushort Group, ushort Slot, ushort RequiredLevel, ushort Quality, bool Equipped = true);
public sealed record DevelopmentRosterCharacter(string Name, string Profession, uint ClassMask, uint Body,
    string BodyName, int AccountIndex, int Slot, ushort Level, IReadOnlyList<DevelopmentRosterItem> Items,
    long? CharacterId = null);
public sealed record DevelopmentRosterAccount(int Index, string LoginName, long? AccountId);
public sealed record DevelopmentRosterReport(string Schema, int RemovedCharacters, int ExistingCharacters,
    IReadOnlyList<DevelopmentRosterAccount> Accounts, IReadOnlyList<DevelopmentRosterCharacter> Characters,
    IReadOnlyDictionary<string, int>? RemovedRows = null);

// Explicit developer data provisioning. Catalog inputs remain the current read-only resource database.
// Preparing resources never writes business data; replacement is one offline character-owned transaction.
public sealed partial class DevelopmentCharacterRoster
{
    private const string GameSha256 = ClientResourceIdentity.GameSha256;
    private const string IndexSha256 = ClientResourceIdentity.PackageIndexSha256;
    private static readonly uint[] BodyOrder = [1, 0, 3, 2];
    private static readonly InventoryContainer[] Containers = [new(0, 60), new(1, 32, InventoryContainerKind.Equipment), new(2, 32, InventoryContainerKind.Equipment, 1)];
    private sealed record PreparedItem(DevelopmentRosterItem Description, InventoryItem Prototype);
    private sealed record PreparedCharacter(DevelopmentRosterCharacter Description, byte[] Appearance,
        CharacterInitialProfile Profile, IReadOnlyList<PreparedItem> Items);
    private sealed record ForeignKey(string Table, string Parent, string[] Columns, string[] ParentColumns);
    private sealed record ExistingState(long PrimaryAccount, string PrimaryLogin, int CharacterCount,
        byte[] Appearance, IReadOnlyDictionary<string, long> Credentials);

    private readonly string workspace;
    private readonly ClientResourceCatalog resources;
    private readonly ClientItemCatalog items;
    private readonly ClientGmItemGrantCatalog grants;
    private readonly ClientStrengtheningAttributeCatalog attributes;
    private readonly ClientSkillCatalog skills;
    private readonly Dictionary<uint, GmItemGrantDefinition> grantCache = new();
    private readonly List<string> gaps = new();

    public DevelopmentCharacterRoster(string workspace)
    {
        this.workspace = Path.GetFullPath(workspace);
        resources = ClientResourceIdentity.OpenData(this.workspace);
        items = new(new(resources), resources);
        grants = new(items, resources);
        attributes = new(resources, items.GetItem, new(resources));
        skills = new(resources);
    }

    public async Task<DevelopmentRosterReport> PrepareAsync()
    {
        await using var target = LoadTarget();
        var state = ReadExisting(target);
        var prepared = PrepareCharacters(state.Appearance);
        return Report(target, state, prepared);
    }

    public async Task<DevelopmentRosterReport> ReplaceAsync()
    {
        RequireOffline();
        await using var target = LoadTarget();
        var state = ReadExisting(target);
        var prepared = PrepareCharacters(state.Appearance);
        var preview = Report(target, state, prepared);
        using var db = BusinessDatabase.Open(target); using var tx = db.BeginTransaction();
        using var command = db.CreateCommand(); command.Transaction = tx;
        command.CommandText = "LOCK TABLE characters IN ACCESS EXCLUSIVE MODE; SELECT id FROM characters ORDER BY id;";
        var oldIds = new List<long>();
        using (var reader = command.ExecuteReader()) while (reader.Read()) oldIds.Add(reader.GetInt64(0));
        if (oldIds.Count != state.CharacterCount) throw new InvalidDataException("Character roster changed after preflight; nothing was replaced.");
        var deleted = DeleteCharacterRows(db, tx, oldIds);
        var accounts = new List<DevelopmentRosterAccount>();
        foreach (var account in preview.Accounts)
        {
            var id = account.Index == 0 ? state.PrimaryAccount : EnsureDevelopmentAlias(db, tx, state.PrimaryAccount, account.LoginName);
            accounts.Add(account with { AccountId = id });
        }
        var inventory = new InventoryStore(target, items.GetItem, new ClientEquipmentScoreCatalog(resources, items.GetItem));
        var progress = new CharacterProgressStore(target);
        var experience = new CharacterExperienceStore(new(resources), attributes);
        var created = new List<DevelopmentRosterCharacter>();
        foreach (var row in prepared)
        {
            var description = row.Description;
            var account = accounts[description.AccountIndex].AccountId!.Value;
            var character = CharacterStore.Create(db, tx, account, description.Slot, description.Name,
                checked((int)description.ClassMask), row.Appearance);
            progress.GetOrCreate(db, tx, character);
            inventory.EnsureInitial(db, tx, character.Id, "developer-all-professions-level85", Containers, [], []);
            experience.SetLevelInTransaction(db, tx, character.Id, description.Level);
            var snapshot = InventoryStore.ReadSnapshot(db, tx, character.Id);
            foreach (var item in row.Items)
                snapshot = inventory.AddItems(db, tx, character.Id, 1, item.Prototype with { CharacterId = character.Id }, snapshot);
            snapshot = inventory.EquipOwnedTemplates(db, tx, account, character.Id, row.Items.Where(item => item.Description.Equipped).Select(item => item.Description.ClientId).ToArray());
            inventory.ValidateEquipmentSnapshot(db, tx, character.Id);
            experience.SetLevelInTransaction(db, tx, character.Id, description.Level);
            var saved = progress.GetOrCreate(db, tx, character);
            if (saved.Level != 85 || saved.Experience != 0 || saved.CurrentHp != saved.MaxHp
                || CharacterBodyType.Read(character.Appearance) != description.Body)
                throw new InvalidDataException($"{description.Name}: persisted level, health or body differs.");
            if (snapshot.Items.Count(item => item.ContainerId is 1 or 2) != row.Items.Count(item => item.Description.Equipped))
                throw new InvalidDataException($"{description.Name}: not every planned item was equipped.");
            created.Add(description with { CharacterId = character.Id });
        }
        command.CommandText = "SELECT count(*) FROM characters;";
        if (Convert.ToInt32(command.ExecuteScalar()) != created.Count) throw new InvalidDataException("Character roster replacement count differs.");
        tx.Commit();
        return new(target.Schema!, oldIds.Count, state.CharacterCount, accounts, created, deleted);
    }

    private void RequireOffline()
    {
        var leases = Path.Combine(workspace, "work/runtime/services/.leases");
        if (Directory.Exists(leases))
            foreach (var file in Directory.EnumerateFiles(leases, "*.state.json", SearchOption.AllDirectories))
            {
                var state = JsonNode.Parse(File.ReadAllText(file));
                if (state?["processId"]?.GetValue<int>() is not { } pid) continue;
                try
                {
                    using var process = System.Diagnostics.Process.GetProcessById(pid);
                    if (state?["processStartUtcTicks"]?.GetValue<long>() is { } ticks
                        && process.StartTime.ToUniversalTime().Ticks != ticks) continue;
                    if (!process.HasExited) throw new InvalidOperationException("Stop the selected five-service fleet before offline character administration.");
                }
                catch (ArgumentException) { }
            }
        foreach (var name in new[] { "local-server.json", "gm.local.json" })
        {
            // The five-service selector supersedes a stale legacy PID marker.
            // Windows can reuse that PID for an unrelated desktop process.
            if (name == "local-server.json" && File.Exists(Path.Combine(workspace, "work/runtime/services/fleet.local.json"))) continue;
            var path = Path.Combine(workspace, "work", "runtime", name);
            if (!File.Exists(path)) continue;
            var state = JsonNode.Parse(File.ReadAllText(path));
            var process = state?["processId"]?.GetValue<int>();
            if (process is null) continue;
            try
            {
                using var running = System.Diagnostics.Process.GetProcessById(process.Value);
                if (!running.HasExited) throw new InvalidOperationException("Stop game/GM database writers before replacing development characters.");
            }
            catch (ArgumentException) { /* The recorded process no longer exists. */ }
        }
    }

    private BusinessDatabaseTarget LoadTarget()
    {
        var selection = JsonNode.Parse(File.ReadAllText(Path.Combine(workspace, "work", "runtime", "business-database.local.json")))!.AsObject();
        if (selection["provider"]?.GetValue<string>() != "postgresql") throw new InvalidDataException("Roster replacement requires the selected shared PostgreSQL development database.");
        var path = Path.GetFullPath(selection["optionsFile"]!.GetValue<string>(), workspace);
        var options = JsonSerializer.SerializeToNode(PostgresDatabaseOptions.Load(path))!.AsObject();
        // Administrative bulk data preparation owns one transaction; runtime pool configuration is unchanged.
        options[nameof(PostgresDatabaseOptions.OperationTimeoutSeconds)] = 600;
        options[nameof(PostgresDatabaseOptions.CommandTimeoutSeconds)] = 60;
        var target = BusinessDatabaseTarget.Postgres(options.Deserialize<PostgresDatabaseOptions>()!, selection["businessSchema"]!.GetValue<string>());
        try { PostgresRuntimeSchema.RequireReady(target); return target; }
        catch { target.DisposeAsync().AsTask().GetAwaiter().GetResult(); throw; }
    }

    private ExistingState ReadExisting(BusinessDatabaseTarget target)
    {
        var launcher = Path.Combine(workspace, "work", "runtime", "launcher.json");
        var selected = File.Exists(launcher) ? JsonNode.Parse(File.ReadAllText(launcher))?["Account"]?.GetValue<string>() : null;
        using var db = BusinessDatabase.Open(target, readOnly: true); using var tx = db.BeginTransaction(readOnly: true);
        using var command = db.CreateCommand(); command.Transaction = tx;
        command.CommandText = "SELECT login_name,account_id FROM local_account_credentials ORDER BY account_id;";
        var accounts = new Dictionary<string, long>(StringComparer.Ordinal);
        using (var reader = command.ExecuteReader()) while (reader.Read()) accounts.Add(reader.GetString(0), reader.GetInt64(1));
        if (accounts.Count == 0) throw new InvalidDataException("No password-enabled local account is available for the requested roster.");
        selected = selected is not null && accounts.ContainsKey(selected) ? selected : accounts.First().Key;
        command.CommandText = "SELECT count(*) FROM characters;"; var count = Convert.ToInt32(command.ExecuteScalar());
        command.CommandText = "SELECT appearance FROM characters WHERE octet_length(appearance)=32 ORDER BY account_id=@account DESC,id LIMIT 1;";
        command.Parameters.AddWithValue("@account", accounts[selected]);
        var appearance = command.ExecuteScalar() as byte[] ?? new byte[32];
        tx.Commit();
        return new(accounts[selected], selected, count, appearance, accounts);
    }

    private List<PreparedCharacter> PrepareCharacters(byte[] originalAppearance)
    {
        var ordinary = resources.GetAll("C_Item.ini").Where(row => row.ClientId is > 0 && row.Fields.Length == 69
            && Number(row.Fields[13]) == 85 && Number(row.Fields[8]) is >= 1 and <= 27 or >= 37 and <= 39).ToArray();
        var fashion = resources.GetAll("C_ItemMall.ini").Where(row => row.ClientId is > 0 && row.Fields.Length == 69
            && uint.TryParse(row.Fields[8], out var type) && type is >= 31 and <= 36
            && uint.TryParse(row.Fields[17], out var quality) && quality >= 3).ToArray();
        if (skills.Classes.Count == 0) throw new InvalidDataException("Current profession catalog is empty.");
        var result = new List<PreparedCharacter>();
        foreach (var profession in skills.Classes)
        {
            var index = result.Count; var body = BodyOrder[index % BodyOrder.Length];
            var profile = CharacterInitialProfile.Create(profession.ClassMask) with
            { Level = 85, Experience = 0, EquipmentAttributeBaseline = null, Provenance = PlayerEquipmentAttributeBaseline.LevelGrowthProfileProvenance };
            profile = attributes.InitializeStatPoints(attributes.InitializeAdventureRoad(profile), administrative: true);
            var selected = new List<PreparedItem>();
            var slots = new ushort[] { 5, 1, 2, 3, 7, 8, 4, 9, 10, 11, 12 };
            foreach (var slot in slots)
            {
                var candidates = ordinary.Where(row => Number(row.Fields[8]) is >= 7 and <= 27 ? slot == 5
                    && (1u << (checked((int)Number(row.Fields[8])) - 7)) == profession.ClassMask
                    : slot != 5).ToArray();
                selected.Add(SelectItem(candidates, "C_Item.ini", profile, body, 0, slot, selected, index, equipped: slot is not (11 or 12)));
            }
            foreach (var slot in new ushort[] { 1, 13, 2, 4, 5 })
                selected.Add(SelectItem(fashion, "C_ItemMall.ini", profile, body, 1, slot, selected, index));
            var snapshot = Detached(selected);
            var rebuilt = attributes.Rebuild(profile, snapshot);
            if (rebuilt.UnappliedEffects.Count != 0) throw new InvalidDataException($"{profession.Name}: selected equipment contains unresolved effects.");
            var appearance = originalAppearance.ToArray();
            var word = BinaryPrimitives.ReadUInt64LittleEndian(appearance.AsSpan(24));
            BinaryPrimitives.WriteUInt64LittleEndian(appearance.AsSpan(24), (word & ~(3UL << 36)) | ((ulong)body << 36));
            var description = new DevelopmentRosterCharacter(profession.Name + "-小兔子", profession.Name, profession.ClassMask, body,
                BodyName(body), index / CharacterSlotPolicy.MaximumCharacters, index % CharacterSlotPolicy.MaximumCharacters, 85,
                selected.Select(item => item.Description).ToArray());
            if (description.Name.Length > 16) throw new InvalidDataException($"Profession name does not fit the character name limit: {profession.Name}.");
            result.Add(new(description, appearance, rebuilt.Profile, selected));
        }
        return result;
    }

    private PreparedItem SelectItem(IReadOnlyList<ClientResourceRow> candidates, string source, CharacterInitialProfile profile,
        uint body, ushort group, ushort slot, IReadOnlyList<PreparedItem> selected, int variant, bool equipped = true)
    {
        var eligible = new List<(ClientResourceRow Row, ItemDefinition Definition)>();
        foreach (var row in candidates)
        {
            if (selected.Any(item => item.Description.ClientId == row.ClientId)) continue;
            if (new[] { 24, 25 }.Any(i => !string.IsNullOrWhiteSpace(row.Fields[i]) && row.Fields[i] != "0")) continue;
            var definition = items.GetItem(row.ClientId!.Value);
            if (group == 1 && definition is not null && ObsoleteCostume(definition)) continue;
            if (definition is null || definition.EquipmentGroup != group
                || !(definition.EquipmentSlot == slot || definition.AlternateEquipmentSlot == slot)
                || definition.RequiredLevel > profile.Level || definition.MaximumLevel != 0 && definition.MaximumLevel < profile.Level
                || definition.RequiredClassMask != 0 && (definition.RequiredClassMask & profile.ClassMask) == 0
                || definition.CostumeWeaponClassMask != 0 && (definition.CostumeWeaponClassMask & profile.ClassMask) == 0
                || definition.BodyTypeMask is { } mask && (mask & (1 << checked((int)body))) == 0
                || definition.ScoreQualificationReference != 0 || definition.RequiredQualificationScore > 0 || definition.RequiredTotalEidolonScore > 0) continue;
            eligible.Add((row, definition));
        }
        foreach (var quality in eligible.GroupBy(row => row.Definition.QualityCode).OrderByDescending(rows => rows.Key))
        {
            var rows = quality.OrderBy(row => row.Row.ClientId).ToArray();
            for (var offset = 0; offset < rows.Length; offset++)
            {
                var (row, definition) = rows[(variant + offset) % rows.Length];
                try
                {
                    if (!grantCache.TryGetValue(definition.Id, out var grant))
                        grantCache.Add(definition.Id, grant = grants.Resolve(source, row.ClientKey, definition.Id));
                    var prototype = grant.Create(0);
                    var description = new DevelopmentRosterItem(source, row.ClientKey, definition.Id, definition.Name ?? row.ClientKey,
                        group, slot, definition.RequiredLevel, definition.QualityCode, equipped);
                    var item = new PreparedItem(description, prototype);
                    if (group == 0 && equipped)
                    {
                        var projection = attributes.Rebuild(profile, Detached(selected.Append(item).Where(value => value.Description.Group == 0).ToArray()));
                        if (projection.UnappliedEffects.Count != 0) throw new InvalidDataException(ClientMainWeaponCatalog.DescribeUnappliedEffects(projection.UnappliedEffects));
                    }
                    return item;
                }
                catch (Exception error) when (error is InvalidDataException or FormatException or OverflowException)
                { gaps.Add($"{source}/{row.ClientKey}: {error.Message}"); }
            }
        }
        throw new InvalidDataException($"No eligible equipment: class={profile.ClassMask}, body={body}, group={group}, slot={slot}, level={profile.Level}. " + string.Join("; ", gaps.TakeLast(12)));
    }

    private static InventorySnapshot Detached(IReadOnlyList<PreparedItem> items)
        => new(Containers, items.Where(item => item.Description.Equipped).Select((item, index) => item.Prototype with
        { InstanceId = index + 1, CharacterId = 0, ContainerId = item.Description.Group == 0 ? (ushort)1 : (ushort)2, Slot = item.Description.Slot }).ToArray());

    private static DevelopmentRosterReport Report(BusinessDatabaseTarget target, ExistingState state, IReadOnlyList<PreparedCharacter> rows)
    {
        var count = (rows.Count + CharacterSlotPolicy.MaximumCharacters - 1) / CharacterSlotPolicy.MaximumCharacters;
        var accounts = Enumerable.Range(0, count).Select(index =>
        {
            var name = index == 0 ? state.PrimaryLogin : state.PrimaryLogin[..Math.Min(25, state.PrimaryLogin.Length)] + "Rabbit" + (index + 1);
            return new DevelopmentRosterAccount(index, name, state.Credentials.TryGetValue(name, out var id) ? id : null);
        }).ToArray();
        return new(target.Schema!, 0, state.CharacterCount, accounts, rows.Select(row => row.Description).ToArray());
    }

    private static long EnsureDevelopmentAlias(BusinessConnection db, BusinessTransaction tx, long primary, string login)
    {
        using var command = db.CreateCommand(); command.Transaction = tx;
        command.CommandText = "INSERT INTO accounts(login) VALUES(@mapped) ON CONFLICT(login) DO NOTHING; SELECT id FROM accounts WHERE login=@mapped;";
        command.Parameters.AddWithValue("@mapped", LocalAccountStore.LegacyLogin(login));
        var id = Convert.ToInt64(command.ExecuteScalar());
        command.Parameters.AddWithValue("@id", id); command.Parameters.AddWithValue("@primary", primary); command.Parameters.AddWithValue("@name", login);
        // Alias authentication uses the same existing password verifier; no plaintext is read or logged.
        command.CommandText = """
            INSERT INTO local_account_credentials(account_id,login_name,password_hash,password_salt,password_iterations,password_scheme)
            SELECT @id,@name,password_hash,password_salt,password_iterations,password_scheme FROM local_account_credentials WHERE account_id=@primary
            ON CONFLICT(account_id) DO NOTHING;
            """;
        command.ExecuteNonQuery(); return id;
    }

    internal static Dictionary<string, int> DeleteCharacterRows(BusinessConnection db, BusinessTransaction tx, IReadOnlyList<long> ids)
    {
        var result = new Dictionary<string, int>(StringComparer.Ordinal);
        if (ids.Count == 0) return result;
        var schema = db.Target!.Schema!;
        using var command = db.CreateCommand(); command.Transaction = tx;
        command.CommandText = """
            SELECT child.relname,parent.relname,
                ARRAY(SELECT attname FROM unnest(k.conkey) WITH ORDINALITY keys(n,ord) JOIN pg_attribute a ON a.attrelid=k.conrelid AND a.attnum=keys.n ORDER BY ord),
                ARRAY(SELECT attname FROM unnest(k.confkey) WITH ORDINALITY keys(n,ord) JOIN pg_attribute a ON a.attrelid=k.confrelid AND a.attnum=keys.n ORDER BY ord)
            FROM pg_constraint k JOIN pg_class child ON child.oid=k.conrelid JOIN pg_namespace cn ON cn.oid=child.relnamespace
            JOIN pg_class parent ON parent.oid=k.confrelid JOIN pg_namespace pn ON pn.oid=parent.relnamespace
            WHERE k.contype='f' AND cn.nspname=current_schema() AND pn.nspname=current_schema();
            """;
        var keys = new List<ForeignKey>();
        using (var reader = command.ExecuteReader()) while (reader.Read())
                keys.Add(new(reader.GetString(0), reader.GetString(1), reader.GetFieldValue<string[]>(2), reader.GetFieldValue<string[]>(3)));
        var depth = new Dictionary<string, int>(StringComparer.Ordinal) { ["characters"] = 0 };
        for (var step = 0; step < keys.Count; step++)
            foreach (var key in keys.Where(key => depth.ContainsKey(key.Parent)))
                depth[key.Table] = Math.Max(depth.GetValueOrDefault(key.Table), depth[key.Parent] + 1);
        var old = string.Join(',', ids.Select(id => id.ToString(CultureInfo.InvariantCulture)));
        command.CommandText = $"UPDATE character_asset_state SET owner_token=NULL,owner_lease_until_utc_ms=0 WHERE character_id IN({old});";
        command.ExecuteNonQuery();
        foreach (var table in depth.Keys.Where(table => table != "characters" && table != "character_asset_state").OrderByDescending(table => depth[table])) Delete(table);
        if (depth.ContainsKey("character_asset_state")) Delete("character_asset_state");
        Delete("characters"); return result;

        void Delete(string table)
        {
            command.CommandText = $"DELETE FROM {Q(schema)}.{Q(table)} d WHERE {Predicate(table, "d", 0)};";
            result[table] = command.ExecuteNonQuery();
        }
        string Predicate(string table, string alias, int level)
        {
            if (table == "characters") return $"{alias}.id IN({old})";
            if (level > keys.Count) throw new InvalidDataException("Character-owned foreign keys contain a cycle.");
            var predicates = keys.Where(key => key.Table == table && depth.ContainsKey(key.Parent)).Select((key, index) =>
            {
                var parent = "p" + level + "_" + index;
                var join = string.Join(" AND ", key.Columns.Select((column, i) => $"{alias}.{Q(column)}={parent}.{Q(key.ParentColumns[i])}"));
                return $"EXISTS(SELECT 1 FROM {Q(schema)}.{Q(key.Parent)} {parent} WHERE {join} AND {Predicate(key.Parent, parent, level + 1)})";
            });
            return "(" + string.Join(" OR ", predicates) + ")";
        }
    }

    private static uint Number(string value) => string.IsNullOrWhiteSpace(value) ? 0u : uint.Parse(value, NumberStyles.None, CultureInfo.InvariantCulture);
    private static bool ObsoleteCostume(ItemDefinition item) => new[] { "废弃", "廢棄", "未使用", "测试", "測試" }
        .Any(marker => (item.Name ?? "").Contains(marker, StringComparison.Ordinal)
            || (item.SourceName ?? "").Contains(marker, StringComparison.Ordinal));
    private static string BodyName(uint body) => body switch { 0 => "女", 1 => "男", 2 => "萝莉", 3 => "正太", _ => throw new ArgumentOutOfRangeException(nameof(body)) };
    private static string Q(string value) => "\"" + value.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
}
