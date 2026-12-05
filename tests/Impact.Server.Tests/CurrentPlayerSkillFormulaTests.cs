using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;

internal static class CurrentPlayerSkillFormulaTests
{
    public static Task Run()
    {
        var resources = new ClientResourceCatalog("work/runtime/sqlite/impact_client_18_0_1_58.db",
            "21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2",
            "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388");
        var learned = new ClientSkillCatalog(resources);
        var catalog = new ClientTargetedSkillCatalog(resources);
        var plain = new CurrentPlayerSkillFormulaModifiers(0, 0, 0, "explicit plain source fixture");
        PlayerSkillLearningAssessment Registration(ushort raw) => learned.AssessLearning(51501,
            new(20, 4, 0, new Dictionary<ushort, ushort> { [51501] = raw }));
        var registration = Registration(7);
        var effects = new CurrentSkillEffectCatalog(resources);
        VerifySceneMotionFormulaQualification(effects);
        var equipmentEvents = new ClientEquipmentEventCatalog(resources);
        foreach (uint effectId in new uint[] { 42619, 42620 })
        {
            var triggered = new SceneKnownEnchantState(true, new Dictionary<uint, ushort> { [effectId] = 3 })
            {
                EquipmentEventPrograms = new Dictionary<uint, CandidateCombatEffectProgram>
                    { [effectId] = equipmentEvents.Get(effectId)!.Program }
            };
            Require(effects.TryQualifyOrdinarySpellTarget(triggered, out var targetReason),
                $"An executed fixed-health equipment event blocked later target skills: {targetReason}");
            Require(effects.TryQualifyUnmodifiedSpellSource(triggered, out _, out var sourceReason),
                $"An executed fixed-health equipment event blocked later source skills: {sourceReason}");
            Require(!effects.TryQualifyOrdinarySpellTarget(new(true,
                    new Dictionary<uint, ushort> { [effectId] = 1 }), out _),
                "A bare parent event marker gained the qualified runtime event program.");
        }
        var stacks = new Dictionary<uint, ushort> { [120679] = 1, [120675] = 2 };
        Require(effects.TryQualifyUnmodifiedSpellSource(new(true, stacks), out var unmodified, out var modifierReason)
            && unmodified is { Formula.GlobalLevel: 0, Formula.SpellGroupLevel: 0, Formula.SkillKindLevel: 0,
                Duration.SpellAdditionTenths: 0, Duration.GroupAdditionTenths: 0 },
            $"Known element-only effects incorrectly required an empty source: {modifierReason}");
        Require(catalog.GetRegistered(51501, registration, unmodified!.Formula, out _) is { FormulaKey: 7 },
            "An element-only source effect changed the registered formula selection.");
        Require(effects.TryQualifyUnmodifiedPhysicalSpellSource(new(true, stacks), out _, out _),
            "Current element1..6-only commands incorrectly modified physical spell0.");
        stacks[120679] = 3;
        Require(unmodified.State.Stacks[120679] == 1, "Qualified source modifier snapshot retained a caller-owned dictionary.");
        foreach (var unavailableState in new[]
        {
            new SceneKnownEnchantState(false, new Dictionary<uint, ushort>()),
            new(true, new Dictionary<uint, ushort> { [0] = 1 }),
            new(true, new Dictionary<uint, ushort> { [120679] = 0 }),
            new(true, new Dictionary<uint, ushort> { [120679] = ushort.MaxValue }),
            new(true, new Dictionary<uint, ushort> { [uint.MaxValue] = 1 }),
            new(true, new Dictionary<uint, ushort> { [51244] = 1 })
        })
            Require(!effects.TryQualifyUnmodifiedSpellSource(unavailableState, out _, out _),
                $"Unknown, invalid, event or unimplemented source effect became an absent spell modifier: complete={unavailableState.IsComplete}; effects={string.Join(',', unavailableState.Stacks.Select(value => $"{value.Key}/{value.Value}"))}.");
        var definition = catalog.GetRegistered(51501, registration, plain, out var reason);
        Require(definition is { FormulaKey: 7, RegisteredFormulaSelection.RegisteredRawValue: 7 }
            && definition.Damage.OnceDamage == catalog.Get(51501, 7)!.Damage.OnceDamage,
            $"Registered rank7 was replaced with character level20: {reason}");
        Require(catalog.GetRegistered(51501, registration, new(2, 3, -1, "explicit three modifiers"), out _) is { FormulaKey: 11 },
            "Global, group14 and kind0 contributions were not combined.");
        var caster = new CombatEffectEntity(100, Guid.NewGuid());
        var target = new CombatEffectEntity(200, Guid.NewGuid());
        var durations = new CandidateSpellRootDurationModifiers(0, 0, "explicit plain duration fixture");
        var admission = definition!.EffectIds.Where(id => id != 0).Distinct().ToDictionary(id => id,
            _ => new CandidateSpellRootEffectEligibility(true, true, "explicit isolated root admission"));
        var roots = CandidatePlayerSpellEffectRoots.CreateRegistered(definition, caster, target, durations, admission);
        Require(roots.Count > 0 && roots.All(root => root.Level == 7 && root.StackDelta == 1),
            "Registered roots used actor level20 or a fixed level instead of selected reference7.");
        var adjusted = catalog.GetRegistered(51501, registration, new(2, 3, -1, "explicit three modifiers"), out _)!;
        Require(CandidatePlayerSpellEffectRoots.CreateRegistered(adjusted, caster, target, durations, admission)
            .All(root => root.Level == 11), "Roots ignored the selected adjusted formula reference.");
        foreach (var invalid in new[]
        {
            catalog.Get(51501, 7)!, definition with { FormulaKey = 1 },
            definition with { RegisteredFormulaSelection = definition.RegisteredFormulaSelection! with { SkillId = 51502 } },
            definition with { RegisteredFormulaSelection = definition.RegisteredFormulaSelection! with { SkillKind = 18 } },
            definition with { RegisteredFormulaSelection = definition.RegisteredFormulaSelection! with { FormulaKey = 0 } },
            definition with { FormulaSha256 = "" },
            definition with { RegisteredFormulaSelection = definition.RegisteredFormulaSelection! with
                { Modifiers = plain with { GlobalLevel = null } } }
        })
        {
            try
            {
                CandidatePlayerSpellEffectRoots.CreateRegistered(invalid, caster, target, durations, admission);
                throw new InvalidOperationException("An unqualified reference reached registered root execution.");
            }
            catch (InvalidDataException) { }
        }
        Require(!CurrentPlayerSkillFormula.TrySelect(Registration(0), plain, out _, out _),
            "A zero registration bypassed the current not-registered learning boundary.");
        foreach (var (raw, global, signed, key) in new (ushort, int, short, ushort)[]
            { (1, -1, 0, 1), (65535, 0, -1, 1), (32767, 1, short.MinValue, 1), (1, int.MaxValue, 0, 1), (2, -1, 1, 1) })
        {
            Require(CurrentPlayerSkillFormula.TrySelect(Registration(raw), plain with { GlobalLevel = global }, out var selected, out _)
                && selected!.SignedLevelBeforeFloor == signed && selected.FormulaKey == key,
                $"Native WORD wrap or signed minimum differs from current instructions: registered={raw}; global={global}.");
        }
        foreach (var unavailable in new CurrentPlayerSkillFormulaModifiers?[]
            { null, plain with { GlobalLevel = null }, plain with { SpellGroupLevel = null },
                plain with { SkillKindLevel = null }, plain with { Provenance = "" } })
            Require(!CurrentPlayerSkillFormula.TrySelect(registration, unavailable, out _, out _),
                "Unavailable level modifiers silently became zero.");
        var unregistered = learned.AssessLearning(51501, new(20, 4, 0, new Dictionary<ushort, ushort>()));
        Require(catalog.GetRegistered(51501, unregistered, plain, out _) is null,
            "Unregistered skill received the client's role-level display fallback.");
        foreach (var status in new[] { PlayerSkillLearningStatus.BelowRequiredLevel, PlayerSkillLearningStatus.OtherProfession })
            Require(!CurrentPlayerSkillFormula.TrySelect(registration with { Status = status }, plain, out _, out _),
                "Formula qualification bypassed learning eligibility.");
        Require(!CurrentPlayerSkillFormula.TrySelect(registration with { Definition = registration.Definition! with { Kind = 7 } },
            plain, out _, out _), "Special skill family reused the ordinary registration branch.");
        var wrongSource = registration with { Definition = registration.Definition! with
            { Source = registration.Definition!.Source! with { SourceSha256 = "wrong-version" } } };
        Require(catalog.GetRegistered(51501, wrongSource, plain, out _) is null
            && catalog.GetRegistered(51502, registration, plain, out _) is null,
            "Foreign registration identity reached current Formula mapping.");
        Require(catalog.GetRegistered(51501, Registration(30000), plain, out reason) is null
            && reason == "missing-authoritative-formula-key", "Missing formula fell back to rank1 or character level.");

        // This explicitly qualified timing fixture grants no growth/equipment eligibility.
        var profile = CharacterInitialProfile.Create(4) with
        {
            Level = 20, Provenance = "synthetic timing-only level20 profile",
            EquipmentAttributeBaseline = new(4, 20, new(100, 0, 0, 351, 0, 0), 0,
                100, 0, 0, 10, "synthetic timing-only level20 profile", "explicit isolated timing source")
        };
        Require(PlayerOffensiveCacheSnapshot.TryCreate(profile, out var cache), "Timing source cache fixture failed.");
        var timing = new ClientPlayerSkillTimingCatalog(resources);
        foreach (var id in new ushort[] { 62048, 62049 })
        {
            var utilityLearning = learned.AssessLearning(id,
                new(20, 4, 0, new Dictionary<ushort, ushort> { [id] = 1 }));
            var utility = catalog.GetRegistered(id, utilityLearning, plain, out var utilityReason);
            Require(utility is { IsSelfMovementUtility: true, RegisteredFormulaSelection.FormulaKey: 1 },
                $"Registered utility lost its common formula/source mapping: {utilityReason}");
            var utilityRoots = CandidatePlayerSpellEffectRoots.CreateRegistered(utility!, caster, caster, durations,
                utility!.EffectIds.ToDictionary(effectId => effectId, _ => new CandidateSpellRootEffectEligibility(true, true, "registered utility fixture")));
            Require(utilityRoots.Count == utility.EffectIds.Count && utilityRoots.All(root => root.Level == 1),
                "Utility roots did not consume the registered common formula selection.");
            Require(!learned.AssessLearning(id, new(20, 4, 0, new Dictionary<ushort, ushort>())).MeetsKnownConditions,
                "A utility definition implicitly granted learning.");
            for (var body = 0; body < 4; body++)
            {
                var appearance = new byte[32]; appearance[28] = (byte)(body << 4);
                Require(timing.TryCreateQualified(profile, appearance, utility!, new(20, 20, 100, 0, 100, 0, 0),
                    cache!, .4f, 0, new(0, 0, 0, "registered self movement utility"), out var utilityProfile, out utilityReason)
                    && utilityProfile!.HitOffsets.Count > 0,
                    $"Utility timeline missing for body{body}: {utilityReason}");
            }
            Require(catalog.GetRegistered(id, utilityLearning with { Definition = utilityLearning.Definition! with
                { Source = utilityLearning.Definition!.Source! with { SourceSha256 = "wrong-version" } } }, plain, out _) is null,
                "Foreign utility provenance reached execution.");
        }
        var rankTwo = catalog.GetRegistered(51501, Registration(2), plain, out _)!;
        var gate = (int)MathF.Round(float.Parse(rankTwo.RawFields[9], System.Globalization.CultureInfo.InvariantCulture),
            MidpointRounding.AwayFromZero);
        Require(timing.TryCreateQualified(profile, new byte[32], rankTwo, new(20, 20, 100, 0, 100, 0, 0),
            cache!, .4f, .4f, new(0, 0, gate, "qualified low-level fixture"), out var result, out reason)
            && result!.Definition.FormulaKey == 2, $"Timing conflated formula rank with character level: {reason}");
        var fixedCooldown = rankTwo with { CooldownTenths = 100, DefinitionFlags = rankTwo.DefinitionFlags | 0x8000000UL };
        Require(timing.TryCreateQualified(profile, new byte[32], fixedCooldown, new(20, 20, 100, 0, 100, 0, 0),
            cache!, .4f, .4f, new(500, 20, gate, "fixed cooldown with nonzero corrections"), out var fixedResult, out reason)
            && fixedResult!.CooldownTenths == 100, $"Fixed cooldown consumed speed/effect/group10: {reason}");
        Require(timing.TryCreateQualified(profile, new byte[32], fixedCooldown with
            { DefinitionFlags = fixedCooldown.DefinitionFlags & ~0x8000000UL }, new(20, 20, 100, 0, 100, 0, 0),
            cache!, .4f, .4f, new(500, 20, gate, "ordinary cooldown corrections"), out var normalResult, out reason)
            && normalResult!.CooldownTenths == 70, $"Ordinary cooldown correction was disabled: {reason}");
        var high = profile with { Level = 100, EquipmentAttributeBaseline = profile.EquipmentAttributeBaseline! with { Level = 100 } };
        Require(PlayerOffensiveCacheSnapshot.TryCreate(high, out var highCache), "Explicit high-level test cache failed.");
        Require(!timing.TryCreateQualified(high, new byte[32], rankTwo,
            new(100, 100, 100, 0, 100, 0, 0), highCache!, .4f, .4f, new(0, 0, gate, "unknown high-level divisor"), out _, out _),
            "Unknown high-level cooldown branch was inferred from low-level demand.");
        return Task.CompletedTask;
    }

    private static void Require(bool condition, string message)
    { if (!condition) throw new InvalidOperationException(message); }

    private static void VerifySceneMotionFormulaQualification(CurrentSkillEffectCatalog effects)
    {
        foreach (var id in new uint[] { 58078, 58076, 62005, 62049, 120683 })
        {
            var state = new SceneKnownEnchantState(true, new Dictionary<uint, ushort> { [id] = 1 });
            Require(effects.TryQualifyUnmodifiedSpellSource(state, out var source, out var reason)
                && source is { Formula.GlobalLevel: 0, Formula.SpellGroupLevel: 0, Formula.SkillKindLevel: 0,
                    Duration.SpellAdditionTenths: 0, Duration.GroupAdditionTenths: 0 }
                && effects.TryQualifyOrdinarySpellTarget(state, out _),
                $"Compiled control/motion demanded an unknown spell formula: effect={id}; reason={reason}.");
        }
        var burst = effects.Programs.Get(58078).Program!;
        var floating = burst.Definition.Macros.Single(macro => macro.Kind == 2000);
        SceneKnownEnchantState Override(CandidateCombatEffectProgram program) => new(true,
            new Dictionary<uint, ushort> { [burst.Definition.EffectId] = 1 })
        { EquipmentEventPrograms = new Dictionary<uint, CandidateCombatEffectProgram> { [burst.Definition.EffectId] = program } };
        foreach (var invalid in new[]
        {
            burst with { Gaps = ["unresolved-motion-consumer"] },
            burst with { Once = burst.Once.Where(command => command.SourceSlot != floating.SourceSlot).ToArray() },
            burst with { GeneratedStart = burst.GeneratedStart.Select(command => command with
                { Kind = (CandidateGeneratedSystemEffectKind)int.MaxValue }).ToArray() },
            burst with { Controls = burst.Controls.Where(command => command.Control != CandidateEffectControl.NoMagic).ToArray() },
            burst with { Definition = burst.Definition with
                { Macros = burst.Definition.Macros.Select(macro => macro == floating ? macro with { Kind = uint.MaxValue } : macro).ToArray() } }
        })
            Require(!effects.TryQualifyUnmodifiedSpellSource(Override(invalid), out _, out _),
                "A gap, missing compiled command/control or unknown macro/generated kind borrowed the motion family's formula qualification.");
    }
}
