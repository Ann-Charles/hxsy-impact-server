namespace Impact.Server.Persistence.Postgres;

// Explicit additive upgrade. Never installs tables/triggers as part of login or purchase.
public static class PostgresCharacterAssetSchema
{
    public static void Install(BusinessDatabaseTarget target)
    {
        if (!target.IsPostgres) throw new ArgumentException("Online deferred assets require PostgreSQL.");
        PostgresRuntimeSchema.RequireReady(target);
        using var db = BusinessDatabase.Open(target);
        using var tx = db.BeginTransaction();
        Install(db, tx, target.Schema!);
        PostgresSchemaComments.Install(db, tx, target.Schema!);
        tx.Commit();
    }

    internal static void Install(BusinessConnection db, BusinessTransaction tx, string schema)
    {
        using var command = db.CreateCommand(); command.Transaction = tx;
        command.CommandText = $$"""
            SELECT pg_advisory_xact_lock(hashtextextended(current_database() || ':assets:{{schema}}',0));
            CREATE TABLE IF NOT EXISTS character_asset_state(
                character_id bigint PRIMARY KEY REFERENCES characters(id),
                asset_version bigint NOT NULL DEFAULT 0 CHECK(asset_version>=0),
                owner_epoch bigint NOT NULL DEFAULT 0 CHECK(owner_epoch>=0),
                owner_token text, owner_lease_until_utc_ms bigint NOT NULL DEFAULT 0);
            CREATE TABLE IF NOT EXISTS character_asset_batches(
                batch_id text PRIMARY KEY, character_id bigint NOT NULL REFERENCES characters(id),
                owner_epoch bigint NOT NULL, last_sequence bigint NOT NULL,
                asset_version bigint NOT NULL, saved_utc_ms bigint NOT NULL);
            CREATE INDEX IF NOT EXISTS character_asset_batches_character ON character_asset_batches(character_id,owner_epoch DESC,last_sequence DESC);
            CREATE OR REPLACE FUNCTION "{{schema}}".advance_character_asset_version() RETURNS trigger
                LANGUAGE plpgsql SET search_path TO "{{schema}}",pg_catalog AS $body$
            DECLARE who bigint; holder text; expiry bigint;
            BEGIN
                IF TG_OP='UPDATE' AND OLD IS NOT DISTINCT FROM NEW THEN RETURN NEW; END IF;
                IF TG_TABLE_NAME='character_vitals' AND TG_OP='UPDATE' THEN
                    IF (to_jsonb(OLD) - 'current_hp') IS NOT DISTINCT FROM (to_jsonb(NEW) - 'current_hp') THEN RETURN NEW; END IF;
                END IF;
                IF TG_TABLE_NAME='characters' THEN
                    IF OLD.class_id IS NOT DISTINCT FROM NEW.class_id THEN RETURN NEW; END IF;
                    who := NEW.id;
                ELSIF TG_OP='DELETE' THEN who := OLD.character_id; ELSE who := NEW.character_id; END IF;
                SELECT owner_token,owner_lease_until_utc_ms INTO holder,expiry FROM character_asset_state WHERE character_id=who;
                IF holder IS NOT NULL AND (
                    COALESCE(NULLIF(current_setting('impact.asset_owners',true),''),'{}')::jsonb->>who::text IS DISTINCT FROM holder
                    OR expiry <= (extract(epoch FROM clock_timestamp())*1000)::bigint) THEN
                    RAISE EXCEPTION 'Character asset owner lease is absent or expired';
                END IF;
                UPDATE character_asset_state SET asset_version=asset_version+1 WHERE character_id=who;
                IF TG_TABLE_NAME<>'characters' THEN
                IF TG_OP='UPDATE' AND OLD.character_id<>NEW.character_id THEN
                    SELECT owner_token,owner_lease_until_utc_ms INTO holder,expiry FROM character_asset_state WHERE character_id=OLD.character_id;
                    IF holder IS NOT NULL AND (
                        COALESCE(NULLIF(current_setting('impact.asset_owners',true),''),'{}')::jsonb->>OLD.character_id::text IS DISTINCT FROM holder
                        OR expiry <= (extract(epoch FROM clock_timestamp())*1000)::bigint) THEN
                        RAISE EXCEPTION 'Previous character asset owner lease is absent or expired';
                    END IF;
                    UPDATE character_asset_state SET asset_version=asset_version+1 WHERE character_id=OLD.character_id;
                END IF;
                END IF;
                IF TG_OP='DELETE' THEN RETURN OLD; ELSE RETURN NEW; END IF;
            END; $body$;
            DROP TRIGGER IF EXISTS character_asset_version ON inventory_items;
            CREATE TRIGGER character_asset_version AFTER INSERT OR UPDATE OR DELETE ON inventory_items
                FOR EACH ROW EXECUTE FUNCTION "{{schema}}".advance_character_asset_version();
            DROP TRIGGER IF EXISTS character_asset_version ON inventory_containers;
            CREATE TRIGGER character_asset_version AFTER INSERT OR UPDATE OR DELETE ON inventory_containers
                FOR EACH ROW EXECUTE FUNCTION "{{schema}}".advance_character_asset_version();
            DROP TRIGGER IF EXISTS character_asset_version ON character_currency_balances;
            CREATE TRIGGER character_asset_version AFTER INSERT OR UPDATE OR DELETE ON character_currency_balances
                FOR EACH ROW EXECUTE FUNCTION "{{schema}}".advance_character_asset_version();
            DROP TRIGGER IF EXISTS character_asset_version ON character_progress;
            CREATE TRIGGER character_asset_version AFTER INSERT OR UPDATE OR DELETE ON character_progress
                FOR EACH ROW EXECUTE FUNCTION "{{schema}}".advance_character_asset_version();
            DROP TRIGGER IF EXISTS character_asset_version ON character_vitals;
            CREATE TRIGGER character_asset_version AFTER INSERT OR UPDATE OR DELETE ON character_vitals
                FOR EACH ROW EXECUTE FUNCTION "{{schema}}".advance_character_asset_version();
            DROP TRIGGER IF EXISTS character_asset_version ON character_stat_points;
            CREATE TRIGGER character_asset_version AFTER INSERT OR UPDATE OR DELETE ON character_stat_points
                FOR EACH ROW EXECUTE FUNCTION "{{schema}}".advance_character_asset_version();
            DROP TRIGGER IF EXISTS character_asset_version ON character_adventure_road_nodes;
            CREATE TRIGGER character_asset_version AFTER INSERT OR UPDATE OR DELETE ON character_adventure_road_nodes
                FOR EACH ROW EXECUTE FUNCTION "{{schema}}".advance_character_asset_version();
            DROP TRIGGER IF EXISTS character_asset_version ON character_quest_disabled_missions;
            CREATE TRIGGER character_asset_version AFTER INSERT OR UPDATE OR DELETE ON character_quest_disabled_missions
                FOR EACH ROW EXECUTE FUNCTION "{{schema}}".advance_character_asset_version();
            DROP TRIGGER IF EXISTS character_asset_version ON character_quest_revive_points;
            CREATE TRIGGER character_asset_version AFTER INSERT OR UPDATE OR DELETE ON character_quest_revive_points
                FOR EACH ROW EXECUTE FUNCTION "{{schema}}".advance_character_asset_version();
            DROP TRIGGER IF EXISTS character_asset_version ON characters;
            CREATE TRIGGER character_asset_version AFTER UPDATE OF class_id ON characters
                FOR EACH ROW EXECUTE FUNCTION "{{schema}}".advance_character_asset_version();
            DROP TRIGGER IF EXISTS character_asset_version ON character_item_recoveries;
            CREATE TRIGGER character_asset_version AFTER INSERT OR UPDATE OR DELETE ON character_item_recoveries
                FOR EACH ROW EXECUTE FUNCTION "{{schema}}".advance_character_asset_version();
            DROP TRIGGER IF EXISTS character_asset_version ON character_item_cooldowns;
            CREATE TRIGGER character_asset_version AFTER INSERT OR UPDATE OR DELETE ON character_item_cooldowns
                FOR EACH ROW EXECUTE FUNCTION "{{schema}}".advance_character_asset_version();
            """;
        command.ExecuteNonQuery();
        // A memory outbox cannot depend on a generated row ID being returned
        // synchronously. Keep its stable internal identity across async saves.
        command.CommandText = """
            ALTER TABLE character_item_scene_events ADD COLUMN IF NOT EXISTS source_token text;
            ALTER TABLE character_scene_transfers ADD COLUMN IF NOT EXISTS source_token text;
            ALTER TABLE character_quest_scene_events ADD COLUMN IF NOT EXISTS source_token text;
            ALTER TABLE character_scene_transfers ADD COLUMN IF NOT EXISTS arrived integer NOT NULL DEFAULT 0 CHECK(arrived IN(0,1));
            CREATE UNIQUE INDEX IF NOT EXISTS ux_character_item_scene_events_source
                ON character_item_scene_events(character_id,source_token) WHERE source_token IS NOT NULL;
            CREATE UNIQUE INDEX IF NOT EXISTS ux_character_scene_transfers_source
                ON character_scene_transfers(character_id,source_token) WHERE source_token IS NOT NULL;
            CREATE UNIQUE INDEX IF NOT EXISTS ux_character_quest_scene_events_source
                ON character_quest_scene_events(character_id,source_token) WHERE source_token IS NOT NULL;
            """;
        command.ExecuteNonQuery();
        // These modules now share the role's immutable assets and version.
        // Legacy/external writers must be fenced just like inventory writers.
        CharacterQuestAssetStore.InstallSceneEventProgress(db, tx);
        CharacterQuestAssetStore.InstallSceneEventSources(db, tx);
        foreach (var table in new[] { "character_quests", "character_quest_objectives", "character_quest_event_receipts",
            "character_quest_scene_events", "character_scene_transfers", "character_hotbar_slots", "strengthening_operations",
            "character_item_scene_events", "character_scene_buffs", "character_scene_event_progress", "character_scene_event_pending",
            "character_scene_event_sources", "character_scene_event_retirements" })
        {
            command.CommandText = $"""
                DROP TRIGGER IF EXISTS character_asset_version ON {table};
                CREATE TRIGGER character_asset_version AFTER INSERT OR UPDATE OR DELETE ON {table}
                    FOR EACH ROW EXECUTE FUNCTION "{schema}".advance_character_asset_version();
                """;
            command.ExecuteNonQuery();
        }
        PostgresCostumeSchema.InstallOwnerTriggers(db, tx);
    }

    public static bool IsInstalled(BusinessDatabaseTarget target)
    {
        if (!target.IsPostgres) return false;
        using var db = BusinessDatabase.Open(target, readOnly: true);
        using var command = db.CreateCommand();
        command.CommandText = """
            SELECT to_regclass('character_asset_state') IS NOT NULL AND to_regclass('character_asset_batches') IS NOT NULL
                AND EXISTS(SELECT 1 FROM pg_trigger WHERE tgrelid=to_regclass('character_progress')
                    AND tgname='character_asset_version' AND NOT tgisinternal)
                AND EXISTS(SELECT 1 FROM pg_trigger WHERE tgrelid=to_regclass('character_vitals')
                    AND tgname='character_asset_version' AND NOT tgisinternal)
                AND EXISTS(SELECT 1 FROM pg_trigger WHERE tgrelid=to_regclass('character_stat_points')
                    AND tgname='character_asset_version' AND NOT tgisinternal)
                AND EXISTS(SELECT 1 FROM pg_trigger WHERE tgrelid=to_regclass('character_adventure_road_nodes')
                    AND tgname='character_asset_version' AND NOT tgisinternal)
                AND EXISTS(SELECT 1 FROM pg_trigger WHERE tgrelid=to_regclass('character_quest_disabled_missions')
                    AND tgname='character_asset_version' AND NOT tgisinternal)
                AND EXISTS(SELECT 1 FROM pg_trigger WHERE tgrelid=to_regclass('character_quest_revive_points')
                    AND tgname='character_asset_version' AND NOT tgisinternal)
                AND EXISTS(SELECT 1 FROM pg_trigger WHERE tgrelid=to_regclass('characters')
                    AND tgname='character_asset_version' AND NOT tgisinternal)
                AND EXISTS(SELECT 1 FROM pg_trigger WHERE tgrelid=to_regclass('character_item_recoveries')
                    AND tgname='character_asset_version' AND NOT tgisinternal)
                AND EXISTS(SELECT 1 FROM pg_trigger WHERE tgrelid=to_regclass('character_item_cooldowns')
                    AND tgname='character_asset_version' AND NOT tgisinternal)
                AND EXISTS(SELECT 1 FROM pg_attribute WHERE attrelid=to_regclass('character_item_scene_events')
                    AND attname='source_token' AND NOT attisdropped)
                AND EXISTS(SELECT 1 FROM pg_attribute WHERE attrelid=to_regclass('character_scene_transfers')
                    AND attname='source_token' AND NOT attisdropped)
                AND EXISTS(SELECT 1 FROM pg_attribute WHERE attrelid=to_regclass('character_scene_transfers')
                    AND attname='arrived' AND NOT attisdropped)
                AND to_regclass('ux_character_item_scene_events_source') IS NOT NULL
                AND to_regclass('ux_character_scene_transfers_source') IS NOT NULL
                AND to_regclass('ux_character_quest_scene_events_source') IS NOT NULL
                AND EXISTS(SELECT 1 FROM pg_attribute WHERE attrelid=to_regclass('character_quest_scene_events')
                    AND attname='source_token' AND NOT attisdropped)
                AND to_regclass('character_scene_event_progress') IS NOT NULL
                AND to_regclass('character_scene_event_pending') IS NOT NULL
                AND to_regclass('ix_character_scene_event_progress_pending') IS NOT NULL
                AND to_regclass('character_scene_event_sources') IS NOT NULL
                AND to_regclass('character_scene_event_retirements') IS NOT NULL
                AND to_regclass('ix_character_scene_event_sources_dispatch') IS NOT NULL
                AND to_regclass('ix_character_scene_event_retirements_recent') IS NOT NULL
                AND NOT EXISTS (
                    SELECT 1 FROM (VALUES ('character_quests'),('character_quest_objectives'),('character_quest_event_receipts'),
                        ('character_quest_scene_events'),('character_scene_transfers'),('character_hotbar_slots'),('strengthening_operations'),
                        ('character_item_scene_events'),('character_scene_buffs'),('character_scene_event_progress'),
                        ('character_scene_event_pending'),('character_scene_event_sources'),
                        ('character_scene_event_retirements')) required(table_name)
                    WHERE NOT EXISTS (SELECT 1 FROM pg_trigger WHERE tgrelid=to_regclass(required.table_name)
                        AND tgname='character_asset_version' AND NOT tgisinternal));
            """;
        return Convert.ToInt64(command.ExecuteScalar()) == 1;
    }
}
