using Impact.Server.Domain;
using Impact.Server.Protocol;

namespace Impact.Server.Hosting;

public sealed partial class ZoneSession
{
    // Classify the complete implemented request families before any asset barrier.
    // Unimplemented messages return to the common capture path without state mutation.
    internal static bool HandlesMessage(ushort message) => ZoneInitializationPackets.RequestSequence.Contains(message)
        || EidolonRequests.IsMessage(message) || IsCombatInput(message) || message is
        WeaponClassRequests.Message or PlayerStatPointPackets.AllocateRequest or PlayerStatPointPackets.ResetRequest
        or AdventureRoadPackets.LearnRequest or AdventureRoadPackets.ResetRequest or GroundTreasurePackets.PickUpMessage
        or WeaponExpertPackets.ChangeRequest or WeaponExpertPackets.LearnRequest or WeaponExpertPackets.ResetRequest
        or GmChatPackets.RequestMessage or PlayerRevivePackets.RequestMessage or SessionExitRequests.RequestMessage
        or SessionExitRequests.CancelMessage or SessionExitRequests.ConfirmMessage or 43672 or 15433
        or HotbarPackets.UpdateMessage or InventoryRequests.MoveMessage or InventoryRequests.SplitMessage
        or InventoryRequests.DiscardMessage or InventoryRequests.OrganizeMessage
        or StrengtheningPackets.RequestMessage or ItemUseRequests.NormalMessage
        or ItemUseRequests.BatchMessage or QuestPackets.OperationMessage or NpcInteractionPackets.InteractMessage
        or NpcInteractionPackets.SelectMessage or NpcInteractionPackets.BuyMessage
        or TreasureIndexRequests.ExchangeMessage or FashionAbilityPackets.Request or CharacterAppearancePackets.Request;

    private bool IsMemoryRecoveryRequest(ushort message, PacketReader reader) =>
        message == ItemUseRequests.NormalMessage && progress.DatabasePath.Assets is not null && itemUse is not null
        && itemUse.SupportsMemoryRecovery(ItemUseRequests.ParseNormal(reader.Fork()).TemplateId, ItemUseRequestKind.Normal);

    private bool OnlyQualifiedRecoveryEffects(SceneKnownEnchantState external) => external.IsComplete
        && external.Stacks.All(pair => pair.Value == 1 && attributeItemBuffs.Any(buff =>
            buff.EffectId == pair.Key && buff.HpRecoveryOnly));
}
