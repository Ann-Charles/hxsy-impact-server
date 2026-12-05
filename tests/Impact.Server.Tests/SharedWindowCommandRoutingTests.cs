using System.Buffers.Binary;
using Impact.Map.Runtime;
using Impact.Server.Protocol;

internal static class SharedWindowCommandRoutingTests
{
    internal static Task Run()
    {
        var claim = Window(NewbieBenefitPackets.ClaimOperation,
            new PacketWriter(0).U16(1).U32(7).Build()[2..]);
        Require(SharedWindowCommandPackets.TryGetOperation(claim, out var operation)
            && operation == NewbieBenefitPackets.ClaimOperation
            && NewbieBenefitPackets.IsClaim(claim) && MapGameBusinessMessages.Contains(claim),
            "The actual supported inner claim operation lost its common business route.");
        Require(NewbieBenefitPackets.ReadClaim(new(claim[2..])).SequenceEqual(new uint[] { 7 }),
            "Shared envelope qualification changed the native claim payload layout.");

        var wash = Window(15, new PacketWriter(0).U16(1).U16(2).U16(3).U16(4).Build()[2..]);
        var choice = Window(17, new PacketWriter(0).U16(35).U16(2).Byte(1).Build()[2..]);
        var preset = Window(26, new PacketWriter(0).U16(4).Build()[2..]);
        foreach (var command in new[] { wash, choice, preset })
        {
            Require(MapGameBusinessMessages.Contains(command) && !NewbieBenefitPackets.IsClaim(command)
                && !MapBusinessSourcePolicy.IsAssetObservation(command), "Fashion command lost its reserved business route.");
        }
        Require(FashionAbilityPackets.ReadCommand(new(wash[2..])).Wash == new FashionWashRequest(1, 2, 3, 4)
            && FashionAbilityPackets.ReadCommand(new(choice[2..])).Choice == new FashionChoiceRequest(35, 2, true)
            && FashionAbilityPackets.ReadCommand(new(preset[2..])).Preset == 4, "Fashion native command fields changed.");
        Refused(() => FashionAbilityPackets.ReadCommand(new(Window(15, new byte[7])[2..])));
        Refused(() => FashionAbilityPackets.ReadCommand(new(Window(17, new byte[5])[2..])));
        Refused(() => FashionAbilityPackets.ReadCommand(new(Window(26, new byte[3])[2..])));

        foreach (var unsupported in new[] { Window(16, []), Window(999, []) })
        {
            Require(SharedWindowCommandPackets.TryGetOperation(unsupported, out _),
                "A valid unsupported operation became an envelope format error.");
            Require(!NewbieBenefitPackets.IsClaim(unsupported) && !MapGameBusinessMessages.Contains(unsupported),
                "An unmigrated shared-window operation was routed as a benefit claim.");
        }
        Require(MapGameBusinessMessages.Contains(NewbieBenefitPackets.Request),
            "The declaration-level shared message surface changed.");
        Require(MapGameBusinessMessages.Contains(new PacketWriter(HotbarPackets.UpdateMessage)
            .U16(0).U16(0).Raw(Enumerable.Repeat(byte.MaxValue, sizeof(ulong)).ToArray()).Build()),
            "The independent hotbar native capability changed.");
        Require(!MapGameBusinessMessages.Contains(new PacketWriter(ushort.MaxValue).Build()),
            "Unknown native messages gained a business capability.");

        var mismatch = claim.ToArray();
        BinaryPrimitives.WriteUInt32LittleEndian(mismatch.AsSpan(2), checked((uint)mismatch.Length));
        foreach (var malformed in new[]
        {
            new PacketWriter(SharedWindowCommandPackets.RequestMessage).Build(),
            new PacketWriter(SharedWindowCommandPackets.RequestMessage).U32(3).Raw(new byte[3]).Build(),
            new PacketWriter(SharedWindowCommandPackets.RequestMessage)
                .U32(SharedWindowCommandPackets.MaximumPayloadBytes + 1)
                .Raw(new byte[SharedWindowCommandPackets.MaximumPayloadBytes + 1]).Build(),
            mismatch, claim.Concat(new byte[] { 0 }).ToArray()
        })
        {
            Require(!SharedWindowCommandPackets.TryGetOperation(malformed, out _),
                "Diagnostic operation inspection accepted a malformed envelope.");
            Refused(() => SharedWindowCommandPackets.ReadOperation(malformed));
            Refused(() => MapGameBusinessMessages.Contains(malformed));
        }
        Console.WriteLine("Shared native window envelope, inner-operation ownership and bounded malformed rejection passed.");
        return Task.CompletedTask;
    }

    private static byte[] Window(uint operation, byte[] body)
    {
        var inner = new PacketWriter(0).U32(operation).Raw(body).Build()[2..];
        return new PacketWriter(SharedWindowCommandPackets.RequestMessage)
            .U32(checked((uint)inner.Length)).Raw(inner).Build();
    }

    private static void Refused(Action action)
    {
        try { action(); }
        catch (InvalidDataException) { return; }
        throw new InvalidOperationException("Malformed shared-window envelope was not refused.");
    }

    private static void Require(bool value, string message)
    { if (!value) throw new InvalidOperationException(message); }
}
