using System.Buffers.Binary;
using System.Diagnostics;
using System.Globalization;
using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static partial class FiveServiceLiveProtocolTests
{
    private sealed record NativeProbeCooldownDefinition(ushort Key, double RawMilliseconds);
    private sealed record NativeProbeCooldownStamp(long ReceivedAt, double Milliseconds, string Source);

    // Read every alias from the current source so an accepted variant or an
    // unsolicited cooldown update shares the same raw75 key as its base skill.
    private static readonly Lazy<IReadOnlyDictionary<ushort, NativeProbeCooldownDefinition>> nativeProbeCooldownDefinitions = new(() =>
    {
        var resources = new ClientResourceCatalog(ClientResourceIdentity.DatabasePath(Directory.GetCurrentDirectory()),
            ClientResourceIdentity.GameSha256, ClientResourceIdentity.PackageIndexSha256);
        return resources.GetAll("C_Spell.ini").Where(row => row.ClientId is > 0 and <= ushort.MaxValue && row.Fields.Length == 87)
            .ToDictionary(row => checked((ushort)row.ClientId!.Value), row => ReadNativeProbeCooldownDefinition(
                checked((ushort)row.ClientId!.Value), row.Fields));
    });

    private static NativeProbeCooldownDefinition ReadNativeProbeCooldownDefinition(ushort skill, IReadOnlyList<string> fields)
    {
        var key = ushort.TryParse(fields[74], NumberStyles.None, CultureInfo.InvariantCulture, out var group) && group != 0 ? group : skill;
        // Preserve the raw fallback for a server that does not send S3857.
        // Its clock begins at received acceptance, never before request send.
        var milliseconds = double.TryParse(fields[37], NumberStyles.Float, CultureInfo.InvariantCulture, out var raw)
            && double.IsFinite(raw) && raw >= 0 ? raw * 100 : 0;
        return new(key, milliseconds);
    }

    // The live Role and the fast packet reproduction use the same observer and
    // wait path. Only timestamp/delay providers differ; no fake wire or DB is
    // needed to reproduce late acceptance and subsequent native updates.
    private sealed class NativeProbeCooldownTracker(Func<long> now, Func<long, double> elapsed,
        Func<double, Task> delay)
    {
        private readonly object nativeProbeCooldownGate = new();
        private readonly Dictionary<ushort, NativeProbeCooldownStamp> nativeProbeCooldowns = [];
        private readonly HashSet<uint> nativeProbeCooldownActionCasts = [];
        private object? nativeProbeCooldownWire;
        private IReadOnlyDictionary<ushort, NativeProbeCooldownDefinition> definitions = new Dictionary<ushort, NativeProbeCooldownDefinition>();
        private Exception? nativeProbeCooldownFault;
        private TaskCompletionSource<bool> nativeProbeCooldownChanged = NewCooldownSignal();

        private static TaskCompletionSource<bool> NewCooldownSignal()
            => new(TaskCreationOptions.RunContinuationsAsynchronously);

        private void SignalNativeProbeCooldownChanged()
        {
            var previous = nativeProbeCooldownChanged;
            nativeProbeCooldownChanged = NewCooldownSignal();
            previous.TrySetResult(true);
        }

        internal void Stop()
        {
            lock (nativeProbeCooldownGate)
            {
                nativeProbeCooldownWire = null;
                nativeProbeCooldownFault = null;
                nativeProbeCooldowns.Clear();
                nativeProbeCooldownActionCasts.Clear();
                SignalNativeProbeCooldownChanged();
            }
        }

        internal void Start(object wire, IReadOnlyDictionary<ushort, NativeProbeCooldownDefinition> currentDefinitions)
        {
            Stop();
            lock (nativeProbeCooldownGate)
            {
                definitions = currentDefinitions;
                nativeProbeCooldownWire = wire;
            }
        }

        internal void Observe(object wire, byte[] packet)
        {
            var receivedAt = now();
            var id = Id(packet);
            if (id is not (SkillCastPackets.StartMessage or SkillCastPackets.ActionMessage or SkillCooldownPackets.UpdateMessage)) return;
            lock (nativeProbeCooldownGate)
            {
                if (!ReferenceEquals(nativeProbeCooldownWire, wire)) return;
                try
                {
                    ushort skill;
                    double milliseconds;
                    string source;
                    if (id == SkillCastPackets.StartMessage)
                    {
                        Require(packet.Length == 14, "Native cooldown observer received malformed S40994.");
                        if (packet[12] == 0) return; // Refusal never starts or clears a cooldown.
                        skill = BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(2));
                        if (!definitions.TryGetValue(skill, out var definition))
                            throw new InvalidDataException($"Accepted native skill{skill} has no current cooldown source.");
                        var preparationTenths = BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(4));
                        milliseconds = definition.RawMilliseconds + preparationTenths * 100d;
                        source = "S40994-accepted/raw38";
                    }
                    else if (id == SkillCastPackets.ActionMessage)
                    {
                        // S16863 has no source actor field. Its public producer
                        // is gated by Plan.Source == observerLease; this exact
                        // Role's live connection owns the local-player action.
                        // Peer/pet S47988 never enters this observer branch.
                        // Unknown layouts, default calculation (CD0) and the
                        // keeping skip flag retain the prior raw fallback.
                        if (packet.Length != 39 || packet[38] != 0) return;
                        var cast = BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2));
                        var finalTenths = BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(12));
                        if (cast == 0 || finalTenths == 0) return;
                        skill = BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(10));
                        if (!definitions.TryGetValue(skill, out var actionDefinition)
                            || !nativeProbeCooldowns.TryGetValue(actionDefinition.Key, out var accepted)
                            || accepted.Source != "S40994-accepted/raw38"
                            || !nativeProbeCooldownActionCasts.Add(cast)) return;
                        // Consume only an actual same-key admission fallback,
                        // once per cast. An explicit S3857 update wins, and a
                        // repeated keeping action cannot restart this deadline.
                        milliseconds = finalTenths * 100d;
                        source = "S16863-own-action/final-CD";
                    }
                    else
                    {
                        // Current .58 producer has two single-DWORD vectors,
                        // each carrying outer WORD1 and collection WORD1.
                        Require(packet.Length == 18 && BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(2)) == 1
                            && BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(4)) == 1
                            && BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(10)) == 1
                            && BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(12)) == 1,
                            "Native cooldown observer received an unmapped S3857 vector.");
                        var rawSkill = BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(14));
                        Require(rawSkill is > 0 and <= ushort.MaxValue, "Native S3857 skill is outside the current ID domain.");
                        skill = (ushort)rawSkill;
                        milliseconds = BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(6)) * 100d;
                        source = "S3857-remaining";
                    }
                    var key = definitions.TryGetValue(skill, out var current) ? current.Key : skill;
                    // Explicit remaining0 replaces the raw fallback too.
                    // Later positive updates may increase or shorten it.
                    nativeProbeCooldowns[key] = new(receivedAt, milliseconds + 100, source);
                    SignalNativeProbeCooldownChanged();
                }
                catch (Exception error) when (error is InvalidOperationException or InvalidDataException or ArgumentException or OverflowException)
                {
                    // Observe callbacks normally only write evidence. Keep
                    // parse faults visible to the next strict caller here.
                    nativeProbeCooldownFault = error;
                    SignalNativeProbeCooldownChanged();
                }
            }
        }

        internal bool Ready(object? wire, ushort key)
        {
            lock (nativeProbeCooldownGate)
            {
                Require(wire is not null && ReferenceEquals(nativeProbeCooldownWire, wire), "Native cooldown connection changed or closed.");
                if (nativeProbeCooldownFault is not null) throw new InvalidDataException("Native cooldown observation failed.", nativeProbeCooldownFault);
                return !nativeProbeCooldowns.TryGetValue(key, out var stamp) || stamp.Milliseconds <= elapsed(stamp.ReceivedAt);
            }
        }

        internal async Task Wait(object? wire, ushort key, string context)
        {
            var logged = false;
            while (true)
            {
                Task changed;
                double remaining;
                lock (nativeProbeCooldownGate)
                {
                    Require(wire is not null && ReferenceEquals(nativeProbeCooldownWire, wire),
                        "Native cooldown connection changed or closed while waiting.");
                    if (nativeProbeCooldownFault is not null)
                        throw new InvalidDataException("Native cooldown observation failed.", nativeProbeCooldownFault);
                    if (!nativeProbeCooldowns.TryGetValue(key, out var stamp)) return;
                    remaining = stamp.Milliseconds - elapsed(stamp.ReceivedAt);
                    if (remaining <= 0) return;
                    changed = nativeProbeCooldownChanged.Task;
                    if (!logged)
                    {
                        Console.WriteLine($"NATIVE cooldown {context}, group={key}, "
                            + $"source={stamp.Source}, remainingMs={remaining:F1}");
                        logged = true;
                    }
                }
                // Re-evaluate on either the known expiry or any actual server
                // update; a raw fallback wait cannot hide a later clear/reset.
                await Task.WhenAny(changed, delay(Math.Min(remaining, 30000)));
            }
        }
    }

    private sealed partial class Role
    {
        private readonly NativeProbeCooldownTracker nativeProbeCooldownTracker = new(Stopwatch.GetTimestamp,
            started => Stopwatch.GetElapsedTime(started).TotalMilliseconds,
            milliseconds => Task.Delay(TimeSpan.FromMilliseconds(milliseconds)));
        private NativePacketObservation? nativeProbeCooldownObservation;

        private void StopNativeProbeCooldownObservation()
        {
            nativeProbeCooldownTracker.Stop();
            nativeProbeCooldownObservation?.Dispose();
            nativeProbeCooldownObservation = null;
        }

        private void StartNativeProbeCooldownObservation(Native wire)
        {
            StopNativeProbeCooldownObservation();
            // Install before Zone admission and the profession-specific taps.
            nativeProbeCooldownTracker.Start(wire, nativeProbeCooldownDefinitions.Value);
            nativeProbeCooldownObservation = wire.Observe(packet =>
            {
                // Synchronous decoded receive path: cold server work before
                // this timestamp never consumes the observed cooldown.
                nativeProbeCooldownTracker.Observe(wire, packet);
                return false;
            }, 1);
        }

        internal Task WaitNativeProbeCooldown(PlayerSkillDefinition skill)
        {
            Require(skill.Source is not null, "Native cooldown wait requires the current raw skill source.");
            var definition = ReadNativeProbeCooldownDefinition(skill.SkillId, skill.Source!.RawFields);
            return nativeProbeCooldownTracker.Wait(zone, definition.Key, $"role={Character.Id}, skill={skill.SkillId}");
        }
    }

    // Explicit, fast packet/clock reproduction. It never evaluates the live
    // catalogue Lazy, opens a DB/socket, or waits out real skill durations.
    internal static async Task NativeCooldownObserverRepro()
    {
        static NativeProbeCooldownDefinition CurrentRow(ushort skill, string raw38, string raw75)
        {
            var fields = Enumerable.Repeat("", 87).ToArray();
            fields[37] = raw38; fields[74] = raw75;
            return ReadNativeProbeCooldownDefinition(skill, fields);
        }
        // Current C_Spell source23c80d...c3e2db66b6. The 132156 setup
        // records52987 raw38=20/raw75=52551,52988 raw38=50/raw75=52552.
        var definitions = new Dictionary<ushort, NativeProbeCooldownDefinition>
        {
            [52987] = CurrentRow(52987, "20", "52551"),
            [52551] = CurrentRow(52551, "20", "52551"),
            [52988] = CurrentRow(52988, "50", "52552"),
            [51604] = CurrentRow(51604, "300", "51604")
        };
        Require(definitions[52987] == new NativeProbeCooldownDefinition(52551, 2000)
            && definitions[52988] == new NativeProbeCooldownDefinition(52552, 5000),
            "Current cooldown fixture lost its independently recorded raw38/raw75 inputs.");
        // Exact accepted/refused S40994 from actor2939,142320/frames.json.
        var accepted = Convert.FromHexString("22A0FBCE00000000000000000100");
        var refused = Convert.FromHexString("22A0FBCE00000000000000000000");
        // Current18-byte S3857 with one remaining DWORD and one skill DWORD.
        var actualOneTenth = Convert.FromHexString("110F010001000100000001000100FBCE0000");
        Require(actualOneTenth.SequenceEqual(SkillCooldownPackets.Update(52987, 1)),
            "The raw cooldown frame no longer matches the current producer's format.");
        byte[] Remaining(uint tenths)
        {
            var packet = actualOneTenth.ToArray();
            BinaryPrimitives.WriteUInt32LittleEndian(packet.AsSpan(6), tenths);
            return packet;
        }
        var clock = new NativeCooldownTestClock();
        var tracker = new NativeProbeCooldownTracker(() => clock.Now, received => clock.Now - received, clock.Delay);
        var firstWire = new object();
        tracker.Start(firstWire, definitions);
        // Send at0; the server's actual acceptance is delayed until5000.
        clock.Advance(5000);
        tracker.Observe(firstWire, accepted);
        var wait = tracker.Wait(firstWire, 52551, "repro=late-accept/shared-alias");
        Require(!wait.IsCompleted && clock.LastDue == 7100,
            "Raw fallback was anchored to send time or failed to share the current variant's group.");
        Require(tracker.Wait(firstWire, 52552, "repro=independent-group").IsCompletedSuccessfully,
            "A different current group inherited this skill's cooldown.");
        clock.Advance(2099);
        Require(!wait.IsCompleted, "The accepted current two-second group became ready early.");
        clock.Advance(1);
        await wait.WaitAsync(TimeSpan.FromSeconds(2));
        tracker.Observe(firstWire, refused);
        Require(tracker.Wait(firstWire, 52551, "repro=refused-input").IsCompletedSuccessfully,
            "A refused native start created another cooldown.");

        tracker.Observe(firstWire, accepted);
        wait = tracker.Wait(firstWire, 52551, "repro=actual-shorter-duration");
        clock.Advance(100);
        var schedules = clock.ScheduledCount;
        tracker.Observe(firstWire, actualOneTenth);
        await clock.WaitForScheduleAfter(schedules).WaitAsync(TimeSpan.FromSeconds(2));
        Require(clock.LastDue == clock.Now + 200 && !wait.IsCompleted,
            "Actual remaining duration did not replace and wake the longer raw fallback.");
        clock.Advance(199);
        Require(!wait.IsCompleted, "The positive actual remaining duration lost its safety boundary.");
        clock.Advance(1);
        await wait.WaitAsync(TimeSpan.FromSeconds(2));

        tracker.Observe(firstWire, accepted);
        wait = tracker.Wait(firstWire, 52551, "repro=actual-longer-duration");
        clock.Advance(100);
        schedules = clock.ScheduledCount;
        tracker.Observe(firstWire, Remaining(50));
        await clock.WaitForScheduleAfter(schedules).WaitAsync(TimeSpan.FromSeconds(2));
        Require(clock.LastDue == clock.Now + 5100, "A longer actual cooldown did not extend the pending deadline.");
        clock.Advance(2001);
        Require(!wait.IsCompleted, "An obsolete raw deadline bypassed a later actual extension.");
        clock.Advance(3099);
        await wait.WaitAsync(TimeSpan.FromSeconds(2));

        tracker.Observe(firstWire, accepted);
        wait = tracker.Wait(firstWire, 52551, "repro=actual-clear");
        clock.Advance(100);
        schedules = clock.ScheduledCount;
        tracker.Observe(firstWire, Remaining(0));
        await clock.WaitForScheduleAfter(schedules).WaitAsync(TimeSpan.FromSeconds(2));
        Require(clock.LastDue == clock.Now + 100, "Explicit zero failed to clear the raw cooldown.");
        clock.Advance(100);
        await wait.WaitAsync(TimeSpan.FromSeconds(2));

        tracker.Observe(firstWire, accepted);
        var retiredWait = tracker.Wait(firstWire, 52551, "repro=retired-connection");
        var secondWire = new object();
        tracker.Start(secondWire, definitions);
        await RequireRetiredCooldownWait(retiredWait);
        tracker.Observe(firstWire, accepted);
        tracker.Observe(firstWire, Remaining(50));
        Require(tracker.Wait(secondWire, 52551, "repro=old-wire-isolation").IsCompletedSuccessfully,
            "An old connection's accepted/update callback contaminated a fresh Zone.");
        tracker.Observe(secondWire, accepted);
        retiredWait = tracker.Wait(secondWire, 52551, "repro=close");
        tracker.Stop();
        await RequireRetiredCooldownWait(retiredWait);
        tracker.Start(new object(), definitions);

        // Exact own Staff S40994/S16863, B43680 CUT10-001/team-B.json:
        // actor2964, cast40, native final228t versus current raw38=300t.
        // Variants below exercise only the same decoder/clock, not gameplay.
        var staffAccepted = Convert.FromHexString("22A094C900000000000000000100");
        var staffAction = Convert.FromHexString("DF4128000000940B000094C9E400000060760E440AF8044400000000F707000000000000000000");
        Require(staffAction.Length == 39 && BinaryPrimitives.ReadUInt32LittleEndian(staffAction.AsSpan(12)) == 228,
            "The retained B43680 own action lost its exact current final cooldown.");
        byte[] Action(ushort skill, uint cast, uint tenths, byte skip = 0)
        {
            var packet = staffAction.ToArray();
            BinaryPrimitives.WriteUInt32LittleEndian(packet.AsSpan(2), cast);
            BinaryPrimitives.WriteUInt16LittleEndian(packet.AsSpan(10), skill);
            BinaryPrimitives.WriteUInt32LittleEndian(packet.AsSpan(12), tenths);
            packet[38] = skip;
            return packet;
        }
        byte[] StaffRemaining(uint tenths)
        {
            var packet = Remaining(tenths);
            BinaryPrimitives.WriteUInt32LittleEndian(packet.AsSpan(14), 51604);
            return packet;
        }
        var actionWire = new object();
        tracker.Start(actionWire, definitions);
        tracker.Observe(actionWire, staffAccepted);
        wait = tracker.Wait(actionWire, 51604, "repro=raw30100/30000ms-scheduling-cap");
        var rawUntil = clock.Now + 30100;
        Require(clock.LastDue == clock.Now + 30000 && !wait.IsCompleted,
            "The full30100ms raw deadline must start with the existing bounded30000ms scheduling chunk.");
        schedules = clock.ScheduledCount;
        clock.Advance(30000);
        await clock.WaitForScheduleAfter(schedules).WaitAsync(TimeSpan.FromSeconds(2));
        Require(clock.LastDue == rawUntil && !wait.IsCompleted,
            "Reaching the scheduling cap must retain the actual raw deadline's final100ms.");
        clock.Advance(99);
        Require(!wait.IsCompleted, "The remaining raw cooldown became ready before its full deadline.");
        clock.Advance(1);
        await wait.WaitAsync(TimeSpan.FromSeconds(2));

        tracker.Start(actionWire, definitions);
        tracker.Observe(actionWire, staffAction);
        Require(tracker.Ready(actionWire, 51604), "An action without this connection's actual admission created a cooldown.");
        tracker.Observe(actionWire, staffAccepted);
        wait = tracker.Wait(actionWire, 51604, "repro=own-final-CD/raw-fallback");
        var rawFirstDue = clock.Now + 30000;
        Require(clock.LastDue == rawFirstDue && !wait.IsCompleted,
            "Current Staff raw fallback must retain its30100ms deadline with a bounded first30000ms wait.");
        tracker.Observe(actionWire, staffAction[..^1]);
        tracker.Observe(actionWire, Action(51604, 0, 228));
        tracker.Observe(actionWire, Action(51604, 40, 0));
        tracker.Observe(actionWire, Action(51604, 40, 228, 1));
        tracker.Observe(actionWire, Action(ushort.MaxValue, 40, 228));
        tracker.Observe(actionWire, Action(52988, 40, 228));
        var peerAction = staffAction.ToArray();
        BinaryPrimitives.WriteUInt16LittleEndian(peerAction, MonsterSkillEventPackets.ActionMessage);
        tracker.Observe(actionWire, peerAction);
        tracker.Observe(firstWire, staffAction);
        Require(clock.LastDue == rawFirstDue && !tracker.Ready(actionWire, 51604),
            "Unknown/default/skip/no-cast/wrong-key/peer/old-wire action changed the actual raw fallback.");
        clock.Advance(100);
        schedules = clock.ScheduledCount;
        tracker.Observe(actionWire, staffAction);
        await clock.WaitForScheduleAfter(schedules).WaitAsync(TimeSpan.FromSeconds(2));
        Require(clock.LastDue == clock.Now + 22900 && !wait.IsCompleted,
            "Own final228t did not replace and wake raw300t from actual action receive time.");
        clock.Advance(22899);
        Require(!wait.IsCompleted, "Own final action cooldown lost its strict guard boundary.");
        clock.Advance(1);
        await wait.WaitAsync(TimeSpan.FromSeconds(2));
        tracker.Observe(actionWire, staffAction);
        Require(tracker.Ready(actionWire, 51604), "A repeated action restarted its already consumed final cooldown.");

        // Consume a same-key alias only once, then permit ordinary later S3857.
        tracker.Start(actionWire, definitions);
        tracker.Observe(actionWire, accepted); //52987 -> raw75 key52551.
        wait = tracker.Wait(actionWire, 52551, "repro=own-action/shared-alias");
        schedules = clock.ScheduledCount;
        tracker.Observe(actionWire, Action(52551, 41, 1));
        await clock.WaitForScheduleAfter(schedules).WaitAsync(TimeSpan.FromSeconds(2));
        Require(clock.LastDue == clock.Now + 200, "Same-key action alias failed to replace only its accepted fallback.");
        schedules = clock.ScheduledCount;
        tracker.Observe(actionWire, Remaining(0));
        await clock.WaitForScheduleAfter(schedules).WaitAsync(TimeSpan.FromSeconds(2));
        Require(clock.LastDue == clock.Now + 100, "Later explicit S3857 could not clear an action-derived cooldown.");
        clock.Advance(100);
        await wait.WaitAsync(TimeSpan.FromSeconds(2));
        tracker.Observe(actionWire, accepted);
        wait = tracker.Wait(actionWire, 52551, "repro=duplicate-cast-cannot-reconsume-new-fallback");
        rawUntil = clock.Now + 2100;
        tracker.Observe(actionWire, Action(52551, 41, 1));
        Require(clock.LastDue == rawUntil && !wait.IsCompleted, "A duplicate cast consumed a subsequent fallback twice.");
        clock.Advance(2100);
        await wait.WaitAsync(TimeSpan.FromSeconds(2));

        tracker.Start(actionWire, definitions);
        tracker.Observe(actionWire, staffAccepted);
        tracker.Observe(actionWire, StaffRemaining(10));
        wait = tracker.Wait(actionWire, 51604, "repro=explicit-remaining-precedes-own-action");
        var explicitUntil = clock.Now + 1100;
        tracker.Observe(actionWire, staffAction);
        Require(clock.LastDue == explicitUntil, "Own action replaced a more explicit S3857 remaining update.");
        clock.Advance(1100);
        await wait.WaitAsync(TimeSpan.FromSeconds(2));

        // A malformed recognized frame must remain visible, rather than fall
        // back silently or make a strict caller retry the rejected request.
        var malformedWire = new object();
        tracker.Start(malformedWire, definitions);
        var malformed = actualOneTenth.ToArray(); malformed[10] = 2;
        tracker.Observe(malformedWire, malformed);
        var failed = false;
        try { await tracker.Wait(malformedWire, 52551, "repro=malformed-vector"); }
        catch (InvalidDataException) { failed = true; }
        Require(failed, "An unmapped cooldown vector was silently ignored.");
        Console.WriteLine("PASS native cooldown observer: actual raw52987/shared52551, late acceptance, exact expiry, refusal, actual shorten/extend/zero, old Zone/close isolation, malformed vector, exact own Staff228t/raw300t, action aliases/once/guard, explicit S3857 priority, ignored unknown/default/skip/no-cast/wrong-key/peer actions; no DB/socket or real-duration sleep.");
    }

    private static async Task RequireRetiredCooldownWait(Task wait)
    {
        var failed = false;
        try { await wait.WaitAsync(TimeSpan.FromSeconds(2)); }
        catch (InvalidOperationException) { failed = true; }
        Require(failed, "A closed or replaced Zone left a cooldown waiter alive or silently successful.");
    }

    private sealed class NativeCooldownTestClock
    {
        private readonly object gate = new();
        private readonly List<(long Due, TaskCompletionSource<bool> Ready)> pending = [];
        private long now, lastDue;
        private int scheduledCount;
        private TaskCompletionSource<bool> scheduledChanged = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal long Now => Volatile.Read(ref now);
        internal long LastDue { get { lock (gate) return lastDue; } }
        internal int ScheduledCount { get { lock (gate) return scheduledCount; } }
        internal Task Delay(double milliseconds)
        {
            var ready = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            TaskCompletionSource<bool> changed;
            lock (gate)
            {
                lastDue = checked(now + (long)Math.Ceiling(milliseconds));
                pending.Add((lastDue, ready)); scheduledCount++;
                changed = scheduledChanged;
                scheduledChanged = new(TaskCreationOptions.RunContinuationsAsynchronously);
            }
            changed.TrySetResult(true);
            return ready.Task;
        }
        internal void Advance(long milliseconds)
        {
            TaskCompletionSource<bool>[] due;
            lock (gate)
            {
                now = checked(now + milliseconds);
                due = pending.Where(item => item.Due <= now).Select(item => item.Ready).ToArray();
                pending.RemoveAll(item => item.Due <= now);
            }
            foreach (var ready in due) ready.TrySetResult(true);
        }
        internal async Task WaitForScheduleAfter(int previous)
        {
            while (true)
            {
                Task changed;
                lock (gate)
                {
                    if (scheduledCount > previous) return;
                    changed = scheduledChanged.Task;
                }
                await changed;
            }
        }
    }
}
