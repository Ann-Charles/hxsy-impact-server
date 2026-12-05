using System.Buffers.Binary;
using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Protocol;

internal static partial class MapRuntimeProductionRetirementTests
{
    private static async Task VerifyExpiredCommittedRecovery()
    {
        var clock = new Clock();
        var scene = ZoneSceneRuntime.CreateSharedScene(null, clock);
        var lease = scene.World.RegisterPlayer(902, 902, new(0, 0), 17, 100);
        var owner = new CombatEffectEntity(lease.ActorId, lease.Token);
        var publisher = new BuffStatePublisher(timeProvider: clock);
        await using var view = new ZoneSceneRuntime(scene, lease, effectNames: _ => "qualified recovery",
            buffPublisher: publisher);
        var deadline = clock.GetUtcNow().ToUnixTimeMilliseconds() + 1000;
        ItemBuffState[] fixedEffects = [new(7, 35001, deadline) { HpRecoveryOnly = true }];
        ItemRecoveryTick[] fixedTicks = [new(35001, 3, 50)];
        var initial = new List<byte[]>();
        publisher.EnqueueItemRecovery(fixedEffects, owner, At(), frames => initial.AddRange(frames));
        Require(initial.Count == 1 && Id(initial[0]) == BuffPackets.AddMessage,
            "The finite recovery display never entered its actual native lifecycle.");
        Require(scene.World.TryChangePlayerHealth(lease, _ => 67, out var committed)
            && committed is { BeforeHp: 17, AfterHp: 67 }, "The delayed publication lacks an actual committed HP result.");
        var profile = CharacterInitialProfile.Create(4) with { CurrentHp = 67, MaxHp = 100 };
        var marker = new PacketWriter(50001).U16(3).Build();
        clock.Advance(TimeSpan.FromSeconds(2));
        var failed = false;
        try
        {
            await view.EnqueueCommittedResultAsync(profile, [marker], frames => publisher.EnqueueItemRecovery(
                fixedEffects, owner, At(), _ => throw new IOException("fixture local publication refused")), fixedTicks);
        }
        catch (IOException) { failed = true; }
        Require(failed, "The delayed committed recovery did not exercise failed local publication.");
        byte[][]? group = null;
        await view.EnqueueCommittedResultAsync(profile, [marker], frames => publisher.EnqueueItemRecovery(
            fixedEffects, owner, At(), buffs => group = frames.Concat(buffs).Select(frame => frame.ToArray()).ToArray()), fixedTicks);
        Require(group is { Length: 5 }
            && Id(group[0]) == ActorStatePackets.PropertyDeltaMessage
            && BinaryPrimitives.ReadInt32LittleEndian(group[0].AsSpan(8)) == 50
            && group[1].AsSpan().SequenceEqual(marker)
            && group[2].AsSpan().SequenceEqual(HealingPackets.HpRecovery(lease.ActorId, 50))
            && Id(group[^1]) == BuffPackets.RemoveMessage
            && !group.Any(packet => Id(packet) == BuffPackets.AddMessage),
            "Crossing the display deadline blocked release, changed fixed recovery, or lost HP-before-display/removal order.");
        Require(scene.World.TryReadPlayerState(lease, out var player, out _) && player.CurrentHp == 67
            && fixedEffects.Single().ExpiresUtcMs == deadline && fixedTicks.Single() is { DueTicks: 3, RestoredHp: 50 },
            "Display expiry mutated/re-executed the committed HP, remaining effect or tick result.");
        var repeated = new List<byte[]>();
        publisher.EnqueueItemRecovery(fixedEffects, owner, At(), frames => repeated.AddRange(frames));
        Require(repeated.Count == 0, "A retry replayed native removal or recreated the expired icon.");
        var output = new MemoryOutput();
        await view.RefreshAsync(output, CancellationToken.None);
        Require(!output.Frames.Any(packet => Id(packet) == ActorStatePackets.PropertyDeltaMessage
                && BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(6)) == ActorStatePackets.CurrentHpProperty),
            "The next observer refresh applied the committed recovery HP again.");
        clock.Advance(BuffDisplayLifecycle.RemovalRefreshDelay);
        await publisher.FlushAsync(output, entity => entity == owner, CancellationToken.None);
        Require(output.Frames.Count(packet => Id(packet) == BuffPackets.RemovalRefreshMessage) == 1,
            "Expired recovery lost its existing deferred native cleanup.");

        BuffDisplayTime At() => BuffDisplayTime.FromUtcMilliseconds(clock.GetUtcNow().ToUnixTimeMilliseconds(),
            TimeSpan.FromTicks(clock.GetTimestamp()));
        static ushort Id(byte[] packet) => BinaryPrimitives.ReadUInt16LittleEndian(packet);
    }
}
