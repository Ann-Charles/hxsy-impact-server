using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence.ClientData;

internal static class ScytheExpertSourceRemovalTests
{
    public static void Run(ClientResourceCatalog resources)
    {
        var experts = new ClientWeaponExpertCatalog(resources);
        var projections = new ClientWeaponExpertEffectCatalog(resources);
        var baseProfile = CharacterInitialProfile.Create(2048) with { Level = 85,
            Provenance = PlayerEquipmentAttributeBaseline.LevelGrowthProfileProvenance };
        foreach (short branch in new short[] { 0, 1 })
        foreach (ushort level in new ushort[] { 1, 30, 60, 89 })
        {
            var state = experts.Initialize(85, 2048, baseProfile.WeaponExpert);
            state = state.Replace(2048, branch, state.Weapons[2048][branch] with { Level = level }) with { SelectedBranch = branch };
            var projected = projections.Project(baseProfile with { WeaponExpert = state }, new(1, PlayerAttributeMacroFactory.QualifiedDefinitions));
            Require(projected.GrantedSkills.Contains(branch == 0 ? (ushort)52510 : (ushort)52511), "Current expert grant absent.");
            Require(projected.Sources.SelectMany(source => source.Contributions)
                .Any(row => row.Definition.Id == $"passive.root-effect.{(branch == 0 ? 50894 : 50901)}"), "Source removal lifecycle absent.");
            Console.WriteLine($"SCYTHE GRANTS branch={branch} level={level} grants={string.Join(',', projected.GrantedSkills.Order())} swaps={string.Join(',', projected.SwappedSkills.OrderBy(pair => pair.Key).Select(pair => $"{pair.Key}->{pair.Value}"))}");
        }
        foreach (short branch in new short[] { 0, 1 })
        foreach (uint oldRoot in new uint[] { 52503, 52512, 51336 }) VerifyScene(resources, branch, oldRoot);
    }

    private static void VerifyScene(ClientResourceCatalog resources, short branch, uint oldRoot)
    {
        var clock = new Clock();
        var services = new PlayerTargetSkillServices(new(resources), new(resources), new(resources), new(resources), new(resources));
        var items = new ClientItemCatalog(new(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256), resources);
        var strengthening = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, new(resources));
        var inventory = new InventorySnapshot([new(1, 32, InventoryContainerKind.Equipment)],
            [new(1, 1, 1, 5, 15382, 1, 100, Field58: 100)]);
        var baseline = strengthening.Rebuild(CharacterInitialProfile.Create(2048) with { Level = 85,
            Provenance = PlayerEquipmentAttributeBaseline.LevelGrowthProfileProvenance }, inventory).Profile;
        var experts = new ClientWeaponExpertCatalog(resources);
        var state = experts.Initialize(85, 2048, baseline.WeaponExpert) with { SelectedBranch = branch };
        var active = strengthening.Rebuild(baseline with { WeaponExpert = state }, inventory).Profile;
        var projected = new ClientWeaponExpertEffectCatalog(resources).Project(active, new(1, PlayerAttributeMacroFactory.QualifiedDefinitions));
        var root = branch == 0 ? 50894u : 50901u;
        var canonical = services.Effects.Programs.Get(root).Program!;
        Require(canonical.Gaps.Count != 0 && canonical.PassiveSourceLifecycle is { Gaps.Count: 0 } cleanup
            && cleanup.Definition.SourceSha256 == canonical.Definition.SourceSha256
            && cleanup.Once is [CandidateEffectRemoveCommand command]
            && command.EffectIds.SequenceEqual(new uint[] { 52503, 52512, 51336 }),
            "Source lifecycle dropped raw removal IDs or silently qualified ordinary2301.");
        var world = new SharedSceneInstance(new($"scythe-expert-removal-{branch}-{oldRoot}"), [], clock,
            combatRandom: new FixedRandom(), collision: new(new(0, 0, 128, 128, 0x40, new byte[128 * 128])));
        world.UseScheduledSnapshots();
        var monsters = new ClientMonsterSkillCatalog(resources);
        var scene = new ZoneSceneDefinition(world, new(), new Dictionary<uint, ZoneScenePresentation>(), 0, 0, [], monsters.GetSceneProfile);
        var first = Register(1, new(10, 10)); var other = Register(2, new(30, 30));
        Require(PlayerSkillExecutionAdapter.TryPrepareRuntime(world, first, services, out var selectedRuntime, out _), "Runtime selection failed.");
        var runtime = selectedRuntime!;
        var self = new CombatEffectEntity(first.ActorId, first.Token);
        var peer = new CombatEffectEntity(other.ActorId, other.Token);
        Require(world.TryPrepareSpellParticipants(peer, runtime, out _) && world.RegisterPlayerProfession(first, runtime, 2048)
            && world.RegisterPlayerProfession(other, runtime, 2048) && world.RegisterPlayerEquipmentEffects(first, runtime), "Source participants missing.");
        var family = new ClientSummonSelectionCatalog(resources).Family(2048)!;
        foreach (var owner in new[] { self, peer })
        foreach (var choice in family.Effects.Take(3))
            Require(world.TryCommitCombatEffectState(runtime.PrepareSummonSelection(owner, family, choice, 0, At())), "Pet choices failed.");
        Summon(self); Summon(peer); Step();
        Require(Pets(first) == 3 && Pets(other) == 3, "Actual old summon fixture did not produce two separate three-pet owners.");
        Install(active); SettleSource();
        Console.WriteLine($"SCYTHE ADMISSION branch={branch} old={oldRoot} selfRoots={string.Join(',', runtime.Snapshot(self).Select(instance => instance.Definition.EffectId))} peerRoots={string.Join(',', runtime.Snapshot(peer).Select(instance => instance.Definition.EffectId))} pets={Pets(first)}/{Pets(other)} faults={string.Join(';', world.ReadCombatEffectFaults().Select(fault => fault.Reason))}");
        Require(runtime.Snapshot(self).Any(instance => instance.Definition.EffectId == root)
            && runtime.Snapshot(self).All(instance => instance.Definition.EffectId != oldRoot)
            && Pets(first) == 0 && Pets(other) == 3 && runtime.Snapshot(peer).Any(instance => instance.Definition.EffectId == oldRoot),
            "Expert admission did not clear its old source/pets or deleted another owner.");
        var admitted = runtime.Snapshot(self).Single(instance => instance.Definition.EffectId == root).InstanceId;
        Summon(self); Step();
        Install(active); SettleSource();
        Require(Pets(first) == 3 && Pets(other) == 3
            && runtime.Snapshot(self).Single(instance => instance.Definition.EffectId == root).InstanceId == admitted,
            "An unchanged passive source replayed removal or replaced its lifetime.");
        // One representative old root per branch exercises the new legal
        // active skill through real timing/adapter/scene commits after admission.
        if (oldRoot == 52503) CastGrantedSkill();
        Install(baseline); SettleSource();
        Require(runtime.Snapshot(self).All(instance => instance.Definition.EffectId != root)
            && Pets(first) == 3 && Pets(other) == 3, "Withdrawal replayed admission cleanup or removed independent later summons.");
        Install(active); SettleSource();
        Require(Pets(first) == 0 && Pets(other) == 3, "A newly admitted source did not clear only its own summon state.");
        Require(world.ReadCombatEffectFaults().Count == 0 && world.ReadPlayerTargetSkillFaults().Count == 0,
            "Expert source scene faulted: " + string.Join(';', world.ReadCombatEffectFaults().Select(fault => fault.Reason)));
        Console.WriteLine($"SCYTHE CLEANUP branch={branch} oldRoot={oldRoot}: real source/pets removed, peer retained, repeat/withdraw/readmit passed.");

        ScenePlayerLease Register(uint id, ScenePoint position)
        {
            var core = PlayerCombatAttributeCore.FromProfile(baseline);
            return world.RegisterPlayer(id, id, position, baseline.CurrentHp, baseline.MaxHp, baseline.Level,
                core.Defensive, ScenePlayerCombatAuthority.BufferedRuntimeAttributes(_ => { }, () => { }), core.Offensive,
                movementSpeed: CandidatePlayerMovement.Speed(baseline.DerivedField64 * .01f, 0), attributeProfile: baseline);
        }
        TimeSpan At() => world.Snapshot().Elapsed;
        int Pets(ScenePlayerLease owner) => world.Snapshot().Actors.Count(actor => actor.OwnerActorId == owner.ActorId && actor.IsAlive);
        void Step() { clock.Advance(TimeSpan.FromMilliseconds(100)); world.AdvanceScheduledFrame(); }
        // Source admission runs after world-effect retirement in the frame;
        // the next real frame retires actors whose exact source was removed.
        void SettleSource() { Step(); Step(); }
        void Summon(CombatEffectEntity owner)
        {
            var proposal = runtime.PrepareBatch([new(oldRoot, owner, owner, 1, 1, 1000)], At());
            Require(proposal.Result.Accepted && world.TryCommitCombatEffectState(proposal), "Old source summon failed: " + proposal.Result.Reason);
        }
        void Install(CharacterInitialProfile profile)
        {
            Require(world.TryCommitPlayerMemoryEquipment(first, (_, _, scope) =>
            {
                var proposed = profile with { CurrentHp = scope.ProjectCurrentHp(profile) };
                scope.Commit(proposed, () => { });
                return new ScenePersistedHealth<bool>(true, proposed.CurrentHp, proposed.MaxHp, proposed);
            }, out _), "Committed expert profile installation failed.");
        }
        void CastGrantedSkill()
        {
            ushort skill = branch == 0 ? (ushort)52510 : (ushort)52511;
            Require(projected.GrantedSkills.Contains(skill), "A skill not granted by this specialization was selected.");
            var biology = new ClientSceneCatalog(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256).GetBiologyDefinition(47941);
            var actor = scene.SpawnTemporaryBiology(first, biology, 1).Single();
            Require(world.ObservePlayerMovement(first, new(actor.Position.X - 2, actor.Position.Y))?.Accepted == true, "Skill geometry setup failed.");
            Require(world.TryGetBiologyCombatTarget(first, actor.ActorId, out var target), "Real skill target unavailable.");
            var targets = scene.CombatProfiles.ToDictionary(pair => pair.Key, pair => pair.Value.Attributes);
            var weapons = new ClientMainWeaponCatalog(resources, new ClientMainWeaponStrengtheningAdapter(resources, items.GetItem));
            Require(weapons.TryCreate(active, inventory, out var weapon, out var reason), "Active main weapon failed: " + reason);
            Require(services.Effects.TryQualifyUnmodifiedSpellSource(runtime.KnownState(self), out var qualification,
                out reason, world.ReadCombatAttributes(self)), "Active source qualification failed: " + reason);
            var definition = services.Definitions.Get(skill, 1)!;
            definition = definition with { RegisteredFormulaSelection = new(skill, 1, definition.Kind, 1, definition.FormulaKey, qualification!.Formula) };
            Require(ClientPlayerSkillTimingCatalog.TryReadCastGateTenths(definition, out var gate, out reason), "Active cast gate failed: " + reason);
            Require(services.Timing.TryCreateQualified(weapon!, new byte[32], definition, .5f, .5f,
                new(0, 0, gate, "Current expert source/active skill fixture"), out var timing, out reason), "Active timing failed: " + reason);
            var prepared = timing! with { ControlQualification = CandidatePlayerSkillControlClassification.Resolve(definition) };
            ScenePlayerTargetSkillProfile? executable;
            var attached = definition.IsSelfEffectCast
                ? PlayerSkillExecutionAdapter.TryAttachSelf(world, first, services, qualification!, prepared, out executable, out reason)
                : PlayerSkillExecutionAdapter.TryAttach(world, first, services, weapon!, qualification!, targets, prepared, out executable, out reason);
            Require(attached, "Granted skill production attachment failed: " + reason);
            ScenePlayerTargetSkillPlan? plan;
            var error = definition.TargetMode == 4
                ? world.TryBeginPlayerTargetSkill(first, target!, targets[47941], executable!, () => new(true), out plan)
                : world.TryBeginPlayerCenteredSkill(first, executable!, () => new(true), out plan);
            Require(error is null, "Granted skill refused: " + error);
            for (var tick = 0; tick < 60; tick++) { Step(); world.DispatchPlayerTargetSkills(); }
            var cuts = (world.Snapshot().PlayerSkillEvents ?? []).Where(item => item.Plan.CastId == plan!.CastId
                && item.Kind == SceneOrdinaryCombatEventKind.CutCommitted).ToArray();
            Require(cuts.Length > 0 && (definition.TargetMode == 4
                    ? cuts.Any(item => item.PresentationAmount > 0 && item.HealthChange?.ActualDamage > 0)
                    : runtime.Snapshot(self).Any(instance => definition.EffectIds.Contains(instance.Definition.EffectId))),
                "Granted skill had no committed primary damage/self effect.");
            Console.WriteLine($"SCYTHE ACTIVE skill={skill} mode={definition.TargetMode} cuts={cuts.Length} passed.");
        }
    }
    private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    private sealed class FixedRandom : ICandidateOrdinaryMeleeRandom { public int Next(int bound) => 0; }
    private sealed class Clock : TimeProvider
    {
        private long ticks;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => ticks;
        public void Advance(TimeSpan duration) => ticks += duration.Ticks;
    }
}
