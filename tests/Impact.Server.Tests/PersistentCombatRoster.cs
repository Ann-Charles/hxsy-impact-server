using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;

// Real development accounts and characters. The local credential journal is
// retained across runs, including partial preparation; disposal only closes IO.
internal sealed class PersistentCombatRoster : IAsyncDisposable
{
    internal sealed class Member(Character character, string account, string password)
    {
        internal Character Character { get; } = character;
        internal string Account { get; } = account;
        internal string Password { get; } = password;
    }

    private sealed class Journal
    {
        public Journal() { }
        public int Version { get; set; } = 1;
        public string DatabaseIdentityHash { get; set; } = "";
        public List<Identity> Members { get; set; } = [];
    }
    private sealed class Identity
    {
        public Identity() { }
        public string Profession { get; set; } = "";
        public uint ClassMask { get; set; }
        public string Account { get; set; } = "";
        public string Password { get; set; } = "";
        public long AccountId { get; set; }
        public string CharacterName { get; set; } = "";
        public long CharacterId { get; set; }
    }

    private readonly BusinessRuntimeSettings settings;
    private readonly FileStream journalLock;
    private readonly Journal journal;
    private readonly bool readExistingOnly;
    internal BusinessDatabaseTarget Target => settings.Business;
    internal string Path { get; }
    internal List<object> Preparation { get; } = [];
    private static readonly JsonSerializerOptions json = new() { WriteIndented = true };
    private readonly (uint Mask, string Key, string Name)[] professions;
    private static readonly (uint Mask, string Key, string Name)[] fourProfessions =
        [(131072, "whip", "组测御神鞭"), (1, "dual", "组测双刀"), (2048, "scythe", "组测镰刀"), (4, "axe", "组测双手斧")];
    internal const string FourProfessionJournalName = "four-profession-party-right60";
    internal static IReadOnlyList<(uint Mask, string Key, string Name)> FourProfessionSelections
        => Array.AsReadOnly(fourProfessions);

    internal PersistentCombatRoster(string workspace, short branch, bool readExistingOnly = false)
        : this(workspace, branch, fourProfessions, FourProfessionJournalName, readExistingOnly) { }

    internal PersistentCombatRoster(string workspace, short branch,
        IReadOnlyList<(uint Mask, string Key, string Name)> selectedProfessions, string journalName,
        bool readExistingOnly = false)
    {
        this.readExistingOnly = readExistingOnly;
        ArgumentNullException.ThrowIfNull(selectedProfessions);
        professions = selectedProfessions.ToArray();
        if (professions.Length is < 1 or > 21 || professions.Select(p => p.Mask).Distinct().Count() != professions.Length
            || professions.Select(p => p.Key).Distinct(StringComparer.Ordinal).Count() != professions.Length
            || professions.Select(p => p.Name).Distinct(StringComparer.Ordinal).Count() != professions.Length
            || professions.Any(p => p.Mask == 0 || (p.Mask & (p.Mask - 1)) != 0
                || p.Key.Length is < 1 or > 16 || p.Key.Any(c => c is < 'a' or > 'z')
                || string.IsNullOrWhiteSpace(p.Name))
            || string.IsNullOrWhiteSpace(journalName) || journalName is "." or ".."
            || journalName.IndexOfAny(System.IO.Path.GetInvalidFileNameChars()) >= 0)
            throw new InvalidDataException("Persistent profession definitions and a local journal name must be distinct and qualified.");
        if (branch != 1) throw new InvalidDataException("The retained combat roster currently supports right60 only (HXSY_PARTY_BRANCH=1).");
        Path = System.IO.Path.GetFullPath(System.IO.Path.Combine(workspace, "work", "runtime", journalName + ".local.json"));
        if (readExistingOnly && !File.Exists(Path))
            throw new InvalidDataException("Recovery requires the existing complete persistent roster; it cannot create identities.");
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
        journalLock = new FileStream(Path + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        try
        {
            settings = BusinessRuntimeSettings.Load(workspace);
            if (!Target.IsPostgres) throw new InvalidDataException("Persistent combat preparation requires the selected development PostgreSQL business target.");
            var databaseHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Target.RewardJournalIdentity)));
            journal = File.Exists(Path) ? JsonSerializer.Deserialize<Journal>(File.ReadAllText(Path), json)
                ?? throw new InvalidDataException("Persistent roster credential journal is empty; it was not replaced.")
                : new Journal { DatabaseIdentityHash = databaseHash };
            if (journal.Version != 1 || journal.DatabaseIdentityHash != databaseHash
                || journal.Members.GroupBy(m => m.Profession).Any(group => group.Count() != 1)
                || journal.Members.Any(m => !professions.Any(p => p.Key == m.Profession && p.Mask == m.ClassMask)))
                throw new InvalidDataException("Persistent roster identity/version differs from the selected business database; nothing was replaced.");
            if (!readExistingOnly) SaveJournal();
        }
        catch
        {
            if (settings is not null) settings.DisposeAsync().AsTask().GetAwaiter().GetResult();
            journalLock.Dispose();
            throw;
        }
    }

    internal IReadOnlyList<Member> LoadExisting()
    {
        if (journal.Members.Count != professions.Length || journal.Members.Any(m => m.AccountId <= 0 || m.CharacterId <= 0)
            || journal.Members.Select(m => m.Account).Distinct(StringComparer.Ordinal).Count() != professions.Length
            || journal.Members.Select(m => m.AccountId).Distinct().Count() != professions.Length
            || journal.Members.Select(m => m.CharacterId).Distinct().Count() != professions.Length)
            throw new InvalidDataException("Recovery requires " + professions.Length + " complete distinct retained account/character identities.");
        var accounts = new LocalAccountStore(Target);
        var characters = new CharacterStore(Target);
        var result = new List<Member>();
        foreach (var profession in professions)
        {
            var identity = journal.Members.Single(m => m.Profession == profession.Key && m.ClassMask == profession.Mask);
            var authenticated = accounts.Authenticate(identity.Account, identity.Password);
            if (authenticated.Status != AccountLoginStatus.Success || authenticated.AccountId != identity.AccountId)
                throw new InvalidDataException("Retained recovery account authentication differs: " + identity.Account);
            var existing = characters.List(identity.AccountId);
            if (existing.Count != 1)
                throw new InvalidDataException("Recovery requires exactly one retained character per account: " + identity.AccountId);
            var character = existing[0];
            if (character.Id != identity.CharacterId
                || character.AccountId != identity.AccountId || character.ClassId != identity.ClassMask
                || character.Slot != 0 || character.Name != identity.CharacterName)
                throw new InvalidDataException("Retained recovery character metadata differs; nothing was recreated: " + identity.CharacterId);
            Preparation.Add(new { identity.Account, identity.AccountId, Character = character.Id,
                character.Name, character.ClassId, ReadOnlyIdentityLoad = true });
            result.Add(new(character, identity.Account, identity.Password));
        }
        return result;
    }

    internal sealed record OwnerObservation(long OwnerEpoch, long AssetVersion, bool OwnerPresent, long LeaseUntilUtcMs);

    internal OwnerObservation ReadOwner(Character character)
    {
        using var db = BusinessDatabase.Open(Target, readOnly: true);
        using var command = db.CreateCommand();
        command.CommandText = """
            SELECT coalesce(s.owner_epoch,0),coalesce(s.asset_version,0),s.owner_token IS NOT NULL,
                   coalesce(s.owner_lease_until_utc_ms,0)
            FROM characters c LEFT JOIN character_asset_state s ON s.character_id=c.id
            WHERE c.id=@id AND c.account_id=@account;
            """;
        command.Parameters.AddWithValue("@id", character.Id);
        command.Parameters.AddWithValue("@account", character.AccountId);
        using var reader = command.ExecuteReader();
        if (!reader.Read()) throw new InvalidDataException("Retained recovery character is missing: " + character.Id);
        return new(reader.GetInt64(0), reader.GetInt64(1), reader.GetBoolean(2), reader.GetInt64(3));
    }

    internal async Task<IReadOnlyList<Member>> PrepareAsync(ClientResourceCatalog resources, ClientItemCatalog items,
        ClientSkillCatalog skills, ClientMainWeaponCatalog weapons, ClientStrengtheningAttributeCatalog strengthening,
        Func<Character, Task> waitReleased, bool prepareBothBranches = false, ushort minimumExpertLevel = 60)
    {
        if (readExistingOnly) throw new InvalidOperationException("Recovery identity loading cannot prepare or mutate character data.");
        if (minimumExpertLevel is < 1 or > 60)
            throw new InvalidDataException("Retained preparation requires an explicit minimum expert level1..60; higher existing progress is preserved.");
        if (professions.Any(profession => !skills.Classes.Any(current => current.ClassMask == profession.Mask)))
            throw new InvalidDataException("Persistent profession preparation requires every mask to exist in the current canonical catalog.");
        var characters = new CharacterStore(Target);
        var accounts = new LocalAccountStore(Target);
        var inventory = new InventoryStore(Target, items.GetItem);
        var grantCatalog = new ClientGmItemGrantCatalog(items, resources);
        var grants = new GmItemGrantStore(Target, inventory, grantCatalog.Resolve);
        var result = new List<Member>();
        foreach (var profession in professions)
        {
            var identity = journal.Members.SingleOrDefault(m => m.Profession == profession.Key);
            if (identity is null)
            {
                // Unknown existing accounts/names are never adopted or reset.
                var account = Available("combat" + profession.Key + "r" + minimumExpertLevel, AccountExists);
                var name = Available(profession.Name, characters.NameExists);
                identity = new() { Profession = profession.Key, ClassMask = profession.Mask, Account = account,
                    Password = Convert.ToHexString(RandomNumberGenerator.GetBytes(24)), CharacterName = name };
                journal.Members.Add(identity);
                SaveJournal(); // Intent and credential survive an unknown registration/create outcome.
            }
            if (identity.AccountId == 0 && !AccountExists(identity.Account))
            {
                var registered = accounts.Register(identity.Account, identity.Password);
                if (registered.Status != AccountRegistrationStatus.Success || registered.ExistingAccount || registered.AccountId is null)
                    throw new InvalidDataException("Persistent combat account registration did not create its intended identity: " + identity.Account);
                identity.AccountId = registered.AccountId.Value;
                SaveJournal();
            }
            var authenticated = accounts.Authenticate(identity.Account, identity.Password);
            if (authenticated.Status != AccountLoginStatus.Success || authenticated.AccountId is not { } accountId
                || identity.AccountId != 0 && identity.AccountId != accountId)
                throw new InvalidDataException("Persistent combat account authentication/ownership differs: " + identity.Account);
            identity.AccountId = accountId;
            SaveJournal();
            var existing = characters.List(accountId);
            if (existing.Count > 1 || existing.Any(c => c.ClassId != profession.Mask || c.Slot != 0 || c.Name != identity.CharacterName))
                throw new InvalidDataException("Persistent combat account contains an unexpected character; no character was replaced: " + identity.Account);
            var character = existing.SingleOrDefault();
            if (character is null)
            {
                if (identity.CharacterId != 0) throw new InvalidDataException("A retained combat character is missing; it was not recreated: " + identity.CharacterId);
                character = characters.Create(accountId, 0, identity.CharacterName, checked((int)profession.Mask), new byte[32]);
            }
            if (identity.CharacterId != 0 && identity.CharacterId != character.Id)
                throw new InvalidDataException("Persistent combat character identity changed; nothing was replaced.");
            identity.CharacterId = character.Id;
            SaveJournal();
            await waitReleased(character); // Real durable Confirmed release, including a prior failed run.
            Offline(character, (db, tx) =>
            {
                var progress = new CharacterProgressStore(Target);
                _ = progress.GetOrCreate(db, tx, character);
                // Container bootstrap only; every consumable refill below uses current stock and an audited grant.
                inventory.EnsureInitial(db, tx, character.Id, "persistent-combat-roster",
                    [new(0, 30), new(1, 32, InventoryContainerKind.Equipment)], [], []);
                var profile = progress.GetOrCreate(db, tx, character);
                if (profile.Level < 85)
                    profile = new CharacterExperienceStore(new(resources), strengthening).SetLevelInTransaction(db, tx, character.Id, 85);
                var state = new ClientWeaponExpertCatalog(resources).Initialize(profile.Level, profession.Mask, profile.WeaponExpert);
                for (short side = prepareBothBranches ? (short)0 : (short)1; side <= 1; side++)
                {
                    var expert = state.Weapons[profession.Mask][side];
                    if (expert.Level < minimumExpertLevel)
                        state = state.Replace(profession.Mask, side, expert with { Level = minimumExpertLevel });
                }
                // Experience provisioning is separate from activating a branch.
                // Keep failed capability diagnostics; the real native selection
                // still runs the production gate and cannot use this report to pass it.
                for (short side = prepareBothBranches ? (short)0 : (short)1; side <= 1; side++)
                {
                    try
                    {
                        new ClientWeaponExpertEffectCatalog(resources).RequireLearnable(profile with
                            { WeaponExpert = state with { SelectedBranch = side } });
                        Preparation.Add(new { Character = character.Id, ExpertBranch = side, SourceQualified = true });
                    }
                    catch (InvalidDataException error)
                    {
                        Preparation.Add(new { Character = character.Id, ExpertBranch = side, SourceQualified = false,
                            Diagnostic = error.Message, Activated = false });
                    }
                }
                // Keep the retained selection/CD. The native client still sends
                // the ordinary branch selection after admission.
                if (state != profile.WeaponExpert)
                    CharacterProfilePersistence.Patch(db, tx, character.Id,
                        new Dictionary<string, object?> { [nameof(CharacterInitialProfile.WeaponExpert)] = state });
            });

            var snapshot = inventory.Get(accountId, character.Id);
            var equipped = snapshot.Containers.Where(c => c.Kind == InventoryContainerKind.Equipment && c.GroupId == 0)
                .Select(c => c.Id).ToHashSet();
            var currentWeapon = snapshot.Items.SingleOrDefault(i => equipped.Contains(i.ContainerId) && i.Slot == 5);
            if (currentWeapon is not null)
            {
                if (weapons.GetDefinition(currentWeapon.TemplateId)?.WeaponClassMask != profession.Mask)
                    throw new InvalidDataException("Retained main weapon belongs to another profession; it was not replaced: " + character.Id);
                _ = strengthening.GetDefinition(currentWeapon.TemplateId);
            }
            else
            {
                var weapon = resources.GetAll("C_Item.ini").Where(r => r.ClientId is > 0 && r.Fields.Length == 69 && r.Fields[9] == "9")
                    .Select(r => (Row: r, Item: items.GetItem(r.ClientId!.Value)))
                    .Where(pair => pair.Item is { RequiredLevel: <= 1, EquipmentSlot: 5, EquipmentGroup: 0 }
                        && weapons.GetDefinition(pair.Item.Id)?.WeaponClassMask == profession.Mask)
                    .OrderBy(pair => pair.Item!.Id).First(pair =>
                    {
                        try { _ = strengthening.GetDefinition(pair.Item!.Id); _ = grantCatalog.Resolve("C_Item.ini", pair.Row.ClientKey, pair.Item.Id); return true; }
                        catch (InvalidDataException) { return false; }
                    });
                if (!snapshot.Items.Any(i => i.TemplateId == weapon.Item!.Id)) Grant(weapon.Row.ClientKey, weapon.Item!.Id, 1);
                Offline(character, (db, tx) => inventory.EquipOwnedTemplates(db, tx, accountId, character.Id, [weapon.Item!.Id]));
                var after = inventory.Get(accountId, character.Id);
                if (!after.Items.Any(i => equipped.Contains(i.ContainerId) && i.Slot == 5 && i.TemplateId == weapon.Item!.Id))
                    throw new InvalidDataException("Persistent main weapon was not equipped by the public inventory path.");
            }
            foreach (var cost in skills.Definitions.Where(s => s.ClassMask == profession.Mask)
                .Select(s => uint.TryParse(s.Source!.RawFields[35], out var id) ? id : 0).Where(id => id != 0).Distinct())
            {
                snapshot = inventory.Get(accountId, character.Id);
                var bags = snapshot.Containers.Where(c => c.Kind == InventoryContainerKind.Bag).Select(c => c.Id).ToHashSet();
                var count = snapshot.Items.Where(i => i.TemplateId == cost && bags.Contains(i.ContainerId)
                    && (i.ExpiresUtcSeconds == 0 || i.ExpiresUtcSeconds > DateTimeOffset.UtcNow.ToUnixTimeSeconds())).Sum(i => i.Quantity);
                if (count < 200)
                {
                    var row = resources.GetAll("C_Item.ini").Single(r => r.ClientId == cost);
                    Grant(row.ClientKey, cost, 200 - count);
                }
            }
            var location = new CharacterLocationStore(Target).Get(accountId, character.Id);
            var scene = resources.GetSceneForMap(3)!;
            if (location is null)
                Offline(character, (db, tx) =>
                {
                    var entry = new ClientSceneEntryCatalog(resources).Resolve(3, scene);
                    if (!CharacterLocationStore.Save(db, tx, character.Id,
                        new(3, scene, 0, entry.Position, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds())))
                        throw new InvalidDataException("Persistent combat initial entry was refused.");
                });
            else if (location.MapClientId != 3 || location.SceneKey != scene || location.InstanceId != 0)
                throw new InvalidDataException("Retained combat location differs from the party map; its progress was not overwritten: " + character.Id);
            Offline(character, (db, tx) =>
            {
                var profile = new CharacterProgressStore(Target).GetOrCreate(db, tx, character);
                Preparation.Add(new { identity.Account, identity.AccountId, Character = character.Id, character.Name,
                    character.ClassId, profile.Level, PreparedBranch = 1, ActualSelectedBranch = profile.WeaponExpert.SelectedBranch,
                    ExpertLevel = profile.WeaponExpert.Weapons[profession.Mask][1].Level,
                    LeftExpertLevel = profile.WeaponExpert.Weapons[profession.Mask][0].Level,
                    Preserved = true });
            });
            result.Add(new(character, identity.Account, identity.Password));

            void Grant(string key, uint item, int quantity)
            {
                // Public grant owns its transaction and PG's owner guard; do not hold
                // another connection/transaction across this call or bypass that guard.
                Offline(character, (_, _) => { });
                var request = new GmItemGrantRequest(Guid.NewGuid().ToString("D"), character.Id, "C_Item.ini", key,
                    item, quantity, "Persistent native combat preparation: " + profession.Key);
                var committed = grants.Grant(accountId, request);
                Preparation.Add(new { Character = character.Id, Item = item, Quantity = quantity, committed.Result.RequestId });
            }
        }
        return result;
    }

    internal InventorySnapshot PrepareEquipment(Character character, IReadOnlyList<uint> templateIds,
        ClientResourceCatalog resources, ClientItemCatalog items, ClientStrengtheningAttributeCatalog strengthening)
    {
        if (readExistingOnly) throw new InvalidOperationException("Read-only roster loading cannot prepare equipment.");
        var inventory = new InventoryStore(Target, items.GetItem);
        var grants = new GmItemGrantStore(Target, inventory, new ClientGmItemGrantCatalog(items, resources).Resolve);
        foreach (var template in templateIds.Distinct())
        {
            Offline(character, (_, _) => { });
            if (inventory.Get(character.AccountId, character.Id).Items.Any(i => i.TemplateId == template)) continue;
            var row = resources.GetByClientId("C_Item.ini", template).Single();
            var result = grants.Grant(character.AccountId, new(Guid.NewGuid().ToString("D"), character.Id,
                "C_Item.ini", row.ClientKey, template, 1, "Persistent ten-profession Boss equipment preparation"));
            Preparation.Add(new { Character = character.Id, Item = template, Quantity = 1, result.Result.RequestId });
        }
        InventorySnapshot? equipped = null;
        Offline(character, (db, tx) =>
        {
            equipped = inventory.EquipOwnedTemplates(db, tx, character.AccountId, character.Id, templateIds);
            var profile = strengthening.InitializeAdventureRoad(new CharacterProgressStore(Target).GetOrCreate(db, tx, character));
            var rebuilt = strengthening.Rebuild(profile, equipped).Profile;
            var frame = rebuilt.AttributeBuildPlan!.CreateFactory(checked((uint)character.Id)).ReadSnapshot(DateTimeOffset.UtcNow);
            if (!frame.CanCalculateCombat)
                throw new InvalidDataException("Persistent equipment full attribute projection rejected: "
                    + string.Join(';', frame.Diagnostics.Select(d => d.Reason)));
            var containers = equipped.Containers.Where(c => c.Kind == InventoryContainerKind.Equipment && c.GroupId == 0).Select(c => c.Id).ToHashSet();
            if (templateIds.Any(id => !equipped.Items.Any(i => i.TemplateId == id && containers.Contains(i.ContainerId))))
                throw new InvalidDataException("Persistent equipment public path did not equip every requested actual template.");
        });
        return equipped!;
    }

    internal EidolonSnapshot PrepareEidolon(Character character, uint keyItem, uint partner, ushort level,
        ClientResourceCatalog resources, ClientItemCatalog items, ClientEidolonCatalog catalog)
    {
        if (readExistingOnly) throw new InvalidOperationException("Read-only roster loading cannot prepare Eidolons.");
        var inventory = new InventoryStore(Target, items.GetItem);
        var store = new EidolonStore(Target, inventory, catalog.GetEidolon, catalog.GetKey, catalog.GetWash);
        Offline(character, (_, _) => { });
        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var state = store.Get(character.AccountId, character.Id, now);
        if (!state.Owned.Any(e => e.PartnerClientId == partner))
        {
            var snapshot = inventory.Get(character.AccountId, character.Id);
            var bags = snapshot.Containers.Where(c => c.Kind == InventoryContainerKind.Bag).Select(c => c.Id).ToHashSet();
            if (!snapshot.Items.Any(i => i.TemplateId == keyItem && bags.Contains(i.ContainerId)))
            {
                var row = resources.GetByClientId("C_Item.ini", keyItem).Single();
                var grant = new GmItemGrantStore(Target, inventory, new ClientGmItemGrantCatalog(items, resources).Resolve)
                    .Grant(character.AccountId, new(Guid.NewGuid().ToString("D"), character.Id, "C_Item.ini", row.ClientKey,
                        keyItem, 1, "Persistent ten-profession Eidolon key preparation"));
                Preparation.Add(new { Character = character.Id, Item = keyItem, Quantity = 1, grant.Result.RequestId });
            }
            var key = inventory.Get(character.AccountId, character.Id).Items.First(i => i.TemplateId == keyItem && bags.Contains(i.ContainerId));
            _ = store.Acquire(character.AccountId, character.Id, new(key.ContainerId, key.Slot), keyItem, now);
        }
        // Explicit development progression setup, not a natural-growth claim.
        // Preserve any already higher level and the actual account ownership.
        Offline(character, (db, tx) =>
        {
            using var command = db.CreateCommand(); command.Transaction = tx;
            command.CommandText = "UPDATE account_eidolons SET level=GREATEST(level,@level) WHERE account_id=@account AND partner_client_id=@partner;";
            command.Parameters.AddWithValue("@level", level); command.Parameters.AddWithValue("@account", character.AccountId);
            command.Parameters.AddWithValue("@partner", partner);
            if (command.ExecuteNonQuery() != 1) throw new InvalidDataException("Persistent owned Eidolon progression target changed.");
        });
        Offline(character, (_, _) => { });
        state = store.SetTeam(character.AccountId, character.Id, 0, partner, now);
        if (!state.Team.Any(s => s.Slot == 0 && s.PartnerClientId == partner))
            throw new InvalidDataException("Persistent Eidolon public formation did not install its owned partner.");
        return state;
    }

    // Explicit retained-account development setup for the growth acceptance
    // matrix. It never creates a partner, lowers progress, or clears an owner.
    internal void AdvanceOwnedEidolonGrowth(Character character, uint partner, ushort level, byte star)
    {
        if (readExistingOnly) throw new InvalidOperationException("Read-only roster loading cannot advance Eidolon growth.");
        if (level is < 1 or > 100 || star is < 1 or > 4 || partner == 0
            || !journal.Members.Any(m => m.AccountId == character.AccountId && m.CharacterId == character.Id))
            throw new InvalidDataException("Growth setup requires an existing retained identity and supported growth range.");
        Offline(character, (db, tx) =>
        {
            using var command = db.CreateCommand(); command.Transaction = tx;
            command.CommandText = """
                SELECT level,star FROM account_eidolons
                WHERE account_id=@account AND partner_client_id=@partner FOR UPDATE;
                """;
            command.Parameters.AddWithValue("@account", character.AccountId);
            command.Parameters.AddWithValue("@partner", partner);
            using (var reader = command.ExecuteReader())
            {
                if (!reader.Read()) throw new InvalidDataException("Growth setup cannot create a missing owned Eidolon.");
                if (level < reader.GetInt32(0) || star < reader.GetInt32(1))
                    throw new InvalidDataException("Growth setup cannot lower retained level or star progress.");
            }
            command.CommandText = """
                UPDATE account_eidolons SET level=@level,star=@star
                WHERE account_id=@account AND partner_client_id=@partner
                  AND NOT EXISTS(SELECT 1 FROM eidolon_active_leases WHERE account_id=@account)
                  AND NOT EXISTS(SELECT 1 FROM eidolon_pending_washes WHERE account_id=@account);
                """;
            command.Parameters.AddWithValue("@level", level);
            command.Parameters.AddWithValue("@star", star);
            if (command.ExecuteNonQuery() != 1)
                throw new InvalidDataException("Growth setup found a live/pending Eidolon claim or a changed owned source.");
        });
    }

    internal void UpdateRetained(Character character, Action<BusinessConnection, BusinessTransaction> action)
    {
        if (readExistingOnly || !journal.Members.Any(member => member.AccountId == character.AccountId && member.CharacterId == character.Id))
            throw new InvalidDataException("Persistent updates require an explicitly writable retained identity.");
        Offline(character, action);
    }

    private void Offline(Character character, Action<BusinessConnection, BusinessTransaction> action)
    {
        using var db = BusinessDatabase.OpenForCharacter(Target, character.Id);
        using var tx = db.BeginTransaction();
        BusinessDatabase.RequireOwner(db, tx, character.AccountId, character.Id);
        using var command = db.CreateCommand(); command.Transaction = tx;
        command.CommandText = "SELECT owner_token,owner_epoch FROM character_asset_state WHERE character_id=@id FOR UPDATE;";
        command.Parameters.AddWithValue("@id", character.Id);
        long epoch = 0;
        using (var reader = command.ExecuteReader())
            if (reader.Read())
            {
                if (!reader.IsDBNull(0))
                    throw new InvalidDataException("Persistent combat preparation requires the real offline owner release: " + character.Id);
                epoch = reader.GetInt64(1);
            }
        if (epoch > 0)
        {
            // Recheck the exact current epoch under its row lock. Owner NULL
            // alone is earlier than Game's real terminal receipt observation.
            command.CommandText = """
                SELECT EXISTS(SELECT 1 FROM archive_business_operations
                WHERE operation_kind='cold/ReleaseOwner' AND confirmed_utc_ms IS NOT NULL
                  AND result_json->>'status'='Confirmed'
                  AND request_json->>'accountId'=@account
                  AND request_json->>'characterId'=@character
                  AND (request_json->'arguments'->'owner'->>'ownerEpoch')::bigint=@epoch);
                """;
            command.Parameters.AddWithValue("@account", character.AccountId.ToString(CultureInfo.InvariantCulture));
            command.Parameters.AddWithValue("@character", character.Id.ToString(CultureInfo.InvariantCulture));
            command.Parameters.AddWithValue("@epoch", epoch);
            if (!Convert.ToBoolean(command.ExecuteScalar()))
                throw new InvalidDataException("Persistent combat's current owner epoch has no actual Confirmed release: " + character.Id);
        }
        action(db, tx);
        tx.Commit();
    }

    private bool AccountExists(string account)
    {
        using var db = BusinessDatabase.Open(Target, readOnly: true);
        using var command = db.CreateCommand();
        command.CommandText = "SELECT EXISTS(SELECT 1 FROM accounts WHERE login=@legacy UNION ALL SELECT 1 FROM local_account_credentials WHERE login_name=@name);";
        command.Parameters.AddWithValue("@legacy", LocalAccountStore.LegacyLogin(account));
        command.Parameters.AddWithValue("@name", account);
        return Convert.ToBoolean(command.ExecuteScalar());
    }

    private static string Available(string basis, Func<string, bool> exists)
    {
        for (var suffix = 0; suffix < 1000; suffix++)
        {
            var candidate = basis + (suffix == 0 ? "" : suffix.ToString(CultureInfo.InvariantCulture));
            if (!exists(candidate)) return candidate;
        }
        throw new InvalidDataException("No free persistent combat identity was found; existing identities were not modified.");
    }

    private void SaveJournal()
    {
        var pending = Path + ".pending";
        File.WriteAllText(pending, JsonSerializer.Serialize(journal, json));
        File.Move(pending, Path, overwrite: true);
    }

    public async ValueTask DisposeAsync()
    {
        try { await settings.DisposeAsync(); }
        finally { journalLock.Dispose(); }
    }
}
