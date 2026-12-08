namespace Impact.Server.Domain;

// Immutable producer input, not a persisted cache. The catalog qualifies inputs;
// the factory owns their totals and the one final core/panel calculation.
public sealed class PlayerAttributeBuildPlan : IEquatable<PlayerAttributeBuildPlan>
{
    public const string Evidence = "Impact58 qualified baseline/equipment inputs; existing candidate six-axis composition and native stat-point rounding";
    public static AttributeRule Add { get; } = PlayerAttributeMacroFactory.EquipmentAdd;
    public static AttributeSource LevelSource { get; } = new(AttributeSourceKind.Progression, "character/level");
    public static AttributeSource PointsSource { get; } = new(AttributeSourceKind.Progression, "character/stat-points");
    public static AttributeSource DefaultsSource { get; } = new(AttributeSourceKind.Baseline, "character/defaults");
    public static IReadOnlyList<PlayerAttributeDefinition> Definitions { get; } = Array.AsReadOnly(
        new[] { "baseline.attack", "baseline.sub-attack", "baseline.critical", "baseline.speed", "baseline.hp",
            "baseline.defence", "baseline.dodge", "baseline.level", "baseline.class", "baseline.secondary-class", "baseline.clock", "weapon.main-attack",
            "weapon.sub-attack", "weapon.main-type", "weapon.sub-type", "weapon.main-element", "weapon.sub-element", "weapon.clock", "points.damage-basis", "points.hp-basis" }
        .Select(id => new PlayerAttributeDefinition(id, null, AttributeStage.BaseFlat, AttributeUnit.Flat, new(), true, Evidence))
        .Concat(new[] { "baseline.critical-damage", "baseline.hit", "baseline.healing" }
            .Select(id => new PlayerAttributeDefinition(id, null, AttributeStage.BaseFlat, AttributeUnit.PercentagePoints, new(), true, Evidence)))
        .Append(new("baseline.movement", null, AttributeStage.BaseFlat, AttributeUnit.Scalar, new(), true,
            "Impact58 profile+64 reader float scaled by0.01 at1404D08C0; normal movement candidate97F9F0"))
        .ToArray());

    private readonly CharacterInitialProfile template;
    public IReadOnlyList<PlayerAttributeSourceUpdate> Sources { get; }
    public IReadOnlyList<EquipmentEffectEvent> EquipmentEvents { get; }

    // Runtime provenance must not break profile/cache idempotence. Compare
    // immutable inputs, not the object allocated by a repeated catalog rebuild.
    public bool Equals(PlayerAttributeBuildPlan? other) => other is not null
        && template.ClassMask == other.template.ClassMask && template.Level == other.template.Level
        && template.Provenance == other.template.Provenance && template.EquipmentAttributeBaseline == other.template.EquipmentAttributeBaseline
        && EquipmentEvents.SequenceEqual(other.EquipmentEvents)
        && Sources.Count == other.Sources.Count && Sources.Zip(other.Sources).All(p => p.First.Source == p.Second.Source
            && p.First.Contributions.SequenceEqual(p.Second.Contributions)
            && (p.First.Diagnostics ?? []).Count == (p.Second.Diagnostics ?? []).Count
            && (p.First.Diagnostics ?? []).Zip(p.Second.Diagnostics ?? []).All(d =>
                d.First with { RawParameters = null } == d.Second with { RawParameters = null }
                && (d.First.RawParameters ?? []).SequenceEqual(d.Second.RawParameters ?? [])));
    public override bool Equals(object? obj) => obj is PlayerAttributeBuildPlan other && Equals(other);
    public override int GetHashCode() => HashCode.Combine(template.ClassMask, template.Level, template.Provenance, template.EquipmentAttributeBaseline);

    public PlayerAttributeBuildPlan(CharacterInitialProfile template, IEnumerable<PlayerAttributeSourceUpdate> sources,
        IReadOnlyList<EquipmentEffectEvent>? equipmentEvents = null)
    {
        this.template = template with { AttributeBuildPlan = null };
        EquipmentEvents = Array.AsReadOnly((equipmentEvents ?? []).ToArray());
        Sources = Array.AsReadOnly(sources.Select(s => new PlayerAttributeSourceUpdate(s.Source,
            Array.AsReadOnly(s.Contributions.ToArray()), Array.AsReadOnly((s.Diagnostics ?? []).Select(d => d with
            { RawParameters = d.RawParameters is null ? null : Array.AsReadOnly(d.RawParameters.ToArray()) }).ToArray()))).ToArray());
    }

    public static bool Owns(AttributeSource source) => source == LevelSource || source == PointsSource || source == DefaultsSource
        || source.Kind == AttributeSourceKind.Equipment && (source.Instance.StartsWith("equipped/", StringComparison.Ordinal)
            || source.Instance.StartsWith("set/", StringComparison.Ordinal))
        || source.Kind == AttributeSourceKind.Passive && (source.Instance.StartsWith("adventure-road/", StringComparison.Ordinal)
            || source.Instance.StartsWith("weapon-expert/", StringComparison.Ordinal)
            || source.Instance.StartsWith("fashion/", StringComparison.Ordinal));

    // Also used by persistence before committing. Runtime Buffs are kept in the
    // live factory; a detached rebuild can supply an explicit complete Buff source.
    public PlayerAttributeFactory CreateFactory(uint actorId, IEnumerable<PlayerAttributeSourceUpdate>? additional = null)
    {
        var factory = new PlayerAttributeFactory(actorId,
            PlayerAttributeMacroFactory.QualifiedDefinitions.Concat(BuffAttributeProjection.Definitions));
        Publish(factory, additional);
        return factory;
    }

    public PlayerAttributeBatchResult Publish(PlayerAttributeFactory factory, IEnumerable<PlayerAttributeSourceUpdate>? additional = null)
        => factory.ApplyCompiledBatch(Updates(factory, additional), CompileCore);

    internal PlayerAttributeBatchResult PublishWithOwner(PlayerAttributeFactory factory, Action commit,
        IEnumerable<PlayerAttributeSourceUpdate>? additional = null)
        => factory.ApplyCompiledBatch(Updates(factory, additional), CompileCore, commit);

    internal PlayerBattleAttributeSnapshot Preview(PlayerAttributeFactory factory, DateTimeOffset now,
        IEnumerable<PlayerAttributeSourceUpdate>? additional = null)
        => factory.PreviewCompiledBatch(Updates(factory, additional), now, CompileCore);

    private PlayerCombatAttributeCore CompileCore(IReadOnlyList<PlayerAttributeTotal> totals)
    {
        var movement = CandidatePlayerMovement.Speed((float)(totals.SingleOrDefault(t => t.Definition.Id == "baseline.movement")?.Value ?? 0),
            (float)(totals.SingleOrDefault(t => t.Definition.Id == "movement.rate")?.Value ?? 0),
            (float)(totals.SingleOrDefault(t => t.Definition.Id == "movement.total-rate")?.Value ?? 0),
            totals.SingleOrDefault(t => t.Definition.Id == "movement.fixed-rate") is { } fixedRate ? (float)fixedRate.Value : null);
        if (!float.IsFinite(movement)) throw new InvalidDataException("attribute-movement-core-overflow");
        var composition = SkillComposition(totals);
        int mainType = checked((int)(totals.SingleOrDefault(t => t.Definition.Id == "weapon.main-type")?.Value ?? 0));
        var composed = Compose(totals);
        var convertedAttack = checked(CombatDamageMath.Round(composed.DerivedField36
            * (float)(totals.SingleOrDefault(t => t.Definition.Id == "conversion.defence.attack")?.Value ?? 0) / 100f)
            + HpAttackConversion(composed.MaxHp, totals));
        var skillBeforeTotal = StatPointAttributeContribution.ComposeDamage(composition.MainAttackBeforePercentage,
            composition.NativePercentages.Attack + composition.ActivePercentages.Attack, composition.DamagePointBasisPoints) + convertedAttack;
        var skillAttack = Math.Clamp(checked((int)(skillBeforeTotal
            * Math.Max(0, 1 + (totals.SingleOrDefault(t => t.Definition.Id == "basic.total-rate.attack")?.Value ?? 0) / 100))), 0, 99999999);
        return PlayerCombatAttributeCore.FromProfile(composed) with
        {
            SkillComposition = composition,
            MainWeaponType = mainType,
            MainWeaponElement = totals.SingleOrDefault(t => t.Definition.Id == "weapon.main-element") is { Value: >= 0 and <= 6 } weaponElement
                && weaponElement.Value == Math.Truncate(weaponElement.Value) ? checked((ushort)weaponElement.Value)
                : mainType == 0 ? (ushort)0 : null,
            UncappedCriticalDamagePercent = CombatDamageMath.Round((float)(totals.SingleOrDefault(t => t.Definition.Id == "baseline.critical-damage")?.Value ?? 0)
                + (float)(totals.SingleOrDefault(t => t.Definition.Id == "core.critical-damage")?.Value ?? 0)),
            MainSkillAttack = skillAttack,
            MovementSpeed = movement
        };
    }

    private IEnumerable<PlayerAttributeSourceUpdate> Updates(PlayerAttributeFactory factory, IEnumerable<PlayerAttributeSourceUpdate>? additional)
    {
        PlayerAttributeSourceUpdate Rebind(PlayerAttributeSourceUpdate source) => source with
        { Contributions = Array.AsReadOnly(source.Contributions.Select(c => c with { ActorId = factory.ActorId }).ToArray()) };
        var updates = Sources.Select(Rebind).Concat(additional ?? []).ToArray();
        var retained = updates.Select(u => u.Source).ToHashSet();
        var removals = Enum.GetValues<AttributeSourceKind>().SelectMany(factory.ReadSources)
            .Where(s => Owns(s) && !retained.Contains(s)).Select(PlayerAttributeSourceUpdate.Remove);
        return updates.Concat(removals).ToArray();
    }

    public CharacterInitialProfile Compose(IReadOnlyList<PlayerAttributeTotal> totals) => Compose(totals, projectPanel: true);

    private CharacterInitialProfile Compose(IReadOnlyList<PlayerAttributeTotal> totals, bool projectPanel)
    {
        double Value(string id) => totals.SingleOrDefault(t => t.Definition.Id == id)?.Value ?? 0;
        int Integer(string id) => checked((int)Value(id));
        float Rate(string id) => checked((float)Value(id));
        var level = checked((ushort)Integer("baseline.level"));
        if (level != template.Level || Integer("baseline.class") != template.ClassMask
            || Integer("baseline.secondary-class") != template.SecondaryClassMask)
            throw new InvalidDataException("attribute-level-class-source-mismatch");
        var captured = template.EquipmentAttributeBaseline ?? throw new InvalidDataException("attribute-baseline-unavailable");
        int[] bases = [Integer("baseline.attack"), Integer("baseline.critical"), Integer("baseline.speed"),
            Integer("baseline.hp"), Integer("baseline.defence"), Integer("baseline.dodge")];
        var rates = PlayerAttributeMacroFactory.BasicRateIds.Select(Rate).ToArray();
        if (rates.Any(r => !float.IsFinite(r))) throw new InvalidDataException("Nonfinite basic attribute percentage.");
        var points = new StatPointAttributeContribution(Integer("points.damage-basis"), Integer("points.hp-basis"), 0, 0, 0, 0);
        int Flat(int axis) => Integer(PlayerAttributeMacroFactory.BasicRateIds[axis].Replace(".rate.", ".flat.", StringComparison.Ordinal));
        int Compose(int axis, int basis, int weapon = 0) => points.Compose(axis,
            Math.Max(0, checked(basis + Flat(axis) + weapon)), rates[axis]);
        int Total(int axis, int value, int minimum, int maximum) => Math.Clamp(checked((int)(value * Math.Max(0,
            1 + Value(PlayerAttributeMacroFactory.BasicRateIds[axis].Replace("basic.rate.", "basic.total-rate.", StringComparison.Ordinal)) / 100))), minimum, maximum);
        int main = Math.Clamp(Compose(0, bases[0], Integer("weapon.main-attack")), 0, 99999999);
        int sub = Math.Clamp(Compose(0, Integer("baseline.sub-attack"), Integer("weapon.sub-attack")), 0, 99999999);
        int critical = Math.Clamp(Compose(1, bases[1]), 0, 99999), speed = Math.Clamp(Compose(2, bases[2]), 0, 99999);
        int maxHp = Math.Clamp(Compose(3, bases[3]), 1, 99999999);
        int defence = Math.Clamp(Compose(4, bases[4]), 0, 99999), dodge = Math.Clamp(Compose(5, bases[5]), 0, 99999);
        int ConvertAttack(string id) => checked((int)MathF.Round(main * Rate(id) * 0.01f, MidpointRounding.AwayFromZero));
        maxHp = Math.Clamp(checked(maxHp + ConvertAttack(EquipmentAttributeChannels.AttackConversions[0])), 1, 99999999);
        defence = Math.Clamp(checked(defence + ConvertAttack(EquipmentAttributeChannels.AttackConversions[1])), 0, 99999);
        dodge = Math.Clamp(checked(dodge + ConvertAttack(EquipmentAttributeChannels.AttackConversions[2])), 0, 99999);
        // Freeze HP/defence after the existing2089 attack conversions and
        // their total-rate stages. Every reverse conversion reads this one
        // baseline; newly derived attack never feeds back into2089, even when
        // HP->attack2094 and defence->attack2090 are both present.
        var conversionDefence = Total(4, defence, 0, 99999);
        var attackFromHp = HpAttackConversion(checked((uint)Total(3, maxHp, 1, 99999999)), totals);
        int ConvertDefence(string axis) => CombatDamageMath.Round(conversionDefence * Rate("conversion.defence." + axis) / 100f);
        var attackFromDefence = ConvertDefence("attack");
        main = Math.Clamp(checked(main + attackFromDefence + attackFromHp), 0, 99999999);
        sub = Math.Clamp(checked(sub + attackFromDefence + attackFromHp), 0, 99999999);
        critical = Math.Clamp(checked(critical + ConvertDefence("critical")), 0, 99999);
        speed = Math.Clamp(checked(speed + ConvertDefence("speed")), 0, 99999);
        main = Total(0, main, 0, 99999999); sub = Total(0, sub, 0, 99999999);
        critical = Total(1, critical, 0, 99999); speed = Total(2, speed, 0, 99999);
        maxHp = Total(3, maxHp, 1, 99999999); defence = Total(4, defence, 0, 99999); dodge = Total(5, dodge, 0, 99999);
        float hit = Rate("baseline.hit") + Rate("core.hit");
        float criticalDamage = Rate("baseline.critical-damage") + Rate("core.critical-damage");
        if (!float.IsFinite(hit) || MathF.Truncate(hit) != hit || !float.IsFinite(criticalDamage)
            || MathF.Truncate(criticalDamage) != criticalDamage
            || critical is < 0 or > 99999 || speed is < 0 or > 99999 || defence < 0 || dodge < 0)
            throw new InvalidDataException("Unified attribute core exceeds the qualified normal-player scope.");
        // Real actor debuffs (2091) may subtract more hit than the baseline.
        // Preserve the full source, then bound the final combat/panel value.
        hit = CandidateHitRatePolicy.Compose(hit, totals.SingleOrDefault(total =>
            total.Definition.Id == CandidateHitRatePolicy.CapExtraChannel)?.Value ?? 0);
        criticalDamage = Math.Clamp(criticalDamage, 100f, Math.Max(100f, 300f + Rate("combat.critical-cap-extra")));
        var interval = checked((ushort)Integer("baseline.clock"));
        if (Integer("weapon.clock") is > 0 and var weaponClock)
        {
            float demand = Math.Clamp(((float)level * level + 30f) / 20f, 0f, 280f);
            float remaining = (100f - Math.Clamp(speed / demand, 0f, 50f)
                - Math.Clamp(Rate("combat.attack-speed-effect"), -50f, 9999f)) / 100f;
            interval = checked((ushort)Math.Max(5, (int)MathF.Round(weaponClock * remaining, MidpointRounding.AwayFromZero)));
        }
        float baseMovement = Rate("baseline.movement");
        float liveMovement = CandidatePlayerMovement.Speed(baseMovement, Rate("movement.rate"),
            Rate("movement.total-rate"),
            totals.SingleOrDefault(t => t.Definition.Id == "movement.fixed-rate") is { } fixedMove ? (float)fixedMove.Value : null);
        float movementPercent = baseMovement > 0f && float.IsFinite(liveMovement)
            ? MathF.Round(liveMovement / baseMovement * 100f, 2, MidpointRounding.AwayFromZero)
            : template.DerivedField68;
        var calculated = template with
        {
            AttributeBuildPlan = this,
            DerivedAttributePercentages = new(rates[0], rates[1], rates[2], rates[3], rates[4], rates[5]),
            MaxHp = checked((uint)maxHp),
            CurrentHp = captured.InitializeFallbackHealth && level == 1 && template.CurrentHp == 1 && template.MaxHp == 1
                ? checked((uint)maxHp) : maxHp < template.MaxHp ? Math.Min(template.CurrentHp, checked((uint)maxHp)) : template.CurrentHp,
            DerivedField32 = checked((uint)critical), DerivedField36 = checked((uint)defence), DerivedField40 = checked((uint)dodge),
            DerivedField48 = criticalDamage, DerivedField52 = hit,
            DerivedField56 = Math.Max(0f, Rate("baseline.healing") + Rate("core.healing-rate")),
            DerivedField60 = interval, DerivedField68 = movementPercent,
            DerivedField72 = checked((uint)main), DerivedField76 = checked((uint)sub), DerivedField80 = checked((uint)speed)
        };
        return projectPanel ? calculated with { NativePanelFlatAdjustments = NativePanelFlats(totals, calculated) } : calculated;
    }

    private static int HpAttackConversion(uint maximum, IReadOnlyList<PlayerAttributeTotal> totals)
        => CombatDamageMath.Round(maximum
            * (float)(totals.SingleOrDefault(t => t.Definition.Id == "conversion.hp.attack")?.Value ?? 0) / 100f);

    private static bool IsOmittedFromNativePanel(PlayerAttributeDefinition definition, PlayerAttributeContribution row) =>
        row.NativePanelEquipmentOmission
        || definition.Id.StartsWith("basic.total-rate.", StringComparison.Ordinal)
        || definition.Id.StartsWith("conversion.", StringComparison.Ordinal)
        || (definition.Id.StartsWith("basic.flat.", StringComparison.Ordinal)
            && row.Source != PointsSource && row.Source != LevelSource && row.Source != DefaultsSource
            && (row.Source.Kind != AttributeSourceKind.Equipment || row.Source.Instance.StartsWith("set/", StringComparison.Ordinal)));

    private EquipmentAttributeValues NativePanelFlats(IReadOnlyList<PlayerAttributeTotal> totals, CharacterInitialProfile full)
    {
        if (!totals.Any(total => total.Sources.Any(row => IsOmittedFromNativePanel(total.Definition, row))))
            return EquipmentAttributeValues.Zero;
        // Native keys1343..1348 are final flat adjustments. Project everything the
        // client's EquipmentWnd omits (weapon gems, total-rate 2102, conversions
        // 2089/2090/2094, and passive/set flat bonuses) through the same stages
        // before encoding the difference so panel six-axis totals match S8825.
        var nativeTotals = totals.Select(total => total.Sources.Any(row => IsOmittedFromNativePanel(total.Definition, row))
            ? total with { Value = total.Sources.Where(row => !IsOmittedFromNativePanel(total.Definition, row)).Sum(row => row.Value) }
            : total).ToArray();
        var native = Compose(nativeTotals, projectPanel: false);
        return new(checked((int)full.DerivedField72 - (int)native.DerivedField72),
            checked((int)full.DerivedField32 - (int)native.DerivedField32),
            checked((int)full.DerivedField80 - (int)native.DerivedField80),
            checked((int)full.MaxHp - (int)native.MaxHp),
            checked((int)full.DerivedField36 - (int)native.DerivedField36),
            checked((int)full.DerivedField40 - (int)native.DerivedField40));
    }

    public PlayerSkillAttackComposition SkillComposition(IReadOnlyList<PlayerAttributeTotal> totals)
    {
        int Integer(string id) => checked((int)(totals.SingleOrDefault(t => t.Definition.Id == id)?.Value ?? 0));
        float Sum(string id, bool buff) => totals.SingleOrDefault(t => t.Definition.Id == id)?.Sources
            .Where(s => (s.Source.Kind == AttributeSourceKind.Buff) == buff).Aggregate(0f, (v, s) => v + (float)s.Value) ?? 0;
        WeaponAttributePercentages Rates(bool buff) => new(Sum("basic.rate.attack", buff), Sum("basic.rate.critical", buff),
            Sum("basic.rate.speed", buff), Sum("basic.rate.hp", buff), Sum("basic.rate.defence", buff), Sum("basic.rate.dodge", buff));
        int SkillBasis(string slot, string baseline)
        {
            int weapon = Integer($"weapon.{slot}-attack"), type = Integer($"weapon.{slot}-type");
            float rate = totals.Where(t => t.Definition.CombatRole == CombatAttributeRole.WeaponDamageRate
                && t.Definition.Condition.WeaponType == type).Aggregate(0f, (v, t) => v + unchecked((short)checked((int)t.Value)));
            if (rate == 0) return checked(Integer(baseline) + Integer("basic.flat.attack") + weapon);
            // V15 982360: scale raw selected weapon only; public attack and
            // growth remain outside. Truncate once before point/rate composition.
            float equipment = (float)checked(Integer("basic.flat.attack") + weapon) + (rate / 100f) * weapon;
            return checked((int)(Integer(baseline) + equipment));
        }
        return new(SkillBasis("main", "baseline.attack"), SkillBasis("sub", "baseline.sub-attack"),
            checked(Integer("baseline.critical") + Integer("basic.flat.critical")),
            checked(Integer("baseline.speed") + Integer("basic.flat.speed")), Rates(false), Rates(true), Evidence)
        { DamagePointBasisPoints = Integer("points.damage-basis") };
    }
}
