using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Diagnostics;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static partial class FiveServiceLiveProtocolTests
{
    private sealed partial class Role
    {
        internal async Task<int> AcceptRemainingDedicatedRoutes(ClientResourceCatalog resources, IReadOnlySet<ushort> requested,
            Func<string, object, Task> write)
        {
            var completed = 0;
            foreach (var skill in requested.Order())
            {
                Require(skill is JumpRequests.GroundJumpSkill or JumpRequests.AirJumpSkill or EidolonPackets.SummonSkill,
                    "Requested common route has no qualified implementation; do not substitute an ordinary spell input.");
                Require(partyLearned.GetValueOrDefault(skill) > 0, "Dedicated input lacks actual positive native registration.");
                var frames = new ConcurrentQueue<ShieldProbeFrame>();
                var inputs = new List<RemainingNativeInput>();
                long dropped = 0;
                using var capture = PartyWire.Observe(packet =>
                {
                    if (frames.Count >= 16000) Interlocked.Increment(ref dropped);
                    else frames.Enqueue(new(Stopwatch.GetTimestamp(), Id(packet), Convert.ToHexString(packet)));
                    return false;
                }, 1);
                object? route = null; string? error = null;
                var started = Stopwatch.GetTimestamp();
                try
                {
                    route = skill == EidolonPackets.SummonSkill ? await EidolonRoute() : await JumpRoute();
                    Require(dropped == 0 && !frames.Any(f => f.Opcode == RequestFailurePackets.FailureMessage),
                        "Dedicated input encountered an actual failure or observation loss.");
                }
                catch (Exception failure) when (failure is not OutOfMemoryException) { error = failure.ToString(); }
                await write($"dedicated-input-{Character.Id}-{skill}.json", new
                {
                    Character = Character.Id, Skill = skill, NativeRegisteredValue = partyLearned.GetValueOrDefault(skill),
                    StartedAt = started, EndedAt = Stopwatch.GetTimestamp(), Inputs = inputs, Frames = frames.ToArray(),
                    Route = route, Error = error, DroppedFrames = dropped, CandidatePassedBeforeRelease = error is null,
                    Boundary = "Dedicated native route and its own complete state transition. Final acceptance still needs this run's exact actual Confirmed release and independent raw/Map review. No registration, resource, flight state or success packet is supplied by the driver."
                });
                if (error is not null) throw new InvalidDataException(error);
                completed++;

                async Task Send(byte[] packet, string phase)
                {
                    inputs.Add(new(phase, Stopwatch.GetTimestamp(), DateTimeOffset.UtcNow, Convert.ToHexString(packet)));
                    await PartyWire.Send(packet);
                }
                async Task Await(Func<bool> predicate, string issue)
                {
                    using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(8));
                    while (!predicate())
                    {
                        Require(!frames.Any(f => f.Opcode == RequestFailurePackets.FailureMessage), issue + "/native-refusal");
                        await Task.Delay(10, deadline.Token);
                    }
                }
                ushort U16(ShieldProbeFrame f, int offset) => BinaryPrimitives.ReadUInt16LittleEndian(Convert.FromHexString(f.Hex).AsSpan(offset));
                uint U32(ShieldProbeFrame f, int offset) => BinaryPrimitives.ReadUInt32LittleEndian(Convert.FromHexString(f.Hex).AsSpan(offset));
                async Task<ShieldProbeFrame> Jump(ushort key, float height, string phase)
                {
                    Require(partyLearned.GetValueOrDefault(key) > 0, "Actual jump prerequisite lacks registration.");
                    await Send(new PacketWriter(JumpRequests.RelativeHeightMessage).U32(BitConverter.SingleToUInt32Bits(height)).Build(), phase + "/actual-relative-height");
                    var at = Stopwatch.GetTimestamp();
                    await Send(new PacketWriter(JumpRequests.ActionMessage).U16(key).U32(0).U16(0).Build(), phase + "/actual-action");
                    await Await(() => frames.Any(f => f.At >= at && f.Opcode == JumpPackets.AirMotionMessage
                        && Convert.FromHexString(f.Hex).Length == 20 && U32(f, 2) == Character.Id && U16(f, 18) == JumpPackets.OrdinaryJumpMode)
                        && frames.Any(f => f.At >= at && f.Opcode == JumpPackets.SkillStartMessage && U16(f, 2) == key
                            && Convert.FromHexString(f.Hex) is { Length: 14 } start && start[12] != 0)
                        && frames.Any(f => f.At >= at && f.Opcode == JumpPackets.SkillActionMessage && U16(f, 10) == key)
                        && frames.Any(f => f.At >= at && f.Opcode == JumpPackets.SkillResultMessage && U16(f, 2) == key),
                        "Actual jump route did not produce its own motion/start/action/result");
                    return frames.First(f => f.At >= at && f.Opcode == JumpPackets.AirMotionMessage && U32(f, 2) == Character.Id);
                }
                async Task<object> JumpRoute()
                {
                    var ground = await Jump(JumpRequests.GroundJumpSkill, 0, skill == JumpRequests.GroundJumpSkill ? "requested-ground" : "real-ground-prerequisite");
                    var last = ground;
                    float predicted = 0;
                    if (skill == JumpRequests.AirJumpSkill)
                    {
                        await Task.Delay(100);
                        var packet = Convert.FromHexString(ground.Hex);
                        var elapsed = (float)Stopwatch.GetElapsedTime(ground.At).TotalSeconds;
                        predicted = BitConverter.ToSingle(packet, 6) + 17.5f * BitConverter.ToSingle(packet, 10) * elapsed - 17.5f * elapsed * elapsed;
                        Require(predicted > 0, "Real ground jump ended before air input; no invented flight height.");
                        last = await Jump(skill, predicted, "requested-air");
                    }
                    var reply = Convert.FromHexString(last.Hex);
                    var height = BitConverter.ToSingle(reply, 6);
                    var velocity = 17.5 * BitConverter.ToSingle(reply, 10);
                    var duration = (velocity + Math.Sqrt(velocity * velocity + 70 * height)) / 35;
                    var left = duration * 1000 + 300 - Stopwatch.GetElapsedTime(last.At).TotalMilliseconds;
                    if (left > 0) await Task.Delay(TimeSpan.FromMilliseconds(left));
                    return new { Kind = "actual-ground-or-air-jump", Ground = ground, Last = last, ActualPredictedAirHeight = predicted,
                        NativeFlightMilliseconds = duration * 1000, ObservedPastLanding = true,
                        Boundary = "Input height is derived only from this real impulse/current flight equation. Waiting past the current local flight is not an invented landing ACK or graphical-client proof." };
                }
                async Task<object> EidolonRoute()
                {
                    Require(eidolonNativeSlots.Count > 0, "No real owned partner has been natively assigned to the current team.");
                    Require(eidolonNativeActors.Count == 0, "Keep any already active source intact; this route requires an initially recalled partner.");
                    var slot = eidolonNativeSlots.Keys.Order().First();
                    var partner = eidolonNativeSlots[slot];
                    var cooldown = new ClientEidolonCatalog(resources).GetSummonCooldownTenths();
                    void Sent(byte[] packet, long at, DateTimeOffset utc) => inputs.Add(new("actual-owned-eidolon-operation", at, utc, Convert.ToHexString(packet)));
                    await ChangeEidolonNative(slot, true, cooldown, onRequest: Sent);
                    await Await(() => eidolonNativeActors.Count == 1, "No actual own-partner birth after summon");
                    var born = eidolonNativeActors.Values.Single();
                    await ChangeEidolonNative(slot, false, cooldown, onRequest: Sent);
                    await Await(() => !eidolonNativeActors.ContainsKey(born.Actor), "Exact recalled partner remained in native AOI");
                    await Task.Delay(500);
                    return new { Kind = "actual-owned-partner-summon-and-recall", Slot = slot, Partner = partner, Born = born,
                        RecalledExactActor = true, CooldownTenths = cooldown,
                        Boundary = "Actual team registration, own birth, state ACK and exact removal; partner combat skills and all growth/AI/lifetime behavior remain separate." };
                }
            }
            return completed;
        }
    }
}
