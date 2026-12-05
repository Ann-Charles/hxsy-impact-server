using Impact.Server.Domain;
using Impact.Server.Protocol;

namespace Impact.Map.Runtime;

// Original source values for a Map-owned cast. The completion is a new ordered
// business source, while the accepted source instance/template remain fixed.
public sealed record MapGameItemCast(uint TemplateId, long SourceInstanceId,
    InventoryAddress Source, byte[] OriginalPlaintext, ushort CastTenths,
    ScenePoint Origin, uint InitialHp, long StartedUtcMs, long CompleteUtcMs)
{
    public ItemUseSpellPreparation? Spell { get; init; }
    public CombatEffectEntity? ToolTarget { get; init; }
    public bool SpellPhase { get; init; }
    public Guid StartOperationId { get; init; }
    public long StartedReviveSequence { get; init; }
    public long StartedMovementStopSequence { get; init; }
}
