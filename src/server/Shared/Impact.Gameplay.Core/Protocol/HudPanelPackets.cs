namespace Impact.Server.Protocol;

// Impact .63 ChangePanelWnd (0x1403ab020 -> 0x14035d130 -> C12144; S36235 -> 0x14042c280).
// Official .58 init sends S36235 mode 2 and mode 0 with (1, 0) to populate PlayerData+0xf30;
// mode 1 sets PlayerData+0xc8a (HudPanelId), refreshes HUD, and emits UI events 0x3ec / 0x4b9.
public static class HudPanelPackets
{
    public const ushort RequestMessage = 12144;
    public const ushort StateMessage = 36235;

    public static (uint Mode, ushort PanelId) ReadRequest(PacketReader reader)
    {
        var mode = reader.U32();
        var panelId = reader.U32();
        reader.End();
        if (mode > 1 || panelId > ushort.MaxValue)
            throw new InvalidDataException($"hud-panel/invalid-request/mode={mode}/panel={panelId}");
        return (mode, (ushort)panelId);
    }

    public static byte[] ListSnapshot(uint actorId, uint mode, IReadOnlyList<ushort> unlockedPanels)
    {
        if (actorId == 0) throw new ArgumentOutOfRangeException(nameof(actorId));
        if (mode is not (0 or 2)) throw new ArgumentOutOfRangeException(nameof(mode));
        var ordered = unlockedPanels.Where(id => id != 0).Distinct().OrderBy(id => id).ToArray();
        var writer = new PacketWriter(StateMessage).U32(actorId).U32(mode).U16(checked((ushort)ordered.Length));
        foreach (var panelId in ordered) writer.U16(panelId).U32(0);
        return writer.Build();
    }

    public static byte[] ActiveChanged(uint actorId, ushort panelId)
    {
        if (actorId == 0) throw new ArgumentOutOfRangeException(nameof(actorId));
        if (panelId == 0) throw new ArgumentOutOfRangeException(nameof(panelId));
        return new PacketWriter(StateMessage).U32(actorId).U32(1).U16(1).U16(panelId).U32(0).Build();
    }
}
