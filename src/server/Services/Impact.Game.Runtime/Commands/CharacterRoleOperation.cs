using System.Security.Cryptography;
using System.Text.Json;

namespace Impact.Server.Runtime;

// A frozen Game ingress value. The executor remains a local application adapter;
// this envelope is never a callback/transaction to another service. Its request
// hash identifies this ingress value only, not a durable Archive batch or order.
public sealed class CharacterRoleOperation
{
    private const int MaximumPayloadBytes = 1024 * 1024;
    private readonly byte[] payload;

    public OwnerKey Owner { get; }
    public long ExpectedOwnerEpoch { get; }
    public Guid CommandId { get; }
    public Guid TraceId { get; }
    public CommandSourceIdentity Source { get; }
    public CommandDescriptor Descriptor { get; }
    public CharacterCommandAccess Access { get; }
    public CommandSceneIdentity? Scene { get; }
    public long RetainedBytes { get; }
    public string RequestHash { get; }

    // A caller receives a copy, so a later mutation cannot change an admitted
    // payload while retaining its identity/hash.
    public byte[] CopyPayload() => payload.ToArray();

    private CharacterRoleOperation(OwnerKey owner, long expectedOwnerEpoch, Guid commandId, Guid traceId,
        CommandSourceIdentity source, CommandDescriptor descriptor, CharacterCommandAccess access,
        CommandSceneIdentity? scene, byte[] payload, long retainedBytes, string requestHash)
    {
        Owner = owner; ExpectedOwnerEpoch = expectedOwnerEpoch; CommandId = commandId; TraceId = traceId;
        Source = source; Descriptor = descriptor; Access = access; Scene = scene;
        this.payload = payload; RetainedBytes = retainedBytes; RequestHash = requestHash;
    }

    public static CharacterRoleOperation Capture<T>(long account, long character, string kind, T value,
        CommandSourceIdentity? source = null, long retainedBytes = 4096, bool storageLane = false,
        CharacterCommandAccess? access = null, CommandSceneIdentity? scene = null,
        CommandPersistencePolicy? persistence = null, long expectedOwnerEpoch = 0)
    {
        var owner = new OwnerKey(account, character);
        if (expectedOwnerEpoch < 0 || retainedBytes < 1)
            throw new ArgumentOutOfRangeException(nameof(expectedOwnerEpoch));
        source ??= new CommandSourceIdentity(kind);
        access ??= CharacterCommandAccess.Legacy;
        var policy = persistence ?? ((access.Writes & CommandDomain.Assets) == 0
            ? CommandPersistencePolicy.MemoryOnly : CommandPersistencePolicy.DeferredSave);
        var descriptor = new CommandDescriptor(kind, access.SceneOwned
                ? CommandOwnerKind.CharacterAndScene : CommandOwnerKind.Character,
            access.Reads, access.Writes, access.Qualifications, policy,
            executionLane: storageLane ? CommandExecutionLane.LegacyStorage : CommandExecutionLane.Cpu);
        if (access.SceneOwned && scene is null)
            throw new ArgumentException("A scene-owned ingress requires its actual actor lease/incarnation.", nameof(scene));
        var frozen = JsonSerializer.SerializeToUtf8Bytes(value);
        if (frozen.Length > MaximumPayloadBytes)
            throw new InvalidDataException("The Game role ingress payload exceeds its retained value budget.");
        var identity = JsonSerializer.SerializeToUtf8Bytes(new
        {
            Format = 1, Owner = owner, ExpectedOwnerEpoch = expectedOwnerEpoch,
            Source = source, Descriptor = descriptor, Scene = scene,
            PayloadHash = Convert.ToHexString(SHA256.HashData(frozen))
        });
        return new(owner, expectedOwnerEpoch, Guid.NewGuid(), Guid.NewGuid(), source, descriptor, access, scene,
            frozen, checked(retainedBytes + frozen.Length), Convert.ToHexString(SHA256.HashData(identity)));
    }
}
