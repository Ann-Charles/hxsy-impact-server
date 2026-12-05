using Impact.Server.Domain;
using Impact.Server.Domain.Quests;

namespace Impact.Map.Runtime;

// Only the persistence projection of an actual retained Map effect cut is
// sent to Game. Runtime programs, delegates, factories and commit capabilities
// never enter this value message.
public sealed record MapSelfItemApplication(uint EffectId, CombatEffectEntity Caster,
    CombatEffectEntity Target, ushort Level, int StackDelta, int DurationTenths,
    bool PersistSelfEffect, bool Accepted, bool Suppressed, string? Diagnostic);
public sealed record MapSelfItemInstance(Guid InstanceId, uint EffectId, string SourceSha256,
    CombatEffectEntity Caster, ushort Level, ushort Stack, long AppliedTicks, long? ExpiresTicks);
public sealed record MapSelfItemTransition(CombatEffectEntity Owner, CandidateEffectChangeKind Kind,
    MapSelfItemInstance Before, MapSelfItemInstance? After);
public sealed record MapSelfItemEvent(int SourceSlot, CombatEffectEntity Caster,
    CombatEffectEntity Target, uint MapId, uint EventId);
public enum MapSelfItemConditionKind { EventState = 1, GeneratorState = 2, GeneratorCount = 3 }
public sealed record MapSelfItemConditionKey(MapSelfItemConditionKind Kind, uint First, uint Second, uint Third)
{
    public static MapSelfItemConditionKey? From(SceneEventCondition condition) => condition switch
    {
        SceneEventStateCondition state => new(MapSelfItemConditionKind.EventState, state.EventId, state.Enabled ? 1u : 0u, 0),
        SceneGeneratorStateCondition state => new(MapSelfItemConditionKind.GeneratorState, state.PlacementId, state.Enabled ? 1u : 0u, 0),
        SceneGeneratorCountCondition count => new(MapSelfItemConditionKind.GeneratorCount, count.PlacementId, count.Compare, count.Quantity),
        _ => null
    };
}
public sealed record MapSelfItemConditionFact(MapSelfItemConditionKey Key, bool Satisfied);
public sealed record MapGameSelfItemFact(Guid CutId, uint TemplateId, long SourceInstanceId,
    SharedSceneActor Player, long ElapsedTicks, bool Preview,
    IReadOnlyList<MapSelfItemApplication> Applications, IReadOnlyList<MapSelfItemTransition> Transitions,
    IReadOnlyList<MapSelfItemEvent> Events, SceneKnownEnchantState AfterEnchants,
    IReadOnlyList<MapSelfItemConditionFact> Conditions, string? Diagnostic = null);
public sealed record MapGameSelfItemInstallation(Guid CutId, string FixedTraceHash)
{
    public IReadOnlyDictionary<uint, QuestStatus> QuestStatuses { get; init; } = new Dictionary<uint, QuestStatus>();
    public uint? BodyType { get; init; }
}
