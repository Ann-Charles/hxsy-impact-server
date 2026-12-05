using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence.ClientData;

internal static partial class SelfSpellHitSourceTests
{
    internal static void Run(ClientResourceCatalog resources)
    {
        VerifyExecutableAttributeRejection(resources);
        VerifyCapabilitySelectionBoundaries(resources);
        VerifyCurrentFourProfessionQualification(resources);
        VerifyDualBladeRightSelfSource(resources);
        VerifyBurst(resources, withRoadSource: false);
        VerifyBurst(resources, withRoadSource: true);
        VerifyEmptyAndToggle(resources);
        VerifyTargetedControl(resources);
        VerifyActiveBurstTargetedControl(resources);
    }

    private static void VerifyExecutableAttributeRejection(ClientResourceCatalog resources)
    {
        var programs = new ClientCombatEffectProgramCatalog(new(resources), new(resources));
        Require(programs.Get(121034).Program is { Gaps.Count: 0 } pure
            && PlayerSkillExecutionAdapter.IsSelfSpellHitAttributeProgram(pure),
            "The real multi-attribute self rider lost its qualified pure-attribute shape.");
        foreach (var (kind, sourceId) in new (uint Kind, uint SourceId)[]
            { (2031, 122505), (2037, 51404), (2144, 53375), (2149, 53371), (3036, 53351) })
        {
            var source = programs.Get(sourceId).Program?.Definition
                ?? throw new InvalidOperationException($"Current executable macro source{sourceId} is unavailable.");
            var macro = source.Macros.First(item => item.Kind == kind);
            // Isolate the current raw macro so another command, event header,
            // or a nonzero period cannot accidentally make this test pass.
            // These local shape probes are never installed as runtime data.
            var isolated = programs.CommandFactory.Compile(source with
            {
                Kind = 1, PeriodTenths = 0, Macros = [macro], EventMacroSlots = [],
                EventKind = 0, EventProbability = 0
            });
            Require(isolated.Gaps.Count == 0 && isolated.BasicAttributes.Count == 1,
                $"The current macro{kind} probe did not reach the compiled attribute collection: {string.Join(';', isolated.Gaps)}.");
            Require(!PlayerSkillExecutionAdapter.IsSelfSpellHitAttributeProgram(isolated),
                $"Executable marker/resource macro{kind} was admitted as a pure self attribute rider.");
            Require(PlayerSkillExecutionAdapter.TrySelectSelfSpellHitAttributeSources([new(1, 52554, sourceId, -2)],
                _ => new(isolated.Definition, null), _ => throw new InvalidOperationException("Executable capability reached pure compilation."),
                programs.CommandFactory.Describe, out var pureHits, out var reason) && pureHits.Length == 0,
                $"Executable marker/resource macro{kind} acquired a veto over the unrelated self cast: {reason}");
        }
        Console.WriteLine("SELF2215 capability rejection: current2031/2037/2144/2149 execution markers and3036 resource clock cannot become attribute riders.");
    }

    private static void VerifyBurst(ClientResourceCatalog resources, bool withRoadSource)
    {
        var f = new Fixture(resources, withRoadSource);
        f.SeedBlood();
        var initial = f.Frame;
        Require(initial.Skills.EffectReplacements.GetValueOrDefault((ushort)52554) == 121028,
            "The real main weapon did not replace the burst root with121028.");
        Require(initial.Skills.HitEffects.Any(hit => hit.SpellGroup == 52554 && hit.EffectId == 121034) == withRoadSource,
            "The current Road source did not own precisely the self2215 hit.");
        if (withRoadSource)
            Require(new uint[] { 50486, 113920 }.All(id => initial.Totals.SelectMany(total => total.Sources)
                .Any(row => row.Source.Kind == AttributeSourceKind.Passive && row.EffectId == id)),
                "The complete source plan omitted a real selected Road source.");
        var executable = f.Prepare(52554, self: true);
        var commits = 0;
        var error = f.World.TryBeginPlayerCenteredSkill(f.Player, executable, () => { commits++; return new(true); }, out var plan);
        Require(error is null && plan is not null, "The actual self skill was refused: " + error);
        Require(!f.Roots.Contains(121034u), "A self hit was published at admission before its skill cut.");
        for (var tick = 0; tick < 300 && !f.HasCut(plan!); tick++) f.Step(10);
        Require(f.HasCut(plan!) && commits == 1, "The actual self cut failed or committed its resource callback repeatedly.");
        Require(f.Resource is { BloodEnergy: 4, Forms: 128 }
            && new uint[] { 121018, 121028 }.All(f.Roots.Contains),
            "The real replaced burst failed its one initial debit, source child or active form.");
        Require(f.Roots.Contains(121034u) == withRoadSource,
            $"The self2215 source did not participate in the committed burst: source={withRoadSource}; roots={string.Join(',', f.Roots)}.");
        var contributions = f.Frame.Totals.SelectMany(total => total.Sources).Where(row => row.EffectId == 121034).ToArray();
        if (withRoadSource)
        {
            var instance = f.Runtime.Snapshot(f.Self).Single(item => item.Definition.EffectId == 121034);
            Require(instance.Caster == f.Self && contributions.All(row => row.Source.Kind == AttributeSourceKind.Buff)
                && contributions.Any(row => row.SourceSlot == 1 && row.MacroKind == 2043 && row.Value == 10)
                && contributions.Any(row => row.SourceSlot == 2 && row.MacroKind == 2096 && row.Value == 5)
                && contributions.Any(row => row.SourceSlot == 3 && row.MacroKind == 2180 && row.Value == 100),
                "The exact self hit did not publish its current source/slot/kind attribute contributions.");
            var identity = instance.InstanceId;
            f.Step(100); f.World.DispatchPlayerTargetSkills();
            Require(commits == 1 && f.Resource.BloodEnergy == 4
                && f.Runtime.Snapshot(f.Self).Single(item => item.Definition.EffectId == 121034).InstanceId == identity,
                "Repeated dispatch replayed the self hit, its initial debit or the resource callback.");
        }
        else Require(contributions.Length == 0, "The missing Road source produced a self-hit attribute contribution.");
        var endSeen = false;
        for (var tick = 0; tick < 200; tick++)
        {
            f.Step(100);
            endSeen |= f.Roots.Contains(121103u);
        }
        Require(endSeen && f.Resource is { BloodEnergy: 0, Forms: 0 }
            && new uint[] { 121018, 121028, 121034, 121103 }.All(id => !f.Roots.Contains(id))
            && f.Frame.Totals.SelectMany(total => total.Sources).All(row => row.EffectId != 121034)
            && commits == 1, "Natural burst exhaustion/End121103 retained or replayed a self hit, attribute or cost.");
        f.AssertNoFaults();
        Console.WriteLine($"SELF2215 source={withRoadSource}: real52554->121028, one debit, exact121034 source/attributes, natural End121103 cleanup passed.");
    }

    private static void VerifyEmptyAndToggle(ClientResourceCatalog resources)
    {
        var f = new Fixture(resources, withRoadSource: true);
        var executable = f.Prepare(52554, self: true);
        // Exercise the runtime suppression boundary directly. Normal native
        // admission may refuse empty blood before reaching this effect cut.
        var empty = executable.SelfEffects!(f.World.Snapshot().Elapsed);
        Require(empty.Result.Accepted && f.World.TryCommitCombatEffectState(empty)
            && f.Resource is { BloodEnergy: 0, Forms: 0 } && !f.Roots.Contains(121034u),
            "A suppressed empty root installed its self attribute without a real parent.");
        f.SeedBlood(1);
        var exhausted = executable.SelfEffects!(f.World.Snapshot().Elapsed);
        Require(exhausted.Result.Accepted && f.World.TryCommitCombatEffectState(exhausted)
            && f.Resource is { BloodEnergy: 0, Forms: 0 } && !f.Roots.Contains(121034u),
            "A first-debit exhausted root left an attribute rider without a registered parent.");
        f.SeedBlood();
        var enabled = executable.SelfEffects!(f.World.Snapshot().Elapsed);
        Require(enabled.Result.Accepted && f.World.TryCommitCombatEffectState(enabled)
            && f.Resource is { BloodEnergy: 4, Forms: 128 } && f.Roots.Contains(121034u),
            "The direct self graph did not install its actual parent/rider together.");
        // This is the public effect toggle graph, not a second native request
        // that bypasses the skill's ordinary cooldown.
        var disabled = executable.SelfEffects!(f.World.Snapshot().Elapsed);
        Require(disabled.Result.Accepted && f.World.TryCommitCombatEffectState(disabled)
            && f.Resource is { BloodEnergy: 4, Forms: 0 } && !f.Roots.Contains(121034u)
            && f.Frame.Totals.SelectMany(total => total.Sources).All(row => row.EffectId != 121034),
            "Toggle End removed121034 but the same self cast recreated it or debited blood again.");
        f.AssertNoFaults();
        var sameBatch = new Fixture(resources, withRoadSource: true);
        sameBatch.SeedBlood();
        var ready = sameBatch.Prepare(52554, self: true).SelfEffects!(sameBatch.World.Snapshot().Elapsed);
        var primary = ready.Result.Outcomes.Single(outcome => outcome.Application.EffectId == 121028).Application;
        var rider = ready.Result.Outcomes.Single(outcome => outcome.Application.EffectId == 121034).Application;
        var toggled = sameBatch.Runtime.PrepareSelfAttributeBatch([primary, primary], [rider], sameBatch.World.Snapshot().Elapsed);
        Require(toggled.Result.Accepted && sameBatch.World.TryCommitCombatEffectState(toggled)
            && sameBatch.Resource is { BloodEnergy: 4, Forms: 0 }
            && new uint[] { 121018, 121028, 121034 }.All(id => !sameBatch.Roots.Contains(id)),
            "A root added then removed in the same batch incorrectly qualified its attribute follow-up.");
        sameBatch.AssertNoFaults();
        Console.WriteLine("SELF2215 zero/one blood and toggle: no rider without final live parent, including same-batch add/remove; one debit passed.");
    }

    private static void VerifyTargetedControl(ClientResourceCatalog resources)
    {
        var f = new Fixture(resources, withRoadSource: true);
        f.SeedBlood();
        var executable = f.Prepare(52987, self: false);
        Require(executable.SelfEffects is null, "An ordinary targeted skill acquired the self executor.");
        Require(executable.ProfessionRuntime == f.Runtime && executable.BloodEnergySpell is { CastGain: 1 },
            "The ordinary fixture omitted its production Whip profession hook/generator.");
        var before = f.Resource.BloodEnergy;
        Require(f.World.TryGetBiologyCombatTarget(f.Player, f.Target.ActorId, out var target), "Ordinary control lost its real target.");
        var commits = 0;
        var error = f.World.TryBeginPlayerTargetSkill(f.Player, target!, f.Scene.CombatProfiles[47941].Attributes,
            executable, () => { commits++; return new(true); }, out var plan);
        Require(error is null && plan is not null, "Ordinary control admission failed: " + error);
        for (var tick = 0; tick < 300; tick++) f.Step(10);
        var cuts = f.World.Snapshot().PlayerSkillEvents!.Where(item => item.Plan.CastId == plan!.CastId
            && item.Kind == SceneOrdinaryCombatEventKind.CutCommitted).ToArray();
        Require(cuts.Any(cut => cut.HealthChange?.ActualDamage > 0) && commits == 1
            && f.Resource is { BloodEnergy: 6, Forms: 0 }
            && new uint[] { 121018, 121028, 121034 }.All(id => !f.Roots.Contains(id)),
            $"An ordinary attack repeated the self2215 root/debit or failed its single genuine generator hit: "
                + $"cuts={cuts.Length},damage={cuts.Sum(cut => (long)(cut.HealthChange?.ActualDamage ?? 0))},commits={commits},"
                + $"blood={before}->{f.Resource.BloodEnergy},forms={f.Resource.Forms},roots={string.Join(',', f.Roots)},faults={f.FaultSummary}.");
        f.AssertNoFaults();
        Console.WriteLine("SELF2215 targeted control: own damage, one resource callback/generator increment, no burst/self-hit replay passed.");
    }

    private static void VerifyActiveBurstTargetedControl(ClientResourceCatalog resources)
    {
        var f = new Fixture(resources, withRoadSource: true);
        var clockControl = new Fixture(resources, withRoadSource: true);
        BeginBurst(f);
        BeginBurst(clockControl);
        Require(f.World.Snapshot().Elapsed == clockControl.World.Snapshot().Elapsed,
            "The active burst and its clock-only control are not at the same real cut.");
        var rider = f.Runtime.Snapshot(f.Self).Single(item => item.Definition.EffectId == 121034);
        var parent = f.Runtime.Snapshot(f.Self).Single(item => item.Definition.EffectId == 121028);
        var executable = f.Prepare(52987, self: false);
        Require(executable.SelfEffects is null && executable.ProfessionRuntime == f.Runtime
            && executable.BloodEnergySpell is { CastGain: 1 },
            "The active-burst ordinary control lost its actual targeted path/Whip hook.");
        Require(f.World.TryGetBiologyCombatTarget(f.Player, f.Target.ActorId, out var target),
            "Active-burst control lost its real target.");
        var commits = 0;
        var bloodBefore = f.Resource.BloodEnergy;
        var error = f.World.TryBeginPlayerTargetSkill(f.Player, target!, f.Scene.CombatProfiles[47941].Attributes,
            executable, () => { commits++; return new(true); }, out var plan);
        Require(error is null && plan is not null, "Active-burst ordinary admission failed: " + error);
        Require(f.Resource.BloodEnergy == clockControl.Resource.BloodEnergy,
            "The normal cast generator bypassed burst suppression or replayed an initial burst debit at admission.");
        for (var tick = 0; tick < 300; tick++)
        {
            f.Step(10);
            clockControl.Step(10);
            var currentRider = f.Runtime.Snapshot(f.Self).SingleOrDefault(item => item.Definition.EffectId == 121034);
            var currentParent = f.Runtime.Snapshot(f.Self).SingleOrDefault(item => item.Definition.EffectId == 121028);
            Require(currentRider is not null && currentRider.InstanceId == rider.InstanceId
                && currentRider.AppliedAt == rider.AppliedAt && currentRider.ExpiresAt == rider.ExpiresAt
                && currentParent is not null && currentParent.InstanceId == parent.InstanceId
                && currentParent.AppliedAt == parent.AppliedAt && currentParent.ExpiresAt == parent.ExpiresAt
                && f.Resource.BloodEnergy == clockControl.Resource.BloodEnergy && f.Resource.Forms == clockControl.Resource.Forms,
                $"An ordinary burst attack refreshed its parent/rider or replayed a debit: tick={tick},"
                    + $"blood={bloodBefore}->{f.Resource.BloodEnergy},clockBlood={clockControl.Resource.BloodEnergy},"
                    + $"forms={f.Resource.Forms}/{clockControl.Resource.Forms},roots={string.Join(',', f.Roots)},faults={f.FaultSummary}.");
        }
        var cuts = f.World.Snapshot().PlayerSkillEvents!.Where(item => item.Plan.CastId == plan!.CastId
            && item.Kind == SceneOrdinaryCombatEventKind.CutCommitted).ToArray();
        Require(cuts.Any(cut => cut.HealthChange?.ActualDamage > 0) && commits == 1
            && f.Resource.Forms == 128 && f.Resource.BloodEnergy > 0,
            $"The active-burst ordinary skill did not retain its genuine damage/single callback/live form: "
                + $"cuts={cuts.Length},damage={cuts.Sum(cut => (long)(cut.HealthChange?.ActualDamage ?? 0))},commits={commits},"
                + $"blood={bloodBefore}->{f.Resource.BloodEnergy},forms={f.Resource.Forms},faults={f.FaultSummary}.");
        f.AssertNoFaults();
        clockControl.AssertNoFaults();
        Console.WriteLine($"SELF2215 active burst ordinary control: own damage, one callback, normal generator suppression, "
            + $"clock-only blood{bloodBefore}->{f.Resource.BloodEnergy}, unchanged parent/rider instance and dates passed.");
    }

    private static void BeginBurst(Fixture f)
    {
        f.SeedBlood();
        var executable = f.Prepare(52554, self: true);
        var commits = 0;
        var error = f.World.TryBeginPlayerCenteredSkill(f.Player, executable, () => { commits++; return new(true); }, out var plan);
        Require(error is null && plan is not null, "Active-burst control could not begin its real self skill: " + error);
        for (var tick = 0; tick < 300 && !f.HasCut(plan!); tick++) f.Step(10);
        Require(f.HasCut(plan!) && commits == 1 && f.Resource is { BloodEnergy: 4, Forms: 128 }
            && new uint[] { 121018, 121028, 121034 }.All(f.Roots.Contains),
            "Active-burst control did not commit its exact initial graph/debit once.");
    }

    internal sealed class Fixture
    {
        internal readonly SharedSceneInstance World;
        internal readonly ZoneSceneDefinition Scene;
        internal readonly ScenePlayerLease Player;
        internal readonly CombatEffectEntity Self;
        internal readonly CandidateCombatEffectRuntime Runtime;
        internal readonly SharedSceneActor Target;
        internal readonly InventorySnapshot Inventory;
        internal readonly CharacterInitialProfile Profile;
        private readonly PlayerTargetSkillServices services;
        private readonly MainWeaponCombatCapability weapon;
        private readonly Clock clock = new();
        internal PlayerTargetSkillServices Services => services;
        internal PlayerBattleAttributeSnapshot Frame => World.ReadCombatAttributes(Self)!;
        internal HashSet<uint> Roots => Runtime.Snapshot(Self).Select(item => item.Definition.EffectId).ToHashSet();
        internal CandidateProfessionResourceSnapshot Resource => Runtime.ProfessionResource(Self)!;
        internal string FaultSummary => string.Join(';', World.ReadCombatEffectFaults().Select(item => item.Reason)
            .Concat(World.ReadPlayerTargetSkillFaults().Select(item => item.Reason)));

        internal Fixture(ClientResourceCatalog resources, bool withRoadSource, uint classMask = 131072, short expertBranch = -1,
            ICandidateOrdinaryMeleeRandom? combatRandom = null)
        {
            services = new(new(resources), new(resources), new(resources), new(resources), new(resources));
            var items = new ClientItemCatalog(new(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256), resources);
            var strengthening = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, new(resources));
            var weapons = new ClientMainWeaponCatalog(resources, new ClientMainWeaponStrengtheningAdapter(resources, items.GetItem));
            var weaponItem = classMask == 131072 ? items.GetItem(23621)
                : resources.GetAll("C_Item.ini").Where(row => row.ClientId is > 0 && row.Fields.Length == 69 && row.Fields[9] == "9")
                    .Select(row => items.GetItem(row.ClientId!.Value))
                    .Where(item => item is { RequiredLevel: <= 1, EquipmentSlot: 5, EquipmentGroup: 0 }
                        && weapons.GetDefinition(item.Id)?.WeaponClassMask == classMask).OrderBy(item => item!.Id).First();
            Require(weaponItem is not null, "The current self-source fixture weapon is unavailable.");
            var inventory = new InventorySnapshot([new(0, 30), new(1, 32, InventoryContainerKind.Equipment)],
                [new(1, 1, 1, 5, weaponItem!.Id, 1, 100, Field58: 100)]);
            Inventory = inventory;
            var initial = CharacterInitialProfile.Create(classMask) with
            {
                Level = 85, Provenance = PlayerEquipmentAttributeBaseline.LevelGrowthProfileProvenance,
                AdventureRoadNodes = withRoadSource ? [40, 41, 42, 51, 60, 69, 78] : [40]
            };
            if (expertBranch >= 0)
            {
                var state = new ClientWeaponExpertCatalog(resources).Initialize(85, classMask, initial.WeaponExpert);
                state = state.Replace(classMask, expertBranch, state.Weapons[classMask][expertBranch] with { Level = 60 });
                initial = initial with { WeaponExpert = state with { SelectedBranch = expertBranch } };
            }
            var profile = strengthening.Rebuild(strengthening.InitializeAdventureRoad(initial), inventory).Profile;
            Profile = profile;
            Require(profile.AttributeBuildPlan is not null, "The current self-hit fixture has no complete source plan.");
            Require(weapons.TryCreate(profile, inventory, out var currentWeapon, out var reason), "Actual Whip weapon unavailable: " + reason);
            weapon = currentWeapon!;
            World = new(new($"self2215-source-{classMask}-{expertBranch}-{withRoadSource}"), [], clock, combatRandom: combatRandom ?? new FixedRandom(),
                collision: new(new(0, 0, 128, 128, 0x40, new byte[128 * 128])));
            World.UseScheduledSnapshots();
            Scene = new(World, new(), new Dictionary<uint, ZoneScenePresentation>(), 0, 0, []);
            var core = PlayerCombatAttributeCore.FromProfile(profile);
            Player = World.RegisterPlayer(1, 1, new(10, 10), profile.CurrentHp, profile.MaxHp, profile.Level,
                core.Defensive, ScenePlayerCombatAuthority.BufferedRuntimeAttributes(_ => { }, () => { }), core.Offensive,
                movementSpeed: CandidatePlayerMovement.Speed(profile.DerivedField64 * .01f, 0), attributeProfile: profile);
            Self = new(Player.ActorId, Player.Token);
            var biology = new ClientSceneCatalog(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256).GetBiologyDefinition(47941);
            Target = Scene.SpawnTemporaryBiology(Player, biology, 1).Single();
            Require(World.ObservePlayerMovement(Player, new(Target.Position.X - 2, Target.Position.Y))?.Accepted == true,
                "Actual target geometry failed.");
            Require(PlayerSkillExecutionAdapter.TryPrepareRuntime(World, Player, services, out var runtime, out _)
                && World.RegisterPlayerProfession(Player, runtime!, classMask)
                && World.RegisterPlayerEquipmentEffects(Player, runtime!), "The full current self-hit runtime source was not registered.");
            Runtime = runtime!;
            Step(100);
        }

        internal void SeedBlood(int amount = 5)
        {
            var proposal = Runtime.PrepareBatch(Enumerable.Range(0, amount)
                .Select(_ => new CandidateCombatEffectApplication(121019, Self, Self, 1, 1, -1)), World.Snapshot().Elapsed);
            Require(proposal.Result.Accepted && World.TryCommitCombatEffectState(proposal)
                && Resource.BloodEnergy == amount, "The real current blood generator fixture failed: " + proposal.Result.Reason);
        }

        internal ScenePlayerTargetSkillProfile Prepare(ushort skill, bool self)
        {
            Require(services.Effects.TryQualifyUnmodifiedSpellSource(Runtime.KnownState(Self), out var qualification,
                out var reason, Frame), "Actual self-hit source qualification failed: " + reason);
            var definition = services.Definitions.Get(skill, 1)!;
            definition = definition with { RegisteredFormulaSelection = new(skill, 1, definition.Kind, 1, definition.FormulaKey, qualification!.Formula) };
            if (Frame.Skills.EffectReplacements.TryGetValue(definition.SharedCooldownKey, out var replacement))
                definition = definition with { EnchantId = replacement, EffectIds = [replacement] };
            Require(definition.IsSelfEffectCast == self, "The test chose the wrong production self/target path.");
            Require(ClientPlayerSkillTimingCatalog.TryReadCastGateTenths(definition, out var gate, out reason), "Actual cast gate failed: " + reason);
            Require(services.Timing.TryCreateQualified(weapon, new byte[32], definition, .5f, .5f,
                new(0, 0, gate, "Current full Road/self2215 source reproduction"), out var timing, out reason), "Actual timing failed: " + reason);
            var prepared = timing! with { ControlQualification = CandidatePlayerSkillControlClassification.Resolve(definition) };
            // Use the same selector29 hook and profile fields as Map's normal
            // skill route. Timing/TryAttach alone do not attach cast resources.
            var variables = services.Variables.GetForDefinition(definition);
            var bloodSpell = variables?.DefinitionSelectorRaw == 29 ? PlayerSkillWhipHook.Read(variables) : null;
            if (bloodSpell is not null)
                foreach (var hit in bloodSpell.HitEffects)
                    Require(services.Effects.Programs.Get(hit.EffectId).Program is { Gaps.Count: 0 },
                        $"Actual Whip hook child{hit.EffectId} is not qualified.");
            prepared = prepared with
            {
                ProfessionRuntime = Runtime, BloodEnergySpell = bloodSpell,
                RequiresBloodEnergy = definition.EffectIds.Any(id => services.Effects.Programs.Get(id).Program?.Forms.Any(form => form.Form == 8) == true),
                RequiresBloodSouls = definition.EffectIds.Any(id => services.Effects.Programs.Get(id).Program?.Once.OfType<CandidateEffectBloodSoulCommand>().Any() == true),
                RequiredFormMask = ushort.TryParse(definition.RawFields[ClientSpellFieldEvidence.RequiredFormMaskIndex], out var formMask) ? formMask : (ushort)0
            };
            ScenePlayerTargetSkillProfile? executable;
            var attached = self
                ? PlayerSkillExecutionAdapter.TryAttachSelf(World, Player, services, qualification!, prepared, out executable, out reason)
                : PlayerSkillExecutionAdapter.TryAttach(World, Player, services, weapon, qualification!,
                    Scene.CombatProfiles.ToDictionary(pair => pair.Key, pair => pair.Value.Attributes), prepared, out executable, out reason);
            Require(attached, "The actual production adapter failed: " + reason);
            return executable!;
        }

        internal bool HasCut(ScenePlayerTargetSkillPlan plan) => (World.Snapshot().PlayerSkillEvents ?? [])
            .Any(item => item.Plan.CastId == plan.CastId && item.Kind == SceneOrdinaryCombatEventKind.CutCommitted);
        internal void Step(int milliseconds)
        { clock.Advance(TimeSpan.FromMilliseconds(milliseconds)); World.AdvanceScheduledFrame(); World.DispatchPlayerTargetSkills(); }
        internal void AssertNoFaults() => Require(World.ReadCombatEffectFaults().Count == 0 && World.ReadPlayerTargetSkillFaults().Count == 0,
            "The self-hit scene faulted: " + string.Join(';', World.ReadCombatEffectFaults().Select(item => item.Reason)));
    }

    private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    private sealed class FixedRandom : ICandidateOrdinaryMeleeRandom { public int Next(int bound) => 0; }
    private sealed class Clock : TimeProvider
    {
        private long ticks;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => ticks;
        internal void Advance(TimeSpan duration) => ticks += duration.Ticks;
    }
}
