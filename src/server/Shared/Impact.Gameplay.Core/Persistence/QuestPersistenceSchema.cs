
namespace Impact.Server.Persistence;

// The integration owner registers this in the next BusinessDatabase migration.
// It does not change PRAGMA user_version or migrate a live database on module construction.
public static class QuestPersistenceSchema
{
    public static void Create(BusinessConnection connection, BusinessTransaction transaction)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            CREATE TABLE character_quest_objectives (
                character_id INTEGER NOT NULL,
                mission_id INTEGER NOT NULL,
                source_slot INTEGER NOT NULL CHECK(source_slot >= 0),
                count INTEGER NOT NULL CHECK(count >= 0),
                PRIMARY KEY(character_id,mission_id,source_slot),
                FOREIGN KEY(character_id,mission_id) REFERENCES character_quests(character_id,mission_id) ON DELETE CASCADE
            );
            CREATE TABLE character_quest_event_receipts (
                character_id INTEGER NOT NULL REFERENCES characters(id),
                event_kind INTEGER NOT NULL CHECK(event_kind IN (0,1)),
                source_id TEXT NOT NULL CHECK(length(source_id)=32),
                template_id INTEGER NOT NULL CHECK(template_id BETWEEN 1 AND 4294967295),
                PRIMARY KEY(character_id,event_kind,source_id)
            );
            """;
        command.ExecuteNonQuery();
    }
}
