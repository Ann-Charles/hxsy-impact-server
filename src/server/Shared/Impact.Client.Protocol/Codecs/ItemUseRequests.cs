namespace Impact.Server.Protocol;

// Impact 18.0.1.58, SHA-256 21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2.
public sealed record ItemUseRequest(
    InventoryAddress Source,
    uint TargetActorId,
    uint TemplateId,
    string Parameter,
    ushort Field56,
    ushort Field58,
    ushort Field60);

public sealed record ItemBatchUseRequest(
    InventoryAddress Source,
    uint Field16,
    uint TemplateId,
    uint Quantity,
    string Parameter);

public static class ItemUseRequests
{
    public const ushort NormalMessage = 21783;
    public const ushort BatchMessage = 5016;

    // .58 serializer 140394BB0 / writer 140387280 / sender 1403B1030.
    // The ordinary right-click path 1404BFD30 uses an empty string and three zero tail words.
    // Targetmode3 inventory confirmation140C51F40/140C6F280 uses a zero actor and
    // Field56/58/60 = target kind/slot/group; these words are qualified by its business owner.
    // Its target is the selected actor, except definition target-mode 1/2 explicitly sends zero.
    // This message has no quantity field; authoritative single-item consumption is a local policy.
    public static ItemUseRequest ParseNormal(PacketReader reader)
    {
        var source = new InventoryAddress(reader.U16(), reader.U16(), reader.U16());
        var target = reader.U32();
        var template = reader.U32();
        var parameter = reader.String();
        var field56 = reader.U16();
        var field58 = reader.U16();
        var field60 = reader.U16();
        reader.End();
        return new(source, target, template, parameter, field56, field58, field60);
    }

    // .58 serializer 140396030 / writer 140387DC0 / sender 1403A61A0.
    // 1404C0C40's quantity-selection path feeds a positive quantity into object+24.
    // 1404C0C40 explicitly clears Field16 for definition target mode1/2. That zero-context
    // self-use branch is the supported quantity path; other contexts stay opaque.
    // Type104 selector accept140A8A3F0 additionally sends "itemId,propertyId"
    // through1404C0C40. The host admits it only for a qualified selector plan;
    // empty-parameter families retain SupportedBatchContext below.
    public static ItemBatchUseRequest ParseBatch(PacketReader reader)
    {
        var source = new InventoryAddress(reader.U16(), reader.U16(), reader.U16());
        var field16 = reader.U32();
        var template = reader.U32();
        var quantity = reader.U32();
        var parameter = reader.String();
        reader.End();
        return new(source, field16, template, quantity, parameter);
    }

    // These overloads accept only the body, after the two-byte message ID has been consumed.
    public static ItemUseRequest ParseNormal(byte[] body) => ParseNormal(new PacketReader(body));
    public static ItemBatchUseRequest ParseBatch(byte[] body) => ParseBatch(new PacketReader(body));

    // Qualification still belongs to the catalog/store, including type, effect family and quantity.
    public static bool SupportedBatchContext(ItemBatchUseRequest request) =>
        request.Field16 == 0 && request.Parameter.Length == 0;
}
