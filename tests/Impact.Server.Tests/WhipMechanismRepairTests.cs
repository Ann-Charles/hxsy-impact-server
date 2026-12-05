using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static class WhipMechanismRepairTests
{
    internal static void Run()
    {
        // Native 110440 recorded the GM preparation at +18ms and the real
        // heal at +474ms. Net HP is negative although recovery committed.
        var recovery = FiveServiceLiveProtocolTests.WhipHealingEvidence(2866,
            [ActorStatePackets.CurrentHpDelta(2866, -12479), ActorStatePackets.CurrentHpDelta(2866, 771),
                HealingPackets.HpRecovery(2866, 771), ActorStatePackets.CurrentHpDelta(2867, 1000), HealingPackets.HpRecovery(2867, 1000)]);
        Require(recovery == (-11708L, 771L, 771L), "Preparatory HP loss hid a real committed heal or another actor contaminated it.");
        var presentationOnly = FiveServiceLiveProtocolTests.WhipHealingEvidence(2866, [HealingPackets.HpRecovery(2866, 771)]);
        Require(presentationOnly.Positive == 0 && presentationOnly.Presented == 771,
            "A recovery number was treated as a committed HP increase.");
        var resources = new ClientResourceCatalog(ClientResourceIdentity.DatabasePath(Directory.GetCurrentDirectory()),
            ClientResourceIdentity.GameSha256, ClientResourceIdentity.PackageIndexSha256);
        var effects = new ClientCombatEffectCatalog(resources);
        var programs = new ClientCombatEffectProgramCatalog(effects, new(resources));
        var burst = programs.Get(121004).Program!;
        Require(burst.Forms.Any(form => form.Form == 8)
            && burst.Once.OfType<CandidateEffectBloodEnergyCommand>().Single().Delta == -1
            && !FiveServiceLiveProtocolTests.WhipBurstNeedsPublishedForm([burst], 1)
            && FiveServiceLiveProtocolTests.WhipBurstNeedsPublishedForm([burst], 2),
            "Current burst first-debit exhaustion was confused with an observable active form.");
        var factory = new PlayerAttributeFactory(1, PlayerAttributeMacroFactory.QualifiedDefinitions);
        var items = new ClientItemCatalog(new(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256), resources);
        var strengthening = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, new(resources));
        var profile = strengthening.InitializeAdventureRoad(CharacterInitialProfile.Create(131072) with
        {
            Level = 85, EquipmentAttributeBaseline = null,
            Provenance = PlayerEquipmentAttributeBaseline.LevelGrowthProfileProvenance
        });
        var inventory = new InventorySnapshot([new(0, 30), new(1, 32, InventoryContainerKind.Equipment)],
            [new(1, 1, 1, 5, 23621, 1, 100, Field58: 100)]);
        var builtProfile = strengthening.Rebuild(profile, inventory).Profile;
        var compiled = builtProfile.AttributeBuildPlan!.CreateFactory(1).ReadSnapshot(DateTimeOffset.UtcNow);
        var encouragement = new ClientSkillCatalog(resources).GetByClientId(52559)!;
        Require(encouragement.Source!.RawFields[62] == "121009"
            && FiveServiceLiveProtocolTests.WhipEffectiveRoots(encouragement, compiled).SequenceEqual(new uint[] { 121030 })
            && compiled.Totals.Where(total => total.Definition.Id.StartsWith("skill.effect-replacement.", StringComparison.Ordinal))
                .SelectMany(total => total.Sources).Any(contribution => contribution.Source.Instance == "adventure-road/131072/40"),
            "Whip encouragement expected roots omitted the qualified main-weapon center replacement.");
        var burstSkill = new ClientSkillCatalog(resources).GetByClientId(52554)!;
        var effectiveBurst = FiveServiceLiveProtocolTests.WhipEffectiveRoots(burstSkill, compiled);
        Require(effectiveBurst.SequenceEqual(new uint[] { 121028 })
            && !FiveServiceLiveProtocolTests.WhipBurstNeedsPublishedForm([programs.Get(effectiveBurst.Single()).Program!], 1)
            && FiveServiceLiveProtocolTests.WhipBurstNeedsPublishedForm([programs.Get(effectiveBurst.Single()).Program!], 2),
            "Current main-weapon burst replacement lost its first-debit boundary.");
        var macro = effects.Get(121030).Definition!;
        var hp = macro.Macros.Single(m => m.Kind == 2002);
        Require(programs.Get(macro.EffectId).Program is { Gaps.Count: 0 },
            "Whip encouragement still fails full program compilation.");
        var projection = PlayerAttributeMacroFactory.Project(macro with { Macros = [hp] },
            new(AttributeSourceKind.Buff, "hp-rate-test"), factory);
        Require(projection.Complete && projection.Contributions.Single().Value == 1
            && projection.Contributions.Single().Definition.Id == "basic.rate.hp", "Current HP-rate input was not mapped.");
        var bad = hp with { Command = new(2002, new decimal[] { 1, 1, 0, 0, 0, 0 }) };
        Require(!PlayerAttributeMacroFactory.Project(macro with { Macros = [bad] },
            new(AttributeSourceKind.Buff, "hp-rate-test"), factory).Complete, "Unknown HP-rate control was silently ignored.");
        Require(ScenePlayerTargetSkillAreaPolicy.ContainsLine(new(1, 1), new(1, 1), new(1, 1), 5, 7, .5f)
            && !ScenePlayerTargetSkillAreaPolicy.ContainsLine(new(1, 1), new(1, 1), new(2, 1), 5, 7, .5f),
            "Degenerate line failed body overlap or invented a direction.");
        Require(CandidateLinearSkillGeometry.TryContact(new(1, 1), new(1, 1), new(1, 1), 5, 7, 0, out var zeroDistance)
            && zeroDistance == 0
            && CandidateLinearSkillGeometry.TryContact(new(1, 1), new(1, 1), new(1.5f, 1), 5, 7, .5f, out var bodyDistance)
            && bodyDistance == 0
            && !CandidateLinearSkillGeometry.TryContact(new(1, 1), new(1, 1), new(float.BitIncrement(1.5f), 1), 5, 7, .5f, out _)
            && !CandidateLinearSkillGeometry.TryContact(new(1, 1), new(1, 1), new(2, 1), 5, 7, 0, out _),
            "Shared zero-direction contact rejected an overlapping body, added tolerance, or expanded width/range into a circle.");
        Require(!CandidateLinearSkillGeometry.TryContact(new(1, 1), new(1, 1), new(1, 1), 0, 7, 0, out _)
            && !CandidateLinearSkillGeometry.TryContact(new(1, 1), new(1, 1), new(1, 1), 5, 0, 0, out _)
            && !CandidateLinearSkillGeometry.TryContact(new(1, 1), new(1, 1), new(1, 1), 5, 7, -1, out _)
            && !CandidateLinearSkillGeometry.TryContact(new(float.NaN, 1), new(1, 1), new(1, 1), 5, 7, 0, out _)
            && !CandidateLinearSkillGeometry.TryContact(new(1, 1), new(1, 1), new(1, 1), float.PositiveInfinity, 7, 0, out _),
            "Zero-direction contact bypassed shared finite/positive geometry qualification.");
        Require(CandidateLinearSkillGeometry.TryContact(new(1, 1), new(2, 1), new(4, 2), 2, 7, 0, out var forwardDistance)
            && forwardDistance == 3
            && !CandidateLinearSkillGeometry.TryContact(new(1, 1), new(2, 1), new(4, float.BitIncrement(2)), 2, 7, 0, out _)
            && !CandidateLinearSkillGeometry.TryContact(new(1, 1), new(2, 1), new(0, 1), 2, 7, 0, out _)
            && !CandidateLinearSkillGeometry.TryContact(new(1, 1), new(2, 1), new(9, 1), 2, 7, 0, out _),
            "Nonzero-direction rectangle or forward contact distance changed.");
        var cone = new ScenePlayerTargetSkillAreaPolicy(90, new Dictionary<uint, CandidatePlayerMeleeTarget>(), _ => true,
            "Current degenerate aim reproduction") { ShapeMode = 16, ForwardRange = 7 };
        Require(cone.Contains(new(1, 1), new(1, 1), new(1, 1), .5f)
            && !cone.Contains(new(1, 1), new(1, 1), new(2, 1), .5f),
            "Degenerate cone failed body overlap or invented a direction.");
        var grants = new HashSet<ushort>(); var swaps = new Dictionary<ushort, ushort>();
        var drinking = effects.Get(50487).Definition!;
        foreach (var grant in drinking.Macros)
            ClientPassiveSkillGrants.Accumulate(grant, effects.HasCurrentSpell, grants, swaps);
        Require(grants.SetEquals([(ushort)53000]) && swaps.Count == 1 && swaps[52553] == 53000,
            "Current drinking passive did not legally replace the blood-soul ability.");
        VerifyGrantBoundaries(resources, builtProfile);
        VerifyBloodRefundClock(resources, programs, builtProfile);
        WhipRefundLateDispatchTests.Run(resources);
        SelfSpellHitSourceTests.Run(resources);

        var self = new CombatEffectEntity(1, Guid.NewGuid());
        var runtime = new CandidateCombatEffectRuntime(programs.Get, (_, _, _) => null, _ => 0, (_, _, _) => null);
        runtime.RegisterOwner(self, SceneKnownEnchantState.KnownEmpty, CandidateEffectControlSnapshot.KnownEmpty);
        IReadOnlyDictionary<uint, ushort> desired = new Dictionary<uint, ushort> { [113920] = 1 };
        var install = runtime.PreparePassiveRoots(self, desired, TimeSpan.Zero);
        Require(install.TryCommit(() => { }), "Passive graph install failed: " + install.Result.Reason);
        var root = runtime.Snapshot(self).Single(i => i.Definition.EffectId == 113920);
        var repeated = runtime.PreparePassiveRoots(self, desired, TimeSpan.FromSeconds(1));
        Require(repeated.TryCommit(() => { }) && repeated.Result.Transitions.Count == 0
            && runtime.Snapshot(self).Single(i => i.Definition.EffectId == 113920).InstanceId == root.InstanceId,
            "Unchanged passive sources repeated their Once graph.");
        var remove = runtime.PreparePassiveRoots(self, new Dictionary<uint, ushort>(), TimeSpan.FromSeconds(2));
        Require(remove.TryCommit(() => { }) && runtime.Snapshot(self).Count == 0,
            "Source withdrawal did not execute End and retire all tagged descendants: " + remove.Result.Reason);
        var again = runtime.PreparePassiveRoots(self, desired, TimeSpan.FromSeconds(3));
        Require(again.TryCommit(() => { }), "Passive readmission failed.");
        var replace = runtime.PrepareBatch([new(113920, self, self, 1, 1, 100)], TimeSpan.FromSeconds(4));
        Require(replace.TryCommit(() => { }), "Ordinary refresh fixture failed.");
        var withdraw = runtime.PreparePassiveRoots(self, new Dictionary<uint, ushort>(), TimeSpan.FromSeconds(5));
        Require(withdraw.TryCommit(() => { }) && runtime.Snapshot(self).Any(i => i.Definition.EffectId == 113920),
            "Passive withdrawal deleted an instance now owned by an ordinary refresh.");
        Console.WriteLine("PASS current HP-rate full program/mapping/unknown-control rejection, zero-distance line/cone body hit, legal drinking skill replacement, passive install/repeat/withdraw/origin takeover.");
    }

    private static void VerifyGrantBoundaries(ClientResourceCatalog resources, CharacterInitialProfile profile)
    {
        var expert = new ClientWeaponExpertCatalog(resources);
        var projections = new ClientWeaponExpertEffectCatalog(resources);
        var initial = expert.Initialize(profile.Level, profile.ClassMask, profile.WeaponExpert);
        ushort[] exclusive = [52560, 52992, 52561, 52884, 52885];
        foreach (var (branch, level, skill) in new (short Branch, ushort Level, ushort Skill)[]
        {
            (0, 1, 52560), (0, 59, 52560), (0, 60, 52992),
            (1, 1, 52561), (1, 29, 52561), (1, 30, 52884), (1, 59, 52884), (1, 60, 52885)
        })
        {
            var state = initial.Replace(profile.ClassMask, branch, initial.Weapons[profile.ClassMask][branch] with { Level = level })
                with { SelectedBranch = branch };
            var projected = projections.Project(profile with { WeaponExpert = state },
                new PlayerAttributeFactory(1, PlayerAttributeMacroFactory.QualifiedDefinitions));
            Require(projected.GrantedSkills.Intersect(exclusive).SequenceEqual([skill]),
                $"Current specialization native-grant expectation used the wrong threshold: branch={branch}; level={level}; expected={skill}.");
            Console.WriteLine($"EXPERT branch={branch} level={level} skill={skill}");
        }
        var observed = new Dictionary<ushort, ushort> { [52553] = 0, [53000] = 1 };
        var swaps = new Dictionary<ushort, ushort> { [52553] = 53000 };
        Require(FiveServiceLiveProtocolTests.WhipNativeGrantsReady(observed, [53000], swaps),
            "An explicitly disabled old native key prevented a completed replacement barrier.");
        observed[52553] = 1;
        Require(!FiveServiceLiveProtocolTests.WhipNativeGrantsReady(observed, [53000], swaps),
            "Native grant barrier admitted an active old replacement key.");
        observed[52553] = 0; observed[53000] = 0;
        Require(!FiveServiceLiveProtocolTests.WhipNativeGrantsReady(observed, [53000], swaps),
            "Native grant barrier admitted a zero-valued new key.");
        Require(FiveServiceLiveProtocolTests.WhipPerSkillValues("52561:52993,52994;52884:52995,52996", 52561)
                .SequenceEqual(new uint[] { 52993, 52994 })
            && FiveServiceLiveProtocolTests.WhipPerSkillValues("52561:52993,52994", 52552).Length == 0,
            "A later combo-child expectation contaminated its brand-preparation cast.");
    }

    // The real 53000 recovery graph selects these short-lived 3032 children.
    // Exercise their original duration/period through the scene-owned runtime,
    // not a direct-command projection or a synthetic replacement definition.
    private static void VerifyBloodRefundClock(ClientResourceCatalog resources, ClientCombatEffectProgramCatalog programs,
        CharacterInitialProfile profile)
    {
        (SharedSceneInstance Scene, CombatEffectEntity Self, CandidateCombatEffectRuntime Runtime, Clock Clock) Create(string key)
        {
            var clock = new Clock();
            var scene = new SharedSceneInstance(new(key), [], clock);
            Require(PlayerOffensiveCacheSnapshot.TryCreate(profile, out var cache), "Refund fixture attribute source unavailable.");
            var lease = scene.RegisterPlayer(1, 1, new(1, 1), 351, 351, level: profile.Level,
                offensiveCache: cache, attributeProfile: profile);
            var self = new CombatEffectEntity(lease.ActorId, lease.Token);
            var effects = new CurrentSkillEffectCatalog(resources);
            Require(scene.TrySelectCombatEffectRuntime(effects.GetRuntimeKey(SharedSceneInstance.OrdinarySpellRuntimePolicy),
                random => scene.CreateOrdinarySpellEffectRuntime(programs.Get, random), out var runtime)
                && scene.TryPrepareSpellParticipants(self, runtime!, out _)
                && scene.RegisterPlayerProfession(lease, runtime!, 131072), "Refund fixture scene owner unavailable.");
            return (scene, self, runtime!, clock);
        }
        var failures = new List<string>();
        for (var soul = 1; soul <= 5; soul++)
        {
            var (scene, self, runtime, clock) = Create($"whip-refund-{soul}-souls");
            var effectId = (uint)(121110 + soul);
            var program = programs.Get(effectId).Program!;
            Require(program.Gaps.Count == 0 && program.Definition.CandidatePeriodTenths == 1
                && program.Once.OfType<CandidateEffectBloodEnergyCommand>().Single().Delta == soul,
                "Current refund canonical source changed.");
            var proposal = runtime.PrepareBatch([new(effectId, self, self, 1, 1, 1)], TimeSpan.Zero);
            Require(proposal.Result.Accepted && scene.TryCommitCombatEffectState(proposal),
                "Current refund scene commit refused: " + proposal.Result.Reason);
            var immediate = runtime.ProfessionResource(self)!.BloodEnergy;
            clock.Advance(TimeSpan.FromMilliseconds(100));
            scene.Snapshot();
            var final = runtime.ProfessionResource(self)!.BloodEnergy;
            var active = runtime.Snapshot(self).Count;
            Console.WriteLine($"REFUND souls={soul} effect={effectId} once={immediate} after100ms={final} active={active} faults={scene.ReadCombatEffectFaults().Count}");
            if (immediate != soul || final != soul || active != 0 || scene.ReadCombatEffectFaults().Count != 0)
                failures.Add($"effect={effectId}: immediate={immediate}, final={final}, expected={soul}, active={active}");
        }
        Require(failures.Count == 0, "Current refund duplicated its short-lived resource command: " + string.Join("; ", failures));

        var longGrant = Create("whip-refund-long-grant-control");
        var periodicGrant = longGrant.Runtime.PrepareBatch([new(121111, longGrant.Self, longGrant.Self, 1, 1, 3)], TimeSpan.Zero);
        Require(longGrant.Scene.TryCommitCombatEffectState(periodicGrant), "Long periodic grant fixture refused.");
        for (var tick = 1; tick <= 3; tick++)
        {
            longGrant.Clock.Advance(TimeSpan.FromMilliseconds(100)); longGrant.Scene.Snapshot();
            Require(longGrant.Runtime.ProfessionResource(longGrant.Self)!.BloodEnergy == tick + 1,
                "The short-wrapper policy removed a real ongoing positive periodic grant.");
        }
        Require(longGrant.Runtime.Snapshot(longGrant.Self).Count == 0 && longGrant.Scene.ReadCombatEffectFaults().Count == 0,
            "Long periodic grant did not expire cleanly.");
        Console.WriteLine("REFUND control=long-positive duration=3 period=1 once=1 final=4 active=0");

        var drain = Create("whip-refund-negative-burst-control");
        var seed = drain.Runtime.PrepareBatch(Enumerable.Range(0, 10)
            .Select(_ => new CandidateCombatEffectApplication(121019, drain.Self, drain.Self, 1, 1, -1)), TimeSpan.Zero);
        Require(drain.Scene.TryCommitCombatEffectState(seed) && drain.Runtime.ProfessionResource(drain.Self)!.BloodEnergy == 10,
            "Negative periodic control resource preparation refused.");
        var draining = drain.Runtime.PrepareBatch([new(121028, drain.Self, drain.Self, 1, 1, -2)], TimeSpan.Zero);
        Require(drain.Scene.TryCommitCombatEffectState(draining)
            && drain.Runtime.ProfessionResource(drain.Self) is { BloodEnergy: 9, Forms: 128 }, "Current burst initial cost/form changed.");
        drain.Clock.Advance(TimeSpan.FromMilliseconds(1499)); drain.Scene.Snapshot();
        Require(drain.Runtime.ProfessionResource(drain.Self)!.BloodEnergy == 9, "Current burst drained before its real 15-tenths period.");
        drain.Clock.Advance(TimeSpan.FromMilliseconds(1)); drain.Scene.Snapshot();
        Require(drain.Runtime.ProfessionResource(drain.Self) is { BloodEnergy: 8, Forms: 128 }
            && drain.Scene.ReadCombatEffectFaults().Count == 0, "The short-positive wrapper policy removed a negative periodic debit.");
        Console.WriteLine("REFUND control=current-negative-burst once=9 at1499ms=9 at1500ms=8 form=128");
    }

    private sealed class Clock : TimeProvider
    {
        private long ticks;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => ticks;
        internal void Advance(TimeSpan duration) => ticks += duration.Ticks;
    }
    private static void Require(bool value, string reason) { if (!value) throw new InvalidOperationException(reason); }
}
