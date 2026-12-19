using Impact.Map.Runtime;
using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Protocol;

namespace Impact.Server.Hosting;

internal sealed class GameMailboxBusiness(InventoryStore inventory)
{
    internal CharacterAssetMutation<MapAssetView> Plan(ushort message, PacketReader reader,
        CharacterAssetMutationContext context, long character, long nowUtcMs)
    {
        if (message == MailboxPackets.SendRequest)
            throw new InvalidDataException("mailbox-player-send-not-implemented");
        var request = MailboxPackets.Parse(message, reader);
        var mailbox = context.State.Profile.Mailbox;
        mailbox.RequireOwner(character);
        if (message is MailboxPackets.GoldClaimRequest or MailboxPackets.ReturnRequest
            || request.AccountMailbox || message == MailboxPackets.ListRequest && request.Category>1)
            throw new InvalidDataException("mailbox-account-payment-return-or-gold-producer-unavailable");
        if (message == MailboxPackets.OpenRequest)
            return Unchanged(context, [MailboxPackets.Counts(mailbox, nowUtcMs), MailboxPackets.Opened(mailbox, nowUtcMs)]);
        if (message == MailboxPackets.ListRequest)
            return Unchanged(context, [MailboxPackets.Counts(mailbox, nowUtcMs),
                .. MailboxPackets.List(mailbox, request.Offset, nowUtcMs, inventory.GetDefinition,request.Category)]);

        var mutation = message switch
        {
            MailboxPackets.ReadRequest => CharacterMailboxStore.Read(context, character, request.Ids.Single(), nowUtcMs),
            MailboxPackets.DeleteRequest or MailboxPackets.BatchDeleteRequest
                => CharacterMailboxStore.Delete(context, character, request.Ids, nowUtcMs),
            MailboxPackets.ItemClaimRequest or MailboxPackets.BatchClaimRequest
                => CharacterMailboxStore.Claim(context, character, request.Ids, request.DeleteAfterClaim, nowUtcMs, inventory.GetDefinition),
            _ => throw new InvalidDataException("mailbox-business-operation-unmapped")
        };
        var frames = new List<byte[]>(InventoryStatePublisher.Prepare(context.State.Inventory, mutation.Inventory, inventory.GetDefinition));
        if (message == MailboxPackets.ReadRequest)
            frames.Add(MailboxPackets.Read(mutation.Result.Updated.Single(), inventory.GetDefinition));
        else if (message is MailboxPackets.ItemClaimRequest or MailboxPackets.BatchClaimRequest)
            foreach (var id in request.Ids)
                frames.Add(MailboxPackets.Claimed(mailbox.Messages.Single(mail => mail.Id == id) with { Read = true, Attachment = null }));
        if (mutation.Result.Deleted.Count != 0) frames.Add(MailboxPackets.Deleted(mutation.Result.Deleted));
        frames.Add(MailboxPackets.Counts(mutation.Result.After, nowUtcMs));
        var planned = GameEquipmentItemBusiness.MapMutation(context, mutation, frames.ToArray());
        return planned with { Result = planned.Result with
            { SceneEventProductionAllowance = GameSceneEventBusiness.ProductionAllowance(context.State.Quests) } };
    }

    private static CharacterAssetMutation<MapAssetView> Unchanged(CharacterAssetMutationContext context, byte[][] frames)
        => new(context.State.Inventory, context.State.Profile,
            MapAssetProjection.CreateView(context.State.Profile, context.State.Inventory, context.State.LocalSequence,
                allowance: GameSceneEventBusiness.ProductionAllowance(context.State.Quests))
                with { BusinessFrames = frames }) { Changed = false };
}
