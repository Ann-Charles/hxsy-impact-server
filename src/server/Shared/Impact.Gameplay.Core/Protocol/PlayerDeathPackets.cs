namespace Impact.Server.Protocol;

// Impact .58 game.bin SHA-256 798360b01a81bb1dd5b38d5b05488cbb6282e9ff70926ea626ad2cab46c247b4.
public static class PlayerDeathPackets
{
    public const ushort Message = 22629;

    // S22629: reader 14112D640, handler 14116D550, secondary+112 -> 14041F640.
    // Flags0 keeps the native ordinary death path and ReviveMenuUI; mask0x2 suppresses that UI.
    // The final word is a separate optional ReviveMenuUI1074 argument, not an action ID.
    public static byte[] Died(uint actorId, uint killerActorId = 0)
    {
        if (actorId == 0 || unchecked((int)actorId) < 0)
            throw new ArgumentOutOfRangeException(nameof(actorId));
        return new PacketWriter(Message).U32(actorId).U32(killerActorId).Byte(0).U16(0).Build();
    }
}
