namespace Impact.Server.Protocol;

// Impact .58 14039FCC0 -> 14107EB40 -> 14114EED0; no transaction ID on wire.
public sealed record TreasureIndexExchangeRequest(uint EntryId, uint Count);

public static class TreasureIndexRequests
{
    public const ushort ExchangeMessage = 33329;

    public static TreasureIndexExchangeRequest Read(PacketReader reader)
    {
        var result = new TreasureIndexExchangeRequest(reader.U32(), reader.U32());
        reader.End();
        if (result.EntryId == 0 || result.Count == 0)
            throw new InvalidDataException("treasure-index-invalid-request");
        return result;
    }
}
