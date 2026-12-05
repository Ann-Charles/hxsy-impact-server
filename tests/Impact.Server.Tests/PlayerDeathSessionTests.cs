using System.Buffers.Binary;
using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static partial class PlayerTargetSkillSessionTests
{
    internal static async Task VerifyDeadPlayerInputsOnly()
    {
        var before = ReferenceHash();
        var resources = new ClientResourceCatalog(Canonical, GameHash, IndexHash);
        var map = new ClientSceneCatalog(Canonical, GameHash, IndexHash).GetMap(2)!;
        var fixture = new Fixture(resources, map, equip: true);
        await using var wire = await Transport.Open(fixture);
        await wire.Enter();
        var lease = fixture.Fury!.OwnLease;
        await wire.Request(new PacketWriter(JumpRequests.RelativeHeightMessage).U32(0).Build());
        await wire.Request(Jump()); var alive = await wire.Drain();
        Require(alive.Any(packet => Id(packet) == JumpPackets.AirMotionMessage), "Live player jump baseline failed.");
        var position = fixture.World.Snapshot().Actors.Single(actor => actor.ActorId == lease.ActorId).Position;
        Require(fixture.World.TryCommitPlayerHealth(lease,
            actor => new ScenePersistedHealth<bool>(true, 0, actor.MaxHp), out var fatal) && fatal.Change.Death is not null,
            "Isolated dead-input fixture failed to commit HP0.");
        await wire.Refresh(); var died = await wire.Drain();
        var flags = died.Single(packet => Id(packet) == ActorStatePackets.ControlFlagsMessage);
        Require(BinaryPrimitives.ReadUInt32LittleEndian(flags.AsSpan(6))
                == ((fixture.Progress.GetOrCreate(fixture.Character).ActorFlags & ~ActorStatePackets.LoadingInputBlockedFlag) | 1)
            && died.Count(packet => Id(packet) == PlayerDeathPackets.Message) == 1,
            "Session death overwrote unrelated ready flags or omitted its UI notification.");
        await wire.Request(new PacketWriter(MovementRequests.MoveMessage).U32(Bits(position.X + 50)).U32(Bits(position.Y + 50))
            .U32(Bits(position.X + 60)).U32(Bits(position.Y + 60)).U16(0).U16(0).U16(0).U32(0).Build());
        var movement = await wire.Drain();
        Require(movement.Select(Id).SequenceEqual(new ushort[] { MovementPackets.PositionAcknowledgementMessage, SceneEntityPackets.MoveMessage }),
            "Dead movement did not drain pending ACK and correct its native goal.");
        var ack = new PacketReader(movement[0]);
        ack.U16();
        Require(ack.U32() == lease.ActorId && BitConverter.UInt32BitsToSingle(ack.U32()) == position.X
            && BitConverter.UInt32BitsToSingle(ack.U32()) == position.Y,
            "Dead movement acknowledged fabricated client coordinates.");
        ack.End();
        Require(fixture.World.Snapshot().Actors.Single(actor => actor.ActorId == lease.ActorId).Position == position,
            "Dead movement changed scene position.");
        await Task.Delay(TimeSpan.FromMilliseconds(950)); // The successful ordinary flight has landed.
        await wire.Request(new PacketWriter(JumpRequests.RelativeHeightMessage).U32(0).Build());
        await wire.Request(Jump()); var jump = await wire.Drain();
        Require(jump.Count == 1 && Id(jump[0]) == RequestFailurePackets.FailureMessage,
            "Dead player started jump animation or physics.");
        await RejectOrdinaryWithoutConsumption(fixture, wire);
        await RejectWithoutConsumption(fixture, wire, 51501, fixture.TargetActorId);
        Require(before.SequenceEqual(ReferenceHash()), "Death input tests wrote current reference data.");
        Console.WriteLine("PASS death Session: preserved flags, native UI, authoritative ACK/Stop, no jump/ordinary/skill/wear.");

        static byte[] Jump() => new PacketWriter(JumpRequests.ActionMessage).U16(JumpRequests.GroundJumpSkill)
            .U32(0).U16(0).Build();
        static uint Bits(float value) => BitConverter.SingleToUInt32Bits(value);
    }
}
