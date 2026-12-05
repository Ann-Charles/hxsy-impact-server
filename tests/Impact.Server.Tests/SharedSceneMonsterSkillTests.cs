using System.Buffers.Binary;
using Impact.Server.Domain;
using Impact.Server.Protocol;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Hosting;
using Microsoft.Data.Sqlite;

internal static partial class SharedSceneMonsterSkillTests
{
    internal static Task SourceControlFormulaQualification()
    {
        var resources = new ClientResourceCatalog("work/runtime/sqlite/impact_client_18_0_1_58.db",
            ClientPlayerAttributeCatalog.CurrentGameSha256, ClientPlayerAttributeCatalog.CurrentPackageIndexSha256);
        var burst = new Fixture(rootEffect: 58078, separated: true, qualifiedBiology: true);
        burst.Engage();
        Require(burst.World.DispatchMonsterSkills().Started == 1, "Actual control source fixture did not begin its native skill.");
        burst.Clock.Advance(TimeSpan.FromMilliseconds(200));
        var first = burst.World.DispatchMonsterSkills();
        Require(first.CommittedCuts == 1, "Actual control source fixture lost its first cut: "
            + $"cuts={first.CommittedCuts}; hp={burst.Hp}; faults={string.Join(';', first.Faults.Select(value => value.Reason))}.");
        burst.Clock.Advance(TimeSpan.FromMilliseconds(200));
        Require(burst.World.DispatchMonsterSkills().CommittedCuts == 1
            && burst.World.Snapshot().WorldEffectEvents.Any(effect => effect.FloatDuration == TimeSpan.FromMilliseconds(1600))
            && burst.World.ObservePlayerMovement(burst.Lease, new(110, 100)) is { Accepted: false },
            "Formula qualification fixture did not retain its real committed float/control movement gate.");
        VerifyCommittedMotionFormula(resources, burst);
        return Task.CompletedTask;
    }

    public static async Task Run()
    {
        VerifyStageSchedule();
        VerifyWhiffSourceBoundary();
        VerifyOuterAiByteFields();
        VerifyStageDialogueLifecycle();
        VerifyTargetSpellGroup();
        var f = new Fixture();
        Require(f.World.DispatchMonsterSkills().Started == 0, "Passive visibility started a skill.");
        f.Engage();
        Require(f.World.DispatchMonsterSkills() is { Started: 1, CommittedCuts: 0 }, "AI did not reserve one skill.");
        var start = f.World.Snapshot().MonsterSkillEvents.Single();
        var packet = MonsterSkillEventPackets.FromEvent(start);
        Require(packet.Length == 45 && BinaryPrimitives.ReadUInt16LittleEndian(packet) == 47988
            && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)) == start.CastId
            && BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(6)) == 500
            && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(8)) == f.Monster
            && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(24)) == f.Lease.ActorId
            && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(40)) == 2011,
            "Current monster action packet changed identity, target or width.");
        for (var i = 0; i < 10; i++) _ = f.World.Snapshot();
        Require(f.Calls == 0, "Observers drove damage.");
        f.Clock.Advance(TimeSpan.FromMilliseconds(200));
        var concurrent = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(f.World.DispatchMonsterSkills)));
        Require(concurrent.Sum(r => r.CommittedCuts) == 1 && f.Calls == 1 && f.Hp == 85,
            "Scene concurrency duplicated a hit or lost captured damage.");
        f.Clock.Advance(TimeSpan.FromMilliseconds(200));
        Require(f.World.DispatchMonsterSkills().CommittedCuts == 1 && f.Hp == 70
            && f.World.DispatchMonsterSkills().CommittedCuts == 0, "Second hit repeated or lost remainder.");
        f.Clock.Advance(TimeSpan.FromMilliseconds(600));
        _ = f.World.DispatchMonsterSkills();
        Require(f.World.DispatchMonsterSkills().Started == 0, "Model end bypassed skill cooldown.");
        f.Clock.Advance(TimeSpan.FromSeconds(2));
        Require(f.World.DispatchMonsterSkills().Started == 1, "Cooldown equality did not resume AI.");

        var busy = new Fixture(); busy.Engage(); _ = busy.World.DispatchMonsterSkills();
        busy.Clock.Advance(TimeSpan.FromMilliseconds(200)); busy.Failure = new SqliteException("injected", 5);
        Require(busy.World.DispatchMonsterSkills() is { CommittedCuts: 0, Faults.Count: 1 }
            && busy.Hp == 100, "Failed persistence published damage.");
        var rolls = busy.Random.Calls; busy.Failure = null;
        Require(busy.World.DispatchMonsterSkills().CommittedCuts == 1 && busy.Hp == 85
            && busy.Random.Calls == rolls, "SQLite retry rerolled or skipped its reserved hit.");

        var departed = new Fixture(); departed.Engage(); _ = departed.World.DispatchMonsterSkills();
        departed.World.UnregisterPlayer(departed.Lease);
        _ = departed.World.RegisterPlayer(1, 1, new(0, 0), 100, 100, combatCache: AutomaticCombatTestData.Cache);
        departed.Clock.Advance(TimeSpan.FromSeconds(1));
        Require(departed.World.DispatchMonsterSkills().CommittedCuts == 0 && departed.Calls == 0,
            "Old cast damaged a replacement player lease.");

        var dead = new Fixture(); dead.Engage(); _ = dead.World.DispatchMonsterSkills();
        Require(dead.World.TryDamage(dead.Lease, dead.Monster, 100, 10).Accepted, "Death setup failed.");
        dead.Clock.Advance(TimeSpan.FromSeconds(1));
        Require(dead.World.DispatchMonsterSkills().CommittedCuts == 0 && dead.Calls == 0,
            "Dead monster completed a pending cast.");
        VerifyBiologyFormula();
        VerifyGodModeDuringCast();
        VerifyFlashRootLifetime();
        VerifyPreparationAndDebuffedSource();
        VerifyBossSummonedOnOtherMaps();
        VerifyGenericMovementAndFloat();
        VerifyBlockedDisplacements();
    }

    private static void VerifyGenericMovementAndFloat()
    {
        var resources = new ClientResourceCatalog("work/runtime/sqlite/impact_client_18_0_1_58.db",
            ClientPlayerAttributeCatalog.CurrentGameSha256, ClientPlayerAttributeCatalog.CurrentPackageIndexSha256);
        var catalog = new CurrentSkillEffectCatalog(resources).Programs;
        var jumpProgram = catalog.Get(58076).Program!;
        var burstProgram = catalog.Get(58078).Program!;
        Require(jumpProgram is { Gaps.Count: 0, Movement.Count: 1, Once.Count: 0 }
            && jumpProgram.Movement[0] is { Action: 108, Speed: 30, Distance: 0, MoveCaster: true }
            && burstProgram.Gaps.Count == 0 && burstProgram.Once.OfType<CandidateEffectFloatCommand>().Single().Duration == TimeSpan.FromMilliseconds(1600)
            && burstProgram.Once.OfType<CandidateEffectDisplacementCommand>().Single() is { Action: 105, Distance: 20, MoveCaster: false },
            "Canonical movement/Once phases or raw macro arguments were not compiled generically.");
        Require(catalog.Get(37042).Program!.Movement.Count > 0
            && catalog.Get(10153).Program!.Once.OfType<CandidateEffectDisplacementCommand>().Any()
            && catalog.Get(37041).Program!.Once.OfType<CandidateEffectFloatCommand>().Any(),
            "Another canonical member of each macro class did not use the common compiler.");

        var jump = new Fixture(rootEffect: 58076, separated: true); jump.Engage();
        Require(jump.World.DispatchMonsterSkills().Started == 1, "Jump did not reserve a cast.");
        var snapshot = jump.World.Snapshot();
        var moved = snapshot.WorldEffectEvents.Single();
        Require(moved.Owner.ActorId == jump.Monster && moved is { Action: 108, Speed: 30 }
            && snapshot.Actors.Single(a => a.ActorId == jump.Monster).Position == new ScenePoint(108.375f, 100),
            "CastTest jump did not move its caster before damage.");
        var packet = WorldEffectPackets.FromEvent(moved, snapshot.Elapsed);
        Require(packet.Length == 34 && BinaryPrimitives.ReadUInt16LittleEndian(packet) == SceneEntityPackets.MoveMessage
            && BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(10)) == 108
            && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(18)) == 30,
            "Current forced move fields do not match native mode108.");
        jump.Clock.Advance(TimeSpan.FromMilliseconds(400)); _ = jump.World.DispatchMonsterSkills();
        Require(jump.World.Snapshot().WorldEffectEvents.Count == 1
            && jump.World.Snapshot().Actors.Single(a => a.ActorId == jump.Monster).Position == moved.Position,
            "Hit Once replayed a Move command or AI restored the pre-jump position.");

        var burst = new Fixture(rootEffect: 58078, separated: true); burst.Engage();
        _ = burst.World.DispatchMonsterSkills(); burst.Clock.Advance(TimeSpan.FromMilliseconds(200));
        _ = burst.World.DispatchMonsterSkills(); burst.Clock.Advance(TimeSpan.FromMilliseconds(200));
        burst.Failure = new SqliteException("injected effect retry", 5);
        Require(burst.World.DispatchMonsterSkills() is { CommittedCuts: 0, Faults.Count: 1 }
            && burst.World.Snapshot().WorldEffectEvents.Count == 0 && burst.Hp == 85,
            "Uncommitted root effects moved/floated a player.");
        var draws = burst.Random.Calls; burst.Failure = null;
        Require(burst.World.DispatchMonsterSkills().CommittedCuts == 1 && burst.Random.Calls == draws,
            "Root-effect persistence retry rejected its captured proposal or rerolled.");
        var committed = burst.World.Snapshot();
        Require(committed.WorldEffectEvents.Count == 2
            && committed.WorldEffectEvents[0].FloatDuration == TimeSpan.FromMilliseconds(1600)
            && committed.WorldEffectEvents[1].Action == 105
            && committed.Actors.Single(a => a.ActorId == burst.Lease.ActorId).Position == new ScenePoint(130, 100),
            "Float/knockback did not commit once in source macro order.");
        var floating = WorldEffectPackets.FromEvent(committed.WorldEffectEvents[0], committed.Elapsed);
        Require(floating.Length == 20 && BinaryPrimitives.ReadUInt16LittleEndian(floating) == 47983
            && BitConverter.UInt32BitsToSingle(BinaryPrimitives.ReadUInt32LittleEndian(floating.AsSpan(10))) == 1.6f,
            "Native float duration layout changed.");
        Require(burst.World.ObservePlayerMovement(burst.Lease, new(110, 100)) is { Accepted: false },
            "Ordinary movement undid a committed float/knockback.");
        VerifyCommittedMotionFormula(resources, burst);
        _ = burst.World.DispatchMonsterSkills();
        Require(burst.World.Snapshot().WorldEffectEvents.Count == 2, "Refresh replayed committed movement.");
        burst.Clock.Advance(TimeSpan.FromMilliseconds(1600));
        Require(burst.World.Snapshot().WorldEffectEvents.Last().FloatDuration == TimeSpan.Zero,
            "Native float expiry did not publish its terminal state.");

        var coincident = new Fixture(rootEffect: 58078); coincident.Engage();
        _ = coincident.World.DispatchMonsterSkills(); coincident.Clock.Advance(TimeSpan.FromMilliseconds(400));
        Require(coincident.World.DispatchMonsterSkills().CommittedCuts == 1,
            "Coincident target failed its first cut.");
        Require(coincident.World.DispatchMonsterSkills().CommittedCuts == 1
            && coincident.World.Snapshot().WorldEffectEvents.Last().Position == new ScenePoint(0, 0),
            "Coincident knockback escaped the current unsigned XY boundary.");
        var oldEvent = coincident.World.Snapshot().WorldEffectEvents.Last();
        coincident.World.UnregisterPlayer(coincident.Lease);
        _ = coincident.World.RegisterPlayer(1, 1, new(0, 0), 100, 100, combatCache: AutomaticCombatTestData.Cache);
        Require(!coincident.World.OwnsWorldEffect(oldEvent), "Old movement event claimed a replacement lease.");
        foreach (var invalid in new (ushort Action, ushort Speed)[] { (100, 30), (112, 30), (108, 0), (108, 1000) })
        {
            var rejected = false;
            try { _ = SceneEntityPackets.ForcedMove(1, 0, 0, invalid.Action, invalid.Speed); }
            catch (ArgumentOutOfRangeException) { rejected = true; }
            Require(rejected, "Unsupported native movement domain was silently encoded.");
        }
    }

    private static void VerifyBlockedDisplacements()
    {
        var jump = new Fixture(rootEffect: 58076, separated: true, collision: SceneCollisionTests.Wall(210)); jump.Engage();
        Require(jump.World.DispatchMonsterSkills().Started == 1, "Blocked leap did not start.");
        var state = jump.World.Snapshot(); var move = state.WorldEffectEvents.Single();
        Require(move.Position == new ScenePoint(104.9375f, 100) && state.Actors.Single(a => a.ActorId == jump.Monster).Position == move.Position,
            "Leap crossed a wall or failed to publish authoritative stop.");
        var burst = new Fixture(rootEffect: 58078, separated: true, collision: SceneCollisionTests.Wall(240)); burst.Engage();
        _ = burst.World.DispatchMonsterSkills(); burst.Clock.Advance(TimeSpan.FromMilliseconds(400));
        _ = burst.World.DispatchMonsterSkills(); _ = burst.World.DispatchMonsterSkills();
        Require(burst.World.Snapshot().WorldEffectEvents.Last().Position == new ScenePoint(119.9375f, 100) && burst.Hp == 70,
            "Committed knockback crossed a wall or suppressed its damage.");
        var missing = new Fixture(rootEffect: 58076, separated: true, unboundCollision: true); missing.Engage();
        _ = missing.World.DispatchMonsterSkills();
        Require(missing.World.Snapshot().WorldEffectEvents.Count == 0 && missing.Hp == 100,
            "Missing collision admitted forced movement.");
    }

    private static void VerifyCommittedMotionFormula(ClientResourceCatalog resources, Fixture burst)
    {
        var predicates = new CurrentSkillEffectCatalog(resources);
        Require(burst.World.TryReadCombatEnchantState(new(burst.Lease.ActorId, burst.Lease.Token), out var sourceState)
            && sourceState!.Stacks.ContainsKey(58078)
            && predicates.TryQualifyUnmodifiedSpellSource(sourceState, out var sourceQualification, out _,
                burst.World.ReadPlayerAttributes(burst.Lease))
            && sourceQualification is { Formula.GlobalLevel: 0, Formula.SpellGroupLevel: 0, Formula.SkillKindLevel: 0 },
            "An actually committed float/knockback was mistaken for unknown spell-level modifiers.");
    }

    private static void VerifyGodModeDuringCast()
    {
        var fixture = new Fixture();
        fixture.Engage();
        Require(fixture.World.DispatchMonsterSkills().Started == 1, "God fixture did not reserve a monster skill.");
        Require(fixture.World.TrySetPlayerGodMode(fixture.Lease, true, out _), "Skill god setup failed.");
        fixture.Clock.Advance(TimeSpan.FromMilliseconds(200));
        Require(fixture.World.DispatchMonsterSkills().CommittedCuts == 1 && fixture.Hp == 100,
            "Monster skill damage bypassed god mode enabled after reservation.");
        var cut = fixture.World.Snapshot().MonsterSkillEvents.Last();
        Require(cut is { Amount: 0, Health.ActualDamage: 0, Health.Death: null },
            "Immune monster skill published damage or death.");
        Require(fixture.World.TrySetPlayerGodMode(fixture.Lease, false, out _), "Skill god disable failed.");
        fixture.Clock.Advance(TimeSpan.FromMilliseconds(200));
        Require(fixture.World.DispatchMonsterSkills().CommittedCuts == 1 && fixture.Hp == 85,
            "The captured skill did not resume normal damage after disabling god mode.");
    }

    private static void VerifyBossSummonedOnOtherMaps()
    {
        const string path = "work/runtime/sqlite/impact_client_18_0_1_58.db";
        var resources = new ClientResourceCatalog(path, ClientPlayerAttributeCatalog.CurrentGameSha256,
            ClientPlayerAttributeCatalog.CurrentPackageIndexSha256);
        var maps = new ClientSceneCatalog(path, ClientPlayerAttributeCatalog.CurrentGameSha256,
            ClientPlayerAttributeCatalog.CurrentPackageIndexSha256);
        var skills = new ClientMonsterSkillCatalog(resources);
        var boss = maps.GetBiologyDefinition(41071);
        Require(skills.Get(boss) is { Actions.Count: 2 }, "Current boss's own AI references were lost.");
        foreach (var mapId in new uint[] { 3, 4 })
        {
            var clock = new AutomaticCombatTestData.Clock();
            var scene = ZoneSceneRuntime.CreateSharedScene(maps.GetMap(mapId), clock,
                combatRandom: new AutomaticCombatTestData.Draws(), monsterSkills: skills.Get);
            var committed = 0;
            var authority = ScenePlayerCombatAuthority.LocalLevelOneClass4((id, before, max, after, cache) =>
            { committed++; return new(true, after, max); });
            var lease = scene.World.RegisterPlayer(1, 1, new(100, 100), 100, 100,
                combatCache: AutomaticCombatTestData.Cache, combatAuthority: authority);
            // Intentionally omit the optional explicit profile: the map's stored
            // provider must resolve a monster absent from this map's placements.
            var summoned = scene.SpawnTemporaryBiology(lease, boss, 1).Single();
            Require(summoned.AiState is not null && scene.World.TryDamage(lease, summoned.ActorId, 1, 20).Accepted,
                $"Map{mapId} temporary spawn lost ordinary AI/target eligibility.");
            _ = scene.World.DispatchMonsterSkills();
            var start = scene.World.Snapshot().MonsterSkillEvents.SingleOrDefault(e =>
                e.SourceId == summoned.ActorId && e.Kind is SceneOrdinaryCombatEventKind.Started or SceneOrdinaryCombatEventKind.Preparing);
            Require(start is not null && skills.Get(boss)!.Actions.ContainsKey(start.Action.Definition.SkillId),
                $"Map{mapId} summon did not select the boss's own current skill.");
            clock.Advance(start!.Action.Preparation + TimeSpan.FromMilliseconds(600));
            var result = scene.World.DispatchMonsterSkills();
            Require(committed > 0 && scene.World.Snapshot().MonsterSkillEvents.Any(e =>
                e.SourceId == summoned.ActorId && e.Kind == SceneOrdinaryCombatEventKind.CutCommitted)
                && result.Faults.All(f => f.AttackerId != summoned.ActorId),
                $"Map{mapId} summoned boss failed its owned hit: " + string.Join(';', result.Faults.Select(f => f.Reason)));
        }
    }

    private static void VerifyPreparationAndDebuffedSource()
    {
        var f = new Fixture(preparation: TimeSpan.FromSeconds(2)); f.Engage();
        Require(f.World.DispatchMonsterSkills().Started == 1, "Preparation was not reserved.");
        var preparing = f.World.Snapshot().MonsterSkillEvents.Single();
        var packet = MonsterSkillEventPackets.FromEvent(preparing);
        Require(preparing.Kind == SceneOrdinaryCombatEventKind.Preparing && packet.Length == 26
            && BinaryPrimitives.ReadUInt16LittleEndian(packet) == 50740
            && BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(2)) == 500
            && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(4)) == f.Monster
            && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(8)) == f.Lease.ActorId
            && packet[12] == 1 && packet[25] == 1, "Native warning identity/layout changed.");
        f.Clock.Advance(TimeSpan.FromMilliseconds(1999));
        Require(f.World.DispatchMonsterSkills().CommittedCuts == 0 && f.World.Snapshot().MonsterSkillEvents.Count == 1,
            "Warning interval leaked an action or damage.");
        f.Clock.Advance(TimeSpan.FromMilliseconds(1));
        Require(f.World.DispatchMonsterSkills().CommittedCuts == 0
            && f.World.Snapshot().MonsterSkillEvents.Last().Kind == SceneOrdinaryCombatEventKind.Started,
            "Preparation equality did not start the native action.");
        f.Clock.Advance(TimeSpan.FromMilliseconds(200));
        Require(f.World.DispatchMonsterSkills().CommittedCuts == 1, "Prepared action never hit.");

        var interrupted = new Fixture(preparation: TimeSpan.FromSeconds(2)); interrupted.Engage();
        _ = interrupted.World.DispatchMonsterSkills();
        Require(interrupted.World.TryDamage(interrupted.Lease, interrupted.Monster, 100, 10).Accepted, "Prepare death failed.");
        interrupted.Clock.Advance(TimeSpan.FromSeconds(3));
        Require(interrupted.World.DispatchMonsterSkills().CommittedCuts == 0
            && interrupted.World.Snapshot().MonsterSkillEvents.All(e => e.Kind is SceneOrdinaryCombatEventKind.Preparing or SceneOrdinaryCombatEventKind.Cancelled),
            "Dead source emitted an action after preparation.");
        var cancel = MonsterSkillEventPackets.FromEvent(interrupted.World.Snapshot().MonsterSkillEvents.Last());
        Require(cancel.Length == 9 && BinaryPrimitives.ReadUInt16LittleEndian(cancel) == 63186
            && BinaryPrimitives.ReadUInt32LittleEndian(cancel.AsSpan(2)) == interrupted.Monster
            && BinaryPrimitives.ReadUInt16LittleEndian(cancel.AsSpan(6)) == 500, "Native warning cancellation layout changed.");

        var resources = new ClientResourceCatalog("work/runtime/sqlite/impact_client_18_0_1_58.db",
            ClientPlayerAttributeCatalog.CurrentGameSha256, ClientPlayerAttributeCatalog.CurrentPackageIndexSha256);
        var sources = new CurrentSkillEffectCatalog(resources);
        foreach (var effectId in new uint[] { 120675, 120678, 58018 })
        {
            var debuffed = new Fixture(); debuffed.Engage();
            Require(debuffed.World.TrySelectCombatEffectRuntime(sources.GetRuntimeKey(SharedSceneInstance.OrdinarySpellRuntimePolicy),
                _ => debuffed.World.CreateOrdinarySpellEffectRuntime(sources.Programs.Get,
                    new AutomaticCombatTestData.Draws(Enumerable.Repeat(0, 100).ToArray())), out var runtime)
                && debuffed.World.TryPrepareSpellParticipants(debuffed.Lease, runtime!, out _), "Source effect owner registration failed.");
            var own = new CombatEffectEntity(debuffed.Lease.ActorId, debuffed.Lease.Token);
            Require(debuffed.World.TryPrepareSpellParticipants(debuffed.Lease, runtime!, out var keys), "Source key capture failed.");
            var target = keys!.Keys.Single(e => e.ActorId == debuffed.Monster);
            var proposal = runtime!.PrepareBatch([new(effectId, own, target, 1, 1, 80)], TimeSpan.Zero);
            if (effectId == 58018)
            {
                Require(!debuffed.World.TryCommitCombatEffectState(proposal)
                    && runtime.Snapshot(target).Count == 0,
                    "Biology basic attribute effects were accepted without a qualified biology compiler.");
                continue;
            }
            Require(debuffed.World.TryCommitCombatEffectState(proposal),
                $"Canonical effect{effectId} setup failed: {proposal.Result.Reason}; "
                + string.Join(';', proposal.Result.Outcomes.Select(o => o.Reason)));
            _ = debuffed.World.DispatchMonsterSkills(); debuffed.Clock.Advance(TimeSpan.FromMilliseconds(200));
            var result = debuffed.World.DispatchMonsterSkills();
            Require(result is { CommittedCuts: 1, Faults.Count: 0 },
                $"Effect{effectId} outgoing qualification failed: " + string.Join(';', result.Faults.Select(v => v.Reason)));
        }
        var maps = new ClientSceneCatalog("work/runtime/sqlite/impact_client_18_0_1_58.db",
            ClientPlayerAttributeCatalog.CurrentGameSha256, ClientPlayerAttributeCatalog.CurrentPackageIndexSha256);
        var boss = new ClientMonsterSkillCatalog(resources).Get(maps.GetBiologyDefinition(41071))!;
        Require(boss.Actions[58078].Preparation == TimeSpan.FromSeconds(2) && boss.Actions[58078].Definition.AreaShapeExtent == 4
            && boss.Actions[58076].Preparation == TimeSpan.Zero && boss.Actions[58076].Definition.AreaShapeExtent == 0,
            "Boss warning capability did not follow its own canonical fields.");
    }

    private static void VerifyFlashRootLifetime()
    {
        var f = new Fixture(flash: true); f.Engage(); _ = f.World.DispatchMonsterSkills();
        f.Clock.Advance(TimeSpan.FromMilliseconds(200));
        Require(f.World.DispatchMonsterSkills().CommittedCuts == 1
            && !f.World.ReadPlayerAttributes(f.Lease)!.Totals.Any(t => t.Definition.Id == "core.hit" && t.Value == -30),
            "Auxiliary hit applied the root before its exact effect key.");
        f.Clock.Advance(TimeSpan.FromMilliseconds(200));
        var result = f.World.DispatchMonsterSkills();
        Require(result.CommittedCuts == 1 && result.Faults.Count == 0
            && f.World.ReadPlayerAttributes(f.Lease)!.Totals.Any(t => t.Definition.Id == "core.hit" && t.Value == -30)
            && f.World.ReadPlayerAttributes(f.Lease)!.Core!.HitRatePercent == 0,
            "Current rabbit2091 root failed to enter the common attribute owner: " + string.Join(';', result.Faults.Select(v => v.Reason)));
        f.Clock.Advance(TimeSpan.FromSeconds(8));
        Require(!f.World.ReadPlayerAttributes(f.Lease)!.Totals.Any(t => t.Definition.Id == "core.hit" && t.Value == -30),
            "Expired root retained its hit penalty.");
    }

    private static void VerifyBiologyFormula()
    {
        CandidatePlayerTargetSkillDamageResult Calculate(byte sourceLevel, byte targetLevel, int damage) =>
            CandidatePlayerTargetSkillDamage.Resolve(new(sourceLevel, sourceLevel, 0, 0, 130, 0, 0),
                new(targetLevel, targetLevel, 0, 0), new(0, 100, damage, 0, 0, 0, 0, 0, 0),
                CandidatePlayerTargetSkillBranch.OrdinaryBiologyToNormalPlayerEmptyCombatEffects,
                CandidatePlayerMeleeParameters.V15Defaults, new AutomaticCombatTestData.Draws());
        Require(Calculate(3, 4, 100) is { LevelOffset: -1, ResolvedDamage: 98 },
            "Biology negative level offset lost its native -1 ceiling.");
        Require(Calculate(1, 100, 100) is { LevelOffset: -40, ResolvedDamage: 25 },
            "Biology negative level offset or 25-percent floor changed.");
        Require(Calculate(3, 1, 3) is { LevelOffset: 0, ResolvedDamage: 3, MinimumDamageRoll: null },
            "Biology used the player's minimum damage reroll.");
    }

    private static void VerifyTargetSpellGroup()
    {
        var f = new Fixture();
        var resources = new ClientResourceCatalog("work/runtime/sqlite/impact_client_18_0_1_58.db",
            ClientPlayerAttributeCatalog.CurrentGameSha256, ClientPlayerAttributeCatalog.CurrentPackageIndexSha256);
        var catalog = new ClientCombatEffectProgramCatalog(new(resources), new(resources));
        var template = catalog.Get(120679).Program!;
        var program = template with
        {
            Definition = template.Definition with { EffectId = 900051, PeriodTenths = 0, Macros = [], EventMacroSlots = [], Flags = 0 },
            Conditions = [], Start = [], Once = [], BasicAttributes = [],
            SpellGroups = [new(1, 5, 100)]
        };
        var owner = new CombatEffectEntity(f.Lease.ActorId, f.Lease.Token);
        var runtime = new CandidateCombatEffectRuntime(_ => new(program, null), (_, _, _) => null, _ => 0);
        runtime.RegisterOwner(owner, SceneKnownEnchantState.KnownEmpty);
        Require(f.World.TryCommitCombatEffectState(runtime.PrepareBatch([new(900051, owner, owner, 1, 1, 10)], TimeSpan.Zero)),
            "Monster received group fixture failed to bind.");
        f.Engage(); Require(f.World.DispatchMonsterSkills().Started == 1, "Received group stopped a monster cast.");
        f.Clock.Advance(TimeSpan.FromMilliseconds(200));
        Require(f.World.DispatchMonsterSkills().CommittedCuts == 1 && f.Hp == 70,
            "Monster kind18 did not run its pre-element integer stage before splitting cuts.");
        f.Clock.Advance(TimeSpan.FromMilliseconds(200));
        Require(f.World.DispatchMonsterSkills().CommittedCuts == 1 && f.Hp == 40,
            "Monster second cut lost its captured group-adjusted total.");
        f.Clock.Advance(TimeSpan.FromMilliseconds(600)); _ = f.World.Snapshot();
        Require(runtime.ReceivedSpellGroupRate(owner, 5) == 0 && runtime.Snapshot(owner).Count == 0,
            "Natural expiry retained a kind18 player contribution.");
    }

    private sealed class Fixture
    {
        public AutomaticCombatTestData.Clock Clock { get; } = new(useVirtualUtc: true);
        public AutomaticCombatTestData.Draws Random { get; } = new();
        public SharedSceneInstance World { get; }
        public ScenePlayerLease Lease { get; }
        public uint Monster { get; }
        public int Calls { get; private set; }
        public Exception? Failure { get; set; }
        public uint Hp => World.Snapshot().Actors.Single(a => a.ActorId == Lease.ActorId).CurrentHp;
        public Fixture(bool flash = false, TimeSpan preparation = default, uint? rootEffect = null, bool separated = false, SceneCollisionMap? collision = null, bool unboundCollision = false, bool qualifiedBiology = false,
            SceneMonsterSkillPhase? phase = null, bool noActions = false, uint targetMode = 4,
            uint areaShapeMode = 0, float areaShapeExtent = 0)
        {
            var raw = Enumerable.Repeat("", 87).ToArray();
            var definition = new CurrentTargetedSkillDefinition(500, 0, 2011, 5, 30, 0, 4, 0, 0, 3,
                new(0, 100, 30, 0, 0, 0, 0, 0, 0), "spell", "formula", raw)
                { TargetMode = targetMode, AreaShapeMode = areaShapeMode, AreaShapeExtent = areaShapeExtent };
            if (separated) definition = definition with { MaximumRange = 30 };
            SceneMonsterSkillEffectSource? effects = null;
            if (flash || rootEffect is not null || phase?.StageEffectId > 0)
            {
                var resources = new ClientResourceCatalog("work/runtime/sqlite/impact_client_18_0_1_58.db",
                    ClientPlayerAttributeCatalog.CurrentGameSha256, ClientPlayerAttributeCatalog.CurrentPackageIndexSha256);
                var source = new CurrentSkillEffectCatalog(resources);
                Require(source.Programs.Get(58018).Program is { Gaps.Count: 0, BasicAttributes.Count: 1 },
                    "Canonical rabbit2091 macro did not compile through the shared attribute consumer.");
                effects = new(source.GetRuntimeKey(SharedSceneInstance.OrdinarySpellRuntimePolicy), source.Programs.Get);
                if (flash || rootEffect is not null)
                    definition = definition with { EffectIds = [rootEffect ?? 58018], RootEffects = new(100, 80, "Canonical root fixture") };
            }
            var action = new SceneMonsterSkillAction(definition,
                [TimeSpan.FromMilliseconds(200), TimeSpan.FromMilliseconds(400)], [1, 2],
                TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(3), []) { EffectKeys = [false, true], Preparation = preparation };
            var profile = new SceneMonsterSkillProfile(40323, 1, [phase ?? new(100, 100, 500, 0, [])],
                noActions ? new Dictionary<ushort, SceneMonsterSkillAction>() : new Dictionary<ushort, SceneMonsterSkillAction> { [500] = action },
                new(3, 3, 20, 0, 130, 0, 0), 1, []) { Effects = effects, OrdinaryStageShout = true };
            var placement = new LocalScenePlacement(1, 40323, separated ? new(100, 100) : new(0, 0), IsOffensiveTarget: true,
                InitialMaxHp: 100, AiProfile: AutomaticCombatTestData.Ai) { MonsterSkills = profile };
            if (qualifiedBiology)
            {
                // A modern damage source requires the complete common biology
                // core. Keep older unrelated fixture expectations unchanged.
                var baseline = AutomaticCombatTestData.Placement(position: placement.Position);
                placement = placement with { InitialLevel = baseline.InitialLevel,
                    TargetCombatProfile = baseline.TargetCombatProfile, CombatClassification = baseline.CombatClassification };
            }
            World = new(new("S002"), [placement], Clock, combatRandom: Random,
                collision: unboundCollision ? null : collision ?? SceneCollisionTests.OpenMap());
            var authority = ScenePlayerCombatAuthority.LocalLevelOneClass4((id, before, max, after, cache) =>
            {
                if (Failure is not null) throw Failure;
                Calls++;
                return new(true, after, max);
            });
            CharacterInitialProfile? playerProfile = null;
            if (flash)
            {
                var resources = new ClientResourceCatalog("work/runtime/sqlite/impact_client_18_0_1_58.db",
                    ClientPlayerAttributeCatalog.CurrentGameSha256, ClientPlayerAttributeCatalog.CurrentPackageIndexSha256);
                var items = new ClientItemCatalog(new(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256), resources);
                var attributes = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, new(resources));
                var armor = StarterInventory.ForClass(4).Select((v, i) => new InventoryItem(i + 1, 1, 1,
                    v.Slot, v.TemplateId, 1, v.Durability, v.BindFlags, v.Field58)).ToArray();
                playerProfile = attributes.Rebuild(CharacterInitialProfile.Create(4) with { CurrentHp = 100 },
                    new InventorySnapshot([new(0, 30), new(1, 18, InventoryContainerKind.Equipment)], armor)).Profile;
            }
            var defensive = playerProfile?.AttributeBuildPlan!.CreateFactory(1).ReadSnapshot(Clock.GetUtcNow()).Defensive
                ?? AutomaticCombatTestData.Cache;
            Lease = World.RegisterPlayer(1, 1, separated ? new(110, 100) : new(0, 0), 100, playerProfile?.MaxHp ?? 100,
                combatCache: defensive, combatAuthority: authority, attributeProfile: playerProfile);
            Monster = World.Snapshot().Actors.Single(a => a.Kind == SceneActorKind.Biology).ActorId;
        }
        public void Engage() => Require(World.TryDamage(Lease, Monster, 1, 10).Accepted, "Threat setup failed.");
    }
    private static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }
}
