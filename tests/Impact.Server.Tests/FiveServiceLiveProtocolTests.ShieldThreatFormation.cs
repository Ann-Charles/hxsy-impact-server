using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static partial class FiveServiceLiveProtocolTests
{
    private sealed class ShieldThreatUnestablished(string message) : Exception(message);
    private enum ShieldThreatEncounterState { BeforeBirth, AwaitingBirth, Active, MovingBetweenEncounters }
    private sealed record ShieldThreatHit(long Observer, BossOrdinaryResult Cut, BossOrdinaryResult Started,
        BossEidolonHealth[] OwnHp, BossHealth PositionSnapshot, bool ExactHp);
    private sealed record ShieldThreatHate(long At, uint Source, string Kind, long Damage, double Rate,
        double Flat, long Delta, long ShieldBefore, long HarpBefore, long ShieldAfter, long HarpAfter,
        bool Complete, string[] Gaps);
    private sealed record ShieldThreatHateSummary(bool Complete, bool DominantForcedHit, string[] Gaps);
    private sealed record ShieldProbeRouteState(long Owner, string Route, bool Present, bool ReceiveLoopEnded,
        bool LocallyCanceled, string TaskStatus, string? OriginalCompletionError);
    private sealed record ShieldProbeObserverWatch(long Owner, Task<NativeObservedPacket> Terminal);
    private sealed record ShieldProbeStreamProof(string Path, long Start, long End, int Length, string Sha256);

    // Shared only by these two retained shield probes. Pin both streams of the
    // same actual Map process; a completed stdout scan is not a health proof.
    private sealed class ShieldProbeMapCapture
    {
        private readonly HashSet<uint> scope = new();
        private long readAt;
        internal string StdoutPath { get; }
        internal string StderrPath { get; }
        internal long StdoutStart { get; }
        internal long StderrStart { get; }
        internal long StdoutEnd { get; private set; }
        internal long StderrEnd { get; private set; }
        internal byte[] StdoutBytes { get; private set; } = [];
        internal byte[] StderrBytes { get; private set; } = [];
        internal string[] Faults { get; private set; } = [];
        internal ShieldProbeMapCapture(string stdout, string? configuredStderr)
        {
            StdoutPath = Path.GetFullPath(stdout);
            var sibling = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(StdoutPath)!, "stderr.log"));
            StderrPath = configuredStderr is null ? sibling : Path.GetFullPath(configuredStderr);
            Require(string.Equals(StderrPath, sibling, StringComparison.OrdinalIgnoreCase),
                "The explicit shield probe stderr must be the stdout process directory's exact stderr.log.");
            Require(File.Exists(StdoutPath) && File.Exists(StderrPath), "Both actual same-process Map stdout/stderr must exist.");
            StdoutStart = StdoutEnd = new FileInfo(StdoutPath).Length;
            StderrStart = StderrEnd = new FileInfo(StderrPath).Length;
        }
        internal void Read(IEnumerable<uint> actors, bool force = false)
        {
            foreach (var actor in actors.Where(id => id != 0)) scope.Add(actor);
            if (!force && readAt != 0 && Stopwatch.GetElapsedTime(readAt).TotalMilliseconds < 250) return;
            (StdoutBytes, StdoutEnd) = Prefix(StdoutPath, StdoutStart);
            (StderrBytes, StderrEnd) = Prefix(StderrPath, StderrStart);
            Faults = ScopedBlocks("stdout", StdoutBytes).Concat(ScopedBlocks("stderr", StderrBytes)).ToArray();
            readAt = Stopwatch.GetTimestamp();
        }
        internal object Proof() => new
        {
            Stdout = new ShieldProbeStreamProof(StdoutPath, StdoutStart, StdoutEnd, StdoutBytes.Length, Convert.ToHexString(SHA256.HashData(StdoutBytes))),
            Stderr = new ShieldProbeStreamProof(StderrPath, StderrStart, StderrEnd, StderrBytes.Length, Convert.ToHexString(SHA256.HashData(StderrBytes))),
            Scope = scope.Order().ToArray(), ScopedFaultBlocks = Faults,
            Boundary = "Each read fixes End before ReadExactly. Full original append bytes and multiline exception stacks are retained; only explicit scoped actor identities classify a fault. No diagnostic defer or stale HP is a transport/liveness proof."
        };
        internal async Task Save(string directory)
        {
            await File.WriteAllBytesAsync(Path.Combine(directory, "map-append.raw.log"), StdoutBytes);
            await File.WriteAllBytesAsync(Path.Combine(directory, "map-stderr-append.raw.log"), StderrBytes);
        }
        private string[] ScopedBlocks(string stream, byte[] bytes)
        {
            var result = new List<string>(); var block = new StringBuilder();
            foreach (var line in Encoding.UTF8.GetString(bytes).Split('\n'))
            {
                // Date-prefixed exceptions and the existing unprefixed Buff
                // collision diagnostics begin blocks. Stack/inner lines stay
                // with the original header rather than being lost by Split.
                if (line.StartsWith('[') || line.StartsWith("Combat Buff native collision", StringComparison.Ordinal)
                    || line.StartsWith("Buff native identity collision", StringComparison.Ordinal)) Flush();
                block.AppendLine(line);
            }
            Flush(); return result.ToArray();
            void Flush()
            {
                var value = block.ToString(); block.Clear(); if (value.Length == 0) return;
                var fault = value.Contains("observer failed", StringComparison.OrdinalIgnoreCase)
                    || value.Contains("ClockFault", StringComparison.OrdinalIgnoreCase)
                    || value.Contains("faulted=True", StringComparison.OrdinalIgnoreCase)
                    || value.Contains("native identity collision", StringComparison.OrdinalIgnoreCase)
                    || value.Contains("native collision instance", StringComparison.OrdinalIgnoreCase)
                    || value.Contains("periodic-health-source-snapshot-changed", StringComparison.Ordinal)
                    || value.Contains("incoming-event-projection-refused", StringComparison.Ordinal)
                    || value.Contains("equipment-reflection", StringComparison.OrdinalIgnoreCase)
                    || (value.Contains("Exception", StringComparison.OrdinalIgnoreCase)
                        && (value.Contains("publication", StringComparison.OrdinalIgnoreCase)
                            || value.Contains("PublishCombat", StringComparison.Ordinal)
                            || value.Contains("BuffDisplayLifecycle", StringComparison.Ordinal)));
                if (!fault) return;
                if (scope.Any(id => Regex.IsMatch(value, @"(?i)(?<![a-z0-9])0x" + id.ToString("X8") + @"(?![a-z0-9])")
                    || Regex.IsMatch(value, @"(?i)\b(?:actor|observer|source|target|owner|caster|pet|boss|protected|protector|attacker)\s*[=:]\s*"
                        + id.ToString(CultureInfo.InvariantCulture) + @"(?!\d)")))
                    result.Add(stream + ":\n" + value);
            }
        }
        private static (byte[] Bytes, long End) Prefix(string path, long start)
        {
            using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var end = input.Length;
            Require(end >= start && end - start <= 16 * 1024 * 1024, "Actual Map stream rotated/truncated/exceeded16MiB: " + path);
            var bytes = new byte[checked((int)(end - start))]; input.Position = start; input.ReadExactly(bytes);
            return (bytes, end);
        }
    }

    private static object ShieldProbeTransportProof(IReadOnlyList<Role> roles, IReadOnlyList<ShieldProbeObserverWatch> watches)
        => new { Routes = roles.SelectMany(role => role.CaptureShieldProbeRoutes()).ToArray(),
            ObserverTerminals = watches.Select(watch => new { watch.Owner, watch.Terminal.IsCompleted,
                Status = watch.Terminal.Status.ToString(), OriginalException = watch.Terminal.Exception?.ToString() }).ToArray(),
            Boundary = "Actual Native receive-loop task/local cancellation and the existing accept=false observer's empty-channel termination. TCP Connected and retained HP are not liveness checks. Final normal Close may legitimately complete these tasks." };
    private static void RequireShieldProbeTransport(IReadOnlyList<Role> roles, IReadOnlyList<ShieldProbeObserverWatch> watches)
    {
        var stopped = roles.SelectMany(role => role.CaptureShieldProbeRoutes()).Any(route => !route.Present || route.ReceiveLoopEnded || route.LocallyCanceled);
        Require(!stopped && watches.All(watch => !watch.Terminal.IsCompleted),
            "A real native route/observer terminated before requested normal release: " + JsonSerializer.Serialize(ShieldProbeTransportProof(roles, watches)));
    }
    private sealed partial class Role
    {
        internal ShieldProbeRouteState[] CaptureShieldProbeRoutes() =>
        [zone?.CaptureShieldProbeRoute(Character.Id, "zone") ?? new(Character.Id, "zone", false, false, false, "absent", null),
            world?.CaptureShieldProbeRoute(Character.Id, "world") ?? new(Character.Id, "world", false, false, false, "absent", null)];
    }
    private sealed partial class Native
    {
        internal ShieldProbeRouteState CaptureShieldProbeRoute(long owner, string route) => new(owner, route, true,
            reader.IsCompleted, lifetime.IsCancellationRequested, reader.Status.ToString(),
            reader.Exception?.ToString() ?? packets.Reader.Completion.Exception?.ToString());
    }

    // Explicit opt-in retained-owner probe. Source registration, inventory cost,
    // actual attacks and ordinary stops use the same public wire/business paths.
    // No scene object, effect runtime, fake owner or fixture is created here.
    internal static async Task ShieldThreatFormation()
    {
        var resources = Resources(); var skills = new ClientSkillCatalog(resources);
        var variables = new ClientSpellVariableCatalog(resources); var effects = new CurrentSkillEffectCatalog(resources);
        var targeted = new ClientTargetedSkillCatalog(resources);
        var items = new ClientItemCatalog(new(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256), resources);
        var strengthening = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, new(resources));
        var scenes = new ClientSceneCatalog(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256);
        var biology = scenes.GetBiologyDefinition(61103);
        var monster = new ClientMonsterSkillCatalog(resources).Get(biology)
            ?? throw new InvalidDataException("Current canonical61103 combat absent.");
        Require(monster.Gaps.Count == 0 && monster.Actions.Values.All(a => a.EffectGaps.Count == 0),
            "This probe requires the unchanged complete canonical Boss graph.");
        var taunt = skills.GetByClientId(51407) ?? throw new InvalidDataException("Current51407 absent.");
        var heavy = skills.GetByClientId(52358) ?? throw new InvalidDataException("Current granted52358 absent.");
        var replace = skills.GetByClientId(52359) ?? throw new InvalidDataException("Current granted52359 absent.");
        var tauntProgram = effects.Programs.Get(51407).Program ?? throw new InvalidDataException("Current51407 root absent.");
        var heavyProgram = effects.Programs.Get(120865).Program ?? throw new InvalidDataException("Current120865 root absent.");
        var event4 = heavyProgram.EventProgram;
        Require(tauntProgram.Gaps.Count == 0 && tauntProgram.Once.OfType<CandidateEffectTauntCommand>().Count() == 1
            && tauntProgram.Once.OfType<CandidateEffectThreatCommand>().Single().Amount == 500,
            "The current complete taunt/threat shape differs; no successful fallback.");
        Require(heavyProgram.Gaps.Count == 0 && event4 is { Trigger: 4, Probability: 100, DurationTenths: 100 }
            && event4.Program.Gaps.Count == 0 && event4.Program.Definition.IsEventProjection
            && event4.Program.Definition.Kind == 2 && event4.Program.Definition.Macros.Count == 1
            && event4.Program.Definition.Macros.Single().Kind == 2034,
            "The current complete received-hit projection differs; no macro slot is ignored.");
        var mode = Environment.GetEnvironmentVariable("HXSY_SHIELD_THREAT_FORMATION_MODE") ?? "both";
        Require(mode is "both" or "taunt" or "formation", "Mode must be both, taunt or formation.");
        var doTaunt = mode != "formation"; var doFormation = mode != "taunt";
        var tauntAssembly = ReadPoint("HXSY_SHIELD_THREAT_ASSEMBLY");
        var formationAssembly = ReadPoint("HXSY_HEAVY_FORMATION_ASSEMBLY");
        Require(mode != "both" || tauntAssembly is { } a && formationAssembly is { } b
            && BossDistanceSquared(a, b) > 100 * 100,
            "Both mode requires two explicit assembly points over100m apart; old Bosses are retained, never cleared.");
        var evidence = Path.GetFullPath(Environment.GetEnvironmentVariable("HXSY_SHIELD_THREAT_FORMATION_EVIDENCE")
            ?? "work/logs/20261018/shield-threat-formation-" + DateTimeOffset.UtcNow.ToString("HHmmss"));
        Directory.CreateDirectory(evidence);
        var mapPath = Path.GetFullPath(Environment.GetEnvironmentVariable("HXSY_SHIELD_THREAT_FORMATION_MAP_LOG")
            ?? throw new InvalidOperationException("HXSY_SHIELD_THREAT_FORMATION_MAP_LOG must name the actual Map stdout."));
        var mapCapture = new ShieldProbeMapCapture(mapPath, Environment.GetEnvironmentVariable("HXSY_SHIELD_THREAT_FORMATION_MAP_STDERR"));
        (string Name, string Key)[] names = [("剑盾", "shield"), ("小竖琴", "harp"), ("双手杖", "staff"),
            ("法书", "book"), ("魔枪", "lance"), ("圣剑", "holy")];
        await using var roster = new PersistentCombatRoster(Directory.GetCurrentDirectory(), 1,
            names.Select(n => (Mask: skills.Classes.Single(c => c.Name == n.Name).ClassMask, n.Key, Name: "组测" + n.Name)).ToArray(),
            "six-profession-party-experts60", readExistingOnly: true);
        var members = roster.LoadExisting().Where(m => m.Character.Id is 2962 or 2963).ToArray();
        Require(members.Length == 2 && members.Select(m => m.Character.AccountId).Distinct().Count() == 2,
            "Retained distinct2962/2963 identities are required.");
        var beforeOwners = members.ToDictionary(m => m.Character.Id, m => roster.ReadOwner(m.Character));
        Require(beforeOwners.Values.All(o => !o.OwnerPresent), "This probe cannot replace a live owner.");
        var progress = new CharacterProgressStore(roster.Target);
        var inventory = new InventoryStore(roster.Target, items.GetItem);
        var shieldMember = members.Single(m => m.Character.Id == 2962);
        var initialStock = inventory.Get(shieldMember.Character.AccountId, shieldMember.Character.Id);
        var stock = initialStock; const uint horn = 11110;
        Require(!doFormation || HornCount(stock) >= 2,
            "Read-only admission needs two existing real11110 horns for heavy and legal replacement; use the established GM item entry separately if deficient.");
        var originals = members.ToDictionary(m => m.Character.Id, m => progress.GetOrCreate(m.Character));
        var permanent = originals.ToDictionary(p => p.Key, p => strengthening.Rebuild(p.Value,
            inventory.Get(members.Single(m => m.Character.Id == p.Key).Character.AccountId, p.Key)).Profile);
        var wire = new ConcurrentQueue<BossNativeFrame>(); var taps = new List<NativePacketObservation>(); var roles = new List<Role>();
        var receiveWatches = new List<ShieldProbeObserverWatch>();
        var casts = new ConcurrentQueue<PartyCastReceipt>(); var healCasts = new ConcurrentQueue<PartyCastReceipt>();
        var heals = new ConcurrentQueue<BossCastObservation>(); var failures = new ConcurrentQueue<BossLocalFailure>();
        var observations = new List<object>(); var stockSteps = new List<object>(); var births = new List<object>();
        var hate = new List<ShieldThreatHate>(); var admitted = new HashSet<long>();
        var phase = "shield-threat-formation/admission"; Role? shield = null, harp = null;
        uint boss = 0; var bornBosses = new List<uint>(); long combatAt = 0, lastHeal = 0; var paid = 0;
        var encounterState = ShieldThreatEncounterState.BeforeBirth;
        string[] ownerFaults = [];
        var clockAt = Stopwatch.GetTimestamp(); var clockUtc = DateTimeOffset.UtcNow;
        object? tauntResult = null, formationResult = null; bool tauntPassed = !doTaunt, formationPassed = !doFormation;
        Exception? primary = null, cleanup = null; object? completion = null;
        try
        {
            await Healthy();
            foreach (var member in members)
            {
                var role = new Role(member.Character, member.Account, member.Password);
                role.bossExpectedTemplates = new HashSet<uint> { biology.ClientId };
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
                    "Natural living map3 owners and no active pets are required.");
                var owner = roster.ReadOwner(member.Character);
                Require(owner.OwnerPresent && owner.OwnerEpoch == beforeOwners[member.Character.Id].OwnerEpoch + 1,
                    "Actual owner admission epoch differs."); admitted.Add(member.Character.Id);
            }
            shield = roles.Single(r => r.Character.Id == 2962); harp = roles.Single(r => r.Character.Id == 2963);
            var saved = originals[2962];
            Require(saved.ClassMask == taunt.ClassMask && saved.WeaponExpert.Weapons.TryGetValue(saved.ClassMask, out var branches)
                && branches[0].Level >= 60, "This probe cannot manufacture the legitimate left60 grant source.");
            var selected = saved with { WeaponExpert = saved.WeaponExpert with { SelectedBranch = 0 } };
            var expert = new ClientWeaponExpertEffectCatalog(resources).Project(selected,
                new PlayerAttributeFactory(2962, PlayerAttributeMacroFactory.QualifiedDefinitions));
            shield.partyExpectedGrants = expert.GrantedSkills; shield.partyExpectedSwaps = expert.SwappedSkills;
            if (saved.WeaponExpert.SelectedBranch != 0) await shield.SelectWhipExpert(0);
            await WaitWhipNativeGrants(shield.partyLearned, expert.GrantedSkills, expert.SwappedSkills);
            foreach (var s in new[] { taunt, heavy, replace })
                Require(shield.partyLearned.GetValueOrDefault(s.SkillId) > 0, "An actual native skill grant is absent: " + s.SkillId);
            Require(harp.partyLearned.GetValueOrDefault((ushort)51703) > 0, "The actual healer lacks51703; do not manufacture or replace it.");
            permanent[2962] = strengthening.Rebuild(selected, initialStock).Profile;
            await shield.Gm("gm team " + shield.Character.Id); await harp.Gm("gm team " + shield.Character.Id);
            await Wait(() => roles.All(r => !r.CaptureCasterNative().Buffs.Any(b => !b.AdvertisedExpired
                    && b.Effect is 51370 or 51410 or 51123 or 51114 or 120864 or 120865 or 120866)),
                "A prior source has not naturally cleared; no Buff is deleted to isolate this sample.", 45000);
            if (doFormation)
                Require(wire.Any(f => f.Observer == 2962 && f.Opcode == InventoryPackets.FinalStateMessage
                    && f.Hex == Convert.ToHexString(InventoryPackets.FinalState(initialStock, items.GetItem))),
                    "Native initial bag differs from the captured authoritative offline prefix.");
            await Write("sources.json", new { Retained = true, Mode = mode, Members = members.Select(m => new { m.Character.Id, m.Character.ClassId }),
                BeforeOwners = beforeOwners, OriginalProfiles = originals, PermanentProfiles = permanent,
                MapStreams = mapCapture.Proof(),
                resources.GameSha256, resources.PackageIndexSha256,
                Biology = new { biology.ClientId, biology.DisplayName, biology.TemplateLevel, biology.TemplateMaxHp, biology.TemplateAiClientId, biology.RawFields },
                Monster = new { monster.Phases, monster.CandidateBirthEffects, monster.BodyRadius, monster.Gaps,
                    Actions = monster.Actions.Values.Select(action => new { action.Definition, action.Hits, action.End, action.Cooldown, action.EffectGaps }) },
                Taunt = taunt, TauntRoot = tauntProgram.Definition, Heavy = heavy, HeavyRoot = heavyProgram.Definition,
                HeavyEvent = new { event4!.Trigger, event4.Probability, event4.DurationTenths, event4.CooldownTenths, event4.Program.Definition }, Replacement = replace,
                TauntAssembly = tauntAssembly, FormationAssembly = formationAssembly,
                InitialHorns = initialStock.Items.Where(i => i.ContainerId == 0 && i.TemplateId == horn),
                Boundary = "Current C/raw and existing explicit local threat algorithm. No unknown template bit is reclassified as taunt immunity. No official hate formula, forced-target wire flag or runtime instance GUID is invented." });
            await MoveAssembly(doTaunt ? tauntAssembly : formationAssembly);
            foreach (var role in roles)
            {
                var before = role.CaptureBossHealth();
                if (before.Hp < before.Maximum) await role.PrepareNativeProbeHealth("gm heal", hp => hp == role.CaptureBossHealth().Maximum,
                    "shield-threat-formation/one-initial-before-any-boss");
                observations.Add(new { Phase = "one-initial-pre-birth-health", role.Character.Id, Before = before, After = role.CaptureBossHealth() });
                Require(role.BossOwnHp == role.CaptureBossHealth().Maximum, "One initial pre-birth health did not reach full HP.");
            }
            if (doTaunt)
            {
                await Birth();
                try { await ObserveTaunt(); }
                catch (ShieldThreatUnestablished error)
                { tauntResult = new { Passed = false, Status = "observation-incomplete", Error = error.Message }; observations.Add(tauntResult); }
                await Save();
            }
            if (doFormation)
            {
                if (doTaunt)
                {
                    phase = "heavy/leave-prior-encounter-by-real-movement"; await StopBossTeamDamage(roles);
                    var leavingAt = Stopwatch.GetTimestamp();
                    encounterState = ShieldThreatEncounterState.MovingBetweenEncounters; boss = 0;
                    await MoveAssembly(formationAssembly);
                    await Wait(() => bornBosses.All(old => roles.All(r => wire.Any(f => f.Observer == r.Character.Id
                        && f.At >= leavingAt && f.Opcode == SceneEntityPackets.RemoveMessage
                        && Convert.FromHexString(f.Hex) is { Length: 6 } p && BinaryPrimitives.ReadUInt32LittleEndian(p.AsSpan(2)) == old))),
                        "The old Boss has not actually left both native views after the separate acknowledged assembly.", 15000);
                    observations.Add(new { Phase = phase, OldBosses = bornBosses.ToArray(), Actual = roles.Select(r => r.CaptureBossHealth()).ToArray(),
                        Boundary = "Old Boss and business data retained. New fresh boss only; no reuse of a taunted/threat-bearing baseline." });
                }
                await Maintain(); await Birth();
                try { await ObserveFormation(); }
                catch (ShieldThreatUnestablished error)
                { formationResult = new { Passed = false, Status = "observation-incomplete", Error = error.Message }; observations.Add(formationResult); }
                await Save();
            }
            completion = new { Completed = true, Passed = tauntPassed && formationPassed, Taunt = tauntResult, Formation = formationResult,
                Retained = true, BossVictory = false, Boundary = "Independent segment results; source/turning is distinct from forced-target isolation, event4/lifetime distinct from isolated10percent." };
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        { primary = error; await Write("failure.json", new { Phase = phase, Error = error.ToString(), Retained = true }); }
        finally
        {
            foreach (var role in roles)
                try { await role.Close(); await WaitReleased(roster.Target, role.Character); }
                catch (Exception error) when (error is not OutOfMemoryException) { cleanup ??= error; }
            foreach (var tap in taps) tap.Dispose(); await Save();
            var owners = members.Select(m => new { m.Character.Id, Before = beforeOwners[m.Character.Id], After = roster.ReadOwner(m.Character) }).ToArray();
            var persisted = members.ToDictionary(m => m.Character.Id, m => progress.GetOrCreate(m.Character));
            var finalStock = inventory.Get(shieldMember.Character.AccountId, shieldMember.Character.Id);
            var confirmed = admitted.Count == members.Length && cleanup is null && owners.All(o => !o.After.OwnerPresent
                && o.After.OwnerEpoch == o.Before.OwnerEpoch + 1 && o.After.LeaseUntilUtcMs == 0);
            var roadMatched = originals.All(p => persisted[p.Key].AdventureRoadNodes.Order().SequenceEqual(p.Value.AdventureRoadNodes.Order()));
            var stockMatched = HornCount(finalStock) == HornCount(initialStock) - paid;
            await Write("release.json", new { Owners = owners, Confirmed = confirmed, RoadMatched = roadMatched, StockMatched = stockMatched,
                InitialHornCount = HornCount(initialStock), PaidCasts = paid, FinalHornCount = HornCount(finalStock), FinalStock = finalStock,
                Progress = persisted, Retained = true, Bosses = bornBosses.ToArray(), Error = primary?.ToString(), Cleanup = cleanup?.ToString() });
            if (!confirmed || !roadMatched || !stockMatched || ownerFaults.Length != 0)
                cleanup ??= new InvalidDataException("Exact Confirmed generation/Road/horn ledger or scoped effect-clock gate failed.");
        }
        if (primary is not null) throw primary; if (cleanup is not null) throw cleanup;
        await Write("complete.json", completion ?? throw new InvalidDataException("No completed independent segment record."));
        if (!(tauntPassed && formationPassed)) throw new ShieldThreatUnestablished("A required segment remains incomplete; inspect independent results and raw evidence.");

        async Task ObserveTaunt()
        {
            phase = "taunt/real-harp-baseline"; var begin = Stopwatch.GetTimestamp();
            // Real ordinary inputs only. Three completed cuts establish a small,
            // observed rival ledger, not a GM hate amount or a claimed max-hate.
            for (var i = 0; i < 3; i++) { await OneOrdinary(harp!, "taunt/baseline-cut" + i); await Maintain(); }
            await Wait(() => Incoming(boss, begin, Stopwatch.GetTimestamp()).Any(h => h.Observer == 2963 && h.ExactHp),
                "No new natural Boss ordinary Started/cut and Harp-own HP baseline.", 30000, maintain: true);
            var baseline = Incoming(boss, begin, Stopwatch.GetTimestamp());
            await Maintain(); await shield!.WaitNativeProbeCooldown(taunt);
            await Wait(() => shield.BossCommonCastGate(skills, wire).Ready, "Actual taunt caster action/global gate busy.", 15000, maintain: true);
            phase = "taunt/one-real51407"; var sent = Stopwatch.GetTimestamp();
            var timing = sharedBossCastTiming.Value.Get(shield, taunt);
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            var pending = shield.PartyCast(taunt, [boss], phase, timing.SourceObservationMilliseconds,
                allowPrimaryMissRetry: false, preparePositivePosition: false, prepareHealingRoom: false, cancellationToken: limit.Token);
            BossEidolonBuff? carrier = null; PartyCastReceipt? receipt = null;
            try
            {
                await Wait(() => (carrier = Buffs(boss, 51407).FirstOrDefault(b => !b.Removal && b.At >= sent)) is not null || pending.IsCompleted,
                    "No native51407 source/admission in the sourced window.", 15000);
                if (carrier is not null)
                {
                    Require(carrier.SourceKey != 0 && carrier.Stacks == 1 && carrier.RemainingTenths is > 0 and <= 40,
                        "Actual51407 source/lifetime is outside the unchanged40t root.");
                    // Start as soon as the formal source arrives. Awaiting the
                    // Shield's entire action first would waste the actual4s.
                    for (var i = 0; i < 3 && Removal(carrier) is null && Stopwatch.GetElapsedTime(carrier.At).TotalMilliseconds < carrier.RemainingTenths * 100d - 400; i++)
                    {
                        await WaitBossOrdinaryReady(harp!, wire, boss, combatAt, 300, "taunt/real-active-rival-clock");
                        if (Removal(carrier) is not null || Stopwatch.GetElapsedTime(carrier.At).TotalMilliseconds >= carrier.RemainingTenths * 100d - 400) break;
                        await OneOrdinary(harp!, "taunt/real-active-rival" + i, clockAlreadyReady: true);
                    }
                }
            }
            finally { receipt = await pending; casts.Enqueue(receipt); await StopBossTeamDamage(roles); }
            if (receipt.Rejected || receipt.Failures != 0 || receipt.Cancellations != 0)
                throw new InvalidDataException("Actual51407 rejected/failed/cancelled; retain precise native/Map diagnostics, not a guessed immunity bit.");
            if (!receipt.Accepted || carrier is null) throw new ShieldThreatUnestablished("51407 admission/source is incomplete; no rejected label is invented.");
            await Wait(() => Removal(carrier) is not null, "The exact51407 source did not naturally Remove.", 12000, maintain: true);
            var removed = Removal(carrier)!; phase = "taunt/expired-new-natural-ordinary";
            await Wait(() => Incoming(boss, removed.At, Stopwatch.GetTimestamp()).Any(h => h.ExactHp),
                "No new ordinary action/ownHP after exact taunt removal.", 30000, maintain: true);
            var active = Incoming(boss, carrier.At, removed.At); var expired = Incoming(boss, removed.At, Stopwatch.GetTimestamp());
            var candidate = RebuildHate(begin, carrier, removed, receipt);
            var turns = baseline.Any(h => h.Observer == 2963 && h.ExactHp) && active.Any(h => h.Observer == 2962 && h.ExactHp);
            var expiryReturned = expired.Any(h => h.Observer == 2963 && h.ExactHp);
            var strict = turns && expiryReturned && candidate.DominantForcedHit;
            tauntPassed = strict;
            tauntResult = new { Passed = strict, BehaviorObserved = turns, ForcedIsolationPassed = strict, ExpiryReturnedToRival = expiryReturned,
                Receipt = receipt, Carrier = carrier, Removal = removed, Baseline = baseline, Active = active, Expired = expired, Hate = candidate,
                Self51114 = Buffs(2962, 51114), Left53123 = Buffs(boss, 53123), Slow51449 = Buffs(boss, 51449),
                Status = strict ? "forced-competition-and-expiry-observed-under-explicit-local-hate-candidate" : "source-turning-or-expiry-observed/forced-isolation-incomplete",
                Boundary = "51407 is40t;51114 is a separate60t threat-rate source. Only new ordinary Started+victim-ownHP qualifies. Leading damage, +500 and copied max-hate are included. No forced flag or instance GUID is present on wire; offline source recomposition remains a local candidate, not an authoritative Map hate snapshot or official formula." };
            observations.Add(tauntResult);
        }

        async Task ObserveFormation()
        {
            phase = "heavy/baseline-natural-harp-incoming"; var begin = Stopwatch.GetTimestamp();
            await OneOrdinary(harp!, phase + "/real-pull");
            await Wait(() => Incoming(boss, begin, Stopwatch.GetTimestamp()).Any(h => h.Observer == 2963 && h.ExactHp),
                "No natural Harp incoming/ownHP before heavy formation.", 30000, maintain: true);
            Require(Buffs(boss, 120865).All(b => b.Removal), "Fresh Boss already has a heavy projection; no precondition deletion.");
            var carrier = await PaidFormation(heavy, 120865, "heavy/real52358");
            var carrierInputAt = casts.Last(receipt => receipt.Skill == heavy.SkillId).RequestSentTimestamp;
            BossEidolonBuff? projected = null;
            await Wait(() => (projected = Buffs(boss, 120865).FirstOrDefault(b => !b.Removal && b.At >= carrierInputAt
                    && b.SourceKey == carrier.SourceKey && b.RemainingTenths is > 0 and <= 100)) is not null,
                "No exact caster-source120865 hostile projection from real incoming hits.", 30000, maintain: true);
            // A scene snapshot may publish the event Buff before the original
            // hit/result/HP channels. Observe that same bounded window once;
            // do not require transport order to match the server commit order.
            await Task.Delay(600); Check();
            var triggerHits = Incoming(boss, carrierInputAt, projected!.At + Stopwatch.Frequency / 2);
            var sourceReceivers = new[] { 2962u, 2963u }.Where(id => Buffs(id, 120865).Any(b => !b.Removal
                && b.SourceKey == carrier.SourceKey && b.At >= carrierInputAt)).ToArray();
            var received = triggerHits.Where(h => sourceReceivers.Contains(checked((uint)h.Observer)) && h.ExactHp
                && Math.Abs(Stopwatch.GetElapsedTime(h.Cut.At, projected.At).TotalMilliseconds) <= 500).ToArray();
            // Spell hits are retained separately, so a concurrent line can
            // establish the actual incoming event without misnaming it melee.
            var receivedSpell = wire.Where(f => f.Observer is 2962 or 2963 && f.At >= carrierInputAt && f.At <= projected.At + Stopwatch.Frequency / 2
                    && f.Opcode == SkillResultPackets.Message)
                .Select(f => new { Frame = f, Hit = WhipReadDamage(Convert.FromHexString(f.Hex)) })
                .Where(p => p.Hit is { } h && h.Source == boss && h.Target == p.Frame.Observer && h.Value > 0
                    && (h.Flags & (SkillResultPackets.MissPresentation | SkillResultPackets.HealingPresentation)) == 0
                    && Math.Abs(Stopwatch.GetElapsedTime(p.Frame.At, projected.At).TotalMilliseconds) <= 500
                    && OwnHp(p.Frame.Observer, p.Frame.At - Stopwatch.Frequency / 2, projected.At + Stopwatch.Frequency / 2).Any(hp => hp.Delta < 0)).ToArray();
            await OneOrdinary(harp!, "heavy/actual-damage-with-projection");
            phase = "heavy/legal52359-stops-new-event4";
            var replacement = await PaidFormation(replace, 120866, phase);
            var replacementInputAt = casts.Last(receipt => receipt.Skill == replace.SkillId).RequestSentTimestamp;
            // The same commit normally publishes old-source Remove before
            // new-source Add; different owners also publish independently.
            // Fence both exact removals by the real input, not the later Add.
            await Wait(() => roles.All(r => Buffs(checked((uint)r.Character.Id), 120865).Any(b => b.Removal
                    && b.SourceKey == carrier.SourceKey && b.At >= replacementInputAt)),
                "Legal same-family replacement did not remove both exact positive heavy sources.", 12000, maintain: true);
            // Keep any hit captured before removal, including its delayed
            // committed refresh. Expiry is measured from the last actual add.
            BossEidolonBuff? expired = null;
            await Wait(() =>
            {
                var last = Buffs(boss, 120865).LastOrDefault(b => !b.Removal && b.SourceKey == carrier.SourceKey);
                return last is not null && (expired = Buffs(boss, 120865).FirstOrDefault(b => b.Removal
                    && b.SourceKey == carrier.SourceKey && b.At > last.At)) is not null;
            }, "The actual hostile heavy projection did not naturally Remove after the legal replacement.", 25000, maintain: true);
            await Wait(() => Incoming(boss, expired!.At, Stopwatch.GetTimestamp()).Any(h => h.ExactHp),
                "No new natural incoming hit after heavy projection expiry.", 30000, maintain: true);
            await Task.Delay(1000); Check();
            var after = Buffs(boss, 120865).Where(b => b.At > expired!.At && !b.Removal).ToArray();
            var triggerObserved = received.Length > 0 || receivedSpell.Length > 0;
            formationPassed = triggerObserved && after.Length == 0;
            formationResult = new { Passed = formationPassed, TriggerObserved = triggerObserved, Event4Probability = event4!.Probability,
                Carrier = carrier, CarrierInputAt = carrierInputAt, Projection = projected, PositiveSourceReceivers = sourceReceivers, ReceivedOrdinary = received,
                ReceivedSpells = receivedSpell, Replacement = replacement, ReplacementInputAt = replacementInputAt,
                AllHostileProjectionFrames = Buffs(boss, 120865),
                NaturalRemoval = expired, NewProjectionAfterExpiry = after, HornDebits = stockSteps,
                DamageResults = wire.Where(f => f.Observer == 2963 && f.Opcode == OrdinaryMeleePackets.Message).Select(ReadBossOrdinary)
                    .Where(h => h.Source == 2963 && h.Target == boss && h.Animation == ushort.MaxValue).ToArray(),
                Candidate10Percent = "not-isolated-no-exact-ratio-claim", Carrier1800SecondsNaturalExpiry = "not-tested-legal-family-replacement",
                Boundary = "Exact same caster opaque sourceKey on positive120865 and hostile event-only120865/100t; root2034 belongs only to event slot3. Actual incoming result plus victim-ownHP is required. Legal replacement stops new triggers; captured in-flight refreshes are retained and the final hostile source must naturally Remove. Native packets do not export runtime instance GUID/IsEventProjection." };
            observations.Add(formationResult);
        }

        async Task<BossEidolonBuff> PaidFormation(PlayerSkillDefinition skill, uint root, string label)
        {
            phase = label; await shield!.WaitNativeProbeCooldown(skill);
            await Wait(() => shield.BossCommonCastGate(skills, wire).Ready, "Actual formation action/global gate busy.", 15000, maintain: true);
            Require(BossDistanceSquared(shield.CaptureBossHealth().Position, harp!.CaptureBossHealth().Position) < 100,
                "Both exact actual participants must remain inside the currentR10 formation.");
            var before = stock; var cost = InventoryConsumptionStore.PlanByTemplate(before.Items, shield.Character.Id, horn, 1, new HashSet<ushort> { 0 })
                .ToDictionary(c => c.Before.InstanceId);
            var after = new InventorySnapshot(before.Containers, before.Items.Where(i => !cost.TryGetValue(i.InstanceId, out var c) || c.Remaining != 0)
                .Select(i => cost.TryGetValue(i.InstanceId, out var c) ? i with { Quantity = c.Remaining } : i).ToArray());
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            var timing = sharedBossCastTiming.Value.Get(shield, skill);
            var receipt = await shield.PartyCast(skill, [2962], label, timing.SourceObservationMilliseconds,
                allowPrimaryMissRetry: false, preparePositivePosition: false, prepareHealingRoom: false, cancellationToken: limit.Token);
            casts.Enqueue(receipt);
            if (receipt.Accepted)
            {
                var expected = InventoryPackets.Updates(before, after, items.GetItem).Select(Convert.ToHexString).ToArray();
                // Track a committed admission's debit even if its publication
                // wait later fails; never redo the input as a replacement.
                paid++; stock = after;
                await Wait(() => expected.Length > 0 && expected.All(hex => wire.Any(f => f.Observer == 2962
                        && f.At >= receipt.RequestSentTimestamp && f.Hex == hex)), "Real paid formation lacks the exact native horn debit.", 15000, maintain: true);
                stockSteps.Add(new { Phase = label, Before = before, After = after, ExpectedNative = expected, Receipt = receipt });
            }
            if (receipt.Rejected || receipt.Failures != 0 || receipt.Cancellations != 0)
                throw new InvalidDataException("A real granted formation was rejected/failed/cancelled.");
            if (!receipt.Accepted || receipt.Actions == 0) throw new ShieldThreatUnestablished("Formation admission/action remains incomplete in the complete sourced window.");
            var add = Buffs(2962, root).LastOrDefault(b => !b.Removal && b.At >= receipt.RequestSentTimestamp && b.SourceKey != 0)
                ?? throw new ShieldThreatUnestablished("Formation has no exact caster-own formal root.");
            await Wait(() => Buffs(2963, root).Any(b => !b.Removal && b.SourceKey == add.SourceKey
                    && b.At >= receipt.RequestSentTimestamp), "The actual beneficiary-own formation source is absent.", 10000, maintain: true);
            return add;
        }

        async Task OneOrdinary(Role role, string label, bool clockAlreadyReady = false)
        {
            phase = label;
            if (!clockAlreadyReady) await WaitBossOrdinaryReady(role, wire, boss, combatAt, 300, label);
            var sent = Stopwatch.GetTimestamp();
            var targetBefore = role.bossNativeActors[boss]; var ownBefore = roles.Select(r => r.CaptureBossHealth()).ToArray();
            try
            {
                await role.PartyWire.Send(new PacketWriter(CombatRequests.OrdinaryAttackMessage).U32(boss).Byte(0).Build());
                await WaitBossOrdinaryFirstOutcome(role, wire, boss, sent, 10000,
                    () => roles.All(r => r.BossOwnHp > 0) && Stopwatch.GetElapsedTime(combatAt).TotalSeconds < 300);
            }
            finally { await StopBossTeamDamage(roles); }
            await Task.Delay(150);
            observations.Add(new { Phase = label, Sent = sent, End = Stopwatch.GetTimestamp(), Boss = boss,
                TargetBefore = targetBefore, TargetAfter = role.bossNativeActors[boss], OwnBefore = ownBefore,
                BossHp = wire.Where(f => f.Observer == role.Character.Id && f.At >= sent).Select(ReadBossEidolonHealth)
                    .OfType<BossEidolonHealth>().Where(h => h.Target == boss).ToArray(),
                Actual = wire.Where(f => f.Observer == role.Character.Id && f.At >= sent
                    && IsBossOrdinaryOutcome(f, checked((uint)role.Character.Id), boss)).Select(ReadBossOrdinary).ToArray(),
                Own = role.CaptureBossHealth() });
            Check();
        }

        async Task Birth()
        {
            await StopBossTeamDamage(roles); phase = "shield-threat-formation/fresh-natural-birth";
            encounterState = ShieldThreatEncounterState.AwaitingBirth;
            // This remains the original shared budget start, before the first
            // spawn request. Native birth latency and migration consume that
            // same300s; observing a birth never starts a fresh budget.
            if (combatAt == 0) combatAt = Stopwatch.GetTimestamp();
            boss = await harp!.SpawnNaturalBoss(biology.ClientId); bornBosses.Add(boss);
            await Wait(() => roles.All(r => r.bossNativeActors.ContainsKey(boss) && r.PartyTargetAlive(boss)
                && wire.Any(f => f.Observer == r.Character.Id && f.Opcode == SceneEntityPackets.SpawnMessage
                    && Convert.FromHexString(f.Hex) is { Length: >= 8 } packet && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)) == boss)),
                "Both owners lack the exact fresh canonical Boss birth.", 15000);
            var first = wire.Where(f => f.Opcode == SceneEntityPackets.SpawnMessage
                && Convert.FromHexString(f.Hex) is { Length: >= 8 } packet && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)) == boss).MinBy(f => f.At)!;
            var birth = ReadReflectionBirth(first);
            Require(birth.Template == biology.ClientId && birth.Maximum == biology.TemplateMaxHp,
                "Earliest raw birth maximum differs; mutable key6-adjusted snapshots are not birth proof.");
            encounterState = ShieldThreatEncounterState.Active; Check();
            var origin = harp.BossCurrentTargetPosition(boss);
            await harp.ReturnToPartyBoss(new(origin.X + 2.5f, origin.Y));
            await shield!.ReturnToPartyBoss(new(origin.X + 2.5f, origin.Y + 1));
            births.Add(new { Boss = boss, Birth = birth, Roles = roles.Select(r => r.CaptureBossHealth()).ToArray(),
                CandidateBirthEffects = monster.CandidateBirthEffects, Boundary = "No HP/level/AI/probability override. Unknown template bits remain unknown; actual root admission decides only this exact sample." });
        }
        async Task MoveAssembly(ScenePoint? point)
        {
            await StopBossTeamDamage(roles);
            if (point is not { } target) return;
            foreach (var role in roles) await role.ReturnToPartyBoss(target);
            Require(roles.All(r => BossDistanceSquared(r.CaptureBossHealth().Position, target) <= 4), "Actual native assembly move/ACK differs.");
            observations.Add(new { Phase = phase, RequestedAssembly = target, Actual = roles.Select(r => r.CaptureBossHealth()).ToArray() });
        }
        async Task Maintain()
        {
            Check();
            if (combatAt == 0 || lastHeal != 0 && Stopwatch.GetElapsedTime(lastHeal).TotalSeconds < 2
                || roles.All(r => r.BossOwnHp * 4 >= r.CaptureBossHealth().Maximum * 3)) return;
            lastHeal = Stopwatch.GetTimestamp();
            await HealDuringBossPause(roles, skills, variables, wire, healCasts, heals, failures, phase + "/real-friendly-recovery", 4500, 7000);
            Check();
        }
        async Task Wait(Func<bool> ready, string error, int milliseconds, bool maintain = false)
        {
            var at = Stopwatch.GetTimestamp();
            while (!ready()) { Check(); if (Stopwatch.GetElapsedTime(at).TotalMilliseconds >= milliseconds) throw new ShieldThreatUnestablished(error);
                if (maintain) await Maintain(); await Task.Delay(25); }
        }
        void Check()
        {
            ReadMap(); Require(ownerFaults.Length == 0, "A scoped Map stdout/stderr observer/clock/publication fault occurred: " + string.Join('\n', ownerFaults));
            RequireShieldProbeTransport(roles, receiveWatches);
            Require(roles.All(r => r.BossOwnHp > 0 && r.eidolonNativeActors.IsEmpty), "A natural participant died or an active pet appeared; preserve all evidence.");
            if (combatAt != 0) Require(Stopwatch.GetElapsedTime(combatAt).TotalSeconds < 300, "The original shared300s budget expired.");
            if (encounterState == ShieldThreatEncounterState.Active)
                Require(boss != 0 && roles.All(r => r.PartyTargetAlive(boss)), "The already-observed current Boss died or left an active native view.");
        }
        BossEidolonBuff[] Buffs(uint target, uint effect) => wire.Where(f => f.Observer == (target is 2962 or 2963 ? target : 2962)
                && f.Opcode is BuffPackets.AddMessage or BuffPackets.RemoveMessage)
            .Select(ReadBossEidolonBuff).Where(b => b.Target == target && b.Effect == effect).OrderBy(b => b.At).ToArray();
        BossEidolonBuff? Removal(BossEidolonBuff source) => Buffs(source.Target, source.Effect).FirstOrDefault(b => b.Removal
            && b.SourceKey == source.SourceKey && b.At > source.At);
        BossEidolonHealth[] OwnHp(long owner, long from, long to) => wire.Where(f => f.Observer == owner && f.At >= from && f.At <= to)
            .Select(ReadBossEidolonHealth).OfType<BossEidolonHealth>().Where(h => h.Target == owner).DistinctBy(h => (h.At, h.Hex)).ToArray();
        ShieldThreatHit[] Incoming(uint source, long from, long to) => roles.SelectMany(role =>
        {
            var own = wire.Where(f => f.Observer == role.Character.Id && f.Opcode == OrdinaryMeleePackets.Message && f.At <= to)
                .Select(ReadBossOrdinary).Where(r => r.Source == source && r.Target == role.Character.Id).OrderBy(r => r.At).ToArray();
            return own.Where(r => r.At >= from && r.Amount > 0 && r.Animation == ushort.MaxValue
                    && (r.Flags & (8 | HealingPackets.RecoveryFlag)) == 0)
                .Select(cut => new { Cut = cut, Start = own.LastOrDefault(r => r.At <= cut.At && r.Animation is > 0 and < ushort.MaxValue) })
                .Where(p => p.Start is not null && p.Start.At >= from)
                .Select(p =>
                {
                    var hp = OwnHp(role.Character.Id, p.Cut.At - Stopwatch.Frequency / 4, p.Cut.At + Stopwatch.Frequency / 4);
                    return new ShieldThreatHit(role.Character.Id, p.Cut, p.Start!, hp, role.CaptureBossHealth(),
                        hp.Length == 1 && hp[0].Delta == -p.Cut.Amount);
                });
        }).OrderBy(h => h.Cut.At).ToArray();
        int HornCount(InventorySnapshot value) => value.Items.Where(i => i.ContainerId == 0 && i.TemplateId == horn).Sum(i => i.Quantity);
        ScenePoint? ReadPoint(string prefix)
        {
            var x = Environment.GetEnvironmentVariable(prefix + "_X"); var y = Environment.GetEnvironmentVariable(prefix + "_Y");
            if (x is null && y is null) return null;
            Require(float.TryParse(x, NumberStyles.Float, CultureInfo.InvariantCulture, out var px)
                && float.TryParse(y, NumberStyles.Float, CultureInfo.InvariantCulture, out var py)
                && float.IsFinite(px) && float.IsFinite(py), "Both optional assembly coordinates must be finite: " + prefix);
            return new(float.Parse(x!, CultureInfo.InvariantCulture), float.Parse(y!, CultureInfo.InvariantCulture));
        }
        void ReadMap(bool force = false)
        {
            mapCapture.Read(roles.Select(r => checked((uint)r.Character.Id)).Concat(bornBosses)
                .Concat(roles.SelectMany(r => r.eidolonNativeActors.Keys.Concat(r.partyOwnedSummons.Keys))), force);
            ownerFaults = mapCapture.Faults;
        }
        async Task Save()
        {
            ReadMap(force: true); await mapCapture.Save(evidence);
            await Write("evidence.json", new { Phase = phase, EncounterState = encounterState.ToString(), OriginalBudgetStartedAt = combatAt,
                CurrentBoss = boss, Clock = new { clockAt, clockUtc }, Frames = wire.ToArray(), Casts = casts.ToArray(),
                Births = births, Observations = observations, Stock = stockSteps, Taunt = tauntResult, Formation = formationResult, Hate = hate,
                HealingCasts = healCasts.ToArray(), Heals = heals.ToArray(), Failures = failures.ToArray(),
                Map = mapCapture.Proof(), Transport = ShieldProbeTransportProof(roles, receiveWatches),
                Retained = true, BossVictory = false });
        }
        Task Write(string name, object value) => File.WriteAllTextAsync(Path.Combine(evidence, name), JsonSerializer.Serialize(value, new JsonSerializerOptions { WriteIndented = true }));
        static async Task Healthy()
        { using var response = await http.GetAsync("/health"); using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Require(response.IsSuccessStatusCode && json.RootElement.GetProperty("status").GetString() == "ready", "Shared fleet notReady; stop dependent work."); }

        ShieldThreatHateSummary RebuildHate(long from, BossEidolonBuff source, BossEidolonBuff removed, PartyCastReceipt receipt)
        {
            long shieldHate = 0, harpHate = 0; var gaps = new HashSet<string>(); var dominant = false;
            var baseFrames = permanent.ToDictionary(p => p.Key, p => p.Value.AttributeBuildPlan!.CreateFactory(checked((uint)p.Key)).ReadSnapshot(DateTimeOffset.UtcNow));
            // Rebuild only committed own-stream ordinary damage and the one
            // known leading spell. Unknown additional output makes the ledger
            // incomplete rather than receiving a guessed zero contribution.
            var inputs = wire.Where(f => f.Observer is 2962 or 2963 && f.At >= from && f.At <= removed.At
                    && f.Opcode == OrdinaryMeleePackets.Message)
                .Where(f => IsBossOrdinaryDamage(f, checked((uint)f.Observer), boss))
                .Select(f => (At: f.At, Source: checked((uint)f.Observer), Kind: "own-ordinary", Damage: (long)ReadBossOrdinary(f).Amount)).ToList();
            var leading = receipt.ResultFrames.Where(h => h.Source == 2962 && h.Target == boss && h.Value > 0
                && h.Skill == taunt.SkillId && (h.Flags & (SkillResultPackets.MissPresentation | SkillResultPackets.HealingPresentation)) == 0).ToArray();
            if (leading.Length != 1) gaps.Add("leading51407-exact-positive-result-not-single");
            if (leading.Length == 1) inputs.Add((source.At, 2962, "leading51407-at-formal-source-boundary", leading[0].Value));
            var otherSpell = wire.Where(f => f.Observer is 2962 or 2963 && f.At >= from && f.At <= removed.At && f.Opcode == SkillResultPackets.Message)
                .Select(f => WhipReadDamage(Convert.FromHexString(f.Hex))).Any(h => h is { } r && r.Target == boss && r.Value > 0 && r.Skill != taunt.SkillId);
            if (otherSpell) gaps.Add("additional-player-spell-damage-not-reconstructed");
            if (wire.Where(f => f.Observer == 2962 && f.At >= from && f.At <= removed.At).Select(ReadBossEidolonHealth)
                .OfType<BossEidolonHealth>().Any(h => h.Target == boss && h.Source is 2962 or 2963 && h.Effect != 0 && h.Delta < 0))
                gaps.Add("additional-effect-health-damage-not-reconstructed");
            if (permanent.Values.Any(p => p.AttributeBuildPlan!.EquipmentEvents.Any(e => e.Trigger is 1 or 2
                    && (e.Program.Once.Any(c => c is CandidateEffectThreatCommand or CandidateEffectTauntCommand)
                        || e.Program.Once.Any(c => c is CandidateEffectChildCommand or CandidateEffectTargetChildCommand)))))
                gaps.Add("outgoing-permanent-threat-or-child-event-requires-authoritative-source-audit");
            if (inputs.Any(h => h.Source == 2963 && Math.Abs(Stopwatch.GetElapsedTime(h.At, source.At).TotalMilliseconds) < 250))
                gaps.Add("rival-result-within-ambiguous-leading-world-commit-publication-boundary");
            var forced = Incoming(boss, source.At, removed.At).Where(h => h.Observer == 2962 && h.ExactHp).ToArray();
            foreach (var hit in inputs.OrderBy(h => h.At).ThenBy(h => h.Source))
            {
                var beforeShield = shieldHate; var beforeHarp = harpHate;
                var frame = baseFrames[hit.Source];
                var rate = frame.Channels.GetValueOrDefault(EquipmentAttributeChannels.ThreatRate)?.Value ?? 0;
                var flat = frame.Channels.GetValueOrDefault("combat.threat-flat")?.Value ?? 0;
                var historicalBuffs = wire.Where(f => f.Observer == hit.Source && f.At <= hit.At
                        && f.Opcode is BuffPackets.AddMessage or BuffPackets.RemoveMessage)
                    .Select(ReadBossEidolonBuff).Where(b => b.Target == hit.Source).GroupBy(b => (b.Effect, b.SourceKey))
                    .Select(group => group.MaxBy(b => b.At)!).Where(b => !b.Removal).ToArray();
                foreach (var buff in historicalBuffs)
                {
                    // Read each original add/remove at the hit time; current
                    // AdvertisedExpired does not erase an earlier active source.
                    var stream = Buffs(hit.Source, buff.Effect).Where(b => b.SourceKey == buff.SourceKey && b.At <= hit.At).ToArray();
                    var last = stream.LastOrDefault(); if (last is null || last.Removal) continue;
                    var program = effects.Programs.Get(buff.Effect).Program;
                    if (program is null || program.Gaps.Count != 0) { gaps.Add("unqualified-live-buff-threat-source/" + buff.Effect); continue; }
                    foreach (var macro in program.Definition.OrdinaryMacros.Where(m => m.Kind is 2121 or 2122 or 2123))
                    {
                        var p = macro.Command!.Parameters;
                        if (p.Count != 6 || p.Skip(1).Any(v => v != 0)) { gaps.Add("non-single-axis-buff-threat-source/" + buff.Effect); continue; }
                        if (macro.Kind == 2121) flat += (double)p[0] * buff.Stacks; else rate += (double)p[0] * buff.Stacks;
                    }
                }
                if (hit.Kind != "own-ordinary")
                {
                    // Source publication follows the joint HP commit. The
                    // source's100% contribution is conservatively included
                    // even when its native add arrives after the hit packet.
                    var self = effects.Programs.Get(51114).Program!;
                    var addition = self.Definition.OrdinaryMacros.Single(m => m.Kind == 2122).Command!.Parameters[0];
                    if (!Buffs(2962, 51114).Any(b => !b.Removal && b.At <= hit.At)) rate += (double)addition;
                }
                var amount = (double)MathF.Round((float)hit.Damage * Math.Max(0f, 1f + (float)rate * 0.01f), MidpointRounding.AwayFromZero) + flat;
                var delta = amount >= long.MaxValue ? long.MaxValue : amount <= long.MinValue ? long.MinValue : checked((long)amount);
                if (hit.Source == 2962) shieldHate = Sat(shieldHate, delta); else harpHate = Sat(harpHate, delta);
                if (hit.Kind != "own-ordinary") shieldHate = Sat(Math.Max(1, Math.Max(shieldHate, harpHate)), 500);
                hate.Add(new(hit.At, hit.Source, hit.Kind, hit.Damage, rate, flat, delta, beforeShield, beforeHarp, shieldHate, harpHate, gaps.Count == 0, gaps.ToArray()));
                // Use the more conservative current1.3 distance weight. A
                // new boss Started must follow the rival damage and remain
                // inside the actual native source window, never a locked cut.
                if (hit.Source == 2963 && hit.At >= source.At && harpHate > shieldHate * 1.3d
                    && forced.Any(f => f.Started.At > hit.At + Stopwatch.Frequency / 4)) dominant = true;
            }
            if (gaps.Count != 0) dominant = false;
            return new(gaps.Count == 0, dominant, gaps.ToArray());
            static long Sat(long previous, long delta) => (long)Math.Clamp((decimal)previous + delta, 0m, long.MaxValue);
        }
    }
}
