using Impact.Server.Domain;
using Impact.Server.Domain.Quests;
using Impact.Server.Persistence;
using Impact.Server.Protocol;

namespace Impact.Server.Hosting;

public sealed partial class ZoneSession
{
    private sealed record PendingSelfItem(ItemUseRequest Request, SelfEventItemDefinition? Definition,
        InventorySlot Source, long Instance, TimeSpan Due, ScenePoint Origin, uint Hp, bool SpellPhase = false)
    {
        public ItemBatchUseDefinition? Currency { get; init; }
        public ushort CastTenths => Definition?.CastTenths ?? Currency?.CastTenths
            ?? throw new InvalidDataException("Pending item cast has no qualified definition.");
    }
    private PendingSelfItem? pendingSelfItem;

    private async Task BeginSelfEventItemAsync(ItemUseRequest request, SelfEventItemDefinition definition,
        IGameConnection connection, CancellationToken ct)
    {
        if (pendingSelfItem is not null)
            throw new ItemUseOperationException(ItemUseError.RequirementNotMet, "item-cast-already-active");
        if (request.TargetActorId != 0 && (definition.RequiresSceneEvents || request.TargetActorId != sceneLease.ActorId)
            || definition.RequiresSceneEvents && questServices?.SceneEvents is null
            || !sharedScene.TrySnapshot(sceneLease, out var observation) || !SelfItemAllowed())
            throw new ItemUseOperationException(ItemUseError.InvalidTarget, "self-item-context-unavailable");
        foreach (var root in definition.Events)
            PrepareQuestSceneGraph(questServices!.SceneEvents!.GetForMap(root.MapId, root.EventId).Graph
                ?? throw new ItemUseOperationException(ItemUseError.UnsupportedDefinition));
        var prepared = PrepareSelfItemEffects(definition, observation.Scene.Elapsed);
        var slot = Map(request.Source);
        var validated = itemUse!.UseSelfEventItem(character.AccountId, character.Id, slot, request.TemplateId,
            ServerNow(), observation.Player, locationMapId, questServices?.SceneEvents,
            liveCondition: c => EvaluateSelfItemCondition(c, prepared.Proposal),
            emittedEvents: prepared.Proposal.Result.WorldActions.Select(a => a.Command).OfType<CandidateEffectSceneEventCommand>()
                .Select(c => new ItemSceneEventReference(c.MapId, c.EventId)).ToArray());
        sharedScene.CancelPlayerOrdinaryAttack(sceneLease);
        pendingSelfItem = new(request, definition, slot, validated.InstanceId,
            observation.Scene.Elapsed + TimeSpan.FromMilliseconds(definition.CastTenths * 100L),
            observation.Player.Position, observation.Player.CurrentHp);
        if (definition.CastTenths != 0)
            await connection.SendAsync(ItemCastPackets.Start(sceneLease.ActorId, request.TemplateId,
                definition.CastTenths, request.Source.Group, request.Source.Slot), ct);
        Log($"self item cast started: item={request.TemplateId},instance={validated.InstanceId},tenths={definition.CastTenths}");
        if (definition.CastTenths == 0) await AdvanceSelfEventItemAsync(connection, ct);
    }

    private bool SelfItemAllowed() => sharedScene.TryReadCombatControls(new(sceneLease.ActorId, sceneLease.Token), out var controls)
        && controls is { IsComplete: true } && controls.Counts.GetValueOrDefault(CandidateEffectControl.NoItem) == 0;

    // Item Once can install a child before its event is dispatched. Inspect
    // that same detached proposal, not the pre-use state, before consumption.
    private bool EvaluateSelfItemCondition(SceneEventCondition condition, CandidateEffectBatchProposal proposal)
        => condition is ScenePlayerBuffCondition buff
            ? proposal.ProposedKnownStates.TryGetValue(new(sceneLease.ActorId, sceneLease.Token), out var state) && buff.Evaluate(state)
            : sharedScene.EvaluatePlayerSceneCondition(sceneLease, condition);

    private (CandidateEffectBatchProposal Proposal, IReadOnlyList<CurrentEffectBuffBinding> Bindings) PrepareSelfItemEffects(
        SelfEventItemDefinition definition, TimeSpan now)
    {
        if (targetSkills is null || !PlayerSkillExecutionAdapter.TryPrepareRuntime(sharedScene, sceneLease, targetSkills,
            out var runtime, out var sources)) throw new ItemUseOperationException(ItemUseError.UnsupportedDefinition, "item-effect-runtime-unavailable");
        var self = new CombatEffectEntity(sceneLease.ActorId, sceneLease.Token);
        questSceneEffects = runtime; questSceneSourceKeys = sources;
        var proposal = runtime!.PrepareBatch(definition.EffectIds.Select(id =>
            new CandidateCombatEffectApplication(id, self, self, 1, 1, definition.EffectDurationTenths) { PersistSelfEffect = true }), now);
        if (!proposal.CanCommit || proposal.Result.Outcomes.Any(o => !o.Accepted || o.Suppressed))
            throw new ItemUseOperationException(ItemUseError.RequirementNotMet, proposal.Result.Reason
                ?? string.Join(';', proposal.Result.Outcomes.Select(o => o.Reason)));
        var bindings = CurrentOrdinaryEffectBuffBindings.Resolve(proposal.Result,
            t => sources!.GetValueOrDefault((t.Change.After ?? t.Change.Before).Caster), "Current self item; common effect lifecycle and current presentation");
        if (!sharedScene.CanPrepareWorldEffectActions(proposal.Result.WorldActions))
            throw new ItemUseOperationException(ItemUseError.UnsupportedDefinition, "item-world-effect-plan-unavailable");
        return (proposal, bindings);
    }

    private async Task CancelSelfEventItemAsync(IGameConnection connection, CancellationToken ct, string reason)
    {
        if (pendingSelfItem is not { } pending) return;
        pendingSelfItem = null;
        if (pending.SpellPhase)
            await connection.SendAsync(SkillCastPackets.ClearPreparation(sceneLease.ActorId, pending.Definition!.Spell!.SkillId), ct);
        else if (pending.CastTenths != 0)
            await connection.SendAsync(ItemCastPackets.End(sceneLease.ActorId, pending.Request.TemplateId), ct);
        Log($"self item cast cancelled: item={pending.Request.TemplateId},reason={reason}; no consumption");
    }

    private async Task AdvanceSelfEventItemAsync(IGameConnection connection, CancellationToken ct)
    {
        if (pendingSelfItem is not { } pending) return;
        if (!sharedScene.TrySnapshot(sceneLease, out var observation) || !observation.Player.IsAlive
            || observation.Player.Position != pending.Origin || observation.Player.CurrentHp < pending.Hp || !SelfItemAllowed())
        { await CancelSelfEventItemAsync(connection, ct, "movement, damage, death or control changed"); return; }
        if (observation.Scene.Elapsed < pending.Due) return;
        if (pending.Currency is not null)
        {
            pendingSelfItem = null;
            await CompleteCurrencyItemAsync(pending, connection, ct);
            return;
        }
        var definition = pending.Definition ?? throw new InvalidDataException("Missing self item effect definition.");
        if (!pending.SpellPhase && definition.Spell is { } spell)
        {
            if (definition.CastTenths != 0)
                await connection.SendAsync(ItemCastPackets.End(sceneLease.ActorId, pending.Request.TemplateId), ct);
            pendingSelfItem = pending with { SpellPhase = true,
                Due = observation.Scene.Elapsed + TimeSpan.FromMilliseconds(spell.PreparationTenths * 100L) };
            await connection.SendAsync(SkillCastPackets.Preparation(spell.SkillId, spell.PreparationTenths, sceneLease.ActorId), ct);
            Log($"self item spell preparation: item={pending.Request.TemplateId},skill={spell.SkillId},tenths={spell.PreparationTenths}");
            return;
        }
        // Clear before acceptance/publication: transport failure never replays
        // a consumed item. Lasting roots join the same fixed asset batch.
        pendingSelfItem = null;
        SelfEventItemUseResult? result = null;
        string? rejection = null;
        try
        {
            foreach (var root in definition.Events)
                PrepareQuestSceneGraph(questServices!.SceneEvents!.GetForMap(root.MapId, root.EventId).Graph!);
            var effectUtc = ServerNow();
            var effects = PrepareSelfItemEffects(definition, observation.Scene.Elapsed);
            void RequireUnchanged(SharedSceneActor actor)
            {
                if (actor.Position != pending.Origin || actor.CurrentHp < pending.Hp)
                    throw new ItemUseOperationException(ItemUseError.RequirementNotMet, "item-effect-player-changed-before-commit");
            }
            bool accepted;
            if (inventory.DatabasePath.Assets is { } assets)
            {
                if (!effects.Proposal.ProposedKnownStates.TryGetValue(new(sceneLease.ActorId, sceneLease.Token), out var afterEnchants)
                    || !afterEnchants.IsComplete)
                    throw new ItemUseOperationException(ItemUseError.RequirementNotMet, "item-effect-final-buff-facts-unavailable");
                var observedQuests = questServices?.ReadStore.WithEnchantFacts(afterEnchants);
                accepted = sharedScene.TryCommitMemoryItemEffectState(sceneLease, effects.Proposal, effects.Bindings,
                    (actor, roots, commitScene) =>
                    {
                        RequireUnchanged(actor);
                        result = assets.Mutate(character.AccountId, character.Id,
                            source => itemUse!.PlanSelfEventItemMemory(source, character.Id, pending.Source,
                                pending.Request.TemplateId, effectUtc, actor, locationMapId, questServices?.SceneEvents,
                                pending.Instance, condition => EvaluateSelfItemCondition(condition, effects.Proposal),
                                roots, effects.Proposal.Result, observation.Scene.Elapsed,
                                observedQuests, character.AccountId),
                            commitMemory: commitScene);
                    });
            }
            else
                accepted = sharedScene.TryCommitItemEffectState(sceneLease, effects.Proposal, effects.Bindings, (actor, roots) =>
                {
                    RequireUnchanged(actor);
                    result = itemUse!.UseSelfEventItem(character.AccountId, character.Id, pending.Source,
                        pending.Request.TemplateId, effectUtc, actor, locationMapId, questServices?.SceneEvents, pending.Instance,
                        condition => EvaluateSelfItemCondition(condition, effects.Proposal), roots, effects.Proposal.Result, observation.Scene.Elapsed);
                });
            if (!accepted) throw new ItemUseOperationException(ItemUseError.InvalidTarget, "item-effect-commit-refused");
        }
        catch (ItemUseOperationException error) { rejection = error.Diagnostic ?? error.Error.ToString(); }
        catch (InventoryOperationException error) { rejection = error.Error.ToString(); }
        catch (QuestOperationRejected error) { rejection = error.Message; }
        catch (CharacterAssetUnavailableException error) { rejection = error.Message; }
        catch (InvalidDataException error) { rejection = error.Message; }
        if (pending.SpellPhase)
            await connection.SendAsync(SkillCastPackets.ClearPreparation(sceneLease.ActorId, definition.Spell!.SkillId), ct);
        else if (definition.CastTenths != 0)
            await connection.SendAsync(ItemCastPackets.End(sceneLease.ActorId, pending.Request.TemplateId), ct);
        if (result is not null)
        {
            snapshot = result.After;
            await InventoryStatePublisher.PublishAsync(connection, result.Before, result.After, inventory.GetDefinition, ct);
            if (result.QuestCredit is { } credit)
                await SendQuestChangesAsync(credit.Progress, credit.ClientSnapshot, connection, ct);
            if (definition.Consumption == ItemUseConsumption.ReusableCandidate)
            {
                var item = result.After.Items.Single(i => i.InstanceId == pending.Instance);
                await connection.SendAsync(ItemUsePackets.SlotState(pending.Request.Source, item, inventory.GetDefinition), ct);
            }
            Log($"self item committed: item={pending.Request.TemplateId},instance={pending.Instance},roots={definition.Events.Count}");
        }
        else Log($"self item completion rejected: item={pending.Request.TemplateId},reason={rejection}; no consumption");
    }
}
