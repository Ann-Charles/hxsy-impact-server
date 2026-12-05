using Impact.Persistence.Contracts;
using Impact.Server.Domain;

namespace Impact.Server.Persistence;

public sealed partial class EidolonStore
{
    public EidolonSnapshot Get(long accountId, long characterId, long nowUtcMs)
        => databasePath.Archive is { } remote
            ? remote.Invoke<EidolonSnapshot>(ArchiveBusinessOperation.EidolonRead, new { nowUtcMs }, accountId, characterId)
            : GetLocal(accountId, characterId, nowUtcMs);

    public EidolonItemResult Acquire(long accountId, long characterId, InventorySlot source, uint expectedItemId, long nowUtcMs)
        => databasePath.Archive is { } remote
            ? remote.Invoke<EidolonItemResult>(ArchiveBusinessOperation.EidolonAcquirePrepared,
                new { source, expectedItemId, nowUtcMs }, accountId, characterId)
            : AcquireLocal(accountId, characterId, source, expectedItemId, nowUtcMs);

    public EidolonSnapshot SetTeam(long accountId, long characterId, byte slot, uint partnerClientId, long nowUtcMs)
        => databasePath.Archive is { } remote
            ? remote.Invoke<EidolonSnapshot>(ArchiveBusinessOperation.EidolonTeam,
                new { slot, partnerClientId, nowUtcMs }, accountId, characterId)
            : SetTeamLocal(accountId, characterId, slot, partnerClientId, nowUtcMs);

    public EidolonSnapshot Summon(long accountId, long characterId, byte slot, Guid sessionId, long nowUtcMs)
        => databasePath.Archive is { } remote
            ? remote.Invoke<EidolonSnapshot>(ArchiveBusinessOperation.EidolonSummon,
                new { slot, sessionId, nowUtcMs }, accountId, characterId)
            : SummonLocal(accountId, characterId, slot, sessionId, nowUtcMs);

    public EidolonSnapshot Recall(long accountId, long characterId, Guid sessionId, long nowUtcMs)
        => databasePath.Archive is { } remote
            ? remote.Invoke<EidolonSnapshot>(ArchiveBusinessOperation.EidolonRecall,
                new { sessionId, nowUtcMs }, accountId, characterId)
            : RecallLocal(accountId, characterId, sessionId, nowUtcMs);

    public void RenewSession(long accountId, long characterId, Guid sessionId, long nowUtcMs)
    {
        if (databasePath.Archive is { } remote)
            remote.Invoke(ArchiveBusinessOperation.EidolonRenew, new { sessionId, nowUtcMs }, accountId, characterId);
        else RenewSessionLocal(accountId, characterId, sessionId, nowUtcMs);
    }

    public EidolonItemResult BeginWash(long accountId, long characterId, uint partnerClientId,
        InventorySlot source, uint expectedItemId, Guid sessionId, long nowUtcMs)
    {
        if (databasePath.Archive is not { } remote)
            return BeginWashLocal(accountId, characterId, partnerClientId, source, expectedItemId, sessionId, nowUtcMs);
        RequireSession(sessionId);
        var definition = washes(expectedItemId) ?? throw Error(EidolonError.UnsupportedDefinition);
        if (definition.ItemId != expectedItemId || definition.Star is < 1 or > 4)
            throw Error(EidolonError.UnsupportedDefinition);
        var owned = RequireOwned(Get(accountId, characterId, nowUtcMs), partnerClientId);
        if (definition.Star > owned.Star) throw Error(EidolonError.InvalidStar);
        if (guardianRoller is null) throw Error(EidolonError.UnsupportedGuardianPool);
        var candidate = guardianRoller.Roll(owned, definition.Star);
        if (candidate == 0) throw Error(EidolonError.InvalidCandidate);
        var operationId = Guid.NewGuid();
        return remote.Invoke<EidolonItemResult>(ArchiveBusinessOperation.EidolonWashPrepared,
            new { partnerClientId, source, expectedItemId, sessionId, nowUtcMs, candidate, operationId }, accountId, characterId);
    }

    public EidolonSnapshot FinishWash(long accountId, long characterId, Guid operationId, bool accept,
        Guid sessionId, long nowUtcMs)
        => databasePath.Archive is { } remote
            ? remote.Invoke<EidolonSnapshot>(ArchiveBusinessOperation.EidolonFinishWash,
                new { operationId, accept, sessionId, nowUtcMs }, accountId, characterId)
            : FinishWashLocal(accountId, characterId, operationId, accept, sessionId, nowUtcMs);

    public void ReleaseSession(long accountId, long characterId, Guid sessionId, long nowUtcMs)
    {
        if (databasePath.Archive is { } remote)
            remote.Invoke(ArchiveBusinessOperation.EidolonRelease, new { sessionId, nowUtcMs }, accountId, characterId);
        else ReleaseSessionLocal(accountId, characterId, sessionId, nowUtcMs);
    }
}
