using System.Globalization;
using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;

// Pending concentrated execution. Pure in-memory lifecycle and current-data
// checks: no game service, asset writes or runtime deployment.
internal static class DualBladePublicChainTests
{
    public static Task Run()
    {
        Run(new ClientResourceCatalog(ClientResourceIdentity.DatabasePath(Directory.GetCurrentDirectory()),
            ClientResourceIdentity.GameSha256, ClientResourceIdentity.PackageIndexSha256));
        Console.WriteLine("Dual-blade current grant, caster condition, stack, alias selector, raw key and lifecycle checks PASS.");
        return Task.CompletedTask;
    }

    public static void Run(ClientResourceCatalog resources)
    {
        var definitions = new ClientCombatEffectCatalog(resources);
        var catalog = new ClientCombatEffectProgramCatalog(definitions, new(resources));
        var factory = catalog.CommandFactory;
        Require(catalog.Get(51810).Program is { Gaps.Count: 0 } blood
            && blood.Once.OfType<CandidateEffectChildByTypeCommand>().Count() == 2
            && blood.Once.OfType<CandidateEffectChildByTypeCommand>().All(c => c.ConflictGroup == 80521)
            && definitions.Get(120521).Definition?.ConflictGroup == 80521,
            "Current raw type80521 must match on both producer and consumer without a WORD alias.");
        foreach (uint id in new uint[] { 51806, 51355, 51112, 120527 })
            Require(catalog.Get(id).Program is { Gaps.Count: 0 } gated
                && gated.Conditions.Any(c => c is { ByType: true, SubjectCaster: true, RequirePresent: true, EffectId: 11804 }),
                "Purple-lightning conditions must read the exact caster rather than the victim.");
        var empty = SceneKnownEnchantState.KnownEmpty;
        var purple = empty with { TypeStacks = new Dictionary<uint, ushort> { [11804] = 1 }, TypesComplete = true };
        var condition = catalog.Get(51806).Program!.Conditions.Single();
        Require(condition.TryEvaluate(empty, purple, out var yes) && yes
            && condition.TryEvaluate(purple, empty, out var no) && !no
            && !condition.TryEvaluate(empty, purple with { TypesComplete = false }, out _),
            "Caster type absence and unknown type snapshots must not qualify as presence.");
        Require(catalog.Get(51103).Program is { Gaps.Count: 0 } heal
            && heal.Once.Single() is CandidateEffectFormulaHealthCommand { MinimumRate: 6, MaximumRate: 10 },
            "Butterfly healing must use current B2 range6..10, not a tooltip constant.");
        foreach (uint id in new uint[] { 50744, 50745, 50746, 50748, 50749, 50750 })
            Require(catalog.Get(id).Program is { Gaps.Count: 0 }, "Current expert source did not compile through shared cap/group channels.");
        Require(CandidateDodgeRate.Resolve(9500, 100, 0, 2, 30) == 95
            && CandidateDodgeRate.Resolve(10100, 100, 0, 2, 30) == 97
            && CandidateDodgeRate.Resolve(0, 100, 100, 2, 30) == 97,
            "Dodge cap requires overflow rating and must also bound the separate fixed-rate bucket.");
        var dot = CandidatePeriodicHealthMath.Resolve(new(1, 900715, 3, -100, -100, 1, null),
            10000, 30, 30, 150, 100, 0, 0, 0, new ZeroRandom(), spellGroupPeriodicRate: 50);
        Require(dot.Critical && dot.SignedChange == -6,
            "Group17 must modify -3 to -4 before critical150%, rather than changing a rounded critical result.");
        HighTypeConsumption(factory);
        ResetStackCondition(catalog);
        LinkedMovementAndGas(catalog, resources);
        BackAttackBoundaries(resources);
        PartyBuffSources(resources, catalog);
        CenterGrantSources(resources, catalog);
        SelectorAliasesAndRawCandidates(definitions, catalog);
        DualBladeButterflyReproTests.Run(resources);
    }

    private static void SelectorAliasesAndRawCandidates(ClientCombatEffectCatalog definitions, ClientCombatEffectProgramCatalog catalog)
    {
        Require(!definitions.HasCurrentSpellGroup(51813) && definitions.HasCurrentSpell(51813)
            && definitions.ResolveCurrentSpellGroupSelector(51813) == 51807
            && definitions.ResolveCurrentSpellGroupSelector(65535) is null,
            "Current2217 aliases must come from a real unique skill's original75 group, never an invented adjacent ID.");
        foreach (uint id in new uint[] { 51185, 120515, 51847 })
        {
            var program = catalog.Get(id).Program!;
            var expected = id == 51847 ? 1 : 2;
            Require(program.Gaps.Count == 0 && program.SpellGroups.Single(c => c.Group == 51807).PercentagePoints == expected
                && program.SpellGroups.All(c => c.Group != 51813),
                "A current skill alias must not reject the child or double-count its existing group selector.");
        }
        var template = definitions.Get(51185).Definition!;
        var duplicate = template with { Macros = [Macro(2217, 51807, 51807, 51813, 0, 0, 2)], EventMacroSlots = [] };
        Require(catalog.CommandFactory.Compile(duplicate).SpellGroups.Single().PercentagePoints == 4,
            "Raw duplicate selectors must retain their explicit count after distinct aliases merge.");
        var invalid = duplicate with { Macros = [Macro(2217, 51807, 65535, 0, 0, 0, 2)] };
        var rejected = catalog.CommandFactory.Compile(invalid);
        Require(rejected.Gaps.Count != 0 && rejected.SpellGroups.Count == 0,
            "An unresolved2217 selector must reject its complete macro without emitting a valid prefix.");
        var scythe = catalog.Get(52561).Program!;
        Require(scythe.Gaps.Count == 0 && scythe.BasicAttributes.Count(m => m.Kind == 2202) == 2
            && scythe.MacroDiagnostics.Any(d => d.MacroKind == 2202 && d.SourceSlot == 2
                && d.Reason == "candidate-raw-spell-group-keys-without-current-consumer/52052")
            && !definitions.HasCurrentSpell(52052) && !definitions.HasCurrentSpellGroup(52052),
            "Raw2202 server keys absent from C data must stay inert and diagnosed while current selectors remain usable.");
        var source = new AttributeSource(AttributeSourceKind.Buff, "raw2202-candidate");
        var factory = new PlayerAttributeFactory(139, PlayerAttributeMacroFactory.QualifiedDefinitions);
        var projection = PlayerAttributeMacroFactory.Project(scythe.Definition with
            { Macros = scythe.BasicAttributes, EventMacroSlots = [] }, source, factory,
            spellGroupExists: definitions.HasCurrentSpellGroup);
        Require(projection.Complete && projection.Contributions.Count == 6
            && projection.Contributions.Single(c => c.Definition.Id == CombatModifierAttributeChannels.SpellModifierId(1, 52501)).Value == 15
            && projection.Contributions.Single(c => c.Definition.Id == CombatModifierAttributeChannels.SpellModifierId(1, 52052)).Value == 15
            && projection.Contributions.All(c => c.Definition.Id != CombatModifierAttributeChannels.SpellModifierId(1, 52502)),
            "The shared2202 projection must retain unknown raw keys without inventing a neighbouring scythe skill.");
    }

    private static void CenterGrantSources(ClientResourceCatalog resources, ClientCombatEffectProgramCatalog catalog)
    {
        var roads = new ClientAdventureRoadCatalog(resources, new(resources));
        Require(roads.Get(1).Nodes[40].DefinitionIds.SequenceEqual(new uint[] { 50368, 50737, 62343, 51852, 51854 }),
            "The dual-blade center must use all granted definitions from the current road vector.");
        var profile = QualifiedDualBladeProfile(resources);
        var factory = new PlayerAttributeFactory(137, PlayerAttributeMacroFactory.QualifiedDefinitions);
        factory.CompileCombatCore(_ => PlayerCombatAttributeCore.FromProfile(profile));
        var projection = new ClientAdventureRoadEffectCatalog(resources).Project(profile, factory);
        Require(projection.PendingCenterEffects.Count == 0 && projection.ActiveSources.Count == 1,
            "The granted2215 family must not leave the whole center pending or publish a partial center.");
        factory.ApplyBatch(projection.ActiveSources);
        var frame = factory.ReadSnapshot(DateTimeOffset.UtcNow);
        Require(frame.CanCalculateCombat && frame.Skills.Level(1) == 3
            && frame.Skills.EffectReplacements[51808] == 51853
            && frame.Skills.HitEffects.Count == 2
            && frame.Skills.HitEffects.All(hit => hit.EffectId == 120517 && hit.DurationTenths == 0)
            && frame.Skills.HitEffects.Select(hit => hit.SpellGroup).ToHashSet().SetEquals(new ushort[] { 51802, 51806 })
            && frame.Totals.Single(t => t.Definition.Id == "combat.damage.skill.2").Value == 7
            && frame.Totals.Single(t => t.Definition.Id == "combat.received-damage.2").Value == -5
            && frame.Channels["combat.attack-clock.from-speed"].Value == 1,
            "The center lost boss condition channels, formula level, mark substitution or skill-hit metadata.");
        Require(!factory.ApplyBatch(projection.ActiveSources).Published, "Rebuilding the center duplicated passive contributions.");
        var enhanced = catalog.Get(51853).Program!;
        Require(enhanced.Gaps.Count == 0 && enhanced.BasicAttributes.Any(m => m.Kind == 2051 && m.Command!.Parameters[0] == 3)
            && enhanced.BasicAttributes.Any(m => m.Kind == 2086 && m.Command!.Parameters[1] == 30),
            "Current enhanced mark must use movement3 and dodge30 tenths instead of old tooltip5.");
        var extra = catalog.Get(120517).Program!.Once.OfType<CandidateEffectMultiStrokeCommand>().Single();
        Require(extra.Parts[0].ProbabilityPercent == 7 && extra.Parts[0].DamagePercent == 7,
            "Current extra-hit parameters7/7 must remain separate from descriptions5/7 and5/15.");
        var invalid = catalog.CommandFactory.ProjectPassiveSpellHits(catalog.Get(51852).Program!.Definition with
            { Macros = [Macro(2215, 51802, 120517, 0, 51806, 999999, 0)], EventMacroSlots = [] },
            projection.ActiveSources.Single().Source, factory);
        Require(!invalid.Complete && invalid.Contributions.Count == 0,
            "A missing second2215 child must not publish the first half of the macro.");

        var caster = new CombatEffectEntity(137, Guid.NewGuid());
        var victim = new CombatEffectEntity(138, Guid.NewGuid());
        var draws = 0;
        var runtime = new CandidateCombatEffectRuntime(catalog.Get, (_, _, _) => null, _ => { draws++; return 0; });
        runtime.RegisterOwner(caster, SceneKnownEnchantState.KnownEmpty);
        runtime.RegisterOwner(victim, SceneKnownEnchantState.KnownEmpty);
        runtime.UpdatePassiveMarkers(caster, frame);
        var attack = new CandidateEffectAttackContext(caster, victim, 100, CandidateOrdinaryMeleeOutcome.Hit, 1000);
        void Commit(CandidateEffectBatchProposal proposal)
            => Require(proposal.Result.Accepted && proposal.TryCommit(() => { }), proposal.Result.Reason ?? "Center event proposal failed.");
        var first = runtime.PrepareAttackMacros(attack, TimeSpan.Zero);
        var stale = runtime.PrepareAttackMacros(attack, TimeSpan.Zero);
        Require(runtime.Snapshot(caster).Count == 0, "Preparing a center event changed live state.");
        Commit(first);
        Require(!stale.TryCommit(() => { }), "A stale center event committed twice.");
        Require(runtime.Advance(TimeSpan.FromMilliseconds(100)).Accepted
            && runtime.Snapshot(caster).Single(i => i.Definition.EffectId == 51855).Stack == 1,
            "The shared event clock failed to deliver its current five-second child.");
        var beforeCooldown = draws;
        Commit(runtime.PrepareAttackMacros(attack, TimeSpan.FromMilliseconds(200)));
        Require(draws == beforeCooldown && runtime.Snapshot(caster).Single(i => i.Definition.EffectId == 51855).Stack == 1,
            "A cooling center event rolled or added a layer.");
        for (var i = 1; i <= 5; i++)
        {
            var at = TimeSpan.FromMilliseconds(1300 * i);
            Commit(runtime.PrepareAttackMacros(attack, at));
            Require(runtime.Advance(at + TimeSpan.FromMilliseconds(100)).Accepted,
                "Current center child failed during refresh.");
        }
        Require(runtime.Snapshot(caster).Single(i => i.Definition.EffectId == 51855).Stack == 5,
            "The center attack child did not respect the current five-stack cap.");
        factory.ApplyBatch([PlayerAttributeSourceUpdate.Remove(projection.ActiveSources.Single().Source)]);
        var removed = factory.ReadSnapshot(DateTimeOffset.UtcNow);
        runtime.UpdatePassiveMarkers(caster, removed);
        Require(removed.Skills.HitEffects.Count == 0 && !removed.Skills.EffectReplacements.ContainsKey(51808),
            "Removing the source left mark or hit-trigger metadata behind.");
        beforeCooldown = draws;
        Commit(runtime.PrepareAttackMacros(attack, TimeSpan.FromSeconds(8)));
        Require(draws == beforeCooldown && runtime.Advance(TimeSpan.FromSeconds(12)).Accepted
            && runtime.AttributeSources(caster).Count == 0,
            "An ungranted center kept triggering or its old temporary attributes failed to expire.");
    }

    private static void PartyBuffSources(ClientResourceCatalog resources, ClientCombatEffectProgramCatalog catalog)
    {
        var spells = new ClientTargetedSkillCatalog(resources);
        var mark = spells.Get(51808, 30)!;
        var earth = spells.Get(51508, 30)!;
        Require(mark.RawFields[35] == "11109" && CandidateEffectSkillOrigin.IsExclusivePartyBuff(mark)
            && new uint[] { 51808, 51853 }.All(id => CandidateEffectSkillOrigin.RemoveOnWeaponClassChange(catalog.Get(id).Program!.Definition)),
            "Dual-blade mark must retain its current item identity, party capability and class-reset flag.");
        var caster = new CombatEffectEntity(134, Guid.NewGuid());
        var oldFriend = new CombatEffectEntity(135, Guid.NewGuid());
        var newFriend = new CombatEffectEntity(136, Guid.NewGuid());
        var runtime = new CandidateCombatEffectRuntime(catalog.Get, (_, _, _) => null, _ => 0);
        foreach (var owner in new[] { caster, oldFriend, newFriend }) runtime.RegisterOwner(owner, SceneKnownEnchantState.KnownEmpty);
        runtime.RegisterProfession(caster, 1 | 4);
        CandidateCombatEffectApplication Root(CurrentTargetedSkillDefinition spell, CombatEffectEntity recipient)
            => new(spell.EffectIds.Single(), caster, recipient, 30, 1, 18000)
            { SpellSource = spell, RootAdmission = new(new(true, true, "Current party root"), 100, "Concentrated dual-blade case") };
        void Commit(CandidateEffectBatchProposal proposal)
            => Require(proposal.Result.Accepted && proposal.TryCommit(() => { }), proposal.Result.Reason ?? "Party proposal failed.");
        Commit(runtime.PrepareBatch([Root(mark, caster), Root(mark, oldFriend)], TimeSpan.Zero));
        var replace = runtime.PrepareBatch([Root(earth, newFriend)], TimeSpan.Zero);
        Require(runtime.Snapshot(oldFriend).Any(i => i.Definition.EffectId == 51808),
            "A pending replacement published mark removal before common effect commit.");
        Commit(replace);
        Require(runtime.Snapshot(oldFriend).All(i => i.Definition.EffectId != 51808)
            && runtime.Snapshot(caster).All(i => i.Definition.EffectId != 51808),
            "A different profession buff left an out-of-range dual-blade mark behind.");
        Commit(runtime.PrepareBatch([Root(mark, oldFriend)], TimeSpan.Zero));
        Require(runtime.Snapshot(newFriend).All(i => i.Definition.EffectId != earth.EffectIds.Single()),
            "Reverse party replacement did not reuse source-wide cleanup.");
        var reset = runtime.PrepareWeaponClassChange(caster, 1 | 4, 4, TimeSpan.Zero);
        Require(runtime.Snapshot(oldFriend).Any(i => i.Definition.EffectId == 51808),
            "Preparing secondary-class reset changed a live mark.");
        Commit(reset);
        Require(runtime.PartyBuffRecipients(caster).Count == 0
            && runtime.Snapshot(oldFriend).All(i => i.Definition.EffectId != 51808)
            && runtime.AttributeSources(oldFriend).Count == 0,
            "Class reset left dual-blade mark sources or attribute contributions behind.");
    }

    private static void ResetStackCondition(ClientCombatEffectProgramCatalog catalog)
    {
        var caster = new CombatEffectEntity(130, Guid.NewGuid());
        var victim = new CombatEffectEntity(131, Guid.NewGuid());
        // Isolate the current stack/control chain from the independent DOT
        // world/HP adapter; full DOT plus silence stays in scene acceptance.
        var parent = catalog.Get(51803).Program! with { PeriodicHealth = [], PeriodicCommands = [] };
        var runtime = new CandidateCombatEffectRuntime(id => id == 51803 ? new(parent, null) : catalog.Get(id), (_, _, _) => null, _ => 0,
            (_, _, _, _) => new(true, true, "Focused candidate control admission"));
        runtime.RegisterOwner(caster, SceneKnownEnchantState.KnownEmpty, CandidateEffectControlSnapshot.KnownEmpty);
        runtime.RegisterOwner(victim, SceneKnownEnchantState.KnownEmpty, CandidateEffectControlSnapshot.KnownEmpty);
        Require(runtime.Apply(51803, caster, victim, 30, 1, 100, TimeSpan.Zero).Accepted
            && runtime.Snapshot(victim).All(e => e.Definition.EffectId != 120538),
            "First layer must not observe an incoming parent as an old exact-ID stack.");
        Require(runtime.Apply(51803, caster, victim, 30, 1, 100, TimeSpan.Zero).Accepted
            && runtime.Snapshot(victim).Single(e => e.Definition.EffectId == 51803).Stack == 2
            && runtime.Snapshot(victim).Single(e => e.Definition.EffectId == 120538).ExpiresAt == TimeSpan.FromSeconds(4)
            && runtime.ControlState(victim).Counts[CandidateEffectControl.NoMagic] == 1,
            "Second layer must see old stack1, grant the current four-second silence, and increment once.");
        Require(runtime.Apply(51803, caster, victim, 30, 1, 100, TimeSpan.Zero).Accepted
            && runtime.ControlState(victim).Counts[CandidateEffectControl.NoMagic] == 1
            && runtime.RemoveIds(victim, [120538]).Accepted
            && runtime.ControlState(victim).Counts.GetValueOrDefault(CandidateEffectControl.NoMagic) == 0,
            "Capped refresh must not duplicate a silence counter; removal must roll it back.");
    }

    private static void LinkedMovementAndGas(ClientCombatEffectProgramCatalog catalog, ClientResourceCatalog resources)
    {
        var spells = new ClientTargetedSkillCatalog(resources);
        var parent = spells.GetTriggered(51806, 30, out _)!;
        var child = spells.GetTriggered(51816, 30, out _)!;
        Require(parent.RawFields[52] == "51816$1$0" && child.EffectIds.SequenceEqual(new uint[] { 120539 })
            && child.TargetMode == 4 && child.Damage.AttackOffset == 0 && child.Damage.Damage == 0,
            "Current link and effect-only target shape changed.");
        var world = new SharedSceneInstance(new("dual-blade-linked-movement"), [], new FixedClock(),
            collision: new(new(0, 0, 64, 64, 0x40, new byte[64 * 64])));
        world.UseScheduledSnapshots();
        var profile = QualifiedDualBladeProfile(resources);
        var core = PlayerCombatAttributeCore.FromProfile(profile);
        ScenePlayerLease Register(uint id, ScenePoint position) => world.RegisterPlayer(id, id, position,
            profile.CurrentHp, profile.MaxHp, profile.Level, core.Defensive, offensiveCache: core.Offensive, attributeProfile: profile);
        var casterLease = Register(132, new(10, 10));
        var victimLease = Register(133, new(12, 10));
        var caster = new CombatEffectEntity(casterLease.ActorId, casterLease.Token);
        var victim = new CombatEffectEntity(victimLease.ActorId, victimLease.Token);
        var runtime = new CandidateCombatEffectRuntime(catalog.Get, (_, _, _) => null, _ => 0);
        Require(world.TryEnsureCombatEffectOwners(runtime, [caster, victim]), "Linked fixture did not bind its exact scene incarnations.");
        var attributes = profile.AttributeBuildPlan!.CreateFactory(caster.ActorId);
        var center = new ClientAdventureRoadEffectCatalog(resources).Project(profile, attributes);
        Require(center.PendingCenterEffects.Count == 0, "Linked fixture's actual dual-blade center was not fully qualified.");
        attributes.ApplyBatch(center.ActiveSources);
        var frame = attributes.ReadSnapshot(DateTimeOffset.UnixEpoch);
        Require(frame.CanCalculateCombat, "Linked fixture's current-data attribute plan is unqualified: "
            + string.Join(';', frame.Diagnostics.Select(d => d.Code + ":" + d.Reason)));
        Require(frame.Totals.SelectMany(total => total.Sources)
            .Any(source => source.Source.Kind == AttributeSourceKind.Passive && source.EffectId == 50368),
            "Linked fixture must own the real50368 source, not merely an unrelated type211 marker.");
        runtime.UpdatePassiveMarkers(caster, frame);
        var execution = runtime.BeginExecution(TimeSpan.Zero);
        execution.ApplyMovement(child.EffectIds, caster, victim);
        Require(execution.ApplyBatch([new(120539, caster, victim, 30, 1, 0)]).Accepted, "Linked roots failed.");
        var proposal = execution.Seal();
        Require(proposal.Result.Accepted && proposal.Result.WorldActions.Count == 1
            && proposal.ProposedKnownStates.TryGetValue(caster, out var proposedCaster)
            && proposedCaster.Stacks.GetValueOrDefault(51850u) == 1
            && runtime.Snapshot(caster).All(e => e.Definition.EffectId != 51850),
            "Movement and gas must be staged in one proposal without premature publication.");
        Require(world.TrySnapshot(casterLease, out var before) && before.Player.Position == new ScenePoint(10, 10)
            && world.TryCommitCombatEffectState(proposal)
            && world.TrySnapshot(casterLease, out var after) && after.Player.Position != before.Player.Position
            && runtime.Snapshot(caster).Single(e => e.Definition.EffectId == 51850).Stack == 1,
            "The real scene must commit linked displacement and gas together after the detached proposal succeeds.");
    }

    private static void BackAttackBoundaries(ClientResourceCatalog resources)
    {
        var spell = new ClientTargetedSkillCatalog(resources).GetTriggered(51806, 30, out _)!;
        Require(CandidateBackAttack.Qualify(spell, new(1, 0), new(0, 0), new(1, 0))
            && !CandidateBackAttack.Qualify(spell with { DefinitionFlags = 0 }, new(1, 0), new(0, 0), new(1, 0))
            && CandidateBackAttack.Qualify(spell with { DefinitionFlags = 0 }, new(-1, 0), new(0, 0), new(1, 0))
            && !CandidateBackAttack.Qualify(spell with { DefinitionFlags = 0 }, new(0, 1), new(0, 0), new(1, 0))
            && CandidateBackAttack.Apply(101, true) == 151 && CandidateBackAttack.Apply(101, false) == 101,
            "Forced back attack, ordinary rear cone and truncation must remain separate decisions.");
    }

    private static void HighTypeConsumption(ClientEffectCommandFactory factory)
    {
        var caster = new CombatEffectEntity(124, Guid.NewGuid());
        var victim = new CombatEffectEntity(125, Guid.NewGuid());
        var graph = new Dictionary<uint, CandidateCombatEffectProgram>
        {
            [900710] = factory.Compile(Definition(900710) with { ConflictGroup = 80521, RawMaximumStack = 6 }),
            [900711] = factory.Compile(Definition(900711) with { ConflictGroup = 14985, RawMaximumStack = 6 }),
            [900712] = factory.Compile(Definition(900712) with { RawMaximumStack = 6 }),
            [900713] = factory.Compile(Definition(900713, Macro(1083, 80521, 100, 900712, 60, 0, 1)))
        };
        CandidateCombatEffectRuntime NewRuntime()
        {
            var runtime = new CandidateCombatEffectRuntime(id => graph.TryGetValue(id, out var program)
                ? new(program, null) : new(null, "missing-fixture"), (_, _, _) => null, _ => 0);
            runtime.RegisterOwner(caster, SceneKnownEnchantState.KnownEmpty);
            runtime.RegisterOwner(victim, SceneKnownEnchantState.KnownEmpty);
            return runtime;
        }
        var runtime = NewRuntime();
        Require(runtime.Apply(900710, caster, caster, 30, 6, 200, TimeSpan.Zero).Accepted
            && runtime.Apply(900711, caster, caster, 30, 2, 200, TimeSpan.Zero).Accepted
            && runtime.Apply(900713, caster, victim, 30, 1, -1, TimeSpan.Zero).Accepted
            && runtime.Snapshot(caster).Single().Definition.EffectId == 900711
            && runtime.Snapshot(victim).Single().Stack == 6,
            "Consuming full-width type must expand six layers and preserve the unrelated low-WORD type.");
        runtime = NewRuntime();
        Require(runtime.Apply(900710, caster, caster, 30, 6, 200, TimeSpan.Zero).Accepted, "Resource fixture refused.");
        graph.Remove(900712);
        Require(!runtime.Apply(900713, caster, victim, 30, 1, -1, TimeSpan.Zero).Accepted
            && runtime.Snapshot(caster).Single().Stack == 6,
            "An unavailable descendant must roll back the resource consumption.");
        Require(factory.Compile(Definition(900714, Macro(3105, 11804, 1, 0, 0, 0, 0))).Gaps.Count != 0,
            "Unmapped caster HP controls must remain diagnosed.");
    }

    private static CurrentCombatEffectDefinition Definition(uint id, params CurrentCombatEffectMacro[] macros)
        => new(id, id.ToString(CultureInfo.InvariantCulture), 1, 1, 0, 0, 0, 0, 1,
            Array.AsReadOnly(macros), [], 0, 0, new('a', 64), new('b', 64),
            Array.AsReadOnly(Enumerable.Repeat("", 63).ToArray()));
    private static CharacterInitialProfile QualifiedDualBladeProfile(ClientResourceCatalog resources)
    {
        var profile = CharacterInitialProfile.Create(1) with
        {
            Level = 40, AdventureRoadNodes = [40],
            Provenance = PlayerEquipmentAttributeBaseline.LevelGrowthProfileProvenance
        };
        var items = new ClientItemCatalog(new(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256), resources);
        return new ClientStrengtheningAttributeCatalog(resources, items.GetItem, new(resources))
            .Rebuild(profile, new InventorySnapshot([new(1, 32, InventoryContainerKind.Equipment)], [])).Profile;
    }
    private static CurrentCombatEffectMacro Macro(uint kind, params decimal[] values)
        => new(1, kind, Array.AsReadOnly(values.Select(v => v.ToString(CultureInfo.InvariantCulture)).ToArray()),
            new(kind, Array.AsReadOnly(values)));
    private static void Require(bool value, string message)
    { if (!value) throw new InvalidOperationException(message); }
    private sealed class ZeroRandom : ICandidateOrdinaryMeleeRandom
    { public int Next(int exclusiveUpperBound) => 0; }
    private sealed class FixedClock : TimeProvider
    {
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => 0;
    }
}
