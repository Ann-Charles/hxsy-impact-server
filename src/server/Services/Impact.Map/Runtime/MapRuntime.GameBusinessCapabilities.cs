using System.Runtime.CompilerServices;
using Impact.Server.Domain;
using Impact.Server.Domain.Quests;
using Impact.Server.Hosting;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

namespace Impact.Map.Runtime;

public sealed partial class MapRuntime
{
    private sealed class PreparedBusinessCapabilities
    {
        internal string Hash = string.Empty;
        internal PreparedTemporaryBiology? Spawn;
        internal SceneMapGmDamage? Damage;
        internal readonly List<byte[]> Frames = [];
        internal uint[] SpawnedActors = [];
        internal bool Installed;
        internal bool Revived;
    }
    private readonly ConditionalWeakTable<ActionEntry, PreparedBusinessCapabilities> businessCapabilities = new();
    private sealed record PreparedGmMapTransfer(Guid Root, SceneTransportDestination Destination);
    private readonly ConditionalWeakTable<ActorEntry, PreparedGmMapTransfer> gmMapTransfers = new();

    private async Task<IReadOnlyList<CombatEffectEntity>> GetBusinessReservationTargets(ActorEntry actor, byte[] plaintext, Guid root)
    {
        if (plaintext.Length < 2) return [];
        if (new PacketReader(plaintext).U16() == EidolonRequests.SpaceMessage)
            return actor.Scene.Definition.World.EidolonParticipants(actor.Lease);
        if (IsWeaponClassReset(plaintext))
            return actor.Scene.Definition.World.WeaponClassChangeEffectParticipants(actor.Lease);
        var reader = new PacketReader(plaintext);
        var message = reader.U16();
        if (message == QuestTransportPackets.RequestMessage)
        {
            gmMapTransfers.Remove(actor);
            try
            {
            var request = QuestTransportPackets.Read(reader);
            if (!actor.Scene.Definition.World.TryReadPlayerState(actor.Lease, out var player, out _)) return [];
            var taskTarget = request.Context1 == 2 ? gameplay!.Quests.NpcTransport.ResolveMapTarget(request)
                : gameplay!.Quests.NpcTransport.ResolveTarget(gameplay.Quests.Get(request.MissionId)
                    ?? throw new InvalidDataException("Task transport definition unavailable."), request, actor.Seed.MapClientId, player.Position);
            if (taskTarget.Map != actor.Seed.MapClientId)
            {
                var scene = worlds.Get(taskTarget.Map, 0);
                var destination = new SceneTransportDestination(taskTarget.Map, scene.Definition.World.Key.MapId, 0, taskTarget.Position, 0);
                gmMapTransfers.Add(actor, new(root, destination));
            }
            }
            catch (InvalidDataException error)
            {
                // Role qualification publishes the ordinary request refusal;
                // an unsupported destination must not terminate its connection.
                log($"Map task transport preload refused: character={actor.Seed.Owner.Key.CharacterId}; reason={error.Message}");
            }
            return [];
        }
        if (message == TransportPackets.RequestMessage)
        {
            var request = TransportPackets.Read(reader);
            if (request.TargetMapId > 0 && gameplay?.Transport.Get(request.TargetMapId) is { } node
                && node.DestinationMapId != actor.Seed.MapClientId)
            {
                try
                {
                    var destination = PrepareTransferDestination(new(root, node.DestinationMapId, node.DestinationAreaId, 0, 0, true));
                    gmMapTransfers.Remove(actor); gmMapTransfers.Add(actor, new(root, destination));
                }
                catch (InvalidDataException) { gmMapTransfers.Remove(actor); }
            }
            return [];
        }
        if (message != GmChatPackets.RequestMessage) return [];
        var text = reader.String(); reader.End();
        var words = text.Trim().TrimStart('/').Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (words.Length < 2 || !words[0].Equals("gm", StringComparison.OrdinalIgnoreCase)) return [];
        if (words[1].Equals("map", StringComparison.OrdinalIgnoreCase))
        {
            var transferCommand = LocalGmCommandParser.Parse(words, actor.Seed.Owner.Key.CharacterId);
            var destination = PrepareTransferDestination(new(root, checked((ushort)transferCommand.Value!.Value), 0, 0, 0, true));
            gmMapTransfers.Remove(actor); gmMapTransfers.Add(actor, new(root, destination));
            return [];
        }
        if (!words[1].Equals("killtarget", StringComparison.OrdinalIgnoreCase)) return [];
        var command = LocalGmCommandParser.Parse(words, actor.Seed.Owner.Key.CharacterId);
        var world = actor.Scene.Definition.World;
        var targetId = command.Value is { } explicitTarget ? checked((uint)explicitTarget) : world.ReadMapSelectedTarget(actor.Lease);
        if (targetId == 0 || actor.View is null
            || !await actor.View.IsVisibleBiologyAsync(targetId, CancellationToken.None).ConfigureAwait(false)
            || !world.TrySnapshot(actor.Lease, out var observation)
            || observation.Scene.Actors.SingleOrDefault(value => value.ActorId == targetId) is not { } target
            || target.Kind != SceneActorKind.Biology || !target.IsAlive || !target.IsOffensiveTarget)
            throw new LocalGmException("GM killtarget requires a current visible offensive monster instance.");
        return world.ReadMapGmBiologyTarget(actor.Lease, targetId) is { } entity ? [entity]
            : throw new LocalGmException("GM target incarnation changed before reservation.");
    }

    private MapGameBusinessFacts CaptureBusinessCapabilitiesFacts(ActorEntry actor, MapGameBusinessFacts facts,
        byte[] plaintext, Guid root)
    {
        if (plaintext.Length < 2) return facts;
        var reader = new PacketReader(plaintext);
        var message = reader.U16();
        if (message == QuestTransportPackets.RequestMessage)
        {
            if (gmMapTransfers.TryGetValue(actor, out var prepared) && prepared.Root == root)
            {
                var destination = prepared.Destination;
                return facts with { TransferDestination = destination,
                    Transfer = new(root, destination.MapId, 0, 0, 0, true)
                    { Destination = new(destination.MapId, destination.SceneKey, 0, destination.Position, facts.CapturedUtcMs) } };
            }
            return facts;
        }
        if (message == TransportPackets.RequestMessage)
        {
            var request = TransportPackets.Read(reader);
            if (request.TargetMapId > 0 && gameplay?.Transport.Get(request.TargetMapId) is { } node
                && gmMapTransfers.TryGetValue(actor, out var prepared)
                && prepared.Root == root && prepared.Destination.MapId == node.DestinationMapId)
            {
                var destination = prepared.Destination;
                return facts with
                {
                    TransferDestination = destination,
                    Transfer = new(root, destination.MapId, destination.AreaId, destination.EntryEventId, 0, true)
                    { Destination = new(destination.MapId, destination.SceneKey, 0, destination.Position, facts.CapturedUtcMs) }
                };
            }
            return facts;
        }
        if (message != GmChatPackets.RequestMessage) return facts;
        var text = reader.String(); reader.End();
        var words = text.Trim().TrimStart('/').Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (words.Length < 2 || !words[0].Equals("gm", StringComparison.OrdinalIgnoreCase)) return facts;
        if (words[1].Equals("map", StringComparison.OrdinalIgnoreCase))
        {
            var transferCommand = LocalGmCommandParser.Parse(words, actor.Seed.Owner.Key.CharacterId);
            if (!gmMapTransfers.TryGetValue(actor, out var prepared) || prepared.Root != root
                || prepared.Destination.MapId != transferCommand.Value)
                throw new InvalidDataException("GM map source has no original prepared canonical landing.");
            var destination = prepared.Destination;
            return facts with
            {
                TransferDestination = destination,
                Transfer = new(root, destination.MapId, destination.AreaId, destination.EntryEventId, 0, true)
                { Destination = new(destination.MapId, destination.SceneKey, 0, destination.Position, facts.CapturedUtcMs) }
            };
        }
        if (!words[1].Equals("killtarget", StringComparison.OrdinalIgnoreCase)) return facts;
        var command = LocalGmCommandParser.Parse(words, actor.Seed.Owner.Key.CharacterId);
        var world = actor.Scene.Definition.World;
        var id = command.Value is { } value ? checked((uint)value) : world.ReadMapSelectedTarget(actor.Lease);
        var target = world.ReadMapGmBiologyTarget(actor.Lease, id)
            ?? throw new LocalGmException("GM target source disappeared before immutable capture.");
        return facts with { GmTargetActorId = target.ActorId, GmTargetIncarnation = target.Incarnation };
    }

    private void ValidateBusinessCapabilities(ActorEntry actor, MapAssetView view)
    {
        if (view.SceneChange?.Capabilities is not { } capabilities) return;
        var action = RequireBusinessCapabilityAction(actor);
        var hash = ValueHash(capabilities);
        if (businessCapabilities.TryGetValue(action, out var previous))
        {
            if (previous.Hash != hash) throw new InvalidDataException("Original Map business capabilities changed on replay.");
            return;
        }
        var prepared = new PreparedBusinessCapabilities { Hash = hash };
        if (capabilities.GmRevive is { } revive)
        {
            var dead = action.Reservation.BeforeSource;
            var point = gameplay?.Revive.Resolve(actor.AssetView.Profile, actor.Seed.MapClientId, actor.Scene.Definition.World.Key)
                ?? throw new InvalidDataException("GM revival has no canonical Map safe point.");
            if (dead.IsAlive || dead.Death != revive.Death || revive.Hp != 1 || point != revive.Point)
                throw new InvalidDataException("GM revival changed its exact death, one HP policy or original safe point.");
        }
        if (capabilities.Gm is { } gm)
        {
            LocalGmCommandParser.Validate(gm);
            if (gm.CharacterId != actor.Seed.Owner.Key.CharacterId)
                throw new InvalidDataException("GM capability changed its exact original role.");
            switch (gm.Command)
            {
                case "spawn":
                    var scenes = gameplay?.Scenes ?? throw new InvalidDataException("Map canonical catalogs are unavailable.");
                    var definition = scenes.GetBiologyDefinition(checked((uint)gm.Value!.Value));
                    prepared.Spawn = actor.Scene.Definition.PrepareTemporaryBiology(definition);
                    actor.Scene.Definition.World.ValidateMapGmSpawn(actor.Lease, prepared.Spawn.Placement, gm.Count);
                    if (LocalSceneInteraction.IsGatherable(definition))
                    {
                        gameplay!.Rewards.TryGet(definition.ClientId, out var gatheredReward, out var gatheringGap);
                        actor.Scene.Events.RegisterGatherableDefinition(definition, gatheredReward, gatheringGap);
                    }
                    else if (gameplay!.Rewards.TryGet(definition.ClientId, out var reward, out var reason))
                        actor.Scene.Events.RegisterDefinition(reward);
                    else actor.Scene.Events.RegisterQualificationGap(definition.ClientId, reason!);
                    break;
                case "killtarget":
                    if (capabilities.GmTargetActorId == 0 || capabilities.GmTargetIncarnation == Guid.Empty
                        || gm.Value is { } explicitTarget && explicitTarget != capabilities.GmTargetActorId)
                        throw new LocalGmException("GM target source is missing or changed.");
                    prepared.Damage = actor.Scene.Definition.World.PrepareMapGmDamage(action.Reservation,
                        capabilities.GmTargetActorId, capabilities.GmTargetIncarnation, uint.MaxValue,
                        actor.Scene.Definition.RuntimePolicy.DespawnRadius);
                    break;
                case "team":
                    var original = new PacketReader(action.Business!.Plaintext);
                    if (original.U16() != GmChatPackets.RequestMessage)
                        throw new InvalidDataException("GM team requires its original native command.");
                    var words = original.String().Trim().TrimStart('/').Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
                    original.End();
                    if (words.Length != 3 || !words[0].Equals("gm", StringComparison.OrdinalIgnoreCase)
                        || LocalGmCommandParser.Parse(words, actor.Seed.Owner.Key.CharacterId) != gm)
                        throw new InvalidDataException("GM team changed its original membership request.");
                    break;
                case "status" or "hp" or "hppct" or "damage" or "god" or "heal" or "kill" or "revive":
                    // The Game planner computes these fixed self deltas. The
                    // actual retained Map actor installs them through the
                    // common HP/Buff/position algorithms, never this request.
                    break;
                default: throw new LocalGmException("This GM capability belongs to the Game asset planner.");
            }
        }
        foreach (var source in capabilities.QuestEvents)
            PreparePresentationQuestEvent(actor, view, capabilities, source, prepared.Frames);
        PrepareSceneEventRegistrations(actor, capabilities);
        businessCapabilities.Add(action, prepared);
    }

    private void PreparePresentationQuestEvent(ActorEntry actor, MapAssetView view,
        MapGameSceneCapabilities capabilities, Impact.Server.Persistence.QuestSceneAssetEvent source, List<byte[]> frames)
    {
        _ = view; _ = frames;
        if (source.Completed) return;
        var registration = capabilities.SceneEvents.SingleOrDefault(value => value.Origin.Kind == MapSceneEventOriginKind.Quest
            && value.Origin.QuestKey == source.Key && value.Origin.RootEventId == source.EventId);
        if (registration is null)
            throw new InvalidDataException("Quest graph requires its original ordered role outbox registration.");
        QualifySceneEventRegistration(actor, RequireBusinessCapabilityAction(actor).Reservation, registration, publishOnCompletion: true);
    }

    private void InstallBusinessCapabilities(ActorEntry actor, MapAssetView view)
    {
        if (view.SceneChange?.Capabilities is not { } capabilities) return;
        var action = RequireBusinessCapabilityAction(actor);
        if (!businessCapabilities.TryGetValue(action, out var prepared) || prepared.Hash != ValueHash(capabilities))
            throw new InvalidDataException("Map has no original compiled business capabilities.");
        if (prepared.Installed) throw new InvalidDataException("Map business capability cannot install twice.");
        prepared.Installed = true;
        if (capabilities.QuestStatuses.Count > 0)
        {
            actor.QuestTransportUnlocked = capabilities.QuestStatuses.GetValueOrDefault(gameplay!.QuestTransport.UnlockMission) == QuestStatus.Completed;
            ReconcileQuestTransportBenefit(actor, view.Profile);
        }
        if (prepared.Spawn is { } spawn)
            prepared.SpawnedActors = actor.Scene.Definition.InstallTemporaryBiology(actor.Lease, spawn,
                capabilities.Gm!.Count, action.Reservation).Select(birth => birth.ActorId).ToArray();
        if (prepared.Damage is { } cut) actor.Scene.Definition.World.InstallMapGmDamage(cut);
        if (capabilities.Gm is { Command: "team", Value: { } team })
            teams.Set(actor.Seed.Owner.Key.CharacterId, team == 0 ? null : team);
    }

    private void InstallBusinessRevive(ActorEntry actor, MapAssetView view)
    {
        if (view.SceneChange?.Capabilities?.GmRevive is not { } revive) return;
        var action = RequireBusinessCapabilityAction(actor);
        if (!businessCapabilities.TryGetValue(action, out var prepared) || prepared.Revived)
            throw new InvalidDataException("GM revival has no original prepared dead actor capability.");
        if (!actor.Scene.Definition.World.TryRevivePlayer(actor.Lease, revive.Point.Position, current =>
            !current.IsAlive && current.Death == revive.Death
                ? new ScenePersistedHealth<bool>(true, 1, current.MaxHp,
                    view.Profile with { CurrentHp = 1, MaxHp = current.MaxHp })
                : throw new InvalidDataException("GM revival dead incarnation changed before installation."), out _))
            throw new InvalidDataException("GM revival original native lifecycle remains unresolved.");
        prepared.Revived = true;
        actor.Jumps = new();
    }

    private byte[][] BusinessCapabilityFrames(ActionEntry action)
    {
        var sceneFrames = SceneEventBusinessFrames(action);
        if (!businessCapabilities.TryGetValue(action, out var prepared) || !prepared.Installed) return sceneFrames;
        return prepared.SpawnedActors.Length == 0 ? [.. sceneFrames, .. prepared.Frames]
            : [.. sceneFrames, .. prepared.Frames, GmChatPackets.Reply("[GM] 场景目标ID：" + string.Join(", ",
                prepared.SpawnedActors.Select(actor => $"0x{actor:X8}")))];
    }

    private ActionEntry RequireBusinessCapabilityAction(ActorEntry actor)
    {
        var root = actor.Scene.Definition.World.CurrentMapReservationRoot;
        if (root == Guid.Empty || !actions.TryGetValue(root, out var action) || action.Actor != actor || action.Business is null)
            throw new InvalidDataException("Map business capabilities require their actual original local action.");
        return action;
    }
}
