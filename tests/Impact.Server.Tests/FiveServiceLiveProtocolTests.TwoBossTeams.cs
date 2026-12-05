using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static partial class FiveServiceLiveProtocolTests
{
    private sealed record BossNativeFrame(long Observer, string Phase, long At, ushort Opcode, string Hex);
    private sealed record BossNativeActor(uint Actor, ushort Template, ushort WireLevel, uint Maximum, long Hp,
        ScenePoint Position, uint Flags, long BornAt, long? RemovedAt = null);
    private sealed record BossSkillChoice(PlayerSkillDefinition Skill, string Input, ushort? Controller = null)
    {
        public RemainingResourceInputPlan? ResourceInput { get; init; }
    }
    private sealed record BossHealth(uint Actor, long Hp, long Maximum, ScenePoint Position);
    private sealed record BossRecoveryFrame(long At, uint Source, uint Target, int Amount, ushort Flags, string Hex);
    private sealed record BossCastObservation(long Character, ushort Skill, string Input, ushort? Controller,
        bool Recovery, string Status, uint[] ActualTargets, BossHealth[] BeforeHealth, BossHealth[] AfterHealth,
        CasterNativeState BeforeResource, CasterNativeState AfterResource, PartyCastReceipt Receipt,
        BossRecoveryFrame[] RecoveryFrames, BossEidolonHealth[] PositiveRecipientHpFrames,
        long PositiveHp, bool SourceQualifiedRecovery);
    private sealed record BossNativeAction(uint Cast, ushort Skill, long At);
    private sealed record BossAreaCast(uint Cast, ushort Skill, long StartedAt, double[] HitMilliseconds,
        double EndMilliseconds, uint[] ResultTargets, uint[] HpLossTargets, string Boundary);
    private sealed record BossLocalFailure(long Character, ushort? Skill, string Phase, long At, string Error, string Boundary);
    private sealed record BossSceneInterference(BossNativeFrame Frame, uint Source, ushort Template,
        uint Target, ushort? Skill, string Kind);
    private sealed record BossOrdinaryResult(long At, uint Source, uint Target, int Amount, ushort Flags,
        ushort Animation, string Hex);
    private sealed record BossEngagement(long Character, uint Boss, long SentAt, string RequestHex,
        BossOrdinaryResult[] ActualResults, long ObservedBossHpLoss, string Boundary);
    private sealed record BossRosterMember(PersistentCombatRoster Roster, PersistentCombatRoster.Member Member);
    private sealed record BossTeamDefinition(string Team, string[] Professions, int ExpectedMemberCount);

    internal static async Task TwoBossTeams()
    {
        var resources = Resources();
        var skills = new ClientSkillCatalog(resources);
        (string Name, string Key)[] sixNames = [("剑盾", "shield"), ("小竖琴", "harp"), ("双手杖", "staff"),
            ("法书", "book"), ("魔枪", "lance"), ("圣剑", "holy")];
        var six = sixNames.Select(n => (Mask: skills.Classes.Single(c => c.Name == n.Name).ClassMask, n.Key, Name: "组测" + n.Name)).ToArray();
        await using var oldRoster = new PersistentCombatRoster(Directory.GetCurrentDirectory(), 1, readExistingOnly: true);
        await using var newRoster = new PersistentCombatRoster(Directory.GetCurrentDirectory(), 1, six,
            "six-profession-party-experts60", readExistingOnly: true);
        var members = oldRoster.LoadExisting().Select(member => new BossRosterMember(oldRoster, member))
            .Concat(newRoster.LoadExisting().Select(member => new BossRosterMember(newRoster, member))).ToArray();
        await RunBossTeams(resources, members,
            [new("A", ["剑盾", "法书", "小竖琴", "双手斧", "御神鞭"], 5),
             new("B", ["圣剑", "双手杖", "魔枪", "镰刀", "双刀"], 5)],
            "work/logs/20261018/two-boss-teams-");
    }

    private static async Task RunBossTeams(ClientResourceCatalog resources, IReadOnlyList<BossRosterMember> rosterMembers,
        IReadOnlyList<BossTeamDefinition> teamDefinitions, string evidencePrefix)
    {
        var skills = new ClientSkillCatalog(resources);
        var variables = new ClientSpellVariableCatalog(resources);
        var monsters = new ClientMonsterSkillCatalog(resources);
        var scenes = new ClientSceneCatalog(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256);
        var eidolonCatalog = new ClientEidolonCatalog(resources);
        var eidolonItems = new ClientItemCatalog(new(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256), resources);
        var ordinaryWeapons = new ClientMainWeaponCatalog(resources);
        var recoveryGraphs = new BossRecoveryGraphs(new CurrentSkillEffectCatalog(resources));
        var remainingMasks = GetRemainingProfessionSelections(resources).Select(value => value.Mask).ToHashSet();
        var assemblyPoint = ReadBossAssemblyPoint();
        var bossIds = (Environment.GetEnvironmentVariable("HXSY_BOSS_IDS") ?? "")
            .Split(',', StringSplitOptions.RemoveEmptyEntries).Select(uint.Parse).Distinct().ToArray();
        Require(bossIds.Length is >= 1 and <= 10, "HXSY_BOSS_IDS must name 1..10 actual canonical candidates from the BossPlanning report.");
        var definitions = bossIds.ToDictionary(id => id, scenes.GetBiologyDefinition);
        // Observe the whole current local Boss category, including unrelated
        // survivors from earlier runs. This is the same explicit candidate
        // classifier as BossPlanning, without its level/HP sampling limits.
        var observedBossTemplates = resources.GetAll("C_Biology.ini")
            .Where(row => row.ClientId is > 0 && row.Fields.Length == 71
                && row.Fields[10] == "5" && row.Fields[6] is "4" or "11")
            .Select(row => row.ClientId!.Value).Concat(bossIds).ToHashSet();
        var profiles = definitions.ToDictionary(pair => pair.Key, pair => monsters.Get(pair.Value));
        foreach (var id in bossIds)
            Require(definitions[id].TemplateMaxHp is > 0 && definitions[id].TemplateLevel is > 0
                && definitions[id].CandidateAiMovement?.Runtime is not null
                && profiles[id] is { Actions.Count: > 0, Attacker: not null, Gaps.Count: 0 }
                && profiles[id]!.Actions.Values.All(action => action.EffectGaps.Count == 0)
                && profiles[id]!.Phases.All(phase => phase.StageEffectId == 0 || phase.StageEffectQualified),
                "Boss has no complete current AI/skill/stage-effect plan: " + id);
        var siphonPlans = profiles.ToDictionary(pair => pair.Key, pair => DiscoverRequiredSiphons(pair.Value!));
        Require(siphonPlans.Values.All(plan => plan.Gaps.Length == 0),
            "Boss effect graph has an unresolved actual-hit siphon discovery path.");
        using var mapLog = new BossMapLogCapture(Environment.GetEnvironmentVariable("HXSY_BOSS_MAP_LOG"));
        Require(mapLog.Available,
            "Actual Boss mechanism and clock-stability acceptance requires the current deployed Map stdout before any encounter input.");
        var bossLogActors = new HashSet<uint>();
        var foreignBossLogActors = new ConcurrentDictionary<uint, byte>();
        var rounds = int.TryParse(Environment.GetEnvironmentVariable("HXSY_BOSS_ROUNDS"), out var configuredRounds) ? configuredRounds : 1;
        var seconds = int.TryParse(Environment.GetEnvironmentVariable("HXSY_BOSS_SECONDS"), out var configuredSeconds) ? configuredSeconds : 120;
        var castMs = int.TryParse(Environment.GetEnvironmentVariable("HXSY_BOSS_CAST_MS"), out var configuredCastMs) ? configuredCastMs : 1500;
        var restSeconds = int.TryParse(Environment.GetEnvironmentVariable("HXSY_BOSS_REST_SECONDS"), out var configuredRestSeconds) ? configuredRestSeconds : 180;
        Require(rounds is >= 1 and <= 3 && seconds is >= 15 and <= 300 && castMs is >= 500 and <= 5000
            && restSeconds is >= 30 and <= 300,
            "Boss rounds, encounter duration, native observation and between-encounter rest windows must remain bounded.");
        var all = rosterMembers.Select(binding => binding.Member).ToArray();
        Require(all.Length > 0 && all.Select(member => member.Character.Id).Distinct().Count() == all.Length
            && all.Select(member => member.Character.AccountId).Distinct().Count() == all.Length,
            "Boss roster bindings require distinct retained character and account identities.");
        var memberRosters = rosterMembers.ToDictionary(binding => binding.Member.Character.Id, binding => binding.Roster);
        Require(teamDefinitions.Count > 0 && teamDefinitions.Select(group => group.Team).Distinct(StringComparer.OrdinalIgnoreCase).Count() == teamDefinitions.Count
            && teamDefinitions.All(group => group.ExpectedMemberCount is >= 2 and <= 5
                && group.Professions.Length == group.ExpectedMemberCount
                && group.Professions.Distinct(StringComparer.Ordinal).Count() == group.ExpectedMemberCount),
            "Boss teams require explicit expected counts and unique profession labels.");
        var groups = teamDefinitions.ToArray();
        var selectedTeam = Environment.GetEnvironmentVariable("HXSY_BOSS_TEAM");
        if (!string.IsNullOrWhiteSpace(selectedTeam)) groups = groups.Where(g => g.Team.Equals(selectedTeam, StringComparison.OrdinalIgnoreCase)).ToArray();
        Require(groups.Length > 0, "HXSY_BOSS_TEAM must select a declared team: " + string.Join(',', teamDefinitions.Select(group => group.Team)));
        var evidence = Path.GetFullPath(Environment.GetEnvironmentVariable("HXSY_BOSS_EVIDENCE")
            ?? evidencePrefix + DateTimeOffset.UtcNow.ToString("HHmmss"));
        Directory.CreateDirectory(evidence);
        var encounters = new List<object>();
        await Write("sources.json", new { resources.GameSha256, resources.PackageIndexSha256, Rounds = rounds, Seconds = seconds,
            Teams = groups, RosterJournals = rosterMembers.Select(binding => binding.Roster.Path).Distinct().ToArray(),
            Assembly = new { Configured = assemblyPoint.HasValue, Position = assemblyPoint,
                Source = assemblyPoint.HasValue ? "HXSY_BOSS_ASSEMBLY_X/Y" : "current-native-leader-position" },
            CastWindowMilliseconds = castMs, InterEncounterRestSeconds = restSeconds, SiphonPlans = siphonPlans, MapLog = mapLog.Snapshot(),
            SceneIsolation = new { ObservedTemplateCount = observedBossTemplates.Count,
                Boundary = "Current canonical C_Biology raw interaction5/category4or11 is the existing local Boss candidate classifier, not an official category/formula confirmation. Every actually visible other living candidate rejects this single-Boss encounter before pull and during tactical checks; no NPC is deleted or made passive." },
            Definitions = definitions.Select(pair => new { Id = pair.Key,
                pair.Value.DisplayName, pair.Value.TemplateLevel, pair.Value.TemplateMaxHp, pair.Value.TemplateAiClientId,
                Phases = profiles[pair.Key]!.Phases, Actions = profiles[pair.Key]!.Actions.Values.Select(action => new {
                    action.Definition.SkillId, action.Definition.TargetMode, action.Definition.EffectIds,
                    action.Hits, action.Preparation, action.Cooldown, action.EffectGaps }), Gaps = profiles[pair.Key]!.Gaps }),
            Boundary = "Explicit local encounter strategy. One initial public GM heal sets each living team's native max-HP baseline before any encounter; GM then only establishes membership and canonical Boss births. No god, damage or in-battle HP/healing commands. Ordinary S36124 WireLevel is the existing scene wire field (normally1), not a native proof of the C_Biology TemplateLevel used by the canonical combat placement." });
        foreach (var group in groups)
        {
            var members = group.Professions.Select(name =>
            {
                var mask = skills.Classes.Single(c => c.Name == name).ClassMask;
                return all.Single(m => m.Character.ClassId == mask);
            }).ToArray();
            Require(members.Length == group.ExpectedMemberCount
                && members.Select(m => m.Character.AccountId).Distinct().Count() == group.ExpectedMemberCount,
                "Boss team requires its declared number of distinct real persistent accounts: " + group.ExpectedMemberCount);
            var roles = new List<Role>();
            var taps = new List<NativePacketObservation>();
            var wire = new ConcurrentQueue<BossNativeFrame>();
            var casts = new ConcurrentQueue<PartyCastReceipt>();
            var castObservations = new ConcurrentQueue<BossCastObservation>();
            var skippedInputs = new ConcurrentQueue<object>();
            var engagements = new ConcurrentQueue<BossEngagement>();
            var setupHealth = new List<object>();
            var formations = new ConcurrentQueue<object>();
            var localFailures = new ConcurrentQueue<BossLocalFailure>();
            var eidolonPlans = new Dictionary<long, BossEidolonPlan>();
            var eidolonBindings = new Dictionary<long, BossEidolonBinding>();
            var eidolonControls = new ConcurrentQueue<BossEidolonControl>();
            var ordinaryGeometry = new Dictionary<long, BossOrdinaryGeometry>();
            var pacing = new ConcurrentQueue<BossPacingStep>();
            var contributionPacing = new ConcurrentQueue<BossContributionStep>();
            var siphonWaits = new List<object>();
            var sceneInterference = new ConcurrentQueue<BossSceneInterference>();
            var sceneIsolationGate = new object();
            var sceneIsolationNextFrame = 0;
            long sceneIsolationSince = 0;
            var phase = "team-" + group.Team + "/admission";
            Exception? primary = null;
            try
            {
                await Healthy();
                foreach (var member in members)
                {
                    var roster = memberRosters[member.Character.Id];
                    var beforeOwner = roster.ReadOwner(member.Character);
                    Require(!beforeOwner.OwnerPresent, "Boss team cannot replace an existing live owner.");
                    var ordinaryInventory = new InventoryStore(roster.Target, eidolonItems.GetItem)
                        .Get(member.Character.AccountId, member.Character.Id);
                    eidolonPlans.Add(member.Character.Id, ReadBossEidolonPlan(member.Character, roster.Target,
                        resources, eidolonCatalog, eidolonItems));
                    var role = new Role(member.Character, member.Account, member.Password);
                    if (remainingMasks.Contains(checked((uint)member.Character.ClassId)))
                        role.bossSustain = new(resources, role, new CharacterProgressStore(roster.Target).GetOrCreate(member.Character).Level,
                            eidolonItems, ordinaryInventory, wire);
                    role.bossExpectedTemplates = observedBossTemplates;
                    role.onZoneOpened = native =>
                    {
                        role.ResetPartyView(); role.ResetBookStaffHarpNative(); role.eidolonNativeActors.Clear(); role.eidolonNativeSlots.Clear();
                        role.eidolonNativeChangedAt = 0; role.bossNativeActors.Clear();
                        role.bossSustain?.Start(native);
                        taps.Add(native.Observe(packet =>
                        {
                            role.ObservePartyRegistration(packet, resources); role.ObservePartyActor(packet);
                            role.ObserveWhipResource(packet); role.ObserveEidolonNative(packet); role.ObserveBossNative(packet);
                            role.ObserveBookStaffHarpNative(packet);
                            wire.Enqueue(new(role.Character.Id, Volatile.Read(ref phase), Stopwatch.GetTimestamp(), Id(packet), Convert.ToHexString(packet)));
                            if (Id(packet) == RequestFailurePackets.FailureMessage) native.AcknowledgeExpectedFailure(packet);
                            return false;
                        }, 1));
                    };
                    roles.Add(role);
                    bossLogActors.Add(checked((uint)role.Character.Id));
                    await role.Connect(initializeGm: false);
                    await Healthy();
                    var ownAdmission = wire.FirstOrDefault(frame => frame.Observer == member.Character.Id && frame.Opcode == 4038)
                        ?? throw new InvalidDataException("Actual ordinary geometry requires this generation's original own S4038.");
                    ordinaryGeometry.Add(member.Character.Id, ReadBossOrdinaryGeometry(role, ordinaryInventory,
                        ordinaryWeapons, beforeOwner.AssetVersion, ownAdmission));
                    Require(role.BossMap == 3 && role.BossOwnHp > 0, "Natural Boss battle requires the retained map3 location and a living native HP baseline.");
                    if (assemblyPoint is { } admissionPoint
                        && BossDistanceSquared(role.CaptureBossHealth().Position, admissionPoint) > 4)
                    {
                        var admissionBefore = role.CaptureBossHealth();
                        await role.ReturnToPartyBoss(admissionPoint);
                        formations.Enqueue(new { Phase = phase, Kind = "individual-native-isolation-before-other-admissions",
                            Character = role.Character.Id, Before = admissionBefore, After = role.CaptureBossHealth(),
                            At = Stopwatch.GetTimestamp(),
                            Boundary = "The retained owner reaches the configured isolated point with common native Move/own arrival before waiting for the other declared members. Existing controlled Bosses remain alive. This is no GM relocation, heal, revival or proof of a travelled route." });
                    }
                }
                // The pull/front role is a local team tactic based only on
                // the declared team's actual native maxima, rather than profession order.
                // Keep all other member ordering and acceptance gates intact.
                var frontCandidates = roles.Select(role => new { Role = role, Health = role.CaptureBossHealth() }).ToArray();
                var frontRole = frontCandidates.OrderByDescending(value => value.Health.Maximum)
                    .ThenBy(value => value.Role.Character.Id).First().Role;
                roles.Remove(frontRole); roles.Insert(0, frontRole);
                formations.Enqueue(new { Phase = phase, Kind = "actual-native-max-hp-front-selection",
                    Front = frontRole.Character.Id, Candidates = frontCandidates.Select(value => value.Health).ToArray(),
                    Order = roles.Select(role => role.Character.Id).ToArray(), At = Stopwatch.GetTimestamp(),
                    Boundary = "Local team strategy only: greatest currently observed native MaxHP takes the real pull/front. No class ID rule, stat modification, forced threat or fabricated HP. Actual damage/threat, victims and all final contribution/mechanism/death gates remain independent." });
                var teamId = roles[0].Character.Id;
                foreach (var role in roles) await role.Gm("gm team " + teamId);
                foreach (var role in roles)
                {
                    var before = role.CaptureBossHealth();
                    Require(before.Hp > 0 && before.Maximum > 0, "Boss preparation cannot invent revival or a maximum HP baseline.");
                    if (before.Hp < before.Maximum)
                        await role.PrepareNativeProbeHealth("gm heal", hp => hp == role.CaptureBossHealth().Maximum,
                            "boss-team-setup-before-any-encounter");
                    var after = role.CaptureBossHealth();
                    Require(after.Hp == after.Maximum, "One-time team preparation did not reach the actual native maximum HP.");
                    setupHealth.Add(new { role.Character.Id, SetupHealthBefore = before, SetupHealthAfter = after,
                        Command = before.Hp < before.Maximum ? "gm heal" : "already-full-no-command",
                        Boundary = "One initial setup before any encounter, no god. This is not profession healing; no GM recovery occurs after encounter start." });
                }
                // Gather actual owners before the first summon. A live pet
                // follows with sourced speed/collision; moving a remote owner
                // after birth can remove that original pet from native AOI.
                phase = "team-" + group.Team + "/pre-summon-gathering";
                var gatherPoint = assemblyPoint ?? roles[0].CaptureBossHealth().Position;
                var gatherBefore = roles.Select(role => new { role.Character.Id, Health = role.CaptureBossHealth() }).ToArray();
                await Task.WhenAll(roles.Select(role => role.ReturnToPartyBoss(gatherPoint)));
                var gatherAfter = roles.Select(role => new { role.Character.Id, Health = role.CaptureBossHealth() }).ToArray();
                Require(gatherAfter.All(value => value.Health.Hp > 0 && BossDistanceSquared(value.Health.Position, gatherPoint) <= 4),
                    "All declared actual owners did not reach the leader's observed point before initial pet birth.");
                formations.Enqueue(new { Phase = phase, Kind = "real-owner-gathering-before-first-summon", Position = gatherPoint,
                    PositionSource = assemblyPoint.HasValue ? "HXSY_BOSS_ASSEMBLY_X/Y" : "current-native-leader-position",
                    Before = gatherBefore, After = gatherAfter, At = Stopwatch.GetTimestamp(),
                    Boundary = "Only normal owner Move/arrival inputs. No pet teleport, GM movement, recall/replacement or invented pet re-entry. Boss formation/visibility is checked separately after birth." });
                foreach (var role in roles)
                {
                    var plan = eidolonPlans[role.Character.Id];
                    await Wait(() => role.eidolonNativeSlots.GetValueOrDefault(plan.Slot) == plan.Owned.PartnerClientId,
                        "Boss member's actual S62569 slot0 differs from the retained persistent formation.");
                    var summonRequestedAt = Stopwatch.GetTimestamp();
                    await role.ChangeEidolonNative(plan.Slot, true, eidolonCatalog.GetSummonCooldownTenths());
                    await Wait(() => role.eidolonNativeActors.Count == 1, "Boss member's native Eidolon summon has no exact owner actor.");
                    var roster = memberRosters[role.Character.Id];
                    eidolonBindings.Add(role.Character.Id, BindBossEidolon(role, plan, roster.ReadOwner(role.Character), wire.ToArray(), summonRequestedAt));
                    bossLogActors.Add(eidolonBindings[role.Character.Id].Native.Actor);
                    await SendBossEidolonControl(role, eidolonBindings[role.Character.Id], phase + "/eidolon-initial-defense",
                        2, null, wire, eidolonControls);
                }
                await StopBossTeamDamage(roles);
                await Save();
                for (var round = 1; round <= rounds; round++)
                foreach (var template in bossIds)
                {
                    await Healthy();
                    Require(roles.All(role => role.BossOwnHp > 0), "A naturally dead member needs a separate real revival before the next Boss; HP was not fabricated.");
                    phase = "team-" + group.Team + "/round" + round + "/boss" + template;
                    if (round > 1 || template != bossIds[0])
                    {
                        foreach (var role in roles)
                            await SendBossEidolonControl(role, eidolonBindings[role.Character.Id], phase + "/eidolon-controlled-defense",
                                2, null, wire, eidolonControls);
                        await StopBossTeamDamage(roles);
                        var recoveryBefore = roles.Select(role => role.CaptureBossHealth()).ToArray();
                        var recoveryStarted = Stopwatch.GetTimestamp();
                        var recoveryComplete = false;
                        try
                        {
                            await WaitBossPauseWithHealing(() => roles.All(role =>
                                    role.CaptureBossHealth() is { Hp: > 0, Maximum: > 0 } hp && hp.Hp * 100d / hp.Maximum >= 90),
                                $"Natural recovery between encounters did not restore the real living team within{restSeconds}s; no GM recovery was used.",
                                checked(restSeconds * 1000), remaining => HealDuringBossPause(roles, skills, variables, recoveryGraphs, wire, casts,
                                    castObservations, localFailures, phase + "/between-encounters-real-recovery", castMs, remaining));
                            recoveryComplete = true;
                        }
                        finally
                        {
                            formations.Enqueue(new { Phase = phase, Kind = "real-profession-recovery-between-encounters",
                                Before = recoveryBefore, After = roles.Select(role => role.CaptureBossHealth()).ToArray(),
                                StartedAt = recoveryStarted, EndedAt = Stopwatch.GetTimestamp(), Complete = recoveryComplete, MaximumRestSeconds = restSeconds,
                                Boundary = "Finite real registered friendly recovery/cooldowns between natural Boss deaths, including the original failed rest snapshot. No GM recovery/revival, new pet, stat modification or added combat budget; each next pull retains its original encounter limit and all90percent/alive gates." });
                        }
                    }
                    var leader = roles[0];
                    var existingBosses = leader.bossNativeActors.Values.Where(actor => actor.Template == template
                        && actor.Hp > 0 && actor.RemovedAt is null && (actor.Flags & BiologyDeathPackets.DeadActorFlag) == 0).ToArray();
                    Require(existingBosses.Length <= 1, "Multiple actual live Bosses match the requested template; no arbitrary target was chosen.");
                    lock (sceneIsolationGate)
                    {
                        sceneIsolationSince = Stopwatch.GetTimestamp();
                        sceneIsolationNextFrame = 0;
                    }
                    CheckNativeSceneIsolation(existingBosses.SingleOrDefault()?.Actor, phase + "/before-canonical-birth", record: true);
                    var encounterAt = Stopwatch.GetTimestamp();
                    var actorId = existingBosses.Length == 1 ? existingBosses[0].Actor : await leader.SpawnNaturalBoss(template);
                    bossLogActors.Add(actorId);
                    await Wait(() => leader.bossNativeActors.ContainsKey(actorId) && leader.PartyTargetAlive(actorId),
                        "The actual spawning leader lacks the real Boss HP/position birth.");
                    var birth = leader.bossNativeActors[actorId];
                    var hpBefore = roles.Select(role => new { role.Character.Id, Hp = role.BossOwnHp }).ToArray();
                    Require(roles.All(role => eidolonBindings.TryGetValue(role.Character.Id, out var binding)
                            && role.eidolonNativeActors.ContainsKey(binding.Native.Actor)),
                        "An exact bound Eidolon retired before this encounter; the original source2 lifecycle result is not a fabricated replacement.");
                    var initialEidolons = eidolonBindings.Values.Select(binding => binding.Native.Actor).ToHashSet();
                    // GM birth creates a fresh Roam actor with no threat. A
                    // native committed hit supplies normal damage-as-threat;
                    // visibility and spawning cannot qualify passive AI.
                    await StopBossTeamDamage(roles);
                    var mapCollision = scenes.GetMap(leader.BossMap)?.Collision
                        ?? throw new InvalidDataException("Current Boss tactical movement requires this map's actual collision data.");
                    await using var formation = new BossTacticalFormation(roles, wire, actorId, profiles[template]!, skills, variables,
                        recoveryGraphs, formations, point => LocalSceneRegistry.ValidPosition(point) && !mapCollision.IsBlocked(point), encounterAt,
                        () => CheckNativeSceneIsolation(actorId, phase + "/active-native-scene"), ordinaryGeometry);
                    var initialIndex = CandidateMonsterSkillSchedule.SelectPhase(profiles[template]!.Phases, 100f * birth.Hp / birth.Maximum);
                    Require(initialIndex >= 0, "Actual current Boss HP has no qualified phase.");
                    formation.SelectPhase(initialIndex, encounterAt);
                    await formation.Refresh(phase + "/initial-real-near-safe-formation", force: true);
                    await Wait(() => roles.All(role => role.bossNativeActors.ContainsKey(actorId) && role.PartyTargetAlive(actorId)),
                        "A member still lacks the exact Boss birth after actual movement into its native visibility range.");
                    CheckNativeSceneIsolation(actorId, phase + "/before-real-pull", record: true);
                    await WaitBossOrdinaryReady(leader, wire, actorId, Stopwatch.GetTimestamp(), seconds, phase + "/initial-pull");
                    var engageAt = Stopwatch.GetTimestamp();
                    formation.BeginCombat(engageAt, seconds);
                    var engageRequest = new PacketWriter(CombatRequests.OrdinaryAttackMessage).U32(actorId).Byte(0).Build();
                    BossEngagement engagement = null!;
                    var pullQualified = false;
                    for (var pullAttempt = 1; pullAttempt <= 3; pullAttempt++)
                    {
                        if (pullAttempt > 1)
                            await WaitBossOrdinaryReady(leader, wire, actorId, engageAt, seconds,
                                phase + "/initial-pull-after-completed-Miss-" + pullAttempt);
                        long pullSentAt = 0;
                        try
                        {
                            // Each new pull uses the same qualified source-only
                            // approach and the original whole-encounter clock.
                            await formation.SendOrdinaryInput(leader, phase + "/initial-gated-pull-" + pullAttempt, async () =>
                            {
                                Require(Stopwatch.GetElapsedTime(engageAt).TotalSeconds < seconds,
                                    "The original encounter budget expired before this actual pull input.");
                                pullSentAt = Stopwatch.GetTimestamp();
                                await leader.PartyWire.Send(engageRequest);
                            }, _ => Task.CompletedTask);
                            Require(pullSentAt != 0, "Initial ordinary pull was not actually sent.");
                            // Explicit refusal or an unknown/expired outcome
                            // throws here and is never eligible for a new input.
                            await WaitBossOrdinaryFirstOutcome(leader, wire, actorId, pullSentAt, 10000,
                                () => Stopwatch.GetElapsedTime(engageAt).TotalSeconds < seconds);
                        }
                        finally
                        {
                            try { await StopBossTeamDamage(roles); }
                            finally { formation.EndOrdinaryInput(leader); }
                        }
                        var pullFrames = wire.Where(frame => frame.Observer == leader.Character.Id && frame.At >= pullSentAt).ToArray();
                        engagement = new BossEngagement(leader.Character.Id, actorId, pullSentAt, Convert.ToHexString(engageRequest),
                            pullFrames.Where(frame => IsBossOrdinaryDamage(frame, checked((uint)leader.Character.Id), actorId))
                                .Select(ReadBossOrdinary).ToArray(),
                            pullFrames.Where(frame => frame.Opcode is ActorStatePackets.PropertyDeltaMessage or MeleeAttributeResultPackets.Message)
                                .Sum(frame => Math.Min(0, NativeProbeHpDelta([Convert.FromHexString(frame.Hex)], actorId))),
                            $"Actual pull input {pullAttempt}/3, stopped at its first outcome. Only a completed own-source final Miss permits a fresh input on its real cooldown. Original300s/HP and all prior outcomes retained; rejection/unknown never retries. HP transport has no source identity.");
                        engagements.Enqueue(engagement);
                        pullQualified = engagement.ActualResults.Length > 0 && engagement.ObservedBossHpLoss < 0;
                        if (pullQualified) break;
                        var finalMiss = pullFrames.Where(frame => frame.Opcode == OrdinaryMeleePackets.Message)
                            .Select(ReadBossOrdinary).Any(cut => cut.Source == leader.Character.Id && cut.Target == actorId
                                && cut.Animation == ushort.MaxValue && cut.Amount == 0 && (cut.Flags & 8) != 0);
                        Require(engagement.ActualResults.Length == 0 && finalMiss,
                            "The actual pull lacked exact-source damage/HP and was not a completed own final Miss; no second input is permitted.");
                    }
                    Require(pullQualified, "All three independent completed natural pull inputs missed; no damaging AI engagement was fabricated.");
                    await Save();
                    async Task PauseHealing(int remaining)
                    {
                        await formation.Refresh(phase + "/before-paused-recovery");
                        var combatRemaining = (int)Math.Floor(seconds * 1000d - Stopwatch.GetElapsedTime(engageAt).TotalMilliseconds);
                        Require(combatRemaining > 0, "Actual encounter budget exhausted before another friendly recovery; this battle remains incomplete.");
                        await HealDuringBossPause(roles, skills, variables, recoveryGraphs, wire, casts,
                            castObservations, localFailures, phase, castMs, Math.Min(remaining, combatRemaining),
                            allowSustainProfessionRecovery: false);
                        await formation.Refresh(phase + "/after-paused-recovery");
                    }
                    Task ContributionHealing(IReadOnlySet<long> protectedOwners, int remaining)
                    {
                        var combatRemaining = (int)Math.Floor(seconds * 1000d - Stopwatch.GetElapsedTime(engageAt).TotalMilliseconds);
                        Require(combatRemaining > 0, "Actual encounter budget exhausted during contribution recovery.");
                        // No formation refresh and no all-owner stop: the
                        // protected owners' current ordinary/pet inputs remain
                        // original. PartyCast may select only another healer's
                        // own friendly target, with its full native gate/CD.
                        return HealDuringBossPause(roles, skills, variables, recoveryGraphs, wire, casts,
                            castObservations, localFailures, phase, castMs, Math.Min(remaining, combatRemaining),
                            protectedContributionOwners: protectedOwners, allowSustainProfessionRecovery: false);
                    }
                    await WaitBossPauseWithHealing(() => wire.Any(frame => frame.Observer == leader.Character.Id && frame.At >= engageAt
                            && BossAction(frame, actorId)
                            && BinaryPrimitives.ReadUInt32LittleEndian(Convert.FromHexString(frame.Hex).AsSpan(24)) == leader.Character.Id),
                        "After an actual damaging pull, the Boss did not execute a native AI skill toward the puller's real actor; no AI/mechanism pass was fabricated.", 20000, PauseHealing);
                    var initialPhase = profiles[template]!.Phases.FirstOrDefault(value => value.BattleSkillId != 0
                        || value.TimedSkills.Count != 0 || value.StageEffectId != 0);
                    var initialTimed = initialPhase is { TimingSeconds: > 0 }
                        ? initialPhase.TimedSkills.Where(id => id != 0).Distinct().ToArray() : [];
                    if (initialTimed.Length > 0)
                        await WaitBossPauseWithHealing(() => initialTimed.All(skill => wire.Any(frame => frame.Observer == leader.Character.Id
                                && frame.At >= engageAt && BossAction(frame, actorId)
                                && BinaryPrimitives.ReadUInt16LittleEndian(Convert.FromHexString(frame.Hex).AsSpan(6)) == skill)),
                            "The naturally engaged initial phase did not execute its configured timed skills inside the bounded observation; no forced damage, healing or success was used.",
                            Math.Clamp(initialPhase!.TimingSeconds * 1000 + 5000, 15000, 30000), PauseHealing);
                    var remainingPhaseSeconds = (int)Math.Floor(seconds - Stopwatch.GetElapsedTime(engageAt).TotalSeconds);
                    Require(remainingPhaseSeconds > 0, "The actual pull/initial mechanism observation exhausted this encounter's total combat budget.");
                    await ObserveBossPhasesSerially(roles, wire, actorId, profiles[template]!, encounterAt,
                        remainingPhaseSeconds, phase, engagements, pacing, PauseHealing, formation);
                    await Save();
                    var siphonWait = await WaitBossSiphons(siphonPlans[template], profiles[template]!, roles, wire,
                        actorId, encounterAt, mapLog,
                        () => (int)Math.Floor(seconds * 1000d - Stopwatch.GetElapsedTime(engageAt).TotalMilliseconds),
                        PauseHealing);
                    siphonWaits.Add(new { Team = group.Team, Round = round, Template = template, Actor = actorId, Wait = siphonWait });
                    await Save();
                    Require(siphonWait.Observation.Complete,
                        "Required Boss siphon has no exact committed recovery plus same-encounter native victim damage/HP proof; this encounter remains incomplete.");
                    foreach (var role in roles)
                    {
                        var binding = eidolonBindings[role.Character.Id];
                        await SendBossEidolonControl(role, binding, phase + "/eidolon-natural-attack-enable", 3, null, wire, eidolonControls);
                        foreach (var command in binding.Plan.CommandActions.OrderBy(pair => pair.Key))
                            await SendBossEidolonControl(role, binding, phase + "/eidolon-natural-operation-enable",
                                command.Key, command.Value, wire, eidolonControls);
                    }
                    Require(!wire.Any(IsBossEidolonControlFailure), "An actual Eidolon setup command was rejected; natural contribution cannot be fabricated.");
                    await Save();
                    await EstablishBossContributionsConcurrently(roles, eidolonBindings.Values.ToArray(), wire, actorId,
                        encounterAt, engageAt, seconds, phase, engagements, contributionPacing, PauseHealing, ContributionHealing, formation,
                        group.ExpectedMemberCount);
                    await Save();
                    var rotations = roles.ToDictionary(role => role, role => SelectBossRotation(role, skills, variables));
                    Require(rotations.All(pair => pair.Value.Length != 0), "An actual team member has no native registered rotation.");
                    await Write($"rotation-{group.Team}-{round}-{template}.json", roles.Select(role => new {
                        role.Character.Id, role.Character.ClassId, Learned = role.partyLearned.OrderBy(pair => pair.Key),
                        Rotation = rotations[role].Select(skill => new { skill.SkillId, skill.Name, skill.Kind, skill.Targeting,
                            Selector = variables.GetByClientId(skill.SkillId)?.DefinitionSelectorRaw }),
                        Controls = skills.Definitions.Where(skill => role.partyLearned.GetValueOrDefault(skill.SkillId) > 0
                            && (IsBookReleaseController(skill, variables)
                                || IsBossLanceControl(skill, skills, variables)))
                            .Select(skill => new { skill.SkillId, Selector = variables.GetByClientId(skill.SkillId)?.DefinitionSelectorRaw }),
                        Boundary = "Actual native registrations and current source input shapes. Book controls send the actual S37227 tail; lance controls send only the exact current marker choice. Holy Field24=0 covers default release only."
                    }));
                    // Phase discovery, contribution establishment and the later
                    // concurrent rotation share one real encounter budget.
                    var stopAt = engageAt;
                    using var battleStop = new CancellationTokenSource();
                    // After all declared own/pet contributions, reserve one real
                    // registered player healer instead of spending its next
                    // recovery clock on an offensive rotation. Other owners
                    // continue independently; no HP or cooldown is overridden.
                    var recoveryOwner = roles.SelectMany(role => rotations[role]
                            .Where(skill => IsBossRecovery(skill) && recoveryGraphs.HasPositiveHealth(skill)
                                && skill.Targeting?.TargetMode is 3 or 4)
                            .Select(skill => (Role: role, Skill: skill)))
                        .OrderByDescending(value => value.Skill.Targeting!.TargetMode == 3)
                        .ThenByDescending(value => value.Skill.Targeting!.TargetMode == 3
                            ? value.Skill.Targeting.AreaShapeExtent : value.Skill.Targeting!.BaseMaximumRange)
                        .ThenBy(value => value.Role.Character.Id).FirstOrDefault().Role;
                    var recoveryProtectedOwners = roles.Where(role => role != recoveryOwner)
                        .Select(role => role.Character.Id).ToHashSet();
                    formations.Enqueue(new { Phase = phase + "/natural-rotation", Kind = "registered-positive-player-healer-reserved",
                        At = Stopwatch.GetTimestamp(), Character = recoveryOwner?.Character.Id,
                        Skills = recoveryOwner is null ? Array.Empty<ushort>() : rotations[recoveryOwner]
                            .Where(skill => IsBossRecovery(skill) && recoveryGraphs.HasPositiveHealth(skill)
                                && skill.Targeting?.TargetMode is 3 or 4).Select(skill => skill.SkillId).ToArray(),
                        Boundary = "One actual native registered friendly-positive-HP owner remains available on its real action/global/CD clocks after every declared member and original pet contributed in this encounter. Other owners keep attacking. This is a local team tactic, not a profession or formula rule." });
                    bool RotationStillCurrent() => !battleStop.IsCancellationRequested && roles.All(role => role.BossOwnHp > 0)
                        && Stopwatch.GetElapsedTime(stopAt).TotalSeconds < seconds
                        && leader.bossNativeActors.TryGetValue(actorId, out var activeBoss) && activeBoss.Hp > 0
                        && activeBoss.RemovedAt is null && (activeBoss.Flags & BiologyDeathPackets.DeadActorFlag) == 0;
                    var workers = roles.Select(async role =>
                    {
                        try
                        {
                            var castIndex = 0;
                            while (RotationStillCurrent())
                            {
                                if (role == recoveryOwner)
                                {
                                    var recoveryRemaining = (int)Math.Floor(seconds * 1000d - Stopwatch.GetElapsedTime(stopAt).TotalMilliseconds);
                                    if (recoveryRemaining <= 0) break;
                                    try
                                    {
                                        await HealDuringBossPause(roles, skills, variables, recoveryGraphs, wire, casts,
                                            castObservations, localFailures, phase + "/natural-rotation-priority", castMs,
                                            Math.Min(10000, recoveryRemaining), protectedContributionOwners: recoveryProtectedOwners,
                                            sourceInputStillCurrent: RotationStillCurrent);
                                        await Task.Delay(50, battleStop.Token);
                                    }
                                    catch (OperationCanceledException) when (battleStop.IsCancellationRequested) { break; }
                                    continue;
                                }
                                if (role.bossSustain is not null && role.BossCommonCastGate(skills, wire).Ready
                                    && await TryBossPotion([role], wire, phase + "/owner-natural-potion",
                                        Math.Max(1, (int)(seconds * 1000d - Stopwatch.GetElapsedTime(stopAt).TotalMilliseconds)),
                                        null, RotationStillCurrent, battleStop.Token)) continue;
                                var currentRotation = role.bossSustain is null ? rotations[role] : SelectBossRotation(role, skills, variables);
                                if (currentRotation.Length == 0) { await Task.Delay(50, battleStop.Token); continue; }
                                var regular = currentRotation[castIndex++ % currentRotation.Length];
                                var selfRecovery = role.bossSustain is not null
                                    ? BossRecoveryChoices(role, skills, variables, recoveryGraphs).Where(candidate =>
                                            SelectBossHealingRecipients(role, roles, candidate.Skill).Any(health => health.Hp * 100d / health.Maximum < 75)
                                            && role.BossNativeSkillReady(skills.GetByClientId(candidate.ResourceInput?.Parent ?? candidate.Skill.SkillId) ?? candidate.Skill))
                                        .OrderByDescending(candidate => candidate.Skill.Targeting?.TargetMode == 3).FirstOrDefault() : null;
                                var choice = selfRecovery ?? SelectBossDynamicInput(role, skills, variables,
                                        skill => !IsBossRecovery(skill) || !recoveryGraphs.HasPositiveHealth(skill)
                                            || SelectBossHealingRecipients(role, roles, skill).Length > 0)
                                    ?? role.DescribeRemainingBossChoice(regular, skills, variables, "actual-native-registration");
                                var skill = choice.Skill;
                                try
                                {
                                    var recovery = IsBossUsableRecovery(role, skill, recoveryGraphs);
                                    var recipients = recovery ? SelectBossHealingRecipients(role, roles, skill) : [];
                                    if (recovery && recipients.Length == 0)
                                    {
                                        skippedInputs.Enqueue(new { role.Character.Id, Skill = skill.SkillId, Phase = phase,
                                            choice.Input, Reason = "no-living-wounded-teammate-in-current-source-range", At = Stopwatch.GetTimestamp(),
                                            Boundary = "Not attempted and not accepted as healing; no GM HP preparation." });
                                        await Task.Delay(100, battleStop.Token);
                                        continue;
                                    }
                                    var selfUtility = skill.Targeting?.TargetMode == 1 || IsBossRecovery(skill) && !recovery;
                                    var targets = recovery ? recipients.Select(target => target.Actor).ToArray()
                                        : selfUtility ? new[] { checked((uint)role.Character.Id) } : new[] { actorId };
                                    BossHealth[] beforeHealth = [];
                                    CasterNativeState? beforeResource = null;
                                    var receipt = await role.CastBossNativeChoice(choice, targets, phase + "/natural-rotation/" + choice.Input,
                                        role.bossSustain is null ? castMs : sharedBossCastTiming.Value.Get(role, skill).SourceObservationMilliseconds,
                                        skills, variables, beforeSend: () =>
                                        {
                                            Require(RotationStillCurrent(),
                                                "The original Boss, all-member survival or encounter budget ended before this rotation input; no new request is sent.");
                                            Require(role.bossSustain is null || role.BossCommonCastGate(skills, wire).Ready,
                                                "The new-team owner has an unresolved preceding native action/global gate; no overlapping input was sent.");
                                            Require(role.bossSustain is null || seconds * 1000d - Stopwatch.GetElapsedTime(stopAt).TotalMilliseconds
                                                >= sharedBossCastTiming.Value.Get(role, skill).SourceObservationMilliseconds,
                                                "No full current-source action observation fits the remaining original encounter budget; no new input was sent.");
                                            beforeResource = role.CaptureCasterNative();
                                            RequireBossInputStillCurrent(role, choice, skills, variables, beforeResource);
                                            if (recovery)
                                            {
                                                beforeHealth = roles.Where(peer => targets.Contains(checked((uint)peer.Character.Id)))
                                                    .Select(peer => peer.CaptureBossHealth()).ToArray();
                                                Require(beforeHealth.Length == targets.Length && beforeHealth.All(health => health.Hp > 0)
                                                    && beforeHealth.Any(health => health.Hp < health.Maximum),
                                                    "Actual healing recipients died or became full during the cooldown fence; no stale recovery input was sent.");
                                                Require(SelectBossHealingRecipients(role, roles, skill).Select(health => health.Actor).Intersect(targets).Any(),
                                                    "Actual wounded teammate left the source healing range during cooldown.");
                                            }
                                        }, cancellation: battleStop.Token, preparePositivePosition: !recovery && !selfUtility);
                                    casts.Enqueue(receipt);
                                    var afterHealth = roles.Where(peer => targets.Contains(checked((uint)peer.Character.Id)))
                                        .Select(peer => peer.CaptureBossHealth()).ToArray();
                                    var positiveRecipientHp = ObserveBossRecipientRecovery(wire.ToArray(), targets,
                                        receipt.RequestSentTimestamp, receipt.ObservationEndTimestamp);
                                    var positiveHp = positiveRecipientHp.Sum(frame => frame.Delta);
                                    var recoveryFrames = ObserveBossRecipientRecoveryPresentations(wire.ToArray(), targets,
                                        receipt.RequestSentTimestamp, receipt.ObservationEndTimestamp);
                                    var sourceRecovery = recovery && positiveHp > 0 && (receipt.ResultFrames.Any(result =>
                                            result.Skill == skill.SkillId && targets.Contains(result.Target) && result.Value > 0
                                            && (result.Flags & SkillResultPackets.HealingPresentation) != 0)
                                        || receipt.EffectResults.Any(result => targets.Contains(result.Target)
                                            && result.Property == ActorStatePackets.CurrentHpProperty && result.RawValues.Any(value => value > 0)));
                                    var ownDamage = receipt.ResultFrames.Any(result => result.Target == actorId && result.Value > 0
                                        && (result.Flags & (SkillResultPackets.MissPresentation | SkillResultPackets.HealingPresentation)) == 0);
                                    var status = receipt.Rejected || receipt.Failures > 0 || receipt.Cancellations > 0 ? "rejected-or-cancelled"
                                        : recovery && sourceRecovery ? "source-qualified-recovery-and-positive-hp"
                                        : recovery && positiveHp > 0 && recoveryFrames.Length > 0 ? "positive-hp-and-source-less-recovery-window"
                                        : ownDamage && receipt.TargetHpDelta < 0 ? "own-damage-and-shared-boss-hp-loss"
                                        : receipt.BuffFrames.Count > 0 || receipt.EffectResults.Count > 0 ? "effects-observed-pending-semantic-acceptance"
                                        : receipt.Actions > 0 ? "action-only" : receipt.Accepted ? "accepted-only" : "no-acceptance-observed";
                                    castObservations.Enqueue(new(role.Character.Id, skill.SkillId, choice.Input, choice.Controller, recovery,
                                        status, targets, beforeHealth, afterHealth, beforeResource!, role.CaptureCasterNative(), receipt,
                                        recoveryFrames, positiveRecipientHp, positiveHp, sourceRecovery));
                                }
                                catch (OperationCanceledException) when (battleStop.IsCancellationRequested) { break; }
                                catch (Exception error) when (error is InvalidOperationException or InvalidDataException or TimeoutException)
                                {
                                    localFailures.Enqueue(new(role.Character.Id, skill.SkillId, phase, Stopwatch.GetTimestamp(), error.ToString(),
                                        "Actual refused or locally gated cast; no synthetic success or retry receipt."));
                                    if (!RotationStillCurrent()) break;
                                    await Task.Delay(100, battleStop.Token);
                                }
                            }
                        }
                        catch (OperationCanceledException) when (battleStop.IsCancellationRequested) { }
                        catch { battleStop.Cancel(); throw; }
                    }).ToArray();
                    try
                    {
                        while (RotationStillCurrent())
                        { formation.ThrowIfAvoidanceFaulted(); await Healthy(); await Task.Delay(250); }
                    }
                    finally { battleStop.Cancel(); await Task.WhenAll(workers); }
                    formation.ThrowIfAvoidanceFaulted();
                    if (leader.bossNativeActors[actorId].Hp == 0)
                        await Wait(() => (leader.bossNativeActors[actorId].Flags & BiologyDeathPackets.DeadActorFlag) != 0,
                            "Boss HP reached0 without the actual native death lifecycle.", 5000);
                    var after = leader.bossNativeActors[actorId];
                    var encounterFrames = wire.Where(frame => frame.At >= encounterAt).ToArray();
                    // Shared biology HP/Buffs use one observer. Monster player
                    // results/HP are victim-local and must use each own stream.
                    var leaderFrames = encounterFrames.Where(frame => frame.Observer == leader.Character.Id).ToArray();
                    var teamActors = roles.Select(role => checked((uint)role.Character.Id)).ToHashSet();
                    var bossResults = encounterFrames.Where(frame => frame.Opcode == SkillResultPackets.Message)
                        .Select(frame => (frame.Observer, Result: WhipReadDamage(Convert.FromHexString(frame.Hex))))
                        .Where(value => value.Result is { } result && value.Observer == result.Target
                            && result.Source == actorId && teamActors.Contains(result.Target) && result.Value > 0
                            && (result.Flags & (SkillResultPackets.MissPresentation | SkillResultPackets.HealingPresentation)) == 0)
                        .Select(value => value.Result!).ToArray();
                    var playerDamage = encounterFrames.Where(frame => teamActors.Contains(checked((uint)frame.Observer))
                            && frame.Opcode is ActorStatePackets.PropertyDeltaMessage
                            or MeleeAttributeResultPackets.Message)
                        .Where(frame => NativeProbeHpDelta([Convert.FromHexString(frame.Hex)], checked((uint)frame.Observer)) < 0)
                        .Select(frame => Convert.FromHexString(frame.Hex)).ToArray();
                    var actionSkills = ObserveBossActionFrames(encounterFrames, actorId, teamActors)
                        .Select(frame => BinaryPrimitives.ReadUInt16LittleEndian(Convert.FromHexString(frame.Hex).AsSpan(6))).Distinct().ToArray();
                    var stages = profiles[template]!.Phases.Where(value => value.StageEffectId != 0).Select(value => value.StageEffectId).Distinct().ToArray();
                    var observedStages = leaderFrames.Where(frame => frame.Opcode == BuffPackets.AddMessage)
                        .Select(frame => Convert.FromHexString(frame.Hex)).Where(packet => packet.Length >= 10
                            && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)) == actorId)
                        .Select(packet => BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(6))).Where(stages.Contains).Distinct().ToArray();
                    var activePhases = profiles[template]!.Phases.Where(value => value.BattleSkillId != 0
                        || value.TimedSkills.Count != 0 || value.StageEffectId != 0).ToArray();
                    var hasHpStages = activePhases.Select(value => value.HpThreshold).Distinct().Count() > 1;
                    var firstPhaseSkills = activePhases.Take(1).SelectMany(value => value.TimedSkills.Append(value.BattleSkillId)).ToHashSet();
                    var laterOnlySkills = activePhases.Skip(1).SelectMany(value => value.TimedSkills.Append(value.BattleSkillId))
                        .Where(id => id != 0 && !firstPhaseSkills.Contains(id)).Distinct().ToArray();
                    var phaseEvidence = activePhases.Select((value, index) =>
                    {
                        var prior = activePhases.Take(index).SelectMany(previous => previous.TimedSkills.Append(previous.BattleSkillId)).ToHashSet();
                        var uniqueActions = value.TimedSkills.Append(value.BattleSkillId).Where(id => id != 0 && !prior.Contains(id)).Distinct().ToArray();
                        return new { value.HpThreshold, value.StageEffectId, UniqueActions = uniqueActions,
                            Observed = value.StageEffectId != 0 && observedStages.Contains(value.StageEffectId)
                                || uniqueActions.Any(actionSkills.Contains) };
                    }).ToArray();
                    var phaseProof = !hasHpStages || phaseEvidence.All(value => value.Observed);
                    var timedSkills = profiles[template]!.Phases.Where(value => value.TimingSeconds > 0)
                        .SelectMany(value => value.TimedSkills).Where(id => id != 0).Distinct().ToArray();
                    var observedTimed = timedSkills.Where(actionSkills.Contains).ToArray();
                    var timedProof = timedSkills.All(actionSkills.Contains);
                    var areaSkills = profiles[template]!.Actions.Values.Where(action => action.Definition.TargetMode is 4 or 5
                        && action.Definition.AreaShapeExtent > 0).Select(action => checked((uint)action.Definition.SkillId)).ToArray();
                    var areaCasts = ObserveBossAreaCasts(encounterFrames, actorId, profiles[template]!, teamActors);
                    var observedAreas = areaCasts.Where(cast => cast.HpLossTargets.Length >= 2)
                        .Select(cast => cast.Skill).Distinct().ToArray();
                    var areaProof = areaSkills.All(skill => observedAreas.Contains(checked((ushort)skill)));
                    var eidolonResults = leaderFrames.Where(frame => frame.Opcode == SkillResultPackets.Message)
                        .Select(frame => WhipReadDamage(Convert.FromHexString(frame.Hex))).OfType<WhipWireResult>()
                        .Where(result => initialEidolons.Contains(result.Source) && result.Target == actorId && result.Value > 0
                            && (result.Flags & (SkillResultPackets.MissPresentation | SkillResultPackets.HealingPresentation)) == 0)
                        .ToArray();
                    var nativeDead = (after.Flags & BiologyDeathPackets.DeadActorFlag) != 0;
                    var mechanics = bossResults.Length != 0 && playerDamage.Length != 0 && actionSkills.Length != 0;
                    var siphonProof = ObserveBossSiphons(siphonPlans[template], profiles[template]!, roles, wire,
                        actorId, encounterAt, mapLog);
                    CheckNativeSceneIsolation(actorId, phase + "/before-encounter-acceptance", record: true);
                    var scopedMapFaults = mapLog.FaultLines(BossFaultScope());
                    var teamBattlePassed = after.Hp == 0 && nativeDead && mechanics && phaseProof && timedProof && areaProof
                        && siphonProof.Complete && scopedMapFaults.Length == 0;
                    var eidolonContributions = ObserveBossEidolons(eidolonBindings.Values.ToArray(), encounterFrames,
                        wire.ToArray(), actorId, teamActors,
                        roles.Where(role => role.bossSustain is not null).Select(role => role.Character.Id).ToHashSet());
                    var everyEidolonContributed = eidolonContributions.Length == roles.Count
                        && eidolonContributions.All(value => value.IndependentContributionQualified);
                    var memberContributions = roles.Select(role =>
                    {
                        var ownCasts = castObservations.Where(cast => cast.Character == role.Character.Id
                            && cast.Receipt.RequestSentTimestamp >= encounterAt).ToArray();
                        var ownWire = encounterFrames.Where(frame => frame.Observer == role.Character.Id).ToArray();
                        var damageResults = ownWire.Where(frame => frame.Opcode == SkillResultPackets.Message)
                            .Select(frame => WhipReadDamage(Convert.FromHexString(frame.Hex))).OfType<WhipWireResult>()
                            .Where(result => result.Source == role.Character.Id && result.Target == actorId && result.Value > 0
                                && (result.Flags & (SkillResultPackets.MissPresentation | SkillResultPackets.HealingPresentation)) == 0).ToArray();
                        var accepted = ownCasts.Count(cast => cast.Receipt.Accepted && !cast.Receipt.Rejected
                            && cast.Receipt.Failures == 0 && cast.Receipt.Cancellations == 0);
                        var ordinaryResults = ownWire.Where(frame => IsBossOrdinaryDamage(frame, checked((uint)role.Character.Id), actorId))
                            .Select(ReadBossOrdinary).ToArray();
                        var acceptedOrdinaryInputs = engagements.Count(value => value.Character == role.Character.Id
                            && value.Boss == actorId && value.SentAt >= encounterAt && value.ActualResults.Length > 0);
                        var sourceRecovery = ownCasts.Where(cast => cast.SourceQualifiedRecovery).ToArray();
                        var sourceDamageAndHp = (damageResults.Length > 0 || ordinaryResults.Length > 0) && ownWire.Any(frame =>
                            frame.Opcode is ActorStatePackets.PropertyDeltaMessage or MeleeAttributeResultPackets.Message
                                && NativeProbeHpDelta([Convert.FromHexString(frame.Hex)], actorId) < 0);
                        return new { role.Character.Id, role.Character.ClassId, Casts = ownCasts.Length,
                            Accepted = accepted + acceptedOrdinaryInputs, AcceptedSkillCasts = accepted,
                            AcceptedOrdinaryInputs = acceptedOrdinaryInputs, ActualOrdinaryDamageResults = ordinaryResults,
                            RejectedOrCancelled = ownCasts.Count(cast => cast.Receipt.Rejected || cast.Receipt.Failures > 0 || cast.Receipt.Cancellations > 0),
                            LocalFailures = localFailures.Count(failure => failure.Character == role.Character.Id && failure.At >= encounterAt),
                            ActualOwnDamageResults = damageResults,
                            ActualOwnDamage = damageResults.Sum(result => (long)result.Value) + ordinaryResults.Sum(result => (long)result.Amount),
                            BossHpLossObserved = sourceDamageAndHp,
                            SourceQualifiedRecoveryCasts = sourceRecovery.Length,
                            SharedWindowRecoveryCasts = ownCasts.Count(cast => cast.Recovery && cast.PositiveHp > 0 && !cast.SourceQualifiedRecovery),
                            SourceQualifiedRecoveryWindowHp = sourceRecovery.Sum(cast => cast.PositiveHp),
                            Statuses = ownCasts.GroupBy(cast => cast.Status).ToDictionary(values => values.Key, values => values.Count()),
                            EffectsObserved = ownCasts.SelectMany(cast => cast.Receipt.BuffFrames).Where(frame => frame.Opcode == BuffPackets.AddMessage)
                                .Select(frame => new { frame.Actor, frame.Effect, frame.SourceKey }).Distinct(),
                            SkillsAttempted = ownCasts.Select(cast => cast.Skill).Distinct(),
                            UnattemptedRotation = rotations[role].Select(skill => skill.SkillId).Except(ownCasts.Select(cast => cast.Skill)),
                            CombatContributionObserved = sourceDamageAndHp || sourceRecovery.Length > 0,
                            Boundary = "Own-source results plus actual shared HP observation. SourceQualifiedRecoveryWindowHp is the entire positive HP window of casts with some own-source recovery proof, and can include previous or other HOT; it is not an exactly attributed healing total. Source-less219 recovery windows and effect publication alone do not establish this profession's complete semantics or full acceptance." };
                    }).ToArray();
                    var everyMemberAccepted = memberContributions.All(member => member.Accepted > 0);
                    var everyMemberContributed = memberContributions.All(member => member.CombatContributionObserved);
                    var allMembersAliveAfterInputs = roles.All(role => role.BossOwnHp > 0);
                    var eidolonSetupFailures = wire.Where(IsBossEidolonControlFailure).ToArray();
                    var passed = teamBattlePassed && everyMemberAccepted && everyMemberContributed && everyEidolonContributed
                        && allMembersAliveAfterInputs && eidolonSetupFailures.Length == 0;
                    encounters.Add(new { Team = group.Team, Round = round, Template = template, Actor = actorId,
                        ReusedExistingActor = existingBosses.Length == 1, Before = birth, After = after, HpBefore = hpBefore,
                        NativeEngagement = engagement,
                        HpAfter = roles.Select(role => new { role.Character.Id, Hp = role.BossOwnHp }).ToArray(),
                        BossActionSkills = actionSkills, BossDamageResults = bossResults, PlayerHpLossFrames = playerDamage.Length,
                        ExpectedStageEffects = stages, ObservedStageEffects = observedStages,
                        HasActualHpStages = hasHpStages, LaterPhaseOnlySkills = laterOnlySkills, ActualPhaseEvidence = phaseEvidence,
                        ExpectedTimedSkills = timedSkills, ObservedTimedSkills = observedTimed,
                        TimedMechanicsApplicable = timedSkills.Length > 0,
                        TimedMechanicsStatus = timedSkills.Length == 0 ? "not-applicable-no-sourced-timed-skills"
                            : timedProof ? "all-sourced-timed-skills-observed" : "missing-sourced-timed-skill-evidence",
                        ExpectedAreaSkills = areaSkills, ObservedMultiTargetAreaSkills = observedAreas, ActualAreaCasts = areaCasts,
                        SiphonMechanicsApplicable = siphonPlans[template].Applicable, SiphonMechanics = siphonProof,
                        ScopedMapFaults = scopedMapFaults, MapLogCaptureAvailable = mapLog.Available,
                        EidolonDamageSources = eidolonResults.Select(result => result.Source).Distinct(), EidolonDamageResults = eidolonResults,
                        TimedOut = after.Hp > 0 && Stopwatch.GetElapsedTime(stopAt).TotalSeconds >= seconds,
                        NativeDeathObserved = nativeDead, ActualMechanicsObserved = mechanics,
                        StageMechanicsObserved = hasHpStages ? (bool?)phaseProof : null,
                        TeamBattlePassed = teamBattlePassed, EveryMemberHadAcceptedCombatInput = everyMemberAccepted,
                        EveryMemberHadObservedCombatContribution = everyMemberContributed, MemberContributions = memberContributions,
                        EveryEidolonHadActualActionAndDamageWithHp = eidolonContributions.Length == roles.Count
                            && eidolonContributions.All(value => value.ActualActionAndDamageWithHpObserved),
                        EveryEidolonHadIndependentExactContribution = everyEidolonContributed,
                        EidolonSetupFailures = eidolonSetupFailures,
                        EidolonContributions = eidolonContributions, FullEidolonSkillAcceptance = false,
                        FullProfessionAcceptance = false, AllMembersAliveAfterEncounterInputs = allMembersAliveAfterInputs,
                        Passed = passed, Retained = true,
                        Boundary = "Team battle, each member's contribution and full profession acceptance are separate. GM team establishes server-owned membership only. AoE results have no castId: same-action Hit/End timing plus per-target HP loss is an explicit correlation boundary." });
                    await Save();
                    Require(passed, "Natural Boss encounter did not establish actual AI damage, HP0/death, required mechanisms, every member's accepted combat contribution, every exact bound Eidolon's independent sourced damage or qualified pure-healer recovery with HP, and all members alive after original inputs drained. Exact evidence retained; no timeout or missing member/pet was accepted.");
                    await StopBossTeamDamage(roles);
                }
            }
            catch (Exception error) when (error is not OutOfMemoryException)
            { primary = error; await Write("failure-team-" + group.Team + ".json", new { Phase = phase, Error = error.ToString(), Retained = true }); throw; }
            finally
            {
                foreach (var role in roles)
                {
                    var roster = memberRosters[role.Character.Id];
                    try { await role.Close(); await WaitReleased(roster.Target, role.Character); }
                    catch (Exception error) when (error is not OutOfMemoryException)
                    { localFailures.Enqueue(new(role.Character.Id, null, "normal-release", Stopwatch.GetTimestamp(), error.ToString(), "Actual release failure retained.")); if (primary is null) primary = error; }
                    if (role.bossSustain is not null)
                    {
                        try
                        {
                            role.bossSustain.ReadFinalInventory(new InventoryStore(roster.Target, eidolonItems.GetItem)
                                .Get(role.Character.AccountId, role.Character.Id), HasConfirmedArchiveRelease(roster.Target, role.Character));
                            Require(role.bossSustain.DurablePotionQuantitiesMatched == true,
                                "Actual Confirmed potion quantities differ from this owner's observed native inventory; retain the original evidence.");
                        }
                        catch (Exception error) when (error is not OutOfMemoryException)
                        { localFailures.Enqueue(new(role.Character.Id, null, "retained-potion-inventory-read", Stopwatch.GetTimestamp(), error.ToString(), "Exact read failure retained; other original owners still close normally.")); primary ??= error; }
                        finally { role.bossSustain.Dispose(); }
                    }
                }
                foreach (var tap in taps) tap.Dispose();
                await Save();
                await Write("release-team-" + group.Team + ".json", new { Members = members.Select(member => new { member.Character.Id,
                    Owner = memberRosters[member.Character.Id].ReadOwner(member.Character) }),
                    group.ExpectedMemberCount,
                    Retained = true, Failure = primary?.ToString() });
            }
            if (primary is not null) throw primary;
            void CheckNativeSceneIsolation(uint? admittedActor, string checkPhase, bool record = false)
            {
                lock (sceneIsolationGate)
                {
                var otherBosses = roles.SelectMany(role => role.bossNativeActors.Values
                    .Where(actor => actor.Actor != admittedActor && actor.Hp > 0 && actor.RemovedAt is null
                        && (actor.Flags & BiologyDeathPackets.DeadActorFlag) == 0)
                    .Select(actor => new { Observer = role.Character.Id, Native = actor })).ToArray();
                // Retain source-labelled interference even after its original
                // native actor left AOI. Anonymous HP never invents a source.
                var knownBosses = roles.SelectMany(role => role.bossNativeActors.Values)
                    .Where(actor => actor.Actor != admittedActor).DistinctBy(actor => actor.Actor)
                    .ToDictionary(actor => actor.Actor, actor => actor.Template);
                var recipients = roles.Select(role => checked((uint)role.Character.Id))
                    .Concat(eidolonBindings.Values.Select(binding => binding.Native.Actor)).ToHashSet();
                var frames = wire.ToArray();
                for (; sceneIsolationNextFrame < frames.Length; sceneIsolationNextFrame++)
                {
                    var frame = frames[sceneIsolationNextFrame];
                    if (frame.At < sceneIsolationSince || ReadBossIsolationCombat(frame) is not { } combat
                        || !recipients.Contains(combat.Target) || !knownBosses.TryGetValue(combat.Source, out var sourceTemplate)) continue;
                    sceneInterference.Enqueue(new(frame, combat.Source, sourceTemplate, combat.Target, combat.Skill, combat.Kind));
                    foreignBossLogActors.TryAdd(combat.Source, 0);
                }
                if (record || otherBosses.Length > 0)
                    formations.Enqueue(new { Phase = checkPhase, Kind = "actual-native-single-boss-isolation-check",
                        At = Stopwatch.GetTimestamp(), AdmittedActor = admittedActor, OtherLivingBossViews = otherBosses,
                        Boundary = "Only actual current native spawn/HP/flags/remove views under the current canonical candidate classifier. An alive unrelated Boss fails this encounter; observation does not clean up, despawn, freeze or certify the unseen world." });
                Require(otherBosses.Length == 0,
                    "Another actual visible living Boss contaminates the encounter; preserve it and use a separate scene location: "
                    + JsonSerializer.Serialize(otherBosses));
                Require(sceneInterference.IsEmpty,
                    "A source-labelled combat event from another previously observed canonical Boss contaminates this encounter: "
                    + JsonSerializer.Serialize(sceneInterference.ToArray()));
                }
            }
            async Task Save()
            {
                mapLog.Refresh();
                var mapSnapshot = mapLog.Snapshot();
                await mapLog.Save(Path.Combine(evidence, "map-append-team-" + group.Team + ".raw.log"));
                var snapshot = wire.ToArray();
                await Write("team-" + group.Team + ".json", new { Team = group.Team, Professions = group.Professions,
                group.ExpectedMemberCount,
                Members = members.Select(m => new { m.Character.Id, m.Character.AccountId, m.Character.ClassId }),
                Frames = snapshot, Casts = casts.ToArray(), CastObservations = castObservations.ToArray(),
                SetupHealth = setupHealth, Formations = formations.ToArray(), Engagements = engagements.ToArray(), SkippedInputs = skippedInputs.ToArray(), LocalFailures = localFailures.ToArray(), Encounters = encounters,
                EidolonPlans = eidolonPlans.Values.ToArray(), EidolonBindings = eidolonBindings.Values.ToArray(),
                EidolonControls = eidolonControls.ToArray(), EidolonControlFailures = snapshot.Where(IsBossEidolonControlFailure).ToArray(),
                OrdinaryGeometry = ordinaryGeometry.Values.ToArray(),
                NaturalSupport = roles.Where(role => role.bossSustain is not null).Select(role => role.bossSustain!.Snapshot()).ToArray(),
                EidolonNativeCaptureSummary = ObserveBossEidolons(eidolonBindings.Values.ToArray(), snapshot, snapshot, 0,
                    roles.Select(role => checked((uint)role.Character.Id)).ToHashSet()), Pacing = pacing.ToArray(),
                ContributionPacing = contributionPacing.ToArray(),
                SceneInterference = sceneInterference.ToArray(),
                SiphonWaits = siphonWaits, MapLog = mapSnapshot,
                MapCaptureScope = "Batch-cumulative from before first admission; a later team's separate raw file includes earlier teams and uses cumulative known owner/pet/Boss fault scope. It is not an independent per-team byte interval.",
                ScopedMapFaults = mapLog.FaultLines(BossFaultScope()),
                OrdinaryReadiness = roles.SelectMany(role => role.bossOrdinaryReadiness).ToArray(),
                Boundary = "Rejected, missed, action-only and damaged casts retain their original receipts. The cumulative pet summary is capture coverage with Boss0, never a single-Boss pass; each encounter has its own per-pet proof. Boss victory is independently checked from native HP/death and AI mechanics." });
            }
        }
        // All original owners have already completed their normal release.
        // A late final-team clock fault must not leave a successful batch file.
        try { await Healthy(); }
        finally
        {
            await mapLog.Save(Path.Combine(evidence, "map-append-batch-final.raw.log"));
            await Write("batch-final-map-health.json", new { MapLog = mapLog.Snapshot(),
                ScopedMapFaults = mapLog.FaultLines(BossFaultScope()),
                Boundary = "Fixed captured interval after all teams' normal release; any scoped clock fault blocks complete.json, including faults after the last Boss death." });
        }
        await Write("complete.json", new { EncounterBatchPassed = true, FullProfessionAcceptance = false, FullEidolonSkillAcceptance = false,
            Teams = groups.Select(group => group.Team), TeamDefinitions = groups, Bosses = bossIds, Rounds = rounds,
            Retained = true, Encounters = encounters, MapLog = mapLog.Snapshot(),
            Boundary = "Actual Boss battle and member contribution only. Native invitation/acceptance UI, graphical presentation, full charge inputs and complete profession/guardian effects remain separate." });
        Task Write(string name, object value) => File.WriteAllTextAsync(Path.Combine(evidence, name),
            JsonSerializer.Serialize(value, new JsonSerializerOptions { WriteIndented = true }));
        static async Task Wait(Func<bool> ready, string error, int milliseconds = 15000)
        { var start = Stopwatch.GetTimestamp(); while (!ready()) { if (Stopwatch.GetElapsedTime(start).TotalMilliseconds > milliseconds) throw new TimeoutException(error); await Task.Delay(25); } }
        async Task Healthy()
        {
            mapLog.Refresh();
            Require(mapLog.FaultLines(BossFaultScope()).Length == 0,
                "An exact team owner, bound Eidolon or Boss has a scoped Map clock, observer or native-identity fault; stop dependent battle work and preserve both captured log intervals.");
            using var response = await http.GetAsync("/health");
            using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Require(response.IsSuccessStatusCode && body.RootElement.GetProperty("status").GetString() == "ready",
                "Shared fleet ceased to be Ready; stop dependent native battle work and retain the original evidence.");
        }
        IReadOnlySet<uint> BossFaultScope() => bossLogActors.Concat(foreignBossLogActors.Keys).ToHashSet();
        static bool BossAction(BossNativeFrame frame, uint actor)
        {
            if (frame.Opcode != MonsterSkillEventPackets.ActionMessage) return false;
            var packet = Convert.FromHexString(frame.Hex);
            return packet.Length >= 28 && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(8)) == actor;
        }
    }

    private static PlayerSkillDefinition[] SelectBossRotation(Role role, ClientSkillCatalog skills,
        ClientSpellVariableCatalog variables) => role.partyLearned.Where(pair => pair.Value > 0)
            .Select(pair => skills.GetByClientId(pair.Key)).OfType<PlayerSkillDefinition>()
            .Where(skill => skill.ClassMask == role.Character.ClassId && skill.Kind is 2 or 18
                && skill.Targeting?.TargetMode is 0 or 1 or 3 or 4 && !IsBookReleaseController(skill, variables)
                && !IsBossLanceControl(skill, skills, variables) && role.BossDirectInputSupported(skill, skills, variables))
            .OrderBy(skill => skill.SkillId).ToArray();

    private static bool IsBossLanceControl(PlayerSkillDefinition skill, ClientSkillCatalog skills,
        ClientSpellVariableCatalog variables)
        => skill.ClassMask == skills.Classes.Single(current => current.Name == "魔枪").ClassMask
            && variables.GetByClientId(skill.SkillId)?.DefinitionSelectorRaw is 27 or 28;

    private static bool IsBossRecovery(PlayerSkillDefinition skill) => skill.Source?.RawFields is { Count: > 54 } raw
        && raw[54] == "7" && skill.Targeting?.TargetMode is 3 or 4;

    private static BossHealth[] SelectBossHealingRecipients(Role caster, IReadOnlyList<Role> roles, PlayerSkillDefinition skill)
    {
        var targeting = skill.Targeting ?? throw new InvalidDataException("Healing input has no current targeting source.");
        var center = caster.CaptureBossHealth().Position;
        var radius = targeting.TargetMode == 3 ? targeting.AreaShapeExtent : targeting.BaseMaximumRange;
        var wounded = roles.Select(role => role.CaptureBossHealth()).Where(health => health.Hp > 0 && health.Maximum > health.Hp
            && (targeting.TargetMode != 1 || health.Actor == caster.Character.Id)
            && float.IsFinite(health.Position.X) && float.IsFinite(health.Position.Y)
            && (health.Actor == caster.Character.Id || radius > 0 && BossDistanceSquared(center, health.Position) <= radius * radius))
            .OrderBy(health => (double)health.Hp / health.Maximum).ToArray();
        return targeting.TargetMode is 1 or 4 ? wounded.Take(1).ToArray() : wounded;
    }

    private static float BossDistanceSquared(ScenePoint left, ScenePoint right)
        => (left.X - right.X) * (left.X - right.X) + (left.Y - right.Y) * (left.Y - right.Y);

    private static BossSkillChoice? SelectBossDynamicInput(Role role, ClientSkillCatalog skills,
        ClientSpellVariableCatalog variables, Func<PlayerSkillDefinition, bool> usable)
    {
        if (role.CurrentBookTail(skills, variables, out _) is { } tail && usable(tail)
            && tail.Targeting?.TargetMode is 0 or 1 or 3 or 4)
            return new(tail, "actual-S37227-tail");
        var state = role.CaptureCasterNative();
        foreach (var controller in role.partyLearned.Where(pair => pair.Value > 0)
            .Select(pair => pair.Key).Where(id => skills.GetByClientId(id) is { } source
                && IsBossLanceControl(source, skills, variables)
                && variables.GetByClientId(id)?.DefinitionSelectorRaw == 28))
        foreach (var choice in variables.Lance.ReleaseChoices(controller))
        {
            var candidate = variables.Lance.Get(choice);
            if (!BossLanceMarkersMatch(state, candidate)) continue;
            var skill = skills.GetByClientId(choice) ?? throw new InvalidDataException("Actual lance choice has no current source: " + choice);
            if (skill.Targeting?.TargetMode is 0 or 1 or 3 or 4 && usable(skill)) return new(skill, "actual-lance-marker-choice", controller);
        }
        return role.SelectRemainingBossChoice(skills, variables, usable);
    }

    private static bool BossLanceMarkersMatch(CasterNativeState state, CandidateLanceCastDefinition candidate)
    {
        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        return state.Buffs.Where(buff => buff.Effect == candidate.Markers.FirstEffect && buff.ExpiresUtcMs > now)
                .Sum(buff => buff.Stacks) == candidate.FirstRequired
            && state.Buffs.Where(buff => buff.Effect == candidate.Markers.SecondEffect && buff.ExpiresUtcMs > now)
                .Sum(buff => buff.Stacks) == candidate.SecondRequired;
    }

    private static void RequireBossInputStillCurrent(Role role, BossSkillChoice choice, ClientSkillCatalog skills,
        ClientSpellVariableCatalog variables, CasterNativeState state)
    {
        if (choice.ResourceInput is not null) role.RequireRemainingBossChoice(choice, skills, variables);
        else if (choice.Input == "actual-S37227-tail")
            Require(role.CurrentBookTail(skills, variables, out _)?.SkillId == choice.Skill.SkillId,
                "Actual S37227 tail changed during cooldown; stale hidden input was not sent.");
        else if (choice.Controller is { } controller)
            Require(role.partyLearned.GetValueOrDefault(controller) > 0
                && variables.Lance.ReleaseChoices(controller).Contains(choice.Skill.SkillId)
                && BossLanceMarkersMatch(state, variables.Lance.Get(choice.Skill.SkillId)),
                "Actual lance controller/marker choice changed during cooldown; no fabricated release was sent.");
        else Require(role.partyLearned.GetValueOrDefault(choice.Skill.SkillId) > 0,
            "Actual skill registration disappeared during cooldown; no unregistered skill was sent.");
    }

    private static BossRecoveryFrame ReadBossRecovery(BossNativeFrame frame)
    {
        var packet = Convert.FromHexString(frame.Hex);
        Require(packet.Length == 20, "Actual S219 recovery has an unexpected payload.");
        return new(frame.At, BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)),
            BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(6)), BinaryPrimitives.ReadInt32LittleEndian(packet.AsSpan(10)),
            BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(14)), frame.Hex);
    }

    private static BossOrdinaryResult ReadBossOrdinary(BossNativeFrame frame)
    {
        var packet = Convert.FromHexString(frame.Hex);
        Require(packet.Length == 20, "Actual S219 ordinary result has an unexpected payload.");
        return new(frame.At, BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)),
            BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(6)), BinaryPrimitives.ReadInt32LittleEndian(packet.AsSpan(10)),
            BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(14)), BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(16)), frame.Hex);
    }

    private static bool IsBossOrdinaryDamage(BossNativeFrame frame, uint source, uint target)
    {
        if (frame.Opcode != OrdinaryMeleePackets.Message) return false;
        var result = ReadBossOrdinary(frame);
        return result.Source == source && result.Target == target && result.Amount > 0
            && result.Animation == ushort.MaxValue
            && (result.Flags & (8 | HealingPackets.RecoveryFlag)) == 0;
    }

    private static BossAreaCast[] ObserveBossAreaCasts(BossNativeFrame[] frames, uint boss,
        SceneMonsterSkillProfile profile, IReadOnlySet<uint> players)
    {
        var actions = ObserveBossActionFrames(frames, boss, players)
            .Select(frame => (frame.At, Packet: Convert.FromHexString(frame.Hex)))
            .Where(frame => frame.Packet.Length >= 12 && BinaryPrimitives.ReadUInt32LittleEndian(frame.Packet.AsSpan(8)) == boss)
            .Select(frame => new BossNativeAction(BinaryPrimitives.ReadUInt32LittleEndian(frame.Packet.AsSpan(2)),
                BinaryPrimitives.ReadUInt16LittleEndian(frame.Packet.AsSpan(6)), frame.At))
            .DistinctBy(action => action.Cast).OrderBy(action => action.At).ToArray();
        var results = frames.Where(frame => frame.Opcode == SkillResultPackets.Message)
            .DistinctBy(frame => (frame.Observer, frame.At, frame.Hex))
            .Select(frame => (frame.Observer, frame.At, Result: WhipReadDamage(Convert.FromHexString(frame.Hex))))
            .Where(frame => frame.Result is { } result && result.Source == boss && players.Contains(result.Target)
                && frame.Observer == result.Target
                && result.Value > 0 && (result.Flags & (SkillResultPackets.MissPresentation | SkillResultPackets.HealingPresentation)) == 0).ToArray();
        var output = new List<BossAreaCast>();
        foreach (var action in actions.Where(action => profile.Actions.TryGetValue(action.Skill, out var definition)
            && definition.Definition.TargetMode is 4 or 5 && definition.Definition.AreaShapeExtent > 0))
        {
            var definition = profile.Actions[action.Skill];
            var previous = actions.LastOrDefault(candidate => candidate.Skill == action.Skill && candidate.At < action.At);
            var next = actions.FirstOrDefault(candidate => candidate.Skill == action.Skill && candidate.At > action.At);
            bool InHitWindow(long at)
            {
                if (next is not null && at >= next.At) return false;
                var elapsed = Stopwatch.GetElapsedTime(action.At, at).TotalMilliseconds;
                // A victim's committed HP can be published just before its
                // native action (B002: -1.0883ms). Keep the same sourced500ms
                // tolerance on both sides; never borrow a preceding cast tail.
                if (elapsed < -500 || previous is not null
                    && Stopwatch.GetElapsedTime(previous.At, at).TotalMilliseconds <= definition.End.TotalMilliseconds + 500)
                    return false;
                // Result packets carry no cast ID. A fixed local 500ms wire
                // tolerance associates only sourced hit offsets, not all damage
                // during a skill's cooldown or an entire encounter.
                return elapsed <= definition.End.TotalMilliseconds + 500
                    && definition.Hits.Any(hit => Math.Abs(elapsed - hit.TotalMilliseconds) <= 500);
            }
            var hits = results.Where(result => result.Result!.Skill == action.Skill && InHitWindow(result.At)).ToArray();
            var targets = hits.Select(hit => hit.Result!.Target).Distinct().ToArray();
            var hpTargets = targets.Where(target => hits.Where(hit => hit.Result!.Target == target).Any(hit =>
                frames.Any(frame => frame.Observer == target
                    && frame.Opcode is ActorStatePackets.PropertyDeltaMessage or MeleeAttributeResultPackets.Message
                    && Math.Abs(Stopwatch.GetElapsedTime(hit.At, frame.At).TotalMilliseconds) <= 500
                    && InHitWindow(frame.At) && NativeProbeHpDelta([Convert.FromHexString(frame.Hex)], target) < 0))).ToArray();
            output.Add(new(action.Cast, action.Skill, action.At, definition.Hits.Select(hit => hit.TotalMilliseconds).ToArray(),
                definition.End.TotalMilliseconds, targets, hpTargets,
                "Each actual victim stream can supply S47988; the exact Boss/cast is retained once. Each victim contributes only its own S8941 and own negative HP stream, exact Boss/source/skill and sourced hit offsets +/-500ms, including bounded HP-before-action publication. The previous same-skill full End+500ms and next same-skill action bound association. Own negative HP within500ms of the source-labelled positive result proves a real victim; coalesced HP is not claimed equal to displayed damage. Current monster results are victim-local; another observer is never a substitute. S8941 has no castId, so correlation is a local timing policy."));
        }
        return output.ToArray();
    }

    private sealed partial class Role
    {
        internal readonly ConcurrentDictionary<uint, BossNativeActor> bossNativeActors = new();
        internal IReadOnlySet<uint> bossExpectedTemplates = new HashSet<uint>();
        internal long BossOwnHp => Volatile.Read(ref nativeProbeOwnHp);
        internal BossHealth CaptureBossHealth() => new(checked((uint)Character.Id), BossOwnHp,
            Volatile.Read(ref nativeProbeMaxHp), new ScenePoint(x, y));
        internal ushort BossMap => map;
        internal void ObserveBossNative(byte[] packet)
        {
            var id = Id(packet);
            if (id == SceneEntityPackets.SpawnMessage && packet.Length >= 17)
            {
                var reader = new PacketReader(packet); reader.U16(); var actor = reader.U32(); var template = reader.U16(); reader.Byte();
                if (!bossExpectedTemplates.Contains(template)) return;
                var point = new ScenePoint(BitConverter.UInt32BitsToSingle(reader.U32()), BitConverter.UInt32BitsToSingle(reader.U32()));
                reader.Raw(12); reader.Byte(); var flags = reader.U32(); reader.String(); var level = reader.U16();
                reader.Raw(12); reader.Raw(8); reader.Raw(12); reader.U16(); var mask = reader.Raw(3);
                Require((mask[0] & 3) == 3, "Boss birth omitted actual current/max HP.");
                var hp = reader.U32(); var maximum = reader.U32();
                bossNativeActors[actor] = new(actor, template, level, maximum, hp, point, flags, Stopwatch.GetTimestamp()); return;
            }
            if (packet.Length < 6) return;
            var target = BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2));
            if (id == ActorStatePackets.ControlFlagsMessage && packet.Length == 11 && bossNativeActors.TryGetValue(target, out var state))
                bossNativeActors[target] = state with { Flags = BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(6)) };
            else if (id == ActorStatePackets.PropertyDeltaMessage && packet.Length == 12
                && BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(6)) == ActorStatePackets.MaximumHpProperty
                && bossNativeActors.TryGetValue(target, out var maximumState))
            {
                var delta = BinaryPrimitives.ReadInt32LittleEndian(packet.AsSpan(8));
                bossNativeActors.AddOrUpdate(target, maximumState,
                    (_, current) => current with { Maximum = checked((uint)((long)current.Maximum + delta)) });
            }
            else if (id == SceneEntityPackets.RemoveMessage && packet.Length == 6 && bossNativeActors.TryGetValue(target, out var removed))
                bossNativeActors[target] = removed with { RemovedAt = Stopwatch.GetTimestamp() };
            else if (id is ActorStatePackets.PropertyDeltaMessage or MeleeAttributeResultPackets.Message)
                foreach (var pair in bossNativeActors.ToArray())
                {
                    var delta = NativeProbeHpDelta([packet], pair.Key);
                    if (delta != 0) bossNativeActors.AddOrUpdate(pair.Key, pair.Value,
                        (_, current) => current with { Hp = Math.Max(0, current.Hp + delta) });
                }
        }
        internal async Task<uint> SpawnNaturalBoss(uint template)
        {
            using var notice = PartyWire.Observe(packet => Id(packet) == GmChatPackets.ReplyMessage
                && Encoding.UTF8.GetString(packet).Contains("场景目标ID：", StringComparison.Ordinal), 8);
            await Gm("gm spawn " + template + " 1");
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            var response = await notice.ReadAsync(deadline.Token);
            var actors = Regex.Matches(Encoding.UTF8.GetString(response.Payload), "0x([0-9A-Fa-f]{8})")
                .Select(match => uint.Parse(match.Groups[1].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture)).Distinct().ToArray();
            Require(actors.Length == 1, "Canonical Boss spawn did not identify exactly one actual actor.");
            return actors[0];
        }
    }
}
