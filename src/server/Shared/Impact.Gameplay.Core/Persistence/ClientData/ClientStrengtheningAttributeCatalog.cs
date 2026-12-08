using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

// Full snapshot rebuild from an independently qualified pre-equipment baseline.
// Current definitions/slots are independent of the V15 candidate final getters.
public sealed partial class ClientStrengtheningAttributeCatalog(ClientResourceCatalog resources,
    Func<uint, ItemDefinition?> items, ClientMainWeaponCatalog weapons,
    Func<CharacterInitialProfile, PlayerEquipmentAttributeBaseline?>? attributeBaselines = null)
{
    private readonly ConcurrentDictionary<uint, StrengthenedEquipmentDefinition> definitions = new();
    private readonly Lazy<float> defaultRange = new(() => LoadDefaultRange(resources));
    private readonly ClientEquipmentQualityComboCatalog qualityCombos = new(resources);
    private readonly ClientEquipmentLevelCatalog equipmentLevels = new(resources);
    private readonly ClientAccessoryStrengtheningCatalog accessoryStrengthening = new(resources);
    private readonly ClientEquipmentScoreCatalog scores = new(resources, items);
    private readonly ConcurrentDictionary<uint, IReadOnlyList<EquipmentEffectMacro>> effectDefinitions = new();
    private readonly ClientCandidateEquipmentBaselineCatalog candidateBaselines = new(resources);
    private readonly ClientAdventureRoadEffectCatalog adventureRoadEffects = new(resources);
    private readonly ClientWeaponExpertCatalog weaponExperts = new(resources);
    private readonly ClientWeaponGemCatalog weaponGems = new(resources);
    private readonly ClientWeaponExpertEffectCatalog weaponExpertEffects = new(resources);
    private readonly ClientWeaponInfusionEffectCatalog weaponInfusionEffects = new(resources);
    private readonly ClientCharacterGrowthCatalog growth = new(resources);
    private readonly ClientStatPointAttributeCatalog statPoints = new(resources);
    private readonly ClientCombatEffectCatalog combatEffects = new(resources);
    private readonly ClientEquipmentEventCatalog equipmentEvents = new(resources);
    private readonly ClientEffectCommandFactory effectCommands = new(new(resources), new(resources));
    private readonly ClientParameterCatalog parameters = new(resources);
    private readonly ClientFashionAbilityCatalog fashionAbilities = new(resources);
    private readonly ClientCostumeEnchantmentCatalog costumeEnchantments = new(resources);
    private readonly ClientEquipmentSetCatalog equipmentSets = new(resources);
    private readonly ConcurrentDictionary<uint, (EquipmentAttributeValues Attributes, IReadOnlyList<EquipmentEffectMacro> Effects)> setRewards = new();

    private PlayerAttributeBuildPlan BuildPlan(CharacterInitialProfile profile, InventorySnapshot inventory,
        PlayerEquipmentAttributeBaseline baseline, StatPointAttributeContribution points,
        IReadOnlyList<StrengthenedItemContribution> items, IReadOnlyList<EquipmentSetAttributeContribution> sets)
    {
        var factory = new PlayerAttributeFactory(1, PlayerAttributeMacroFactory.QualifiedDefinitions);
        var sources = new List<PlayerAttributeSourceUpdate>();
        var triggers = new Dictionary<uint, EquipmentEffectEvent>();
        var baselineRule = new AttributeRule(AttributeMerge.Add, baseline.Provenance + "; " + baseline.AcceptedProfileProvenance
            + "; " + baseline.SourceTable + "/" + baseline.SourceClientId + "/" + baseline.SourceSha256
            + "; class=" + baseline.ClassMask + "; level=" + baseline.Level);
        PlayerAttributeSourceUpdate State(AttributeSource source, params (string Id, double Value)[] values)
            => new(source, Array.AsReadOnly(values.Select((v, i) => factory.Create(source, i, v.Id, v.Value,
                source == PlayerAttributeBuildPlan.LevelSource || source == PlayerAttributeBuildPlan.DefaultsSource ? baselineRule : PlayerAttributeBuildPlan.Add)).ToArray()));
        var c = baseline.CoreAttributes;
        sources.Add(State(PlayerAttributeBuildPlan.LevelSource, ("baseline.attack", c.Attack),
            ("baseline.sub-attack", baseline.SecondaryAttackCore), ("baseline.critical", c.Critical), ("baseline.speed", c.Speed),
            ("baseline.hp", c.MaxHp), ("baseline.defence", c.Defence), ("baseline.dodge", c.Dodge), ("baseline.level", profile.Level),
            ("baseline.class", profile.ClassMask), ("baseline.secondary-class", profile.SecondaryClassMask)));
        sources.Add(State(PlayerAttributeBuildPlan.DefaultsSource, ("baseline.critical-damage", baseline.CriticalDamagePercent),
            ("baseline.hit", baseline.HitRatePercent), ("baseline.healing", baseline.HealingPercent), ("baseline.clock", baseline.UnarmedAttackIntervalTenths),
            ("baseline.movement", profile.DerivedField64 / 100f)));
        sources.Add(State(PlayerAttributeBuildPlan.PointsSource, ("points.damage-basis", points.DamageBasisPoints),
            ("points.hp-basis", points.HpBasisPoints), ("basic.flat.critical", points.Critical), ("basic.flat.speed", points.Speed),
            ("basic.flat.defence", points.Defence), ("basic.flat.dodge", points.Dodge)));
        foreach (var item in items)
        {
            var source = new AttributeSource(AttributeSourceKind.Equipment, $"equipped/{item.Item.InstanceId}");
            var a = item.Active ? item.Attributes : EquipmentAttributeValues.Zero;
            var weapon = item.Definition.Kind == StrengthEquipmentKind.Weapon;
            var flat = State(source, (weapon ? item.Item.Slot == 5 ? "weapon.main-attack" : "weapon.sub-attack" : "basic.flat.attack", a.Attack),
                ("basic.flat.critical", a.Critical), ("basic.flat.speed", a.Speed), ("basic.flat.hp", a.MaxHp),
                ("basic.flat.defence", a.Defence), ("basic.flat.dodge", a.Dodge)).Contributions.ToList();
            if (item.Active && weapon && item.Item.Slot is 5 or 6)
            {
                var weaponDefinition = weapons.GetDefinition(item.Item.TemplateId)
                    ?? throw new InvalidDataException("equipment-weapon-type-definition-unavailable");
                flat.Add(factory.Create(source, 6, item.Item.Slot == 5 ? "weapon.main-type" : "weapon.sub-type",
                    weaponDefinition.ItemType, PlayerAttributeBuildPlan.Add));
                if (item.AttackAttribute > 6) throw new InvalidDataException("equipment-weapon-element-unavailable");
                flat.Add(factory.Create(source, 8, item.Item.Slot == 5 ? "weapon.main-element" : "weapon.sub-element",
                    item.AttackAttribute, new(AttributeMerge.Maximum,
                        "Current qualified equipment quality-combination attack attribute; explicit physical0")));
                if (item.Item.Slot == 5) flat.Add(factory.Create(source, 7, "weapon.clock", weaponDefinition.AttackIntervalTenths, PlayerAttributeBuildPlan.Add));
            }
            var gaps = new List<PlayerAttributeDiagnostic>();
            if (item.Active)
                foreach (var effect in item.Definition.Kind == StrengthEquipmentKind.Costume
                    ? new ClientOwnedPermanentEffectCatalog(combatEffects).Expand(item.Effects.Select(e => e.EffectId))
                    : item.Effects.Select(e => e.EffectId).Distinct().Select(id => combatEffects.Get(id).Definition
                        ?? throw new InvalidDataException($"equipment-effect-source-unavailable/{item.Item.InstanceId}/{id}")).ToArray())
                {
                    var effectId = effect.EffectId;
                    if (item.Definition.Kind == StrengthEquipmentKind.Costume && effect.PeriodTenths != 0)
                    {
                        gaps.AddRange(effect.Macros.Select(macro => new PlayerAttributeDiagnostic("equipment-macro-unmapped", null,
                            "costume-periodic-effect-requires-lifecycle-owner", source, effectId, macro.SourceSlot,
                            macro.RawParameters, MacroKind: macro.Kind)));
                        continue;
                    }
                    if (effect.OrdinaryMacros.Any(m => m.Kind == 2148)) effectCommands.QualifyAttackTriggerGraph(effect);
                    if (effect.EventMacroSlots.Count != 0)
                    {
                        var capability = equipmentEvents.Get(effectId)
                            ?? throw new InvalidDataException($"equipment-event/{effectId}:missing-event-capability");
                        triggers[effectId] = capability;
                    }
                    var ordinary = effect with { Macros = triggers.TryGetValue(effectId, out var eventOwner)
                        ? CandidateEffectEventCapabilities.OrdinarySourceMacros(effect, eventOwner.Program)
                        : effect.OrdinaryMacros.ToArray(), EventMacroSlots = [] };
                    var projected = PlayerAttributeMacroFactory.Project(ordinary, source, factory, mainWeaponMask: profile.ClassMask,
                        damageRateLimit: checked((int)parameters.GetNumericValue(439)),
                        againstTargetRateLimit: checked((int)parameters.GetNumericValue(440)), spellGroupExists: combatEffects.HasCurrentSpellGroup,
                        resolveSpellGroupSelector: combatEffects.ResolveCurrentSpellGroupSelector);
                    flat.AddRange(projected.Contributions);
                    gaps.AddRange(projected.Gaps.Select(g => new PlayerAttributeDiagnostic("equipment-macro-unmapped", null,
                        g.Reason, source, g.EffectId, g.SourceSlot, g.RawParameters, MacroKind: g.MacroKind)));
                }
            int order = item.Item.Slot + (item.Definition.Kind == StrengthEquipmentKind.Costume ? 32 : 0);
            var gem = inventory.Containers.Single(container => container.Id == item.Item.ContainerId).Kind == InventoryContainerKind.WeaponGem;
            sources.Add(new(source, Array.AsReadOnly(flat.Select(row => row with
            {
                EvaluationOrder = order,
                NativePanelEquipmentOmission = gem && row.Definition.Stage == AttributeStage.BaseFlat
                    && row.Definition.Id.StartsWith("basic.flat.", StringComparison.Ordinal)
            }).ToArray()), gaps.AsReadOnly()));
        }
        foreach (var set in sets)
        {
            var source = set.Source;
            var a = set.Attributes;
            var flat = State(source, ("basic.flat.attack", a.Attack), ("basic.flat.critical", a.Critical),
                ("basic.flat.speed", a.Speed), ("basic.flat.hp", a.MaxHp), ("basic.flat.defence", a.Defence),
                ("basic.flat.dodge", a.Dodge)).Contributions.ToList();
            var gaps = new List<PlayerAttributeDiagnostic>();
            foreach (var effectId in set.Effects.Select(effect => effect.EffectId).Distinct())
            {
                var effect = combatEffects.Get(effectId).Definition
                    ?? throw new InvalidDataException($"equipment-set/{set.Activation.SetId}/pieces/{set.Activation.Reward.RequiredPieces}/effect/{effectId}: source-unavailable");
                if (effect.PeriodTenths != 0)
                {
                    gaps.AddRange(effect.Macros.Select(macro => new PlayerAttributeDiagnostic("equipment-macro-unmapped", null,
                        "equipment-set-periodic-effect-requires-lifecycle-owner", source, effectId, macro.SourceSlot,
                        macro.RawParameters, MacroKind: macro.Kind)));
                    continue;
                }
                if (effect.OrdinaryMacros.Any(m => m.Kind == 2148))
                {
                    try { effectCommands.QualifyAttackTriggerGraph(effect); }
                    catch (InvalidDataException error)
                    {
                        gaps.Add(new("equipment-macro-unmapped", null, error.Message, source, effectId, MacroKind: 2148));
                        continue;
                    }
                }
                if (effect.EventMacroSlots.Count != 0)
                {
                    try
                    {
                        var capability = equipmentEvents.Get(effectId)
                            ?? throw new InvalidDataException("missing-event-capability");
                        triggers[effectId] = capability;
                    }
                    catch (Exception error) when (error is InvalidDataException or FormatException or OverflowException)
                    {
                        gaps.AddRange(effect.EventMacros.Concat(effect.OrdinaryMacros.Where(m => m.Kind == 2148)).Select(macro => new PlayerAttributeDiagnostic("equipment-macro-unmapped", null,
                            "equipment-set-event-unqualified/" + error.Message, source, effectId, macro.SourceSlot,
                            macro.RawParameters, MacroKind: macro.Kind)));
                    }
                }
                var ordinary = effect with { Macros = triggers.TryGetValue(effectId, out var eventOwner)
                    ? CandidateEffectEventCapabilities.OrdinarySourceMacros(effect, eventOwner.Program)
                    : effect.OrdinaryMacros.ToArray(), EventMacroSlots = [] };
                var projected = PlayerAttributeMacroFactory.Project(ordinary, source, factory, mainWeaponMask: profile.ClassMask,
                    damageRateLimit: checked((int)parameters.GetNumericValue(439)),
                    againstTargetRateLimit: checked((int)parameters.GetNumericValue(440)), spellGroupExists: combatEffects.HasCurrentSpellGroup,
                    resolveSpellGroupSelector: combatEffects.ResolveCurrentSpellGroupSelector);
                flat.AddRange(projected.Contributions);
                gaps.AddRange(projected.Gaps.Select(g => new PlayerAttributeDiagnostic("equipment-macro-unmapped", null,
                    g.Reason, source, g.EffectId, g.SourceSlot, g.RawParameters, MacroKind: g.MacroKind)));
            }
            // Equipment slots are0..capacity-1; set tiers follow all instances,
            // then the common factory orders passives and runtime Buffs.
            int order = checked(inventory.Containers.Single(c => c.Kind == InventoryContainerKind.Equipment && c.GroupId == 0).Capacity
                + (int)set.Activation.SetId * 6 + set.Activation.Reward.RequiredPieces - 2);
            sources.Add(new(source, Array.AsReadOnly(flat.Select(row => row with { EvaluationOrder = order }).ToArray()), gaps.AsReadOnly()));
        }
        var road = adventureRoadEffects.Project(profile, factory);
        sources.AddRange(road.ActiveSources);
        foreach (var trigger in road.Events) triggers[trigger.EffectId] = trigger;
        sources.AddRange(fashionAbilities.Project(profile, factory, triggers));
        var expert = weaponExpertEffects.Project(profile, factory);
        sources.AddRange(expert.Sources);
        foreach (var trigger in expert.Events) triggers[trigger.EffectId] = trigger;
        var infusion = weaponInfusionEffects.Project(profile, factory);
        sources.AddRange(infusion.Sources);
        return new(profile with { EquipmentAttributeBaseline = baseline, PacketField180 = scores.Calculate(profile, inventory) }, sources,
            triggers.Values.Concat(infusion.Events).OrderBy(e => e.EffectId).ThenBy(e => e.CooldownSourceIdentity, StringComparer.Ordinal).ToArray());
    }

    public StrengthenedEquipmentDefinition GetDefinition(uint id) => definitions.GetOrAdd(id, LoadDefinition);

    public CharacterInitialProfile InitializeAdventureRoad(CharacterInitialProfile profile, bool administrativeLevelChange = false)
        => adventureRoadEffects.Initialize(profile, administrativeLevelChange);

    public CharacterInitialProfile InitializeStatPoints(CharacterInitialProfile profile, bool administrative = false)
        => growth.ReconcileStatPoints(profile, administrative);
    // Explicit local candidate: scaled ordinary kill XP feeds the selected
    // expert at1:1. Missing V15 parameters560/566 are not treated as zero.
    internal CharacterInitialProfile AdvanceWeaponExpert(CharacterInitialProfile profile, ulong killExperience)
        => AdvanceWeaponExpert(profile, killExperience, out _);

    internal CharacterInitialProfile AdvanceWeaponExpert(CharacterInitialProfile profile, ulong killExperience, out ulong credited)
    {
        var state = weaponExperts.Initialize(profile.Level, profile.ClassMask, profile.WeaponExpert);
        state = weaponExperts.Advance(profile.Level, profile.ClassMask, state, killExperience, out credited);
        var proposed = profile with { WeaponExpert = state };
        // XP-only changes do not parse passive effects or rebuild equipment.
        if (state.Budget(profile.ClassMask) != profile.WeaponExpert.Budget(profile.ClassMask))
            weaponExpertEffects.RequireLearnable(proposed);
        return proposed;
    }
    public StatPointAttributeContribution GetStatPointContribution(CharacterInitialProfile profile) => statPoints.Get(profile);

    public PlayerEquipmentAttributeBaseline GetAttributeBaseline(CharacterInitialProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        var baseline = attributeBaselines is null
            ? profile.ClassMask == 4 && profile.Level == 1
                ? ObservedStarterBaseline(profile)
                : candidateBaselines.GetBaseline(profile, profile.ClassMask == 4
                    ? ObservedStarterBaseline(CharacterInitialProfile.Create(4)) : null)
            : attributeBaselines(profile);
        baseline = baseline
            ?? throw new InvalidDataException("No qualified pre-equipment attribute baseline is available for this class/level.");
        baseline.ValidateFor(profile);
        return baseline;
    }

    private PlayerEquipmentAttributeBaseline ObservedStarterBaseline(CharacterInitialProfile profile)
    {
        if (profile.ClassMask != 4 || profile.Level != 1
            || profile.Provenance != PlayerCombatCacheSnapshot.SupportedProfileProvenance)
            throw new InvalidDataException("Equipment rebuild requires an explicit baseline; the default only qualifies class4/level1.");
        var observed = CharacterInitialProfile.Create(4);
        var anchor = StarterInventory.ForClass(4).Select(e => GetDefinition(e.TemplateId)).ToArray();
        var stats = anchor.Aggregate(EquipmentAttributeValues.Zero, (a, d) => a + d.BaseAttributes);
        var rates = SumPercent(anchor.SelectMany(d => d.BaseEffects));
        int Core(uint value, int anchorValue, float rate)
        {
            int core = checked(Round(value / ((100f + rate) / 100f)) - anchorValue);
            if (core < 0 || Percent(checked(core + anchorValue), rate) != value)
                throw new InvalidDataException("The observed starter baseline cannot be calibrated with the current resources.");
            return core;
        }
        return new(4, 1, new(Core(observed.DerivedField72, stats.Attack, rates[0]),
            Core(observed.DerivedField32, stats.Critical, rates[1]), Core(observed.DerivedField80, stats.Speed, rates[2]),
            Core(observed.MaxHp, stats.MaxHp, rates[3]), Core(observed.DerivedField36, stats.Defence, rates[4]),
            Core(observed.DerivedField40, stats.Dodge, rates[5])), Core(observed.DerivedField76, stats.Attack, rates[0]),
            observed.DerivedField48, observed.DerivedField52, observed.DerivedField56, observed.DerivedField60,
            observed.Provenance, "Existing class4/level1 local observed starter calibration; not a recovered class-growth formula");
    }

    public bool TryRebuild(CharacterInitialProfile profile, InventorySnapshot inventory,
        [NotNullWhen(true)] out StrengtheningAttributeProjection? projection, out string? reason)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(inventory);
        projection = null;
        try
        {
            projection = Rebuild(profile, inventory);
            reason = null;
            return true;
        }
        catch (Exception error) when (error is InvalidDataException or OverflowException or FormatException)
        {
            reason = error.Message;
            return false;
        }
    }

    public StrengtheningAttributeProjection Rebuild(CharacterInitialProfile profile, InventorySnapshot inventory)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(inventory);
        profile = profile with { WeaponExpert = weaponExperts.Initialize(profile.Level, profile.ClassMask, profile.WeaponExpert) };
        if (!profile.HasQualifiedEudemonStage || profile.SurvivalGhostMode != ushort.MaxValue)
            throw new InvalidDataException("Equipment rebuild requires the mapped normal player state.");
        var baseline = GetAttributeBaseline(profile);
        var pointContribution = statPoints.Get(profile);
        var core = baseline.CoreAttributes;
        var groups = inventory.Containers.Where(c => c.Kind == InventoryContainerKind.Equipment && c.GroupId == 0).ToArray();
        if (groups.Length != 1 || groups[0].Capacity <= 8)
            throw new InvalidDataException("Equipment rebuild requires a unique current equipment group0.");
        var costumes = inventory.Containers.Where(c => c.Kind == InventoryContainerKind.Equipment && c.GroupId == 1).ToArray();
        if (costumes.Length > 1) throw new InvalidDataException("Duplicate costume equipment group1.");
        var equipmentGroups = inventory.Containers
            .Where(c => InventoryEquipmentScope.ContributesAttributes(c, profile.ActiveEquipmentGroup))
            .ToDictionary(c => c.Id);
        var equipped = inventory.Items.Where(i => equipmentGroups.ContainsKey(i.ContainerId)).ToArray();
        if (equipped.Select(i => (i.ContainerId, i.Slot)).Distinct().Count() != equipped.Length
            || equipped.Select(i => i.InstanceId).Distinct().Count() != equipped.Length)
            throw new InvalidDataException("Duplicate equipped instance or slot.");
        var contributions = equipped.OrderBy(i => equipmentGroups[i.ContainerId].GroupId).ThenBy(i => i.Slot)
            .Select(i => BuildItem(profile, equipmentGroups[i.ContainerId], i)).ToArray();
        var setContributions = equipmentSets.Activate(contributions.Where(c => c.Definition.Kind is not (StrengthEquipmentKind.Costume or StrengthEquipmentKind.Mount)
            && inventory.Containers.Single(g => g.Id == c.Item.ContainerId).Kind != InventoryContainerKind.WeaponGem).ToArray()).Select(BuildSet).ToArray();
        var weapon = contributions.SingleOrDefault(c => c.Definition.Kind == StrengthEquipmentKind.Weapon && c.Item.Slot == 5);
        var weaponDefinition = weapon is null ? null : weapons.GetDefinition(weapon.Item.TemplateId)
            ?? throw new InvalidDataException("The current main weapon lacks its qualified combat definition.");
        var plan = BuildPlan(profile, inventory, baseline, pointContribution, contributions, setContributions);
        var factory = plan.CreateFactory(1);
        var frame = factory.ReadSnapshot(DateTimeOffset.MinValue);
        var calculated = frame.Core!.PanelProfile!;
        var pending = frame.Diagnostics.Where(d => d.Source?.Kind == AttributeSourceKind.Equipment
            && d.Code is "equipment-macro-unmapped" or "attribute-consumer-unqualified")
            .SelectMany(d => contributions.Where(c => c.Definition.Kind != StrengthEquipmentKind.Costume && $"equipped/{c.Item.InstanceId}" == d.Source!.Instance)
                .SelectMany(c => c.Effects.Where(e => e.EffectId == d.EffectId && e.MacroId == d.MacroKind)
                    .Select(e => new UnappliedEquipmentEffect(c.Item.InstanceId, e)))
                .Concat(setContributions.Where(set => set.Source == d.Source)
                    .SelectMany(set => set.Effects.Where(e => e.EffectId == d.EffectId && e.MacroId == d.MacroKind)
                        .Select(e => new UnappliedEquipmentEffect(0, e)
                        {
                            SetId = set.Activation.SetId, RequiredPieces = set.Activation.Reward.RequiredPieces,
                            RewardItemId = set.Activation.Reward.ItemId
                        })))).Concat(frame.Diagnostics.Where(d => d.EffectId is not null && d.MacroKind is not null
                            && (d.Source?.Kind == AttributeSourceKind.Passive && d.Source.Instance.StartsWith("fashion/", StringComparison.Ordinal)
                                || d.Source?.Kind == AttributeSourceKind.Equipment && contributions.Any(c => c.Definition.Kind == StrengthEquipmentKind.Costume
                                    && $"equipped/{c.Item.InstanceId}" == d.Source.Instance)))
                    .Select(d =>
                    {
                        var macro = combatEffects.Get(d.EffectId!.Value).Definition!.Macros
                            .Single(m => m.Kind == d.MacroKind && m.SourceSlot == d.SourceSlot);
                        var instance = contributions.SingleOrDefault(c => $"equipped/{c.Item.InstanceId}" == d.Source!.Instance)?.Item.InstanceId ?? 0;
                        return new UnappliedEquipmentEffect(instance, new(d.EffectId.Value, checked((int)d.MacroKind!.Value),
                            Array.AsReadOnly(macro.Command?.Parameters.Select(p => checked((float)p)).ToArray() ?? [])));
                    })).Distinct().ToArray();
        var attack1 = checked((int)calculated.DerivedField72);
        var critical = checked((int)calculated.DerivedField32);
        var hit = calculated.DerivedField52;
        if (!PlayerOffensiveCacheSnapshot.TryCreate(calculated, out var offense)
            || !PlayerCombatCacheSnapshot.TryCreate(calculated, out var defense))
            throw new InvalidDataException("Rebuilt profile cannot create current combat caches.");
        MainWeaponCombatCapability? capability = null;
        if (weapon is not null && weaponDefinition is not null)
        {
            var attacker = new CandidatePlayerMeleeAttacker(checked((byte)profile.Level), attack1, critical,
                checked((int)calculated.DerivedField48), checked((int)hit), 0, weaponDefinition.EquipmentWave);
            if (weaponDefinition.OrdinaryActionId <= 0)
                throw new InvalidDataException("The current weapon family has no qualified ordinary action.");
            capability = new(weapon.Item, weaponDefinition, calculated, offense, attacker,
                weapon.Active ? weaponDefinition.OrdinaryActionId : 1020, attack1)
            {
                AttackAttribute = weapon.Active ? weapon.AttackAttribute : (ushort)0,
                EffectiveBaseRange = weapon.Active ? weaponDefinition.BaseRange : ReadDefaultRange(),
                EquipmentContributions = Array.AsReadOnly(contributions),
                UnappliedEffects = Array.AsReadOnly(pending)
            };
        }
        return new(calculated, offense, defense, capability, Array.AsReadOnly(contributions), Array.AsReadOnly(pending),
            "Impact58 current item/milestone/instance mapping and six-quality consumer1404BADC0; V15 normal equipment getters candidate; "
            + baseline.Provenance + "; current EquipSet member/reward layout, V15 cumulative set thresholds candidate; pending effect consumers explicitly retained")
        {
            AttributeBaseline = baseline,
            EquipmentEvents = plan.EquipmentEvents,
            SetContributions = Array.AsReadOnly(setContributions)
        };
    }

    private EquipmentSetAttributeContribution BuildSet(EquipmentSetActivation activation)
    {
        var reward = setRewards.GetOrAdd(activation.Reward.ItemId, _ => LoadSetReward(activation));
        return new(activation, reward.Attributes, reward.Effects);
    }

    private (EquipmentAttributeValues Attributes, IReadOnlyList<EquipmentEffectMacro> Effects) LoadSetReward(EquipmentSetActivation activation)
    {
        uint id = activation.Reward.ItemId;
        string source = resources.GetByClientId("C_ItemMall.ini", id).Count > 0 ? "C_ItemMall.ini" : "C_Item.ini";
        var f = Fields(source, id, 69);
        // Type61 is a reward template, never an inventory instance: no quality,
        // durability, strengthening, weapon normalization or per-piece effects.
        if (Number(f[8]) != 61 || Enumerable.Range(23, 4).Any(i => !string.IsNullOrWhiteSpace(f[i]))
            || Number(f[37]) != 0 || Enumerable.Range(46, 5).Any(i => Number(f[i]) != 0))
            throw new InvalidDataException($"equipment-set/{activation.SetId}/pieces/{activation.Reward.RequiredPieces}/reward/{id}: unmapped-template-fields");
        var v = Enumerable.Range(40, 6).Select(i => checked((int)Number(f[i]))).ToArray();
        var attributes = new EquipmentAttributeValues(v[0], v[1], v[2], v[3], v[4], v[5]);
        var effects = f[22].Split(';', StringSplitOptions.RemoveEmptyEntries).Select(raw => checked((uint)Number(raw)))
            .Where(effect => effect != 0).Distinct().SelectMany(effectId =>
            {
                var effect = combatEffects.Get(effectId).Definition
                    ?? throw new InvalidDataException($"equipment-set/{activation.SetId}/pieces/{activation.Reward.RequiredPieces}/reward/{id}/effect/{effectId}: source-unavailable");
                // Projection owns raw/non-numeric/event qualification. Keep an
                // opaque macro as pending instead of inventing float parameters.
                return effect.Macros.Select(macro => new EquipmentEffectMacro(effectId, checked((int)macro.Kind),
                    Array.AsReadOnly(macro.Command?.Parameters.Select(p => checked((float)p)).ToArray() ?? [])));
            }).ToArray();
        return (attributes, Array.AsReadOnly(effects));
    }

    public StrengthenedItemContribution BuildItem(CharacterInitialProfile profile, InventoryContainer group, InventoryItem instance)
    {
        if (group.Kind == InventoryContainerKind.WeaponGem) return BuildWeaponGem(profile, group, instance);
        if (group.GroupId == 1) return BuildCostume(profile, group, instance);
        if (items(instance.TemplateId)?.ItemType == 41) return BuildMount(profile, group, instance);
        if (instance.Enchantments is not null) throw new InvalidDataException("ordinary-equipment-enchantment-state-unqualified");
        // Resolve/qualify actual combination inputs before loading the item
        // definition, preserving the early-failure path for unknown instances.
        var combinations = ReadCombinations(instance);
        var item = items(instance.TemplateId) ?? throw new InvalidDataException("Missing current equipment definition.");
        var definition = GetDefinition(instance.TemplateId);
        if (group.Kind != InventoryContainerKind.Equipment
            || (group.GroupId != profile.ActiveEquipmentGroup && group.GroupId != InventoryEquipmentScope.LockedEquipmentGroup)
            || instance.ContainerId != group.Id
            || instance.Quantity != 1 || instance.Slot >= group.Capacity || item.EquipmentGroup != 0
            || !item.AllowsEquipmentSlot(instance.Slot) || profile.Level < item.RequiredLevel
            || (item.MaximumLevel != 0 && profile.Level > item.MaximumLevel)
            || (item.RequiredClassMask != 0 && (item.RequiredClassMask & (profile.ClassMask | profile.SecondaryClassMask)) == 0)
            || (item.ItemType is >= 7 and <= 27 &&
                (instance.Slot == 5 ? profile.ClassMask : instance.Slot == 6 ? profile.SecondaryClassMask : 0) != (1u << (item.ItemType - 7)))
            || instance.Field58 != (item.WireUsesDurability ? ItemDurability.InitialMaximum(item) : 1)
            || (item.WireUsesDurability && (instance.Durability > item.InitialDurability || unchecked((short)instance.Durability) < 0)))
            throw new InvalidDataException("Equipment instance has invalid current slot/requirements/count/durability.");
        var factors = StrengtheningAttributeFactors.FromLocalInstance(instance, definition.Kind);
        var active = !item.WireUsesDurability || instance.Durability > 0;
        var basis = item.RequiredLevel > 75 ? equipmentLevels.Normalize(item, instance, definition.BaseAttributes) : definition.BaseAttributes;
        var stats = combinations.Aggregate(basis, (a, c) => a + c.Attributes);
        stats = definition.Kind switch
        {
            StrengthEquipmentKind.Weapon => stats with { Attack = checked(stats.Attack + factors.MainAttributeIncrement(basis.Attack)) },
            StrengthEquipmentKind.Armor => stats with { Defence = checked(stats.Defence + factors.MainAttributeIncrement(basis.Defence)) },
            StrengthEquipmentKind.Accessory => stats + accessoryStrengthening.Increment(item, instance, factors),
            _ => throw new InvalidDataException("Unmapped equipment strengthening category.")
        };
        // 1404BE550 calls 1404BADC0 after its main-stat increment. Above required
        // level75, quality uses the original normalized vector, excluding affixes.
        // Null is old local state, not permission to reroll or write a baseline.
        stats = stats.ApplyQuality(instance.AttributeQuality ?? ItemAttributeQuality.Baseline, item.RequiredLevel > 75 ? basis : null);
        // Current1404B6A00 stores max level by effect ID. All mapped equipment
        // effects here have level1, so duplicate references must not stack.
        var effects = definition.BaseEffects.Select(e => e.EffectId)
            .Concat(combinations.Select(c => c.Definition.EffectId).Where(id => id != 0))
            .Concat(definition.Milestones.Where(e => factors.Level >= e.Level).Select(e => e.Macro.EffectId))
            .Distinct().SelectMany(GetEffects).ToArray();
        return new(instance, definition, factors, stats, Array.AsReadOnly(effects), active)
        {
            QualityContributions = combinations,
            AttackAttribute = combinations.LastOrDefault(c => c.Definition.AttackAttribute != 0)?.Definition.AttackAttribute ?? 0
        };
    }

    private StrengthenedItemContribution BuildWeaponGem(CharacterInitialProfile profile, InventoryContainer group, InventoryItem instance)
    {
        weaponGems.RequireSlot(profile, instance.Slot);
        weaponGems.RequireItem(profile, instance);
        if (group.Capacity != weaponGems.Capacity || instance.ContainerId != group.Id || instance.Enchantments is not null)
            throw new InvalidDataException("weapon-gem-instance-container-or-enchantment-invalid");
        if (instance.StrengthLevel != 0 || instance.StrengthPotential != 0 || instance.StrengthMultiplier != 1f)
            throw new InvalidDataException("weapon-gem-strengthening-input-unmapped");
        var definition = GetDefinition(instance.TemplateId);
        var combinations = ReadCombinations(instance);
        var stats = combinations.Aggregate(definition.BaseAttributes, (sum, combo) => sum + combo.Attributes);
        var effects = definition.BaseEffects.Select(e => e.EffectId)
            .Concat(combinations.Select(c => c.Definition.EffectId)).Where(id => id != 0)
            .Distinct().SelectMany(GetEffects).ToArray();
        return new(instance, definition, new(0, 100, 0), stats, Array.AsReadOnly(effects),
            weaponGems.Active(profile, weaponGems.Get(instance.TemplateId))) { QualityContributions = combinations };
    }

    private IReadOnlyList<EquipmentQualityComboContribution> ReadCombinations(InventoryItem instance)
    {
        if (instance.QualityCombos is not { } combos) return Array.Empty<EquipmentQualityComboContribution>();
        ItemQualityCombo[] slots = [combos.Slot0, combos.Slot1, combos.Slot2, combos.Slot3];
        var result = new List<EquipmentQualityComboContribution>(4);
        for (byte slot = 0; slot < slots.Length; slot++)
        {
            var value = slots[slot];
            if (value.ReferenceId == 0) continue;
            var definition = qualityCombos.GetDefinition(value.ReferenceId);
            if (definition.AttackAttribute > 6)
                throw new InvalidDataException($"Equipment combo {value.ReferenceId} has unmapped attack attribute {definition.AttackAttribute}.");
            if (definition.AdditionalAttributes.Count != 0)
                throw new InvalidDataException($"Equipment combo {value.ReferenceId} needs native attribute consumers: " +
                    string.Join(",", definition.AdditionalAttributes.Select(a => $"index{a.NativeIndex}={a.Value}")));
            result.Add(new(slot, value, definition, EquipmentQualityCombination.Scale(definition.Attributes, value.Ratio)));
        }
        return result.AsReadOnly();
    }

    private StrengthenedItemContribution BuildCostume(CharacterInitialProfile profile, InventoryContainer group, InventoryItem instance)
    {
        var item = items(instance.TemplateId) ?? throw new InvalidDataException("costume-template-unavailable");
        if (group.Kind != InventoryContainerKind.Equipment || group.GroupId != 1 || instance.ContainerId != group.Id
            || item.EquipmentGroup != 1 || item.ItemType is < 31 or > 36 || !item.AllowsEquipmentSlot(instance.Slot)
            || instance.Slot >= group.Capacity || instance.Quantity != 1 || profile.Level < item.RequiredLevel
            || item.MaximumLevel != 0 && profile.Level > item.MaximumLevel
            || item.RequiredClassMask != 0 && (item.RequiredClassMask & (profile.ClassMask | profile.SecondaryClassMask)) == 0
            || item.CostumeWeaponClassMask != 0 && (item.CostumeWeaponClassMask & (profile.ClassMask | profile.SecondaryClassMask)) == 0)
            throw new InvalidDataException($"costume/{instance.TemplateId}: invalid-group-slot-or-requirement");
        ItemDurability.ValidateWire(instance, item);
        if (instance.StrengthLevel != 0 || instance.StrengthPotential != 0 || instance.StrengthMultiplier != 1f)
            throw new InvalidDataException($"costume/{instance.TemplateId}: strengthening-state-unmapped");
        var definition = GetDefinition(instance.TemplateId);
        var combinations = ReadCombinations(instance);
        var stats = combinations.Aggregate(definition.BaseAttributes, (sum, combo) => sum + combo.Attributes);
        var enchantment = costumeEnchantments.Contributions(instance);
        stats += enchantment.Attributes;
        var effects = definition.BaseEffects.Select(effect => effect.EffectId)
            .Concat(enchantment.Effects)
            .Concat(combinations.Select(combo => combo.Definition.EffectId)).Where(id => id != 0)
            .Distinct().SelectMany(id =>
            {
                var effect = combatEffects.Get(id).Definition ?? throw new InvalidDataException($"costume-effect/{id}: missing-current-source");
                return effect.Macros.Select(macro => new EquipmentEffectMacro(id, checked((int)macro.Kind),
                    Array.AsReadOnly(macro.Command?.Parameters.Select(p => checked((float)p)).ToArray() ?? [])));
            }).ToArray();
        return new(instance, definition, new(0, 100, 0), stats, Array.AsReadOnly(effects), true)
        { QualityContributions = combinations };
    }

    private float ReadDefaultRange() => defaultRange.Value;

    private static float LoadDefaultRange(ClientResourceCatalog resources)
    {
        var source = resources.GetSourceInfo("C_Parameter.ini");
        var rows = resources.GetByClientId("C_Parameter.ini", 85);
        if (source is null || source.ColumnCount != 3 || source.Sha256.Length != 64
            || rows.Count != 1 || rows[0].Fields.Length != 3)
            throw new InvalidDataException("Missing/ambiguous hash-checked C_Parameter.ini/85 definition.");
        float range = checked((float)Number(rows[0].Fields[1]));
        if (!float.IsFinite(range) || range <= 0)
            throw new InvalidDataException("Missing current no-main-weapon default range.");
        return range;
    }

    private StrengthenedEquipmentDefinition LoadDefinition(uint id)
    {
        var item = items(id) ?? throw new InvalidDataException("Missing current item identity.");
        if (item.ItemType == 41) return LoadMountDefinition(item);
        if (item.ItemType == 119)
        {
            var gem = weaponGems.Get(id);
            return new(id, StrengthEquipmentKind.Accessory, gem.Attributes,
                Array.AsReadOnly(gem.EffectIds.SelectMany(GetEffects).ToArray()), [],
                "Impact58 type119 dedicated weapon gem; ordinary durability/quality scaling excluded by1404B9170");
        }
        if (item.EquipmentGroup == 1 && item.ItemType is >= 31 and <= 36)
        {
            var fields = Fields(resources.GetByClientId("C_ItemMall.ini", id).Count > 0 ? "C_ItemMall.ini" : "C_Item.ini", id, 69);
            if (Number(fields[37]) != 0 || Enumerable.Range(46, 5).Any(index => Number(fields[index]) != 0))
                throw new InvalidDataException($"costume/{id}: additional-base-attribute-inputs-unmapped");
            var axes = Enumerable.Range(40, 6).Select(index => checked((int)Number(fields[index]))).ToArray();
            var effects = item.EffectIds.Distinct().SelectMany(effectId =>
            {
                var effect = combatEffects.Get(effectId).Definition
                    ?? throw new InvalidDataException($"costume/{id}/effect/{effectId}: source-unavailable");
                return effect.Macros.Select(macro => new EquipmentEffectMacro(effectId, checked((int)macro.Kind),
                    Array.AsReadOnly(macro.Command?.Parameters.Select(p => checked((float)p)).ToArray() ?? [])));
            }).ToArray();
            return new(id, StrengthEquipmentKind.Costume, new(axes[0], axes[1], axes[2], axes[3], axes[4], axes[5]), Array.AsReadOnly(effects), [],
                "Impact58 costume group1 template effect_ids_raw; shared current C_Enchant/C_ItemMallEnchant macro projection");
        }
        var kind = item.ItemType switch
        {
            >= 1 and <= 5 => StrengthEquipmentKind.Armor,
            >= 7 and <= 27 => StrengthEquipmentKind.Weapon,
            6 or 37 or 38 or 39 => StrengthEquipmentKind.Accessory,
            _ => throw new InvalidDataException("This rebuild supports mapped normal armor, accessories and current type7..27 weapons.")
        };
        string source = resources.GetByClientId("C_ItemMall.ini", id).Count > 0 ? "C_ItemMall.ini" : "C_Item.ini";
        var f = Fields(source, id, 69);
        if (Number(f[37]) != 0
            || Number(f[14]) != 0 || item.EquipmentSlot is null || item.EquipmentGroup != 0
            || Enumerable.Range(23, 4).Any(i => !string.IsNullOrWhiteSpace(f[i]))
            || Enumerable.Range(46, 5).Any(i => Number(f[i]) != 0)
            || (kind == StrengthEquipmentKind.Weapon && weapons.GetDefinition(id) is null))
            throw new InvalidDataException("Additional equipment conditions/growth/native fields need their own composition.");
        var v = Enumerable.Range(40, 6).Select(i => checked((int)Number(f[i]))).ToArray();
        if (v.Any(n => n < 0)) throw new InvalidDataException("Negative template attributes are outside the mapped equipment scope.");
        var stats = new EquipmentAttributeValues(v[0], v[1], v[2], v[3], v[4], v[5]);
        var baseEffects = f[22].Split(';', StringSplitOptions.RemoveEmptyEntries)
            .SelectMany(raw => GetEffects(checked((uint)Number(raw)))).ToArray();
        var strength = Fields("C_StrengthEnchant.ini", id, 16);
        // Current 1404BEF76..1404BF037 reads count P832 and threshold keys
        // P331..334/P828..831/P827. C_StrengthEnchant holds the referenced IDs.
        int count = checked((int)Number(Fields("C_Parameter.ini", 832, 3)[1]));
        if (count is < 0 or > 9) throw new InvalidDataException("Invalid current strength milestone count.");
        var milestones = new List<(byte, EquipmentEffectMacro)>();
        for (int index = 0; index < count; index++)
        {
            uint key = checked((uint)(index < 4 ? index + 331 : index < 8 ? index + 824 : 827));
            int level = checked((int)Number(Fields("C_Parameter.ini", key, 3)[1]));
            if (level is < 1 or > 63) throw new InvalidDataException("Invalid current strength milestone level.");
            uint effect = checked((uint)Number(strength[index + 2]));
            if (effect != 0) milestones.AddRange(GetEffects(effect).Select(m => ((byte)level, m)));
        }
        return new(id, kind, stats, Array.AsReadOnly(baseEffects), milestones.AsReadOnly(),
            $"Impact58 {source}/{id}; SHA256={resources.GetSourceInfo(source)!.Sha256}; "
            + "base1404B4EA0, strength1404BE550, current C_StrengthEnchant/P331..334/P828..831/P827/P832; raw base V15 candidate without current preview budget normalization");
    }

    private IReadOnlyList<EquipmentEffectMacro> GetEffects(uint id) => effectDefinitions.GetOrAdd(id,
        key => Array.AsReadOnly(ReadEffect(key).ToArray()));

    private IEnumerable<EquipmentEffectMacro> ReadEffect(uint id)
    {
        var f = Fields("C_Enchant.ini", id, 63);
        if (Number(f[37]) != 0) throw new InvalidDataException("Timed equipment effects need their separate lifecycle.");
        for (int i = 0; i < 4; i++)
        {
            int offset = 9 + i * 7;
            int macro = checked((int)Number(f[offset]));
            var args = Enumerable.Range(offset + 1, 6).Select(j => checked((float)Number(f[j]))).ToArray();
            if (args.Any(n => !float.IsFinite(n))) throw new InvalidDataException("Nonfinite equipment macro argument.");
            if (macro == 0 && args.All(n => n == 0)) continue;
            if (macro == 0)
                throw new InvalidDataException("Invalid equipment macro arguments.");
            yield return new(id, macro, Array.AsReadOnly(args));
        }
    }

    private string[] Fields(string source, uint id, int columns)
    {
        var info = resources.GetSourceInfo(source);
        var rows = resources.GetByClientId(source, id);
        if (info is null || info.ColumnCount != columns || info.Sha256.Length != 64
            || rows.Count != 1 || rows[0].Fields.Length != columns)
            throw new InvalidDataException($"Missing/ambiguous hash-checked {source}/{id} definition.");
        return rows[0].Fields;
    }

    private static float[] SumPercent(IEnumerable<EquipmentEffectMacro> effects)
    {
        var sum = new float[6];
        foreach (var effect in effects.Where(e => e.MacroId == 2085))
            foreach (var (axis, value) in PlayerAttributeMacroFactory.ReadBasicRates(effect))
                sum[axis] += value;
        if (sum.Any(n => !float.IsFinite(n) || n is < 0 or > 100))
            throw new InvalidDataException("Equipment percentages exceed the current candidate scope.");
        return sum;
    }

    private static decimal Number(string raw) => string.IsNullOrWhiteSpace(raw) ? 0 :
        decimal.Parse(raw, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);
    private static int Round(float value) => checked((int)MathF.Round(value, MidpointRounding.AwayFromZero));
    private static int Percent(int value, float percent) => Round(value * ((100f + percent) / 100f));
}
