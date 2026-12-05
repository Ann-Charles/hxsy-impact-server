using System.Buffers.Binary;
using Impact.Server.Protocol;

internal static class AuxiliaryInventoryProtocolTests
{
    internal static Task Run()
    {
        // Independent complete empty-body fixtures match official .58 packets #26, #28, #38.
        Check(2202, 57168, [3, 0, 0, 0, 21, 0, 4, 0, 21, 0, 5, 0, 21, 0, 0, 0]);
        Check(18883, 54013,
            [1, 100, 0, 0, 0, 13, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1]);
        Check(46055, 7429, [1, 0, 0, 0, 40, 0, 0, 0]);
        var final = AuxiliaryInventoryPackets.AppendFinalAuxiliary(new PacketWriter(8383).Byte(0))
            .String(string.Empty).Build();
        // Empty ordinary-group count, one auxiliary group, then u8 ID / u16 capacity,
        // 21 zero u32 slot records and the independent zero-length final string.
        var expectedFinal = new byte[93];
        BinaryPrimitives.WriteUInt16LittleEndian(expectedFinal, 8383);
        expectedFinal[3] = 1;
        expectedFinal[5] = 21;
        if (!final.AsSpan().SequenceEqual(expectedFinal))
            throw new InvalidOperationException("Final auxiliary group ID/capacity/entry widths differ.");
        try
        {
            AuxiliaryInventoryPackets.ForRequest(42145);
        }
        catch (ArgumentOutOfRangeException)
        {
            return Task.CompletedTask;
        }
        throw new InvalidOperationException("Unrelated activation request was accepted.");
    }

    private static void Check(ushort request, ushort response, byte[] expectedBody)
    {
        var packet = AuxiliaryInventoryPackets.ForRequest(request);
        if (BinaryPrimitives.ReadUInt16LittleEndian(packet) != response
            || !packet.AsSpan(2).SequenceEqual(expectedBody))
            throw new InvalidOperationException($"Auxiliary response {response} differs from its observed empty fixture.");
    }
}
