using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Protocol;

namespace Impact.Map.Runtime;

public sealed partial class MapRuntime
{
    private readonly ConditionalWeakTable<ActionEntry, SceneMapPreparedMountRemoval> mountEquipmentCuts = new();

    private static InventoryItem? EquippedMount(InventorySnapshot view, ushort activeEquipmentGroup = 0)
    {
        var groups = view.Containers.Where(c => c.Kind == InventoryContainerKind.Equipment
            && (c.GroupId == activeEquipmentGroup || c.GroupId == InventoryEquipmentScope.LockedEquipmentGroup))
            .Select(c => c.Id).ToHashSet();
        var slots = view.Items.Where(i => groups.Contains(i.ContainerId) && i.Slot == 16).ToArray();
        if (slots.Length > 1) throw new InvalidDataException("mount/ambiguous-equipped-slot16");
        return slots.SingleOrDefault();
    }

    private async Task HandleMountAsync(ActorEntry actor, bool mounted, IGameConnection output, CancellationToken cancellationToken)
    {
        var reason = "mount/equipped-slot16-empty";
        var world = actor.Scene.Definition.World;
        var accepted = false;
        try
        {
            SceneMountSource? source = null;
            var nodeType = 0u;
            if (mounted)
            {
                if (actor.ItemCast is not null) throw new InvalidDataException("mount/item-cast-active");
                var item = EquippedMount(actor.AssetView.EquipmentView, actor.AssetView.Profile.ActiveEquipmentGroup)
                    ?? throw new InvalidDataException(reason);
                var definition = gameplay!.Mounts.Get(item.TemplateId);
                nodeType = gameplay.Mounts.NodeType(actor.Seed.MapClientId);
                var flags = (byte)(BinaryPrimitives.ReadUInt64LittleEndian((actor.AssetView.Appearance ?? actor.Seed.Appearance).ToBytes().AsSpan(24, 8)) >> 38);
                source = new(item.InstanceId, definition, item.ExpiresUtcSeconds, flags);
            }
            if (!world.TrySetPlayerMount(actor.Lease, source, nodeType, out var diagnostic))
                reason = diagnostic ?? "mount/refused";
            else accepted = true;
        }
        catch (Exception error) when (error is InvalidDataException or FormatException or OverflowException)
        { reason = error.Message; }
        // A publication failure cannot turn an already committed scene change
        // into a business refusal or cause the effect to be applied again.
        if (accepted) { await actor.View!.RefreshAsync(output, cancellationToken); return; }
        log($"Map mount rejected: actor={actor.Lease.ActorId}/{actor.Lease.Token},reason={reason}");
        await output.SendAsync(RequestFailurePackets.Failure(MountPackets.RequestMessage), cancellationToken);
    }

    private void PrepareMountEquipment(ActionEntry action, MapAssetView view)
    {
        var cut = action.Actor.Scene.Definition.World.PrepareMapMountEquipment(action.Reservation,
            EquippedMount(view.EquipmentView, view.Profile.ActiveEquipmentGroup));
        if (cut is not null) mountEquipmentCuts.Add(action, cut);
    }
}
