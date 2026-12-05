using System.Text.Json;
using Impact.Server.Domain;

namespace Impact.Server.Persistence;

// Only called under the online scene health gate. GM changes HP, never rebuilds attributes.
public sealed class GmHealthStore(BusinessDatabaseTarget databasePath)
{
    public ScenePersistedHealth<CharacterInitialProfile> Set(long accountId, long characterId,
        uint expectedHp, uint expectedMaxHp, uint hp, PlayerRuntimeHealth? runtimeHealth = null)
    {
        if (expectedMaxHp == 0 || hp > expectedMaxHp) throw new ArgumentOutOfRangeException(nameof(hp));
        using var connection = BusinessDatabase.OpenForCharacter(databasePath, characterId);
        using var transaction = connection.BeginTransaction(deferred: false);
        BusinessDatabase.RequireOwner(connection, transaction, accountId, characterId);
        using var select = connection.CreateCommand();
        select.Transaction = transaction;
        select.CommandText = "SELECT profile_json FROM character_profile_snapshots WHERE character_id=@id;";
        select.Parameters.AddWithValue("@id", characterId);
        var stored = JsonSerializer.Deserialize<CharacterInitialProfile>(select.ExecuteScalar() as string
            ?? throw new InvalidDataException("Character progress is not initialized."))
            ?? throw new InvalidDataException("Invalid character progress.");
        stored = CharacterCurrencyStore.Hydrate(connection, transaction, characterId, stored);
        if (runtimeHealth is not null)
        {
            if (runtimeHealth.CurrentHp != expectedHp || runtimeHealth.MaxHp != expectedMaxHp)
                throw new InvalidDataException("runtime-health-GM-context-mismatch");
            stored = runtimeHealth.Project(stored);
        }
        if (stored.Level == 0 || stored.CurrentHp != expectedHp || stored.MaxHp != expectedMaxHp)
            throw new InvalidDataException("Persisted HP differs from the online scene; no GM write was made.");
        var after = stored with { CurrentHp = hp };
        // Construct the receipt before committing; null CommittedProfile retains scene attribute caches.
        var receipt = new ScenePersistedHealth<CharacterInitialProfile>(after, hp, expectedMaxHp);
        CharacterProfilePersistence.Patch(connection, transaction, characterId,
            new Dictionary<string, object?> { [nameof(CharacterInitialProfile.CurrentHp)] = hp });
        transaction.Commit();
        return receipt;
    }
}
