namespace Impact.Server.Domain;

// Stable value identities shared by the existing role scheduler and scene
// algorithms. They carry no live scene object or execution authorization.
public readonly record struct SceneInstanceKey(string MapId, long InstanceId = 0);
public readonly record struct ScenePlayerLease(uint ActorId, Guid Token);
