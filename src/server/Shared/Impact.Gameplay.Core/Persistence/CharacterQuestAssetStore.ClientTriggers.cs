using Impact.Map.Runtime;
using Impact.Persistence.Contracts;

namespace Impact.Server.Persistence;

public static partial class CharacterQuestAssetStore
{
    internal static string? EncodePendingClientTrigger(SceneClientTriggerPending? pending)
    {
        if (pending is null) return null;
        pending.Validate();
        return System.Text.Encoding.UTF8.GetString(ArchiveJson.Canonicalize(ArchiveJson.ToElement(pending)));
    }

    internal static SceneClientTriggerPending DecodePendingClientTrigger(string text)
    {
        using var document = System.Text.Json.JsonDocument.Parse(text);
        var pending = ArchiveJson.DeserializeValue<SceneClientTriggerPending>(document.RootElement);
        pending.Validate(); return pending;
    }

    private static SceneClientTriggerPending? LoadPendingClientTrigger(BusinessConnection db, BusinessTransaction tx, long character)
    {
        using var command = Command(db, tx, character, "SELECT pending_client_trigger FROM character_asset_state WHERE character_id=@character;");
        var value = command.ExecuteScalar();
        return value is null or DBNull ? null : DecodePendingClientTrigger((string)value);
    }

    private static void SavePendingClientTrigger(BusinessConnection db, BusinessTransaction tx, long character,
        SceneClientTriggerPending? before, SceneClientTriggerPending? after)
    {
        if (before == after) return;
        using var command = Command(db, tx, character, """
            UPDATE character_asset_state SET pending_client_trigger=@after,asset_version=asset_version+1
            WHERE character_id=@character AND COALESCE(pending_client_trigger,'')=COALESCE(@before,'');
            """);
        command.Parameters.AddWithValue("@before", (object?)EncodePendingClientTrigger(before) ?? DBNull.Value);
        command.Parameters.AddWithValue("@after", (object?)EncodePendingClientTrigger(after) ?? DBNull.Value);
        if (command.ExecuteNonQuery() != 1)
            throw new InvalidDataException("Pending native client-trigger outbox changed outside its original character asset batch.");
    }
}
