using Impact.Server.Domain;

namespace Impact.Server.Protocol;

// Complete, reassembled S362 only. Fragment envelopes and incomplete batches are rejected.
public static class ItemMallCatalogImport
{
    public static ItemMallCatalog Parse(byte[] payload)
    {
        if (payload.Length > 4_000_000) throw new InvalidDataException("Mall capture exceeds import limit.");
        var reader = new PacketReader(payload);
        if (reader.U16() != ItemMallPackets.CatalogMessage) throw new InvalidDataException("Expected complete S362.");
        var version = reader.U16();
        _ = reader.U32(); // Snapshot metadata is archived, not copied into account runtime state.
        var count = reader.U16();
        var products = new List<ItemMallProduct>();
        for (var i = 0; i < count; i++)
        {
            var category = reader.U16(); var position = reader.U16(); var template = reader.U32();
            var quantity = reader.U16(); var price = reader.U32(); var discount = reader.U32();
            var limit = reader.U16(); var low = reader.U32(); var high = reader.U32(); var raw28 = reader.U32();
            var text32 = reader.String(); var text34 = reader.String(); var raw36 = reader.U32();
            var level = reader.U16(); var page = reader.U16(); var flags = reader.U16(); var mask = reader.U16();
            var days = reader.U16(); var reserved = reader.U16();
            products.Add(new(category, position, template, quantity, price, level, page, mask)
            {
                DiscountPriceRaw = discount,
                LimitRaw = limit,
                Field20Raw = low | ((ulong)high << 32),
                Field28Raw = raw28,
                Text32Raw = text32,
                Text34Raw = text34,
                Field36Raw = raw36,
                FlagsRaw = flags,
                DaysRaw = days,
                ReservedRaw = reserved,
                // GP/LP ledgers and captured promotion/time restrictions require their own confirmed transactions.
                Purchasable = category / 100 == 1 && discount == 0 && limit == 0 && days == 0 && flags == 0
            });
        }
        _ = reader.String();
        if (reader.Byte() != 1) throw new InvalidDataException("Incomplete S362 catalog.");
        reader.End();
        return new(version, products);
    }
}
