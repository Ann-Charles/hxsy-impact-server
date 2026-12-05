using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static partial class FiveServiceLiveProtocolTests
{
    private sealed class PairedUtilityIncomplete(string message) : Exception(message);
    private sealed record PairedUtilityStats(BossNativeFrame Frame, uint Critical, float CriticalDamage,
        uint Maximum, uint Defence, string Boundary);
    private sealed record PairedUtilityIncoming(long Owner, BossOrdinaryResult Started, BossOrdinaryResult Cut,
        BossEidolonHealth[] OwnHp, bool ExactHp);

    // Explicit opt-in protocol acceptance. Merely compiling/registering this
    // entry does not establish any of its native gameplay gates.
    internal static async Task PairedProfessionUtilities()
    {
        var mode = Environment.GetEnvironmentVariable("HXSY_PAIRED_UTILITIES_MODE") ?? "stats";
        Require(mode is "stats" or "book" or "harp" or "harp-shield", "Paired utility mode must be stats, book, harp or harp-shield.");
        var configuredStatsCaster = Environment.GetEnvironmentVariable("HXSY_PAIRED_UTILITIES_STATS_CASTER");
        Require(configuredStatsCaster is null || mode == "stats" && (configuredStatsCaster is "both" or "2964" or "2967"),
            "HXSY_PAIRED_UTILITIES_STATS_CASTER is only valid in stats mode and must be both,2964 or2967.");
        var statsCaster = configuredStatsCaster ?? "both";
        var evidence = Path.GetFullPath(Environment.GetEnvironmentVariable("HXSY_PAIRED_UTILITIES_EVIDENCE")
            ?? "work/logs/20261018/paired-utilities-" + mode + "-" + DateTimeOffset.UtcNow.ToString("HHmmss"));
        Require(!Directory.Exists(evidence) || !Directory.EnumerateFileSystemEntries(evidence).Any(),
            "A paired utility evidence directory already contains originals; choose a fresh batch path.");
        Directory.CreateDirectory(evidence);
        var resources = Resources(); var skills = new ClientSkillCatalog(resources);
        (string Name, string Key)[] names = [("剑盾", "shield"), ("小竖琴", "harp"), ("双手杖", "staff"),
            ("法书", "book"), ("魔枪", "lance"), ("圣剑", "holy")];
        await using var roster = new PersistentCombatRoster(Directory.GetCurrentDirectory(), 1,
            names.Select(n => (Mask: skills.Classes.Single(c => c.Name == n.Name).ClassMask, n.Key, Name: "组测" + n.Name)).ToArray(),
            "six-profession-party-experts60", readExistingOnly: true);
        var retained = roster.LoadExisting();
        var pairs = mode == "stats" ? new[] { (Caster: 2964L, Peer: 2962L), (Caster: 2967L, Peer: 2962L) }
            : mode == "book" ? new[] { (Caster: 2965L, Peer: 2963L) } : new[] { (Caster: 2963L, Peer: 2962L) };
        if (mode == "stats" && statsCaster != "both")
            pairs = pairs.Where(pair => pair.Caster.ToString(CultureInfo.InvariantCulture) == statsCaster).ToArray();
        var results = new List<object>(); var allPassed = true;
        foreach (var pair in pairs)
        {
            var run = new PairedUtilityRun(resources, roster, retained.Single(m => m.Character.Id == pair.Caster),
                retained.Single(m => m.Character.Id == pair.Peer), mode, Path.Combine(evidence, pair.Caster.ToString(CultureInfo.InvariantCulture)));
            var passed = await run.Execute(); allPassed &= passed;
            results.Add(new { pair.Caster, pair.Peer, Passed = passed, run.Evidence });
        }
        await File.WriteAllTextAsync(Path.Combine(evidence, "complete.json"), JsonSerializer.Serialize(new
        { Mode = mode, StatsCasterFilter = mode == "stats" ? statsCaster : null, Passed = allPassed, Pairs = results, Retained = true, BossVictory = false,
            Boundary = "Native paired representative effects only. No official formula, all-skills, GUI or Boss-victory acceptance is implied." }, new JsonSerializerOptions { WriteIndented = true }));
        if (!allPassed) throw new PairedUtilityIncomplete("A paired effect remains incomplete; original segment evidence and normal releases are retained.");
    }

    private sealed partial class PairedUtilityRun
    {
        private readonly ClientResourceCatalog resources;
        private readonly PersistentCombatRoster roster;
        private readonly PersistentCombatRoster.Member[] members;
        private readonly string mode;
        internal string Evidence { get; }
        private readonly ClientSkillCatalog skills;
        private readonly ClientSpellVariableCatalog variables;
        private readonly CurrentSkillEffectCatalog effects;
        private readonly ClientTargetedSkillCatalog targeted;
        private readonly ClientItemCatalog items;
        private readonly ClientSceneCatalog scenes;
        private readonly CharacterProgressStore progress;
        private readonly InventoryStore inventory;
        private readonly ShieldProbeMapCapture map;
        private readonly ConcurrentQueue<BossNativeFrame> wire = new();
        private readonly List<NativePacketObservation> taps = [];
        private readonly List<ShieldProbeObserverWatch> watches = [];
        private readonly List<Role> roles = [];
        private readonly HashSet<long> closed = [];
        private readonly ConcurrentQueue<PartyCastReceipt> casts = new();
        private readonly ConcurrentQueue<PartyCastReceipt> healingCasts = new();
        private readonly ConcurrentQueue<BossCastObservation> healing = new();
        private readonly ConcurrentQueue<BossLocalFailure> healingFailures = new();
        private readonly List<object> observations = [];
        private readonly List<object> stockSteps = [];
        private readonly List<object> cases = [];
        private readonly Dictionary<long, InventorySnapshot> initialInventory = [];
        private readonly Dictionary<long, InventorySnapshot> stock = [];
        private readonly Dictionary<long, CharacterInitialProfile> originalProfiles = [];
        private readonly Dictionary<long, CharacterInitialProfile> selectedProfiles = [];
        private readonly Dictionary<long, PersistentCombatRoster.OwnerObservation> beforeOwners = [];
        private readonly Dictionary<long, Dictionary<uint, int>> granted = [];
        private readonly Dictionary<long, Dictionary<uint, int>> paid = [];
        private readonly Dictionary<long, HashSet<long>> consumedInstances = [];
        private readonly HashSet<uint> observedBossTemplates;
        private readonly List<BossSceneInterference> interference = [];
        private readonly long clockAt = Stopwatch.GetTimestamp();
        private readonly DateTimeOffset clockUtc = DateTimeOffset.UtcNow;
        private string phase = "paired/admission";
        private long budgetAt;
        private int isolationCursor;
        private bool isolated;
        private bool bossActive;
        private uint boss;
        private Role caster = null!, peer = null!;

        internal PairedUtilityRun(ClientResourceCatalog resources, PersistentCombatRoster roster,
            PersistentCombatRoster.Member source, PersistentCombatRoster.Member receiver, string mode, string evidence)
        {
            this.resources = resources; this.roster = roster; members = [source, receiver]; this.mode = mode; Evidence = evidence;
            Directory.CreateDirectory(Evidence);
            skills = new(resources); variables = new(resources); effects = new(resources); targeted = new(resources);
            items = new(new(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256), resources);
            scenes = new(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256);
            progress = new(roster.Target); inventory = new(roster.Target, items.GetItem);
            map = new(Environment.GetEnvironmentVariable("HXSY_PAIRED_UTILITIES_MAP_LOG")
                ?? throw new InvalidOperationException("HXSY_PAIRED_UTILITIES_MAP_LOG must identify the actual Map stdout."),
                Environment.GetEnvironmentVariable("HXSY_PAIRED_UTILITIES_MAP_STDERR"));
            observedBossTemplates = resources.GetAll("C_Biology.ini")
                .Where(row => row.ClientId is > 0 && row.Fields.Length == 71 && row.Fields[10] == "5" && row.Fields[6] is "4" or "11")
                .Select(row => row.ClientId!.Value).Append(61103u).ToHashSet();
        }

        internal async Task<bool> Execute()
        {
            Exception? primary = null, cleanup = null; var passed = false; string? incomplete = null;
            Exception? normalReleaseFailure = null;
            var evidenceErrors = new List<object>();
            foreach (var member in members)
            {
                beforeOwners.Add(member.Character.Id, roster.ReadOwner(member.Character));
                Require(!beforeOwners[member.Character.Id].OwnerPresent, "Do not replace an existing real owner.");
                originalProfiles.Add(member.Character.Id, progress.GetOrCreate(member.Character));
                selectedProfiles.Add(member.Character.Id, originalProfiles[member.Character.Id]);
                initialInventory.Add(member.Character.Id, inventory.Get(member.Character.AccountId, member.Character.Id));
                stock.Add(member.Character.Id, initialInventory[member.Character.Id]);
                granted.Add(member.Character.Id, []); paid.Add(member.Character.Id, []);
                consumedInstances.Add(member.Character.Id, []);
            }
            await Write("setup.json", new { Mode = mode, Retained = true, Members = members.Select(m => new { m.Character.Id, m.Character.ClassId }),
                BeforeOwners = beforeOwners, Profiles = originalProfiles, Inventory = initialInventory,
                resources.GameSha256, resources.PackageIndexSha256, Map = map.Proof(), Clock = new { clockAt, clockUtc },
                Boundary = "Existing persistent identities only. No fixture, owner reset, online GM HP, forced resource/queue, NPC deletion or fabricated confirmation." });
            try
            {
                await Healthy();
                foreach (var member in members)
                {
                    var role = new Role(member.Character, member.Account, member.Password) { bossExpectedTemplates = observedBossTemplates };
                    role.onZoneOpened = native =>
                    {
                        role.ResetPartyView(); role.ResetBookStaffHarpNative(); role.bossNativeActors.Clear();
                        role.eidolonNativeActors.Clear(); role.eidolonNativeSlots.Clear();
                        var tap = native.Observe(packet =>
                        {
                            role.ObservePartyRegistration(packet, resources); role.ObservePartyActor(packet); role.ObserveWhipResource(packet);
                            role.ObserveBookStaffHarpNative(packet); role.ObserveBossNative(packet); role.ObserveEidolonNative(packet);
                            wire.Enqueue(new(role.Character.Id, Volatile.Read(ref phase), Stopwatch.GetTimestamp(), Id(packet), Convert.ToHexString(packet)));
                            if (Id(packet) == RequestFailurePackets.FailureMessage) native.AcknowledgeExpectedFailure(packet);
                            return false;
                        }, 1);
                        taps.Add(tap); watches.Add(new(role.Character.Id, tap.ReadAsync(CancellationToken.None).AsTask()));
                    };
                    roles.Add(role); await role.Connect(initializeGm: false);
                    Require(role.BossMap == 3 && role.BossOwnHp > 0 && role.eidolonNativeActors.IsEmpty,
                        "Paired utilities require living map3 owners without an automatic pet.");
                    var owner = roster.ReadOwner(member.Character);
                    Require(owner.OwnerPresent && owner.OwnerEpoch == beforeOwners[member.Character.Id].OwnerEpoch + 1,
                        "The real admission acquired another owner generation.");
                    var bag = Convert.ToHexString(InventoryPackets.FinalState(initialInventory[member.Character.Id], items.GetItem));
                    Require(wire.Any(f => f.Observer == member.Character.Id && f.Opcode == InventoryPackets.FinalStateMessage && f.Hex == bag),
                        "The native initial inventory differs from this offline authoritative prefix.");
                }
                caster = roles[0]; peer = roles[1];
                if (mode == "book") await Branch(caster, 0);
                if (mode == "harp" || mode == "book") await Branch(roles.Single(r => r.Character.Id == 2963), 1);
                if (mode == "harp-shield")
                {
                    await Branch(caster, 0);
                    observations.Add(new { Phase = "harp-shield/retained-selected-profile", caster.Character.Id,
                        OriginalBranch = originalProfiles[caster.Character.Id].WeaponExpert.SelectedBranch,
                        SelectedBranch = selectedProfiles[caster.Character.Id].WeaponExpert.SelectedBranch,
                        Boundary = "Real native left selection and its complete grants only. The selected left profile is retained after normal Confirmed; no in-combat restoration request, old right-profile acceptance rewrite or direct learned-state edit." });
                }
                foreach (var role in roles) await role.Gm("gm team " + caster.Character.Id);
                var origin = Point();
                await Move(caster, origin, "native-assembly-source");
                await Move(peer, new(origin.X + (mode == "stats" ? 8 : 2), origin.Y), "native-assembly-peer");
                await Wait(() => roles.All(r => !r.bossNativeActors.Values.Any(a => a.Hp > 0 && a.RemovedAt is null
                    && (a.Flags & BiologyDeathPackets.DeadActorFlag) == 0)), "A prior Boss has not actually left both assembled native views.", 15000);
                isolationCursor = wire.Count; isolated = true;
                observations.Add(new { Phase = "paired/quiet-assembly-isolation-begins", At = Stopwatch.GetTimestamp(), FirstFrameIndex = isolationCursor,
                    Actual = roles.Select(r => r.CaptureBossHealth()).ToArray(),
                    Boundary = "Travel frames remain original evidence. Only the quiet, actual acknowledged assembly starts this representative effect's isolation window; no old NPC is controlled or removed." });
                Check();
                if (mode == "stats") await StatsCase();
                else
                {
                    foreach (var role in roles)
                    {
                        var before = role.CaptureBossHealth();
                        if (before.Hp < before.Maximum) await role.PrepareNativeProbeHealth("gm heal",
                            hp => hp == role.CaptureBossHealth().Maximum, "paired/one-initial-before-boss");
                        observations.Add(new { Phase = "one-initial-pre-birth-health", role.Character.Id, Before = before, After = role.CaptureBossHealth() });
                        Require(role.BossOwnHp == role.CaptureBossHealth().Maximum, "One initial pre-birth heal was not observed.");
                    }
                    if (mode == "book") await BookCase();
                    else if (mode == "harp-shield") await HarpShieldCase(spawnBoss: true);
                    else await HarpCase();
                }
                Check(); passed = true;
            }
            catch (PairedUtilityIncomplete error)
            { incomplete = error.Message; await Write("incomplete.json", new { Phase = phase, Error = error.ToString(), Passed = false, Retained = true }); }
            catch (Exception error) when (error is not OutOfMemoryException)
            { primary = error; await Write("failure.json", new { Phase = phase, Error = error.ToString(), Passed = false, Retained = true }); }
            finally
            {
                phase = "paired/normal-release";
                foreach (var role in roles)
                    try { if (!closed.Contains(role.Character.Id)) await role.Close(); await WaitReleased(roster.Target, role.Character); closed.Add(role.Character.Id); }
                    catch (Exception error) when (error is not OutOfMemoryException)
                    { normalReleaseFailure ??= error; cleanup ??= error; evidenceErrors.Add(new { Stage = "normal-role-release", role.Character.Id, Error = error.ToString() }); }
                foreach (var tap in taps)
                    try { tap.Dispose(); }
                    catch (Exception error) when (error is not OutOfMemoryException)
                    { cleanup ??= error; evidenceErrors.Add(new { Stage = "observer-disposal", Error = error.ToString() }); }
                // Preserve the complete original native capture and receipts
                // before any optional rich Catalog metadata is serialized.
                // Each independent write is attempted even if a sibling fails.
                await Preserve("raw-frames", () => Write("frames.json", wire.ToArray()));
                await Preserve("raw-receipts", () => Write("receipts.json", casts.ToArray()));
                await Preserve("raw-healing-receipts", () => Write("healing-receipts.json", healingCasts.ToArray()));
                await Preserve("raw-healing-observations", () => Write("healing-observations.json", healing.ToArray()));
                await Preserve("raw-healing-failures", () => Write("healing-failures.json", healingFailures.ToArray()));
                try
                {
                    var owners = members.Select(m => new { m.Character.Id, Before = beforeOwners[m.Character.Id], After = roster.ReadOwner(m.Character),
                        Attempted = roles.Any(r => r.Character.Id == m.Character.Id && r.AdmissionAttempted) }).ToArray();
                    // A metadata/file error does not negate an independently
                    // proven normal release or prevent its retained PG read.
                    var confirmed = normalReleaseFailure is null && owners.All(o => !o.After.OwnerPresent && o.After.LeaseUntilUtcMs == 0
                        && (!o.Attempted || o.After.OwnerEpoch == o.Before.OwnerEpoch + 1));
                    var after = confirmed ? members.ToDictionary(m => m.Character.Id, m => progress.GetOrCreate(m.Character)) : null;
                    var final = confirmed ? members.ToDictionary(m => m.Character.Id, m => inventory.Get(m.Character.AccountId, m.Character.Id)) : null;
                    var road = after is not null && originalProfiles.All(p => p.Value.AdventureRoadNodes.Order().SequenceEqual(after[p.Key].AdventureRoadNodes.Order()));
                    var profileMatched = after is not null && originalProfiles.All(p => after[p.Key].ClassMask == p.Value.ClassMask
                        && after[p.Key].Level == p.Value.Level && after[p.Key].WeaponExpert.Weapons.All(weapon =>
                            p.Value.WeaponExpert.Weapons.TryGetValue(weapon.Key, out var original)
                            && weapon.Value.Select(branch => branch.Level).SequenceEqual(original.Select(branch => branch.Level))));
                    var selectedBranchMatched = after is not null && selectedProfiles.All(p =>
                        after[p.Key].WeaponExpert.SelectedBranch == p.Value.WeaponExpert.SelectedBranch);
                    var stockMatched = final is not null && members.All(m => ExactInventoryWithWear(stock[m.Character.Id], final[m.Character.Id]));
                    var instancesRetained = final is not null && members.All(m => initialInventory[m.Character.Id].Items.All(old =>
                        final[m.Character.Id].Items.Any(now => now.InstanceId == old.InstanceId && now.TemplateId == old.TemplateId
                            && now.CharacterId == old.CharacterId && now.ContainerId == old.ContainerId && now.Slot == old.Slot)
                        || consumedInstances[m.Character.Id].Contains(old.InstanceId)));
                    var wear = final is null ? null : members.SelectMany(m => stock[m.Character.Id].Items.Select(expected =>
                    {
                        var actual = final[m.Character.Id].Items.SingleOrDefault(i => i.InstanceId == expected.InstanceId);
                        return new { Owner = m.Character.Id, expected.InstanceId, expected.TemplateId,
                            ExpectedDurability = expected.Durability, ActualDurability = actual?.Durability,
                            Difference = actual is null ? (int?)null : actual.Durability - expected.Durability,
                            AllowedWearOnly = actual is not null && actual.Durability <= expected.Durability };
                    }).Where(w => w.ActualDurability != w.ExpectedDurability)).ToArray();
                    await Write("release.json", new { Confirmed = confirmed, Owners = owners, RoadMatched = road, ProfileIdentityLevelAndExpertLevelsMatched = profileMatched,
                        SelectedExpertBranchesMatched = selectedBranchMatched,
                        ExpertBranches = members.Select(m => new { m.Character.Id,
                            Original = originalProfiles[m.Character.Id].WeaponExpert.SelectedBranch,
                            SelectedThroughNative = selectedProfiles[m.Character.Id].WeaponExpert.SelectedBranch,
                            Persisted = after?.GetValueOrDefault(m.Character.Id)?.WeaponExpert.SelectedBranch }).ToArray(),
                        StockMatched = stockMatched,
                        InitialInstancesRetainedExceptConsumedMaterials = instancesRetained, InitialInventory = initialInventory, FinalInventory = final,
                        ExpectedInventory = stock, ConsumedExactInstanceIds = consumedInstances, DurabilityChanges = wear,
                        InventoryComparison = "Exact complete containers and full instance records, including id/owner/container/slot/template/quantity; only durability may decrease and each such change is listed separately.",
                        Granted = granted, Paid = paid, PersistedProfiles = after, Retained = true, Boss = boss, BossVictory = false,
                        Error = primary?.ToString(), Incomplete = incomplete, NormalReleaseError = normalReleaseFailure?.ToString(),
                        PriorEvidenceErrors = evidenceErrors.ToArray(), Cleanup = cleanup?.ToString() });
                    if (!confirmed || !road || !profileMatched || !selectedBranchMatched || !stockMatched || !instancesRetained)
                        cleanup ??= new InvalidDataException("Exact normal Confirmed/Road/inventory retention or scoped Map fault gate failed.");
                }
                catch (Exception error) when (error is not OutOfMemoryException)
                { cleanup ??= error; evidenceErrors.Add(new { Stage = "normal-release-persistent-snapshot", Error = error.ToString() }); }
                await Preserve("map-fixed-append", SaveMap);
                if (map.Faults.Length > 0)
                {
                    var error = new InvalidDataException("A scoped Map fault was captured in the final fixed append: " + string.Join('\n', map.Faults));
                    cleanup ??= error; evidenceErrors.Add(new { Stage = "final-map-scope", Error = error.ToString() });
                }
                await Preserve("rich-evidence", Save);
                await Preserve("evidence-error-ledger", () => Write("evidence-errors.json", evidenceErrors.ToArray()));
            }
            await Write("complete.json", new { Passed = passed && primary is null && cleanup is null, Incomplete = incomplete,
                Cases = cases, EvidenceErrors = evidenceErrors.ToArray(), Retained = true, BossVictory = false, Error = primary?.ToString(), Cleanup = cleanup?.ToString() });
            if (primary is not null) throw primary; if (cleanup is not null) throw cleanup;
            return passed;

            async Task Preserve(string stage, Func<Task> write)
            {
                try { await write(); }
                catch (Exception error) when (error is not OutOfMemoryException)
                { cleanup ??= error; evidenceErrors.Add(new { Stage = stage, Error = error.ToString() }); }
            }
        }

        private static bool ExactInventoryWithWear(InventorySnapshot expected, InventorySnapshot actual)
        {
            if (!expected.Containers.OrderBy(c => c.Id).SequenceEqual(actual.Containers.OrderBy(c => c.Id))
                || expected.Items.Count != actual.Items.Count
                || expected.Items.Select(i => i.InstanceId).Distinct().Count() != expected.Items.Count
                || actual.Items.Select(i => i.InstanceId).Distinct().Count() != actual.Items.Count) return false;
            var byInstance = actual.Items.ToDictionary(i => i.InstanceId);
            return expected.Items.All(item => byInstance.TryGetValue(item.InstanceId, out var saved)
                && saved.Durability <= item.Durability && saved == (item with { Durability = saved.Durability }));
        }
        private PlayerSkillDefinition Skill(ushort id) => skills.GetByClientId(id) ?? throw new InvalidDataException("Current skill absent: " + id);
        private int Remaining() => budgetAt == 0 ? 300000 : Math.Max(0, (int)(300000 - Stopwatch.GetElapsedTime(budgetAt).TotalMilliseconds));
        private void StartBudget() { if (budgetAt == 0) budgetAt = Stopwatch.GetTimestamp(); }
        private async Task Branch(Role role, short branch)
        {
            var saved = selectedProfiles[role.Character.Id];
            Require(saved.WeaponExpert.Weapons.TryGetValue(saved.ClassMask, out var branches) && branches[branch].Level >= 60,
                "The legitimate retained60 branch is unavailable; no grant is manufactured.");
            var selected = saved with { WeaponExpert = saved.WeaponExpert with { SelectedBranch = branch } };
            var projected = new ClientWeaponExpertEffectCatalog(resources).Project(selected,
                new PlayerAttributeFactory(checked((uint)role.Character.Id), PlayerAttributeMacroFactory.QualifiedDefinitions));
            role.partyExpectedGrants = projected.GrantedSkills; role.partyExpectedSwaps = projected.SwappedSkills;
            if (saved.WeaponExpert.SelectedBranch != branch) await role.SelectWhipExpert(branch);
            await WaitWhipNativeGrants(role.partyLearned, projected.GrantedSkills, projected.SwappedSkills);
            selectedProfiles[role.Character.Id] = selected;
            observations.Add(new { Phase = "legitimate-native-branch", role.Character.Id, Branch = branch, projected.GrantedSkills, projected.SwappedSkills });
        }
        private ScenePoint Point()
        {
            var rawX = Environment.GetEnvironmentVariable("HXSY_PAIRED_UTILITIES_ASSEMBLY_X");
            var rawY = Environment.GetEnvironmentVariable("HXSY_PAIRED_UTILITIES_ASSEMBLY_Y");
            if (rawX is null && rawY is null) return mode is "harp" or "harp-shield" ? new(363.107f, 527.633f) : new(458.5625f, 651.875f);
            Require(float.TryParse(rawX, NumberStyles.Float, CultureInfo.InvariantCulture, out var x) && float.IsFinite(x)
                && float.TryParse(rawY, NumberStyles.Float, CultureInfo.InvariantCulture, out var y) && float.IsFinite(y),
                "Both paired assembly coordinates must be finite.");
            return new(float.Parse(rawX!, CultureInfo.InvariantCulture), float.Parse(rawY!, CultureInfo.InvariantCulture));
        }
        private async Task Move(Role role, ScenePoint requested, string label)
        {
            var collision = scenes.GetMap(role.BossMap)?.Collision ?? throw new InvalidDataException("Actual map collision data is absent.");
            Require(LocalSceneRegistry.ValidPosition(requested) && !collision.IsBlocked(requested), "Requested paired point fails current map collision.");
            phase = "paired/" + label; var started = Stopwatch.GetTimestamp();
            await role.ReturnToPartyBoss(requested);
            var actual = role.CaptureBossHealth();
            Require(BossDistanceSquared(actual.Position, requested) <= 4 && !collision.IsBlocked(actual.Position), "Actual Move/ACK endpoint differs or is blocked.");
            var acknowledgements = wire.Where(f => f.Observer == role.Character.Id && f.At >= started
                && f.Opcode == MovementPackets.PositionAcknowledgementMessage && Convert.FromHexString(f.Hex) is { Length: 14 } p
                && BinaryPrimitives.ReadUInt32LittleEndian(p.AsSpan(2)) == role.Character.Id).ToArray();
            Require(acknowledgements.Length > 0, "No actual owner Move/ACK was retained.");
            observations.Add(new { Phase = phase, role.Character.Id, Requested = requested, Actual = actual, CollisionQualified = true, Acknowledgements = acknowledgements });
            Check();
        }
        private void Check()
        {
            var actors = roles.Select(r => checked((uint)r.Character.Id)).Concat(roles.SelectMany(r => r.bossNativeActors.Keys)).Append(boss);
            map.Read(actors); Require(map.Faults.Length == 0, "Scoped Map fault: " + string.Join('\n', map.Faults));
            RequireShieldProbeTransport(roles.Where(r => !closed.Contains(r.Character.Id)).ToArray(), watches.Where(w => !closed.Contains(w.Owner)).ToArray());
            Require(roles.Where(r => !closed.Contains(r.Character.Id)).All(r => r.BossOwnHp > 0 && r.eidolonNativeActors.IsEmpty),
                "A real paired member died or an active pet appeared; no HP/resource repair is performed.");
            Require(Remaining() > 0, "The original paired300s budget expired.");
            if (!isolated) return;
            var foreign = roles.SelectMany(r => r.bossNativeActors.Values.Where(a => a.Actor != boss && a.Hp > 0
                && a.RemovedAt is null && (a.Flags & BiologyDeathPackets.DeadActorFlag) == 0).Select(a => new { Observer = r.Character.Id, Native = a })).ToArray();
            Require(foreign.Length == 0, "Another living visible Boss contaminates this paired scene: " + JsonSerializer.Serialize(foreign));
            var known = roles.SelectMany(r => r.bossNativeActors.Values).Where(a => a.Actor != boss).DistinctBy(a => a.Actor).ToDictionary(a => a.Actor, a => a.Template);
            var frameSnapshot = wire.ToArray(); var owners = members.Select(m => checked((uint)m.Character.Id)).ToHashSet();
            for (; isolationCursor < frameSnapshot.Length; isolationCursor++)
            {
                var frame = frameSnapshot[isolationCursor];
                if (ReadBossIsolationCombat(frame) is { } combat && owners.Contains(combat.Target) && known.TryGetValue(combat.Source, out var template))
                    interference.Add(new(frame, combat.Source, template, combat.Target, combat.Skill, combat.Kind));
            }
            Require(interference.Count == 0, "A previously observed foreign Boss attacked this pair; preserve original interference evidence.");
            if (bossActive) Require(roles.Where(r => !closed.Contains(r.Character.Id)).All(r => r.PartyTargetAlive(boss)),
                "The actual current Boss died/left before the representative effect gates; no victory is inferred.");
        }
        private async Task Wait(Func<bool> ready, string message, int milliseconds)
        {
            var started = Stopwatch.GetTimestamp();
            while (!ready()) { Check(); if (Stopwatch.GetElapsedTime(started).TotalMilliseconds >= milliseconds) throw new PairedUtilityIncomplete(message); await Task.Delay(25); }
            Check();
        }
        private async Task<T> Guard<T>(Task<T> task, CancellationTokenSource limit)
        {
            try { while (!task.IsCompleted) { Check(); await Task.Delay(25); } return await task; }
            catch { limit.Cancel(); try { await task; } catch (Exception error) when (error is not OutOfMemoryException) { observations.Add(new { Phase = phase, DrainedInputError = error.ToString() }); } throw; }
        }
        private async Task<PartyCastReceipt> Cast(Role owner, PlayerSkillDefinition skill, uint[] targets, string label,
            Func<PartyScytheHealingSnapshot>? beforeSend = null, bool learned = true)
        {
            phase = "paired/" + label; Check();
            Require(!learned || owner.partyLearned.GetValueOrDefault(skill.SkillId) > 0, "Actual native skill registration absent: " + skill.SkillId);
            await EnsureMaterial(owner, skill);
            await owner.WaitNativeProbeCooldown(skill);
            await Wait(() => CasterReady(owner), "Previous native action/global gate is not complete.", 20000);
            var timing = Timing(owner, skill); StartBudget();
            Require(timing.SourceObservationMilliseconds < Remaining(), "The full sourced input window does not fit the original budget.");
            using var limit = new CancellationTokenSource(TimeSpan.FromMilliseconds(Remaining()));
            var task = owner.PartyCast(skill, targets, phase, timing.SourceObservationMilliseconds, allowPrimaryMissRetry: false,
                preparePositivePosition: false, prepareHealingRoom: false, cancellationToken: limit.Token,
                beforeSend: () => { Check(); Require(CasterReady(owner), "Native gate changed before this exact input."); return beforeSend?.Invoke()!; });
            PartyCastReceipt receipt;
            try { receipt = await Guard(task, limit); }
            finally { if (task.Status == TaskStatus.RanToCompletion) casts.Enqueue(task.Result); }
            Require(receipt.Accepted && !receipt.Rejected && receipt.Failures == 0 && receipt.Cancellations == 0
                && (timing.Actionless || receipt.Actions > 0), "Actual utility input rejected/cancelled/actionless; retain this one receipt without retry.");
            // The sourced initial observation starts at the request. If native
            // admission/action was late, finish this same input's real gate;
            // a later request never cancels or stands in for it.
            await Wait(() => CasterReady(owner), "The one accepted input has not completed its actual full action/global window.", 20000);
            observations.Add(new { Phase = phase, Kind = "same-input-complete-native-window", receipt.RequestSentTimestamp,
                InitialObservationEnd = receipt.ObservationEndTimestamp, CompleteAt = Stopwatch.GetTimestamp(), Timing = timing });
            await PayMaterial(owner, skill, receipt); return receipt;
        }
        private BossEidolonBuff[] Buffs(Role owner, uint effect) => wire.Where(f => f.Observer == owner.Character.Id
                && f.Opcode is BuffPackets.AddMessage or BuffPackets.RemoveMessage).Select(ReadBossEidolonBuff)
            .Where(b => b.Target == owner.Character.Id && b.Effect == effect).OrderBy(b => b.At).ToArray();
        private BossEidolonBuff? Removed(Role owner, BossEidolonBuff source, long since = 0) => Buffs(owner, source.Effect)
            .FirstOrDefault(b => b.Removal && b.SourceKey == source.SourceKey && b.At >= Math.Max(source.At, since));
        private bool Live(Role owner, BossEidolonBuff source, int margin = 0) => owner.HasLivePartyBuff(checked((uint)owner.Character.Id), source.Effect, source.SourceKey, margin);
        private PairedUtilityStats[] Stats(Role owner, long since = 0) => wire.Where(f => f.Observer == owner.Character.Id && f.At >= since
            && f.Opcode == InitialStatsPackets.DerivedStatsMessage && Convert.FromHexString(f.Hex).Length == 56).Select(f =>
            { var p = Convert.FromHexString(f.Hex); return new PairedUtilityStats(f, BinaryPrimitives.ReadUInt32LittleEndian(p.AsSpan(2)),
                BitConverter.UInt32BitsToSingle(BinaryPrimitives.ReadUInt32LittleEndian(p.AsSpan(22))), BinaryPrimitives.ReadUInt32LittleEndian(p.AsSpan(10)),
                BinaryPrimitives.ReadUInt32LittleEndian(p.AsSpan(14)), "Own stream only: S8825 has no actor identity. wire+2 Critical, wire+22 float CriticalDamage; full original56 bytes retained."); }).ToArray();
        private PairedUtilityIncoming[] Incoming(long from, long to) => roles.SelectMany(owner =>
        {
            var ordinary = wire.Where(f => f.Observer == owner.Character.Id && f.Opcode == OrdinaryMeleePackets.Message && f.At <= to)
                .Select(ReadBossOrdinary).Where(r => r.Source == boss && r.Target == owner.Character.Id).OrderBy(r => r.At).ToArray();
            return ordinary.Where(c => c.At >= from && c.Amount > 0 && c.Animation == ushort.MaxValue && (c.Flags & (8 | HealingPackets.RecoveryFlag)) == 0)
                .Select(c => new { Cut = c, Start = ordinary.LastOrDefault(s => s.At <= c.At && s.Animation is > 0 and < ushort.MaxValue) })
                .Where(p => p.Start is not null && p.Start.At >= from).Select(p =>
                { var hp = wire.Where(f => f.Observer == owner.Character.Id && f.At >= p.Cut.At - Stopwatch.Frequency / 4 && f.At <= p.Cut.At + Stopwatch.Frequency / 4)
                    .Select(ReadBossEidolonHealth).OfType<BossEidolonHealth>().Where(h => h.Target == owner.Character.Id).DistinctBy(h => (h.At, h.Hex)).ToArray();
                    return new PairedUtilityIncoming(owner.Character.Id, p.Start!, p.Cut, hp, hp.Length == 1 && hp[0].Delta == -p.Cut.Amount); });
        }).OrderBy(i => i.Cut.At).ToArray();
        private async Task SaveMap()
        {
            map.Read(roles.Select(r => checked((uint)r.Character.Id)).Concat(roles.SelectMany(r => r.bossNativeActors.Keys)).Append(boss), force: true);
            await map.Save(Evidence);
        }
        private async Task Save()
        {
            await Write("evidence.json", new { Mode = mode, Phase = phase, OriginalBudgetStartedAt = budgetAt, Frames = wire.ToArray(),
                Casts = casts.ToArray(), Observations = observations, StockSteps = stockSteps, Cases = cases, HealingCasts = healingCasts.ToArray(),
                Healing = healing.ToArray(), HealingFailures = healingFailures.ToArray(), SceneInterference = interference,
                Map = map.Proof(), Transport = ShieldProbeTransportProof(roles, watches), Retained = true, Boss = boss, BossVictory = false });
        }
        private Task Write(string name, object value) => File.WriteAllTextAsync(Path.Combine(Evidence, name), JsonSerializer.Serialize(value, new JsonSerializerOptions { WriteIndented = true }));
        private static async Task Healthy()
        { using var response = await http.GetAsync("/health"); using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Require(response.IsSuccessStatusCode && body.RootElement.GetProperty("status").GetString() == "ready", "Shared fleet is not Ready; stop dependent live work."); }
    }
}
