using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static partial class FiveServiceLiveProtocolTests
{
    private sealed partial class Role
    {
        // Native-only combination: the same exact actor must retain51545 from
        //51503 until51501 consumes its legal extra-cast branch. No effect/HP
        // source is injected. Every permitted retry starts this whole sequence.
        internal async Task<object> ProbeAxeCombo(ClientResourceCatalog resources,
            PlayerSkillDefinition preparation, PlayerSkillDefinition attack)
        {
            var catalog = new ClientTargetedSkillCatalog(resources);
            var front = catalog.Get(preparation.SkillId, 1, out var reason);
            Require(front is not null && ClientPlayerSkillTimingCatalog.TryReadCastGateTenths(front, out _, out reason),
                "Axe combo current cast interval is unavailable: " + reason);
            _ = ClientPlayerSkillTimingCatalog.TryReadCastGateTenths(front!, out var gateTenths, out _);
            var observations = new ConcurrentQueue<(long At, byte[] Packet)>();
            using var watch = zone!.Observe(packet =>
            {
                if (Id(packet) is SkillCastPackets.StartMessage or SkillCastPackets.CancellationMessage
                    or SkillCastPackets.ActionMessage or SkillCastPackets.ChainTargetsMessage or SkillResultPackets.Message
                    or MeleeAttributeResultPackets.Message or BuffPackets.AddMessage or BuffPackets.RemoveMessage
                    or ActorStatePackets.PropertyDeltaMessage or 53742 or 28336
                    || Id(packet) == RequestFailurePackets.FailureMessage)
                    observations.Enqueue((Stopwatch.GetTimestamp(), packet));
                if (Id(packet) == RequestFailurePackets.FailureMessage) zone.AcknowledgeExpectedFailure(packet);
                return false;
            }, 1);
            var started = Stopwatch.GetTimestamp();
            var attempts = new List<object>();
            for (var attempt = 1; attempt <= 3; attempt++)
            {
                await WaitNativeProbeCooldown(preparation);
                await WaitNativeProbeCooldown(attack);
                uint target = 0;
                var from = Stopwatch.GetTimestamp();
                long? followSent = null;
                var outcome = "incomplete";
                bool retry = false, complete = false;
                try
                {
                    using var born = zone.Observe(packet => Id(packet) == GmChatPackets.ReplyMessage
                        && Encoding.UTF8.GetString(packet).Contains("场景目标ID：", StringComparison.Ordinal), 8);
                    using var visible = zone.Observe(packet => Id(packet) == SceneEntityPackets.SpawnMessage && packet.Length >= 17
                        && BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(6)) == 47941, 32);
                    await Gm("gm spawn 47941 1");
                    using var spawnDeadline = new CancellationTokenSource(TimeSpan.FromSeconds(15));
                    var reply = await born.ReadAsync(spawnDeadline.Token);
                    var match = System.Text.RegularExpressions.Regex.Match(Encoding.UTF8.GetString(reply.Payload), "场景目标ID：0x([0-9A-Fa-f]{8})");
                    Require(match.Success, "Axe combo target identity missing.");
                    target = uint.Parse(match.Groups[1].Value, NumberStyles.HexNumber);
                    byte[] spawn;
                    do { spawn = (await visible.ReadAsync(spawnDeadline.Token)).Payload; }
                    while (BinaryPrimitives.ReadUInt32LittleEndian(spawn.AsSpan(2)) != target);
                    await SeparateNativeProbeTarget(spawn, "axe-combo-same-target");
                    await zone.Send(new PacketWriter(TargetSelectionRequests.SelectionMessage).U32(target).Build());
                    from = Stopwatch.GetTimestamp();
                    await zone.Send(Request(preparation.SkillId, target));
                    await WaitFor(() => Refused(Frames(from), preparation.SkillId)
                        || BodyMiss(Frames(from), preparation.SkillId, target)
                        || BodyHit(Frames(from), preparation.SkillId, target)
                            && NativeProbeHasBuff(Frames(from), target, 51545), 8000);
                    await Task.Delay(100); // settle the preparation's committed native packet batch
                    var frontFrames = Frames(from);
                    Require(!Refused(frontFrames, preparation.SkillId), "Axe combo51503 was rejected or cancelled.");
                    if (BodyMiss(frontFrames, preparation.SkillId, target))
                    { outcome = "preparation-primary-miss"; retry = attempt < 3; }
                    else
                    {
                        Require(Accepted(frontFrames, preparation.SkillId) && BodyHit(frontFrames, preparation.SkillId, target)
                            && NativeProbeHasBuff(frontFrames, target, 51545),
                            "Axe combo lacks exact native51503 damage and same-target51545; missing output is not retried.");
                        // The shared cast interval is measured from admission,
                        // independently of the spell's own cooldown. Keep the
                        // marker window; never wait the general8.5s probe here.
                        var gateLeft = gateTenths * 100 + 150 - Stopwatch.GetElapsedTime(from).TotalMilliseconds;
                        if (gateLeft > 0) await Task.Delay(TimeSpan.FromMilliseconds(gateLeft));
                        var marker = observations.Where(frame => frame.At >= from && Id(frame.Packet) == BuffPackets.AddMessage
                            && frame.Packet.Length >= 17 && BinaryPrimitives.ReadUInt32LittleEndian(frame.Packet.AsSpan(2)) == target
                            && BinaryPrimitives.ReadUInt32LittleEndian(frame.Packet.AsSpan(6)) == 51545).First();
                        Require(Stopwatch.GetElapsedTime(marker.At).TotalMilliseconds < 9000,
                            "Axe combo marker expired before its legal follow-up; missing output is not retried.");
                        Require(!Refused(Frames(from), preparation.SkillId), "Axe combo preparation was cancelled before follow-up.");
                        followSent = Stopwatch.GetTimestamp();
                        await zone.Send(Request(attack.SkillId, target));
                        await WaitFor(() => Refused(Frames(followSent.Value), attack.SkillId)
                            || BodyMiss(Frames(followSent.Value), attack.SkillId, target)
                            || BodyHit(Frames(followSent.Value), attack.SkillId, target)
                                && NativeProbeHasBuff(Frames(followSent.Value), target, 51547)
                                && ChildDamage(Frames(followSent.Value), target) < 0, 8000);
                        await Task.Delay(100); // retain the end of the same committed packet batch
                        var followFrames = Frames(followSent.Value);
                        Require(!Refused(followFrames, attack.SkillId) && !Refused(Frames(from), preparation.SkillId),
                            "Axe combo follow-up or preparation was rejected/cancelled.");
                        if (BodyMiss(followFrames, attack.SkillId, target))
                        { outcome = "follow-up-primary-miss"; retry = attempt < 3; }
                        else
                        {
                            Require(Accepted(followFrames, attack.SkillId) && BodyHit(followFrames, attack.SkillId, target)
                                && NativeProbeHasBuff(followFrames, target, 51547) && ChildDamage(followFrames, target) < 0
                                && NativeProbeHpDelta(followFrames, target) < 0,
                                "Axe combo lacked exact own51514 committed S45144 HP,51547 root or target HP; missing output is not retried.");
                            outcome = "passed"; complete = true;
                        }
                    }
                }
                finally
                {
                    var packets = observations.Where(frame => frame.At >= from).ToArray();
                    attempts.Add(new { Attempt = attempt, Target = target, Outcome = outcome, RetryWholeCombination = retry,
                        FromMilliseconds = Stopwatch.GetElapsedTime(started, from).TotalMilliseconds,
                        FollowMilliseconds = followSent is { } follow ? Stopwatch.GetElapsedTime(started, follow).TotalMilliseconds : (double?)null,
                        Child51514HpDelta = ChildDamage(packets.Select(frame => frame.Packet), target),
                        TargetHpDelta = NativeProbeHpDelta(packets.Select(frame => frame.Packet), target),
                        Buffs = packets.Where(frame => Id(frame.Packet) == BuffPackets.AddMessage && frame.Packet.Length >= 17)
                            .Select(frame => new { Actor = BinaryPrimitives.ReadUInt32LittleEndian(frame.Packet.AsSpan(2)),
                                Effect = BinaryPrimitives.ReadUInt32LittleEndian(frame.Packet.AsSpan(6)) }).ToArray() });
                    lastAxeReceipt = new { Stage = "same-target51503-51501-combination", Character = Character.Id,
                        RequiredSource = 50370, ExpectedMarker = 51545, ExpectedChildRoot = 51547, ExpectedChildSkill = 51514,
                        ExpectedChildChannel = MeleeAttributeResultPackets.Message, ExpectedChildMode = "single1999-hit",
                        AttemptEvidence = attempts.ToArray(),
                        Frames = observations.Select(frame => new { Milliseconds = Stopwatch.GetElapsedTime(started, frame.At).TotalMilliseconds,
                            Id = Id(frame.Packet), Hex = Convert.ToHexString(frame.Packet) }).ToArray() };
                    if (target != 0) await Gm("gm killtarget " + target);
                }
                if (complete)
                {
                    Console.WriteLine($"AXE COMBO own51503/51545 ->51501/51547 -> exact51514 S45144 and HP passed; attempt={attempt}.");
                    return lastAxeReceipt!;
                }
                Require(retry, "Axe combo exhausted its explicit primary-Miss attempts.");
            }
            throw new InvalidDataException("Axe combo did not complete.");

            byte[][] Frames(long since) => observations.Where(frame => frame.At >= since).Select(frame => frame.Packet).ToArray();
            static byte[] Request(ushort skill, uint target) => new PacketWriter(CombatRequests.TargetedSkillMessage).U16(skill).U32(target).U16(0).Build();
            static bool Accepted(IEnumerable<byte[]> frames, ushort skill) => frames.Any(frame => Id(frame) == SkillCastPackets.StartMessage
                && frame.Length == 14 && BinaryPrimitives.ReadUInt16LittleEndian(frame.AsSpan(2)) == skill && frame[12] != 0);
            bool Refused(IEnumerable<byte[]> frames, ushort skill) => frames.Any(frame => Id(frame) == RequestFailurePackets.FailureMessage
                || Id(frame) == SkillCastPackets.StartMessage && frame.Length == 14
                    && BinaryPrimitives.ReadUInt16LittleEndian(frame.AsSpan(2)) == skill && frame[12] == 0
                || Id(frame) == SkillCastPackets.CancellationMessage && frame.Length == 9
                    && BinaryPrimitives.ReadUInt32LittleEndian(frame.AsSpan(2)) == Character.Id
                    && BinaryPrimitives.ReadUInt16LittleEndian(frame.AsSpan(6)) == skill && frame[8] != 10);
            bool BodyMiss(byte[][] frames, ushort skill, uint target) => WhipPrimaryMissCanRetry(skill,
                checked((uint)Character.Id), [target], frames.Select(frame => WhipReadDamage(frame)).OfType<WhipWireResult>(),
                Accepted(frames, skill), Refused(frames, skill), 0, 0);
            bool BodyHit(IEnumerable<byte[]> frames, ushort skill, uint target) => frames.Select(frame => WhipReadDamage(frame)).OfType<WhipWireResult>()
                .Any(result => result.Channel == SkillResultPackets.Message && result.Skill == skill && result.Source == Character.Id
                    && result.Target == target && result.Value > 0 && (result.Flags & (SkillResultPackets.MissPresentation | SkillResultPackets.HealingPresentation)) == 0);
            long ChildDamage(IEnumerable<byte[]> frames, uint target) => frames.Where(frame => Id(frame) == MeleeAttributeResultPackets.Message)
                .Select(frame => MeleeAttributeResultPackets.Parse(frame[2..]))
                .Where(result => result.SourceActorId == Character.Id && result.TargetActorId == target && result.Field40 == 51514
                    && result.AttributeKey == ActorStatePackets.CurrentHpProperty).SelectMany(result => result.RawValues).Where(value => value < 0).Sum(value => (long)value);
            static async Task WaitFor(Func<bool> ready, int milliseconds)
            {
                var wait = Stopwatch.GetTimestamp();
                while (!ready() && Stopwatch.GetElapsedTime(wait).TotalMilliseconds < milliseconds) await Task.Delay(20);
            }
        }
    }
}
