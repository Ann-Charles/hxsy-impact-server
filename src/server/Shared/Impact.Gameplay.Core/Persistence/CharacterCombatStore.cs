using System.Text.Json;
using Impact.Server.Domain;

namespace Impact.Server.Persistence;

public sealed record CharacterDamageCommit(CharacterInitialProfile Before,
    CharacterInitialProfile After, uint ActualDamage, uint PersistedBeforeHp);

// Compatibility/offline HP transactions. Online health is owned by the leased
// scene; only the explicit final checkpoint may persist it.
public sealed partial class CharacterCombatStore(BusinessDatabaseTarget databasePath)
{
    public ScenePersistedHealth<bool> CommitRuntimeSceneDamage(long accountId, long characterId,
        SharedSceneActor actor, uint requestedAfterHp)
    {
        if (requestedAfterHp > actor.CurrentHp)
            throw new ArgumentOutOfRangeException(nameof(requestedAfterHp));
        return CommitRuntimeSceneHealth(accountId, characterId, actor, requestedAfterHp);
    }

    public ScenePersistedHealth<bool> CommitRuntimeSceneHealth(long accountId, long characterId,
        SharedSceneActor actor, uint requestedAfterHp)
    {
        var health = PlayerRuntimeHealth.FromActor(actor);
        if (actor.CombatCache is not { } cache)
            throw new InvalidDataException("runtime-health-persisted-combat-cache-unavailable");
        return CommitHealth(accountId, characterId, health.CurrentHp, health.MaxHp, requestedAfterHp,
            (_, after, _) => new ScenePersistedHealth<bool>(true, after.CurrentHp, health.MaxHp), cache, health.CommittedMaxHp);
    }

    public CharacterDamageCommit CommitDamage(long accountId, long characterId,
        uint authoritativeCurrentHp, uint authoritativeMaxHp, uint requestedAfterHp)
        => CommitDamage(accountId, characterId, authoritativeCurrentHp, authoritativeMaxHp, requestedAfterHp,
            static result => result);

    public ScenePersistedHealth<bool> CommitSceneDamage(long accountId, long characterId,
        uint authoritativeCurrentHp, uint authoritativeMaxHp, uint requestedAfterHp,
        PlayerCombatCacheSnapshot expectedCache)
        => CommitDamage(accountId, characterId, authoritativeCurrentHp, authoritativeMaxHp, requestedAfterHp,
            static result => new ScenePersistedHealth<bool>(true, result.After.CurrentHp,
                result.After.MaxHp, result.After), expectedCache);

    private T CommitDamage<T>(long accountId, long characterId,
        uint authoritativeCurrentHp, uint authoritativeMaxHp, uint requestedAfterHp,
        Func<CharacterDamageCommit, T> buildReceipt, PlayerCombatCacheSnapshot? expectedCache = null,
        uint? committedMaxHp = null)
    {
        if (authoritativeMaxHp == 0 || requestedAfterHp > authoritativeCurrentHp)
            throw new ArgumentOutOfRangeException(nameof(requestedAfterHp));
        return CommitHealth(accountId, characterId, authoritativeCurrentHp, authoritativeMaxHp, requestedAfterHp,
            (before, after, persistedBeforeHp) => buildReceipt(new(before, after,
                authoritativeCurrentHp - requestedAfterHp, persistedBeforeHp)), expectedCache, committedMaxHp);
    }

    private T CommitHealth<T>(long accountId, long characterId,
        uint authoritativeCurrentHp, uint authoritativeMaxHp, uint requestedAfterHp,
        Func<CharacterInitialProfile, CharacterInitialProfile, uint, T> buildReceipt,
        PlayerCombatCacheSnapshot? expectedCache = null, uint? committedMaxHp = null)
    {
        if (authoritativeMaxHp == 0 || requestedAfterHp > authoritativeMaxHp)
            throw new ArgumentOutOfRangeException(nameof(requestedAfterHp));
        if (databasePath.RuntimeHealth.IsTracked(characterId))
            throw new InvalidOperationException("Online HP must use the leased scene and final checkpoint.");
        using var connection = BusinessDatabase.OpenForCharacter(databasePath, characterId);
        using var transaction = connection.BeginTransaction(deferred: false);
        var receipt = CommitHealth(connection, transaction, accountId, characterId, authoritativeCurrentHp,
            authoritativeMaxHp, requestedAfterHp, buildReceipt, expectedCache, committedMaxHp);
        transaction.Commit();
        return receipt;
    }

    private static T CommitHealth<T>(BusinessConnection connection, BusinessTransaction transaction,
        long accountId, long characterId, uint authoritativeCurrentHp, uint authoritativeMaxHp,
        uint requestedAfterHp, Func<CharacterInitialProfile, CharacterInitialProfile, uint, T> buildReceipt,
        PlayerCombatCacheSnapshot? expectedCache = null, uint? committedMaxHp = null)
    {
        if (authoritativeMaxHp == 0 || requestedAfterHp > authoritativeMaxHp)
            throw new ArgumentOutOfRangeException(nameof(requestedAfterHp));
        if (connection.Target?.RuntimeHealth.CanWriteCurrentHp(characterId) == false)
            throw new InvalidOperationException("Online HP cannot be committed by a compatibility transaction.");
        BusinessDatabase.RequireOwner(connection, transaction, accountId, characterId);
        using var select = connection.CreateCommand();
        select.Transaction = transaction;
        select.CommandText = "SELECT profile_json FROM character_profile_snapshots WHERE character_id=@id;";
        select.Parameters.AddWithValue("@id", characterId);
        var json = select.ExecuteScalar() as string
            ?? throw new InvalidDataException("Character progress is not initialized.");
        CharacterInitialProfile stored;
        try
        {
            stored = JsonSerializer.Deserialize<CharacterInitialProfile>(json)
                ?? throw new InvalidDataException("Invalid character progress.");
        }
        catch (JsonException error)
        {
            throw new InvalidDataException("Invalid character progress JSON.", error);
        }
        stored = CharacterCurrencyStore.Hydrate(connection, transaction, characterId, stored);
        // A profile-bearing scene receipt requires a positive level. Reject
        // invalid progress before writing HP or committing the transaction.
        if (stored.Level == 0)
            throw new InvalidDataException("Persisted combat profile requires a positive level.");
        if (stored.MaxHp != (committedMaxHp ?? authoritativeMaxHp))
            throw new InvalidDataException("Persisted MaxHp differs from the authoritative attack target.");
        if (connection.Target?.RuntimeHealth.IsTracked(characterId) != true && committedMaxHp is not null
            && Math.Min(stored.CurrentHp, authoritativeMaxHp) != authoritativeCurrentHp)
            throw new InvalidDataException("Persisted HP differs from the offline compatibility target.");
        if (expectedCache is not null && (!PlayerCombatCacheSnapshot.TryCreate(stored, out var actualCache)
            || actualCache != expectedCache))
            throw new InvalidDataException("Persisted combat attributes differ from the qualified attack target.");
        var before = stored with { CurrentHp = authoritativeCurrentHp };
        var after = before with { CurrentHp = requestedAfterHp };
        // Construct every scene result before the durable commit. Returning it
        // cannot allocate a new profile/receipt after SQLite has changed HP.
        var receipt = buildReceipt(before, after, stored.CurrentHp);
        CharacterProfilePersistence.Patch(connection, transaction, characterId,
            new Dictionary<string, object?> { [nameof(CharacterInitialProfile.CurrentHp)] = requestedAfterHp });
        return receipt;
    }
}
