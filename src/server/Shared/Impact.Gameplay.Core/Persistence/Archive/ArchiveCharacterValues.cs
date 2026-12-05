namespace Impact.Server.Persistence.Archive;

public sealed record ArchiveSceneBuffValue(uint EffectId, ushort Level, ushort Stack,
    long ExpiresUtcMs, bool RestoreWithoutOnce, bool Removed = false);
public sealed record ArchiveFinalHealthValue(Guid Incarnation, Guid OperationId, long PersistenceEpoch,
    long Revision, uint CurrentHp, string Fingerprint);
