using System.Buffers.Binary;
using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Protocol;

internal static partial class MapRuntimeProductionRetirementTests
{
    // Real shared HP and the public view publication boundary; no timers, PG,
    // potion-ID exceptions or nominal-healing inference participate here.
    internal static async Task RecoveryPublication()
    {
        await VerifyExpiredCommittedRecovery();
        var scene = ZoneSceneRuntime.CreateSharedScene(null);
        var lease = scene.World.RegisterPlayer(901, 901, new(0, 0), 17, 100);
        await using var view = new ZoneSceneRuntime(scene, lease, effectNames: _ => "qualified fixture recovery");
        var output = new MemoryOutput();
        var marker = new PacketWriter(50000).U16(1).Build();
        Require(scene.World.TryChangePlayerHealth(lease, _ => 67, out var healed)
            && healed is { BeforeHp: 17, AfterHp: 67 }, "Actual scene recovery did not commit its capped HP result.");
        var profile = CharacterInitialProfile.Create(4) with { CurrentHp = 67, MaxHp = 100 };
        byte[][]? group = null;
        await view.EnqueueCommittedResultAsync(profile, [marker], frames => group = frames.Select(frame => frame.ToArray()).ToArray(),
            [new(35001, 1, 50)]);
        Require(group is { Length: 4 } && Message(group[0]) == ActorStatePackets.PropertyDeltaMessage
            && BinaryPrimitives.ReadUInt32LittleEndian(group[0].AsSpan(2)) == lease.ActorId
            && BinaryPrimitives.ReadInt32LittleEndian(group[0].AsSpan(8)) == 50
            && group[1].AsSpan().SequenceEqual(marker)
            && Message(group[2]) == HealingPackets.RecoveryPresentationMessage
            && group[2].AsSpan().SequenceEqual(HealingPackets.HpRecovery(lease.ActorId, 50)),
            "Committed recovery lost HP-before-presentation order or used nominal/doubled healing.");
        await view.RefreshAsync(output, CancellationToken.None);
        Require(!output.Frames.Any(packet => OwnHp(packet, lease.ActorId)),
            "The next ordinary scene refresh emitted the already admitted recovery HP a second time.");

        output.Frames.Clear();
        Require(scene.World.TryChangePlayerHealth(lease, _ => 100, out var capped)
            && capped is { BeforeHp: 67, AfterHp: 100 }, "Actual capped recovery was not committed.");
        profile = profile with { CurrentHp = 100 };
        var rejected = false;
        try
        {
            await view.EnqueueCommittedResultAsync(profile, [], _ => throw new IOException("fixture local enqueue refused"),
                [new(35001, 2, 33)]);
        }
        catch (IOException) { rejected = true; }
        Require(rejected, "The fixture did not exercise local publication refusal.");
        group = null;
        await view.EnqueueCommittedResultAsync(profile, [], frames => group = frames.Select(frame => frame.ToArray()).ToArray(),
            [new(35001, 2, 33)]);
        Require(group is { Length: 3 } && OwnHp(group[0], lease.ActorId)
            && BinaryPrimitives.ReadInt32LittleEndian(group[0].AsSpan(8)) == 33
            && group[1].AsSpan().SequenceEqual(HealingPackets.HpRecovery(lease.ActorId, 33)),
            "Failed local admission advanced the baseline or capped recovery displayed a nominal amount.");
        group = null;
        await view.EnqueueCommittedResultAsync(profile, [], frames => group = frames.ToArray(), [new(35001, 1, 0)]);
        Require(group is { Length: 0 }, "A full-health zero-restoration tick fabricated HP or green recovery.");
        await view.RefreshAsync(output, CancellationToken.None);
        Require(!output.Frames.Any(packet => OwnHp(packet, lease.ActorId)),
            "Capped/zero recovery caused a second relative HP application.");

        static ushort Message(byte[] packet) => BinaryPrimitives.ReadUInt16LittleEndian(packet);
        static bool OwnHp(byte[] packet, uint actor) => packet.Length == 12
            && Message(packet) == ActorStatePackets.PropertyDeltaMessage
            && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)) == actor
            && BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(6)) == ActorStatePackets.CurrentHpProperty;
    }
}
