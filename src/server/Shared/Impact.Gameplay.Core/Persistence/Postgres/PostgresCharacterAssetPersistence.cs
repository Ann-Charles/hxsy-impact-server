using System.Text.Json;
using Impact.Server.Domain;

namespace Impact.Server.Persistence.Postgres;

public sealed class PostgresCharacterAssetPersistence(BusinessDatabaseTarget target) : ICharacterAssetPersistence
{
    public CharacterAssetLoad Load(long account, long character, string token, int reserve)
    {
        using var db = BusinessDatabase.Open(target);
        using var tx = db.BeginTransaction();
        BusinessDatabase.RequireOwner(db, tx, account, character);
        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        using var owner = db.CreateCommand(); owner.Transaction = tx;
        owner.CommandText = """
            INSERT INTO character_asset_state(character_id) VALUES(@character) ON CONFLICT DO NOTHING;
            UPDATE character_asset_state SET owner_epoch=owner_epoch+CASE WHEN owner_token IS DISTINCT FROM @token THEN 1 ELSE 0 END,
                owner_token=@token,owner_lease_until_utc_ms=@until
            WHERE character_id=@character AND (owner_token IS NULL OR owner_token=@token OR owner_lease_until_utc_ms<=@now)
            RETURNING asset_version,owner_epoch;
            """;
        owner.Parameters.AddWithValue("@character", character); owner.Parameters.AddWithValue("@token", token);
        owner.Parameters.AddWithValue("@now", now); owner.Parameters.AddWithValue("@until", now + 60000);
        long version, epoch;
        using (var reader = owner.ExecuteReader())
        {
            if (!reader.Read()) throw new CharacterAssetVersionConflictException("Character assets belong to another active owner.");
            version = reader.GetInt64(0); epoch = reader.GetInt64(1);
        }
        var result = ReadOwnedSnapshot(db, tx, account, character, version, epoch, reserve, now + 60000);
        tx.Commit(); return result;
    }

    internal static CharacterAssetLoad ReadOwnedSnapshot(BusinessConnection db, BusinessTransaction tx,
        long account, long character, long version, long epoch, int reserve, long leaseUntil)
    {
        var state = new CharacterAssetReadContext(db, tx, account, character);
        var profile = state.Profile;
        var snapshot = state.Inventory;
        var ids = Reserve(db, tx, reserve);
        var ground = ReserveGround(db, tx, reserve);
        var recovery = ItemUseStore.ReadRecoveryState(db, tx, character);
        var quests = CharacterQuestAssetStore.Load(db, tx, account, character);
        var appearance = ReadAppearance(db, tx, account, character);
        var eligibility = ReadEquipmentEligibility(db, tx, account, appearance.BodyType);
        return new(snapshot, profile, version, epoch, ids, leaseUntil)
            { GroundIds = ground, Recovery = recovery, Quests = quests, EquipmentEligibility = eligibility, Appearance = appearance };
    }

    private static CharacterAppearance ReadAppearance(BusinessConnection db, BusinessTransaction tx, long account, long character)
    {
        using var read = db.CreateCommand(); read.Transaction = tx;
        read.CommandText = "SELECT appearance FROM characters WHERE id=@character AND account_id=@account;";
        read.Parameters.AddWithValue("@character", character); read.Parameters.AddWithValue("@account", account);
        var appearance = read.ExecuteScalar() as byte[] ?? throw new InvalidDataException("Missing owned character appearance.");
        return CharacterAppearance.Read(appearance);
    }

    private static EquipmentEligibilitySnapshot ReadEquipmentEligibility(BusinessConnection db,
        BusinessTransaction tx, long account, uint body)
    {
        using var read = db.CreateCommand(); read.Transaction = tx;
        read.CommandText = "SELECT partner_client_id,level,star FROM account_eidolons WHERE account_id=@account;";
        read.Parameters.AddWithValue("@account", account);
        var partners = new List<EquipmentEidolonScore>();
        using (var rows = read.ExecuteReader())
            while (rows.Read()) partners.Add(new(checked((uint)rows.GetInt64(0)),
                EidolonScore.Calculate(checked((ushort)rows.GetInt32(1)), checked((byte)rows.GetInt32(2)), EquipmentAttributeValues.Zero)));
        return new(body, Array.AsReadOnly(partners.ToArray()));
    }

    public long Save(CharacterAssetBatch batch)
    {
        using var db = BusinessDatabase.Open(target);
        using var tx = db.BeginTransaction();
        BusinessDatabase.RequireOwner(db, tx, batch.AccountId, batch.CharacterId);
        // Check receipt BEFORE expected version: an uncertain prior commit may
        // have advanced it. A resolved duplicate performs no writes.
        using var receipt = db.CreateCommand(); receipt.Transaction = tx;
        receipt.CommandText = "SELECT asset_version FROM character_asset_batches WHERE batch_id=@id AND character_id=@character AND owner_epoch=@epoch AND last_sequence=@sequence;";
        receipt.Parameters.AddWithValue("@id", batch.Id); receipt.Parameters.AddWithValue("@character", batch.CharacterId);
        receipt.Parameters.AddWithValue("@epoch", batch.OwnerEpoch); receipt.Parameters.AddWithValue("@sequence", batch.LastSequence);
        if (receipt.ExecuteScalar() is { } prior)
        { tx.Commit(); target.GroundTreasures.AcknowledgePending(batch); return Convert.ToInt64(prior); }
        using var guard = db.CreateCommand(); guard.Transaction = tx;
        guard.CommandText = """
            UPDATE character_asset_state SET owner_lease_until_utc_ms=@until
            WHERE character_id=@character AND asset_version=@version AND owner_epoch=@epoch
                AND owner_token=@token AND owner_lease_until_utc_ms>@now;
            """;
        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        guard.Parameters.AddWithValue("@character", batch.CharacterId); guard.Parameters.AddWithValue("@version", batch.ExpectedVersion);
        guard.Parameters.AddWithValue("@epoch", batch.OwnerEpoch); guard.Parameters.AddWithValue("@token", batch.OwnerToken);
        guard.Parameters.AddWithValue("@now", now); guard.Parameters.AddWithValue("@until", now + 60000);
        if (guard.ExecuteNonQuery() != 1) throw new CharacterAssetVersionConflictException("Asset version/owner changed; frozen batch cannot overwrite it.");
        Authorize(db, tx, batch.CharacterId, batch.OwnerToken);
        var version = ApplyFixedBatch(db, tx, batch);
        using var record = db.CreateCommand(); record.Transaction = tx;
        record.CommandText = """
            INSERT INTO character_asset_batches(batch_id,character_id,owner_epoch,last_sequence,asset_version,saved_utc_ms)
            VALUES(@id,@character,@epoch,@sequence,@version,@now);
            """;
        record.Parameters.AddWithValue("@id", batch.Id); record.Parameters.AddWithValue("@character", batch.CharacterId);
        record.Parameters.AddWithValue("@epoch", batch.OwnerEpoch); record.Parameters.AddWithValue("@sequence", batch.LastSequence);
        record.Parameters.AddWithValue("@version", version); record.Parameters.AddWithValue("@now", now);
        // Local compatibility does not know a remote confirmation watermark.
        // Never delete an unconfirmed replay root merely because a newer save exists.
        record.ExecuteNonQuery(); tx.Commit();
        target.GroundTreasures.AcknowledgePending(batch); return version;
    }

    // Archive supplies one authorized common transaction for the fixed batch,
    // semantic hash receipt and prefix. This primitive never opens, commits or
    // publishes a runtime projection, and never reruns a gameplay planner.
    internal static long ApplyFixedBatch(BusinessConnection db, BusinessTransaction tx, CharacterAssetBatch batch)
    {
        InventoryStore.ApplyAssetSnapshot(db, tx, batch.CharacterId, batch.Before, batch.After);
        if ((batch.BeforeAppearance is null) != (batch.AfterAppearance is null))
            throw new InvalidDataException("Appearance batch must retain its loaded before/after identity.");
        if (batch.AfterAppearance is { } afterAppearance && batch.BeforeAppearance is { } beforeAppearance
            && afterAppearance != beforeAppearance)
        {
            using var appearance = db.CreateCommand(); appearance.Transaction = tx;
            appearance.CommandText = "UPDATE characters SET appearance=@after WHERE id=@character AND account_id=@account AND appearance=@before;";
            appearance.Parameters.AddWithValue("@character", batch.CharacterId);
            appearance.Parameters.AddWithValue("@account", batch.AccountId);
            appearance.Parameters.AddWithValue("@before", beforeAppearance.ToBytes());
            appearance.Parameters.AddWithValue("@after", afterAppearance.ToBytes());
            if (appearance.ExecuteNonQuery() != 1)
                throw new CharacterAssetVersionConflictException("Appearance changed outside its frozen asset batch.");
        }
        ItemUseStore.SaveRecoveryState(db, tx, batch.CharacterId, batch.BeforeRecovery, batch.AfterRecovery);
        if (batch.Location is { } location && !CharacterLocationStore.Save(db, tx, batch.CharacterId, location))
            throw new CharacterAssetVersionConflictException("The fixed asset batch destination was superseded; its transfer and assets were not committed.");
        if (batch.BeforeProfile is { } beforeCurrencies && batch.AfterProfile is { } afterCurrencies)
        {
            foreach (var key in beforeCurrencies.ExtendedProperties.Keys.Union(afterCurrencies.ExtendedProperties.Keys))
            {
                var before = beforeCurrencies.ExtendedProperties.GetValueOrDefault(key);
                var after = afterCurrencies.ExtendedProperties.GetValueOrDefault(key);
                if (before != after) CharacterCurrencyStore.Set(db, tx, batch.CharacterId, key, after);
            }
        }
        else if (batch.BeforeGold != batch.AfterGold)
            CharacterCurrencyStore.Set(db, tx, batch.CharacterId, 1, batch.AfterGold);
        if (batch.AfterProfile is { } profile && batch.BeforeProfile is { } beforeProfile
            && beforeProfile with { ExtendedProperties = profile.ExtendedProperties, GuildMemberCurrency = profile.GuildMemberCurrency,
                CurrentHp = profile.CurrentHp } != profile)
        {
            if (beforeProfile.ClassMask != profile.ClassMask)
            {
                CharacterClassRules.ValidateSecondary(profile.ClassMask, profile.SecondaryClassMask);
                using var changeClass = db.CreateCommand(); changeClass.Transaction = tx;
                changeClass.CommandText = "UPDATE characters SET class_id=@after WHERE id=@character AND account_id=@account AND class_id=@before;";
                changeClass.Parameters.AddWithValue("@character", batch.CharacterId);
                changeClass.Parameters.AddWithValue("@account", batch.AccountId);
                changeClass.Parameters.AddWithValue("@before", beforeProfile.ClassMask);
                changeClass.Parameters.AddWithValue("@after", profile.ClassMask);
                if (changeClass.ExecuteNonQuery() != 1)
                    throw new CharacterAssetVersionConflictException("Class identity changed outside its frozen asset batch.");
            }
            CharacterExperienceStore.SaveProfile(db, tx, batch.CharacterId, beforeProfile, profile, preserveHealth: true);
        }
        if (batch.Deaths.Count != 0)
        {
            if (MonsterRewardStore.ReserveReceiptRows(db, tx, batch.CharacterId, batch.Deaths).Count != batch.Deaths.Count)
                throw new CharacterAssetVersionConflictException("Deferred death source already has a durable receipt outside this batch.");
            foreach (var policy in batch.Deaths.GroupBy(d => d.PolicyRevision))
                CharacterExperienceStore.AuditRewards(db, tx, batch.CharacterId, "monster",
                    policy.Select(d => (d.BaseExperience, d.AwardedExperience)).ToArray(), policy.Key);
        }
        CharacterQuestAssetStore.Save(db, tx, batch.CharacterId, batch.BeforeQuests, batch.AfterQuests);
        StrengtheningStore.SaveReceipts(db, tx, batch.CharacterId, batch.StrengtheningOperations);
        foreach (var treasure in batch.GroundAdded) GroundTreasureTransaction.InsertPrepared(db, tx, treasure);
        foreach (var treasure in batch.GroundRemoved)
        {
            using var remove = db.CreateCommand(); remove.Transaction = tx;
            remove.CommandText = "DELETE FROM ground_treasures WHERE id=@id AND owner_character_id=@character;";
            remove.Parameters.AddWithValue("@id", (long)(treasure.ActorId - MonsterRewardStore.FirstTreasureId));
            remove.Parameters.AddWithValue("@character", batch.CharacterId);
            if (remove.ExecuteNonQuery() != 1) throw new InvalidDataException("Deferred pickup lost its owned ground source.");
        }
        using var advance = db.CreateCommand(); advance.Transaction = tx;
        advance.CommandText = "UPDATE character_asset_state SET asset_version=asset_version+1 WHERE character_id=@character RETURNING asset_version;";
        advance.Parameters.AddWithValue("@character", batch.CharacterId);
        return Convert.ToInt64(advance.ExecuteScalar() ?? throw new InvalidDataException("Fixed batch lost its authorized asset state."));
    }

    internal static void Authorize(BusinessConnection db, BusinessTransaction tx, long character, string token)
    {
        using var command = db.CreateCommand(); command.Transaction = tx;
        command.CommandText = """
            SELECT set_config('impact.asset_owners',
                (COALESCE(NULLIF(current_setting('impact.asset_owners',true),''),'{}')::jsonb || jsonb_build_object(@character::text,@token::text))::text,true);
            """;
        command.Parameters.AddWithValue("@character", character); command.Parameters.AddWithValue("@token", token);
        command.ExecuteScalar();
    }
    public IReadOnlyList<long> ReserveInstances(int count)
    {
        using var db = BusinessDatabase.Open(target); using var tx = db.BeginTransaction();
        var ids = Reserve(db, tx, count); tx.Commit(); return ids;
    }
    public IReadOnlyList<long> ReserveGroundInstances(int count)
    {
        using var db = BusinessDatabase.Open(target); using var tx = db.BeginTransaction();
        var ids = ReserveGround(db, tx, count); tx.Commit(); return ids;
    }
    internal static long[] ReserveGround(BusinessConnection db, BusinessTransaction tx, int count)
    {
        if (count == 0) return [];
        using var command = db.CreateCommand(); command.Transaction = tx;
        command.CommandText = "SELECT nextval(pg_get_serial_sequence('ground_treasures','id')) FROM generate_series(1,@count::integer);";
        command.Parameters.AddWithValue("@count", count); using var reader = command.ExecuteReader(); var ids = new List<long>(count);
        while (reader.Read())
        {
            var id = reader.GetInt64(0);
            if (id is < 1 or > 1073741823) throw new InvalidDataException("Ground actor identity space exhausted.");
            ids.Add(id);
        }
        return ids.ToArray();
    }
    internal static long[] Reserve(BusinessConnection db, BusinessTransaction tx, int count)
    {
        if (count == 0) return [];
        using var command = db.CreateCommand(); command.Transaction = tx;
        command.CommandText = "SELECT nextval(pg_get_serial_sequence('inventory_items','instance_id')) FROM generate_series(1,@count::integer);";
        command.Parameters.AddWithValue("@count", count);
        using var reader = command.ExecuteReader(); var ids = new List<long>(count);
        while (reader.Read()) ids.Add(reader.GetInt64(0));
        return ids.ToArray();
    }
    public IReadOnlyList<long> Renew(IReadOnlyList<CharacterAssetLease> leases)
        => leases.Where(lease => RenewOne(lease).Status == CharacterAssetLeaseRenewalStatus.Renewed)
            .Select(lease => lease.Character).ToArray();

    public CharacterAssetLeaseRenewal RenewOne(CharacterAssetLease lease)
    {
        // One row, one transaction. A busy role is skipped, not interpreted
        // as replaced, and no healthy role's row is held while waiting for it.
        using var db = BusinessDatabase.Open(target, workClass: PostgresWorkClass.Lease); db.DefaultTimeout = 1;
        using var tx = db.BeginTransaction();
        using var command = db.CreateCommand(); command.Transaction = tx;
        command.CommandText = """
            WITH owned AS (
                SELECT character_id,owner_epoch,owner_token,owner_lease_until_utc_ms
                FROM character_asset_state WHERE character_id=@character FOR UPDATE SKIP LOCKED
            ), renewed AS (
                UPDATE character_asset_state s SET owner_lease_until_utc_ms=@until FROM owned o
                WHERE s.character_id=o.character_id AND o.owner_epoch=@epoch AND o.owner_token=@token
                    AND o.owner_lease_until_utc_ms>@now RETURNING s.character_id
            )
            SELECT CASE WHEN EXISTS(SELECT 1 FROM renewed) THEN 1
                WHEN EXISTS(SELECT 1 FROM owned) THEN 2
                WHEN EXISTS(SELECT 1 FROM character_asset_state WHERE character_id=@character) THEN 0
                ELSE 2 END;
            """;
        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(); var until = checked(now + 60000);
        command.Parameters.AddWithValue("@character", lease.Character); command.Parameters.AddWithValue("@epoch", lease.Epoch);
        command.Parameters.AddWithValue("@token", lease.Token); command.Parameters.AddWithValue("@now", now);
        command.Parameters.AddWithValue("@until", until);
        var outcome = Convert.ToInt32(command.ExecuteScalar()); tx.Commit();
        return outcome switch
        {
            1 => new(CharacterAssetLeaseRenewalStatus.Renewed, until),
            0 => new(CharacterAssetLeaseRenewalStatus.Busy),
            _ => new(CharacterAssetLeaseRenewalStatus.OwnerLost)
        };
    }
    public void Release(long character, string token)
    {
        using var db = BusinessDatabase.Open(target); using var tx = db.BeginTransaction();
        using var command = db.CreateCommand(); command.Transaction = tx;
        command.CommandText = "UPDATE character_asset_state SET owner_token=NULL,owner_lease_until_utc_ms=0 WHERE character_id=@character AND owner_token=@token;";
        command.Parameters.AddWithValue("@character", character); command.Parameters.AddWithValue("@token", token);
        command.ExecuteNonQuery(); tx.Commit();
    }
}
