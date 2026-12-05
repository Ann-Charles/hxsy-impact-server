using System.Security.Cryptography;
using Impact.Map.Runtime;
using Impact.Persistence.Contracts;
using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Protocol;

namespace Impact.Server.Hosting;

internal sealed class GameSelfItemBusiness(LocalServer server)
{
    internal CharacterAssetMutation<MapAssetView> Plan(CharacterAssetMutationContext context,
        MapGameBusinessRequest source, ItemUseRequest request, SelfEventItemDefinition definition)
    {
        var facts = source.Facts;
        var fixedItem = facts.SelfItem ?? throw new ItemUseOperationException(ItemUseError.InvalidTarget,
            "self-item-original-map-effect-source-unavailable");
        if (fixedItem.Diagnostic is not null || fixedItem.CutId != source.OperationId || fixedItem.TemplateId != request.TemplateId)
            throw new ItemUseOperationException(ItemUseError.UnsupportedDefinition, fixedItem.Diagnostic ?? "self-item-source-identity-changed");
        if (!facts.ItemsAllowed || request.Field56 != 0 || request.Field58 != 0 || request.Field60 != 0
            || request.Parameter.Length != 0 || request.TargetActorId != 0
                && (definition.RequiresSceneEvents || request.TargetActorId != source.Binding.Actor.ActorId))
            throw new ItemUseOperationException(ItemUseError.InvalidTarget, "self-item-native-context-unavailable");
        var slot = Resolve(context.State.Inventory, request.Source);
        var ownedSource = context.State.Inventory.Items.SingleOrDefault(item => item.ContainerId == slot.ContainerId
            && item.Slot == slot.Slot && item.TemplateId == request.TemplateId);
        if (ownedSource is null || ownedSource.InstanceId <= 0
            || fixedItem.SourceInstanceId != 0 && fixedItem.SourceInstanceId != ownedSource.InstanceId)
            throw new ItemUseOperationException(ItemUseError.RequirementNotMet, "self-item-original-game-owned-source-changed");
        var health = new PlayerRuntimeHealth(facts.CurrentHp, facts.MaxHp, facts.CommittedMaxHp, facts.Level);
        _ = health.Project(context.State.Profile);
        if (fixedItem.Player.ActorId != source.Binding.Actor.ActorId || fixedItem.Player.Kind != SceneActorKind.Player
            || fixedItem.Player.CurrentHp != facts.CurrentHp || fixedItem.Player.MaxHp != facts.MaxHp
            || fixedItem.Player.Level != facts.Level || fixedItem.Player.Position != facts.Position)
            throw new InvalidDataException("self-item-original-player-facts-changed");
        var cast = facts.CompletedItemCast;
        if (fixedItem.Preview)
        {
            if (cast is not null || definition.CastTenths == 0 && definition.Spell is null)
                throw new ItemUseOperationException(ItemUseError.RequirementNotMet, "self-item-invalid-preview-stage");
            var preview = server.MapItemUse.PlanSelfItemSourcePreviewMemory(context,
                source.Binding.Owner.Key.CharacterId, slot, request.TemplateId, facts.CapturedUtcMs, health);
            var spellPhase = definition.CastTenths == 0 && definition.Spell is not null;
            var tenths = spellPhase ? definition.Spell!.PreparationTenths : definition.CastTenths;
            var start = new MapGameItemCast(request.TemplateId, preview.Result.InstanceId, request.Source,
                source.Plaintext.ToArray(), definition.CastTenths, facts.Position, facts.CurrentHp,
                facts.CapturedUtcMs, checked(facts.CapturedUtcMs + tenths * 100L))
            { Spell = definition.Spell, SpellPhase = spellPhase, StartOperationId = source.OperationId,
                StartedReviveSequence = facts.PlayerReviveSequence, StartedMovementStopSequence = facts.MovementStopSequence };
            var frame = spellPhase
                ? SkillCastPackets.Preparation(definition.Spell!.SkillId, definition.Spell.PreparationTenths,
                    source.Binding.Actor.ActorId, playPreparationAction: true)
                : ItemCastPackets.Start(source.Binding.Actor.ActorId, request.TemplateId, definition.CastTenths, request.Source.Group, request.Source.Slot);
            return GameEquipmentItemBusiness.MapMutation(context, preview, [frame], new() { StartItemCast = start });
        }
        if (cast is not null && (source.Kind != MapGameBusinessSourceKind.ItemCastCompletion
                || cast.TemplateId != request.TemplateId || cast.Source != request.Source
                || !source.Plaintext.AsSpan().SequenceEqual(cast.OriginalPlaintext)
                || cast.SourceInstanceId != ownedSource.InstanceId || facts.CapturedUtcMs < cast.CompleteUtcMs
                || facts.Position != cast.Origin || facts.CurrentHp == 0 || facts.CurrentHp < cast.InitialHp
                || facts.PlayerReviveSequence != cast.StartedReviveSequence
                || facts.MovementStopSequence != cast.StartedMovementStopSequence
                || definition.Spell is not null && (!cast.SpellPhase || cast.Spell != definition.Spell)))
            throw new ItemUseOperationException(ItemUseError.RequirementNotMet, "self-item-completion-source-changed");
        if (cast is null && (definition.CastTenths != 0 || definition.Spell is not null))
            throw new ItemUseOperationException(ItemUseError.RequirementNotMet, "self-item-completion-stage-missing");
        var effects = ReconstructEffects(fixedItem);
        var services = server.MapQuestServices;
        var afterFacts = fixedItem.AfterEnchants;
        if (!afterFacts.IsComplete) throw new InvalidDataException("self-item-after-enchant-facts-incomplete");
        var mutation = server.MapItemUse.PlanSelfEventItemMemory(context, source.Binding.Owner.Key.CharacterId,
            slot, request.TemplateId, facts.CapturedUtcMs, fixedItem.Player,
            server.ResolveMapClientId(source.Binding.Actor.Scene.MapKey), services?.SceneEvents,
            ownedSource.InstanceId, condition => condition is ScenePlayerBuffCondition buff
                ? buff.Evaluate(afterFacts) : MapSelfItemConditionKey.From(condition) is { } key
                    && fixedItem.Conditions.SingleOrDefault(fact => fact.Key == key)?.Satisfied == true,
            fixedItem.Events.Select(root => new ItemSceneEventReference(root.MapId, root.EventId)).ToArray(),
            effects, TimeSpan.FromTicks(fixedItem.ElapsedTicks), services?.ReadStore.WithEnchantFacts(afterFacts),
            source.Binding.Owner.Key.AccountId);
        var result = mutation.Result;
        var frames = new List<byte[]>();
        if (cast?.Spell is { } spell) frames.Add(SkillCastPackets.ClearPreparation(source.Binding.Actor.ActorId, spell.SkillId));
        else if (cast is not null) frames.Add(ItemCastPackets.End(source.Binding.Actor.ActorId, request.TemplateId));
        frames.AddRange(InventoryStatePublisher.Prepare(result.Before, result.After, server.MapInventory.GetDefinition));
        frames.AddRange(GameQuestBusiness.PrepareChanges(result.QuestCredit));
        if (definition.Consumption == ItemUseConsumption.ReusableCandidate)
            frames.Add(ItemUsePackets.SlotState(request.Source, result.After.Items.Single(item => item.InstanceId == result.InstanceId),
                server.MapInventory.GetDefinition));
        var tasks = mutation.Quests ?? context.State.Quests;
        // Consumption creates the durable root. Only its final jointly
        // completed graph turn may acknowledge that root.
        var installation = new MapGameSelfItemInstallation(fixedItem.CutId, Hash(fixedItem))
        {
            QuestStatuses = tasks.Progress.ToDictionary(pair => pair.Key, pair => pair.Value.Status),
            BodyType = context.State.EquipmentEligibility?.BodyType
        };
        return GameEquipmentItemBusiness.MapMutation(context, mutation, frames.ToArray(), new() { SelfItem = installation });
    }

    internal CandidateEffectBatchResult ReconstructEffects(MapGameSelfItemFact source)
    {
        if (source.Applications.Count is < 1 or > 32 || source.Transitions.Count > 512 || source.Events.Count > 16)
            throw new InvalidDataException("self-item-fixed-trace-budget-invalid");
        CandidateCombatEffectInstance Instance(MapSelfItemInstance value)
        {
            var definition = server.MapTargetSkills?.Effects.Programs.Get(value.EffectId).Program?.Definition
                ?? throw new InvalidDataException($"self-item-fixed-effect-definition-unavailable:{value.EffectId}");
            if (definition.SourceSha256 != value.SourceSha256 || value.InstanceId == Guid.Empty)
                throw new InvalidDataException("self-item-fixed-effect-definition-source-mismatch");
            return new(value.InstanceId, definition, value.Caster, value.Level, value.Stack,
                TimeSpan.FromTicks(value.AppliedTicks), value.ExpiresTicks is { } expiry ? TimeSpan.FromTicks(expiry) : null);
        }
        return new(true, source.Applications.Select(value => new CandidateEffectApplicationOutcome(
            new(value.EffectId, value.Caster, value.Target, value.Level, value.StackDelta, value.DurationTenths)
                { PersistSelfEffect = value.PersistSelfEffect }, value.Accepted, value.Suppressed, value.Diagnostic)).ToArray(),
            source.Transitions.Select(value => new CandidateEffectRuntimeTransition(value.Owner,
                new(value.Kind, Instance(value.Before), value.After is { } after ? Instance(after) : null))).ToArray())
        {
            WorldActions = source.Events.Select(value => new CandidateEffectWorldAction(value.Caster, value.Target,
                new CandidateEffectSceneEventCommand(value.SourceSlot, value.MapId, value.EventId))).ToArray()
        };
    }

    private static InventorySlot Resolve(InventorySnapshot state, InventoryAddress address)
        => new((state.Containers.SingleOrDefault(value => (ushort)value.Kind == address.Kind && value.GroupId == address.Group)
            ?? throw new InventoryOperationException(InventoryError.UnknownContainer)).Id, address.Slot);
    private static string Hash<T>(T value) => Convert.ToHexString(SHA256.HashData(
        ArchiveJson.Canonicalize(ArchiveJson.ToElement(value)))).ToLowerInvariant();
}
