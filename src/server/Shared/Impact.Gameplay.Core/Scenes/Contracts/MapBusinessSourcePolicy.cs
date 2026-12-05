using Impact.Server.Protocol;
using Impact.Server.Domain;

namespace Impact.Map.Runtime;

// The protocol selects a typed inventory algorithm. Only algorithms with no
// equipment address or scene result may capture a non-freezing source. The
// actual Game proposal is checked again before any Commit decision.
public static class MapBusinessSourcePolicy
{
    public static bool IsAssetObservation(byte[] plaintext)
    {
        if (plaintext.Length < 2) return false;
        var reader = new PacketReader(plaintext);
        var message = reader.U16();
        if (MailboxPackets.Handles(message) && message is not (MailboxPackets.ItemClaimRequest or MailboxPackets.BatchClaimRequest or MailboxPackets.SendRequest))
        { _ = MailboxPackets.Parse(message, reader); return true; }
        if (message == NpcInteractionPackets.BuyMessage)
        { _ = NpcInteractionPackets.ReadBuy(reader); return true; }
        if (message == HotbarPackets.UpdateMessage)
        { _ = HotbarPackets.ParseUpdate(reader); return true; }
        if (message == QuestTrackingPackets.UpdateMessage)
        { _ = QuestTrackingPackets.ReadUpdate(reader); return true; }
        if (message == InventoryRequests.MoveMessage)
        { var value = InventoryRequests.ParseMove(reader); return Bag(value.Source) && Bag(value.Target); }
        if (message == InventoryRequests.SplitMessage)
        { var value = InventoryRequests.ParseSplit(reader); return Bag(value.Source) && Bag(value.Target); }
        if (message == InventoryRequests.DiscardMessage)
        { var value = InventoryRequests.ParseDiscard(reader); return Bag(value.Source); }
        if (message == InventoryRequests.OrganizeMessage)
        { var value = InventoryRequests.ParseOrganize(reader); return value.Merges.All(item => Bag(item.Source) && Bag(item.Target)); }
        return false;
    }

    private static bool Bag(InventoryAddress address) => address.Kind == (ushort)InventoryContainerKind.Bag;

    public static void RequireObservationResult(MapAssetUpdate value)
    {
        if (MapAssetProjection.HasProjectionChanges(value) || MapAssetProjection.HasSceneMutations(value.SceneChange)
            || value.GroundAdded.Count != 0 || value.GroundRemoved.Count != 0)
            throw new InvalidDataException("A read-only Map source cannot expand into scene or equipment mutation.");
    }
}
