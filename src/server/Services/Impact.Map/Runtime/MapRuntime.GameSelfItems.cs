using System.Runtime.CompilerServices;
using Impact.Server.Domain;
using Impact.Server.Domain.Quests;
using Impact.Server.Hosting;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

namespace Impact.Map.Runtime;

public sealed partial class MapRuntime
{
    private sealed class PreparedSelfItem(MapGameSelfItemFact facts, SceneMapPreparedEffects cut,
        IReadOnlyList<QuestSceneEventGraph> graphs)
    {
        internal MapGameSelfItemFact Facts { get; } = facts;
        internal SceneMapPreparedEffects Cut { get; } = cut;
        internal IReadOnlyList<QuestSceneEventGraph> Graphs { get; } = graphs;
        internal string? InstallationHash;
        internal byte[][] Frames = [];
        internal bool Installed;
    }
    private readonly ConditionalWeakTable<SceneMapActionReservation, PreparedSelfItem> preparedSelfItems = new();
    private sealed class ItemCastInterruption
    {
        internal readonly object Gate = new();
        internal Guid StartOperation;
        internal bool Invalid;
    }
    private readonly ConditionalWeakTable<ActorEntry, ItemCastInterruption> itemCastInterruptions = new();

    private async Task<bool> DismountForQuestItemUseAsync(ActorEntry actor, byte[] plaintext)
    {
        if (plaintext.Length < 2 || new PacketReader(plaintext).U16() != ItemUseRequests.NormalMessage) return true;
        var request = ItemUseRequests.ParseNormal(new PacketReader(plaintext.AsSpan(2).ToArray()));
        if (gameplay!.ItemUse.LookupTargetTool(request.TemplateId).Definition is null
            && gameplay.ItemUse.LookupSelfEventItem(request.TemplateId).Definition is null) return true;
        var world = actor.Scene.Definition.World;
        if (!world.TryReadPlayerState(actor.Lease, out var player, out _) || player.Mount is null) return true;
        if (!world.TrySetPlayerMount(actor.Lease, null, 0, out var reason))
        {
            log($"Map quest item dismount refused: character={actor.Seed.Owner.Key.CharacterId}; item={request.TemplateId}; reason={reason}");
            await actor.Output!.SendAsync(RequestFailurePackets.Failure(ItemUseRequests.NormalMessage), CancellationToken.None).ConfigureAwait(false);
            return false;
        }
        await actor.View!.RefreshAsync(actor.Output!, CancellationToken.None).ConfigureAwait(false);
        return true;
    }

    private void WarmBusinessSelfItemResources(ActorEntry actor, byte[] plaintext)
    {
        _ = actor;
        if (plaintext.Length < 2 || new PacketReader(plaintext).U16() != ItemUseRequests.NormalMessage) return;
        var request = ItemUseRequests.ParseNormal(new PacketReader(plaintext.AsSpan(2).ToArray()));
        var definition = gameplay!.ItemUse.LookupSelfEventItem(request.TemplateId).Definition;
        if (definition is null) return;
        foreach (var root in definition.Events)
        {
            var lookup = MissionScripts.GetForMap(root.MapId, root.EventId);
            WarmSceneEventTransports(lookup.Graph ?? throw new InvalidDataException(lookup.Diagnostic));
        }
        var visited = new HashSet<uint>();
        void Warm(uint id)
        {
            if (!visited.Add(id)) return;
            if (visited.Count > 256) throw new InvalidDataException("Self item effect closure exceeds its bound.");
            var program = gameplay.TargetSkills.Effects.Programs.Get(id).Program
                ?? throw new InvalidDataException($"Self item effect program is unavailable: {id}.");
            foreach (var child in program.Once.OfType<CandidateEffectChildCommand>())
                foreach (var childId in child.ChildIds) Warm(childId);
        }
        foreach (var effect in definition.EffectIds) Warm(effect);
    }

    // Existing actual Map HP observations latch an interruption. Healing or
    // revival before the next maintenance turn cannot restore cast validity.
    private void ObserveItemCastState(ActorEntry actor, SharedSceneActor current)
    {
        var cast = Volatile.Read(ref actor.ItemCast);
        if (cast is null || current.ActorId != actor.Lease.ActorId) return;
        var state = itemCastInterruptions.GetValue(actor, _ => new());
        lock (state.Gate)
        {
            if (state.StartOperation != cast.StartOperationId)
            { state.StartOperation = cast.StartOperationId; state.Invalid = false; }
            state.Invalid |= !current.IsAlive || current.Position != cast.Origin || current.CurrentHp < cast.InitialHp
                || current.PlayerReviveSequence != cast.StartedReviveSequence
                || current.MovementStopSequence != cast.StartedMovementStopSequence;
        }
    }

    private bool ItemCastWasInterrupted(ActorEntry actor, MapGameItemCast cast)
    {
        if (!itemCastInterruptions.TryGetValue(actor, out var state)) return false;
        lock (state.Gate) return state.StartOperation == cast.StartOperationId && state.Invalid;
    }

    private static byte[][] ItemCastCancellationFrames(ActorEntry actor, MapGameItemCast cast)
        => cast.SpellPhase && cast.Spell is { } spell
            ? [SkillCastPackets.ClearPreparation(actor.Lease.ActorId, spell.SkillId)]
            : cast.CastTenths != 0 ? [ItemCastPackets.End(actor.Lease.ActorId, cast.TemplateId)] : [];

    private async Task<bool> CancelInvalidItemCastAsync(ActorEntry actor)
    {
        byte[][] frames = [];
        IGameConnection? output = null;
        Impact.Service.Contracts.CommonCompletionProof? completion = null;
        long inputPrefix = 0;
        await actor.BusinessTurn.WaitAsync().ConfigureAwait(false);
        try
        {
            var cast = actor.ItemCast;
            if (cast is null || !actor.Active || actor.Retiring) return false;
            await actor.Commands.WaitAsync().ConfigureAwait(false);
            try
            {
                if (actor.ItemCast != cast || !actor.Active || actor.Retiring) return false;
                var world = actor.Scene.Definition.World;
                var alive = world.TryReadPlayerState(actor.Lease, out var player, out _) && player.IsAlive;
                if (player is not null) ObserveItemCastState(actor, player);
                var allowed = world.TryReadCombatControls(new(actor.Lease.ActorId, actor.Lease.Token), out var controls)
                    && controls!.IsComplete && controls.Counts.GetValueOrDefault(CandidateEffectControl.NoItem) == 0;
                var targetValid = cast.ToolTarget is not { } target
                    || gameplay!.ItemUse.LookupTargetTool(cast.TemplateId).Definition is { } definition
                        && world.CaptureMapTargetTool(actor.Lease, target.ActorId, definition) is { } authority
                        && authority.Incarnation == target.Incarnation;
                if (alive && allowed && targetValid && !ItemCastWasInterrupted(actor, cast)) return false;
                actor.ItemCast = null;
                frames = ItemCastCancellationFrames(actor, cast); output = actor.Output; completion = actor.Completion;
                inputPrefix = (output as IMapPublicationContext)?.CurrentInputPrefix ?? 0;
            }
            finally { actor.Commands.Release(); }
        }
        finally { actor.BusinessTurn.Release(); }
        // Install cancellation before transport. The original source remains
        // unconsumed even if the connection disappears during its UI clear.
        if (frames.Length != 0 && output is { IsClosed: false } && completion is not null)
        {
            using var scope = (output as IMapPublicationContext)?.BindPublication(inputPrefix, completion);
            await output.SendBatchAsync(frames, CancellationToken.None).ConfigureAwait(false);
        }
        return true;
    }

    private MapGameBusinessFacts CaptureSelfItemFacts(ActorEntry actor, MapGameBusinessFacts facts,
        byte[] plaintext, SceneMapActionReservation reservation)
    {
        if (NewbieBenefitPackets.IsClaim(plaintext))
            return CaptureBenefitRewardFacts(actor, facts, plaintext, reservation);
        if (plaintext.Length < 2 || new PacketReader(plaintext).U16() != ItemUseRequests.NormalMessage) return facts;
        var request = ItemUseRequests.ParseNormal(new PacketReader(plaintext.AsSpan(2).ToArray()));
        var definition = gameplay!.ItemUse.LookupSelfEventItem(request.TemplateId).Definition;
        if (definition is null) return facts;
        var world = actor.Scene.Definition.World;
        var self = new CombatEffectEntity(actor.Lease.ActorId, actor.Lease.Token);
        var player = reservation.BeforeSource with { Attributes = null, CombatCache = null, OffensiveCache = null,
            CombatCacheRevision = 0, OffensiveCacheRevision = 0, PatrolMotion = null, AiState = null };
        // The original native slot and template are retained in Plaintext.
        // Only Game can resolve that slot to the actual owned bag instance.
        // Map contributes the scene/effect cut without mirroring normal bags.
        var sourceInstanceId = facts.CompletedItemCast?.SourceInstanceId ?? 0;
        var preview = facts.CompletedItemCast is null && (definition.CastTenths != 0 || definition.Spell is not null);
        MapGameSelfItemFact Failed(string reason) => new(reservation.OperationId, request.TemplateId, sourceInstanceId,
            player, 0, preview, [], [], [], facts.Enchants, [], reason);
        try
        {
            if (!facts.ItemsAllowed
                || request.Parameter.Length != 0 || request.Field56 != 0 || request.Field58 != 0 || request.Field60 != 0
                || request.TargetActorId != 0 && (definition.RequiresSceneEvents || request.TargetActorId != actor.Lease.ActorId))
                return facts with { SelfItem = Failed("self-item-original-live-source-unavailable") };
            var graphs = new List<QuestSceneEventGraph>();
            foreach (var root in definition.Events)
            {
                var lookup = MissionScripts.GetForMap(root.MapId, root.EventId);
                var graph = lookup.Graph ?? throw new InvalidDataException(lookup.Diagnostic);
                if (graph.MapId != actor.Seed.MapClientId || graph.SceneKey != world.Key.MapId
                    || !world.PrepareScopedMapPlayerSceneEvents(reservation, graph.InitialEventStates, graph.Events.Values,
                        graph.MapId, publishOnCompletion: !preview))
                    throw new InvalidDataException("self-item-scene-event-origin-unavailable");
                if (!graphs.Any(existing => existing.MapId == graph.MapId && existing.RootEventId == graph.RootEventId))
                    graphs.Add(graph);
            }
            var conditions = graphs.SelectMany(graph => graph.Events.Values).SelectMany(program => program.Branches)
                .SelectMany(branch => branch.Conditions).Concat(graphs.Select(graph =>
                    (SceneEventCondition)new SceneEventStateCondition(graph.RootEventId, true)))
                .Select(MapSelfItemConditionKey.From).OfType<MapSelfItemConditionKey>().Distinct()
                .Select(key => new MapSelfItemConditionFact(key,
                    world.EvaluatePlayerSceneCondition(actor.Lease, Condition(key)))).ToArray();
            if (preview)
                return facts with { SelfItem = new(reservation.OperationId, request.TemplateId, sourceInstanceId,
                    player, world.ReadSceneElapsed().Ticks, true, [], [], [], facts.Enchants, conditions) };
            if (!PlayerSkillExecutionAdapter.TryPrepareRuntime(world, actor.Lease, gameplay.TargetSkills,
                out var runtime, out var sourceKeys))
                throw new InvalidDataException("self-item-shared-effect-runtime-unavailable");
            // Populate the canonical program cache before the scene's short
            // calculation turn. The effect graph keeps its real shared RNG.
            var visited = new HashSet<uint>();
            void Warm(uint id)
            {
                if (!visited.Add(id)) return;
                if (visited.Count > 256) throw new InvalidDataException("self-item-effect-closure-budget-exceeded");
                var program = gameplay.TargetSkills.Effects.Programs.Get(id).Program
                    ?? throw new InvalidDataException($"self-item-effect-program-unavailable:{id}");
                foreach (var child in program.Once.OfType<CandidateEffectChildCommand>())
                    foreach (var childId in child.ChildIds) Warm(childId);
            }
            foreach (var effect in definition.EffectIds) Warm(effect);
            var cut = world.PrepareMapSelfItemEffectBatch(reservation, runtime!, definition.EffectIds.Select(id =>
                new CandidateCombatEffectApplication(id, self, self, 1, 1, definition.EffectDurationTenths)
                    { PersistSelfEffect = true }).ToArray(), result => CurrentOrdinaryEffectBuffBindings.Resolve(result,
                        transition => sourceKeys!.GetValueOrDefault((transition.Change.After ?? transition.Change.Before).Caster),
                        "Current self item; retained Map common effect lifecycle and current presentation"));
            if (!cut.ProposedKnownStates.TryGetValue(self, out var after) || !after.IsComplete)
                throw new InvalidDataException("self-item-fixed-after-enchant-facts-unavailable");
            var applications = cut.Result.Outcomes.Select(value => new MapSelfItemApplication(value.Application.EffectId,
                value.Application.Caster, value.Application.Target, value.Application.Level, value.Application.StackDelta,
                value.Application.DurationTenths, value.Application.PersistSelfEffect, value.Accepted, value.Suppressed, value.Reason)).ToArray();
            var transitions = cut.Result.Transitions.Select(value => new MapSelfItemTransition(value.Owner, value.Change.Kind,
                Instance(value.Change.Before), value.Change.After is { } next ? Instance(next) : null)).ToArray();
            var events = cut.Result.WorldActions.Where(value => value.Command is CandidateEffectSceneEventCommand)
                .Select(value => new MapSelfItemEvent(value.Command.SourceSlot, value.Caster, value.Target,
                    ((CandidateEffectSceneEventCommand)value.Command).MapId, ((CandidateEffectSceneEventCommand)value.Command).EventId)).ToArray();
            var captured = new MapGameSelfItemFact(reservation.OperationId, request.TemplateId, sourceInstanceId,
                player, cut.CapturedElapsed.Ticks, false, applications, transitions, events, after, conditions);
            preparedSelfItems.Add(reservation, new(captured, cut, graphs));
            return facts with { SelfItem = captured };
        }
        catch (Exception error) when (error is InvalidDataException or ArgumentException or OverflowException or SceneMemoryCommitRejectedException)
        { return facts with { SelfItem = Failed(error.Message) }; }
    }

    private void ValidateSelfItem(ActorEntry actor, MapAssetView view)
    {
        if (view.SceneChange?.SelfItem is not { } installation) return;
        var action = RequireBusinessCapabilityAction(actor);
        if (!preparedSelfItems.TryGetValue(action.Reservation, out var prepared)
            || installation.CutId != action.Reservation.OperationId || installation.FixedTraceHash != ValueHash(prepared.Facts)
            || action.Business!.Facts.SelfItem is not { } source || ValueHash(source) != ValueHash(prepared.Facts))
            throw new InvalidDataException("self-item-result-has-no-original-retained-map-effect-cut");
        var hash = ValueHash(installation);
        if (prepared.InstallationHash is not null)
        {
            if (prepared.InstallationHash != hash) throw new InvalidDataException("self-item-installation-changed-on-replay");
            return;
        }
        actor.Scene.Definition.World.ValidateMapSelfItemEffects(prepared.Cut);
        foreach (var root in prepared.Facts.Events)
            if (!prepared.Graphs.Any(value => value.MapId == root.MapId && value.RootEventId == root.EventId)
                || view.SceneChange?.Capabilities?.SceneEvents.Any(value => value.Origin.MapId == root.MapId
                    && value.Origin.RootEventId == root.EventId && value.Origin.Kind == MapSceneEventOriginKind.Item) != true)
                throw new InvalidDataException("Self item emitted graph lacks its original deferred role outbox registration.");
        prepared.Frames = []; prepared.InstallationHash = hash;

    }

    private void InstallSelfItem(ActorEntry actor, MapAssetView view)
    {
        if (view.SceneChange?.SelfItem is null) return;
        var action = RequireBusinessCapabilityAction(actor);
        if (!preparedSelfItems.TryGetValue(action.Reservation, out var prepared) || prepared.InstallationHash is null || prepared.Installed)
            throw new InvalidDataException("self-item-map-installation-has-no-original-prepared-cut");
        actor.Scene.Definition.World.InstallMapSelfItemEffects(prepared.Cut);
        prepared.Installed = true;
    }

    private byte[][] SelfItemBusinessFrames(ActionEntry action) => preparedSelfItems.TryGetValue(action.Reservation, out var prepared)
        && prepared.Installed ? prepared.Frames : [];

    private async Task<bool> AdvanceSelfItemCastPhaseAsync(ActorEntry actor)
    {
        byte[][] frames = [];
        IGameConnection? output = null;
        Impact.Service.Contracts.CommonCompletionProof? completion = null;
        long inputPrefix = 0;
        await actor.BusinessTurn.WaitAsync().ConfigureAwait(false);
        try
        {
            var cast = actor.ItemCast;
            if (cast?.Spell is not { } spell || cast.SpellPhase
                || cast.CompleteUtcMs > DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()) return false;
            await actor.Commands.WaitAsync().ConfigureAwait(false);
            try
            {
                if (actor.ItemCast != cast || !actor.Active || actor.Retiring) return true;
                var world = actor.Scene.Definition.World;
                if (!world.TryReadPlayerState(actor.Lease, out var player, out _) || !player.IsAlive
                    || player.Position != cast.Origin || player.CurrentHp < cast.InitialHp
                    || ItemCastWasInterrupted(actor, cast)
                    || player.PlayerReviveSequence != cast.StartedReviveSequence
                    || player.MovementStopSequence != cast.StartedMovementStopSequence)
                    return false; // The normal completed source rejects without consumption.
                actor.ItemCast = cast with { SpellPhase = true,
                    CompleteUtcMs = checked(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + spell.PreparationTenths * 100L) };
                frames = cast.CastTenths == 0
                    ? [SkillCastPackets.Preparation(spell.SkillId, spell.PreparationTenths, actor.Lease.ActorId,
                        playPreparationAction: true)]
                    : [ItemCastPackets.End(actor.Lease.ActorId, cast.TemplateId),
                        SkillCastPackets.Preparation(spell.SkillId, spell.PreparationTenths, actor.Lease.ActorId,
                            playPreparationAction: true)];
                output = actor.Output; completion = actor.Completion;
                inputPrefix = (output as IMapPublicationContext)?.CurrentInputPrefix ?? 0;
            }
            finally { actor.Commands.Release(); }
        }
        finally { actor.BusinessTurn.Release(); }
        // The transient phase is installed before sending. A closed socket
        // cannot replay the item stage or repeat an accepted later consumption.
        if (output is { IsClosed: false } && completion is not null)
        {
            using var scope = (output as IMapPublicationContext)?.BindPublication(inputPrefix, completion);
            await output.SendBatchAsync(frames, CancellationToken.None).ConfigureAwait(false);
        }
        return true;
    }

    private static SceneEventCondition Condition(MapSelfItemConditionKey key) => key.Kind switch
    {
        MapSelfItemConditionKind.EventState => new SceneEventStateCondition(key.First, key.Second != 0),
        MapSelfItemConditionKind.GeneratorState => new SceneGeneratorStateCondition(key.First, key.Second != 0),
        MapSelfItemConditionKind.GeneratorCount => new SceneGeneratorCountCondition(key.First, key.Second, key.Third),
        _ => throw new InvalidDataException("self-item-scene-condition-kind-invalid")
    };
    private static MapSelfItemInstance Instance(CandidateCombatEffectInstance value) => new(value.InstanceId,
        value.Definition.EffectId, value.Definition.SourceSha256, value.Caster, value.Level, value.Stack,
        value.AppliedAt.Ticks, value.ExpiresAt?.Ticks);
}
