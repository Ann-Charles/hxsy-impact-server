using System.Text.Json;
using Impact.Server.Domain;

namespace Impact.Server.Persistence;

/// <summary>Draft account-shared eidolons and character teams, using the inventory's business DB transaction.</summary>
public sealed partial class EidolonStore(BusinessDatabaseTarget databasePath, InventoryStore inventory,
    Func<uint, EidolonDefinition?> eidolons, Func<uint, EidolonKeyDefinition?> keys,
    Func<uint, EidolonWashDefinition?> washes, IEidolonGuardianRoller? guardianRoller = null)
{
    // Local prototype policies, not official progression or cooldown values.
    public const long SessionLeaseMilliseconds = 60000;
    public const ushort InitialLevel = 1;
    public const byte InitialStar = 1;

    private EidolonSnapshot GetLocal(long accountId, long characterId, long nowUtcMs)
    {
        if (nowUtcMs < 0) throw Error(EidolonError.InvalidTime);
        using var connection = BusinessDatabase.Open(databasePath, readOnly: true);
        using var transaction = connection.BeginTransaction(deferred: true, readOnly: true);
        BusinessDatabase.RequireAccount(connection, transaction, accountId);
        BusinessDatabase.RequireOwner(connection, transaction, accountId, characterId);
        var result = Read(connection, transaction, accountId, characterId, nowUtcMs);
        transaction.Commit(); return result;
    }

    private EidolonItemResult AcquireLocal(long accountId, long characterId, InventorySlot source,
        uint expectedItemId, long nowUtcMs) => Execute(accountId, characterId, nowUtcMs, (connection, transaction) =>
    {
        var definition = keys(expectedItemId) ?? throw Error(EidolonError.UnsupportedDefinition);
        if (definition.ItemId != expectedItemId || definition.PartnerClientId == 0 ||
            eidolons(definition.PartnerClientId)?.ClientId != definition.PartnerClientId)
            throw Error(EidolonError.UnsupportedDefinition);
        var before = InventoryStore.ReadSnapshot(connection, transaction, characterId);
        var item = RequireItem(before, source, expectedItemId);
        RequireProfile(connection, transaction, characterId, definition.RequiredLevel, definition.ClassMask);
        if (Read(connection, transaction, accountId, characterId, nowUtcMs).Owned
            .Any(value => value.PartnerClientId == definition.PartnerClientId)) throw Error(EidolonError.AlreadyOwned);
        Sql(connection, transaction, """
            INSERT INTO account_eidolons(account_id,partner_client_id,level,star,source_key_id)
            VALUES(@account,@partner,@level,@star,@item);
            """, ("@account", accountId), ("@partner", definition.PartnerClientId),
            ("@level", InitialLevel), ("@star", InitialStar), ("@item", expectedItemId));
        Consume(connection, transaction, item);
        return ItemResult(connection, transaction, accountId, characterId, nowUtcMs, before);
    });

    // partnerClientId=0 clears a slot. Changing the active slot also recalls that summon.
    private EidolonSnapshot SetTeamLocal(long accountId, long characterId, byte slot, uint partnerClientId, long nowUtcMs) =>
        Execute(accountId, characterId, nowUtcMs, (connection, transaction) =>
        {
            if (slot > 3) throw Error(EidolonError.InvalidSlot);
            var state = Read(connection, transaction, accountId, characterId, nowUtcMs);
            if (partnerClientId != 0)
            {
                RequireOwned(state, partnerClientId);
                if (state.Team.Any(value => value.PartnerClientId == partnerClientId && value.Slot != slot))
                    throw Error(EidolonError.DuplicateTeamMember);
            }
            if (state.Team.Any(value => value.Slot == slot && value.PartnerClientId == partnerClientId)) return state;
            Sql(connection, transaction,
                "DELETE FROM eidolon_active_leases WHERE account_id=@a AND character_id=@c AND team_slot=@slot;",
                ("@a", accountId), ("@c", characterId), ("@slot", slot));
            Sql(connection, transaction, "DELETE FROM character_eidolon_team WHERE character_id=@c AND slot=@slot;",
                ("@c", characterId), ("@slot", slot));
            if (partnerClientId != 0)
                Sql(connection, transaction, """
                    INSERT INTO character_eidolon_team(account_id,character_id,slot,partner_client_id) VALUES(@a,@c,@slot,@p);
                    """, ("@a", accountId), ("@c", characterId), ("@slot", slot), ("@p", partnerClientId));
            return Read(connection, transaction, accountId, characterId, nowUtcMs);
        });

    private EidolonSnapshot SummonLocal(long accountId, long characterId, byte slot, Guid sessionId, long nowUtcMs) =>
        Execute(accountId, characterId, nowUtcMs, (connection, transaction) =>
        {
            RequireSession(sessionId);
            var expiry = Expiry(nowUtcMs);
            if (slot > 3) throw Error(EidolonError.InvalidSlot);
            var state = Read(connection, transaction, accountId, characterId, nowUtcMs);
            var member = state.Team.SingleOrDefault(value => value.Slot == slot) ?? throw Error(EidolonError.EmptyTeamSlot);
            RequireOwned(state, member.PartnerClientId);
            // One live summon per character; one live user per account/partner.
            if (state.Active.Any(value => (value.PartnerClientId == member.PartnerClientId || value.CharacterId == characterId) &&
                (value.CharacterId != characterId || value.SessionId != sessionId)) ||
                state.Pending.Any(value => value.PartnerClientId == member.PartnerClientId &&
                    (value.CharacterId != characterId || value.SessionId != sessionId))) throw Error(EidolonError.Busy);
            Sql(connection, transaction,
                "DELETE FROM eidolon_active_leases WHERE account_id=@a AND (expires_utc_ms<=@now OR character_id=@c);",
                ("@a", accountId), ("@now", nowUtcMs), ("@c", characterId));
            Sql(connection, transaction, """
                INSERT INTO eidolon_active_leases(account_id,partner_client_id,character_id,team_slot,session_id,expires_utc_ms)
                VALUES(@a,@p,@c,@slot,@session,@expiry);
                """, ("@a", accountId), ("@p", member.PartnerClientId), ("@c", characterId),
                ("@slot", slot), ("@session", Token(sessionId)), ("@expiry", expiry));
            return Read(connection, transaction, accountId, characterId, nowUtcMs);
        });

    private EidolonSnapshot RecallLocal(long accountId, long characterId, Guid sessionId, long nowUtcMs) =>
        Execute(accountId, characterId, nowUtcMs, (connection, transaction) =>
        {
            RequireSession(sessionId);
            Sql(connection, transaction,
                "DELETE FROM eidolon_active_leases WHERE account_id=@a AND character_id=@c AND session_id=@session;",
                ("@a", accountId), ("@c", characterId), ("@session", Token(sessionId)));
            return Read(connection, transaction, accountId, characterId, nowUtcMs);
        });

    private void RenewSessionLocal(long accountId, long characterId, Guid sessionId, long nowUtcMs) =>
        Execute(accountId, characterId, nowUtcMs, (connection, transaction) =>
        {
            RequireSession(sessionId);
            foreach (var table in new[] { "eidolon_active_leases", "eidolon_pending_washes" })
                Sql(connection, transaction,
                    $"UPDATE {table} SET expires_utc_ms=@expiry WHERE account_id=@a AND character_id=@c AND session_id=@session AND expires_utc_ms>@now;",
                    ("@expiry", Expiry(nowUtcMs)), ("@a", accountId), ("@c", characterId),
                    ("@session", Token(sessionId)), ("@now", nowUtcMs));
            return 0;
        });

    private EidolonItemResult BeginWashLocal(long accountId, long characterId, uint partnerClientId,
        InventorySlot source, uint expectedItemId, Guid sessionId, long nowUtcMs) =>
        BeginWashCore(accountId, characterId, partnerClientId, source, expectedItemId, sessionId, nowUtcMs, null, Guid.NewGuid());

    // Archive applies the fixed Game result under the whole operation's transaction.
    // It neither instantiates nor calls a gameplay roller.
    internal EidolonItemResult BeginWashPrepared(long accountId, long characterId, uint partnerClientId,
        InventorySlot source, uint expectedItemId, Guid sessionId, long nowUtcMs, uint candidate, Guid operationId)
    {
        if (candidate == 0 || operationId == Guid.Empty) throw Error(EidolonError.InvalidCandidate);
        return BeginWashCore(accountId, characterId, partnerClientId, source, expectedItemId, sessionId,
            nowUtcMs, candidate, operationId);
    }

    private EidolonItemResult BeginWashCore(long accountId, long characterId, uint partnerClientId,
        InventorySlot source, uint expectedItemId, Guid sessionId, long nowUtcMs, uint? fixedCandidate, Guid operationId) =>
        Execute(accountId, characterId, nowUtcMs, (connection, transaction) =>
        {
            RequireSession(sessionId);
            var expiry = Expiry(nowUtcMs);
            var definition = washes(expectedItemId) ?? throw Error(EidolonError.UnsupportedDefinition);
            if (definition.ItemId != expectedItemId || definition.Star is < 1 or > 4)
                throw Error(EidolonError.UnsupportedDefinition);
            var before = InventoryStore.ReadSnapshot(connection, transaction, characterId);
            var item = RequireItem(before, source, expectedItemId);
            RequireProfile(connection, transaction, characterId, definition.RequiredLevel, definition.ClassMask);
            var state = Read(connection, transaction, accountId, characterId, nowUtcMs);
            var owned = RequireOwned(state, partnerClientId);
            if (definition.Star > owned.Star) throw Error(EidolonError.InvalidStar);
            if (state.Active.Any(value => value.PartnerClientId == partnerClientId &&
                (value.CharacterId != characterId || value.SessionId != sessionId))) throw Error(EidolonError.Busy);
            if (state.Pending.Any(value => value.PartnerClientId == partnerClientId)) throw Error(EidolonError.PendingWash);
            if (fixedCandidate is null && guardianRoller is null) throw Error(EidolonError.UnsupportedGuardianPool);
            var candidate = fixedCandidate ?? guardianRoller!.Roll(owned, definition.Star);
            if (candidate == 0) throw Error(EidolonError.InvalidCandidate);
            Sql(connection, transaction,
                "DELETE FROM eidolon_pending_washes WHERE account_id=@a AND partner_client_id=@p AND expires_utc_ms<=@now;",
                ("@a", accountId), ("@p", partnerClientId), ("@now", nowUtcMs));
            Sql(connection, transaction, """
                INSERT INTO eidolon_pending_washes(account_id,partner_client_id,operation_id,star,ability_client_id,
                    character_id,session_id,expires_utc_ms) VALUES(@a,@p,@op,@star,@ability,@c,@session,@expiry);
                """, ("@a", accountId), ("@p", partnerClientId), ("@op", Token(operationId)),
                ("@star", definition.Star), ("@ability", candidate), ("@c", characterId),
                ("@session", Token(sessionId)), ("@expiry", expiry));
            Consume(connection, transaction, item);
            return ItemResult(connection, transaction, accountId, characterId, nowUtcMs, before);
        });

    private EidolonSnapshot FinishWashLocal(long accountId, long characterId, Guid operationId, bool accept,
        Guid sessionId, long nowUtcMs) => Execute(accountId, characterId, nowUtcMs, (connection, transaction) =>
    {
        RequireSession(sessionId);
        var state = Read(connection, transaction, accountId, characterId, nowUtcMs);
        var pending = state.Pending.SingleOrDefault(value => value.OperationId == operationId &&
            value.CharacterId == characterId && value.SessionId == sessionId) ?? throw Error(EidolonError.StaleWash);
        var owned = RequireOwned(state, pending.PartnerClientId);
        if (pending.Star > owned.Star) throw Error(EidolonError.InvalidStar);
        if (accept)
            Sql(connection, transaction, """
                INSERT INTO eidolon_guardians(account_id,partner_client_id,star,ability_client_id) VALUES(@a,@p,@star,@ability)
                ON CONFLICT(account_id,partner_client_id,star) DO UPDATE SET ability_client_id=excluded.ability_client_id;
                """, ("@a", accountId), ("@p", pending.PartnerClientId), ("@star", pending.Star), ("@ability", pending.AbilityClientId));
        Sql(connection, transaction, "DELETE FROM eidolon_pending_washes WHERE account_id=@a AND operation_id=@op;",
            ("@a", accountId), ("@op", Token(operationId)));
        return Read(connection, transaction, accountId, characterId, nowUtcMs);
    });

    // Disconnect cancels candidates, retaining already-consumed scrolls and the old guardians.
    // Session-scoped deletion cannot recall/cancel a newer connection's state.
    private void ReleaseSessionLocal(long accountId, long characterId, Guid sessionId, long nowUtcMs) =>
        Execute(accountId, characterId, nowUtcMs, (connection, transaction) =>
        {
            RequireSession(sessionId);
            foreach (var table in new[] { "eidolon_active_leases", "eidolon_pending_washes" })
                Sql(connection, transaction,
                    $"DELETE FROM {table} WHERE account_id=@a AND character_id=@c AND session_id=@session;",
                    ("@a", accountId), ("@c", characterId), ("@session", Token(sessionId)));
            return 0;
        });

    private T Execute<T>(long accountId, long characterId, long nowUtcMs, Func<BusinessConnection, BusinessTransaction, T> action)
    {
        if (nowUtcMs < 0) throw Error(EidolonError.InvalidTime);
        using var connection = BusinessDatabase.OpenForCharacter(databasePath, characterId);
        using var transaction = connection.BeginTransaction(deferred: false);
        BusinessDatabase.RequireAccount(connection, transaction, accountId);
        BusinessDatabase.RequireOwner(connection, transaction, accountId, characterId);
        var result = action(connection, transaction);
        transaction.Commit();
        return result;
    }

    private InventoryItem RequireItem(InventorySnapshot state, InventorySlot source, uint expectedItemId)
    {
        var container = state.Containers.SingleOrDefault(value => value.Id == source.ContainerId);
        var item = state.Items.SingleOrDefault(value => value.ContainerId == source.ContainerId && value.Slot == source.Slot);
        if (container is null || container.Kind != InventoryContainerKind.Bag || source.Slot >= container.Capacity ||
            item is null || item.TemplateId != expectedItemId) throw Error(EidolonError.InvalidItem);
        var definition = inventory.GetDefinition(expectedItemId);
        if (definition is null || definition.Id != expectedItemId || definition.WireUsesDurability ||
            definition.MaxStack is < 1 or > ushort.MaxValue || item.Quantity < 1 || item.Quantity > definition.MaxStack)
            throw Error(EidolonError.InvalidItem);
        return item;
    }

    private static void RequireProfile(BusinessConnection connection, BusinessTransaction transaction,
        long characterId, ushort requiredLevel, uint classMask)
    {
        using var command = Command(connection, transaction,
            "SELECT profile_json FROM character_profile_snapshots WHERE character_id=@c;", ("@c", characterId));
        var text = command.ExecuteScalar() as string;
        var profile = text is null ? null : JsonSerializer.Deserialize<CharacterInitialProfile>(text);
        if (profile is not null) profile = CharacterCurrencyStore.Hydrate(connection, transaction, characterId, profile);
        if (profile is null || profile.Level < requiredLevel || (classMask != 0 && (classMask & profile.ClassMask) == 0))
            throw Error(EidolonError.RequirementNotMet);
    }

    private static void Consume(BusinessConnection connection, BusinessTransaction transaction, InventoryItem item)
    {
        try { InventoryConsumptionStore.ConsumeInstance(connection, transaction, item.CharacterId, item, 1); }
        catch (InvalidDataException) { throw Error(EidolonError.InvalidItem); }
    }

    private static EidolonItemResult ItemResult(BusinessConnection connection, BusinessTransaction transaction,
        long accountId, long characterId, long now, InventorySnapshot before) => new(before,
            InventoryStore.ReadSnapshot(connection, transaction, characterId), Read(connection, transaction, accountId, characterId, now));

    private static EidolonSnapshot Read(BusinessConnection connection, BusinessTransaction transaction,
        long accountId, long characterId, long now)
    {
        var guardians = new Dictionary<uint, Dictionary<byte, uint>>();
        using (var command = Command(connection, transaction,
            "SELECT partner_client_id,star,ability_client_id FROM eidolon_guardians WHERE account_id=@a ORDER BY partner_client_id,star;", ("@a", accountId)))
        using (var reader = command.ExecuteReader())
            while (reader.Read())
            {
                var partner = checked((uint)reader.GetInt64(0));
                if (!guardians.TryGetValue(partner, out var values)) guardians.Add(partner, values = new());
                values.Add(checked((byte)reader.GetInt32(1)), checked((uint)reader.GetInt64(2)));
            }
        var owned = new List<EidolonState>();
        using (var command = Command(connection, transaction,
            "SELECT partner_client_id,level,star,experience,growth_version FROM account_eidolons WHERE account_id=@a ORDER BY partner_client_id;", ("@a", accountId)))
        using (var reader = command.ExecuteReader())
            while (reader.Read())
            {
                var partner = checked((uint)reader.GetInt64(0));
                owned.Add(new(partner, checked((ushort)reader.GetInt32(1)), checked((byte)reader.GetInt32(2)),
                    guardians.TryGetValue(partner, out var values) ? values : new Dictionary<byte, uint>())
                    { Experience = checked((uint)reader.GetInt64(3)), GrowthVersion = reader.GetInt64(4) });
            }
        var team = new List<EidolonTeamSlot>();
        using (var command = Command(connection, transaction,
            "SELECT slot,partner_client_id FROM character_eidolon_team WHERE account_id=@a AND character_id=@c ORDER BY slot;",
            ("@a", accountId), ("@c", characterId)))
        using (var reader = command.ExecuteReader())
            while (reader.Read()) team.Add(new(checked((byte)reader.GetInt32(0)), checked((uint)reader.GetInt64(1))));
        var active = new List<EidolonSummon>();
        using (var command = Command(connection, transaction,
            "SELECT partner_client_id,character_id,team_slot,session_id,expires_utc_ms FROM eidolon_active_leases WHERE account_id=@a AND expires_utc_ms>@now ORDER BY partner_client_id;",
            ("@a", accountId), ("@now", now)))
        using (var reader = command.ExecuteReader())
            while (reader.Read()) active.Add(new(checked((uint)reader.GetInt64(0)), reader.GetInt64(1),
                checked((byte)reader.GetInt32(2)), Guid.ParseExact(reader.GetString(3), "N"), reader.GetInt64(4)));
        var pending = new List<EidolonWashCandidate>();
        using (var command = Command(connection, transaction,
            "SELECT operation_id,partner_client_id,star,ability_client_id,character_id,session_id,expires_utc_ms FROM eidolon_pending_washes WHERE account_id=@a AND expires_utc_ms>@now ORDER BY partner_client_id;",
            ("@a", accountId), ("@now", now)))
        using (var reader = command.ExecuteReader())
            while (reader.Read()) pending.Add(new(Guid.ParseExact(reader.GetString(0), "N"), checked((uint)reader.GetInt64(1)),
                checked((byte)reader.GetInt32(2)), checked((uint)reader.GetInt64(3)), reader.GetInt64(4),
                Guid.ParseExact(reader.GetString(5), "N"), reader.GetInt64(6)));
        return new(owned.AsReadOnly(), team.AsReadOnly(), active.AsReadOnly(), pending.AsReadOnly());
    }

    private static EidolonState RequireOwned(EidolonSnapshot state, uint partnerClientId) =>
        state.Owned.SingleOrDefault(value => value.PartnerClientId == partnerClientId) ?? throw Error(EidolonError.NotOwned);
    private static void RequireSession(Guid sessionId)
    {
        if (sessionId == Guid.Empty) throw Error(EidolonError.InvalidSession);
    }
    private static long Expiry(long now) => now <= long.MaxValue - SessionLeaseMilliseconds ?
        now + SessionLeaseMilliseconds : throw Error(EidolonError.InvalidTime);
    private static string Token(Guid value) => value.ToString("N");
    private static EidolonOperationException Error(EidolonError error) => new(error);
    private static int Sql(BusinessConnection connection, BusinessTransaction transaction, string sql, params (string Key, object Value)[] parameters)
    {
        using var command = Command(connection, transaction, sql, parameters);
        return command.ExecuteNonQuery();
    }
    private static BusinessCommand Command(BusinessConnection connection, BusinessTransaction transaction, string sql, params (string Key, object Value)[] parameters)
    {
        var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        foreach (var (key, value) in parameters) command.Parameters.AddWithValue(key, value);
        return command;
    }
}
