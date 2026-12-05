namespace Impact.Server.Domain;

public sealed partial class SharedSceneInstance
{
    // Each append advances its own sequence and trims its bounded queue in
    // the same world turn. Reuse only that immutable event array: actors,
    // online HP, Buff state and reservation before-images remain fresh reads.
    private sealed class EventSnapshot<T>
    {
        private long sequence = -1;
        private IReadOnlyList<T> value = [];

        internal IReadOnlyList<T> Read(Queue<T> events, long currentSequence)
        {
            if (sequence == currentSequence) return value;
            var next = Array.AsReadOnly(events.ToArray());
            value = next; sequence = currentSequence;
            return next;
        }
    }

    private readonly EventSnapshot<SceneOrdinaryCombatEvent> combatEventSnapshot = new();
    private readonly EventSnapshot<ScenePlayerOrdinaryCombatEvent> playerOrdinaryEventSnapshot = new();
    private readonly EventSnapshot<ScenePlayerTargetSkillEvent> playerSkillEventSnapshot = new();
    private readonly EventSnapshot<ScenePlayerEffectDamageEvent> playerEffectDamageEventSnapshot = new();
    private readonly EventSnapshot<ScenePlayerFuryEvent> playerFuryEventSnapshot = new();
    private readonly EventSnapshot<SceneGeneratorActionEvent> generatorActionSnapshot = new();
    private readonly EventSnapshot<SceneMonsterSkillEvent> monsterSkillEventSnapshot = new();
    private readonly EventSnapshot<SceneWorldEffectEvent> worldEffectEventSnapshot = new();
}
