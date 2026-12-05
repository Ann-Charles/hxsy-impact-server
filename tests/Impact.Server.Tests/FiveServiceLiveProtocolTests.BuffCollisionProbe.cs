using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.ExceptionServices;
using System.Text.Json;
using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static partial class FiveServiceLiveProtocolTests
{
    private sealed record BuffCollisionProbeFrame(long Observer, long Timestamp, DateTimeOffset Utc,
        ushort Opcode, string Hex);
    private sealed record BuffCollisionProbeSlot(uint SourceKey, long ExpiresUtcMilliseconds, bool Active);
    private sealed record BuffCollisionReleaseInput(long Character, long Timestamp, DateTimeOffset Utc,
        string Hex, bool Sent, string? Error);
    private sealed record BuffCollisionProbeState(long Character, long OwnerHp, long OwnerMaxHp,
        long OwnerHpRevision, bool BossVisible, long BossHp, long ReceivedFrames, long LastReceiveTimestamp,
        bool RouteClosed, PartyScytheHealingSnapshot OwnedPets, IReadOnlyList<BuffCollisionProbeSlot> Boss52502Slots);

    private static async Task RunPartyBuffCollisionProbe(IReadOnlyList<Role> roles, uint[] targets,
        ClientSkillCatalog skills, List<PartyCastReceipt> receipts, string evidence)
    {
        var directory = Path.Combine(evidence, "buff-collision-probe");
        Directory.CreateDirectory(directory);
        Require(roles.Count == 4 && roles.Select(role => role.Character.AccountId).Distinct().Count() == 4
            && roles.Select(role => role.Character.Id).Distinct().Count() == 4 && targets.Length > 0,
            "Buff collision probe requires four distinct real persistent identities and the original boss.");
        var owner = roles.Single(role => role.Character.ClassId == 2048);
        var idleAxe = roles.Single(role => role.Character.ClassId == 4);
        var boss = targets[0];
        var curse = skills.GetByClientId(52502) ?? throw new InvalidDataException("Current52502 is unavailable.");
        var attack = skills.GetByClientId(52501) ?? throw new InvalidDataException("Current52501 is unavailable.");
        var ice = skills.GetByClientId(52504) ?? throw new InvalidDataException("Current52504 is unavailable.");
        var iceSource = ice.Source ?? throw new InvalidDataException("Current52504 has no raw source.");
        Require(new[] { curse, attack, ice }.All(skill => owner.partyLearned.GetValueOrDefault(skill.SkillId) > 0),
            "The current Scythe has not actually learned the three probe skills.");
        var wires = roles.ToDictionary(role => role, role => role.PartyWire);
        var counts = new ConcurrentDictionary<long, long>();
        var lastReceive = new ConcurrentDictionary<long, long>();
        var frameIds = new ConcurrentDictionary<(long Observer, ushort Opcode), long>();
        var frames = new ConcurrentQueue<BuffCollisionProbeFrame>();
        var observations = new Dictionary<Role, NativePacketObservation>();
        var samples = new List<object>();
        var probeReceipts = new List<PartyCastReceipt>();
        var errors = new List<object>();
        var started = Stopwatch.GetTimestamp();
        var oldPets = owner.PartyOwnedScytheSummons().Select(pair => pair.Key).ToHashSet();
        var releaseStress = Environment.GetEnvironmentVariable("HXSY_PARTY_BUFF_RELEASE_STRESS") == "1";
        var releaseInputs = new ConcurrentQueue<BuffCollisionReleaseInput>();
        using var releaseStop = new CancellationTokenSource();
        Task? releaseTask = null;
        PartyCastReceipt? idleAxeBaseline = null;
        Exception? failure = null;
        var passed = false;
        try
        {
            foreach (var role in roles)
            {
                observations.Add(role, wires[role].Observe(packet =>
                {
                    var at = Stopwatch.GetTimestamp();
                    var opcode = Id(packet);
                    counts.AddOrUpdate(role.Character.Id, 1, (_, count) => count + 1);
                    lastReceive[role.Character.Id] = at;
                    frameIds.AddOrUpdate((role.Character.Id, opcode), 1, (_, count) => count + 1);
                    if (IsWhipFrame(opcode) || opcode is SceneEntityPackets.SpawnMessage or SceneEntityPackets.RemoveMessage
                        or SceneEntityPackets.MoveMessage or RequestFailurePackets.FailureMessage or SkillCooldownPackets.UpdateMessage)
                        frames.Enqueue(new(role.Character.Id, at, DateTimeOffset.UtcNow, opcode, Convert.ToHexString(packet)));
                    return false; // Synchronous receive tap; no sampler task or extra native input.
                }, 1));
            }
            Require(oldPets.Count == 3, "Buff collision probe requires exactly three current owned pets; it does not fabricate or resummon them.");
            CheckRoutes();
            CheckPets(Snapshot("before-probe"));
            if (releaseStress)
            {
                idleAxeBaseline = receipts.LastOrDefault(receipt => receipt.Character == idleAxe.Character.Id);
                Require(idleAxeBaseline is not null && idleAxeBaseline.Skill == 51501 && PartyCastCompleted(idleAxeBaseline)
                    && idleAxeBaseline.Actions > 0 && idleAxeBaseline.DamageResults > 0,
                    "Release stress requires the idle Axe's actually completed ordinary51501; no other Axe cast is admitted during the probe.");
                releaseTask = RunReleaseStress();
            }
            for (var round = 1; round <= 5; round++)
            {
                await WaitOldCurse(round);
                var first = probeReceipts.Count;
                await Cast(curse, round, "curse");
                var armed = probeReceipts[^1];
                var roots = armed.BuffFrames.Where(frame => frame.Opcode == BuffPackets.AddMessage
                    && frame.Actor == boss && frame.Effect == 52502 && frame.SourceKey != 0 && frame.RemainingTenths > 1).ToArray();
                await Write($"round-{round}-52502-root.json", new { Boss = boss, Roots = roots, Cast = armed });
                Require(roots.Length > 0, "The actual52502 cast lacked its exact long-lived native boss root/source.");
                await Cast(attack, round, "retarget-original-boss");
                await Cast(ice, round, "ice");
                var events = frames.Where(frame => frame.Observer == owner.Character.Id
                    && frame.Timestamp >= armed.RequestSentTimestamp && frame.Opcode == MeleeAttributeResultPackets.Message)
                    .Where(frame =>
                    {
                        var result = MeleeAttributeResultPackets.Parse(Convert.FromHexString(frame.Hex)[2..]);
                        return result.SourceActorId == owner.Character.Id && result.TargetActorId == boss && result.Field40 == 52502
                            && result.AttributeKey == ActorStatePackets.CurrentHpProperty && result.RawValues.Any(value => value < 0);
                    }).ToArray();
                await Write($"round-{round}-52502-incoming-event.json", new
                { Boss = boss, Roots = roots, IncomingHpEventObserved = events.Length > 0, Frames = events,
                    Receipts = probeReceipts.Skip(first).ToArray(),
                    Boundary = "Source-qualified Field40=52502 negative HP frames are separate from the cast's own positive S8941. These HP frames have no native Buff source key; temporal/native-root qualification is retained for audit." });
                Console.WriteLine($"PARTY buff-collision probe: round={round}/5; boss={boss}; "
                    + $"spellInputs={probeReceipts.Sum(value => value.Attempts)}; elapsedMs={Stopwatch.GetElapsedTime(started).TotalMilliseconds:F0}");
            }
            CheckRoutes();
            CheckPets(Snapshot("after-probe"));
            var petHits = frames.Where(frame => frame.Observer == owner.Character.Id && frame.Opcode == SkillResultPackets.Message)
                .Where(frame =>
                {
                    var packet = Convert.FromHexString(frame.Hex);
                    return packet.Length >= 20 && oldPets.Contains(BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(8)))
                        && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(4)) == boss
                        && BinaryPrimitives.ReadInt32LittleEndian(packet.AsSpan(12)) > 0
                        && (BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(16)) & SkillResultPackets.MissPresentation) == 0;
                }).ToArray();
            Require(petHits.Select(frame => BinaryPrimitives.ReadUInt32LittleEndian(Convert.FromHexString(frame.Hex).AsSpan(8)))
                .ToHashSet().SetEquals(oldPets), "Every original pet must actually continue its own positive native attack on the original boss.");
            await Write("pet-attacks.json", petHits);
            passed = true;
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            failure = error;
            errors.Add(new { Stage = "probe", Error = error.ToString(), Utc = DateTimeOffset.UtcNow });
            throw;
        }
        finally
        {
            Exception? stressFailure = null;
            releaseStop.Cancel();
            if (releaseTask is not null)
                try { await releaseTask; }
                catch (OperationCanceledException error) when (releaseStop.IsCancellationRequested && error.CancellationToken == releaseStop.Token) { }
                catch (Exception error) when (error is not OutOfMemoryException)
                {
                    passed = false;
                    errors.Add(new { Stage = "release-stress", Error = error.ToString(), Utc = DateTimeOffset.UtcNow });
                    if (failure is null) { failure = error; stressFailure = error; }
                }
            Snapshot("finally");
            foreach (var observation in observations.Values) observation.Dispose();
            try
            {
                await Write("frames.json", frames.ToArray());
                await Write("probe.json", new
                {
                    Passed = passed, Failure = failure?.ToString(), Errors = errors, Boss = boss, Owner = owner.Character.Id,
                    OriginalPets = oldPets.Order(), Rounds = 5, CompletedIceRounds = probeReceipts.Count(value => value.Skill == ice.SkillId),
                    RoundLimit = 5, AdmissionBudgetMilliseconds = 180000, ElapsedMilliseconds = Stopwatch.GetElapsedTime(started).TotalMilliseconds,
                    CompletedSpellInputs = probeReceipts.Sum(value => value.Attempts), Receipts = probeReceipts, Samples = samples,
                    ReleaseStress = new { Enabled = releaseStress, IntervalMilliseconds = 100,
                        SuccessfulSends = releaseInputs.Count(value => value.Sent), Inputs = releaseInputs.ToArray(), IdleAxeBaseline = idleAxeBaseline,
                        Boundary = "Optional real empty C44639 input pressure, not pure observation: Map TryRelease paths call UpdateActors. No exclusive ACK exists or is fabricated; successful Send count is not a snapshot count. Idle Axe has completed ordinary51501 and receives no other probe cast, so no held selection/charge/preparation is intentionally armed. This pressure is not unique proof of the original003 cause." },
                    FrameCounts = frameIds.OrderBy(pair => pair.Key.Observer).ThenBy(pair => pair.Key.Opcode)
                        .Select(pair => new { pair.Key.Observer, pair.Key.Opcode, Count = pair.Value }),
                    Cooldown = new { Skill = ice.SkillId, Raw = ReadNativeProbeCooldownDefinition(ice.SkillId, iceSource.RawFields),
                        iceSource.SourceSha256, iceSource.SourceRow },
                    Boundary = "Each round waits for all observed old boss52502 slots to expire naturally or be removed, then uses normal52502->52501->52504 PartyCast with actual shared cooldown observations and genuine primary-Miss attempts. All three retain exact own positive S8941 and negative boss HP gates;52502's long root and Field40 incoming event are recorded separately. Original three pets are never replaced. Optional C44639 pressure is explicitly additional gameplay input; no GM refresh, direct scene operation, data fabrication, fabricated ACK, socket/service kill or detached task is used. At most five rounds are admitted with a three-minute elapsed gate. Normal caller finally proves real Confirmed release; neither reproduction nor nonreproduction alone establishes the historical003 cause."
                });
            }
            catch (Exception error) when (failure is not null && error is not OutOfMemoryException)
            { Console.Error.WriteLine($"PARTY buff-collision evidence write failed; original failure preserved: {error}"); }
            if (stressFailure is not null) ExceptionDispatchInfo.Capture(stressFailure).Throw();
        }

        async Task WaitOldCurse(int round)
        {
            var at = Stopwatch.GetTimestamp();
            var before = roles.Select(role => new { Character = role.Character.Id, Slots = role.ReadBuffCollisionProbeSlots(boss) }).ToArray();
            while (roles.Any(role => role.ReadBuffCollisionProbeSlots(boss).Any(slot => slot.Active)))
            { CheckRoutes(); await Task.Delay(100); }
            CheckRoutes();
            await Write($"round-{round}-52502-natural-expiry.json", new { StartedTimestamp = at,
                FinishedTimestamp = Stopwatch.GetTimestamp(), Before = before,
                After = roles.Select(role => new { Character = role.Character.Id, Slots = role.ReadBuffCollisionProbeSlots(boss) }).ToArray() });
        }

        async Task RunReleaseStress()
        {
            // Current CombatRequests/Map NativeInput require an empty C44639.
            // It performs the real TryRelease/UpdateActors path even while idle.
            var packet = new PacketWriter(CombatRequests.ReleasePreparationMessage).Build();
            while (!releaseStop.IsCancellationRequested)
            {
                var at = Stopwatch.GetTimestamp(); var utc = DateTimeOffset.UtcNow;
                try
                {
                    await wires[idleAxe].Send(packet);
                    releaseInputs.Enqueue(new(idleAxe.Character.Id, at, utc, Convert.ToHexString(packet), true, null));
                }
                catch (Exception error) when (error is not OutOfMemoryException)
                {
                    releaseInputs.Enqueue(new(idleAxe.Character.Id, at, utc, Convert.ToHexString(packet), false, error.ToString()));
                    throw;
                }
                await Task.Delay(100, releaseStop.Token);
            }
        }

        async Task Cast(PlayerSkillDefinition skill, int round, string label)
        {
            CheckRoutes();
            var before = Snapshot($"round{round}-{label}-before");
            CheckPets(before);
            var receipt = await owner.PartyCast(skill, [boss], $"buff-collision-{round}/{label}", 7000);
            receipts.Add(receipt); probeReceipts.Add(receipt);
            await Write($"round-{round}-{label}.json", receipt);
            CheckRoutes();
            var after = Snapshot($"round{round}-{label}-after");
            CheckPets(after);
            Require(PartyCastCompleted(receipt) && receipt.DamageResults > 0 && receipt.TargetHpDelta < 0
                && receipt.ResultFrames.Any(value => value.Source == owner.Character.Id && value.Skill == skill.SkillId
                    && value.Target == boss && value.Value > 0 && (value.Flags & SkillResultPackets.MissPresentation) == 0)
                && receipt.HpFrames.Where(value => value.Actor == boss && !value.Absolute
                    && value.Property == ActorStatePackets.CurrentHpProperty).Sum(value => value.Value) < 0,
                $"Buff collision probe lost exact positive skill/boss HP evidence: round={round}; skill={skill.SkillId}.");
            Require(after.All(view =>
            {
                var prior = before.Single(value => value.Character == view.Character);
                return view.ReceivedFrames > prior.ReceivedFrames && view.LastReceiveTimestamp > prior.LastReceiveTimestamp
                    && view.BossVisible && view.BossHp > 0 && view.BossHp < prior.BossHp;
            }),
                "A party peer stopped receiving the original boss's real HP progression during the probe.");
        }

        void CheckRoutes()
        {
            if (releaseTask is { IsCompleted: true }) releaseTask.GetAwaiter().GetResult();
            Require(Stopwatch.GetElapsedTime(started) <= TimeSpan.FromMinutes(3),
                "Buff collision probe exceeded its three-minute admission/observation budget.");
            foreach (var role in roles)
            {
                Require(ReferenceEquals(role.PartyWire, wires[role]), "A probe role changed its original Zone connection.");
                if (wires[role].BuffCollisionProbeRouteClosed)
                    throw new EndOfStreamException("A probe role's native Zone route closed: " + role.Character.Id);
            }
        }

        BuffCollisionProbeState[] Snapshot(string stage)
        {
            var views = roles.Select(role => role.CaptureBuffCollisionProbeState(checked((uint)owner.Character.Id), boss,
                counts.GetValueOrDefault(role.Character.Id), lastReceive.GetValueOrDefault(role.Character.Id), wires[role].BuffCollisionProbeRouteClosed)).ToArray();
            samples.Add(new { Stage = stage, Timestamp = Stopwatch.GetTimestamp(), Utc = DateTimeOffset.UtcNow,
                CompletedSpellInputs = probeReceipts.Sum(value => value.Attempts), Views = views });
            return views;
        }
        void CheckPets(BuffCollisionProbeState[] views)
            => Require(views.All(view => view.OwnedPets.Pets.Count == 3
                && view.OwnedPets.Pets.Select(pet => pet.Actor).ToHashSet().SetEquals(oldPets)
                && view.OwnedPets.Pets.All(pet => pet.Owner == owner.Character.Id && pet.CurrentHp is > 0)),
                "The original three live owned pets disappeared or were replaced during the collision probe.");
        Task Write(string name, object value) => File.WriteAllTextAsync(Path.Combine(directory, name),
            JsonSerializer.Serialize(value, new JsonSerializerOptions { WriteIndented = true }));
    }

    private sealed partial class Role
    {
        internal BuffCollisionProbeState CaptureBuffCollisionProbeState(uint petOwner, uint boss, long received, long lastReceive, bool routeClosed)
        {
            var visible = partyTargetHp.TryGetValue(boss, out var hp);
            return new(Character.Id, Volatile.Read(ref nativeProbeOwnHp), Volatile.Read(ref nativeProbeMaxHp),
                Volatile.Read(ref nativeProbeHealthRevision), visible, hp, received, lastReceive, routeClosed,
                CapturePartyScytheHealing(petOwner, "buff-collision-natural-view"), ReadBuffCollisionProbeSlots(boss));
        }
        internal BuffCollisionProbeSlot[] ReadBuffCollisionProbeSlots(uint boss)
        {
            var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            return partyActiveBuffs.Keys.Where(key => key.Actor == boss && key.Effect == 52502)
                .Select(key => new BuffCollisionProbeSlot(key.SourceKey, partyBuffExpires.GetValueOrDefault(key),
                    !partyBuffExpires.TryGetValue(key, out var expiry) || expiry > now))
                .OrderBy(slot => slot.SourceKey).ToArray();
        }
    }
    private sealed partial class Native
    {
        internal bool BuffCollisionProbeRouteClosed => lifetime.IsCancellationRequested || reader.IsCompleted;
    }
}
