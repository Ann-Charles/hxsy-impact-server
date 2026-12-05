using System.Globalization;
using System.Text.Json;
using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;

internal static class EffectCommandFactoryTests
{
    public static async Task Run()
    {
        var resources = new ClientResourceCatalog(ClientResourceIdentity.DatabasePath(Directory.GetCurrentDirectory()),
            ClientResourceIdentity.GameSha256, ClientResourceIdentity.PackageIndexSha256);
        await ClientCombatEffectProgramCacheTests.Run(resources);
        var catalog = new ClientCombatEffectProgramCatalog(new(resources), new(resources));
        var factory = catalog.CommandFactory;
        TriggeredSelfRootCapabilityTests.Run(resources);
        PlayerSkillKeepingAdmissionTests.Run(resources);
        PlayerSkillCasterResourceTests.Run(resources);
        LinkedDirectionalSkillTests.Run(resources);
        PlayerSkillKeepingAreaTests.Run(resources);
        ScytheSelectionProtectionTests.Run(resources, catalog);
        ScythePartyBuffLifecycleTests.Run(resources, catalog);
        DualBladePublicChainTests.Run(resources);
        var pursuit = catalog.Get(121005).Program!;
        Require(pursuit.Gaps.Count == 0 && pursuit.Movement.Single() is { SourceSlot: 1, MoveCaster: true, Action: 102, Offset: 3 }
            && pursuit.Once.OfType<CandidateEffectDisplacementCommand>().Single() is { SourceSlot: 2, MoveCaster: true, Action: 102, Offset: 3 },
            "Continuous pursuit lost the distinct start/hit movement phases.");
        var secondPursuit = catalog.Get(52209).Program!;
        Require(secondPursuit.Gaps.Count == 0 && secondPursuit.Once.OfType<CandidateEffectDisplacementCommand>().Any(),
            "The continuous movement family was special-cased to one profession.");
        var unsupportedPursuit = factory.Compile(Definition(900001, Macro(1, 1813, 0, 2, 0, 3, 1, 0)));
        Require(unsupportedPursuit.Gaps.Count != 0 && unsupportedPursuit.Once.Count == 0,
            "Unknown pursuit controls leaked a partially decoded hit movement.");
        foreach (uint effect in new uint[] { 121070, 121071, 121072 })
            Require(catalog.Get(effect).Program is { Gaps.Count: 0, EventProgram.Trigger: 2 },
                "Enhanced blood-soul attack debuffs lost their event owner.");
        Require(catalog.Get(62048).Program is { Gaps.Count: 0 } glide
            && glide.Once.OfType<CandidateEffectActiveFloatCommand>().Single() is { Glide: true }
            && glide.Movement.Count == 1 && glide.BasicAttributes.Any(m => m.Kind == 2051)
            && glide.Once.OfType<CandidateEffectChildCommand>().Single().ChildIds.SequenceEqual(new uint[] { 62050 })
            && catalog.Get(62050).Program is { Gaps.Count: 0 } fatigue && fatigue.BasicAttributes.Any(m => m.Kind == 2204),
            "The current glide root lost motion, speed, fatigue or common cooldown projection.");
        Require(catalog.Get(62049).Program is { Gaps.Count: 0 } dive
            && dive.Once.Single() is CandidateEffectFloatDownCommand
            && catalog.Get(62005).Program is { Gaps.Count: 0 } jump
            && jump.Once.Single() is CandidateEffectActiveFloatCommand { Glide: false }
            && catalog.Get(58078).Program!.Once.OfType<CandidateEffectFloatCommand>().Any(),
            "Active jump/glide/descent were conflated with the existing victim float control.");
        VerifyProfessionSummonMappings(resources, factory);
        VerifySetAttackCompletion(factory);
        VerifyHurtCountTransactions(factory);
        VerifyIllusionEvent(resources, catalog);
        foreach (uint id in new uint[] { 121004, 121028, 121086, 121089, 121090 })
            Require(catalog.Get(id).Program is { Gaps.Count: 0 } blood
                && blood.Once.OfType<CandidateEffectBloodEnergyCommand>().Any(), "Current blood delta mapping unavailable.");
        Require(catalog.Get(121004).Program!.Definition.CandidatePeriodTenths == 10
            && catalog.Get(121028).Program!.Definition.CandidatePeriodTenths == 15
            && catalog.Get(121004).Program!.Once.OfType<CandidateEffectBloodEnergyCommand>().Single()
                is { Delta: -1, FirstType: 55469, LastType: 55470, RemovalMode: 99, SkipPositiveInBurst: true },
            "Blood drain confused type IDs, units or gain gate.");
        foreach (uint id in new uint[] { 121003, 121062 })
            Require(catalog.Get(id).Program is { Gaps.Count: 0 } soul
                && soul.Once.OfType<CandidateEffectBloodSoulCommand>().Select(c => c.FirstSoul).SequenceEqual(new byte[] { 1, 4 })
                && soul.Once.OfType<CandidateEffectBloodSoulCommand>().SelectMany(c => c.Choices).All(c => c.DurationTenths == 1),
                "Soul pair did not use literal child tenths.");
        foreach (var (id, rate) in new (uint, short)[] { (121013, 3), (121014, 6), (121015, 9), (121016, 12), (121017, 15) })
            Require(catalog.Get(id).Program is { Gaps.Count: 0 } recovery
                && recovery.Once.OfType<CandidateEffectPeriodicHealthAction>().Single() is { UsesTargetMaxHp: true, TruncateMaxHpRate: true } hp
                && hp.MinimumRate == rate && hp.MaximumRate == rate, "Current blood soul max-HP recovery rejected equal P1/P2.");
        foreach (var (id, rate) in new (uint, float)[] { (51601, 15), (120145, 50), (120714, 50) })
            Require(catalog.Get(id).Program is { Gaps.Count: 0 } chain
                && chain.Once.OfType<CandidateEffectMultiStrokeCommand>().Single().Parts
                    .SequenceEqual(new CandidateMultiStrokePart[] { new(100, rate), new(0, 0), new(0, 0) }),
                "Current profession MultiStroke ID or percentage units changed.");
        foreach (uint id in new uint[] { 51709, 51809, 52505, 52513, 52960, 52972 })
            Require(catalog.Get(id).Program is { Gaps.Count: 0, Shields.Count: 1 },
                "Current profession shield did not decode through the common shield family.");
        var soulShield = catalog.Get(52960).Program!.Shields.Single();
        Require(soulShield is { Hits: 10, AbsorbPercent: 25, BreakEffectId: 52930, BreakDurationTenths: 1 },
            "Soul shield was changed to its50% tooltip or interpreted P4 as seconds/level.");
        Require(catalog.Get(52930).Program is { Gaps.Count: 0 } broken
            && broken.Once.OfType<CandidateEffectTriggeredSpellCommand>().Count() == 3
            && new ClientCombatEffectCatalog(resources).ReadTriggeredEffectOnlySpell(53101, 1).PairedChargeEffects
                is { FirstEffect: 52917, FirstDurationTenths: 600, SecondEffect: 52918, SecondDurationTenths: 0, Capacity: 3 },
            "Break follow-up lost the three current paired-charge casts or confused Spell/Enchant IDs.");
        foreach (uint effect in new uint[] { 51811, 121010 })
            Require(catalog.Get(effect).Program is { Gaps.Count: 0 } dot && dot.BasicAttributes.Any(m => m.Kind == 2054),
                "Current profession DOT vulnerability did not compile into the common attribute producer.");
        foreach (var (effect, recovery) in new (uint, int)[] { (52207, 3), (52211, 6) })
            Require(catalog.Get(effect).Program is { Gaps.Count: 0 } siphon
                && siphon.PeriodicHealth.Single().CasterRecoveryRate == recovery
                && siphon.PeriodicHealth.Single().MinimumRate == -50,
                "Current Shadow Assault confused the damage coefficient and recovery percentage.");
        Require(catalog.Get(120218).Program is { Gaps.Count: > 0 }
            && catalog.Get(61319).Program is { Gaps.Count: > 0 },
            "Unsupported siphon attack terms or positive coefficients were partially accepted.");
        // Actual Shuriken failures: the selected descendant52991 used to
        // abort the parent hit, and the linked wind field's p2 was rejected.
        var shurikenAgainst = catalog.Get(52991).Program;
        Require(shurikenAgainst is { Gaps.Count: 0, AttributeAgainstTargetRateLimit: not null }
            && shurikenAgainst.BasicAttributes.Any(m => m.Kind == 2062),
            "Current2062 descendant must retain its shared target-element cap owner.");
        var windField = catalog.Get(52750).Program;
        Require(windField is { Gaps.Count: 0 } && windField.BasicAttributes.Any(m => m.Kind == 2051),
            "Current linked wind field fixed movement must compile through its ordinary macro family.");
        var movementFactory = new PlayerAttributeFactory(900, PlayerAttributeMacroFactory.QualifiedDefinitions);
        var fixedProjection = PlayerAttributeMacroFactory.Project(windField!.Definition,
            new(AttributeSourceKind.Buff, "fixed-field"), movementFactory);
        Require(fixedProjection.Complete && fixedProjection.Contributions.Single().Rule.Merge == AttributeMerge.Minimum
            && CandidatePlayerMovement.Speed(10, 80, 50, 70) == 7,
            "Fixed movement must select the active minimum and bypass additive speed buffs.");
        Require(factory.RegisteredMappings.Select(m => m.MacroKind).Distinct().Count() == factory.RegisteredMappings.Count,
            "Duplicate macro registrations.");
        Require(new uint[] { 1081, 1082, 7011, 7020 }.All(m => factory.Describe(m).Family == EffectCommandFamily.ChildEffect)
            && new uint[] { 2081, 2085, 2050, 2142 }.All(m => factory.Describe(m).Family == EffectCommandFamily.Attribute),
            "Macros must share their family handler.");
        foreach (uint kind in new uint[] { 1074, 1077 })
        {
            var p = factory.Compile(Definition(900001, Macro(1, kind, 25404, 30, 0, 0, 0, 0)));
            Require(p.Once.Count == 0 && p.MacroDiagnostics.Single().MappingStatus == EffectCommandMappingStatus.AwaitingCurrentEvidence,
                "Conflicting IDs must not silently become screen-message commands.");
        }

        // The second expansion value overflows after the first would have
        // emitted successfully. No command from that macro may survive.
        var invalid = factory.Compile(Definition(900001, Macro(1, 2142, 1, 12, 40000, 0, 0, 0),
            Macro(2, 2051, 10, 0, 0, 0, 0, 0)));
        Require(invalid.Start.Count == 0 && invalid.BasicAttributes.Count == 1 && invalid.Gaps.Count == 1
            && invalid.MacroDiagnostics.Single() is { EffectId: 900001, SourceSlot: 1, MacroKind: 2142, RawParameters.Count: 6 },
            "Late parameter failure leaked a partial expansion or lost diagnostics.");
        var shortInput = factory.Compile(Definition(900001, Macro(1, 2050, 1)));
        Require(shortInput.MacroDiagnostics.Single().Reason == "nonnumeric-or-invalid-macro-input", "Short input escaped validation.");
        var unknown = factory.Compile(Definition(900001, Macro(1, 999999, 1, 2, 3, 4, 5, 6),
            Macro(2, 2050, 10, 0, 0, 0, 0, 0)));
        Require(unknown.MacroDiagnostics.Single().MappingStatus == EffectCommandMappingStatus.Unmapped, "Unknown macro was not retained.");
        var owner = new CombatEffectEntity(123, Guid.NewGuid());
        var rejected = Runtime(new Dictionary<uint, CandidateCombatEffectProgram> { [900001] = unknown }, owner);
        Require(!rejected.Apply(900001, owner, owner, 1, 1, 10, TimeSpan.Zero).Accepted
            && rejected.Snapshot(owner).Count == 0 && rejected.ElementState(owner).Values.Count == 0,
            "A supported sibling executed despite an unknown macro.");

        var eventProgram = factory.Compile(Definition(900001, Macro(1, 2050, 10, 0, 0, 0, 0, 0),
            Macro(2, 2050, 20, 0, 0, 0, 0, 0)) with { EventMacroSlots = [2] });
        Require(eventProgram.Start.Count == 1 && eventProgram.DirectGaps!.Count == 0 && eventProgram.Gaps.Count == 1
            && eventProgram.MacroDiagnostics.Single().IsEvent, "Event macro was compiled as an ordinary command.");

        var graph = new Dictionary<uint, CandidateCombatEffectProgram>
        {
            [900001] = factory.Compile(Definition(900001, Macro(1, 7020, 900002, 900003, 900004, 0, 0, 10))),
            [900002] = factory.Compile(Definition(900002, Macro(1, 2050, 10, 0, 0, 0, 0, 0))),
            [900003] = factory.Compile(Definition(900003, Macro(1, 2050, 20, 0, 0, 0, 0, 0))),
            [900004] = factory.Compile(Definition(900004, Macro(1, 2050, 30, 0, 0, 0, 0, 0)))
        };
        var runtime = Runtime(graph, owner);
        Require(runtime.Apply(900001, owner, owner, 1, 1, 10, TimeSpan.Zero).Accepted
            && runtime.Snapshot(owner).Count == 4
            && runtime.ElementState(owner).Get(CandidateEffectElementField.ReceivedSpellRate, 1) == 60,
            "Three children did not use the common recursive execution path.");
        Require(runtime.Advance(TimeSpan.FromSeconds(1)).Accepted && runtime.Snapshot(owner).Count == 0
            && runtime.ElementState(owner).Get(CandidateEffectElementField.ReceivedSpellRate, 1) == 0,
            "Factory commands bypassed common expiry/rollback.");
        graph[900001] = factory.Compile(Definition(900001, Macro(1, 1082, 100, 900001, -1, 0, 0, 0)));
        runtime = Runtime(graph, owner);
        Require(!runtime.Apply(900001, owner, owner, 1, 1, -1, TimeSpan.Zero).Accepted && runtime.Snapshot(owner).Count == 0,
            "A recursive cycle escaped the existing Runtime graph budget.");
        var cached = catalog.Get(120678);
        Parallel.For(0, 32, _ => Require(ReferenceEquals(cached, catalog.Get(120678)), "Program cache changed under concurrent reads."));
        VerifyFrequentProfessionMappings(factory);
        WriteFrequentProfessionCoverage(resources, factory);
    }

    private static void WriteFrequentProfessionCoverage(ClientResourceCatalog resources, ClientEffectCommandFactory factory)
    {
        var definitions = new ClientCombatEffectCatalog(resources);
        var references = new List<(uint Skill, CurrentCombatEffectDefinition Definition, CurrentCombatEffectMacro Macro)>();
        foreach (var spell in resources.GetAll("C_Spell.ini"))
        {
            if (spell.ClientId is not { } skill || spell.Fields[28] is not ("2" or "18")
                || string.IsNullOrEmpty(spell.Fields[33]) || spell.Fields[33] == "0") continue;
            foreach (var effect in spell.Fields[62].Split(';', StringSplitOptions.RemoveEmptyEntries)
                .Select(v => uint.Parse(v, CultureInfo.InvariantCulture)).Distinct())
            {
                if (definitions.Get(effect).Definition is not { } definition) continue;
                foreach (var macro in definition.Macros) references.Add((skill, definition, macro));
            }
        }
        var report = references.GroupBy(r => r.Macro.Kind).Where(group => group.Select(r => r.Skill).Distinct().Count() >= 10)
            .OrderByDescending(group => group.Select(r => r.Skill).Distinct().Count()).Select(group => new
            {
                Macro = group.Key, Skills = group.Select(r => r.Skill).Distinct().Count(), Mapping = factory.Describe(group.Key),
                Slots = group.GroupBy(r => (r.Definition.EffectId, r.Macro.SourceSlot)).Select(slot =>
                {
                    var row = slot.First();
                    var isolated = factory.Compile(row.Definition with { Macros = [row.Macro],
                        EventMacroSlots = row.Definition.EventMacroSlots.Where(s => s == row.Macro.SourceSlot).ToArray() });
                    return new { Effect = row.Definition.EffectId, Slot = row.Macro.SourceSlot,
                        Skills = slot.Select(r => r.Skill).Distinct().Order().ToArray(),
                        Parameters = row.Macro.RawParameters, IsEvent = row.Definition.EventMacroSlots.Contains(row.Macro.SourceSlot),
                        DecodeQualified = isolated.Gaps.Count == 0, Diagnostics = isolated.MacroDiagnostics };
                }).OrderBy(slot => slot.Effect).ThenBy(slot => slot.Slot).ToArray()
            }).ToArray();
        Require(report.Length == 18, "Current sample frequent profession macro census changed.");
        var directory = "work/exports/v15-server_ff7e039fe330/profession-frequent-macros-20261011";
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, "current-factory-coverage.json"), JsonSerializer.Serialize(report,
            new JsonSerializerOptions { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase }));
        Console.WriteLine("Frequent profession macro census: " + string.Join(", ", report.Select(row =>
            $"{row.Macro}:{row.Skills}skills/{row.Slots.Count(slot => slot.DecodeQualified)}/{row.Slots.Length}decoded-slots")));
    }

    private static void VerifyFrequentProfessionMappings(ClientEffectCommandFactory factory)
    {
        var caster = new CombatEffectEntity(124, Guid.NewGuid());
        var victim = new CombatEffectEntity(125, Guid.NewGuid());
        var graph = new Dictionary<uint, CandidateCombatEffectProgram>();
        void Put(uint id, params CurrentCombatEffectMacro[] macros) => graph[id] = factory.Compile(Definition(id, macros));
        CandidateCombatEffectRuntime NewRuntime(Func<int, int>? draw = null)
        {
            var runtime = new CandidateCombatEffectRuntime(id => graph.TryGetValue(id, out var p)
                ? new(p, null) : new(null, "missing-fixture"), (_, _, _) => null, draw ?? (_ => 0));
            runtime.RegisterOwner(caster, SceneKnownEnchantState.KnownEmpty);
            runtime.RegisterOwner(victim, SceneKnownEnchantState.KnownEmpty);
            return runtime;
        }
        Put(900010, Macro(1, 1084, 100, 900011, 50, 10, 0, 0));
        Put(900011, Macro(1, 2050, 7, 0, 0, 0, 0, 0));
        var runtime = NewRuntime();
        Require(runtime.Apply(900010, caster, victim, 50, 1, -1, TimeSpan.Zero).Accepted
            && runtime.Snapshot(victim).Count == 0
            && runtime.Snapshot(caster).Single() is { Level: 0, Stack: 1 } child
            && child.Caster == caster && child.ExpiresAt == TimeSpan.FromSeconds(5)
            && runtime.PersistentSnapshot(caster).Single().InstanceId == child.InstanceId,
            "1084 must use caster/caster, nonzero p4 level0, tenths and its own save policy.");
        Put(900010, Macro(1, 1084, 50, 900011, 50, 0, 0, 0));
        runtime = NewRuntime(_ => 50);
        Require(runtime.Apply(900010, caster, victim, 50, 1, -1, TimeSpan.Zero).Accepted
            && runtime.Snapshot(caster).Count == 0, "1084 probability boundary must be strict.");
        Require(factory.Compile(Definition(900010, Macro(1, 1084, 100, 900011, 50, 0, 1, 0))).Gaps.Count != 0,
            "Unexplained current1084 p5 must remain a gap.");

        Put(900011, Macro(1, 2078, 0, 39813, 0, 6041, 11, 9));
        Put(900010, Macro(1, 1084, 60, 900011, 50, 0, 0, 0));
        foreach (var roll in new[] { 0, 60 })
        {
            runtime = NewRuntime(_ => roll);
            var result = runtime.ApplyBatch([new(900010, caster, victim, 50, 1, 50)], TimeSpan.Zero);
            Require(result.Accepted && runtime.Snapshot(victim).Single().Definition.EffectId == 900010
                && runtime.Snapshot(caster).Count == 0 && result.DeferredChildDiagnostics.Count == (roll == 0 ? 1 : 0),
                "Optional uncompiled summon must retain a precise diagnostic and never randomly cancel its parent debuff.");
            Require(!runtime.Apply(900011, caster, caster, 50, 1, 50, TimeSpan.Zero).Accepted,
                "An uncompiled direct summon root must still be refused.");
        }

        Put(900020, Macro(1, 2050, 1, 0, 0, 0, 0, 0));
        graph[900020] = graph[900020] with { Definition = graph[900020].Definition with { ConflictGroup = 11227, RawMaximumStack = 3 } };
        Put(900021, Macro(1, 2050, 2, 0, 0, 0, 0, 0));
        graph[900021] = graph[900021] with { Definition = graph[900021].Definition with { RawMaximumStack = 3 } };
        Put(900022, Macro(1, 1083, 11227, 50, 900021, 150, 0, 1));
        int draws = 0;
        runtime = NewRuntime(_ => { draws++; return 49; });
        Require(runtime.Apply(900020, caster, caster, 30, 3, 200, TimeSpan.Zero).Accepted, "Type fixture failed.");
        Require(runtime.Apply(900022, caster, victim, 30, 1, -1, TimeSpan.Zero).Accepted
            && draws == 1 && runtime.Snapshot(caster).Count == 0
            && runtime.Snapshot(victim).Single() is { Stack: 3, Level: 30 }
            && runtime.ElementState(victim).Get(CandidateEffectElementField.ReceivedSpellRate, 1) == 6
            && runtime.ElementState(caster).Get(CandidateEffectElementField.ReceivedSpellRate, 1) == 0,
            "1083 must look up conflict group, roll once, expand layers and roll back consumed contributions.");
        runtime = NewRuntime(_ => 50);
        Require(runtime.Apply(900020, caster, caster, 30, 3, 200, TimeSpan.Zero).Accepted
            && runtime.Apply(900022, caster, victim, 30, 1, -1, TimeSpan.Zero).Accepted
            && runtime.Snapshot(caster).Count == 0 && runtime.Snapshot(victim).Count == 0,
            "1083 consumes the matching type even after a failed roll.");
        graph.Remove(900021);
        runtime = NewRuntime();
        Require(runtime.Apply(900020, caster, caster, 30, 3, 200, TimeSpan.Zero).Accepted
            && !runtime.Apply(900022, caster, victim, 30, 1, -1, TimeSpan.Zero).Accepted
            && runtime.Snapshot(caster).Single().Stack == 3,
            "A missing1083 descendant must abort consumption atomically.");

        Put(900031, Macro(1, 2050, 1, 0, 0, 0, 0, 0));
        Put(900030, Macro(1, 7001, 1, 1, 1, 900031, 10, 1));
        runtime = NewRuntime(_ => throw new InvalidOperationException("7001 must not draw a chance."));
        Require(runtime.Apply(900030, caster, victim, 37, 1, -1, TimeSpan.Zero).Accepted
            && runtime.Snapshot(victim).Single() is { Level: 37 } targetChild && targetChild.Caster == caster,
            "7001 mode1/p6 must preserve the selected child caster and inherited level.");
        Put(900030, Macro(1, 7001, 1, 1, 1, 900031, 10, 0));
        runtime = NewRuntime();
        Require(runtime.Apply(900030, caster, victim, 37, 1, -1, TimeSpan.Zero).Accepted
            && runtime.Snapshot(victim).Single().Caster == victim, "7001 p6=0 child caster must be the victim.");
        Put(900030, Macro(1, 7002, 50, 1, 1, 0, 900031, 10));
        runtime = NewRuntime(_ => 50);
        Require(runtime.Apply(900030, caster, victim, 37, 1, -1, TimeSpan.Zero).Accepted
            && runtime.Snapshot(victim).Single() is { Level: 1 } exChild && exChild.Caster == victim,
            "7002 mode1 must use inclusive probability and literal level1.");
        Put(900030, Macro(1, 7002, 50, 1, 1, 0, 900031, 0));
        runtime = NewRuntime(_ => 51);
        Require(runtime.Apply(900030, caster, victim, 37, 1, -1, TimeSpan.Zero).Accepted
            && runtime.Snapshot(victim).Count == 0, "7002 probability failure created a child.");
        runtime = NewRuntime(_ => 50);
        Require(runtime.Apply(900030, caster, victim, 37, 1, -1, TimeSpan.Zero).Accepted
            && runtime.Snapshot(victim).Count == 0 && runtime.ElementState(victim).Values.Count == 0,
            "7002 duration0 must dispatch directly, not install a zero-duration instance.");
        Put(900030, Macro(1, 7001, 4, 0, 10, 900031, 40, 0));
        Require(graph[900030].Gaps.Count == 0, "Qualified area selection was not decoded.");
        runtime = NewRuntime();
        Require(!runtime.Apply(900030, caster, victim, 37, 1, -1, TimeSpan.Zero).Accepted
            && runtime.Snapshot(caster).Count == 0 && runtime.Snapshot(victim).Count == 0,
            "Missing scene selection owner silently collapsed area selection to the designated victim.");
        var movement = factory.Compile(Definition(900040, Macro(1, 1809, 0, 4, 0, 3, 0, 0)));
        Require(movement.Gaps.Count == 0 && movement.Movement.Single() is { Action: 110, MoveCaster: true, Speed: 100, Offset: 3 },
            "1809 must map selector4 to shared action110 and retain offset/default speed.");
        Put(900050, Macro(1, 2082, 50, -50, 0, 0, 0, 0));
        Require(graph[900050].Gaps.Count == 0 && graph[900050].LevelAttributeBasis!(1).SequenceEqual(new[] { 12, 6, 12, 12, 8, 6 }),
            "2082 must read exact current formula original11..16, not original3..8.");
        runtime = NewRuntime();
        Require(runtime.Apply(900050, caster, caster, 1, 1, 10, TimeSpan.Zero).Accepted,
            "2082 level basis failed in Runtime.");
        var state = runtime.AttributeSources(caster).Single();
        var attributeFactory = new PlayerAttributeFactory(caster.ActorId, PlayerAttributeMacroFactory.QualifiedDefinitions);
        var projection = PlayerAttributeMacroFactory.Project(state.Instance.Definition,
            new(AttributeSourceKind.Buff, "level-test"), attributeFactory, levelAttributeBasis: state.LevelAttributeBasis);
        Require(projection.Complete && projection.Contributions[0].Value == 6 && projection.Contributions[1].Value == -3,
            "2082 failed the level-dependent positive/negative flat contribution mapping.");
        var rounded = PlayerAttributeMacroFactory.Project(state.Instance.Definition,
            new(AttributeSourceKind.Buff, "round-test"), attributeFactory, levelAttributeBasis: [1, 1, 1, 1, 1, 1]);
        Require(rounded.Contributions[0].Value == 1 && rounded.Contributions[1].Value == -1,
            "2082 must round each layer away from zero before stacking.");
        Require(!runtime.Apply(900050, victim, victim, 181, 1, 10, TimeSpan.Zero).Accepted
            && runtime.Snapshot(victim).Count == 0, "2082 missing exact level silently used a nearby row.");
    }

    private static CandidateCombatEffectRuntime Runtime(Dictionary<uint, CandidateCombatEffectProgram> graph, CombatEffectEntity owner)
    {
        var runtime = new CandidateCombatEffectRuntime(id => graph.TryGetValue(id, out var p) ? new(p, null) : new(null, "missing-fixture"),
            (_, _, _) => null, _ => 0);
        runtime.RegisterOwner(owner, SceneKnownEnchantState.KnownEmpty);
        return runtime;
    }

    // Current source fixture; pending centralized execution. The high priority
    // cooldown marker must replace the hidden critical listener atomically.
    private static void VerifyIllusionEvent(ClientResourceCatalog resources, ClientCombatEffectProgramCatalog catalog)
    {
        var trigger = new ClientEquipmentEventCatalog(resources).Get(79093)!;
        Require(trigger.Program.Definition is { ConflictGroup: 39094, Priority: 1 }
            && trigger.DurationTenths == 80 && trigger.CooldownTenths == 0,
            "Event conflict group was cleared/truncated or mistaken for a timer.");
        var attacker = new CombatEffectEntity(9003, Guid.NewGuid());
        var victim = new CombatEffectEntity(9004, Guid.NewGuid());
        var runtime = new CandidateCombatEffectRuntime(catalog.Get, (_, _, _) => null, _ => 0);
        runtime.RegisterOwner(attacker, SceneKnownEnchantState.KnownEmpty);
        runtime.RegisterOwner(victim, SceneKnownEnchantState.KnownEmpty);
        var scene = new object();
        var attack = new CandidateEffectAttackContext(attacker, victim, 100, CandidateOrdinaryMeleeOutcome.Critical, 1000);
        var application = new CandidateCombatEffectApplication(trigger.EffectId, attacker, attacker, 1, 1, trigger.DurationTenths)
            { ProgramOverride = trigger.Program, AttackContext = attack };
        var first = runtime.PrepareBatch([application], TimeSpan.Zero);
        Require(first.Result.Accepted && first.Result.Outcomes.Single().Accepted
            && runtime.Snapshot(attacker).Count == 0, "Critical event refused or preparation mutated live state.");
        Require(first.TryCommitForScene(scene, () => { }), "Critical event commit failed.");
        var instances = runtime.Snapshot(attacker);
        Require(instances.All(i => i.Definition.EffectId != 79093)
            && instances.Single(i => i.Definition.EffectId == 79095) is { Definition: { ConflictGroup: 39094, Priority: 2 } }
            && instances.Single(i => i.Definition.EffectId == 79095).ExpiresAt == TimeSpan.FromSeconds(20)
            && instances.Single(i => i.Definition.EffectId == 79096).ExpiresAt == TimeSpan.FromSeconds(8),
            "The first critical did not produce both lifetimes or retained the removed listener.");
        var blocked = runtime.PrepareBatch([application], TimeSpan.FromSeconds(8));
        Require(blocked.Result.Accepted && blocked.Result.Outcomes.Single() is
            { Accepted: false, Reason: "effect-conflict-has-higher-priority-or-level" },
            "Eight-second bonus expiry incorrectly ended the20-second cooldown.");
        Require(blocked.TryCommitForScene(scene, () => { }), "Cooldown-only expiry commit failed.");
        var ready = runtime.PrepareBatch([application], TimeSpan.FromSeconds(20));
        Require(ready.Result.Accepted && ready.Result.Outcomes.Single().Accepted
            && ready.TryCommitForScene(scene, () => { }), "Cooldown expiry did not restore critical triggering.");
    }

    // Pending concentrated testing: signed HP, all-element expansion, and the
    // captured reflection basis must survive queued instance refreshes.
    private static void VerifyHurtCountTransactions(ClientEffectCommandFactory factory)
    {
        var caster = new CombatEffectEntity(9401, Guid.NewGuid());
        var victim = new CombatEffectEntity(9402, Guid.NewGuid());
        var parent = factory.Compile(Definition(900201, Macro(1, 7005, 3, 51316, 0, 1, 0, 0),
            Macro(2, 2050, 5, 0, 0, 0, 0, 0)));
        var child = factory.Compile(Definition(51316, Macro(1, 1823, 900201, 0, 0, 0, 0, 0)));
        var runtime = new CandidateCombatEffectRuntime(id => id == 900201 ? new(parent, null)
            : id == 51316 ? new(child, null) : new(null, "missing-fixture"), (_, _, _) => null, _ => 0);
        runtime.RegisterOwner(caster, SceneKnownEnchantState.KnownEmpty);
        runtime.RegisterOwner(victim, SceneKnownEnchantState.KnownEmpty);
        Require(runtime.Apply(900201, caster, victim, 20, 1, 100, TimeSpan.Zero).Accepted, "Hurt counter fixture failed.");
        var hit = new CandidateEffectAttackContext(caster, victim, 10, CandidateOrdinaryMeleeOutcome.Hit, 100);
        void Commit(CandidateEffectBatchProposal proposal)
            => Require(proposal.Result.Accepted && proposal.TryCommit(() => { }), "Hurt counter commit failed.");
        // Preparing a detached hit must not consume a live charge. A duplicate
        // proposal becomes stale after the first commit and cannot count twice.
        var first = runtime.PrepareAttackMacros(hit, TimeSpan.Zero);
        var duplicate = runtime.PrepareAttackMacros(hit, TimeSpan.Zero);
        Require(runtime.ElementState(victim).Get(CandidateEffectElementField.ReceivedSpellRate, 1) == 5,
            "Preparing a hit published removal early.");
        Commit(first);
        Require(!duplicate.TryCommit(() => { }), "Stale hit counted twice.");
        Commit(runtime.PrepareAttackMacros(hit with { Outcome = CandidateOrdinaryMeleeOutcome.Miss }, TimeSpan.Zero));
        Commit(runtime.PrepareAttackMacros(hit with { ResolvedDamage = 0 }, TimeSpan.Zero));
        Commit(runtime.PrepareAttackMacros(hit, TimeSpan.Zero));
        Require(runtime.Snapshot(victim).Any(i => i.Definition.EffectId == 900201), "Miss/zero damage consumed charges.");
        Commit(runtime.PrepareAttackMacros(hit, TimeSpan.Zero));
        Require(runtime.Snapshot(victim).Count == 0
            && runtime.ElementState(victim).Get(CandidateEffectElementField.ReceivedSpellRate, 1) == 0,
            "Threshold child failed to remove the source and its attribute contribution.");
        Require(runtime.Apply(900201, caster, victim, 20, 1, 100, TimeSpan.Zero).Accepted, "Hurt counter reapply failed.");
        Commit(runtime.PrepareAttackMacros(hit, TimeSpan.Zero));
        Require(runtime.Snapshot(victim).Count == 1, "Reapplied instance inherited an old consumed counter.");
    }

    private static void VerifySetAttackCompletion(ClientEffectCommandFactory factory)
    {
        var fixedDamage = factory.Compile(Definition(900080, Macro(1, 3002, -77, -77, 0, 0, 0, 0)));
        Require(fixedDamage.Gaps.Count == 0 && fixedDamage.Once.OfType<CandidateEffectPeriodicHealthAction>().Single()
            is { EffectKind: 2, FixedDamageAmount: 77, FixedHealthAmount: null }, "Negative fixed HP was rejected by the buff header or became healing.");
        var flatHeal = factory.Compile(Definition(900081, Macro(1, 1001, 77, 77, 0, 0, 0, 0)));
        Require(flatHeal.Gaps.Count == 0 && flatHeal.Once.OfType<CandidateEffectPeriodicHealthAction>().Single()
            is { EffectKind: 1, FixedHealthAmount: 77 }, "Flat HP became a max-HP percentage.");
        var reflection = factory.Compile(Definition(900082, Macro(1, 2037, 50, 50, 0, 0, 0, 0)) with { RawMaximumStack = 2 });
        var attacker = new CombatEffectEntity(9001, Guid.NewGuid());
        var victim = new CombatEffectEntity(9002, Guid.NewGuid());
        var roll = 49;
        var runtime = new CandidateCombatEffectRuntime(_ => new(reflection, null), (_, _, _) => null, _ => roll);
        runtime.RegisterOwner(attacker, SceneKnownEnchantState.KnownEmpty);
        runtime.RegisterOwner(victim, SceneKnownEnchantState.KnownEmpty);
        Require(runtime.Apply(900082, victim, victim, 1, 1, 100, TimeSpan.Zero).Accepted, "Reflection install failed.");
        var captured = runtime.Snapshot(victim).ToArray();
        Require(runtime.Apply(900082, victim, victim, 1, 1, 100, TimeSpan.Zero).Accepted, "Reflection refresh failed.");
        var attack = new CandidateEffectAttackContext(attacker, victim, 101, CandidateOrdinaryMeleeOutcome.Hit, 1000);
        var proposal = runtime.PrepareDamageReflection(attack, captured, TimeSpan.Zero);
        Require(proposal.Result.Accepted && proposal.Result.WorldActions.Single() is { Caster: var caster, Target: var target,
                Command: CandidateEffectMultiStrokeHit { Damage: 50 } } && caster == victim && target == attacker,
            "Reflection used the refreshed stack, rounded percentage, or reversed owner incorrectly.");
        roll = 50;
        Require(runtime.PrepareDamageReflection(attack, captured, TimeSpan.Zero).Result.WorldActions.Count == 0,
            "Reflection probability boundary must be strict.");
        Require(runtime.PrepareDamageReflection(attack with { ResolvedDamage = 0 }, captured, TimeSpan.Zero)
            .Result.WorldActions.Count == 0, "Zero damage reflected a hit.");
    }
    private static CurrentCombatEffectMacro Macro(int slot, uint kind, params decimal[] values) => new(slot, kind,
        Array.AsReadOnly(values.Select(v => v.ToString(CultureInfo.InvariantCulture)).ToArray()), new(kind, Array.AsReadOnly(values)));
    private static CurrentCombatEffectDefinition Definition(uint id, params CurrentCombatEffectMacro[] macros) => new(id,
        id.ToString(CultureInfo.InvariantCulture), 1, 1, 0, 0, 0, 0, 1, Array.AsReadOnly(macros), [], 0, 0,
        new('a', 64), new('b', 64), Array.AsReadOnly(Enumerable.Repeat("", 63).ToArray()));
    private static void Require(bool condition, string message)
    { if (!condition) throw new InvalidOperationException(message); }

    // Added20261013; pending centralized execution, not run during development.
    private static void VerifyProfessionSummonMappings(ClientResourceCatalog resources, ClientEffectCommandFactory factory)
    {
        var definitions = new ClientCombatEffectCatalog(resources);
        foreach (var (effectId, kind, controller, lifetime) in new (uint, uint, ushort, int)[]
            { (51904, 2077, 8, 0), (52114, 2077, 0, 0), (52503, 2077, 11, 0), (52007, 1080, 12, 40), (52823, 1080, 8, 300) })
        {
            var current = definitions.Get(effectId).Definition!;
            var isolated = current with { Macros = [current.Macros.First(m => m.Kind == kind)], EventMacroSlots = [] };
            var plan = factory.Compile(isolated);
            Require(plan.Gaps.Count == 0 && plan.Once.Single() is CandidateEffectSummonCommand
                { IsOwned: true, UseCharacterLevel: false } summon && summon.OwnedType == controller
                && summon.LifetimeTenths == lifetime && summon.IndependentLifetime == (kind == 1080),
                $"Current summon{kind}/{effectId} confused selector, level basis, ownership or lifetime units.");
        }
        foreach (uint effectId in new uint[] { 52107, 51212 })
        {
            var current = definitions.Get(effectId).Definition!;
            var isolated = current with { Macros = [current.Macros.Single(m => m.Kind == 1999)], EventMacroSlots = [] };
            var plan = factory.Compile(isolated);
            Require(plan.Gaps.Count == 0 && plan.Once.Single() is CandidateEffectTriggeredSpellCommand linked
                && linked.Resolve(1).TargetMode == (effectId == 52107 ? 1u : 4u)
                && linked.NativeSecondFlag == (effectId == 51212),
                $"1999/{effectId} current link/flag: gaps={string.Join(';', plan.Gaps)}; commands={string.Join(';', plan.Once.Select(c => c.ToString()))}");
        }
        var damage = factory.Compile(Definition(900001, Macro(1, 1999, 52993, 0, 0, 0, 0, 0)));
        Require(damage.Gaps.Count != 0 && damage.Once.Count == 0, "Unqualified1999 damage branch emitted a partial effect-only cast.");
        var extra = factory.Compile(Definition(900001, Macro(1, 2077, 0, 38001, 1, 0, 0, 7)));
        Require(extra.Gaps.Count != 0 && extra.Once.Count == 0, "Unknown summonP3 was discarded.");
    }
}
