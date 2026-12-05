namespace Impact.Server.Protocol;

public static class SessionExitPackets
{
    public const ushort CountdownMessage = 41293;
    public const ushort CancellationMessage = 23117;
    public const ushort WorldTransitionMessage = 23181;

    // .58 0x14108F750 reads one u16; dispatcher 0x14116D880 starts the native
    // LogoutWnd mode0 countdown. The consumer does not inspect this field.
    public static byte[] Countdown() => new PacketWriter(CountdownMessage).U16(0).Build();

    // .58 0x14116D850 -> 0x140412B90 clears local pending and hides LogoutWnd.
    // The native payload reader 0x140321CBC has no body.
    public static byte[] Cancellation() => new PacketWriter(CancellationMessage).Build();

    // .58 reader 0x141190670: u16/u32/u16/u16/u16. The zero +42 branch in
    // 0x1404188A0 clears the in-world UI/scene and closes the old Zone transport.
    // Character +36 is unused in this branch; the subsequent S60647 supplies it.
    public static byte[] WorldSelectionTransition(ushort worldId, ushort mapId) =>
        new PacketWriter(WorldTransitionMessage).U16(worldId).U32(0).U16(mapId).U16(0).U16(0).Build();

    // .58 1404188A0 nonzero+42 retains migration UI, loads map and sets
    // auto-selection. Fresh S60647 completion140418DF0 selects the retained
    // character and obtains a new authenticated Zone ticket on the same World.
    public static byte[] WorldMapTransition(ushort worldId, uint characterId, ushort mapId) =>
        new PacketWriter(WorldTransitionMessage).U16(worldId).U32(characterId).U16(mapId).U16(1).U16(0).Build();
}
