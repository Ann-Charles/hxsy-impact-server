namespace Impact.Server.Protocol;

// Current Zone720 / S30580, u16 key followed by the low/high halves of an absolute u64
// balance. The ledger and business transaction are independent of this common codec.
public static class CurrencyPackets
{
    public const ushort BalanceMessage = 30580;
    public static byte[] Balance(ushort key, ulong balance) => new PacketWriter(BalanceMessage)
        .U16(key).U32((uint)(balance & uint.MaxValue)).U32((uint)(balance >> 32)).Build();
}
