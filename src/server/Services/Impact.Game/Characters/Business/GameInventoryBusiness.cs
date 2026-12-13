using Impact.Map.Runtime;
using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Protocol;

namespace Impact.Server.Hosting;

internal sealed record GameInventorySceneFacts(uint CurrentHp, uint MaxHp, uint CommittedMaxHp,
    float FuryPercent, int RandomSeed, NpcShopContext? ShopContext,
    IReadOnlyList<SceneNpcInteractionContext> NpcAuthorities)
{
    internal SceneNpcInteractionContext? BankContext { get; init; }
}

internal sealed record GameInventoryBusinessPlan(CharacterAssetMutation<MapAssetView> Mutation,
    PlayerWeaponResourceReceipt? EquipmentReceipt = null)
{
    internal byte[][] Frames => Mutation.Result.BusinessFrames;
}

// These planners only calculate a frozen Game proposal. The common operation
// installs both authorities and publishes its original result once in Map.
internal sealed class GameInventoryBusiness(InventoryStore inventory, PlayerWeaponResourceStore weapons,
    NpcShopPurchaseStore? shops)
{
    internal static bool Handles(ushort message) => message is NpcInteractionPackets.BuyMessage
        or InventoryRequests.MoveMessage or InventoryRequests.SplitMessage or InventoryRequests.DiscardMessage
        or InventoryRequests.OrganizeMessage or InventoryRequests.BankOrganizeMessage or HotbarPackets.UpdateMessage;

    internal GameInventoryBusinessPlan Plan(ushort message, PacketReader reader,
        CharacterAssetMutationContext context, long characterId, GameInventorySceneFacts facts)
    {
        if (characterId <= 0 || context.State.Inventory.Items.Any(item => item.CharacterId != characterId))
            throw new InvalidDataException("Game inventory proposal differs from its actual role owner.");
        return message switch
        {
            NpcInteractionPackets.BuyMessage => Buy(context, characterId, NpcInteractionPackets.ReadBuy(reader), facts),
            InventoryRequests.MoveMessage => Move(context, characterId, InventoryRequests.ParseMove(reader), facts),
            InventoryRequests.SplitMessage => Split(context, characterId, InventoryRequests.ParseSplit(reader), facts),
            InventoryRequests.DiscardMessage => Discard(context, characterId, InventoryRequests.ParseDiscard(reader), facts),
            InventoryRequests.BankOrganizeMessage => OrganizeBank(context, InventoryRequests.ParseBankOrganize(reader), facts),
            InventoryRequests.OrganizeMessage => Organize(context, InventoryRequests.ParseOrganize(reader)),
            HotbarPackets.UpdateMessage => Hotbar(context, HotbarPackets.ParseUpdate(reader)),
            _ => throw new InvalidDataException("The native request has no inventory business capability.")
        };
    }

    private GameInventoryBusinessPlan Buy(CharacterAssetMutationContext context, long character,
        NpcShopBuyRequest request, GameInventorySceneFacts facts)
    {
        var shop = facts.ShopContext ?? throw new NpcShopPurchaseException(NpcShopPurchaseError.InvalidContext);
        var authority = facts.NpcAuthorities.SingleOrDefault(npc => npc.ActorId == shop.ActorId
            && npc.BiologyId == shop.BiologyId && npc.Incarnation == shop.ActorIncarnation
            && npc.PlayerLease == shop.PlayerLease && npc.Scene == shop.Scene);
        if (shops is null || authority is null)
            throw new NpcShopPurchaseException(NpcShopPurchaseError.InvalidContext);
        var random = new Random(facts.RandomSeed);
        var receipt = shops.Preview(context.State, character, shop, request, facts.CurrentHp,
            context.AllocateItem, random.Next);
        byte[][] frames = [.. InventoryStatePublisher.Prepare(receipt.Before, receipt.After, inventory.GetDefinition),
            .. CurrencyStatePublisher.PrepareBalance(1, receipt.Profile.ExtendedProperties.GetValueOrDefault((ushort)1)),
            NpcInteractionPackets.BuyComplete()];
        var planned = Result(context, receipt.After, receipt.Profile, true, frames);
        return planned with { Mutation = planned.Mutation with
            { Result = planned.Mutation.Result with { SceneChange = new() { NpcAuthority = authority } } } };
    }

    private GameInventoryBusinessPlan Move(CharacterAssetMutationContext context, long character,
        InventoryMoveRequest request, GameInventorySceneFacts facts)
    {
        var bank = RequireBank(facts, request.Source, request.Target);
        // Current native77687F uses kind4/FFFF/FFFF for personal attachment
        // right-click; retain the already supported explicit base-group form.
        if (request.Source.Kind == 5 && request.Source.Group == 4
            && request.Target.Kind == 4 && request.Target.Group is 0 or ushort.MaxValue && request.Target.Slot == ushort.MaxValue)
            request = request with { Target = new(0, ushort.MaxValue, ushort.MaxValue) };
        var automaticBank = (request.Source.Kind == 4 && request.Target.Kind == 0
            || request.Source.Kind == 0 && request.Target.Kind == 4) && request.Target.Slot == ushort.MaxValue;
        var automaticUnequip = request.Target.Kind == (ushort)InventoryContainerKind.Bag
            && request.Target.Group == ushort.MaxValue && request.Target.Slot == ushort.MaxValue;
        var before = context.State.Inventory;
        var moved = automaticBank
            ? inventory.PlanAutomaticStorageMove(context, character, Address(before, request.Source),
                (InventoryContainerKind)request.Target.Kind, request.Target.Group == ushort.MaxValue ? null : request.Target.Group)
            : inventory.PlanMove(context, character, Address(before, request.Source),
                automaticUnequip ? default : Address(before, request.Target), automaticUnequip: automaticUnequip);
        var container = moved.Snapshot.Containers.Single(value => value.Id == moved.Target.ContainerId);
        var acknowledged = request with { Target = new((ushort)container.Kind, container.GroupId, moved.Target.Slot) };
        return WithBankAuthority(MovementResult(context, moved, facts,
            request.Source.Kind == (ushort)InventoryContainerKind.Equipment
                || request.Target.Kind == (ushort)InventoryContainerKind.Equipment,
            [InventoryPackets.MoveReply(acknowledged, true)]), bank);
    }

    private GameInventoryBusinessPlan Split(CharacterAssetMutationContext context, long character,
        InventorySplitRequest request, GameInventorySceneFacts facts)
    {
        var bank = RequireBank(facts, request.Source, request.Target);
        if (request.Quantity == 0) throw new InventoryOperationException(InventoryError.InvalidQuantity);
        var before = context.State.Inventory;
        var moved = inventory.PlanMove(context, character, Address(before, request.Source), Address(before, request.Target), request.Quantity);
        return WithBankAuthority(MovementResult(context, moved, facts,
            request.Source.Kind == (ushort)InventoryContainerKind.Equipment
                || request.Target.Kind == (ushort)InventoryContainerKind.Equipment, []), bank);
    }

    private GameInventoryBusinessPlan MovementResult(CharacterAssetMutationContext context,
        InventoryMoveResult moved, GameInventorySceneFacts facts, bool equipmentAddress, byte[][] replies)
    {
        var before = context.State.Inventory;
        var profile = context.State.Profile;
        PlayerWeaponResourceReceipt? equipment = null;
        if (equipmentAddress || InventoryStore.ChangesCombatEquipment(before, moved.Snapshot))
        {
            var rebuilt = GameEquipmentProjection.Recalculate(weapons, profile, before, moved.Snapshot,
                facts.CurrentHp, facts.MaxHp, facts.CommittedMaxHp, facts.FuryPercent);
            profile = rebuilt.PersistentProfile;
            equipment = rebuilt.Receipt with { AttributesChanged = true };
        }
        byte[][] frames = [.. replies, .. InventoryStatePublisher.Prepare(before, moved.Snapshot, inventory.GetDefinition)];
        return Result(context, moved.Snapshot, profile,
            !before.Items.SequenceEqual(moved.Snapshot.Items) || !before.Containers.SequenceEqual(moved.Snapshot.Containers)
                || profile != context.State.Profile, frames, equipment);
    }

    private GameInventoryBusinessPlan Discard(CharacterAssetMutationContext context, long character,
        InventoryDiscardRequest request, GameInventorySceneFacts facts)
    {
        var bank = RequireBank(facts, request.Source);
        var before = context.State.Inventory;
        var after = InventoryStore.PlanDiscard(before, character, Address(before, request.Source), request.Quantity);
        return WithBankAuthority(Result(context, after, context.State.Profile, !before.Items.SequenceEqual(after.Items),
            InventoryStatePublisher.Prepare(before, after, inventory.GetDefinition).ToArray()), bank);
    }

    private GameInventoryBusinessPlan Organize(CharacterAssetMutationContext context, InventoryOrganizeRequest request)
    {
        var mutation = inventory.PlanMemoryOrganization(context, current => request.Merges
            .Select(merge => new InventoryOrganizationMerge(Address(current, merge.Source), Address(current, merge.Target))).ToArray());
        var receipt = mutation.Result;
        var moves = receipt.Plan.Moves.Select(move =>
        {
            var source = receipt.Plan.After.Containers.Single(container => container.Id == move.Source.ContainerId);
            var target = receipt.Plan.After.Containers.Single(container => container.Id == move.Target.ContainerId);
            return new InventoryMoveRequest(new(0, source.GroupId, move.Source.Slot), new(0, target.GroupId, move.Target.Slot));
        }).ToArray();
        byte[][] frames = [.. InventoryStatePublisher.Prepare(receipt.Before, receipt.Plan.Merged, inventory.GetDefinition),
            InventoryPackets.OrganizeReply(moves),
            .. InventoryStatePublisher.Prepare(receipt.Plan.Merged, receipt.Plan.After, inventory.GetDefinition)];
        return Result(context, mutation.Inventory, mutation.Profile, mutation.Changed, frames);
    }

    private GameInventoryBusinessPlan OrganizeBank(CharacterAssetMutationContext context, BankOrganizeRequest request,
        GameInventorySceneFacts facts)
    {
        if (request.Kind != 4) throw new InventoryOperationException(InventoryError.UnknownContainer);
        var bank = RequireBank(facts, new InventoryAddress(4, request.Group, 0));
        var before = context.State.Inventory;
        var plan = InventoryOrganizationPlanner.PlanBank(before, request.Kind, request.Group, inventory.GetDefinition);
        // Native move-map ordering is slot then group, which cannot safely
        // express cross-group stable packing. Install authoritative committed
        // slots first; an empty successful bank completion only unlocks/refreshes.
        byte[][] frames = [.. InventoryStatePublisher.Prepare(before, plan.After, inventory.GetDefinition),
            InventoryPackets.OrganizeReply([], kind: request.Kind)];
        return WithBankAuthority(Result(context, plan.After, context.State.Profile,
            !before.Items.SequenceEqual(plan.After.Items), frames), bank);
    }

    private static GameInventoryBusinessPlan Hotbar(CharacterAssetMutationContext context, HotbarSlotRequest request)
    {
        var mutation = HotbarStore.PlanMemorySave(context, request);
        var projected = Result(context, mutation.Inventory, mutation.Profile, mutation.Changed, []);
        return projected with { Mutation = projected.Mutation with { Quests = mutation.Quests } };
    }

    private static GameInventoryBusinessPlan Result(CharacterAssetMutationContext context, InventorySnapshot after,
        CharacterInitialProfile profile, bool changed, byte[][] frames, PlayerWeaponResourceReceipt? equipment = null)
    {
        var view = MapAssetProjection.CreateView(profile, after, context.State.LocalSequence + (changed ? 1 : 0)) with
            { BusinessFrames = frames };
        return new(new(after, profile, view) { Changed = changed }, equipment);
    }

    internal byte[][] Rejected(ushort message, PacketReader reader, InventorySnapshot current, Exception? failure = null)
    {
        if (message == InventoryRequests.BankOrganizeMessage)
        {
            var request = InventoryRequests.ParseBankOrganize(reader);
            return [InventoryPackets.OrganizeReply([], rejected: true, kind: request.Kind),
                ChannelTextPackets.Literal("仓库整理未完成，请靠近保管员并重新打开银行后重试。")];
        }
        if (message == InventoryRequests.OrganizeMessage) return [InventoryPackets.OrganizeReply([], rejected: true)];
        if (message is not (InventoryRequests.MoveMessage or InventoryRequests.SplitMessage or InventoryRequests.DiscardMessage))
            return [RequestFailurePackets.Failure(message)];
        InventoryAddress[] addresses;
        var frames = new List<byte[]>();
        if (message == InventoryRequests.MoveMessage)
        {
            var move = InventoryRequests.ParseMove(reader);
            frames.Add(InventoryPackets.MoveReply(move, false));
            addresses = [move.Source, move.Target];
        }
        else if (message == InventoryRequests.SplitMessage)
        {
            var split = InventoryRequests.ParseSplit(reader);
            addresses = [split.Source, split.Target];
        }
        else addresses = [InventoryRequests.ParseDiscard(reader).Source];
        foreach (var address in addresses.Distinct())
        {
            var container = current.Containers.SingleOrDefault(value => (ushort)value.Kind == address.Kind && value.GroupId == address.Group);
            if (container is null || address.Slot >= container.Capacity) continue;
            var item = current.Items.SingleOrDefault(value => value.ContainerId == container.Id && value.Slot == address.Slot);
            frames.Add(InventoryPackets.SlotUpdate(address, item, inventory.GetDefinition));
        }
        frames.Add(InventoryPackets.RejectionNotice(failure as InventoryOperationException));
        return frames.ToArray();
    }

    internal static InventorySlot Address(InventorySnapshot current, InventoryAddress address)
    {
        if (address.Kind is not (0 or 1 or 4 or 5) || address.Kind == 5 && address.Group is not (0 or 4))
            throw new InventoryOperationException(InventoryError.UnknownContainer);
        var container = current.Containers.SingleOrDefault(value => (ushort)value.Kind == address.Kind && value.GroupId == address.Group)
            ?? throw new InventoryOperationException(InventoryError.UnknownContainer);
        return new(container.Id, address.Slot);
    }

    private static SceneNpcInteractionContext? RequireBank(GameInventorySceneFacts facts, params InventoryAddress[] addresses)
    {
        if (!addresses.Any(a => a.Kind == (ushort)InventoryContainerKind.Bank || a.Kind == 5 && a.Group == 4)) return null;
        // Character bank exchanges only with ordinary bags or its own slots. Account bank,
        // equipment and bag attachments require their own capabilities.
        if (addresses.Any(a => a.Kind is not (0 or 4) && !(a.Kind == 5 && a.Group == 4)) || facts.CurrentHp == 0
            || facts.BankContext is not { } bank || !facts.NpcAuthorities.Contains(bank))
            throw new InventoryOperationException(InventoryError.UnknownContainer, "Bank requires its current nearby NPC authority.");
        return bank;
    }

    private static GameInventoryBusinessPlan WithBankAuthority(GameInventoryBusinessPlan plan, SceneNpcInteractionContext? bank)
        => bank is null ? plan : plan with { Mutation = plan.Mutation with
        { Result = plan.Mutation.Result with { SceneChange = new() { NpcAuthority = bank } } } };
}
