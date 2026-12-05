namespace Impact.Server.Domain;

// Current Impact resource identities/layouts; macro control flow is a V15 candidate.
// No spell damage, loot or learned-skill eligibility is inferred from a tool animation.
public sealed record ToolMonsterCheck(uint Minimum, uint Maximum);
public sealed record TargetToolDefinition(uint ItemId, ushort SkillId, uint TargetMode,
    uint Parameter2Raw, float RangeCandidate, byte RequiredLevel, byte MaximumLevel,
    uint ClassMask, uint CooldownKey, int CooldownMilliseconds, ItemUseConsumption Consumption,
    IReadOnlyList<ToolMonsterCheck> Checks, IReadOnlyList<SceneEventProgram> Events)
{
    public ItemUseSpellPreparation? Spell { get; init; }
}
public sealed record TargetToolLookup(TargetToolDefinition? Definition, string? Diagnostic);
public sealed record ToolTargetAuthority(SharedSceneActor Player, SharedSceneActor Target,
    Guid Incarnation, string SceneKey);
