#if HXSY_SQLITE_COMPATIBILITY
using Microsoft.Data.Sqlite;
#endif
using Impact.Server.Persistence.Postgres;
using Npgsql;

namespace Impact.Server.Persistence;

internal static class BusinessDatabase
{
    internal const int SchemaVersion = 25;
    internal static BusinessConnection OpenForCharacter(BusinessDatabaseTarget path, long characterId, bool readOnly = false,
        PostgresWorkClass? workClass = null) => Open(path, readOnly, characterId, workClass);

    internal static void RequireNoMemoryIO()
    {
        if (CharacterAssetCoordinator.MemoryOperation || Impact.Server.Domain.SceneMemoryProfileCommit.IsActive)
            throw new InvalidOperationException("A character asset memory proposal cannot perform business database I/O.");
    }

    internal static BusinessConnection Open(BusinessDatabaseTarget path, bool readOnly = false, long? characterId = null,
        PostgresWorkClass? workClass = null)
    {
        RequireNoMemoryIO();
        if (path.IsArchive)
            throw new InvalidOperationException("Game business SQL is forbidden: use the typed Archive business or fixed-batch entrance.");
        if (BusinessDatabaseAccessPolicy.GameArchiveOnly && path.IsPostgres)
            throw new InvalidOperationException("The Game host cannot open a PostgreSQL connection or fall back from Archive.");
        if (Impact.Server.Persistence.Archive.ArchiveBusinessUnitOfWork.Borrow(path, readOnly) is { } borrowed)
            return borrowed;
        if (path.IsPostgres)
        {
            var budget = new CancellationTokenSource(TimeSpan.FromSeconds(path.Pool!.Options.OperationTimeoutSeconds));
            PostgresConnectionPool.Lease? lease = null;
            IDisposable? assetAdmission = null;
            IDisposable? characterScope = null;
            try
            {
                var attempt = CharacterPersistenceWorkPool.CurrentAttempt;
                if (attempt is { EnforceCharacterAffinity: true } && characterId is { } scheduledCharacter && scheduledCharacter != attempt.CharacterId)
                    throw new InvalidOperationException("Scheduled persistence must keep its character owner.");
                if (attempt is not null && Environment.TickCount64 >= attempt.DeadlineTick)
                    throw new TimeoutException($"Character {attempt.CharacterId} persistence queue deadline expired.");
                // Role ordering / dirty-state drain must not occupy a PG lease
                // or global legacy slot while this character waits for its save.
                if (!readOnly && characterId is { } id)
                    characterScope = path.Assets?.EnterTransaction(id, budget.Token);
                var lane = workClass ?? attempt?.WorkClass ?? path.Assets?.WorkClass ?? PostgresWorkClass.Foreground;
                // Lane budgets live in the common pool, including background HP
                // and renewals that are not counted by legacy foreground admission.
                if (lane == PostgresWorkClass.Foreground) assetAdmission = path.Assets?.EnterConnection(budget.Token);
                lease = attempt is null
                    ? path.Pool.RentAsync(budget.Token, lane).GetAwaiter().GetResult()
                    : path.Pool.TryRentAsync(budget.Token, lane).GetAwaiter().GetResult()
                        ?? throw new CharacterPersistenceBusyException($"PG {lane} capacity is busy for character {attempt.CharacterId}.");
                var configuredLockTimeout = path.Pool.Options.LockTimeoutMilliseconds;
                var scheduledLockTimeout = attempt is null ? (int?)null
                    : configuredLockTimeout > 0 ? Math.Min(100, configuredLockTimeout) : 100;
                var connection = new BusinessConnection(lease.Connection, path, true, lease, budget, readOnly, assetAdmission,
                    characterScope, characterScope is null ? null : characterId, scheduledLockTimeout, attempt?.CharacterId);
                return connection;
            }
            catch (Exception error)
            {
                try { lease?.Dispose(); }
                finally { budget.Dispose(); assetAdmission?.Dispose(); characterScope?.Dispose(); }
                if (error is NpgsqlException or TimeoutException or OperationCanceledException)
                    throw new PostgresDatabaseException(PostgresDatabaseException.Classify(error, false), error)
                    { BeforeOperation = CharacterPersistenceWorkPool.CurrentAttempt is { AtomicDatabaseUnit: true } };
                throw;
            }
        }
#if HXSY_SQLITE_COMPATIBILITY
        Directory.CreateDirectory(Path.GetDirectoryName(path.SqlitePath!)!);
        var sqlite = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = path.SqlitePath!,
            ForeignKeys = true,
            DefaultTimeout = 10,
            Mode = readOnly ? SqliteOpenMode.ReadOnly : SqliteOpenMode.ReadWriteCreate
        }.ToString());
        sqlite.Open();
        return new(sqlite, path, true, readOnly: readOnly);
#else
        throw new InvalidOperationException("A PostgreSQL business target is required.");
#endif
    }

    internal static void Initialize(BusinessDatabaseTarget path)
    {
        if (path.IsArchive) return; // negotiated Archive readiness is checked before constructing Game stores
        if (path.IsPostgres)
        {
            PostgresRuntimeSchema.RequireReady(path);
            PostgresHealthCheckpointSchema.RequireReady(path);
            PostgresCostumeSchema.RequireReady(path);
            PostgresItemLifetimeSchema.RequireReady(path);
            return;
        }
#if HXSY_SQLITE_COMPATIBILITY
        using var connection = Open(path);
        using var journal = connection.CreateCommand();
        journal.CommandText = "PRAGMA journal_mode=WAL;";
        journal.ExecuteScalar();
        using var transaction = connection.BeginTransaction();
        using var version = connection.CreateCommand();
        version.Transaction = transaction;
        version.CommandText = "PRAGMA user_version;";
        var current = (long)version.ExecuteScalar()!;
        if (current > SchemaVersion) throw new InvalidDataException("Business database schema is newer than this server.");
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        if (current < 1)
        {
            command.CommandText = """
                CREATE TABLE accounts (
                    id INTEGER PRIMARY KEY,
                    login TEXT NOT NULL UNIQUE,
                    created_utc TEXT NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ', 'now'))
                );
                CREATE TABLE characters (
                    id INTEGER PRIMARY KEY,
                    account_id INTEGER NOT NULL REFERENCES accounts(id),
                    slot INTEGER NOT NULL CHECK(slot >= 0 AND slot < 8),
                    name TEXT NOT NULL UNIQUE CHECK(length(name) BETWEEN 1 AND 16),
                    class_id INTEGER NOT NULL CHECK(class_id >= 0),
                    appearance BLOB NOT NULL,
                    UNIQUE(account_id, slot)
                );
                """;
            command.ExecuteNonQuery();
        }
        if (current < 2)
        {
            command.CommandText = """
                CREATE TABLE character_progress (
                    character_id INTEGER PRIMARY KEY REFERENCES characters(id),
                    profile_json TEXT NOT NULL CHECK(json_valid(profile_json))
                );
                CREATE TABLE inventory_containers (
                    character_id INTEGER NOT NULL REFERENCES characters(id),
                    container_id INTEGER NOT NULL CHECK(container_id BETWEEN 0 AND 65535),
                    capacity INTEGER NOT NULL CHECK(capacity BETWEEN 1 AND 65535),
                    kind INTEGER NOT NULL CHECK(kind IN (0,1,2,4,5)),
                    group_id INTEGER NOT NULL CHECK(group_id BETWEEN 0 AND 65535),
                    PRIMARY KEY(character_id,container_id),
                    UNIQUE(character_id,kind,group_id)
                );
                CREATE TABLE inventory_items (
                    instance_id INTEGER PRIMARY KEY AUTOINCREMENT,
                    character_id INTEGER NOT NULL,
                    container_id INTEGER NOT NULL,
                    slot INTEGER NOT NULL CHECK(slot BETWEEN 0 AND 65535),
                    template_id INTEGER NOT NULL CHECK(template_id BETWEEN 1 AND 4294967295),
                    quantity INTEGER NOT NULL CHECK(quantity BETWEEN 1 AND 65535),
                    durability INTEGER NOT NULL CHECK(durability BETWEEN 0 AND 65535),
                    bind_flags INTEGER NOT NULL CHECK(bind_flags BETWEEN 0 AND 255),
                    field58 INTEGER NOT NULL CHECK(field58 BETWEEN 0 AND 65535),
                    FOREIGN KEY(character_id,container_id) REFERENCES inventory_containers(character_id,container_id),
                    UNIQUE(character_id,container_id,slot)
                );
                CREATE TABLE inventory_initialization (
                    character_id INTEGER PRIMARY KEY REFERENCES characters(id),
                    profile_key TEXT NOT NULL,
                    initialized_utc TEXT NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ', 'now'))
                );
                PRAGMA user_version=2;
                """;
            command.ExecuteNonQuery();
        }
        if (current < 3)
        {
            command.CommandText = """
                CREATE TABLE item_mall_wallets (
                    account_id INTEGER PRIMARY KEY REFERENCES accounts(id),
                    primary_balance INTEGER NOT NULL CHECK(primary_balance BETWEEN 0 AND 2147483647),
                    secondary_balance INTEGER NOT NULL DEFAULT 0 CHECK(secondary_balance BETWEEN 0 AND 2147483647)
                );
                CREATE TABLE item_mall_orders (
                    id INTEGER PRIMARY KEY AUTOINCREMENT CHECK(id BETWEEN 1 AND 4294967295),
                    account_id INTEGER NOT NULL REFERENCES accounts(id),
                    catalog_version INTEGER NOT NULL,
                    category INTEGER NOT NULL,
                    position INTEGER NOT NULL,
                    template_id INTEGER NOT NULL CHECK(template_id BETWEEN 1 AND 4294967295),
                    quantity INTEGER NOT NULL CHECK(quantity BETWEEN 1 AND 65535),
                    total_price INTEGER NOT NULL CHECK(total_price BETWEEN 1 AND 2147483647),
                    claimed_character_id INTEGER REFERENCES characters(id),
                    created_utc TEXT NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ', 'now')),
                    claimed_utc TEXT
                );
                CREATE INDEX item_mall_pending ON item_mall_orders(account_id,id) WHERE claimed_character_id IS NULL;
                PRAGMA user_version=3;
                """;
            command.ExecuteNonQuery();
        }
        if (current < 4)
        {
            command.CommandText = """
                CREATE TABLE character_quests (
                    character_id INTEGER NOT NULL REFERENCES characters(id),
                    mission_id INTEGER NOT NULL CHECK(mission_id BETWEEN 1 AND 4294967295),
                    status INTEGER NOT NULL CHECK(status IN (1,3,4)),
                    revision INTEGER NOT NULL CHECK(revision > 0),
                    PRIMARY KEY(character_id,mission_id)
                );
                PRAGMA user_version=4;
                """;
            command.ExecuteNonQuery();
        }
        if (current < 5)
        {
            command.CommandText = """
                CREATE TABLE character_item_cooldowns (
                    character_id INTEGER NOT NULL REFERENCES characters(id),
                    cooldown_group INTEGER NOT NULL CHECK(cooldown_group BETWEEN 1 AND 4294967295),
                    ready_utc_ms INTEGER NOT NULL CHECK(ready_utc_ms >= 0),
                    PRIMARY KEY(character_id,cooldown_group)
                );
                CREATE TABLE character_item_recoveries (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    character_id INTEGER NOT NULL REFERENCES characters(id),
                    source_template_id INTEGER NOT NULL CHECK(source_template_id BETWEEN 1 AND 4294967295),
                    effect_id INTEGER NOT NULL CHECK(effect_id BETWEEN 1 AND 4294967295),
                    hp_per_tick INTEGER NOT NULL CHECK(hp_per_tick BETWEEN 1 AND 4294967295),
                    remaining_ticks INTEGER NOT NULL CHECK(remaining_ticks BETWEEN 1 AND 3600),
                    tick_interval_ms INTEGER NOT NULL CHECK(tick_interval_ms BETWEEN 1 AND 60000),
                    next_tick_utc_ms INTEGER NOT NULL CHECK(next_tick_utc_ms >= 0),
                    UNIQUE(character_id,effect_id)
                );
                CREATE INDEX character_item_recoveries_due ON character_item_recoveries(character_id,next_tick_utc_ms);
                PRAGMA user_version=5;
                """;
            command.ExecuteNonQuery();
        }
        if (current < 6)
        {
            command.CommandText = """
                CREATE TABLE local_account_credentials (
                    account_id INTEGER PRIMARY KEY REFERENCES accounts(id),
                    login_name TEXT NOT NULL COLLATE BINARY UNIQUE,
                    password_hash BLOB NOT NULL CHECK(length(password_hash) = 32),
                    password_salt BLOB NOT NULL CHECK(length(password_salt) = 16),
                    password_iterations INTEGER NOT NULL CHECK(password_iterations > 0),
                    password_scheme TEXT NOT NULL,
                    created_utc TEXT NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ', 'now'))
                );
                PRAGMA user_version=6;
                """;
            command.ExecuteNonQuery();
        }
        if (current < 7)
        {
            command.CommandText = """
                CREATE TABLE account_eidolons (
                    account_id INTEGER NOT NULL REFERENCES accounts(id),
                    partner_client_id INTEGER NOT NULL CHECK(partner_client_id BETWEEN 1 AND 4294967295),
                    level INTEGER NOT NULL CHECK(level BETWEEN 1 AND 65535),
                    star INTEGER NOT NULL CHECK(star BETWEEN 1 AND 4),
                    source_key_id INTEGER NOT NULL CHECK(source_key_id BETWEEN 0 AND 4294967295),
                    experience INTEGER NOT NULL DEFAULT 0 CHECK(experience BETWEEN 0 AND 4294967295),
                    growth_version INTEGER NOT NULL DEFAULT 0 CHECK(growth_version>=0),
                    acquired_utc TEXT NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ','now')),
                    PRIMARY KEY(account_id,partner_client_id)
                );
                CREATE TABLE eidolon_guardians (
                    account_id INTEGER NOT NULL,
                    partner_client_id INTEGER NOT NULL,
                    star INTEGER NOT NULL CHECK(star BETWEEN 1 AND 4),
                    ability_client_id INTEGER NOT NULL CHECK(ability_client_id BETWEEN 1 AND 4294967295),
                    PRIMARY KEY(account_id,partner_client_id,star),
                    FOREIGN KEY(account_id,partner_client_id) REFERENCES account_eidolons(account_id,partner_client_id)
                );
                CREATE TABLE character_eidolon_team (
                    account_id INTEGER NOT NULL,
                    character_id INTEGER NOT NULL REFERENCES characters(id),
                    slot INTEGER NOT NULL CHECK(slot BETWEEN 0 AND 3),
                    partner_client_id INTEGER NOT NULL,
                    PRIMARY KEY(character_id,slot),
                    UNIQUE(character_id,partner_client_id),
                    FOREIGN KEY(account_id,partner_client_id) REFERENCES account_eidolons(account_id,partner_client_id)
                );
                CREATE TABLE eidolon_active_leases (
                    account_id INTEGER NOT NULL,
                    partner_client_id INTEGER NOT NULL,
                    character_id INTEGER NOT NULL REFERENCES characters(id),
                    team_slot INTEGER NOT NULL CHECK(team_slot BETWEEN 0 AND 3),
                    session_id TEXT NOT NULL CHECK(length(session_id)=32),
                    expires_utc_ms INTEGER NOT NULL CHECK(expires_utc_ms >= 0),
                    PRIMARY KEY(account_id,partner_client_id),
                    UNIQUE(account_id,character_id),
                    FOREIGN KEY(account_id,partner_client_id) REFERENCES account_eidolons(account_id,partner_client_id)
                );
                CREATE TABLE eidolon_pending_washes (
                    account_id INTEGER NOT NULL,
                    partner_client_id INTEGER NOT NULL,
                    operation_id TEXT NOT NULL UNIQUE CHECK(length(operation_id)=32),
                    star INTEGER NOT NULL CHECK(star BETWEEN 1 AND 4),
                    ability_client_id INTEGER NOT NULL CHECK(ability_client_id BETWEEN 1 AND 4294967295),
                    character_id INTEGER NOT NULL REFERENCES characters(id),
                    session_id TEXT NOT NULL CHECK(length(session_id)=32),
                    expires_utc_ms INTEGER NOT NULL CHECK(expires_utc_ms >= 0),
                    PRIMARY KEY(account_id,partner_client_id),
                    FOREIGN KEY(account_id,partner_client_id) REFERENCES account_eidolons(account_id,partner_client_id)
                );
                PRAGMA user_version=7;
                """;
            command.ExecuteNonQuery();
        }
        if (current < 8)
        {
            command.CommandText = StrengtheningConfiguration.Schema;
            command.ExecuteNonQuery();
        }
        if (current < 9)
        {
            command.CommandText = """
                ALTER TABLE inventory_items ADD COLUMN quality_code INTEGER CHECK(quality_code BETWEEN 0 AND 65535);
                ALTER TABLE inventory_items ADD COLUMN attribute_quality INTEGER CHECK(attribute_quality BETWEEN 0 AND 281474976710655);
                ALTER TABLE inventory_items ADD COLUMN quality_combo0 INTEGER CHECK(quality_combo0 BETWEEN 0 AND 1099511627775);
                ALTER TABLE inventory_items ADD COLUMN quality_combo1 INTEGER CHECK(quality_combo1 BETWEEN 0 AND 1099511627775);
                ALTER TABLE inventory_items ADD COLUMN quality_combo2 INTEGER CHECK(quality_combo2 BETWEEN 0 AND 1099511627775);
                ALTER TABLE inventory_items ADD COLUMN quality_combo3 INTEGER CHECK(quality_combo3 BETWEEN 0 AND 1099511627775);
                PRAGMA user_version=9;
                """;
            command.ExecuteNonQuery();
        }
        if (current < 10)
        {
            command.CommandText = CharacterLocationStore.Schema;
            command.ExecuteNonQuery();
        }
        if (current < 11)
        {
            command.CommandText = HotbarStore.Schema;
            command.ExecuteNonQuery();
        }
        if (current < 12)
        {
            QuestPersistenceSchema.Create(connection, transaction);
            command.CommandText = "PRAGMA user_version=12;";
            command.ExecuteNonQuery();
        }
        if (current < 13)
        {
            command.CommandText = MonsterRewardStore.Schema + "\nPRAGMA user_version=13;";
            command.ExecuteNonQuery();
        }
        if (current < 14)
        {
            CharacterCurrencySchema.Create(connection, transaction);
            command.CommandText = "PRAGMA user_version=14;";
            command.ExecuteNonQuery();
        }
        if (current < 15)
        {
            CharacterCurrencyMigration.Create(connection, transaction);
            command.CommandText = "PRAGMA user_version=15;";
            command.ExecuteNonQuery();
        }
        if (current < 16)
        {
            command.CommandText = GmItemGrantStore.Schema + "\nPRAGMA user_version=16;";
            command.ExecuteNonQuery();
        }
        if (current < 17)
        {
            command.CommandText = QuestSceneEventStore.Schema + "\nPRAGMA user_version=17;";
            command.ExecuteNonQuery();
        }
        if (current < 18)
        {
            command.CommandText = ItemUseStore.SceneEventSchema + "\nPRAGMA user_version=18;";
            command.ExecuteNonQuery();
        }
        if (current < 19)
        {
            command.CommandText = ItemUseStore.SceneBuffSchema + "\nPRAGMA user_version=19;";
            command.ExecuteNonQuery();
        }
        if (current < 20)
        {
            command.CommandText = "ALTER TABLE character_scene_buffs ADD COLUMN stack INTEGER NOT NULL DEFAULT 1; ALTER TABLE character_scene_buffs ADD COLUMN restore_without_once INTEGER NOT NULL DEFAULT 0; PRAGMA user_version=20;";
            command.ExecuteNonQuery();
        }
        if (current < 21)
        {
            ServerRuntimeConfiguration.CreateSchema(connection, transaction);
            command.CommandText = "PRAGMA user_version=21;";
            command.ExecuteNonQuery();
        }
        if (current < 22)
        {
            command.CommandText = SceneTransferStore.Schema + "\nPRAGMA user_version=22;";
            command.ExecuteNonQuery();
        }
        if (current < 23)
        {
            CharacterProfilePersistenceSchema.Migrate(connection, transaction);
            command.CommandText = "PRAGMA user_version=23;";
            command.ExecuteNonQuery();
        }
        if (current < 24)
        {
            CharacterQuestAssetStore.InstallOutboxIdentities(connection, transaction);
            command.CommandText = "PRAGMA user_version=24;";
            command.ExecuteNonQuery();
        }
        if (current < 25)
        {
            CharacterQuestAssetStore.InstallSceneEventSources(connection, transaction);
            command.CommandText = "PRAGMA user_version=25;";
            command.ExecuteNonQuery();
        }
        PostgresMallLimitSchema.InstallCompatibility(connection, transaction, mall: false);
        PostgresHealthCheckpointSchema.Create(connection, transaction);
        PostgresCostumeSchema.Create(connection, transaction);
        PostgresItemLifetimeSchema.Create(connection, transaction);
        PostgresCostumeSchema.HydrateProfileView(connection, transaction);
        transaction.Commit();
#else
        throw new InvalidOperationException("A PostgreSQL business target is required.");
#endif
    }

    internal static void RequireOwner(BusinessConnection connection, BusinessTransaction transaction,
        long accountId, long characterId)
    {
        if (connection.IsPostgres && !transaction.ReadOnly)
        {
            transaction.LockCharacter(characterId);
            if (transaction.CharacterOwners[characterId] != accountId)
                throw new InvalidDataException("Character does not belong to the local account.");
            return;
        }
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = connection.IsPostgres
            ? "SELECT id FROM characters WHERE id=@id AND account_id=@account" + (transaction.ReadOnly ? ";" : " FOR UPDATE;")
            : "SELECT EXISTS(SELECT 1 FROM characters WHERE id=@id AND account_id=@account);";
        command.Parameters.AddWithValue("@id", characterId);
        command.Parameters.AddWithValue("@account", accountId);
        var owner = command.ExecuteScalar();
        if (connection.IsPostgres ? owner is null : (long)owner! != 1)
            throw new InvalidDataException("Character does not belong to the local account.");
    }

    internal static void RequireAccount(BusinessConnection connection, BusinessTransaction transaction, long accountId)
    {
        if (connection.IsPostgres && !transaction.ReadOnly && transaction.AccountLocks.Contains(accountId)) return;
        using var command = connection.CreateCommand(); command.Transaction = transaction;
        command.CommandText = "SELECT id FROM accounts WHERE id=@account" + (connection.IsPostgres && !transaction.ReadOnly ? " FOR UPDATE;" : ";");
        command.Parameters.AddWithValue("@account", accountId);
        if (command.ExecuteScalar() is null) throw new InvalidDataException("Account does not exist.");
        if (connection.IsPostgres && !transaction.ReadOnly) transaction.AccountLocks.Add(accountId);
    }
}
