namespace Impact.Server.Protocol;

// Impact .58 game.bin SHA-256 798360b01a81bb1dd5b38d5b05488cbb6282e9ff70926ea626ad2cab46c247b4.
public static class BiologyDeathPackets
{
    public const uint DeadActorFlag = 1;

    // S63709 -> 14040CD40 -> Biology+144(14045D8C0) -> 1403EC350
    // -> ActionManager+48(140471E20). A mask1 rising edge selects native
    // death action through ordinary manager+208(140518090): 201 or 202.
    // HP0 alone only updates the attribute cache and never enters this path.
    // Current local biology spawns use flags0 and opaque trailing byte0.
    public static byte[] Died(uint actorId, uint previousActorFlags = 0)
    {
        if (unchecked((int)actorId) >= 0)
            throw new ArgumentOutOfRangeException(nameof(actorId));
        return ActorStatePackets.ControlFlags(actorId, previousActorFlags | DeadActorFlag, field4: 0);
    }
}
