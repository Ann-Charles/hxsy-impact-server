using Impact.Server.Domain;

namespace Impact.Server.Protocol;

public static class CardCollectionPackets
{
    public const ushort EditMessage = 0x08bd;
    public const ushort InitialMessage = 0x6493;
    public const ushort LocationMessage = 0x1221;

    public static byte[] Update(OwnedCard card, int location, bool acquired)
    {
        if (card.InstanceId is 0 or > int.MaxValue || card.TemplateId == 0 || card.Level == 0 || card.Experience < 0
            || location < 0 || location >= 1 << (AccountCardCollection.DeckCount * AccountCardCollection.CardsPerDeck))
            throw new InvalidDataException("card-update-record-invalid");
        var writer = new PacketWriter(LocationMessage).U16(acquired ? (ushort)0 : (ushort)1);
        Write(writer, card, location); return writer.U16(0).Build();
    }

    // .63 registration1411614BD, serializer140386240. Even the bool is u32.
    public static CardDeckEdit ReadEdit(PacketReader reader)
    {
        var swap = reader.U32(); var template = reader.U32(); var position = unchecked((int)reader.U32());
        if (swap > 1) throw new InvalidDataException("card-deck-swap-flag-invalid");
        var other = swap == 1 ? reader.U32() : 0; var otherPosition = swap == 1 ? unchecked((int)reader.U32()) : 0;
        reader.End(); return new(swap == 1, template, position, other, otherPosition);
    }

    // .63 reader14113D2D0: one shared u16 count, interleaved36-byte records.
    // Initial adds collection entries/points; never use it as a repeatable reset.
    public static byte[] Initial(AccountCardCollection collection)
    {
        collection.Validate();
        if (collection.Cards.Count > (ushort.MaxValue - 4) / 36) throw new InvalidDataException("card-initial-frame-too-large");
        var locations = collection.Locations();
        var writer = new PacketWriter(InitialMessage).U16(checked((ushort)collection.Cards.Count));
        foreach (var card in collection.Cards.OrderBy(card => card.InstanceId)) Write(writer, card, locations[card.TemplateId]);
        return writer.Build();
    }

    public static byte[][] InitialFrames(AccountCardCollection collection)
    {
        collection.Validate();
        if (collection.Cards.Count == 0) return [Initial(collection)];
        var locations = collection.Locations(); var frames = new List<byte[]>();
        foreach (var chunk in collection.Cards.OrderBy(card => card.InstanceId).Chunk((ushort.MaxValue - 4) / 36))
        {
            var writer = new PacketWriter(InitialMessage).U16(checked((ushort)chunk.Length));
            foreach (var card in chunk) Write(writer, card, locations[card.TemplateId]);
            frames.Add(writer.Build());
        }
        return frames.ToArray();
    }

    private static void Write(PacketWriter writer, OwnedCard card, int location)
    {
        writer.U32(unchecked((uint)location)).U32(card.InstanceId).U32(card.TemplateId).U16(0)
            .U32((uint)card.Experience).U32((uint)((ulong)card.Experience >> 32)).U16(card.Level)
            .U32(card.Upgrade).U32(card.AttackUpgrade).U32(card.HealthUpgrade);
    }
}
