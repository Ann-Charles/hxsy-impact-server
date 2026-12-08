namespace Impact.Server.Domain;

public sealed partial class SharedSceneInstance
{
    private SceneMapData? scriptSource;
    internal bool? EvaluateEffectActorCondition(CombatEffectEntity entity, CandidateEffectActorCondition condition,
        uint? committedHp = null, ushort? effectLevel = null)
    {
        if (!TryControlOwner(entity, out var entry)) return null;
        if (!entry!.Actor.IsAlive || !condition.MatchesHealth(committedHp ?? entry.Actor.CurrentHp, entry.Actor.MaxHp)) return false;
        if (condition.RequiresCharmableBiology)
        {
            if (CharmableBiology(entry) is not { } charmable) return null;
            if (!charmable) return false;
        }
        if (condition.MaximumLevel > 0)
        {
            if (condition.BoundToEffectLevel && effectLevel is null or 0) return null;
            var maximum = condition.BoundToEffectLevel ? Math.Min(condition.MaximumLevel, effectLevel!.Value) : condition.MaximumLevel;
            if (entry.Actor.Level > maximum) return false;
        }
        if (condition.FirstTemplate != 0 && (entry!.Actor.Kind != SceneActorKind.Biology
            || entry.Actor.BiologyId < condition.FirstTemplate || entry.Actor.BiologyId > condition.LastTemplate)) return false;
        if (condition.TypeSelector == 0) return true;
        // V15 MonsterTypeCheck B1A2D0: type4 is a character; the other
        // selectors consume the sourced biology category (not interaction type).
        if (condition.TypeSelector == 4) return entry!.Actor.Kind == SceneActorKind.Player;
        if (entry!.Actor.Kind != SceneActorKind.Biology) return false;
        var category = entry.Placement?.CombatClassification?.TemplateCategory;
        if (category is null) return null;
        return condition.TypeSelector switch { 1 => category is 2 or 15, 2 => category is 3 or 10,
            3 => category is 4 or 11, 5 => category == 9, _ => null };
    }
    private readonly Queue<CombatEffectEntity> scriptBirthEffects = new();
    private readonly HashSet<Guid> scriptBirthSources = [];
    public void ConfigureSceneScripts(SceneMapData source)
    {
        lock (gate)
        {
            if (scriptSource is not null || source.SceneKey != Key.MapId)
                throw new InvalidDataException("Scene script source identity changed.");
            scriptSource = source;
            foreach (var entry in actors.Values.Where(entry => entry.Actor.Kind == SceneActorKind.Biology)) QueueScriptBirthEffects(entry);
        }
    }

    private void QueueScriptBirthEffects(Entry entry)
    {
        if ((entry.Placement?.GeneratorLifecycle?.BirthEffects.Count > 0 || entry.Placement?.MonsterSkills?.CandidateBirthEffects.Count > 0)
            && scriptBirthSources.Add(entry.Incarnation))
            scriptBirthEffects.Enqueue(Entity(entry));
    }

    private void AdvanceScriptBirthEffects()
    {
        var count = scriptBirthEffects.Count;
        for (var index = 0; index < count; index++)
        {
            var entity = scriptBirthEffects.Dequeue();
            if (!TryControlOwner(entity, out var owner) || !owner!.Actor.IsAlive)
            { scriptBirthSources.Remove(entity.Incarnation); continue; }
            if (ActorClockReserved(owner)) { scriptBirthEffects.Enqueue(entity); continue; }
            try
            {
                // One atomic batch for the exact new incarnation. If a later
                // template source is busy, accepted Once prefixes cannot replay.
                var ids = (owner.Placement?.GeneratorLifecycle?.BirthEffects ?? [])
                    .Concat(owner.Placement?.MonsterSkills?.CandidateBirthEffects ?? []).Distinct().ToArray();
                var applications = ids.Select(id => new CandidateCombatEffectApplication(id, entity, entity, owner.Actor.Level, 1, -2)).ToArray();
                if (owner.FixedEmitter is { } fixedEmitter)
                {
                    if (elapsed >= fixedEmitter.Until || !FixedEmitterSourceAlive(fixedEmitter)) { RetireFixedEmitter(owner); continue; }
                    applications = applications.Select(application => application with { BirthClockOrigin = owner.BornAt }).ToArray();
                }
                var proposal = PrepareScriptBuffCore(new SceneAudienceAction(15, owner.Actor.PlacementId,
                    new ScenePlayerBuff(ids[0], owner.Actor.Level, -2)), [owner], applications: applications);
                if (proposal is not null && !TryCommitCombatEffectStateCore(proposal, null, null, false, advanceActors: false))
                    throw new IOException("Script birth effect awaits its original owner.");
                scriptBirthSources.Remove(entity.Incarnation);
            }
            catch (IOException) { scriptBirthEffects.Enqueue(entity); }
            catch (Exception error) when (error is InvalidDataException or ArgumentException or OverflowException)
            {
                scriptBirthSources.Remove(entity.Incarnation);
                combatEffectFaults.Enqueue(new(++combatEffectFaultSequence, elapsed,
                    $"generator-birth-effect: placement={owner.Placement?.PlacementId},incarnation={entity.Incarnation:N}: {error.Message}")
                    { Owners = [entity] });
                while (combatEffectFaults.Count > CombatJournalLimit) combatEffectFaults.Dequeue();
            }
        }
    }

    private IEnumerable<Entry> ScriptRecipients(SceneAudienceAction action) => actors.Values
        .Where(entry => entry.Actor.IsAlive && !MapActorRetiring(entry)
            && (entry.Token is not { } token || !mapInitializingPlayers.Contains(new(entry.Actor.ActorId, token)))
            && (action.Selector == 31 ? entry.Actor.Kind == SceneActorKind.Player
                : action.Selector == 15 && entry.Actor.Kind == SceneActorKind.Biology && entry.Actor.PlacementId == action.PlacementId))
        .OrderBy(entry => entry.Actor.ActorId);

    private CandidateEffectBatchProposal? PrepareScriptBuff(SceneAudienceAction action)
    {
        var entries = ScriptRecipients(action).ToArray();
        if (entries.Any(entry => ActorReserved(entry))) throw new IOException("Scene script recipients are reserved.");
        return PrepareScriptBuffCore(action, entries);
    }

    private CandidateEffectBatchProposal? PrepareScriptBuffCore(SceneAudienceAction action, IReadOnlyList<Entry> recipients,
        SceneMapActionReservation? reservation = null, IReadOnlyList<CandidateCombatEffectApplication>? applications = null)
    {
        if (recipients.Count == 0) return null;
        var source = scriptSource?.ScriptEffects ?? throw new InvalidDataException("Canonical scene effect source unavailable.");
        if (!TrySelectCombatEffectRuntime(source.Key, random => CreateOrdinarySpellEffectRuntime(source.Programs, random), out var runtime, advanceActors: false))
            throw new InvalidDataException("Common scene script effect runtime unavailable.");
        foreach (var recipient in recipients)
        {
            var entity = Entity(recipient);
            if (!TryEnsureCombatEffectOwners(runtime!, [entity], advanceActors: false))
                throw new IOException("Scene script effect participant baseline unavailable.");
            runtime!.UpdatePassiveMarkers(entity, recipient.Actor.Attributes);
            if (!spellBuffSourceKeys.ContainsKey(entity)) spellBuffSourceKeys.Add(entity, checked(++nextSpellBuffSourceKey));
            if (recipient.Token is { } token && action.Action is ScenePlayerBuff buff)
                PrepareScriptEffectEvents(new(recipient.Actor.ActorId, token), source.Programs(buff.EffectId).Program!, reservation);
        }
        ordinarySpellMetadataRuntimes.Add(runtime!);
        if (applications is null && action.Action is ScenePlayerBuff value)
        {
            var persistAudiencePlayer = action.Selector == 31 && reservation is not null && value.DurationTenths != -1
                && source.Programs(value.EffectId).Program is { } buffProgram
                && buffProgram.LimitedSkillGrants.Count == 0 && buffProgram.Rides.Count == 0
                && !(buffProgram.Definition.Kind == 0 && CandidateFiniteOwnerModifierCapabilities.IsQualified(buffProgram.Definition, source.Programs));
            applications = recipients.Select(recipient => new CandidateCombatEffectApplication(value.EffectId, Entity(recipient), Entity(recipient),
                value.Level, value.Stack, value.DurationTenths)
                {
                    RestoreWithoutOnce = value.RestoreWithoutOnce,
                    PersistSelfEffect = persistAudiencePlayer && recipient.Actor.Kind == SceneActorKind.Player
                }).ToArray();
        }
        applications ??= [];
        var proposal = action.Action switch
        {
            ScenePlayerBuff => runtime!.PrepareBatch(applications, elapsed),
            ScenePlayerBuffRemoval removal => runtime!.PrepareRemovals(recipients.Select(entry => (Entity(entry), new[] { removal.EffectId })), elapsed),
            _ => throw new InvalidDataException("Unqualified scene script Buff action.")
        };
        if (!proposal.Result.Accepted) throw new InvalidDataException(proposal.Result.Reason ?? "Scene script effect batch refused.");
        return proposal;
    }

    private void PrepareScriptEffectEvents(ScenePlayerLease owner, CandidateCombatEffectProgram effect,
        SceneMapActionReservation? reservation, bool ignoreOtherMapEvents = false)
    {
        var source = scriptSource?.ScriptEffects ?? throw new InvalidDataException("Canonical scene effect source unavailable.");
        // Qualify the entire potential lifecycle before publishing any owner
        // registration. Health-floor and End/periodic children retain the same
        // real owner; this does not fire them or select a substitute player.
        var targets = CandidateSceneEffectEventClosure.Collect(effect, source.Programs)
            .Where(command => !ignoreOtherMapEvents || scriptSource is null || command.MapId == scriptSource.MapClientId)
            .Select(command =>
            {
                if (scriptSource is null || command.MapId != scriptSource.MapClientId
                    || scriptSource.GeneratorEvents?.Invoke(command.EventId) is not { } graph)
                    throw new InvalidDataException($"Scene effect event target unavailable: effect={effect.Definition.EffectId},map={command.MapId},event={command.EventId}.");
                return graph;
            }).ToArray();
        foreach (var graph in targets)
        {
            if (!(reservation is null ? PreparePlayerSceneEvents(owner, graph.InitialStates, graph.Events.Values, graph.MapId)
                : PrepareScopedMapRecipientSceneEvents(reservation, owner, graph.InitialStates, graph.Events.Values, graph.MapId, publishOnCompletion: true)))
                throw new InvalidDataException($"Scene effect event owner unavailable: effect={effect.Definition.EffectId},map={graph.MapId},event={graph.RootEventId}.");
        }
    }

    public void PrepareMapScriptEffectEvents(SceneMapActionReservation reservation, uint effectId, bool ignoreOtherMapEvents = false)
    {
        lock (gate)
        {
            var program = scriptSource?.ScriptEffects?.Programs(effectId).Program
                ?? throw new InvalidDataException("Scene self effect source unavailable.");
            PrepareScriptEffectEvents(reservation.Source, program, reservation, ignoreOtherMapEvents);
        }
    }

    public SceneMapPreparedEffects? PrepareMapScriptBuff(SceneMapActionReservation reservation, SceneAudienceAction action)
        => reservation.Inspect(() =>
        {
            lock (gate)
            {
                var entries = ScriptRecipients(action).ToArray();
                if (entries.Any(entry => !reservation.Participants.Contains(Entity(entry))))
                    throw new InvalidDataException("Scene script Buff changed its reserved recipients.");
                var proposal = PrepareScriptBuffCore(action, entries, reservation);
                if (proposal is null) return null;
                RetainMapCombatEffectProduction(reservation, proposal);
                return PrepareMapEffectBatch(reservation, proposal, sceneEventsPersisted: false);
            }
        });

    // Script kills are authoritative scripted terminal changes, not an attack
    // roll/range/formula. Retain natural reward/death-source capacity first and
    // install through the same fixed Map health cut as other business damage.
    public SceneMapGmDamage PrepareMapScriptKill(SceneMapActionReservation reservation, SceneScriptKill action)
        => reservation.Inspect(() =>
        {
            lock (gate)
            {
                var victims = actors.Values.Where(entry => entry.Actor.IsAlive && entry.Actor.Kind == SceneActorKind.Biology
                    && entry.Actor.BiologyId == action.BiologyId).ToArray();
                if (victims.Any(entry => !reservation.Participants.Contains(Entity(entry))))
                    throw new InvalidDataException("Script kill lost its exact target reservation.");
                if (!TryReserveRewardDeaths(victims.Select(entry => (entry.Actor.ActorId, 0u, (uint?)reservation.Source.ActorId)), out var held))
                    throw new IOException("Script kill natural reward/source capacity unavailable.");
                if (held is not null) reservation.RetainUntilRelease(held.Dispose);
                return new SceneMapGmDamage(this, reservation.OperationId, () =>
                {
                    foreach (var victim in victims) CommitHealth(victim, 0, victim.Actor.MaxHp, reservation.Source.ActorId);
                });
            }
        });

    private void PublishScriptPresentation(SceneAudienceAction audience, IReadOnlyList<CombatEffectEntity> recipients)
    {
        if (recipients.Any(entity => !TryControlOwner(entity, out _)))
            throw new InvalidDataException("Scene presentation lost an exact captured actor incarnation.");
        foreach (var entity in recipients)
        {
            var recipient = actors[entity.ActorId];
            worldEffectEvents.Enqueue(new(++worldEffectSequence, elapsed, entity, entity, recipient.Actor.Position, 0, 0, null)
                { ScriptPresentation = audience.Action });
            while (worldEffectEvents.Count > CombatJournalLimit) worldEffectEvents.Dequeue();
        }
        version++;
    }

    private bool ApplyScriptWorldAction(SceneEventAction action)
    {
        switch (action)
        {
            case SceneAudienceAction { Action: ScenePlayerBuff or ScenePlayerBuffRemoval } audience:
                var proposal = PrepareScriptBuff(audience);
                return proposal is null || TryCommitCombatEffectStateCore(proposal, null, null, false, advanceActors: false);
            case SceneAudienceAction audience:
                PublishScriptPresentation(audience, ScriptRecipients(audience).Select(Entity).ToArray());
                return true;
            case SceneScriptThreat threat:
                if (threat.TargetSelector != 15) throw new InvalidDataException("Node threat action requires an exact player context.");
                var targets = actors.Values.Where(entry => entry.Actor.IsAlive && entry.Actor.Kind == SceneActorKind.Biology
                    && entry.Actor.PlacementId == threat.TargetPlacementId).ToArray();
                foreach (var source in actors.Values.Where(entry => entry.Actor.IsAlive && entry.Actor.Kind == SceneActorKind.Biology
                    && entry.Actor.PlacementId == threat.PlacementId))
                    foreach (var target in targets.Where(target => target != source))
                        AddCombatThreat(source, new(target.Actor.ActorId, target.Incarnation), 1);
                return true;
            case SceneScriptKill kill:
                var victims = actors.Values.Where(entry => entry.Actor.IsAlive && entry.Actor.Kind == SceneActorKind.Biology
                    && entry.Actor.BiologyId == kill.BiologyId).ToArray();
                if (victims.Any(ActorReserved)) throw new IOException("Script kill targets are reserved.");
                if (!TryReserveRewardDeaths(victims.Select(entry => (entry.Actor.ActorId, 0u, (uint?)null)), out var held)) return false;
                using (held)
                    foreach (var victim in victims) CommitHealth(victim, 0, victim.Actor.MaxHp, null);
                return true;
            default: return false;
        }
    }

    private bool ApplyPlayerScriptThreat(SceneScriptThreat action, ScenePlayerLease lease)
    {
        ValidatePlayerScriptThreat(action, lease);
        var sources = actors.Values.Where(entry => entry.Actor.Kind == SceneActorKind.Biology && entry.Actor.IsAlive
            && entry.Actor.PlacementId == action.PlacementId).ToArray();
        foreach (var source in sources) AddCombatThreat(source, new(lease.ActorId, lease.Token), 1);
        return true;
    }

    private void ValidatePlayerScriptThreat(SceneScriptThreat action, ScenePlayerLease lease)
    {
        if (action.TargetSelector != 13 || !TryPlayer(lease, out var player) || !player.Actor.IsAlive)
            throw new InvalidDataException("Scripted threat lost its exact player source.");
        var sources = actors.Values.Where(entry => entry.Actor.Kind == SceneActorKind.Biology && entry.Actor.IsAlive
            && entry.Actor.PlacementId == action.PlacementId).ToArray();
        if (sources.Length == 0)
        {
            if (generators.TryGetValue(action.PlacementId, out var generator)
                && generator.Controller.State is { Enabled: true, NextDueAt: { } dueAt }
                && dueAt - elapsed <= TimeSpan.FromSeconds(5))
                throw new IOException($"Scripted player threat awaits actual birth: placement={action.PlacementId}.");
            // Monster already defeated or despawned before delayed Event_HateTarget ran; treat as no-op.
            return;
        }
        if (sources.Any(source => source.Ai is null)) throw new InvalidDataException("Scripted player threat has no qualified AI owner.");
    }
}
