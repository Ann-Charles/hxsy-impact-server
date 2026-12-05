using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence.ClientData;

internal static partial class SelfSpellHitSourceTests
{
    private static void VerifyCapabilitySelectionBoundaries(ClientResourceCatalog resources)
    {
        var programs = new ClientCombatEffectProgramCatalog(new(resources), new(resources));
        var eventSource = programs.GetDefinition(51845).Definition!;
        Require(eventSource is { Kind: 1, EventKind: 2, EventMacroSlots.Count: 1 }
            && eventSource.EventMacros.Single().Kind == 1999,
            "The current non-attribute event source changed identity/capability.");
        var compileCalls = 0;
        CandidateCombatEffectProgramLookup NeverCompile(uint id)
        { compileCalls++; throw new InvalidOperationException($"Non-attribute source{id} reached the pure-attribute compiler."); }
        Require(PlayerSkillExecutionAdapter.TrySelectSelfSpellHitAttributeSources(
            [new(2, 51804, 51845, 300), new(2, 51804, 51845, 400)], programs.GetDefinition, NeverCompile,
            programs.CommandFactory.Describe, out var selected, out var reason) && selected.Length == 0 && compileCalls == 0,
            "An event source's compile/duration semantics vetoed pure-attribute selection: " + reason);

        var pure = programs.GetDefinition(121034).Definition!;
        Require(PlayerSkillExecutionAdapter.TrySelectSelfSpellHitAttributeSources(
            [new(2, 51804, 51845, 300), new(2, 51804, 51845, 400), new(1, 52554, 121034, -2)],
            programs.GetDefinition, id => id == 51845 ? NeverCompile(id) : programs.Get(id), programs.CommandFactory.Describe,
            out selected, out reason) && selected is [{ EffectId: 121034, DurationTenths: -2 }] && compileCalls == 0,
            "A non-attribute duration conflict contaminated a valid pure-attribute candidate: " + reason);
        var unknown = pure with { Macros = [pure.Macros[0] with { Kind = uint.MaxValue }] };
        Require(!PlayerSkillExecutionAdapter.TrySelectSelfSpellHitAttributeSources([new(1, 52554, 121034, -2)],
            _ => new(unknown, null), NeverCompile, programs.CommandFactory.Describe, out _, out reason)
            && reason?.Contains("attribute-capability-unavailable", StringComparison.Ordinal) == true && compileCalls == 0,
            "An unknown pure-attribute capability was silently skipped.");
        Require(!PlayerSkillExecutionAdapter.TrySelectSelfSpellHitAttributeSources([new(1, 52554, 121034, -2)],
            _ => new(null, "fixture-current-definition-missing"), NeverCompile, programs.CommandFactory.Describe,
            out _, out reason) && reason?.Contains("fixture-current-definition-missing", StringComparison.Ordinal) == true,
            "A missing child source was silently treated as another capability.");
        Require(!PlayerSkillExecutionAdapter.TrySelectSelfSpellHitAttributeSources([new(1, 52554, 121034, -2)],
            programs.GetDefinition, _ => new(null, "fixture-pure-attribute-program-missing"), programs.CommandFactory.Describe,
            out _, out reason) && reason?.Contains("fixture-pure-attribute-program-missing", StringComparison.Ordinal) == true,
            "A genuine pure-attribute compile failure was silently skipped.");
        Require(!PlayerSkillExecutionAdapter.TrySelectSelfSpellHitAttributeSources([new(1, 52554, 121034, -2)],
            programs.GetDefinition, _ => new(programs.Get(121034).Program! with { Gaps = ["fixture-pure-attribute-gap"] }, null),
            programs.CommandFactory.Describe, out _, out reason)
            && reason?.Contains("fixture-pure-attribute-gap", StringComparison.Ordinal) == true,
            "A genuine pure-attribute program gap was silently skipped.");
        Require(!PlayerSkillExecutionAdapter.TrySelectSelfSpellHitAttributeSources(
            [new(1, 52554, 121034, -2), new(1, 52554, 121034, 300)], programs.GetDefinition, programs.Get,
            programs.CommandFactory.Describe, out _, out reason) && reason == "self-spell-hit-source-duration-conflict",
            "Pure-attribute source duration conflicts lost their explicit diagnostic.");

        var f = new Fixture(resources, withRoadSource: true);
        var definition = f.Services.Definitions.Get(52554, 1)!;
        Require(!PlayerSkillExecutionAdapter.TryCreateSelfSpellHitAttributeApplications(definition, f.Self, null,
            [new(1, definition.SpellGroup, 121034, -2)], programs, out _, out reason)
            && reason == "self-spell-hit-source-frame-unqualified", "A pure rider accepted a missing real source frame.");
        Require(!PlayerSkillExecutionAdapter.TryCreateSelfSpellHitAttributeApplications(definition with { FormulaKey = 0 }, f.Self,
            f.Frame, [], programs, out _, out reason) && reason == "self-spell-hit-reference-level-unavailable",
            "A pure rider accepted a missing authoritative reference level.");
        var eventDefinition = f.Services.Definitions.Get(51804, 1)! with { FormulaKey = 0 };
        Require(PlayerSkillExecutionAdapter.TryCreateSelfSpellHitAttributeApplications(eventDefinition, f.Self, null,
            [new(2, 51804, 51845, 300), new(2, 51804, 51845, 400)], programs, out var applications, out reason)
            && applications.Length == 0, "An unrelated event acquired a pure-rider frame/level/duration gate: " + reason);
        Console.WriteLine("SELF2215 capability boundaries: non-attribute event never compiles here; missing/unknown/pure failures and pure-only frame/level/duration gates retained.");
    }

    private static void VerifyCurrentFourProfessionQualification(ClientResourceCatalog resources)
    {
        var scopes = new (uint Mask, ushort[] Skills)[]
        {
            (131072, Enumerable.Range(52551, 11).Concat(Enumerable.Range(52981, 3)).Concat(Enumerable.Range(52987, 5))
                .Concat([52992, 52884, 52885, 53000]).Select(id => (ushort)id).ToArray()),
            (1, Enumerable.Range(51801, 11).Select(id => (ushort)id).ToArray()),
            (2048, Enumerable.Range(52501, 13).Concat(Enumerable.Range(52845, 3)).Select(id => (ushort)id).ToArray()),
            (4, Enumerable.Range(51501, 11).Concat(Enumerable.Range(52873, 3)).Select(id => (ushort)id).ToArray())
        };
        var checkedSkills = 0; var selfSkills = 0;
        foreach (var (mask, skills) in scopes)
        {
            // Exercise the additive helper with a complete current right60
            // source plan. The 64 definitions include mutually exclusive
            // keys; this does not claim that this one profile grants them all.
            var f = new Fixture(resources, withRoadSource: mask == 131072, classMask: mask, expertBranch: 1);
            Require(f.Frame.CanCalculateCombat, $"Current class{mask} complete source plan is not qualified.");
            foreach (var skill in skills)
            {
                var definition = f.Services.Definitions.Get(skill, 1, out var reason);
                Require(definition is not null, $"Current active key{skill} was not mapped: {reason}");
                Require(PlayerSkillExecutionAdapter.TryCreateSelfSpellHitAttributeApplications(definition!, f.Self, f.Frame, [],
                    f.Services.Effects.Programs, out var applications, out reason),
                    $"The additive self capability vetoed current class{mask}/skill{skill}: {reason}");
                if (definition!.TargetMode == 1) selfSkills++;
                else Require(applications.Length == 0, $"Non-self key{skill} acquired a self rider.");
                if (skill == 52554) Require(applications.Any(item => item.EffectId == 121034),
                    "The real Whip Road pure-attribute rider was lost while repairing another capability.");
                checkedSkills++;
            }
        }
        Require(checkedSkills == 64 && selfSkills == 8, "The explicit four-profession 64-key/eight-self scope changed.");
        Console.WriteLine("SELF2215 helper isolation:64 current definitions/eight targetMode1 keys against complete right60 frames; no claim of simultaneous grants or gameplay acceptance.");
    }

    private static void VerifyDualBladeRightSelfSource(ClientResourceCatalog resources)
    {
        var f = new Fixture(resources, withRoadSource: false, classMask: 1, expertBranch: 1);
        Require(f.Frame.CanCalculateCombat && f.Frame.Skills.HitEffects.Any(hit => hit.SpellGroup == 51804
            && hit.EffectId == 51845 && hit.DurationTenths == 300)
            && f.Frame.Totals.SelectMany(total => total.Sources).Any(row => row.Source.Kind == AttributeSourceKind.Passive
                && row.EffectId == 50750 && row.SourceSlot == 2 && row.MacroKind == 2215),
            "The actual dual-blade right60 source plan omitted50750/2215/51845.");
        var executable = f.Prepare(51804, self: true);
        var commits = 0;
        var error = f.World.TryBeginPlayerCenteredSkill(f.Player, executable, () => { commits++; return new(true); }, out var plan);
        Require(error is null && plan is not null, "An unrelated event refused the legal purple self skill: " + error);
        for (var tick = 0; tick < 300 && !f.HasCut(plan!); tick++) f.Step(10);
        Require(f.HasCut(plan!) && commits == 1 && f.Roots.Contains(51804)
            && f.Runtime.KnownState(f.Self).TypeStacks.GetValueOrDefault(11804u) > 0,
            "The real purple self root/type was not committed once.");
        var selfGraph = f.Runtime.Snapshot(f.Self);
        Require(new uint[] { 51804, 120512, 51127 }.All(id => selfGraph.Any(instance => instance.Definition.EffectId == id
                && instance.Caster == f.Self)),
            "The legal purple self root lost its actual1081 children or assigned them to another owner.");
        f.Step(1000);
        var attack = f.Prepare(51806, self: false);
        Require(f.World.TryGetBiologyCombatTarget(f.Player, f.Target.ActorId, out var target), "Purple follow-up target disappeared.");
        var attackCommits = 0;
        error = f.World.TryBeginPlayerTargetSkill(f.Player, target!, f.Scene.CombatProfiles[47941].Attributes, attack,
            () => { attackCommits++; return new(true); }, out var attackPlan);
        Require(error is null && attackPlan is not null, "The purple source no longer qualified its ordinary follow-up: " + error);
        for (var tick = 0; tick < 300; tick++) f.Step(10);
        Require(attackCommits == 1 && f.World.Snapshot().PlayerSkillEvents!.Any(item => item.Plan.CastId == attackPlan!.CastId
            && item.Kind == SceneOrdinaryCombatEventKind.CutCommitted && item.HealthChange?.ActualDamage > 0),
            "The purple follow-up lost its actual body damage or repeated its admission callback.");
        f.AssertNoFaults();
        Console.WriteLine("SELF2215 dual right60: real50750/51845 source retained,51804 root/type and51806 follow-up damage commit once; event capability itself is separate.");
    }
}
