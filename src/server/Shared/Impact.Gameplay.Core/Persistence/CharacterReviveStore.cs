using System.Text.Json;
using Impact.Server.Domain;
using Impact.Server.Persistence.Archive;

namespace Impact.Server.Persistence;

public sealed record CharacterReviveCommit(CharacterInitialProfile Profile, CharacterLocation Location,
    IReadOnlyList<uint> RemovedItemEffects);

// No reward, payment or inventory consumption belongs to ordinary safe-point revival.
// Online callers retain the exact scene gate; login calls precede scene registration.
public sealed class CharacterReviveStore(BusinessDatabaseTarget databasePath)
{
    public CharacterReviveCommit Commit(long accountId, long characterId, uint expectedMaxHp,
        PlayerRevivePoint point, long instanceId, long nowUtcMs)
    {
        var location = new CharacterLocation(point.MapClientId, point.SceneKey, instanceId, point.Position, nowUtcMs);
        location.Validate();
        if (databasePath.IsArchive)
            return ArchiveMemoryOperation.Run(databasePath, accountId, characterId, () =>
            {
                if (databasePath.RuntimeHealth.IsTracked(characterId))
                    throw new InvalidDataException("Online revival requires the exact scene lease and shared memory commit.");
                var priorLocation = new CharacterLocationStore(databasePath).Get(accountId, characterId);
                if (priorLocation?.UpdatedUtcMs > nowUtcMs)
                    throw new InvalidDataException("Revive cannot overwrite a newer location checkpoint.");
                return databasePath.Assets!.Mutate(accountId, characterId, source =>
                {
                    var memoryProfile = source.State.Profile;
                    if (memoryProfile.CurrentHp != 0 || memoryProfile.MaxHp == 0 || memoryProfile.MaxHp != expectedMaxHp || memoryProfile.Level == 0)
                        throw new InvalidDataException("Revive requires the current dead memory profile.");
                    memoryProfile = memoryProfile with { CurrentHp = 1, ActorFlags = memoryProfile.ActorFlags & ~1u };
                    var removedEffects = source.State.Recovery.Effects.Select(e => e.EffectId).Distinct().ToArray();
                    var result = new CharacterReviveCommit(memoryProfile, location, removedEffects);
                    return new CharacterAssetMutation<CharacterReviveCommit>(source.State.Inventory, memoryProfile, result)
                    { Recovery = source.State.Recovery with { Effects = [] }, Location = location };
                });
            });
        using var db = BusinessDatabase.OpenForCharacter(databasePath, characterId);
        using var tx = db.BeginTransaction(deferred: false);
        BusinessDatabase.RequireOwner(db, tx, accountId, characterId);
        using var read = Command(db, tx, characterId,
            "SELECT profile_json FROM character_profile_snapshots WHERE character_id=@character;");
        var stored = JsonSerializer.Deserialize<CharacterInitialProfile>(read.ExecuteScalar() as string
            ?? throw new InvalidDataException("Revive progress is not initialized."))
            ?? throw new InvalidDataException("Invalid revive progress.");
        stored = CharacterCurrencyStore.Hydrate(db, tx, characterId, stored);
        if (stored.CurrentHp != 0 || stored.MaxHp == 0 || stored.MaxHp != expectedMaxHp || stored.Level == 0)
            throw new InvalidDataException("Revive requires the current persisted dead profile.");
        using var time = Command(db, tx, characterId,
            "SELECT updated_utc_ms FROM character_locations WHERE character_id=@character;");
        if (time.ExecuteScalar() is long checkpoint && checkpoint > nowUtcMs)
            throw new InvalidDataException("Revive cannot overwrite a newer location checkpoint.");
        using var effects = Command(db, tx, characterId,
            "SELECT DISTINCT effect_id FROM character_item_recoveries WHERE character_id=@character;");
        var removed = new List<uint>();
        using (var reader = effects.ExecuteReader())
            while (reader.Read()) removed.Add(checked((uint)reader.GetInt64(0)));
        var profile = stored with { CurrentHp = 1, ActorFlags = stored.ActorFlags & ~1u };
        var receipt = new CharacterReviveCommit(profile, location, Array.AsReadOnly(removed.ToArray()));
        CharacterProfilePersistence.Patch(db, tx, characterId, new Dictionary<string, object?>
        {
            [nameof(CharacterInitialProfile.CurrentHp)] = 1u,
            [nameof(CharacterInitialProfile.ActorFlags)] = profile.ActorFlags
        });
        using var save = Command(db, tx, characterId, """
            INSERT INTO character_locations(character_id,map_client_id,scene_key,instance_id,position_x,position_y,updated_utc_ms)
            VALUES(@character,@map,@scene,@instance,@x,@y,@time)
            ON CONFLICT(character_id) DO UPDATE SET map_client_id=excluded.map_client_id,
                scene_key=excluded.scene_key,instance_id=excluded.instance_id,
                position_x=excluded.position_x,position_y=excluded.position_y,updated_utc_ms=excluded.updated_utc_ms;
            """);
        save.Parameters.AddWithValue("@map", location.MapClientId);
        save.Parameters.AddWithValue("@scene", location.SceneKey);
        save.Parameters.AddWithValue("@instance", instanceId);
        save.Parameters.AddWithValue("@x", (double)location.Position.X);
        save.Parameters.AddWithValue("@y", (double)location.Position.Y);
        save.Parameters.AddWithValue("@time", nowUtcMs);
        save.ExecuteNonQuery();
        // Local death policy: remaining ordinary recovery buffs do not survive revival.
        using var clear = Command(db, tx, characterId,
            "DELETE FROM character_item_recoveries WHERE character_id=@character;");
        clear.ExecuteNonQuery();
        tx.Commit();
        return receipt;
    }

    private static BusinessCommand Command(BusinessConnection db, BusinessTransaction tx, long characterId, string sql)
    {
        var result = db.CreateCommand();
        result.Transaction = tx;
        result.CommandText = sql;
        result.Parameters.AddWithValue("@character", characterId);
        return result;
    }
}
