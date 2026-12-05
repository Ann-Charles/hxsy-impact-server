using Impact.Server.Domain;

namespace Impact.Server.Persistence;

internal static class FashionAbilityPersistence
{
    internal const string Schema = """
        CREATE TABLE IF NOT EXISTS character_fashion_state(
            character_id BIGINT PRIMARY KEY REFERENCES characters(id),
            selected_preset BIGINT NOT NULL DEFAULT 0 CHECK(selected_preset BETWEEN 0 AND 4),
            switch_ready_utc_ms BIGINT NOT NULL DEFAULT 0 CHECK(switch_ready_utc_ms>=0));
        CREATE TABLE IF NOT EXISTS character_fashion_abilities(
            character_id BIGINT NOT NULL REFERENCES characters(id),
            preset BIGINT NOT NULL CHECK(preset BETWEEN 0 AND 4),
            part BIGINT NOT NULL CHECK(part BETWEEN 31 AND 35),
            tier BIGINT NOT NULL CHECK(tier BETWEEN 0 AND 2),
            combo_id BIGINT NOT NULL DEFAULT 0 CHECK(combo_id BETWEEN 0 AND 65535),
            pending_combo_id BIGINT NOT NULL DEFAULT 0 CHECK(pending_combo_id BETWEEN 0 AND 65535),
            PRIMARY KEY(character_id,preset,part,tier));
        """;

    internal static FashionAbilityState Read(BusinessConnection db, BusinessTransaction? tx, long id)
    {
        using var command = db.CreateCommand(); command.Transaction = tx;
        command.CommandText = """
            SELECT s.selected_preset,s.switch_ready_utc_ms,a.preset,a.part,a.tier,a.combo_id,a.pending_combo_id
            FROM character_fashion_state s LEFT JOIN character_fashion_abilities a ON a.character_id=s.character_id
            WHERE s.character_id=@id ORDER BY a.preset,a.part,a.tier;
            """;
        command.Parameters.AddWithValue("@id", id);
        using var reader = command.ExecuteReader();
        ushort selected = 0; long ready = 0;
        var entries = new List<FashionAbility>();
        while (reader.Read())
        {
            selected = checked((ushort)reader.GetInt64(0)); ready = reader.GetInt64(1);
            if (!reader.IsDBNull(2)) entries.Add(new(checked((ushort)reader.GetInt64(2)), checked((ushort)reader.GetInt64(3)),
                checked((ushort)reader.GetInt64(4)), checked((uint)reader.GetInt64(5)), checked((ushort)reader.GetInt64(6))));
        }
        return new FashionAbilityState { SelectedPreset = selected, SwitchReadyUtcMs = ready, Entries = entries }.Freeze();
    }

    internal static void Write(BusinessConnection db, BusinessTransaction tx, long id, FashionAbilityState state)
    {
        state.Validate(); tx.LockCharacter(id);
        using var command = db.CreateCommand(); command.Transaction = tx;
        command.CommandText = """
            INSERT INTO character_fashion_state(character_id,selected_preset,switch_ready_utc_ms) VALUES(@id,@selected,@ready)
            ON CONFLICT(character_id) DO UPDATE SET selected_preset=excluded.selected_preset,switch_ready_utc_ms=excluded.switch_ready_utc_ms;
            DELETE FROM character_fashion_abilities WHERE character_id=@id;
            """;
        command.Parameters.AddWithValue("@id", id); command.Parameters.AddWithValue("@selected", (long)state.SelectedPreset);
        command.Parameters.AddWithValue("@ready", state.SwitchReadyUtcMs); command.ExecuteNonQuery();
        foreach (var entry in state.Entries)
        {
            using var insert = db.CreateCommand(); insert.Transaction = tx;
            insert.CommandText = "INSERT INTO character_fashion_abilities(character_id,preset,part,tier,combo_id,pending_combo_id) VALUES(@id,@preset,@part,@tier,@combo,@pending);";
            insert.Parameters.AddWithValue("@id", id); insert.Parameters.AddWithValue("@preset", (long)entry.Preset);
            insert.Parameters.AddWithValue("@part", (long)entry.Part); insert.Parameters.AddWithValue("@tier", (long)entry.Tier);
            insert.Parameters.AddWithValue("@combo", (long)entry.ComboId); insert.Parameters.AddWithValue("@pending", (long)entry.PendingComboId);
            insert.ExecuteNonQuery();
        }
    }
}
