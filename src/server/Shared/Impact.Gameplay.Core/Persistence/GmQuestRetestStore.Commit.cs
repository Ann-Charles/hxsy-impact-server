using System.Security.Cryptography;
using System.Text.Json;
using Impact.Persistence.Contracts;
using Impact.Server.Persistence.Archive;

namespace Impact.Server.Persistence;

public sealed partial class GmQuestRetestStore
{
    public static void Install(BusinessDatabaseTarget target)
    {
        if (!target.IsPostgres) throw new InvalidOperationException("任务重测管理仅使用选定PG业务库。");
        using var db = BusinessDatabase.Open(target); using var tx = db.BeginTransaction();
        Install(db, tx);
        tx.Commit();
    }

    internal static void Install(BusinessConnection db, BusinessTransaction tx)
    {
        using var command = db.CreateCommand(); command.Transaction = tx;
        command.CommandText = """
            CREATE TABLE IF NOT EXISTS gm_quest_retests(
                request_id uuid PRIMARY KEY,account_id bigint NOT NULL REFERENCES accounts(id),
                character_id bigint NOT NULL REFERENCES characters(id),fingerprint text NOT NULL,
                result_json jsonb NOT NULL,committed_utc_ms bigint NOT NULL);
            COMMENT ON TABLE gm_quest_retests IS 'GM任务重测固定请求及提交结果；不是周期备份';
            """;
        command.ExecuteNonQuery();
    }
    public GmQuestRetestResult Apply(GmQuestRetestApply request)
    {
        Validate(request.Selection);
        if (request.RequestId == Guid.Empty || request.PlanHash is not { Length: 64 }
            || string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Length > 200)
            throw new ArgumentException("执行需要原预览指纹、稳定操作单号和原因。");
        if (target.Archive is { } remote)
            return remote.Invoke<GmQuestRetestResult>(ArchiveBusinessOperation.GmQuestRetestApply, request,
                request.Selection.AccountId, request.Selection.CharacterId);
        if (!target.IsPostgres) throw new InvalidOperationException("任务重测管理仅使用选定PG业务库。");
        var fingerprint = Convert.ToHexString(SHA256.HashData(ArchiveJson.Canonicalize(ArchiveDomainJson.Encode(request)))).ToLowerInvariant();
        var character = request.Selection.CharacterId;
        using var db = BusinessDatabase.OpenForCharacter(target, character); using var tx = db.BeginTransaction();
        // Serialize identical request IDs before reading their durable receipt.
        using (var gate = db.CreateCommand())
        { gate.Transaction = tx; gate.CommandText = "SELECT pg_advisory_xact_lock(hashtextextended(@request,0));";
          gate.Parameters.AddWithValue("@request", "gm-quest-retest:" + request.RequestId); gate.ExecuteScalar(); }
        using (var read = Command(db, tx, character, "SELECT fingerprint,result_json::text FROM gm_quest_retests WHERE request_id=@request;"))
        {
            read.Parameters.AddWithValue("@request", request.RequestId);
            using var row = read.ExecuteReader();
            if (row.Read())
            {
                if (row.GetString(0) != fingerprint) throw new InvalidDataException("同一操作单号的参数已改变。");
                var replay = ArchiveDomainJson.Decode<GmQuestRetestResult>(JsonDocument.Parse(row.GetString(1)).RootElement);
                row.Close(); tx.Commit(); return replay with { Replayed = true };
            }
        }
        var plan = Build(db, tx, request.Selection, write: true);
        if (plan.Preview.Blockers.Length != 0) throw new InvalidDataException(string.Join("；", plan.Preview.Blockers));
        if (plan.Preview.PlanHash != request.PlanHash) throw new InvalidDataException("预览后角色或资料已变化，请重新预览。");
        foreach (var item in plan.Preview.RemoveItems)
        {
            var containers = plan.Inventory.Containers.Where(container => container.Kind == Domain.InventoryContainerKind.Bag)
                .Select(container => container.Id).ToHashSet();
            InventoryConsumptionStore.ConsumeByTemplate(db, tx, character, item.ItemId, checked((int)item.Quantity), containers);
        }
        var missions = plan.Preview.ResetMissions.Select(id => (long)id).ToArray();
        Delete("character_quest_objectives", "mission_id=ANY(@values)", missions);
        Delete("character_quest_scene_events", "mission_id=ANY(@values)", missions);
        // Include terminal runs not present in the hot outstanding graph list.
        Delete("character_scene_event_progress", "mission_id=ANY(@values)", missions);
        using (var roots = Command(db, tx, character, """
            DELETE FROM character_scene_event_progress WHERE character_id=@character AND origin_identity IN
                (SELECT source_token FROM character_item_scene_events WHERE character_id=@character AND item_id=ANY(@items));
            """))
        { roots.Parameters.AddWithValue("@items", plan.ItemTemplates.Select(id => (long)id).ToArray()); roots.ExecuteNonQuery(); }
        Delete("character_item_scene_events", "item_id=ANY(@values)", plan.ItemTemplates.Select(id => (long)id).ToArray());
        Delete("character_scene_buffs", "effect_id=ANY(@values)", plan.Preview.RemoveBuffs.Select(id => (long)id).ToArray());
        Delete("character_item_cooldowns", "cooldown_group=ANY(@values)", plan.Preview.ClearCooldowns.Select(id => (long)id).ToArray());
        Delete("character_item_recoveries", "source_template_id=ANY(@values)", plan.ItemTemplates.Select(id => (long)id).ToArray());
        foreach (var receipt in plan.ClearReceipts)
        {
            using var erase = Command(db, tx, character, "DELETE FROM character_quest_event_receipts WHERE character_id=@character AND event_kind=@kind AND source_id=@source;");
            erase.Parameters.AddWithValue("@kind", (int)receipt.Kind); erase.Parameters.AddWithValue("@source", receipt.SourceId.ToString("N")); erase.ExecuteNonQuery();
        }
        CharacterQuestAssetStore.Save(db, tx, character, plan.Quests, plan.After);
        CharacterExperienceStore.SaveProfile(db, tx, character, plan.Profile, plan.AfterProfile, preserveHealth: true);
        long version;
        using (var fence = Command(db, tx, character, "UPDATE character_asset_state SET owner_epoch=owner_epoch+1,asset_version=asset_version+1 WHERE character_id=@character AND owner_token IS NULL RETURNING asset_version;"))
            version = Convert.ToInt64(fence.ExecuteScalar() ?? throw new InvalidDataException("重测期间角色重新上线，未提交。"));
        var result = new GmQuestRetestResult(request.RequestId, plan.Preview, version, DateTimeOffset.UtcNow.ToString("O"));
        using (var record = Command(db, tx, character, "INSERT INTO gm_quest_retests(request_id,account_id,character_id,fingerprint,result_json,committed_utc_ms) VALUES(@request,@account,@character,@hash,@result::jsonb,@now);"))
        {
            record.Parameters.AddWithValue("@request", request.RequestId); record.Parameters.AddWithValue("@account", request.Selection.AccountId);
            record.Parameters.AddWithValue("@hash", fingerprint); record.Parameters.AddWithValue("@result", ArchiveDomainJson.Encode(result).GetRawText());
            record.Parameters.AddWithValue("@now", DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()); record.ExecuteNonQuery();
        }
        tx.Commit(); return result;

        void Delete(string table, string predicate, long[] values)
        {
            if (values.Length == 0) return;
            using var erase = Command(db, tx, character, $"DELETE FROM {table} WHERE character_id=@character AND {predicate};");
            erase.Parameters.AddWithValue("@values", values); erase.ExecuteNonQuery();
        }
    }
}
