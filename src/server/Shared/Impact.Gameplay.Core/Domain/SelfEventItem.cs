namespace Impact.Server.Domain;

public sealed record ItemSceneEventReference(uint MapId, uint EventId);
public sealed record ItemUseSpellPreparation(ushort SkillId, ushort PreparationTenths);
public sealed record SelfEventItemDefinition(uint ItemId, ushort CastTenths, byte RequiredLevel,
    byte MaximumLevel, uint ClassMask, uint CooldownKey, int CooldownMilliseconds,
    ItemUseConsumption Consumption, IReadOnlyList<ItemSceneEventReference> Events)
{
    // Both families use the same cast, consumption, cooldown and persisted
    // effect transaction. Only actual scene roots need a quest event owner.
    public bool RequiresSceneEvents => Events.Count != 0;
    public ItemUseSpellPreparation? Spell { get; init; }
    public IReadOnlyList<uint> EffectIds { get; init; } = [];
    public int EffectDurationTenths { get; init; } = -1;
}
public sealed record SelfEventItemLookup(SelfEventItemDefinition? Definition, string? Diagnostic);
