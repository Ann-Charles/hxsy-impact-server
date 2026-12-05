namespace Impact.Server.Domain;

public sealed partial class SharedSceneInstance
{
    private sealed record FixedEffectEmitter(ScenePlayerLease Owner, CandidateCombatEffectRuntime Runtime,
        uint SourceEffect, Guid SourceInstance, PlayerOffensiveCacheSnapshot SourceCache, TimeSpan Until);

    private bool FixedEmitterSourceAlive(FixedEffectEmitter source)
        => elapsed < source.Until && TryPlayer(source.Owner, out var player) && player.Actor.IsAlive
            && !MapActorRetiring(player) && ReferenceEquals(source.SourceCache, player.Actor.OffensiveCache);

    private void RetireFixedEmitter(Entry emitter)
    {
        if (!emitter.Actor.IsAlive || ActorReserved(emitter)) return;
        emitter.RewardOwnerCharacterId = null;
        CommitHealth(emitter, 0, emitter.Actor.MaxHp, null);
        biologyDeaths[emitter.Actor.ActorId] = biologyDeaths[emitter.Actor.ActorId] with
            { RewardOwnerCharacterId = null, IsToolRemoval = true };
        Console.WriteLine($"[{DateTimeOffset.Now:O}] fixed effect emitter retired: actor=0x{emitter.Actor.ActorId:X8}, "
            + $"incarnation={emitter.Incarnation:N}, source={emitter.FixedEmitter?.SourceEffect}, at={elapsed.TotalSeconds:F3}");
    }

    private void RetireInvalidFixedEmitters()
    {
        // At the exact finite deadline the ordinary clock/area self-retirement
        // runs before the existing natural lifetime fallback later this turn.
        foreach (var entry in actors.Values.Where(entry => entry.Actor.IsAlive && entry.FixedEmitter is not null).ToArray())
        {
            var source = entry.FixedEmitter!;
            if (!TryPlayer(source.Owner, out var player) || !player.Actor.IsAlive || MapActorRetiring(player)
                || !ReferenceEquals(source.SourceCache, player.Actor.OffensiveCache)) RetireFixedEmitter(entry);
        }
    }

    internal bool CanDispatchFixedEmitterPeriodic(CombatEffectEntity owner, CandidateEffectOnceCommand command)
    {
        if (!TryControlOwner(owner, out var entry) || entry!.FixedEmitter is not { } emitter || elapsed < emitter.Until) return true;
        // A late frame cannot pull or hurt after the finite deadline. Its
        // exact explicit self-retirement child may still settle before the
        // shared natural lifetime fallback; no arbitrary late command runs.
        return command is CandidateEffectTargetChildCommand { TargetMode: 1 } child
            && entry.Placement?.MonsterSkills?.Effects?.Programs(child.ChildId).Program is { Gaps.Count: 0 } program
            && program.Once is [CandidateEffectRetireEmitterCommand] && program.PeriodicCommands.Count == 0;
    }
}
