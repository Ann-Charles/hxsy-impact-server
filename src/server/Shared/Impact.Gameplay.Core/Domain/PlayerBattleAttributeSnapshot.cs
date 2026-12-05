using System.Collections.ObjectModel;

namespace Impact.Server.Domain;

// Final values reuse the existing qualified calculators. Current HP is mutable
// combat state, deliberately separate from the maximum-HP attribute.
public sealed record PlayerCombatAttributeCore
{
    private PlayerCombatAttributeCore(ushort level, uint maxHp, PlayerOffensiveCacheSnapshot? offensive,
        PlayerCombatCacheSnapshot? defensive)
    {
        if (level == 0 || maxHp == 0 || offensive is not null && offensive.Level != level
            || defensive is not null && defensive.Level != level)
            throw new InvalidDataException("Combat attribute core identity/level/maximum HP mismatch.");
        Level = level; MaxHp = maxHp; Offensive = offensive; Defensive = defensive;
    }

    public ushort Level { get; }
    public uint MaxHp { get; }
    public PlayerOffensiveCacheSnapshot? Offensive { get; }
    public PlayerCombatCacheSnapshot? Defensive { get; }
    public BiologyCombatAttributeCore? Biology { get; private init; }
    public bool Qualified => Biology is not null || Offensive is not null && Defensive is not null;
    public int? MainWeaponAttack => Offensive?.WeaponDamage1;
    public int? SubWeaponAttack => Offensive?.WeaponDamage2;
    public int? Critical => Offensive?.Critical;
    public int? Speed => Offensive?.Speed;
    public int? Defence => Defensive?.Defence;
    public int? Dodge => Defensive?.Dodge;
    // Keep the source sum for combat; the panel is bounded independently.
    public float? CriticalDamagePercent => UncappedCriticalDamagePercent ?? Offensive?.CriticalDamagePercent;
    public float? UncappedCriticalDamagePercent { get; internal init; }
    public float? HitRatePercent => Offensive?.HitRatePercent;
    public float? HealingPercent => Offensive?.HealingPercent;
    public ushort? AttackClockTenths => Offensive?.AttackClockTenths;
    public CharacterInitialProfile? PanelProfile { get; private init; }
    public PlayerSkillAttackComposition? SkillComposition { get; internal init; }
    public float? MovementSpeed { get; internal init; }
    public int? MainWeaponType { get; internal init; }
    public ushort? MainWeaponElement { get; internal init; }
    public int? MainSkillAttack { get; internal init; }

    // Panel template/provenance is transport metadata, not another numeric core.
    public bool Equals(PlayerCombatAttributeCore? other) => other is not null && Level == other.Level
        && MaxHp == other.MaxHp && Offensive == other.Offensive && Defensive == other.Defensive
        && MovementSpeed == other.MovementSpeed && SkillComposition == other.SkillComposition
        && MainWeaponType == other.MainWeaponType && MainWeaponElement == other.MainWeaponElement
        && MainSkillAttack == other.MainSkillAttack && Biology == other.Biology
        && UncappedCriticalDamagePercent == other.UncappedCriticalDamagePercent;
    public override int GetHashCode() => HashCode.Combine(HashCode.Combine(Level, MaxHp, Offensive, Defensive,
        MovementSpeed, SkillComposition, MainWeaponType, MainSkillAttack), UncappedCriticalDamagePercent, MainWeaponElement);

    public static PlayerCombatAttributeCore FromProfile(CharacterInitialProfile profile)
    {
        PlayerOffensiveCacheSnapshot.TryCreate(profile, out var offense);
        PlayerCombatCacheSnapshot.TryCreate(profile, out var defense);
        return FromCaches(profile.Level, profile.MaxHp, offense, defense) with { PanelProfile = profile };
    }

    public static PlayerCombatAttributeCore FromCaches(ushort level, uint maxHp,
        PlayerOffensiveCacheSnapshot? offensive, PlayerCombatCacheSnapshot? defensive)
        => new(level, maxHp, offensive, defensive);

    public static PlayerCombatAttributeCore FromBiology(ushort level, BiologyCombatAttributeCore attributes)
        => new(level, attributes.MaxHp, null, null) { Biology = attributes };
}

public sealed record PlayerAttributeDiagnostic(string Code, string? AttributeId, string Reason,
    AttributeSource? Source = null, uint? EffectId = null, int? SourceSlot = null,
    IReadOnlyList<string>? RawParameters = null, DateTimeOffset? ExpiresAt = null, uint? MacroKind = null);

// Published once by the producer. No ledger or mutable container is exposed.
// Conditional channels remain separate; a skill only selects compiled values.
public sealed class PlayerBattleAttributeSnapshot
{
    internal PlayerBattleAttributeSnapshot(uint actorId, long revision, DateTimeOffset validFrom,
        DateTimeOffset? validUntil, IReadOnlyDictionary<string, PlayerAttributeDefinition> definitions,
        IReadOnlyList<PlayerAttributeTotal> totals, PlayerCombatAttributeCore? core,
        IEnumerable<PlayerAttributeDiagnostic>? diagnostics = null, Guid? generation = null)
    {
        ActorId = actorId; Revision = revision; ValidFrom = validFrom; ValidUntil = validUntil;
        Generation = generation ?? Guid.NewGuid();
        Definitions = definitions;
        Totals = Array.AsReadOnly(totals.ToArray());
        Channels = new ReadOnlyDictionary<string, PlayerAttributeTotal>(Totals.ToDictionary(t => t.Definition.Id,
            StringComparer.Ordinal));
        Stages = new ReadOnlyDictionary<AttributeStage, IReadOnlyList<PlayerAttributeTotal>>(
            Enum.GetValues<AttributeStage>().ToDictionary(stage => stage,
                stage => (IReadOnlyList<PlayerAttributeTotal>)Array.AsReadOnly(Totals.Where(t => t.Definition.Stage == stage).ToArray())));
        Core = core;
        ConditionalCombat = new(Totals);
        Modifiers = new(Totals);
        Skills = new(Totals);
        var gaps = (diagnostics ?? []).Select(d => d with
        { RawParameters = d.RawParameters is null ? null : Array.AsReadOnly(d.RawParameters.ToArray()) }).ToList();
        if (core?.Offensive is null && core?.Biology is null) gaps.Add(new("offensive-core-unavailable", null, "No qualified final offensive values."));
        if (core?.Defensive is null && core?.Biology is null) gaps.Add(new("defensive-core-unavailable", null, "No qualified final defensive values."));
        foreach (var total in Totals.Where(t => !IsQualified(t.Definition)))
            foreach (var row in total.Sources)
                gaps.Add(new("attribute-consumer-unqualified", total.Definition.Id, total.Definition.Evidence,
                    row.Source, row.EffectId, row.SourceSlot, MacroKind: row.MacroKind));
        Diagnostics = gaps.AsReadOnly();
        PendingDefinitions = Array.AsReadOnly(definitions.Values.Where(d => !IsQualified(d)).ToArray());
    }

    public PlayerSkillAttributeSnapshot Skills { get; }
    public CombatModifierAttributeSnapshot Modifiers { get; }
    public PlayerConditionalCombatSnapshot ConditionalCombat { get; }
    public uint ActorId { get; }
    public Guid Generation { get; }
    public long Revision { get; }
    public DateTimeOffset ValidFrom { get; }
    public DateTimeOffset? ValidUntil { get; }
    public PlayerCombatAttributeCore? Core { get; }
    public PlayerOffensiveCacheSnapshot? Offensive => Core?.Offensive;
    public PlayerCombatCacheSnapshot? Defensive => Core?.Defensive;
    public IReadOnlyDictionary<string, PlayerAttributeDefinition> Definitions { get; }
    public IReadOnlyDictionary<string, PlayerAttributeTotal> Channels { get; }
    public IReadOnlyList<PlayerAttributeTotal> Totals { get; }
    public IReadOnlyDictionary<AttributeStage, IReadOnlyList<PlayerAttributeTotal>> Stages { get; }
    public IReadOnlyList<PlayerAttributeDefinition> PendingDefinitions { get; }
    public IReadOnlyList<PlayerAttributeDiagnostic> Diagnostics { get; }
    public bool CanCalculateCombat => Core?.Qualified == true && Diagnostics.Count == 0;
    public bool IsValidAt(DateTimeOffset now) => now >= ValidFrom && (!ValidUntil.HasValue || now < ValidUntil);

    public IReadOnlyList<PlayerAttributeTotal> Select(AttributeStage stage, AttributeCondition context)
        => Array.AsReadOnly(Stages[stage].Where(t => IsQualified(t.Definition)
            && t.Definition.Condition.Matches(context)).ToArray());

    // An absent qualified modifier is known zero. Unknown IDs/semantics are
    // unavailable, including when their current source count happens to be zero.
    public bool TryRead(string attributeId, AttributeCondition context, out double value,
        out PlayerAttributeDiagnostic? diagnostic)
    {
        value = 0; diagnostic = null;
        if (!Definitions.TryGetValue(attributeId, out var definition))
            diagnostic = new("unknown-attribute", attributeId, "Attribute is absent from this snapshot's registry.");
        else if (!IsQualified(definition))
            diagnostic = new("attribute-consumer-unqualified", attributeId, definition.Evidence);
        else if (!definition.Condition.HasRequiredFacts(context))
            diagnostic = new("attribute-context-unqualified", attributeId, "Required skill/target/weapon facts are unavailable.");
        else if (definition.Condition.Matches(context) && Channels.TryGetValue(attributeId, out var total)) value = total.Value;
        return diagnostic is null;
    }

    internal static bool IsQualified(PlayerAttributeDefinition definition) => definition.ConsumerQualified
        && definition.ConditionsQualified && definition.Unit != AttributeUnit.Unknown && definition.Stage != AttributeStage.Pending;

    internal static PlayerBattleAttributeSnapshot FromCore(uint actorId, long revision, PlayerCombatAttributeCore core, Guid? generation = null)
        => new(actorId, revision, DateTimeOffset.MinValue, null,
            new ReadOnlyDictionary<string, PlayerAttributeDefinition>(new Dictionary<string, PlayerAttributeDefinition>(StringComparer.Ordinal)),
            [], core, generation: generation);

    internal PlayerBattleAttributeSnapshot WithoutUsableCore() => new(ActorId, Revision, ValidFrom, ValidUntil,
        Definitions, Totals, null, Diagnostics.Append(CanCalculateCombat
            ? new PlayerAttributeDiagnostic("uncommitted-combat-core", null,
                "Factory final values do not match the scene's committed profile. Publish the matching committed profile before combat.")
            : new PlayerAttributeDiagnostic("combat-snapshot-not-qualified", null, "Active attribute gaps prevent combat qualification.")), Generation);
}
