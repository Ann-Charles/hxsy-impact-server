using System.Buffers.Binary;
using Impact.Server.Domain;
using Impact.Server.Protocol;

internal static class PlayerDeathRuntimeTests
{
    public static async Task Run()
    {
        await ZoneAutomaticCombatRuntimeTests.VerifyPlayerDeathOnly();
        await PlayerTargetSkillSessionTests.VerifyDeadPlayerInputsOnly();
    }
}

internal static partial class ZoneAutomaticCombatRuntimeTests
{
    internal static async Task VerifyPlayerDeathOnly()
    {
        var fixture = new Fixture(initialHp: 1);
        await using var owner = await Transport.Open(fixture.Scene, fixture.Target);
        await using var observer = await Transport.Open(fixture.Scene, fixture.Other);
        await owner.Refresh(); await observer.Refresh(); await owner.Drain(); await observer.Drain();
        fixture.Engage(); await owner.Refresh(); await observer.Refresh(); await owner.Drain(); await observer.Drain();
        Require(fixture.Scene.World.DispatchOrdinaryCombat().Started == 1, "Fatal attack failed to start.");
        await owner.Refresh(); await observer.Refresh(); await owner.Drain(); await observer.Drain();
        fixture.Clock.Advance(TimeSpan.FromMilliseconds(200));
        Require(fixture.Scene.World.DispatchOrdinaryCombat().CommittedCuts == 1 && fixture.PersistenceCalls == 1,
            "Fatal attack did not persist exactly one cut.");
        var player = fixture.Scene.World.Snapshot().Actors.Single(actor => actor.ActorId == fixture.Target.ActorId);
        Require(!player.IsAlive && player.Death is { } death && death.KillerActorId == fixture.Monster,
            "Authoritative player death lost its killer or exact transition.");
        await owner.Refresh(); await observer.Refresh();
        var packets = (await owner.Drain()).Where(packet => Id(packet) == OrdinaryMeleePackets.Message
            || packet.Length >= 6 && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)) == fixture.Target.ActorId).ToArray();
        Require(packets.Select(Id).SequenceEqual(new ushort[] { ActorStatePackets.PropertyDeltaMessage,
            OrdinaryMeleePackets.Message, SceneEntityPackets.MoveMessage,
            ActorStatePackets.ControlFlagsMessage, PlayerDeathPackets.Message }),
            "Fatal player HP/result/Stop/flags/death UI ordering changed.");
        Hp(packets[0], fixture.Target.ActorId, -1);
        Require(BinaryPrimitives.ReadUInt32LittleEndian(packets[3].AsSpan(6)) == 1,
            "The own player never entered native dead flags.");
        var notification = new PacketReader(packets[4]);
        Require(notification.U16() == 22629 && notification.U32() == fixture.Target.ActorId
            && notification.U32() == fixture.Monster && notification.Byte() == 0 && notification.U16() == 0,
            "Native player death notification lost actor/killer or suppressed ReviveMenuUI.");
        notification.End();
        Require((await observer.Drain()).All(packet => Id(packet) != PlayerDeathPackets.Message
            && !(Id(packet) == ActorStatePackets.ControlFlagsMessage
                && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)) == fixture.Target.ActorId)),
            "An observer without the player's appearance received an unregistered death.");
        Require(!fixture.Scene.World.MovePlayer(fixture.Target, new(500, 500))
            && fixture.Scene.World.Snapshot().Actors.Single(actor => actor.ActorId == fixture.Target.ActorId).Position == player.Position,
            "Dead player movement replaced authoritative coordinates.");
        Require(await owner.Refresh() && (await owner.Drain()).Count == 0,
            "An unchanged death repeated a native notification.");
        fixture.Clock.Advance(TimeSpan.FromSeconds(2));
        Require(fixture.Scene.World.DispatchOrdinaryCombat().CommittedCuts == 0 && fixture.PersistenceCalls == 1,
            "Dead target continued receiving persisted cuts.");
        await using var reentered = await Transport.Open(fixture.Scene, fixture.Target);
        await reentered.Refresh(); var enter = await reentered.Drain();
        Require(enter.Count(packet => Id(packet) == PlayerDeathPackets.Message) == 1
            && enter.All(packet => Id(packet) != ActorStatePackets.PropertyDeltaMessage),
            "A fresh view lost dead state or reapplied historical lethal HP.");
        var replacement = fixture.Scene.World.RegisterPlayer(1, 1, new(20, 20), 100, 100);
        Require(!await owner.Refresh() && (await owner.Drain()).Count == 0,
            "An expired death view published state to a replacement lease.");
        await using var live = await Transport.Open(fixture.Scene, replacement);
        await live.Refresh();
        Require((await live.Drain()).All(packet => Id(packet) != PlayerDeathPackets.Message),
            "A replacement live lease inherited the previous death.");
        Console.WriteLine("PASS fatal automatic cut: persisted HP0, one death/killer, ordered native UI, dead movement, fresh/stale lease boundaries.");
    }
}
