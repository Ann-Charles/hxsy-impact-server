using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static class PlayerConditionalAttributeFamilyTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UnixEpoch;
    public static Task Run()
    {
        var resources = new ClientResourceCatalog("work/runtime/sqlite/impact_client_18_0_1_58.db",
            ClientPlayerAttributeCatalog.CurrentGameSha256, ClientPlayerAttributeCatalog.CurrentPackageIndexSha256);
        var effects = new ClientCombatEffectCatalog(resources);
        var programs = new ClientCombatEffectProgramCatalog(effects, new(resources));
        var factory = new PlayerAttributeFactory(17, PlayerAttributeMacroFactory.QualifiedDefinitions.Concat(BuffAttributeProjection.Definitions));
        factory.CompileCombatCore(_ => PlayerCombatAttributeCore.FromProfile(CharacterInitialProfile.Create(4)));
        var source = new AttributeSource(AttributeSourceKind.Equipment, "families/equipment");
        var template = effects.Get(120679).Definition!;
        CurrentCombatEffectMacro Macro(uint kind, params decimal[] p) => new(1, kind,
            p.Select(v => v.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToArray(), new(kind, p));
        AttributeMacroProjection Project(params CurrentCombatEffectMacro[] macros) => PlayerAttributeMacroFactory.Project(
            template with { Macros = macros, EventMacroSlots = [] }, source, factory, Now.AddSeconds(10), damageRateLimit: effects.AttributeDamageRateLimit);
        var projection = Project(Macro(2033, 10, 20, 1, 0, 0, 0), Macro(2041, 15, 1, 0, 0, 0, 0),
            Macro(2043, 25, 1, 0, 0, 0, 0), Macro(2034, -50, 0, 0, 0, 0, 0),
            Macro(2034, -50, 0, 2, 0, 0, 0), Macro(2042, -25, 2, 0, 0, 0, 0), Macro(2044, -30, 2, 0, 0, 0, 0),
            Macro(2167, 3, 30, 10, 15, 0, 0), Macro(2168, 3, 25, 0, 0, 0, 0), Macro(2169, 3, 50, 0, 0, 0, 0));
        Require(projection.Complete, "Qualified family selectors remained macro gaps.");
        PlayerAttributeMacroFactory.ReplaceCompleteSource(factory, source, projection);
        var snapshot = factory.ReadSnapshot(Now);
        var revision = snapshot.Revision;
        PlayerAttributeMacroFactory.ReplaceCompleteSource(factory, source, projection);
        Require(ReferenceEquals(snapshot, factory.ReadSnapshot(Now)), "Repeated complete source stacked/republished.");
        var outContext = new AttributeCondition(TargetCategory: "elite", TargetAttribute: 0, SkillElement: 0, WeaponType: 9);
        var outgoing = snapshot.ConditionalCombat.Outgoing(outContext);
        Require(outgoing == new PlayerOutgoingConditionalAttributes(30, 4, 75), "Weapon and target critical percentages lost tenths or selectors.");
        Require(snapshot.ConditionalCombat.Outgoing(outContext with { TargetCategory = "boss", WeaponType = 16 })
            == new PlayerOutgoingConditionalAttributes(15, 0, 0), "Axe/elite bonuses leaked into bow/boss.");
        var target = new CandidatePlayerMeleeTarget(1, 1, 0, 0);
        var attacker = new CandidatePlayerMeleeAttacker(1, 100, 0, 150, 0, 0, 0);
        var hit = CombatDamageCalculator.Resolve(new PlayerMeleeDamageRequest(attacker, target,
            CandidatePlayerMeleeBranch.NormalPlayerToOrdinaryBiologyEmptyCombatEffects, CandidatePlayerMeleeParameters.V15Defaults,
            new(snapshot, outContext, Now)), new Rolls(1, 9999));
        Require(hit.PhysicalDamage == 130 && hit.ResolvedDamage == 143 && hit.Rates.CriticalThreshold == 400
            && hit.Rates.CriticalDamageFactor == 225, "Ordinary weapon/outgoing/critical stages changed order.");
        var critical = CombatDamageCalculator.Resolve(new PlayerMeleeDamageRequest(attacker, target,
            CandidatePlayerMeleeBranch.NormalPlayerToOrdinaryBiologyEmptyCombatEffects, CandidatePlayerMeleeParameters.V15Defaults,
            new(snapshot, outContext, Now)), new Rolls(1, 399));
        Require(critical.Outcome == CandidateOrdinaryMeleeOutcome.Critical && critical.ResolvedDamage == 322,
            "Category/weapon critical chance or damage did not reach actual damage.");
        var incomingContext = new AttributeCondition(AttackerCategory: "boss", SkillElement: 0);
        var incoming = snapshot.ConditionalCombat.Incoming(incomingContext);
        Require(incoming.Apply(100) == 25 && incoming.Apply(3) == 1 && incoming.CriticalChance == -2.5f && incoming.CriticalDamage == -30,
            "Global/category received factors were added, separately rounded or lost tenths.");
        var received = CombatDamageCalculator.Resolve(new ReceivedMeleeDamageRequest(100, new(0, 0, 0),
            CandidateFuryIncomingBranch.OrdinaryMobMeleeToNormalPlayerKnownFuryOnly, new(snapshot, incomingContext, Now)), new Rolls());
        Require(received.CommittedDamage == 25, "Received cut ignored generic category reduction.");
        var mob = CombatDamageCalculator.Resolve(new BiologyMeleeDamageRequest(new(1, 100, 0, 150, 0, 0),
            new(1, 1, 0, 0), new(CandidateOrdinaryMeleeBranch.OrdinaryMobToPlayerEmptyCombatEffects,
                CandidateOrdinaryMeleeTargetState.NormalNonAwakenedNonImmune), CandidateOrdinaryMeleeParameters.V15Defaults,
            new(snapshot, incomingContext, Now)), new Rolls(1, 1));
        Require(mob.Rates.CriticalThreshold == 0 && mob.Rates.CriticalDamageFactor == 120,
            "Received critical chance/damage were applied after RNG or after the damage.");
        var spell = new CandidatePlayerSkillDamageInputs(100, 0, 0, 0, 0, 0, 0, 0, 0);
        var skill = CombatDamageCalculator.Resolve(new PlayerSkillDamageRequest(new(1, 1, 100, 0, 150, 0, 0), target, spell,
            CandidatePlayerTargetSkillBranch.NormalPlayerToOrdinaryBiologyEmptyCombatEffects, CandidatePlayerMeleeParameters.V15Defaults,
            new(snapshot, outContext, Now)), new Rolls(1, 9999));
        Require(skill.ResolvedDamage == 120 && skill.CriticalThreshold == 400 && skill.CriticalDamageFactor == 225,
            "Skill weapon rate was reapplied to total damage instead of compiled raw weapon attack.");
        var mobSkill = CombatDamageCalculator.Resolve(new BiologySkillDamageRequest(new(1, 1, 100, 0, 150, 0, 0), target, spell,
            new(snapshot, incomingContext, Now)), new Rolls(1, 1));
        Require(mobSkill.ResolvedDamage == 25 && mobSkill.CriticalThreshold == 0 && mobSkill.CriticalDamageFactor == 120,
            "Received categories or critical channels did not reach biology skill damage.");
        var panel = PlayerPanelAttributePackets.ConditionalAttributeValues(17, snapshot);
        Require(panel[1118 + 6] == 30 && panel[1119 + 6] == 2.5f && panel[1087] == 1.5f
            && panel[1247] == -50 && panel[1248] == -2.5f, "Current native panel keys lost conditional rates.");
        var expired = factory.ReadSnapshot(Now.AddSeconds(10));
        Require(expired.Revision > revision && snapshot.ConditionalCombat.Outgoing(outContext).WeaponDamageRate == 30
            && expired.ConditionalCombat.Outgoing(outContext).WeaponDamageRate == 0
            && PlayerPanelAttributePackets.ConditionalAttributeValues(17, expired)[1124] == 0,
            "Compiled expiry changed captured frame or failed to clear panel/battle.");
        Require(!Project(Macro(2033, 1, 1, 4, 0, 0, 0)).Complete
            && !Project(Macro(2167, 22, 30, 0, 0, 0, 0)).Complete
            && !Project(Macro(2043, 25, 2, 1, 0, 0, 0)).Complete, "Unknown selectors or extra parameters were discarded.");
        var missing = new Rolls();
        try { CombatDamageCalculator.Resolve(new PlayerMeleeDamageRequest(attacker, target,
            CandidatePlayerMeleeBranch.NormalPlayerToOrdinaryBiologyEmptyCombatEffects, CandidatePlayerMeleeParameters.V15Defaults,
            new(snapshot, outContext with { WeaponType = null }, Now)), missing); throw new Exception("Missing weapon fact accepted."); }
        catch (InvalidDataException) { Require(missing.Calls == 0, "Missing facts consumed RNG."); }
        var periodic = Project(Macro(2034, 0, -10, 0, 0, 0, 0));
        PlayerAttributeMacroFactory.ReplaceCompleteSource(factory, source, periodic);
        var periodicSnapshot = factory.ReadSnapshot(Now);
        Require(periodicSnapshot.CanCalculateCombat
            && periodicSnapshot.ConditionalCombat.Incoming(new(AttackerCategory: "ordinary")).Apply(1000) == 1000
            && periodicSnapshot.ConditionalCombat.IncomingPeriodicAttackBasis(new(AttackerCategory: "ordinary")).Apply(1000) == 900,
            "2034 mask8 must affect the periodic attack basis only, without leaking into ordinary incoming damage.");
        Require(programs.Get(52703).Program is { Gaps.Count: 0 },
            "Canonical blood erosion root still refuses its two received-damage channels.");
        var dotProjection = Project(Macro(2054, 6, 0, 0, 0, 0, 0));
        PlayerAttributeMacroFactory.ReplaceCompleteSource(factory, source, dotProjection);
        var dotFrame = factory.ReadSnapshot(Now);
        Require(dotProjection.Complete && dotFrame.ConditionalCombat.IncomingDot(new(AttackerCategory: "ordinary")).Apply(1000) == 1060
            && dotFrame.ConditionalCombat.Incoming(new(AttackerCategory: "ordinary")).Apply(1000) == 1000
            && dotFrame.ConditionalCombat.IncomingPeriodicAttackBasis(new(AttackerCategory: "ordinary")).Apply(1000) == 1000,
            "2054 must not alias2034 incoming or attack-basis channels.");
        Require(!Project(Macro(2054, -100, 4, 0, 0, 0, 0)).Complete
            && !Project(Macro(2054, 6, 0, 1, 0, 0, 0)).Complete,
            "2054 unknown category or additional parameters must remain explicit gaps.");
        var canonical = effects.ReadAll().Where(e => e.Definition is not null).Select(e => e.Definition!).ToArray();
        foreach (uint kind in new uint[] { 2081, 2033, 2034, 2041, 2042, 2043, 2044, 2167, 2168, 2169 })
        {
            var row = canonical.First(e => e.OrdinaryMacros.Any(m => m.Kind == kind
                && PlayerAttributeMacroFactory.Project(e with { Macros = [m], EventMacroSlots = [] }, source, factory,
                    damageRateLimit: effects.AttributeDamageRateLimit) is { Complete: true } p
                    && p.Contributions.All(c => PlayerBattleAttributeSnapshot.IsQualified(c.Definition))));
            var program = programs.Get(row.EffectId).Program!;
            Require(program.BasicAttributes.Any(m => m.Kind == kind), $"Canonical macro{kind} bypassed shared Buff decoder.");
        }
        VerifyRawWeaponCompilation(resources);
        Console.WriteLine("Conditional family stages, tenths, selectors, native panel, replay, precompiled expiry and canonical Buff decoder PASS.");
        return Task.CompletedTask;
    }

    private static void VerifyRawWeaponCompilation(ClientResourceCatalog resources)
    {
        var items = new ClientItemCatalog(new(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256), resources);
        var catalog = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, new(resources));
        var armor = StarterInventory.ForClass(4).Select((e, i) => new InventoryItem(i + 2, 1, 1, e.Slot, e.TemplateId, 1,
            e.Durability, e.BindFlags, e.Field58));
        var inventory = new InventorySnapshot([new(0, 30), new(1, 18, InventoryContainerKind.Equipment)], armor.Append(
            new InventoryItem(1, 1, 1, 5, 10002, 1, 100, Field58: 100)).ToArray());
        var plan = catalog.Rebuild(CharacterInitialProfile.Create(4), inventory).Profile.AttributeBuildPlan!;
        var factory = plan.CreateFactory(18);
        var baseline = factory.ReadSnapshot(Now);
        var source = new AttributeSource(AttributeSourceKind.Buff, "weapon/temporary");
        var effect = new ClientCombatEffectCatalog(resources).Get(120679).Definition!;
        var flat = new CurrentCombatEffectMacro(1, 2081, ["10", "1", "1", "10", "1", "1"],
            new(2081, [10, 1, 1, 10, 1, 1]));
        var projected = PlayerAttributeMacroFactory.Project(effect with { Macros = [flat], EventMacroSlots = [] }, source, factory);
        PlayerAttributeMacroFactory.ReplaceCompleteSource(factory, source, projected);
        var withFlat = factory.ReadSnapshot(Now);
        Require(withFlat.Core!.MainWeaponAttack > baseline.Core!.MainWeaponAttack
            && withFlat.Core.Critical > baseline.Core.Critical && withFlat.Core.Speed > baseline.Core.Speed
            && withFlat.Core.MaxHp > baseline.Core.MaxHp && withFlat.Core.Defence > baseline.Core.Defence
            && withFlat.Core.Dodge > baseline.Core.Dodge
            && projected.Contributions.Select(c => c.Value).SequenceEqual(new double[] { 10, 1, 1, 10, 1, 1 }),
            "Six flat macro axes did not reach the compiled core before existing percentages.");
        factory.ReplaceSource(source, [factory.Create(source, 1, PlayerConditionalAttributeChannels.WeaponId("damage", 9),
            30, PlayerAttributeMacroFactory.EquipmentAdd, Now.AddSeconds(1))]);
        var active = factory.ReadSnapshot(Now);
        int raw = checked((int)active.Channels["weapon.main-attack"].Value);
        int publicAttack = checked((int)(active.Channels.GetValueOrDefault("basic.flat.attack")?.Value ?? 0));
        int baseAttack = checked((int)active.Channels["baseline.attack"].Value);
        int expectedBasis = checked((int)(baseAttack + ((float)(publicAttack + raw) + .3f * raw)));
        var composition = active.Core!.SkillComposition!;
        int expected = StatPointAttributeContribution.ComposeDamage(expectedBasis,
            composition.NativePercentages.Attack + composition.ActivePercentages.Attack, composition.DamagePointBasisPoints);
        Require(active.Core.MainWeaponType == 9 && active.Core.MainWeaponAttack == baseline.Core!.MainWeaponAttack
            && active.Core.MainSkillAttack == expected && expected > baseline.Core!.MainSkillAttack,
            "Weapon damage scaled public/base attack or changed ordinary raw core.");
        Require(factory.ReadSnapshot(Now.AddSeconds(1)).Core!.MainSkillAttack == baseline.Core!.MainSkillAttack,
            "Weapon expiry retained precompiled skill attack.");
    }
    private sealed class Rolls(params int[] values) : ICandidateOrdinaryMeleeRandom
    {
        public int Calls { get; private set; }
        public int Next(int bound) => Calls < values.Length ? values[Calls++] : throw new Exception("Unexpected RNG.");
    }
    private static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }
}
