using Impact.Server.Domain;

namespace Impact.Server.Persistence;

public sealed partial class ItemUseStore
{
    private CharacterAssetSnapshot? ReadSceneMemory(long account, long character)
    {
        if (databasePath.Assets is not { } assets) return null;
        return assets.TryRead(account, character, out var state) ? state
            : throw new CharacterAssetUnavailableException("Scene effect owner is not ready in character memory.");
    }
    internal static CharacterQuestAssetState PlanSceneEffectTransitions(CharacterQuestAssetState state, uint actor,
        CandidateEffectBatchResult effects, TimeSpan elapsed, long now)
    {
        if (!effects.Accepted) throw new InvalidDataException("Rejected scene effect cannot be persisted.");
        var buffs = state.SceneBuffs.ToDictionary();
        foreach (var change in effects.Transitions)
        {
            if (change.Owner.ActorId != actor) throw new InvalidDataException("Self scene effect owner changed.");
            var instance = change.Change.After ?? change.Change.Before;
            if (change.Change.Kind is CandidateEffectChangeKind.Removed or CandidateEffectChangeKind.Expired)
                buffs.Remove(instance.Definition.EffectId);
            else buffs[instance.Definition.EffectId] = SceneEffectRow(instance, elapsed, now);
        }
        return buffs.Count == state.SceneBuffs.Count && buffs.All(p => state.SceneBuffs.GetValueOrDefault(p.Key) == p.Value)
            ? state : state with { SceneBuffs = buffs };
    }
    private static QuestPersistentSceneBuff SceneEffectRow(CandidateCombatEffectInstance instance, TimeSpan elapsed, long now)
        => new(instance.Level, instance.Stack, instance.ExpiresAt is { } end
            ? checked(now + (long)Math.Ceiling((end - elapsed).TotalMilliseconds)) : long.MaxValue, true);
    internal static CharacterQuestAssetState PlanPersistentItemEffects(CharacterQuestAssetState state,
        IReadOnlyList<CandidateCombatEffectInstance> instances, TimeSpan elapsed, long now)
    {
        var rows = instances.GroupBy(i => i.Definition.EffectId).ToDictionary(g => g.Key, g => SceneEffectRow(g.Last(), elapsed, now));
        var buffs = state.SceneBuffs.Where(p => !p.Value.RestoreWithoutOnce || rows.ContainsKey(p.Key)).ToDictionary();
        foreach (var pair in rows) buffs[pair.Key] = pair.Value;
        return buffs.Count == state.SceneBuffs.Count && buffs.All(p => state.SceneBuffs.GetValueOrDefault(p.Key) == p.Value)
            ? state : state with { SceneBuffs = buffs };
    }
    internal static CharacterQuestAssetState PlanProducedSceneEvents(CharacterQuestAssetState state,
        IReadOnlyList<ItemSceneEventReference> roots)
        => roots.Count == 0 ? state : state with { ItemSceneEvents = [.. state.ItemSceneEvents,
            .. roots.Select(root => new QuestItemSceneAsset(Guid.NewGuid(), 0, root.MapId, root.EventId))] };
    private void MutateSceneMemory(long account, long character, Func<CharacterQuestAssetState, CharacterQuestAssetState> calculate)
        => databasePath.Assets!.Mutate(account, character, source =>
        {
            var next = calculate(source.State.Quests);
            return new CharacterAssetMutation<bool>(source.State.Inventory, source.State.Profile, true)
            { Changed = !ReferenceEquals(next, source.State.Quests), Quests = next };
        });
    public void CompleteSceneEvent(long account, long character, ItemSceneEventReceipt root)
    {
        if (databasePath.Assets is null) { CompleteSceneEvent(account, character, root.Id); return; }
        MutateSceneMemory(account, character, tasks =>
        {
            var prior = tasks.ItemSceneEvents.SingleOrDefault(e => e.Identity == root.MemoryIdentity);
            if (prior is null || prior.Completed) return tasks;
            return tasks with { ItemSceneEvents = tasks.ItemSceneEvents.Select(e => e == prior ? e with { Completed = true } : e).ToArray() };
        });
    }
}
