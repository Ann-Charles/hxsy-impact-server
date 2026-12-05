using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static partial class FiveServiceLiveProtocolTests
{
    private sealed class ReflectionUnestablished(string message) : Exception(message);
    private sealed record ReflectionBirth(long Observer, long At, uint Actor, ushort Template, ushort WireLevel,
        uint Hp, uint Maximum, ScenePoint Position, uint Flags, string Hex);
    private sealed record ReflectionRatio(BossEidolonHealth Reflection, BossOrdinaryResult[] NearbyOrdinary,
        BossEidolonHealth[] NearbyOwnHp, bool InputHpIsolated, long? Expected, long Actual, bool? Matches);
    private sealed record ReflectionWindow(string Phase, long StartedAt, long HealthSnapshotAt, long EndedAt, BossHealth[] Before,
        BossHealth[] After, long BossBefore, long BossAfter, BossOrdinaryResult[] Incoming,
        BossEidolonHealth[] OwnHp, BossEidolonHealth[] BossHp, BossEidolonHealth[] ReflectedHp,
        bool SnapshotBoundaryQuiet, bool BossLedgerMatched, bool Passed, string NumericStatus, ReflectionRatio[] CandidateRatios, string Boundary);

    internal static async Task ShieldReflection()
    {
        var resources = Resources(); var skills = new ClientSkillCatalog(resources);
        var variables = new ClientSpellVariableCatalog(resources);
        var effects = new CurrentSkillEffectCatalog(resources);
        var skill = skills.GetByClientId(51404) ?? throw new InvalidDataException("Current51404 absent.");
        var root = effects.Programs.Get(51370).Program ?? throw new InvalidDataException("Current left60 reflection root absent.");
        var reflect = root.Definition.OrdinaryMacros.Single(m => m.Kind == 2037);
        Require(root.Gaps.Count == 0 && reflect.Command?.Parameters is { Count: 6 } p
            && p[0] == 100 && p[1] == 20 && p.Skip(2).All(v => v == 0),
            "Current complete left reflection source differs; no fixed-rate fallback or forced probability.");
        var reflectionRate = checked((int)reflect.Command!.Parameters[1]);
        var scenes = new ClientSceneCatalog(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256);
        var biology = scenes.GetBiologyDefinition(61103);
        var monster = new ClientMonsterSkillCatalog(resources).Get(biology)
            ?? throw new InvalidDataException("Current canonical61103 combat absent.");
        Require(monster.Gaps.Count == 0 && monster.Actions.Values.All(a => a.EffectGaps.Count == 0),
            "Reflection needs the complete unchanged canonical Boss graph.");
        var waitSeconds = int.TryParse(Environment.GetEnvironmentVariable("HXSY_SHIELD_REFLECTION_WAIT_SECONDS"), out var configured) ? configured : 45;
        Require(waitSeconds is >= 20 and <= 60, "Each reflection observation must be bounded to20..60s.");
        var evidence = Path.GetFullPath(Environment.GetEnvironmentVariable("HXSY_SHIELD_REFLECTION_EVIDENCE")
            ?? "work/logs/20261018/shield-reflection-" + DateTimeOffset.UtcNow.ToString("HHmmss"));
        Directory.CreateDirectory(evidence);
        var assemblyX = Environment.GetEnvironmentVariable("HXSY_SHIELD_REFLECTION_ASSEMBLY_X");
        var assemblyY = Environment.GetEnvironmentVariable("HXSY_SHIELD_REFLECTION_ASSEMBLY_Y");
        ScenePoint? assembly = null;
        if (assemblyX is not null || assemblyY is not null)
        {
            Require(float.TryParse(assemblyX, NumberStyles.Float, CultureInfo.InvariantCulture, out var x)
                && float.TryParse(assemblyY, NumberStyles.Float, CultureInfo.InvariantCulture, out var y)
                && float.IsFinite(x) && float.IsFinite(y), "Both optional reflection assembly coordinates must be finite.");
            assembly = new(float.Parse(assemblyX!, CultureInfo.InvariantCulture), float.Parse(assemblyY!, CultureInfo.InvariantCulture));
        }
        var mapPath = Path.GetFullPath(Environment.GetEnvironmentVariable("HXSY_SHIELD_REFLECTION_MAP_LOG")
            ?? throw new InvalidOperationException("HXSY_SHIELD_REFLECTION_MAP_LOG must name the actual deployed Map stdout."));
        var mapCapture = new ShieldProbeMapCapture(mapPath, Environment.GetEnvironmentVariable("HXSY_SHIELD_REFLECTION_MAP_STDERR"));
        (string Name, string Key)[] names = [("剑盾", "shield"), ("小竖琴", "harp"), ("双手杖", "staff"),
            ("法书", "book"), ("魔枪", "lance"), ("圣剑", "holy")];
        await using var roster = new PersistentCombatRoster(Directory.GetCurrentDirectory(), 1,
            names.Select(n => (Mask: skills.Classes.Single(c => c.Name == n.Name).ClassMask, n.Key, Name: "组测" + n.Name)).ToArray(),
            "six-profession-party-experts60", readExistingOnly: true);
        var members = roster.LoadExisting().Where(m => m.Character.Id is 2962 or 2963).ToArray();
        Require(members.Length == 2 && members.Single(m => m.Character.Id == 2962).Character.ClassId == skill.ClassMask
            && members.Single(m => m.Character.Id == 2963).Character.ClassId == skills.Classes.Single(c => c.Name == "小竖琴").ClassMask,
            "Reflection needs the two existing distinct shield/harp identities.");
        var beforeOwners = members.ToDictionary(m => m.Character.Id, m => roster.ReadOwner(m.Character));
        Require(beforeOwners.Values.All(o => !o.OwnerPresent), "Reflection cannot replace a live owner.");
        var wire = new ConcurrentQueue<BossNativeFrame>(); var roles = new List<Role>(); var taps = new List<NativePacketObservation>();
        var receiveWatches = new List<ShieldProbeObserverWatch>();
        var recoveries = new ConcurrentQueue<PartyCastReceipt>(); var recoveryObservations = new ConcurrentQueue<BossCastObservation>();
        var failures = new ConcurrentQueue<BossLocalFailure>(); var checkpoints = new List<object>(); var windows = new List<ReflectionWindow>();
        var casts = new List<PartyCastReceipt>(); var clockAt = Stopwatch.GetTimestamp(); var clockUtc = DateTimeOffset.UtcNow;
        var phase = "reflection/admission"; Role? shield = null, harp = null; uint boss = 0; long combatAt = 0, lastHealAt = 0;
        BossEidolonBuff? carrier = null, removal = null; ReflectionBirth? earliestBirth = null;
        object? completion = null; Exception? primary = null;
        string[] ownerFaults = []; uint[] originalRoad = [];
        var admittedIds = new HashSet<long>();
        try
        {
            await Healthy();
            foreach (var member in members)
            {
                var role = new Role(member.Character, member.Account, member.Password);
                role.bossExpectedTemplates = new HashSet<uint> { 61103 };
                role.onZoneOpened = native =>
                {
                    role.ResetPartyView(); role.ResetBookStaffHarpNative(); role.bossNativeActors.Clear();
                    role.eidolonNativeActors.Clear(); role.eidolonNativeSlots.Clear();
                    var tap = native.Observe(packet =>
                    {
                        role.ObservePartyRegistration(packet, resources); role.ObservePartyActor(packet);
                        role.ObserveWhipResource(packet); role.ObserveBookStaffHarpNative(packet);
                        role.ObserveBossNative(packet); role.ObserveEidolonNative(packet);
                        wire.Enqueue(new(role.Character.Id, Volatile.Read(ref phase), Stopwatch.GetTimestamp(), Id(packet), Convert.ToHexString(packet)));
                        if (Id(packet) == RequestFailurePackets.FailureMessage) native.AcknowledgeExpectedFailure(packet);
                        return false;
                    }, 1);
                    taps.Add(tap); receiveWatches.Add(new(role.Character.Id, tap.ReadAsync(CancellationToken.None).AsTask()));
                };
                roles.Add(role); await role.Connect(initializeGm: false);
                Require(role.BossMap == 3 && role.BossOwnHp > 0 && role.eidolonNativeActors.IsEmpty,
                    "Reflection requires natural living map3 owners and no active pet.");
                var admitted = roster.ReadOwner(member.Character);
                Require(admitted.OwnerPresent && admitted.OwnerEpoch == beforeOwners[member.Character.Id].OwnerEpoch + 1,
                    "Actual reflection admission epoch differs.");
                admittedIds.Add(member.Character.Id);
            }
            shield = roles.Single(r => r.Character.Id == 2962); harp = roles.Single(r => r.Character.Id == 2963);
            var saved = new CharacterProgressStore(roster.Target).GetOrCreate(shield.Character);
            originalRoad = saved.AdventureRoadNodes.ToArray();
            Require(saved.WeaponExpert.Weapons.TryGetValue(saved.ClassMask, out var branches) && branches[0].Level >= 60,
                "Reflection does not manufacture left specialization experience.");
            var expected = new ClientWeaponExpertEffectCatalog(resources).Project(saved with {
                WeaponExpert = saved.WeaponExpert with { SelectedBranch = 0 } },
                new PlayerAttributeFactory(2962, PlayerAttributeMacroFactory.QualifiedDefinitions));
            shield.partyExpectedGrants = expected.GrantedSkills; shield.partyExpectedSwaps = expected.SwappedSkills;
            if (saved.WeaponExpert.SelectedBranch != 0) await shield.SelectWhipExpert(0);
            await WaitWhipNativeGrants(shield.partyLearned, expected.GrantedSkills, expected.SwappedSkills);
            Require(shield.partyLearned.GetValueOrDefault(skill.SkillId) > 0 && harp.partyLearned.GetValueOrDefault((ushort)51703) > 0,
                "Actual native reflection/healing registration absent.");
            var timing = sharedBossCastTiming.Value.Get(shield, skill);
            await Write("sources.json", new { resources.GameSha256, resources.PackageIndexSha256, SavedProfile = saved,
                MapStreams = mapCapture.Proof(),
                SelectedBranch = 0, ActualNativeLearned = shield.partyLearned.OrderBy(x => x.Key), Skill = skill, Timing = timing,
                Root = root.Definition, ReflectionMacro = reflect,
                LeftRoutes = new ClientWeaponExpertCatalog(resources).Route(saved.ClassMask, 0).Select(r => new { r.Id, Effects = r.EffectsAt(branches![0].Level) }),
                RootBoundary = "51404 input, left60 qualified51370 source. Raw event slots/condition/selfHP and ordinary2037 remain separate. Wire does not carry instanceGUID.",
                Biology = new { biology.ClientId, biology.DisplayName, biology.TemplateLevel, biology.TemplateMaxHp },
                BossActions = monster.Actions.Values.Select(a => new { a.Definition.SkillId, a.Definition.EffectIds, a.Hits, a.End, a.Cooldown }),
                Assembly = assembly, OwnerBefore = beforeOwners });
            await shield.Gm("gm team " + shield.Character.Id); await harp.Gm("gm team " + shield.Character.Id);
            await Wait(() => roles.All(r => !r.CaptureCasterNative().Buffs.Any(b => !b.AdvertisedExpired && b.Effect is 51370 or 51123 or 51410)),
                "Prior reflection/block/transfer did not naturally expire.", 45000);
            // Gather before birth even with no override: waiting for a remote
            // helper's birth visibility before moving would invert the AOI precondition.
            var point = assembly ?? shield.CaptureBossHealth().Position;
            foreach (var role in roles) await role.ReturnToPartyBoss(point);
            checkpoints.Add(new { Phase = "pre-encounter-real-assembly", Requested = point,
                PositionSource = assembly is null ? "actual-shield-native-current-position" : "HXSY_SHIELD_REFLECTION_ASSEMBLY_X/Y",
                Actual = roles.Select(r => r.CaptureBossHealth()).ToArray() });
            foreach (var role in roles)
            {
                var before = role.CaptureBossHealth();
                if (before.Hp < before.Maximum) await role.PrepareNativeProbeHealth("gm heal", hp => hp == role.CaptureBossHealth().Maximum,
                    "reflection/before-new-Boss-birth");
                var after = role.CaptureBossHealth(); Require(after.Hp == after.Maximum, "One initial pre-birth heal did not reach full actual HP.");
                checkpoints.Add(new { Phase = "one-time-initial-health", role.Character.Id, Before = before, After = after,
                    Command = before.Hp < before.Maximum ? "gm heal" : "already-full-no-command" });
            }
            await StopBossTeamDamage(roles);
            phase = "reflection/natural-birth";
            var birthAt = Stopwatch.GetTimestamp();
            boss = await shield.SpawnNaturalBoss(61103);
            await Wait(() => roles.All(r => r.bossNativeActors.ContainsKey(boss) && wire.Any(f => f.Observer == r.Character.Id
                && f.Opcode == SceneEntityPackets.SpawnMessage && Convert.FromHexString(f.Hex) is { Length: >= 8 } b
                && BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(2)) == boss)), "Both native owners lack the actual raw Boss birth.", 15000);
            // The GM acknowledgement names the actor before asynchronous own
            // birth packets necessarily arrive. Absence during this bounded
            // birth wait is not death. Keep the original birth budget start.
            combatAt = birthAt;
            var birthFrame = wire.Where(f => f.Opcode == SceneEntityPackets.SpawnMessage
                && Convert.FromHexString(f.Hex) is { Length: >= 8 } b && BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(2)) == boss).MinBy(f => f.At);
            Require(birthFrame is not null, "The exact Boss has no original native birth frame.");
            earliestBirth = ReadReflectionBirth(birthFrame!);
            Require(earliestBirth.Template == biology.ClientId && earliestBirth.Maximum == biology.TemplateMaxHp,
                "Earliest raw canonical birth differs; current key6-adjusted snapshots do not replace birth proof.");
            checkpoints.Add(new { Phase = "earliest-raw-Boss-birth", Birth = earliestBirth,
                ObservedSnapshots = roles.Select(r => new { r.Character.Id, State = r.bossNativeActors.GetValueOrDefault(boss) }).ToArray(),
                Boundary = "Original S36124 current/max HP mask and values, before later S53742 key6. Mutable per-view Maximum is a later snapshot, never birth." });
            // Tank pulls once. The helper remains off the observed Boss axis.
            var origin = shield.BossCurrentTargetPosition(boss);
            await shield.ReturnToPartyBoss(new(origin.X + 2.5f, origin.Y));
            await harp.ReturnToPartyBoss(new(origin.X + 2.5f, origin.Y + 8));
            checkpoints.Add(new { Phase = "real-tank-helper-position", Origin = origin, Actual = roles.Select(r => r.CaptureBossHealth()).ToArray() });
            await WaitBossOrdinaryReady(shield, wire, boss, combatAt, 300, "reflection/single-pull");
            var pullAt = Stopwatch.GetTimestamp();
            await shield.PartyWire.Send(new PacketWriter(CombatRequests.OrdinaryAttackMessage).U32(boss).Byte(0).Build());
            try { await Wait(() => wire.Any(f => f.Observer == shield.Character.Id && f.At >= pullAt
                && IsBossOrdinaryDamage(f, 2962, boss)), "The single actual pull did not establish positive damage/threat.", 10000); }
            finally { await StopBossTeamDamage(roles); }
            var baseline = await Observe("reflection/baseline", false, Stopwatch.GetTimestamp()); windows.Add(baseline); await Save();
            if (!baseline.Passed) throw new ReflectionUnestablished("Baseline natural ordinary damage/ownHP without reflection was not observed.");
            phase = "reflection/actual51404-once";
            await shield.WaitNativeProbeCooldown(skill).WaitAsync(TimeSpan.FromSeconds(waitSeconds));
            await WaitBossOrdinaryReady(shield, wire, boss, combatAt, 300, phase);
            await Wait(() => shield.BossCommonCastGate(skills, wire).Ready, "Actual caster global/action gate remains busy.", waitSeconds * 1000);
            Require(!LiveOwn(51370), "A source is already active; no refresh is permitted.");
            var activeSnapshotAt = Stopwatch.GetTimestamp(); var activeBefore = roles.Select(r => r.CaptureBossHealth()).ToArray();
            var activeBossBefore = shield.bossNativeActors[boss].Hp;
            var activeSnapshotEnd = Stopwatch.GetTimestamp();
            using (var limit = new CancellationTokenSource(TimeSpan.FromSeconds(waitSeconds)))
                casts.Add(await shield.PartyCast(skill, [2962], phase, timing.SourceObservationMilliseconds, allowPrimaryMissRetry: false,
                    preparePositivePosition: false, prepareHealingRoom: false, cancellationToken: limit.Token));
            var cast = casts.Single();
            Require(!cast.Rejected && cast.Failures == 0 && cast.Cancellations == 0, "51404 has an explicit rejection/failure/cancellation.");
            if (!cast.Accepted) throw new ReflectionUnestablished("51404 has no admission proof in its full sourced observation window.");
            carrier = Buffs().FirstOrDefault(b => !b.Removal && b.Effect == 51370 && b.At >= cast.RequestSentTimestamp);
            if (carrier is null) throw new ReflectionUnestablished("51404 did not publish its accurate formal51370/source in the complete window.");
            Require(carrier.SourceKey != 0 && carrier.Stacks == 1 && carrier.RemainingTenths > 0,
                "Formal reflection source/lifetime shape is unqualified.");
            var active = await Observe("reflection/active-exact-source", true, activeSnapshotAt, activeBefore, activeBossBefore, activeSnapshotEnd);
            windows.Add(active); await Save();
            // Never refresh. Preserve expiry even when the finite active sample was a natural miss/unobserved.
            phase = "reflection/wait-original-remove";
            await Wait(() => (removal = Removal()) is not null, "The exact original51370 source never published removal.",
                checked(Math.Min(60000, carrier.RemainingTenths * 100 + 15000)), maintain: true);
            // Captured incoming hits may commit their reflection after a Buff is removed.
            // Retain them, then wait for the prior full action and a quiet source gap.
            await Wait(() => OldActionFinished() && !RecentReflection(2000), "Old captured reflection/action did not drain after removal.", waitSeconds * 1000, maintain: true);
            var expired = await Observe("reflection/expired-new-natural-hit", false, Stopwatch.GetTimestamp());
            windows.Add(expired); await Save();
            completion = new { Completed = true, Passed = baseline.Passed && active.Passed && expired.Passed,
                Baseline = baseline, Active = active, Carrier = carrier, Removal = removal, Expired = expired,
                Casts = casts.Count, Retained = true, BossVictory = false,
                Boundary = "One actual51404. Accurate51370 source/HP and natural removal only; probability self-heal, isolated20percent/15percent, GUI, other roots and Boss victory remain separate." };
            if (active.CandidateRatios.Any(r => r.Matches == false))
                throw new InvalidOperationException("Wire-isolated receivedHP and current reflection integer candidate disagree; exact frames retained.");
            if (!(baseline.Passed && active.Passed && expired.Passed))
                throw new ReflectionUnestablished("Three natural reflection/lifetime gates remain incomplete; raw Miss/HP/coalescing retained.");
            await Healthy();
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        { primary = error; await Write("failure.json", new { Phase = phase, Classification = error is ReflectionUnestablished ? "observation-incomplete" : "failure-requires-review", Error = error.ToString(), Retained = true }); throw; }
        finally
        {
            foreach (var role in roles)
                try { await role.Close(); await WaitReleased(roster.Target, role.Character); }
                catch (Exception error) when (error is not OutOfMemoryException)
                { failures.Enqueue(new(role.Character.Id, null, "normal-release", Stopwatch.GetTimestamp(), error.ToString(), "Retain exact owner; no clearing.")); primary ??= error; }
            foreach (var tap in taps) tap.Dispose();
            await Save();
            var persisted = shield is null ? null : new CharacterProgressStore(roster.Target).GetOrCreate(shield.Character);
            var owners = members.Select(m => new { m.Character.Id, Before = beforeOwners[m.Character.Id], After = roster.ReadOwner(m.Character) }).ToArray();
            var confirmed = admittedIds.Count == members.Length && !failures.Any(f => f.Phase == "normal-release")
                && owners.All(o => !o.After.OwnerPresent && o.After.OwnerEpoch == o.Before.OwnerEpoch + 1 && o.After.LeaseUntilUtcMs == 0);
            var unchangedRoad = persisted is not null && persisted.AdventureRoadNodes.Order().SequenceEqual(originalRoad.Order());
            if (primary is null && (!confirmed || !unchangedRoad || persisted?.WeaponExpert.SelectedBranch != 0 || ownerFaults.Length != 0))
                primary = new InvalidOperationException("Final Confirmed generation/branch/Road or scoped clock-fault gate failed; release evidence retained.");
            await Write("release.json", new { Owners = owners,
                Confirmed = confirmed, Retained = true, Failure = primary?.ToString(), UnchangedRoad = unchangedRoad,
                SelectedBranch = persisted?.WeaponExpert.SelectedBranch, Road = persisted?.AdventureRoadNodes,
                ControlledBossRetained = boss == 0 ? null : shield?.bossNativeActors.GetValueOrDefault(boss), BossVictory = false });
        }
        if (primary is not null) throw primary;
        if (completion is not null) await Write("complete.json", completion);

        BossEidolonBuff[] Buffs() => wire.Where(f => f.Observer == 2962 && f.Opcode is BuffPackets.AddMessage or BuffPackets.RemoveMessage)
            .Select(ReadBossEidolonBuff).Where(b => b.Target == 2962).OrderBy(b => b.At).ToArray();
        bool LiveOwn(uint effect) => shield?.CaptureCasterNative().Buffs.Any(b => b.Effect == effect && !b.AdvertisedExpired) == true;
        BossEidolonBuff? Removal() => carrier is null ? null : Buffs().FirstOrDefault(b => b.Removal && b.Effect == 51370
            && b.SourceKey == carrier!.SourceKey && b.At > carrier!.At);
        BossEidolonHealth[] Health(long from = 0) => wire.Where(f => f.Observer == 2962 && f.At >= from)
            .Select(ReadBossEidolonHealth).OfType<BossEidolonHealth>().ToArray();
        BossEidolonHealth[] Reflections(long from = 0) => Health(from).Where(h => h.Source == 2962 && h.Target == boss && h.Effect == 51370 && h.Delta < 0).ToArray();
        bool RecentReflection(int milliseconds) => Reflections().Any(h => Stopwatch.GetElapsedTime(h.At).TotalMilliseconds < milliseconds);
        bool OldActionFinished()
        {
            var action = wire.Where(f => f.Observer == 2962 && f.Opcode == MonsterSkillEventPackets.ActionMessage)
                .Where(f => Convert.FromHexString(f.Hex) is { Length: >= 12 } b && BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(8)) == boss).MaxBy(f => f.At);
            return action is null || monster.Actions.TryGetValue(BinaryPrimitives.ReadUInt16LittleEndian(Convert.FromHexString(action.Hex).AsSpan(6)), out var a)
                && Stopwatch.GetElapsedTime(action.At) > a.End + TimeSpan.FromMilliseconds(1500);
        }
        void Check()
        {
            ReadMap(); Require(ownerFaults.Length == 0, "Actual scoped Map stdout/stderr observer/clock/publication fault: " + string.Join('\n', ownerFaults));
            RequireShieldProbeTransport(roles, receiveWatches);
            Require(roles.All(r => r.BossOwnHp > 0), "A real participant died; no revival or combat GM health.");
            Require(roles.All(r => r.eidolonNativeActors.IsEmpty), "An active pet appeared; reflection source isolation is no longer established.");
            if (combatAt != 0) Require(Stopwatch.GetElapsedTime(combatAt).TotalSeconds < 300 && shield!.PartyTargetAlive(boss), "Natural encounter died/expired its300s bound.");
        }
        async Task Maintain()
        {
            Check();
            if (combatAt == 0 || lastHealAt != 0 && Stopwatch.GetElapsedTime(lastHealAt).TotalSeconds < 2
                || roles.All(r => r.BossOwnHp * 4 >= r.CaptureBossHealth().Maximum * 3)) return;
            lastHealAt = Stopwatch.GetTimestamp();
            await HealDuringBossPause(roles, skills, variables, wire, recoveries, recoveryObservations, failures,
                phase + "/real-friendly-recovery", 4500, 7000);
            Check();
        }
        async Task Wait(Func<bool> ready, string error, int milliseconds, bool maintain = false)
        {
            var at = Stopwatch.GetTimestamp();
            while (!ready()) { Check(); if (Stopwatch.GetElapsedTime(at).TotalMilliseconds > milliseconds) throw new ReflectionUnestablished(error);
                if (maintain) await Maintain(); await Task.Delay(25); }
        }
        async Task<ReflectionWindow> Observe(string label, bool positive, long since, BossHealth[]? before = null,
            long? bossBefore = null, long snapshotAt = 0)
        {
            phase = label; before ??= roles.Select(r => r.CaptureBossHealth()).ToArray(); bossBefore ??= shield!.bossNativeActors[boss].Hp;
            if (snapshotAt == 0) snapshotAt = Stopwatch.GetTimestamp();
            var begun = Stopwatch.GetTimestamp(); ReflectionWindow last;
            while (true)
            {
                Check(); var now = Stopwatch.GetTimestamp(); var raw = wire.Where(f => f.Observer == 2962 && f.At >= since && f.At <= now).ToArray();
                var lower = positive ? Math.Max(since, carrier!.At + Stopwatch.Frequency / 2) : since;
                var end = positive && Removal() is { } removed ? removed.At : now;
                var incoming = raw.Where(f => f.At >= lower && f.At < end && IsBossOrdinaryDamage(f, boss, 2962)).Select(ReadBossOrdinary)
                    .Where(hit => NewOrdinary(hit, lower)).ToArray();
                var hp = raw.Select(ReadBossEidolonHealth).OfType<BossEidolonHealth>().ToArray();
                var bossHp = hp.Where(h => h.Target == boss).ToArray(); var ownHp = hp.Where(h => h.Target == 2962).ToArray();
                var reflected = hp.Where(h => h.Target == boss && h.Source == 2962 && h.Effect == 51370 && h.Delta < 0).ToArray();
                var actualBoss = shield!.bossNativeActors[boss].Hp;
                var ledger = actualBoss - bossBefore.Value == bossHp.Sum(h => h.Delta);
                var snapshotQuiet = !bossHp.Any(h => h.At >= since && h.At <= snapshotAt);
                var observed = incoming.Any(i => ownHp.Any(h => h.At >= lower && h.At < end && h.Delta < 0
                    && Math.Abs(Stopwatch.GetElapsedTime(i.At, h.At).TotalMilliseconds) <= 250));
                var pairs = reflected.Where(h => h.At >= lower && h.At < end).Select(h =>
                {
                    var nearby = incoming.Where(i => Math.Abs(Stopwatch.GetElapsedTime(i.At, h.At).TotalMilliseconds) <= 500).ToArray();
                    var own = ownHp.Where(v => Math.Abs(Stopwatch.GetElapsedTime(v.At, h.At).TotalMilliseconds) <= 1000).ToArray();
                    var otherHits = raw.Where(f => Math.Abs(Stopwatch.GetElapsedTime(f.At, h.At).TotalMilliseconds) <= 1000)
                        .Any(f => f.Opcode == SkillResultPackets.Message
                            && WhipReadDamage(Convert.FromHexString(f.Hex)) is { } r && r.Target == 2962 && r.Value > 0
                            || f.Opcode == OrdinaryMeleePackets.Message && ReadBossOrdinary(f) is { } melee
                            && melee.Source != boss && melee.Source != 0 && melee.Target == 2962 && melee.Amount > 0 && melee.Animation == ushort.MaxValue);
                    // A source-less/coalesced property delta is not sufficient
                    // while any unresolved/periodic native owner source exists.
                    var quietRoots = shield!.CaptureCasterNative().Buffs.Where(b => !b.AdvertisedExpired).All(b =>
                        effects.Programs.Get(b.Effect).Program is { Gaps.Count: 0, PeriodicHealth.Count: 0, PeriodicCommands.Count: 0 });
                    var isolated = nearby.Length == 1 && own.Length == 1 && own[0].Delta == -nearby[0].Amount && !otherHits && quietRoots;
                    long? expectedLoss = isolated ? checked((long)nearby[0].Amount * reflectionRate / 100) : null;
                    return new ReflectionRatio(h, nearby, own, isolated, expectedLoss, -h.Delta, expectedLoss is null ? null : expectedLoss == -h.Delta);
                }).ToArray();
                var singleSource = !positive || !Buffs().Any(b => b.At >= carrier!.At && !b.Removal && b.Effect == 51370 && b.SourceKey != carrier!.SourceKey);
                var numericMismatch = pairs.Any(pair => pair.Matches == false);
                var passed = observed && snapshotQuiet && ledger && singleSource && !numericMismatch
                    && (positive ? pairs.Any(pair => pair.NearbyOrdinary.Length > 0) : reflected.Length == 0);
                var numericStatus = numericMismatch ? "isolated-native-input-candidate20percent-mismatch"
                    : pairs.Any(pair => pair.InputHpIsolated) ? "isolated-native-input-candidate20percent-matched"
                    : "unisolated-actual-input-hp/self-heal/coalescing";
                last = new(label, since, snapshotAt, now, before, roles.Select(r => r.CaptureBossHealth()).ToArray(), bossBefore.Value, actualBoss,
                    incoming, ownHp, bossHp, reflected, snapshotQuiet, ledger, passed, numericStatus, pairs,
                    "Only a new own-stream Boss ordinary Started after the phase boundary qualifies its cut.51370 S45144 is BossHP once; netHP/self-heal never supplies a guessed basis. Isolated numeric comparison needs exactly one equal ownHP loss and no other nearby hit. Unique wire effect/sourceKey lifetime is not an instanceGUID.");
                if (numericMismatch) return last;
                if (passed && Stopwatch.GetElapsedTime(begun).TotalSeconds >= 2) return last;
                if (Stopwatch.GetElapsedTime(begun).TotalSeconds >= waitSeconds || positive && Removal() is not null) return last;
                await Maintain(); await Task.Delay(25);
            }
        }
        bool NewOrdinary(BossOrdinaryResult hit, long lower)
        {
            var started = wire.Where(f => f.Observer == 2962 && f.Opcode == OrdinaryMeleePackets.Message && f.At <= hit.At)
                .Select(ReadBossOrdinary).Where(r => r.Source == boss && r.Target == 2962 && r.Animation is > 0 and < ushort.MaxValue).MaxBy(r => r.At);
            return started is not null && started.At >= lower;
        }
        void ReadMap(bool force = false)
        {
            mapCapture.Read(roles.Select(r => checked((uint)r.Character.Id)).Append(boss)
                .Concat(roles.SelectMany(r => r.eidolonNativeActors.Keys.Concat(r.partyOwnedSummons.Keys))), force);
            ownerFaults = mapCapture.Faults;
        }
        async Task Save()
        {
            ReadMap(force: true); await mapCapture.Save(evidence);
            var snapshot = wire.ToArray();
            await Write("evidence.json", new { Phase = phase, Frames = snapshot, Clock = new { clockAt, clockUtc },
                Checkpoints = checkpoints, Casts = casts, Windows = windows, Carrier = carrier, Removal = removal,
                EarliestRawBirth = earliestBirth,
                BossMaximumDeltas = snapshot.Where(f => f.Opcode == ActorStatePackets.PropertyDeltaMessage
                    && Convert.FromHexString(f.Hex) is { Length: 12 } b && BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(2)) == boss
                    && BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(6)) == ActorStatePackets.MaximumHpProperty)
                    .Select(f => new { f.Observer, f.At, Delta = BinaryPrimitives.ReadInt32LittleEndian(Convert.FromHexString(f.Hex).AsSpan(8)), f.Hex }).ToArray(),
                CurrentObservedBoss = roles.Select(r => new { r.Character.Id, State = r.bossNativeActors.GetValueOrDefault(boss) }).ToArray(),
                MaximumSnapshotBoundary = "Raw key6 sequence uses the saved frame snapshot; later mutable per-view maxima are observations, not original birth or an atomic cross-observer equality claim.",
                AllReflectionHp = Reflections(), RecoveryCasts = recoveries.ToArray(), Recoveries = recoveryObservations.ToArray(),
                AnonymousOwnRecovery = wire.Where(f => f.Opcode == OrdinaryMeleePackets.Message).Select(ReadBossOrdinary)
                    .Where(r => r.Source == 0 && r.Amount > 0 && r.Target is 2962 or 2963).ToArray(),
                Failures = failures.ToArray(), Map = mapCapture.Proof(), Transport = ShieldProbeTransportProof(roles, receiveWatches),
                Retained = true, BossVictory = false });
        }
        Task Write(string name, object value) => File.WriteAllTextAsync(Path.Combine(evidence, name), JsonSerializer.Serialize(value, new JsonSerializerOptions { WriteIndented = true }));
        static async Task Healthy()
        { using var response = await http.GetAsync("/health"); using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Require(response.IsSuccessStatusCode && json.RootElement.GetProperty("status").GetString() == "ready", "Shared fleet notReady; stop dependent reflection work."); }
    }

    private static ReflectionBirth ReadReflectionBirth(BossNativeFrame frame)
    {
        // Same current public PacketReader/layout used by ObserveBossNative;
        // variable string and optional-mask positions are not fixed offsets.
        var reader = new PacketReader(Convert.FromHexString(frame.Hex));
        Require(reader.U16() == SceneEntityPackets.SpawnMessage, "Reflection birth is not S36124.");
        var actor = reader.U32(); var template = reader.U16(); reader.Byte();
        var position = new ScenePoint(BitConverter.UInt32BitsToSingle(reader.U32()), BitConverter.UInt32BitsToSingle(reader.U32()));
        reader.Raw(12); reader.Byte(); var flags = reader.U32(); reader.String(); var wireLevel = reader.U16();
        reader.Raw(12); reader.Raw(8); reader.Raw(12); reader.U16(); var mask = reader.Raw(3);
        Require((mask[0] & 3) == 3, "Original reflection Boss birth omitted current/max HP.");
        var hp = reader.U32(); var maximum = reader.U32();
        Require(actor != 0 && maximum > 0 && hp <= maximum, "Original reflection Boss HP domain is invalid.");
        return new(frame.Observer, frame.At, actor, template, wireLevel, hp, maximum, position, flags, frame.Hex);
    }
}
