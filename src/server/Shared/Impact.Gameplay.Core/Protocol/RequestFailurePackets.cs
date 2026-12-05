namespace Impact.Server.Protocol;

// Impact 18.0.1.58 / SHA-256 798360b01a81bb1dd5b38d5b05488cbb6282e9ff70926ea626ad2cab46c247b4.
public static class RequestFailurePackets
{
    public const ushort FailureMessage = 1978;

    // Reader 0x141129850: u32 request ID and u32 context (10 bytes including ID).
    // Context is request-specific: it is not a universal error code. For 51826 the cleanup ignores it.
    public static byte[] Failure(uint requestId, uint context = 0) =>
        new PacketWriter(FailureMessage).U32(requestId).U32(context).Build();
}
