using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static partial class AxeScytheMechanismTests
{
    private static void VerifyFlatHpAndStormTransfer(ClientResourceCatalog resources)
    {
        var f = new SceneFixture(resources);
        var baseline = f.Actor(f.Player.ActorId);
        void Apply(uint effect, int duration)
        {
            var proposal = f.Runtime.PrepareBatch([new(effect, f.Owner, f.Owner, 1, 1, duration)], f.At);
            Require(proposal.Result.Accepted && f.World.TryCommitCombatEffectState(proposal),
                "Flat HP/storm source failed: " + effect + ": " + proposal.Result.Reason
                    + "; " + string.Join(';', f.World.ReadCombatEffectFaults().Select(fault => fault.Reason)));
        }
        var hp = f.Services.Effects.Programs.Get(40404).Program!;
        Require(hp.Gaps.Count == 0 && hp.BasicAttributes.Single().Kind == 2001
            && hp.BasicAttributes.Single().Command!.Parameters[0] == 1346,
            "Current flat maximum-HP definition failed public compilation.");
        Apply(40404, 20);
        var instance = f.Runtime.Snapshot(f.Owner).Single(effect => effect.Definition.EffectId == 40404).InstanceId;
        Require(f.Actor(f.Player.ActorId).MaxHp == baseline.MaxHp + 1346
            && f.Actor(f.Player.ActorId).CurrentHp == baseline.CurrentHp,
            "2001 changed current HP or failed to compile its flat maximum.");
        var finalPhase = f.Runtime.AttributeSources(f.Owner).Select(state => state with
            { Instance = state.Instance with { ExpiresAt = f.At } }).ToArray();
        Require(f.World.PreviewCombatAttributes(f.Owner, finalPhase)?.Core?.MaxHp == baseline.MaxHp + 1346
            && f.World.PreviewCombatAttributes(f.Owner, [])?.Core?.MaxHp == baseline.MaxHp,
            "Final-dispatch staged effect lost its attributes before Cleanup, or an explicitly removed instance retained them.");
        Apply(40404, 20);
        Require(f.Runtime.Snapshot(f.Owner).Single(effect => effect.Definition.EffectId == 40404).InstanceId == instance
            && f.Actor(f.Player.ActorId).MaxHp == baseline.MaxHp + 1346,
            "2001 same-instance refresh duplicated its flat HP contribution.");
        Require(f.World.TryCommitPlayerHealth(f.Player, actor => new ScenePersistedHealth<bool>(true, actor.MaxHp, actor.MaxHp), out _),
            "2001 HP clamp fixture failed.");
        f.Step(TimeSpan.FromSeconds(2));
        Require(f.Actor(f.Player.ActorId).MaxHp == baseline.MaxHp && f.Actor(f.Player.ActorId).CurrentHp == baseline.MaxHp,
            "2001 expiry retained its contribution or failed the common current-HP cap.");
        var transfer = f.Services.Effects.Programs.Get(120711).Program!;
        Require(transfer.Gaps.Count == 0 && transfer.EventProgram is not null
            && f.Services.Effects.Programs.Get(120712).Program is { Gaps.Count: 0 },
            "Current storm transfer event/triggered child remains incomplete: 120711=" + string.Join(';', transfer.Gaps)
                + "; 120712=" + string.Join(';', f.Services.Effects.Programs.Get(120712).Program?.Gaps ?? []));
        Apply(120711, 30);
        Require(f.Runtime.Snapshot(f.Owner).All(effect => effect.Definition.EffectId != 120711),
            "Storm transfer ignored its actual50778 qualification.");
        Apply(50778, -2);
        Apply(120711, 30);
        Require(f.Runtime.Snapshot(f.Owner).Any(effect => effect.Definition.EffectId == 120711)
            && f.Actor(f.Player.ActorId).MaxHp == baseline.MaxHp + 1,
            "Qualified storm transfer did not acquire its owned2001 contribution.");
        var target = f.Targets[0];
        var triggered = f.Runtime.PrepareAttackMacros(new(f.Owner, target, 100,
            CandidateOrdinaryMeleeOutcome.Hit, f.Actor(target.ActorId).CurrentHp), f.At);
        Require(triggered.Result.Accepted && f.World.TryCommitCombatEffectState(triggered),
            "Current storm transfer post-hit child failed: " + triggered.Result.Reason
                + "; " + string.Join(';', f.World.ReadCombatEffectFaults().Select(fault => fault.Reason)));
        Require(f.Runtime.Snapshot(target).Any(effect => effect.Definition.EffectId == 120712),
            "Current storm transfer event did not execute its120712 child.");
        var before = f.Targets.Select(victim => f.Actor(victim.ActorId).CurrentHp).ToArray();
        f.Step(TimeSpan.FromMilliseconds(100));
        Require(f.Targets.Take(2).Select((victim, index) => f.Actor(victim.ActorId).CurrentHp < before[index]).All(value => value)
            && f.Actor(f.Targets[2].ActorId).CurrentHp == before[2],
            "Current1999 storm field missed near targets or hit a far target: "
                + string.Join(';', f.World.ReadPlayerTargetSkillFaults().Select(fault => fault.Reason)));
        var afterFirst = f.Actor(target.ActorId).CurrentHp;
        f.Step(TimeSpan.FromSeconds(1));
        Require(f.Actor(target.ActorId).CurrentHp < afterFirst, "Current1999 storm field omitted its next shared periodic cut.");
        for (var tick = 0; tick < 30; tick++) f.Step(TimeSpan.FromMilliseconds(100));
        var stopped = f.Actor(target.ActorId).CurrentHp;
        f.Step(TimeSpan.FromSeconds(1));
        Require(f.Actor(target.ActorId).CurrentHp == stopped && f.World.ReadPlayerTargetSkillFaults().Count == 0,
            "Current1999 storm field outlived its qualified field duration or faulted.");
        Apply(120711, 30);
        var renewed = f.Runtime.PrepareAttackMacros(new(f.Owner, target, 100,
            CandidateOrdinaryMeleeOutcome.Hit, f.Actor(target.ActorId).CurrentHp), f.At);
        Require(renewed.Result.Accepted && f.World.TryCommitCombatEffectState(renewed),
            "Current1999 source-exit field fixture failed.");
        f.Step(TimeSpan.FromMilliseconds(100));
        var beforeExit = f.Actor(target.ActorId).CurrentHp;
        Require(f.World.UnregisterPlayer(f.Player), "Current1999 source could not release its scene lease.");
        var replacement = f.Register(1, new(10, 10));
        Require(replacement.Token != f.Player.Token, "Current1999 replacement reused its previous lease.");
        f.Step(TimeSpan.FromSeconds(1));
        Require(f.Actor(target.ActorId).CurrentHp == beforeExit,
            "Current1999 field survived source exit or inherited a replacement incarnation.");
        Require(f.World.ReadCombatEffectFaults().Count == 0, "Flat HP/storm transfer faulted the shared graph.");
        Console.WriteLine("Current2001 flat HP: real maximum, idempotent refresh, expiry clamp; 120711 qualification, post-hit120712 and1999 storm field near/far/tick/expiry/source-exit passed.");
    }

    private static void VerifyTauntScene(ClientResourceCatalog resources)
    {
        var f = new SceneFixture(resources, ai: true);
        var tank = f.Player;
        var other = f.Register(2, new(14, 10));
        var taunter = new CombatEffectEntity(other.ActorId, other.Token);
        Require(f.World.TryPrepareSpellParticipants(other, f.Runtime, out _), "Taunt second exact source was not registered.");
        var target = f.Targets[0];
        Require(f.World.TryDamage(tank, target.ActorId, 100, 100).Accepted, "Taunt baseline threat was not committed.");
        f.Step(TimeSpan.FromMilliseconds(100));
        Require(f.Actor(target.ActorId).AiState?.TargetIdentity == new SceneOrdinaryAiTargetIdentity(tank.ActorId, tank.Token),
            "Taunt baseline AI did not select the initial attacker.");
        void Taunt(int tenths)
        {
            var proposal = f.Runtime.PrepareBatch([new(51339, taunter, target, 1, 1, tenths)], f.At);
            Require(proposal.Result.Accepted && f.World.TryCommitCombatEffectState(proposal),
                "Canonical51339 failed its actual scene commit: " + proposal.Result.Reason);
        }
        Taunt(10);
        var instance = f.Runtime.Snapshot(target).Single(effect => effect.Definition.EffectId == 51339).InstanceId;
        f.Step(TimeSpan.FromMilliseconds(100));
        Require(f.Actor(target.ActorId).AiState?.TargetIdentity == new SceneOrdinaryAiTargetIdentity(other.ActorId, other.Token),
            "Committed3201 did not select its exact caster.");
        Taunt(20);
        Require(f.Runtime.Snapshot(target).Single(effect => effect.Definition.EffectId == 51339).InstanceId == instance,
            "A taunt refresh invented a new lifetime owner.");
        Require(f.World.TryDamage(tank, target.ActorId, 1000, 100).Accepted, "Taunt expiry threat was not committed.");
        f.Step(TimeSpan.FromMilliseconds(100));
        Require(f.Actor(target.ActorId).AiState?.TargetIdentity?.ActorId == other.ActorId,
            "Ordinary higher threat bypassed an active taunt.");
        f.Step(TimeSpan.FromSeconds(2));
        Require(f.Runtime.Snapshot(target).All(effect => effect.InstanceId != instance)
            && f.Actor(target.ActorId).AiState?.TargetIdentity == new SceneOrdinaryAiTargetIdentity(tank.ActorId, tank.Token),
            "Expired taunt continued forcing its caster or lost the ordinary threat table.");
        Taunt(100);
        Require(f.World.TryDamage(tank, target.ActorId, 1000, 100).Accepted, "Removal baseline threat failed.");
        f.Step(TimeSpan.FromMilliseconds(100));
        Require(f.World.TryCommitCombatEffectState(f.Runtime.PrepareRemoval(target, [51339], f.At)), "Taunt removal did not commit.");
        f.Step(TimeSpan.FromMilliseconds(100));
        Require(f.Actor(target.ActorId).AiState?.TargetIdentity?.ActorId == tank.ActorId,
            "Removed root retained its forced target.");
        Taunt(100);
        Require(f.World.UnregisterPlayer(other), "Taunt source could not leave its exact scene lease.");
        var replacement = f.Register(2, new(14, 10));
        Require(replacement.Token != other.Token, "Taunt replacement fixture reused its lease.");
        f.Step(TimeSpan.FromMilliseconds(100));
        Require(f.Actor(target.ActorId).AiState?.TargetIdentity != new SceneOrdinaryAiTargetIdentity(replacement.ActorId, replacement.Token),
            "Old-incarnation taunt migrated to a replacement actor.");
        Require(f.World.ReadCombatEffectFaults().Count == 0, "Taunt lifecycle faulted the public effect clock.");
        Console.WriteLine("Taunt scene: exact source, same-instance refresh, higher threat, expiry, removal and replacement lease passed.");
    }

    private static void VerifyWhirlwindScene(ClientResourceCatalog resources, ushort skill)
    {
        var f = new SceneFixture(resources);
        if (skill == 51511)
        {
            Require(f.World.TryCommitCombatEffectState(f.Runtime.PrepareBatch([new(50778, f.Owner, f.Owner, 1, 1, -2)], f.At)),
                "Current50778 specialization source did not install.");
        }
        Require(f.Services.Effects.TryQualifyUnmodifiedSpellSource(f.Runtime.KnownState(f.Owner), out var qualification,
            out var reason, f.World.ReadCombatAttributes(f.Owner)), "Whirlwind source qualification failed: " + reason);
        var definition = f.Services.Definitions.Get(skill, 1)!;
        definition = definition with { RegisteredFormulaSelection = new(skill, 1, definition.Kind, 1, 1, qualification!.Formula) };
        Require(f.Services.Timing.TryCreateQualified(f.Profile, new byte[32], definition, new(1, 1, 1000, 0, 100, 0, 0),
            f.Cache, .5f, .5f, new(0, 0, 10, "Canonical self-root scene fixture"), out var timing, out reason),
            "Whirlwind scene timing failed: " + reason);
        Require(PlayerSkillExecutionAdapter.TryAttachSelf(f.World, f.Player, f.Services, qualification,
            timing! with { ControlQualification = CandidatePlayerSkillControlClassification.Resolve(definition) },
            out var executable, out reason), "Whirlwind production self adapter failed: " + reason);
        Require(f.World.TryBeginPlayerCenteredSkill(f.Player, executable!, () => new(true), out _) is null
            && f.World.DispatchPlayerTargetSkills() == 1, "Whirlwind did not commit its actual self root.");
        var before = f.Targets.Select(target => f.Actor(target.ActorId).CurrentHp).ToArray();
        f.Step(TimeSpan.FromMilliseconds(310));
        Require(f.Targets.Take(2).Select((target, index) => f.Actor(target.ActorId).CurrentHp < before[index]).All(value => value)
            && f.Actor(f.Targets[2].ActorId).CurrentHp == before[2],
            "Whirlwind periodic graph missed a near victim or hit an out-of-range victim.");
        var periodicSkill = skill == 51506 ? 51107 : 51520;
        var effects = (f.World.Snapshot().PlayerEffectDamageEvents ?? []).Where(item => item.Source == f.Player
            && item.Presentation.EffectId == periodicSkill).Select(item => MeleeAttributeResultPackets.Parse(
                EffectDamagePackets.CommittedHp(item.Source.ActorId, item.TargetActorId, item.HealthChange, item.Presentation)[2..])).ToArray();
        Require(f.Targets.Take(2).All(target => effects.Any(item => item.SourceActorId == f.Player.ActorId
            && item.TargetActorId == target.ActorId && item.Field40 == periodicSkill
            && item.AttributeKey == ActorStatePackets.CurrentHpProperty && item.RawValues.Any(value => value < 0))),
            "Whirlwind committed HP omitted its exact public S45144 periodic identity.");
        if (skill == 51511)
            Require(f.Targets.Take(2).All(target => f.Runtime.Snapshot(target).Any(effect => effect.Definition.EffectId == 51585)),
                "Specialized periodic damage omitted the current51585 recipient root.");
        var newborn = f.World.SpawnTemporaryBiology(f.Player, f.Prototype, 1, _ => { }).Single();
        var newbornHp = newborn.CurrentHp;
        f.Step(TimeSpan.FromMilliseconds(310));
        Require(f.Actor(newborn.ActorId).CurrentHp < newbornHp, "A periodic area failed to discover a target born after the cast.");
        var firstHp = f.Actor(f.Targets[0].ActorId).CurrentHp;
        // Exercise expiry under actual regular scene frames. The existing
        // clock deliberately reschedules late periodic budgets from dispatch
        // time; that separate late-frame policy is not asserted here.
        for (var tick = 0; tick < 70; tick++) f.Step(TimeSpan.FromMilliseconds(100));
        var stoppedHp = f.Actor(f.Targets[0].ActorId).CurrentHp;
        f.Step(TimeSpan.FromSeconds(1));
        Require(stoppedHp <= firstHp && f.Actor(f.Targets[0].ActorId).CurrentHp == stoppedHp
            && f.Runtime.Snapshot(f.Owner).All(effect => effect.Definition.EffectId != skill),
            "Expired action root left its periodic damage loop running: "
                + $"firstHp={firstHp}; stoppedHp={stoppedHp}; finalHp={f.Actor(f.Targets[0].ActorId).CurrentHp}; at={f.At}; "
                + "owner=" + string.Join(',', f.Runtime.Snapshot(f.Owner).Select(effect => $"{effect.Definition.EffectId}@{effect.ExpiresAt}"))
                + "; faults=" + string.Join(';', f.World.ReadCombatEffectFaults().Select(fault => fault.Reason)));
        Require(f.World.ReadPlayerTargetSkillFaults().Count == 0 && f.World.ReadCombatEffectFaults().Count == 0,
            "Whirlwind actual periodic graph faulted: " + string.Join(';', f.World.ReadCombatEffectFaults().Select(fault => fault.Reason)));
        Console.WriteLine($"Whirlwind scene{skill}: production self root, near/far damage, new birth, recipient root and expiry passed.");
    }

    private static void VerifyScytheSummonScene(ClientResourceCatalog resources)
    {
        var f = new SceneFixture(resources, profession: 2048);
        var monsters = new ClientMonsterSkillCatalog(resources);
        _ = new ZoneSceneDefinition(f.World, new(), new Dictionary<uint, ZoneScenePresentation>(), 0, 0, [], monsters.GetSceneProfile);
        var family = new ClientSummonSelectionCatalog(resources).Family(2048)!;
        foreach (var choice in family.Effects.Take(3))
            Require(f.World.TryCommitCombatEffectState(f.Runtime.PrepareSummonSelection(f.Owner, family, choice, 0, f.At)),
                "Current summon selection did not commit: " + choice);
        var summon = f.Runtime.PrepareBatch([new(52503, f.Owner, f.Owner, 1, 1, 1000)], f.At);
        Require(summon.Result.Accepted && f.World.TryCommitCombatEffectState(summon),
            "Canonical52503 failed its sourced summon preparation: " + summon.Result.Reason);
        f.Step(TimeSpan.FromMilliseconds(100));
        var pets = f.World.Snapshot().Actors.Where(actor => actor.OwnerActorId == f.Player.ActorId && actor.IsAlive).ToArray();
        Require(pets.Select(pet => pet.BiologyId).Order().SequenceEqual(new uint[] { 38807, 38808, 38809 }),
            "Current three selections did not produce distinct sourced templates.");
        var before = f.Targets.Select(target => f.Actor(target.ActorId).CurrentHp).ToArray();
        f.World.SetPlayerSummonTarget(f.Player, f.Targets[0].ActorId);
        for (var tick = 0; tick < 500; tick++)
        {
            f.Step(TimeSpan.FromMilliseconds(100));
            _ = f.World.DispatchOwnedSummonSkills();
        }
        var events = f.World.Snapshot().MonsterSkillEvents;
        foreach (var skill in new ushort[] { 51338, 51340 })
        {
            var casts = events.Where(item => item.Action.Definition.SkillId == skill).ToArray();
            Require(casts.Any(item => item.Kind == SceneOrdinaryCombatEventKind.Started)
                && casts.Where(item => item.Kind == SceneOrdinaryCombatEventKind.CutCommitted)
                    .Select(item => item.Target.ActorId).Distinct().Count() >= 2,
                "Owned timed self-centered skill did not run or hit both near victims: " + skill);
        }
        Require(f.Actor(f.Targets[0].ActorId).CurrentHp < before[0]
            && f.Actor(f.Targets[1].ActorId).CurrentHp < before[1] && f.Actor(f.Targets[2].ActorId).CurrentHp == before[2],
            "Owned self-centered damage lost its near/far geometry.");
        Require(events.Any(item => item.Action.Definition.SkillId == 51339 && item.Kind == SceneOrdinaryCombatEventKind.CutCommitted),
            "Guardian51339 remained blocked by its taunt command.");
        Require(f.World.ReadCombatEffectFaults().Count == 0,
            "Owned summon scene effect fault: " + string.Join(';', f.World.ReadCombatEffectFaults().Select(fault => fault.Reason)));
        Console.WriteLine("Scythe scene: current choices/births, guardian charge and timed51338/51340 self-centered near/far damage passed.");
    }

    private sealed class SceneFixture
    {
        internal readonly AutomaticCombatTestData.Clock Clock = new(useVirtualUtc: true);
        internal readonly SharedSceneInstance World;
        internal readonly PlayerTargetSkillServices Services;
        internal readonly ScenePlayerLease Player;
        internal readonly CandidateCombatEffectRuntime Runtime;
        internal readonly CharacterInitialProfile Profile;
        internal readonly PlayerOffensiveCacheSnapshot Cache;
        internal readonly LocalScenePlacement Prototype;
        internal readonly CombatEffectEntity[] Targets;
        internal CombatEffectEntity Owner => new(Player.ActorId, Player.Token);
        internal TimeSpan At => World.Snapshot().Elapsed;
        internal SharedSceneActor Actor(uint id)
        {
            var snapshot = World.Snapshot();
            return snapshot.Actors.Concat(snapshot.RetiredBiology ?? []).Single(actor => actor.ActorId == id);
        }
        internal SceneFixture(ClientResourceCatalog resources, bool ai = false, uint profession = 4,
            CharacterInitialProfile? initialProfile = null, bool initializeRoad = false, uint? weaponItem = null, bool registerPeerFirst = false)
        {
            Services = new(new(resources), new(resources), new(resources), new(resources), new(resources));
            var items = new ClientItemCatalog(new(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256), resources);
            var strengthening = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, new(resources));
            var initial = initialProfile ?? CharacterInitialProfile.Create(profession);
            if (initializeRoad) initial = strengthening.InitializeAdventureRoad(initial);
            var inventory = new InventorySnapshot([new(0, 30), new(1, 32, InventoryContainerKind.Equipment)],
                weaponItem is { } item ? [new(1, 1, 1, 5, item, 1, 100, Field58: 100)] : []);
            Profile = strengthening.Rebuild(initial, inventory).Profile;
            if (weaponItem is not null)
            {
                var weapons = new ClientMainWeaponCatalog(resources, new ClientMainWeaponStrengtheningAdapter(resources, items.GetItem));
                Require(weapons.TryCreate(Profile, inventory, out Weapon, out var weaponReason), "Scene main weapon failed: " + weaponReason);
            }
            Require(PlayerOffensiveCacheSnapshot.TryCreate(Profile, out var cache), "Scene fixture source cache missing.");
            Cache = cache!;
            var source = new CandidateBiologyCombatDefinition(40323, 10, false, 0, false, 0, false,
                "40323", 0, "synthetic", "synthetic", "synthetic", "synthetic", []);
            var combat = new SceneBiologyPlayerCombatProfile(new(1, 1, 0, 0), 0, false, 40323, "synthetic")
                { TemplateAttributes = new(source, 1, 0, 0, 100, 0, 0, 0) };
            Prototype = new(1, 40323, new(12, 10), IsOffensiveTarget: true, InitialMaxHp: 10000000,
                InitialLevel: 1, BodyRadius: .5f, DeathCleanupProfile: new(false),
                CombatClassification: SceneBiologyCombatClassification.Create(AutomaticCombatTestData.Definition()),
                TargetTemplateAttribute: Services.Effects.BiologyAttributes.Get(40323).Definition)
            { TargetCombatProfile = combat };
            var positions = ai ? new ScenePoint[] { new(10, 10) } : [new(12, 10), new(13, 11), new(45, 10)];
            var placements = positions.Select((position, index) => Prototype with { PlacementId = (uint)index + 1, Position = position,
                AiProfile = ai ? AutomaticCombatTestData.Ai with
                    { CandidateFlags = AutomaticCombatTestData.Ai.CandidateFlags with { DisableGuard = true } } : null }).ToArray();
            World = new(new("axe-scythe-scene-fixture"), placements, Clock, combatRandom: new SceneRandom(),
                collision: new(new(0, 0, 128, 128, 0x40, new byte[128 * 128])));
            World.UseScheduledSnapshots();
            if (registerPeerFirst) EarlierPeer = Register(2, new(40, 40));
            Player = Register(1, ai ? new(6, 10) : new(10, 10));
            Require(PlayerSkillExecutionAdapter.TryPrepareRuntime(World, Player, Services, out var runtime, out _)
                && World.RegisterPlayerProfession(Player, runtime!, profession)
                && World.RegisterPlayerEquipmentEffects(Player, runtime!), "Scene fixture runtime/profession missing.");
            Runtime = runtime!;
            Targets = World.Snapshot().Actors.Where(actor => actor.Kind == SceneActorKind.Biology).OrderBy(actor => actor.PlacementId)
                .Select(actor => Runtime.RegisteredOwners.Single(owner => owner.ActorId == actor.ActorId)).ToArray();
        }
        internal readonly MainWeaponCombatCapability? Weapon;
        internal readonly ScenePlayerLease? EarlierPeer;
        internal ScenePlayerLease Register(uint id, ScenePoint position)
        {
            var core = PlayerCombatAttributeCore.FromProfile(Profile);
            var authority = ScenePlayerCombatAuthority.BufferedRuntimeAttributes(_ => { }, () => { });
            var lease = World.RegisterPlayer(id, id, position, Profile.CurrentHp, Profile.MaxHp, Profile.Level,
                core.Defensive, authority, core.Offensive, movementSpeed: Profile.DerivedField64 / 100f, attributeProfile: Profile);
            Require(World.ReadCombatAttributes(new(lease.ActorId, lease.Token))?.Core is { MainSkillAttack: > 0, PanelProfile.AttributeBuildPlan: not null },
                "Scene fixture did not compile its complete current baseline/source plan.");
            return lease;
        }
        internal void Step(TimeSpan duration) { Clock.Advance(duration); World.AdvanceScheduledFrame(); }
    }
    private sealed class SceneRandom : ICandidateOrdinaryMeleeRandom { public int Next(int bound) => 0; }
}
