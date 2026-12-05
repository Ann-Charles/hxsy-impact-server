using Impact.Server.Domain;
using Impact.Persistence.Contracts;

namespace Impact.Server.Persistence;

public sealed class CharacterLocationStore(BusinessDatabaseTarget databasePath)
{
    // BusinessDatabase applies this in schema10 alongside all other module migrations.
    internal const string Schema = """
        CREATE TABLE character_locations (
            character_id INTEGER PRIMARY KEY REFERENCES characters(id),
            map_client_id INTEGER NOT NULL CHECK(map_client_id BETWEEN 1 AND 65535),
            scene_key TEXT NOT NULL CHECK(length(scene_key) BETWEEN 1 AND 64 AND scene_key=trim(scene_key)),
            instance_id INTEGER NOT NULL CHECK(instance_id >= 0),
            position_x REAL NOT NULL,
            position_y REAL NOT NULL,
            updated_utc_ms INTEGER NOT NULL CHECK(updated_utc_ms >= 0)
        );
        PRAGMA user_version=10;
        """;

    public CharacterLocation? Get(long accountId, long characterId)
    {
        if (databasePath.Archive is { } archive)
            return archive.Invoke<CharacterLocation?>(ArchiveBusinessOperation.LocationLoad, new { }, accountId, characterId);
        using var connection = BusinessDatabase.Open(databasePath);
        using var transaction = connection.BeginTransaction(deferred: true, readOnly: true);
        BusinessDatabase.RequireOwner(connection, transaction, accountId, characterId);
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            SELECT map_client_id,scene_key,instance_id,position_x,position_y,updated_utc_ms
            FROM character_locations WHERE character_id=@id;
            """;
        command.Parameters.AddWithValue("@id", characterId);
        CharacterLocation? result = null;
        using (var reader = command.ExecuteReader())
        {
            if (reader.Read())
            {
                result = new(checked((ushort)reader.GetInt32(0)), reader.GetString(1), reader.GetInt64(2),
                    new((float)reader.GetDouble(3), (float)reader.GetDouble(4)), reader.GetInt64(5));
                result.Validate();
            }
        }
        transaction.Commit();
        return result;
    }

    // The caller captures XY from its current authenticated scene lease. Older checkpoints
    // cannot overwrite a later disconnect checkpoint if a delayed write finishes afterwards.
    public bool Save(long accountId, long characterId, CharacterLocation location)
    {
        ArgumentNullException.ThrowIfNull(location);
        location.Validate();
        if (databasePath.Archive is { } archive)
            return archive.Invoke<bool>(ArchiveBusinessOperation.LocationSave, new { location }, accountId, characterId);
        using var connection = BusinessDatabase.OpenForCharacter(databasePath, characterId);
        using var transaction = connection.BeginTransaction();
        BusinessDatabase.RequireOwner(connection, transaction, accountId, characterId);
        var saved = Save(connection, transaction, characterId, location);
        transaction.Commit();
        return saved;
    }

    internal static bool Save(BusinessConnection connection,
        BusinessTransaction transaction, long characterId, CharacterLocation location)
    {
        location.Validate();
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            INSERT INTO character_locations(character_id,map_client_id,scene_key,instance_id,position_x,position_y,updated_utc_ms)
            VALUES(@id,@map,@scene,@instance,@x,@y,@updated)
            ON CONFLICT(character_id) DO UPDATE SET
                map_client_id=excluded.map_client_id,scene_key=excluded.scene_key,instance_id=excluded.instance_id,
                position_x=excluded.position_x,position_y=excluded.position_y,updated_utc_ms=excluded.updated_utc_ms
            WHERE excluded.updated_utc_ms >= character_locations.updated_utc_ms;
            """;
        command.Parameters.AddWithValue("@id", characterId);
        command.Parameters.AddWithValue("@map", location.MapClientId);
        command.Parameters.AddWithValue("@scene", location.SceneKey);
        command.Parameters.AddWithValue("@instance", location.InstanceId);
        command.Parameters.AddWithValue("@x", (double)location.Position.X);
        command.Parameters.AddWithValue("@y", (double)location.Position.Y);
        command.Parameters.AddWithValue("@updated", location.UpdatedUtcMs);
        return command.ExecuteNonQuery() == 1;
    }
}
