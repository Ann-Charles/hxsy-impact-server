using System.Collections.ObjectModel;

namespace Impact.Server.Domain;

public sealed partial class SharedSceneInstance
{
    private sealed record GeneratorEntry(LocalScenePlacement Placement, CandidateSceneGenerator Controller);
    private readonly Dictionary<uint, GeneratorEntry> generators = new();

    public int CandidateGeneratorPlacementCount => generators.Count;
    public int DeferredGeneratorHookCount => generators.Values.Sum(value => value.Placement.GeneratorLifecycle?.DeferredHooks.Count ?? 0);

    public IReadOnlyDictionary<uint, SceneGeneratorState> ReadGeneratorStates()
    {
        lock (gate)
        {
            RequireNoHealthTransaction();
            UpdateActors();
            return new ReadOnlyDictionary<uint, SceneGeneratorState>(generators.ToDictionary(
                pair => pair.Key, pair => pair.Value.Controller.State));
        }
    }

    // Server business controls only. These do not clear existing incarnations
    // and are not mapped to any current client request or scene script yet.
    public bool TrySuspendGenerator(uint placementId)
    {
        lock (gate)
        {
            RequireNoHealthTransaction();
            UpdateActors();
            if (!generators.TryGetValue(placementId, out var entry) || MapGeneratorReserved(placementId)) return false;
            entry.Controller.Suspend();
            version++;
            return true;
        }
    }

    public bool TryResumeGenerator(uint placementId)
    {
        lock (gate)
        {
            RequireNoHealthTransaction();
            UpdateActors();
            if (!generators.TryGetValue(placementId, out var entry) || MapGeneratorReserved(placementId)) return false;
            var before = entry.Controller.State;
            entry.Controller.Resume(elapsed);
            var after = entry.Controller.State;
            if (after.Enabled != before.Enabled || after.NextDueAt != before.NextDueAt
                || after.NoPointCount != before.NoPointCount) version++;
            return true;
        }
    }

    private void InitializeGenerator(LocalScenePlacement placement)
    {
        if (placement.DeathCleanupProfile is null)
            throw new InvalidDataException("A local generator requires a qualified death notification consumer.");
        var entry = new GeneratorEntry(placement, new(placement.GeneratorProfile!, elapsed));
        generators.Add(placement.PlacementId, entry);
        AdvanceGenerator(entry);
    }

    private void AdvanceGenerators()
    {
        foreach (var entry in generators.Values)
            if (!MapGeneratorReserved(entry.Placement.PlacementId))
            AdvanceGenerator(entry);
    }

    private void AdvanceGenerator(GeneratorEntry generator) =>
        generator.Controller.Advance(elapsed, request =>
        {
            // Local source-center policy, including points with a retained range.
            // Scripts/calendar remain qualified separately. Scatter and terrain
            // validation are pending; no random point or collision is invented.
            var placement = generator.Placement with { Position = request.Slot.Position };
            var hp = placement.InitialMaxHp is > 0 ? placement.InitialMaxHp.Value : 1u;
            var level = SceneBiologyDefinition.SupportsTemplateLevel(placement.BiologyId)
                && placement.InitialLevel is > 0 ? (ushort)placement.InitialLevel.Value : (ushort)1;
            var ai = placement.AiProfile is { } profile
                ? new SceneOrdinaryAiController(placement, profile, policy) : null;
            var patrol = ai is null && placement.PatrolEnabled ? new ScenePatrolController(placement, policy) : null;
            var born = AddBiology(placement, level, hp, ai, patrol, request.Ticket);
            QueueScriptBirthEffects(born);
            ProduceGeneratorEvent(born, 11);
            return true;
        });

    private Entry AddBiology(LocalScenePlacement placement, ushort level, uint hp,
        SceneOrdinaryAiController? ai, ScenePatrolController? patrol, SceneGeneratorTicket? ticket = null)
    {
        // Negative native biology IDs never recycle. A fresh registry entry also
        // owns fresh AI/threat, health, pending attacks and a new incarnation.
        var id = checked((uint)nextBiologyActorId);
        var entry = new Entry(new(id, SceneActorKind.Biology, placement.PlacementId,
            placement.BiologyId, placement.Position, level, hp, hp,
            placement.IsOffensiveTarget, ai?.Motion ?? patrol?.Motion, ai?.State), placement)
        {
            Patrol = patrol,
            Ai = ai,
            BornAt = elapsed,
            GeneratorTicket = ticket,
            NextAutomaticAttackAt = elapsed
        };
        actors.Add(id, entry);
        if (ai is { Profile.CandidateFlags.NoMeleeAttack: true }
            && placement.MonsterSkills is { Actions.Count: > 0 } skills)
            ai.SkillPursuitRange = skills.Actions.Values.Min(a => a.Definition.MaximumRange);
        nextBiologyActorId++;
        version++;
        return entry;
    }

    private void CompleteGeneratorDeath(Entry entry)
    {
        if (entry.GeneratorTicket is not { } ticket) return;
        if (!generators.TryGetValue(entry.Actor.PlacementId, out var generator)
            || !generator.Controller.Complete(ticket, SceneGeneratorCompletionReason.Death, elapsed))
            throw new InvalidOperationException("A generator death must own its outstanding birth ticket.");
        ScenePlayerLease? killer = null;
        if (biologyDeaths.TryGetValue(entry.Actor.ActorId, out var death)) killer = death.KillerLease;
        ProduceGeneratorEvent(entry, 10, killer);
        generatorCombatStarted.Remove(entry.Incarnation);
        generatorFirstCombatProduced.Remove(entry.Incarnation);
        RunGeneratorDeathHooks(generator.Placement.GeneratorLifecycle);
        version++;
    }

    private void RunGeneratorDeathHooks(SceneGeneratorLifecycle? lifecycle)
    {
        if (lifecycle?.DeathProgram is { } program) ExecuteGeneratorEvent(program);
    }

    private void ApplyGeneratorControl(SceneGeneratorControl control)
    {
        var target = generators[control.PlacementId];
        if (control.Resume) target.Controller.Resume(elapsed); else target.Controller.Suspend();
        if (control.Resume) explicitlyInactiveScriptActors.Remove(control.PlacementId);
        else explicitlyInactiveScriptActors[control.PlacementId] = control;
        version++;
        if (!control.Clear)
        {
            if (!control.Resume)
            {
                var shortDeadline = elapsed + TimeSpan.FromSeconds(2);
                foreach (var actor in actors.Values.Where(e => e.Actor.Kind == SceneActorKind.Biology
                    && e.Actor.PlacementId == control.PlacementId && e.PendingCleanup is { } pending && pending.Deadline > shortDeadline))
                    actor.PendingCleanup!.Deadline = shortDeadline;
            }
            return;
        }
        foreach (var actor in actors.Values.Where(e => e.Actor.Kind == SceneActorKind.Biology
            && e.Actor.PlacementId == control.PlacementId).ToArray())
        {
            actor.PendingAttack = null; actor.Threats.Clear();
            if (actor.PendingCleanup is { } pending)
            {
                actor.PendingCleanup = null;
                if (!pending.NotificationReady) CompleteGeneratorDeath(actor);
                RemoveBiologyActor(actor);
                retiredBiology.Add(actor.Actor.ActorId, actor.Actor);
                if (biologyDeaths.TryGetValue(actor.Actor.ActorId, out var deathRecord))
                    biologyDeaths[actor.Actor.ActorId] = deathRecord with
                    {
                        NotificationReadyAt = deathRecord.NotificationReadyAt ?? elapsed,
                        Phase = SceneBiologyDeathPhase.Removed,
                        RemovedAt = elapsed
                    };
                removedBiologyOrder.Enqueue(actor.Actor.ActorId);
                continue;
            }
            if (actor.GeneratorTicket is { } ticket)
                target.Controller.Complete(ticket, SceneGeneratorCompletionReason.Death, elapsed);
            generatorCombatStarted.Remove(actor.Incarnation);
            generatorFirstCombatProduced.Remove(actor.Incarnation);
            RemoveBiologyActor(actor);
        }
    }

    private void AdvanceGeneratorLifetimes()
    {
        foreach (var entry in actors.Values.Where(e => e.Actor.Kind == SceneActorKind.Biology && e.Actor.IsAlive
            && e.SummonExpiresAt is { } deadline && elapsed >= deadline && !ActorClockReserved(e)).ToArray())
        {
            entry.RewardOwnerCharacterId = null;
            CommitHealth(entry, 0, entry.Actor.MaxHp, null);
            // Expiry is cleanup, never a synthetic player kill/reward event.
            biologyDeaths[entry.Actor.ActorId] = biologyDeaths[entry.Actor.ActorId] with
                { RewardOwnerCharacterId = null, IsToolRemoval = true };
        }
        foreach (var entry in actors.Values.Where(e => e.Actor.Kind == SceneActorKind.Biology && e.Actor.IsAlive
            && e.Placement?.GeneratorLifecycle?.LifetimeSeconds > 0 && !ActorClockReserved(e)).ToArray())
        {
            // Local monotonic >= deadline candidate, rather than V15 whole-second strict <.
            if (ActorAge(entry) < TimeSpan.FromSeconds(entry.Placement!.GeneratorLifecycle!.LifetimeSeconds)) continue;
            entry.RewardOwnerCharacterId = null;
            CommitHealth(entry, 0, entry.Actor.MaxHp, null);
        }
    }
}
