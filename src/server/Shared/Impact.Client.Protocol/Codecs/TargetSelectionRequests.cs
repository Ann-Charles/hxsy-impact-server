namespace Impact.Server.Protocol;

public readonly record struct TargetSelectionReport(uint TargetActorId)
{
    public bool ClearsSelection => TargetActorId == 0;
}

public static class TargetSelectionRequests
{
    public const ushort SelectionMessage = 18447;

    // Impact .58 sender 0x1403AE8B0 reports the selected actor as one DWORD.
    // Zero clears selection. Signed-negative biology instance IDs retain all 32 bits.
    // This reports selection; it does not request a skill or require an action-failure reply.
    public static TargetSelectionReport Parse(PacketReader reader)
    {
        var report = new TargetSelectionReport(reader.U32());
        reader.End();
        return report;
    }

    public static TargetSelectionReport Parse(byte[] body) => Parse(new PacketReader(body));
}
