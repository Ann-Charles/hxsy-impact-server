using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;

internal static class UnifiedModifierDamageTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UnixEpoch;
    private static readonly CandidatePlayerSkillElementModifiers Baseline = new(false, 20, 0, 0, 300,
        0, 0, 0, false, 25, 0, 0, "Qualified fixture empty elemental baseline");
    private static readonly CandidatePlayerSkillDamageInputs Spell = new(100, 0, 0, 0, 2, 0, 0, 0, 0)
        { ElementModifiers = Baseline };
    private static readonly CandidatePlayerSkillAttacker Attacker = new(1, 1, 100, 0, 100, 0, 0);
    private static readonly CandidatePlayerMeleeTarget Target = new(1, 1, 0, 0);
    private static readonly AttributeCondition SourceContext = new(SkillElement: 2, TargetAttribute: 0, TargetCategory: "ordinary");
    private static readonly AttributeCondition TargetContext = new(SkillElement: 2, SkillGroup: 52101, AttackerCategory: "hostile-player");

    public static Task Run()
    {
        var resources = new ClientResourceCatalog(ClientResourceIdentity.DatabasePath(Directory.GetCurrentDirectory()),
            ClientResourceIdentity.GameSha256, ClientResourceIdentity.PackageIndexSha256);
        var effects = new ClientCombatEffectCatalog(resources);
        var commands = new ClientEffectCommandFactory(effects, new(resources));
        var template = effects.Get(51205).Definition!;
        Require(effects.HasCurrentSpellGroup(52101), "Fixture group is absent from the current canonical source.");
        CurrentCombatEffectMacro Macro(int slot, uint kind, params decimal[] p) => new(slot, kind,
            p.Select(v => v.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToArray(), new(kind, p));
        var sourceEffect = template with { EventMacroSlots = [], Macros = [Macro(1, 2142, 2, 10, 100, 50, 0, 0)] };
        var targetEffect = template with { EventMacroSlots = [], Macros = [Macro(1, 2050, 0, -20, 0, 0, 0, 0),
            Macro(2, 2217, 52101, 0, 0, 0, 0, 50)] };
        AttributeMacroProjection Project(CurrentCombatEffectDefinition effect, AttributeSource source, PlayerAttributeFactory factory,
            DateTimeOffset? expiry = null) => PlayerAttributeMacroFactory.Project(effect, source, factory, expiry,
                damageRateLimit: effects.AttributeDamageRateLimit, spellGroupExists: effects.HasCurrentSpellGroup);
        foreach (var kind in new[] { AttributeSourceKind.Equipment, AttributeSourceKind.Passive, AttributeSourceKind.Buff })
        {
            var source = Factory(1); var target = Factory(2, core: false);
            var producer = new AttributeSource(kind, "same-macro/" + kind);
            var outgoing = Project(sourceEffect, producer, source); var incoming = Project(targetEffect, producer, target);
            Require(outgoing.Complete && incoming.Complete, "Shared source projection retained a supported modifier gap.");
            PlayerAttributeMacroFactory.ReplaceCompleteSource(source, producer, outgoing);
            PlayerAttributeMacroFactory.ReplaceCompleteSource(target, producer, incoming);
            var sourceFrame = source.ReadSnapshot(Now); var targetFrame = target.ReadSnapshot(Now);
            var result = Skill(sourceFrame, targetFrame);
            Require(result.ResolvedDamage == 198 && result.Inputs!.ReceivedSpellGroupRate == 50
                && result.Inputs.ElementModifiers!.TargetSpellElementRate == -20,
                $"{kind} did not preserve group-before-element-before-critical: {result.ResolvedDamage}");
            PlayerAttributeMacroFactory.ReplaceCompleteSource(source, producer, outgoing);
            PlayerAttributeMacroFactory.ReplaceCompleteSource(target, producer, incoming);
            Require(ReferenceEquals(sourceFrame, source.ReadSnapshot(Now)) && ReferenceEquals(targetFrame, target.ReadSnapshot(Now)),
                "An identical publication stacked a source or changed its frame.");
            var neutralElement = Skill(sourceFrame, targetFrame, Spell with { Attribute = 1 });
            Require(neutralElement.Inputs!.ReceivedSpellGroupRate == 50 && neutralElement.ResolvedDamage == 150,
                "The incoming element channel leaked into a different element.");
            var otherGroup = Skill(sourceFrame, targetFrame, targetContext: TargetContext with { SkillGroup = 51602 });
            Require(otherGroup.ResolvedDamage == 132 && otherGroup.Inputs!.ReceivedSpellGroupRate == 0,
                "Group contribution leaked into another spell group.");
            var playerTarget = Factory(3);
            PlayerAttributeMacroFactory.ReplaceCompleteSource(playerTarget, producer, Project(targetEffect, producer, playerTarget));
            var biology = CombatDamageCalculator.Resolve(new BiologySkillDamageRequest(Attacker, Target,
                Spell with { ElementModifiers = null }, new(playerTarget.ReadSnapshot(Now), TargetContext, Now)), new Rolls());
            Require(biology.ResolvedDamage == 120 && biology.Inputs!.ReceivedSpellGroupRate == 50
                && biology.Inputs.ElementModifiers!.TargetSpellElementRate == -20,
                "Biology incoming element/group modifiers failed their shared native stages.");
            var spellDefinition = new ClientTargetedSkillCatalog(resources).Get(51502, 1)!;
            var command = new CandidateEffectPeriodicHealthAction(1, 51505, 100, -100, -100, 1,
                spellDefinition with { Damage = Spell });
            var periodic = CombatDamageCalculator.Resolve(new PeriodicHealthDamageRequest(command, 1,
                new(sourceFrame, SourceContext, Now), new(targetFrame, TargetContext, Now)), new Rolls());
            Require(periodic.SignedChange == -150 && periodic.Critical,
                "Periodic branch lost the public2142 critical channels or reused target group/element damage stages.");
            Expect(() => CombatDamageCalculator.PrepareTargetSpell(result.Inputs!, new(targetFrame, TargetContext, Now)),
                "already-selected");
            source.ReplaceSource(producer, []); target.ReplaceSource(producer, []);
            Require(Skill(source.ReadSnapshot(Now), target.ReadSnapshot(Now)).ResolvedDamage == 100,
                "Removing a source retained its selected modifier.");
            Console.WriteLine($"Shared modifier {kind}: skill198, other-element150, other-group132, periodic-150; replay/removal PASS.");
        }
        var mixedSource = Factory(1); var mixedTarget = Factory(2, core: false);
        foreach (var kind in new[] { AttributeSourceKind.Equipment, AttributeSourceKind.Passive, AttributeSourceKind.Buff })
        {
            var producer = new AttributeSource(kind, "mixed/" + kind);
            var expiry = kind == AttributeSourceKind.Buff ? Now.AddSeconds(1) : (DateTimeOffset?)null;
            PlayerAttributeMacroFactory.ReplaceCompleteSource(mixedSource, producer, Project(sourceEffect, producer, mixedSource, expiry));
            PlayerAttributeMacroFactory.ReplaceCompleteSource(mixedTarget, producer, Project(targetEffect, producer, mixedTarget, expiry));
        }
        var oldSource = mixedSource.ReadSnapshot(Now); var oldTarget = mixedTarget.ReadSnapshot(Now);
        Require(oldTarget.Modifiers.SpellGroup(52101) == 150 && oldTarget.Modifiers.Element(CombatAttributeRole.ReceivedSkillRate, 2) == -60,
            "Mixed sources were not aggregated in the common modifier snapshot.");
        Require(mixedTarget.ReadSnapshot(Now.AddSeconds(1)).Modifiers.SpellGroup(52101) == 100
            && mixedTarget.ReadSnapshot(Now.AddSeconds(1)).Modifiers.Element(CombatAttributeRole.ReceivedSkillRate, 2) == -40
            && oldSource.Modifiers.Element(CombatAttributeRole.SkillCriticalDamage, 2) == 150,
            "Expiry failed to isolate Buff contributions or mutated a captured frame.");
        var decoded = commands.Compile(targetEffect);
        Require(decoded.Gaps.Count == 0 && decoded.Start.Single().Value == -20 && decoded.SpellGroups.Single().PercentagePoints == 50,
            "Buff command decoder diverged from equipment/passive macro projection.");
        var duplicateGroup = targetEffect with { Macros = [Macro(1, 2217, 52101, 52101, 0, 0, 0, 5)] };
        var groupFactory = Factory(2, core: false); var groupSource = new AttributeSource(AttributeSourceKind.Equipment, "duplicates");
        PlayerAttributeMacroFactory.ReplaceCompleteSource(groupFactory, groupSource, Project(duplicateGroup, groupSource, groupFactory));
        Require(groupFactory.ReadSnapshot(Now).Modifiers.SpellGroup(52101) == 10, "Repeated native group parameters were deduplicated.");
        var invalid = targetEffect with { Macros = [Macro(1, 2217, 65535, 0, 0, 0, 0, 10)] };
        Require(!Project(invalid, groupSource, groupFactory).Complete && commands.Compile(invalid).SpellGroups.Count == 0,
            "Missing canonical group references were accepted or partly emitted.");
        var hidden = targetEffect with { Flags = targetEffect.Flags | 0x80000, Macros = [targetEffect.Macros[0]] };
        Require(Project(hidden, groupSource, groupFactory).Contributions.Count == 0 && commands.Compile(hidden).Start.Count == 0,
            "2050 definition flag diverged across source kinds.");
        // The shared mask8 consumer now exists, but still owns only the
        // periodic attack basis, independently of the final HurtType16 DOT.
        var pending = Project(template with { Macros = [Macro(1, 2034, 0, -10, 0, 0, 0, 0)] }, groupSource, groupFactory);
        PlayerAttributeMacroFactory.ReplaceCompleteSource(groupFactory, groupSource, pending);
        var mask8 = groupFactory.ReadSnapshot(Now);
        var ordinary = new AttributeCondition(AttackerCategory: "ordinary");
        Require(pending.Complete && !mask8.Diagnostics.Any(d => d.AttributeId == "combat.received-periodic-damage.0")
            && mask8.ConditionalCombat.Incoming(ordinary).Apply(1000) == 1000
            && mask8.ConditionalCombat.IncomingPeriodicAttackBasis(ordinary).Apply(1000) == 900
            && mask8.ConditionalCombat.IncomingDot(ordinary).Apply(1000) == 1000,
            "2034 mask8 must modify only the periodic attack basis, independently of direct damage and final DOT.");
        Console.WriteLine("Mixed expiry, frozen frames, exact group references, duplicate groups,2050 flags and native stage boundaries PASS.");
        return Task.CompletedTask;
    }
    private static PlayerAttributeFactory Factory(uint actor, bool core = true)
    {
        var factory = new PlayerAttributeFactory(actor, PlayerAttributeMacroFactory.QualifiedDefinitions.Concat(BuffAttributeProjection.Definitions));
        if (core) factory.CompileCombatCore(_ => PlayerCombatAttributeCore.FromProfile(CharacterInitialProfile.Create(4)
            with { DerivedField32 = 0, DerivedField48 = 100 }));
        return factory;
    }
    private static CandidatePlayerTargetSkillDamageResult Skill(PlayerBattleAttributeSnapshot source, PlayerBattleAttributeSnapshot target,
        CandidatePlayerSkillDamageInputs? input = null, AttributeCondition? targetContext = null)
    {
        var spell = input ?? Spell;
        return CombatDamageCalculator.Resolve(new PlayerSkillDamageRequest(Attacker, Target, spell,
            CandidatePlayerTargetSkillBranch.NormalPlayerToOrdinaryBiologyQualifiedElementEffects,
            CandidatePlayerMeleeParameters.V15Defaults, new(source, SourceContext with { SkillElement = spell.Attribute }, Now),
            new(target, (targetContext ?? TargetContext) with { SkillElement = spell.Attribute }, Now)), new Rolls());
    }
    private sealed class Rolls : ICandidateOrdinaryMeleeRandom { public int Next(int bound) => 0; }
    private static void Expect(Action action, string reason)
    {
        try { action(); } catch (InvalidDataException error) when (error.Message.Contains(reason, StringComparison.Ordinal)) { return; }
        throw new Exception("Expected diagnostic: " + reason);
    }
    private static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }
}
