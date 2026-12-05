using Impact.Server.Protocol;

internal static class TargetSelectionProtocolTests
{
    public static Task Run()
    {
        // Independent little-endian fixture keeps a biology ID's signed-negative bit pattern.
        byte[] body = [0xDD, 0xCC, 0xBB, 0xAA];
        var report = TargetSelectionRequests.Parse(body);
        Require(report.TargetActorId == 0xAABBCCDD && !report.ClearsSelection,
            "Target selection narrowed or rejected the signed-negative actor identity.");
        var reader = new PacketReader(body);
        Require(TargetSelectionRequests.Parse(reader) == report && reader.Remaining == 0,
            "The target selection reader must consume the exact four-byte body.");
        Require(TargetSelectionRequests.SelectionMessage == 18447, "Target selection message ID differs.");

        var cleared = TargetSelectionRequests.Parse(new byte[4]);
        Require(cleared.TargetActorId == 0 && cleared.ClearsSelection,
            "Zero must remain a selection-clear report rather than a fabricated actor.");
        Require(TargetSelectionRequests.Parse([0x78, 0x56, 0x34, 0x12]).TargetActorId == 0x12345678,
            "Positive actor IDs must use the same full-width field.");
        for (var end = 0; end < body.Length; end++)
            Expect<InvalidDataException>(() => TargetSelectionRequests.Parse(body[..end]));
        Expect<InvalidDataException>(() => TargetSelectionRequests.Parse([.. body, 0]));
        return Task.CompletedTask;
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
