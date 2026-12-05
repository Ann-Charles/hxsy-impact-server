namespace Impact.Server.Domain;

// Impact game.bin18.0.1.58 / SHA25621b311448cd9...:
// 140356D40 maps ordinary type7..27 to family1..21; 1414CBCE0
// supplies that family's first ordinary action. Later families are not linear.
public static class CurrentMainWeaponActions
{
    private static readonly int[] OrdinaryActions =
    [
        1120,
        1220,
        1320,
        1420,
        1520,
        1620,
        1720,
        1820,
        1920,
        7002,
        7102,
        7202,
        7302,
        7402,
        7502,
        7602,
        7702,
        7802,
        7902,
        4701,
        8301
    ];

    public static uint ClassMask(int itemType) => itemType is >= 7 and <= 27
        ? 1u << (itemType - 7) : 0;

    public static int OrdinaryActionId(int itemType) => itemType is >= 7 and <= 27
        ? OrdinaryActions[itemType - 7] : 0;
}
