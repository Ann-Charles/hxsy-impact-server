namespace Impact.Server.Protocol;

// .58 cache query 0x14107B8B0: count budget, cached tail cursor, cached head cursor.
// Cursors are local delivery keys; never use them to select an account or log their contents.
public readonly record struct ItemMallReceivableRequest(ushort Field, string TailCursor = "", string HeadCursor = "");
public readonly record struct ItemMallCatalogRequest(ushort CurrentVersion);
public readonly record struct ItemMallPurchaseRequest(ushort Category, ushort Position, ushort Quantity,
    ushort Version, bool HasGiftFields = false);

// Impact 18.0.1.58, SHA-256 21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2.
public static class ItemMallRequests
{
    public const ushort ReceivableListMessage = 7200;
    public const ushort BalanceMessage = 1844;
    public const ushort CatalogMessage = 54370;
    public const ushort PurchaseMessage = 25463;
    public const ushort ClaimMessage = 43615;

    // .58 0x1403854B0: category, position, quantity, catalog version, three strings.
    // Gift contents are deliberately not retained or logged; local purchases are self-only.
    public static ItemMallPurchaseRequest ParsePurchase(PacketReader reader)
    {
        var category = reader.U16();
        var position = reader.U16();
        var quantity = reader.U16();
        var version = reader.U16();
        var gift = reader.String().Length != 0;
        gift |= reader.String().Length != 0;
        gift |= reader.String().Length != 0;
        reader.End();
        return new(category, position, quantity, version, gift);
    }

    // .58 0x140385064 -> 0x14038C690: the opaque local delivery ID is a DWORD.
    public static uint ParseClaim(PacketReader reader)
    {
        var id = reader.U32();
        reader.End();
        return id;
    }

    // .58 sender 0x14038C5A0 / serializer 0x140390A70: World balance query has no fields.
    public static void ParseBalance(PacketReader reader) => reader.End();

    // .58 main open path 0x14072F640 obtains the current cached catalog version.
    public static ItemMallCatalogRequest ParseCatalog(PacketReader reader)
    {
        var version = reader.U16();
        reader.End();
        return new(version);
    }

    public static ItemMallCatalogRequest ParseCatalog(byte[] body) => ParseCatalog(new PacketReader(body));

    // .58 field writer 0x140452100: u16, u16-length UTF-8 string, u16-length UTF-8 string.
    public static ItemMallReceivableRequest ParseReceivableList(PacketReader reader)
    {
        var field = reader.U16();
        var tail = reader.String();
        var head = reader.String();
        reader.End();
        return new(field, tail, head);
    }

    // The byte-array overload accepts the message body without its u16 message ID.
    public static ItemMallReceivableRequest ParseReceivableList(byte[] body) =>
        ParseReceivableList(new PacketReader(body));
}
