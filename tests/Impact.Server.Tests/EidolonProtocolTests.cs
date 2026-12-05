using Impact.Server.Protocol;

internal static class EidolonProtocolTests
{
    public static Task Run()
    {
        Require(EidolonRequests.SpaceMessage == 13189 && EidolonRequests.GenericMessage == 57211 &&
            EidolonRequests.ChoiceMessage == 52390 && EidolonRequests.CloseMessage == 12176 &&
            EidolonRequests.GenericCloseMessage == 26951, "Eidolon request identity changed.");
        var space = EidolonRequests.ParseSpace(new([3, 0, 1, 0]));
        Require(space is { TeamSlot: 3, Operation: 1 }, "Space request word order changed.");
        // Current C33936 writer140388AF0: slot/op/target/mode/status;
        // modes0/1 change auto selection, mode2 requests an actual cast.
        byte[] command = [3, 0, 103, 0, 0x78, 0x56, 0x34, 0x12, 2, 0, 0, 0, 1];
        Require(EidolonRequests.CommandMessage == 33936 && EidolonRequests.ParseCommand(new(command)) is
            { TeamSlot: 3, Operation: 103, TargetActorId: 0x12345678, Mode: 2, ClaimedStatus: 1 },
            "Partner command current serializer layout changed.");
        for (var count = 0; count < command.Length; count++)
            ExpectInvalid(() => EidolonRequests.ParseCommand(new(command[..count])));
        ExpectInvalid(() => EidolonRequests.ParseCommand(new([.. command, 0])));
        // Current S3098 reader141138AC0: u16/u32/u8/u8. Positive
        // first byte selects partner namespace3; player S3857 is different.
        Require(SkillCooldownPackets.PartnerUpdate(41253, 123).SequenceEqual(new byte[]
            { 0x1A, 0x0C, 0x25, 0xA1, 123, 0, 0, 0, 1, 1 }), "Partner cooldown namespace or field widths changed.");
        // Independent current-reader fixtures: bool/u16/u32 and u16/u16/u32/string.
        Require(EidolonPackets.State(true, 3, 0x12345678).SequenceEqual(new byte[]
            { 0x2A, 0x02, 1, 3, 0, 0x78, 0x56, 0x34, 0x12 }), "S554 current state shape changed.");
        Require(EidolonPackets.State(false, 2).SequenceEqual(new byte[]
            { 0x2A, 0x02, 0, 2, 0, 0, 0, 0, 0 }), "Recall must clear the active flag and retain its slot.");
        Require(EidolonPackets.Status(2, true).SequenceEqual(new byte[]
            { 0x92, 0x0B, 2, 0, 3, 0, 1, 0, 0, 0, 0, 0 }), "S2962 status selector or empty string changed.");
        // Independent serializer fixture: operation116, three params, four word vectors, two dword vectors.
        byte[] generic = [116,
            0,
            0,
            0,
            0,
            0,
            0x34,
            0x12,
            0x78,
            0x56,
            0,
            0,
            1,
            0,
            3,
            0,
            0,
            0,
            0,
            0,
            1,
            0,
            0xEF,
            0xBE,
            0xAD,
            0xDE,
            0,
            0];
        var parsed = EidolonRequests.ParseGeneric(new(generic));
        Require(parsed.Operation == 116 && parsed.Parameter0 == 0 && parsed.Parameter1 == 0x1234 && parsed.Parameter2 == 0x5678 &&
            parsed.WordVectors.Count == 4 && parsed.WordVectors[1].SequenceEqual(new ushort[] { 3 }) &&
            parsed.DwordVectors[0].SequenceEqual(new uint[] { 0xDEADBEEF }) && parsed.DwordVectors[1].Length == 0,
            "Generic-operation counts, widths or opaque fields changed.");
        for (var count = 0; count < generic.Length; count++)
            ExpectInvalid(() => EidolonRequests.ParseGeneric(new(generic[..count])));
        ExpectInvalid(() => EidolonRequests.ParseGeneric(new([.. generic, 0])));
        ExpectInvalid(() => EidolonRequests.ParseSpace(new([3, 0, 1])));
        ExpectInvalid(() => EidolonRequests.ParseSpace(new([3, 0, 1, 0, 0])));
        // Preserve unknown values for logging; do not infer boolean, command or partner ID semantics.
        Require(EidolonRequests.ParseWord(new([0xFF, 0xFF])) == ushort.MaxValue, "Generic word request narrowed an opaque field.");
        Require(EidolonRequests.Describe(12176, new([])) == "close", "Empty close request gained a body.");
        ExpectInvalid(() => EidolonRequests.Describe(12176, new([0])));
        return Task.CompletedTask;
    }
    private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    private static void ExpectInvalid(Action action)
    {
        try { action(); } catch (InvalidDataException) { return; }
        throw new InvalidOperationException("Malformed eidolon request was accepted.");
    }
}
