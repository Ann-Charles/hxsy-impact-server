using Impact.Server.Domain;

namespace Impact.Server.Protocol;

// Impact .58 SHA-256 798360b01a81bb1dd5b38d5b05488cbb6282e9ff70926ea626ad2cab46c247b4.
public static class NpcInteractionPackets
{
    public const ushort InteractMessage = 27827;
    public const ushort SelectMessage = 58997;
    public const ushort DialogueMessage = 19722;
    public const ushort EnterShopMessage = 65429;
    public const ushort BuyMessage = 56923;
    public const ushort BuyCompleteMessage = 49136;

    // C27827 0x140385064; C58997 body writer 0x140385DA0.
    public static uint ReadActor(PacketReader reader) { var id = reader.U32(); reader.End(); return id; }
    public static ushort ReadSelection(PacketReader reader) { var index = reader.U16(); reader.End(); return index; }

    // Current sender 0x14039B2B0 and ordinary producer 0x140D897F0: native index/NUMBER/mode.
    public static NpcShopBuyRequest ReadBuy(PacketReader reader)
    {
        var result = new NpcShopBuyRequest(reader.U16(), reader.U16(), reader.Byte()); reader.End(); return result;
    }

    // S49136 factory 0x1410D1020, body reader 0x1411288D4 and empty writer 0x140017B60;
    // 0x14116D5F0 -> installed inventory bridge slot320 -> 0x14042E800 -> ShopWnd UI1004.
    public static byte[] BuyComplete() => new PacketWriter(BuyCompleteMessage).Build();

    // Legacy parser retained for frozen B20 checks; production ordinary purchases use ReadBuy.
    public static (ushort Field16, ushort Field18, byte Field20) ReadUnsupportedBuy(PacketReader reader)
    {
        var result = (reader.U16(), reader.U16(), reader.Byte()); reader.End(); return result;
    }

    // S19722 reader 0x140830690: header, u16 count, {u32 token,string,u16 aux}, u8 close,u32 biology.
    // Positive tokens resolve C_Dialogue; native 0x140920310 uses the packet text
    // for -1..-9, except -3. Full dialogue markup belongs in the header, not a label.
    public static byte[] Dialogue(uint biologyId, uint dialogueId, IReadOnlyList<NpcDialogueOption> options)
    {
        if (options.Count > 30) throw new ArgumentOutOfRangeException(nameof(options));
        var writer = new PacketWriter(DialogueMessage).U32(dialogueId).U16((ushort)options.Count);
        foreach (var option in options) writer.U32(option.MenuDialogueId).String(option.MenuText).U16(0);
        return writer.Byte(0).U32(biologyId).Build();
    }

    // Consumer 0x140407FA0 explicitly closes on header=-1, empty menu and close=1.
    public static byte[] CloseDialogue() => new PacketWriter(DialogueMessage)
        .U32(uint.MaxValue).U16(0).Byte(1).U32(0).Build();

    // S65429 reader 0x1411314D0; 0x14116D520 -> 0x14042F730 opens native ShopWnd.
    // Current ShopWnd UI203 stores the raw word; 0x140D90596 sign-extends it
    // as an added percentage only in the item native+484==5 price branch.
    // Zero preserves that branch's base display price; it does not zero it.
    public static byte[] EnterShop(uint biologyId, NpcDialogueOption option)
    {
        if (option.Kind != NpcDialogueActionKind.Shop || option.StoreId == 0
            || option.ShopType is not ("item_shop" or "equipment_shop"))
            throw new ArgumentOutOfRangeException(nameof(option));
        return new PacketWriter(EnterShopMessage).U32(biologyId).U16(option.StoreId).U16(0)
            .String(option.ShopType).Build();
    }
}
