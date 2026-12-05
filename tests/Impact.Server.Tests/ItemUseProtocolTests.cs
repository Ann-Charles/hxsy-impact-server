using Impact.Server.Domain;
using Impact.Server.Protocol;

internal static class ItemUseProtocolTests
{
    public static Task Run()
    {
        Require(ItemUseRequests.NormalMessage == 21783 && ItemUseRequests.BatchMessage == 5016,
            "Ordinary and quantity-selection use requests must retain their separate IDs.");

        // Independent .58 140387280 fixture: kind/group/slot, target/template, string, three u16.
        // The string contains the UTF-8 character 中; all values are synthetic.
        byte[] normalBody = [
            0,
            0,
            9,
            0,
            7,
            0,
            0xEF,
            0xBE,
            0xFE,
            0xCA,
            0x26,
            0x29,
            0,
            0,
            3,
            0,
            0xE4,
            0xB8,
            0xAD,
            0x11,
            0x11,
            0x22,
            0x22,
            0x33,
            0x33
        ];
        var normal = ItemUseRequests.ParseNormal(normalBody);
        Require(normal == new ItemUseRequest(new(0, 9, 7), 0xCAFEBEEF, 10534, "中", 0x1111, 0x2222, 0x3333),
            "Ordinary use narrowed a target, shifted its string or discarded opaque tail words.");
        var normalReader = new PacketReader(normalBody);
        Require(ItemUseRequests.ParseNormal(normalReader) == normal && normalReader.Remaining == 0,
            "Ordinary use did not consume exactly its body.");
        RejectTruncation(normalBody, body => ItemUseRequests.ParseNormal(body));
        Expect<InvalidDataException>(() => ItemUseRequests.ParseNormal([.. normalBody, 0]));

        // An empty-string ordinary request is exactly 22 body bytes, with no quantity word.
        byte[] ordinaryBody = [
            0,
            0,
            9,
            0,
            7,
            0,
            0,
            0,
            0,
            0,
            0x26,
            0x29,
            0,
            0,
            0,
            0,
            0,
            0,
            0,
            0,
            0,
            0
        ];
        var ordinary = ItemUseRequests.ParseNormal(ordinaryBody);
        Require(ordinary.TargetActorId == 0 && ordinary.Parameter.Length == 0
            && ordinary.Field56 == 0 && ordinary.Field58 == 0 && ordinary.Field60 == 0,
            "The ordinary self-use baseline was reinterpreted as a batch request.");

        // Independent .58 140387DC0 fixture: quantity is a full DWORD, followed by the string.
        byte[] batchBody = [
            0,
            0,
            9,
            0,
            7,
            0,
            0x78,
            0x56,
            0x34,
            0x12,
            0x26,
            0x29,
            0,
            0,
            0xFF,
            0xFF,
            0xFF,
            0xFF,
            1,
            0,
            0x41
        ];
        var batch = ItemUseRequests.ParseBatch(batchBody);
        Require(batch == new ItemBatchUseRequest(new(0, 9, 7), 0x12345678, 10534, uint.MaxValue, "A"),
            "Batch use quantity or opaque field was narrowed or shifted.");
        var batchReader = new PacketReader(batchBody);
        Require(ItemUseRequests.ParseBatch(batchReader) == batch && batchReader.Remaining == 0,
            "Batch use did not consume exactly its body.");
        RejectTruncation(batchBody, body => ItemUseRequests.ParseBatch(body));
        Expect<InvalidDataException>(() => ItemUseRequests.ParseBatch([.. batchBody, 0]));
        var zeroQuantity = batchBody.ToArray();
        Array.Clear(zeroQuantity, 14, 4);
        Require(ItemUseRequests.ParseBatch(zeroQuantity).Quantity == 0,
            "Parsing must preserve invalid zero quantity for authoritative rejection, not replace it with one.");

        ItemDefinition? Resolve(uint id) => id == 10534 ? new(id, 999, 0, null, null, "Synthetic potion") : null;
        var item = new InventoryItem(100, 7, 12, 7, 10534, 2, BindFlags: 0x18);
        var after = new PacketReader(ItemUsePackets.SlotState(ordinary.Source, item, Resolve));
        Require(after.U16() == 17962 && after.U16() == 0 && after.U16() == 9 && after.U16() == 7,
            "Committed use must update the real wire address, independent of internal ContainerId.");
        Require(after.U32() == 10534 && after.U16() == 2 && after.U16() == 0
            && after.String() == "" && after.Byte() == 0x18,
            "Authoritative use quantity or item identity differs from the committed slot.");
        Require(after.Raw(7).SequenceEqual(new byte[] { 1, 0, 0, 0x40, 0, 0, 0 })
            && after.U32() == uint.MaxValue && after.U16() == 1,
            "Use state lost the mandatory local item defaults.");
        after.End();
        Require(ItemUsePackets.Resynchronize(ordinary, item, Resolve).SequenceEqual(
            InventoryPackets.SlotUpdate(ordinary.Source, item, Resolve)),
            "Rejected use must resynchronize state without inventing a success ACK.");
        var empty = new PacketReader(ItemUsePackets.Resynchronize(batch, null, Resolve));
        Require(empty.U16() == 17962 && empty.U16() == 0 && empty.U16() == 9 && empty.U16() == 7
            && empty.U32() == 0, "Exhausted or absent items require the exact four-byte empty item record.");
        empty.End();
        return Task.CompletedTask;
    }

    private static void RejectTruncation(byte[] fixture, Func<byte[], object> parse)
    {
        for (var end = 0; end < fixture.Length; end++)
        {
            var truncated = fixture[..end];
            Expect<InvalidDataException>(() => parse(truncated));
        }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static void Expect<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T) { return; }
        throw new InvalidOperationException($"Expected {typeof(T).Name}.");
    }
}
