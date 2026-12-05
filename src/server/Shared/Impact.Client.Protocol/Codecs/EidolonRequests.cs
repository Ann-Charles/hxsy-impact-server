namespace Impact.Server.Protocol;

public sealed record EidolonSpaceRequest(ushort TeamSlot, ushort Operation);
public sealed record EidolonStanceRequest(ushort Operation, ushort TeamSlot);
public sealed record EidolonCommandRequest(ushort TeamSlot, ushort Operation, uint TargetActorId,
    uint Mode, byte ClaimedStatus);
public sealed record EidolonGenericRequest(uint Operation, ushort Parameter0, ushort Parameter1, ushort Parameter2,
    IReadOnlyList<ushort[]> WordVectors, IReadOnlyList<uint[]> DwordVectors);

// Impact .58 / 21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2.
// Raw layout confirmed. Space 0=idle/1=call is the V15 candidate mapped to
// current .58 status1/2 button behavior; it is not an official server algorithm claim.
public static class EidolonRequests
{
    public const ushort SpaceMessage = 13189;
    // Zone148, current sender1403AC2B0 / writer140388AF0. Kept separate
    // from asset requests: this command belongs to the Map actor clock.
    public const ushort CommandMessage = 33936;
    // Zone147, sender1403A6680 / writer140385670: operation precedes slot.
    public const ushort StanceMessage = 41931;
    public const ushort GenericMessage = 57211;
    public const ushort ChoiceMessage = 52390;
    public const ushort CloseMessage = 12176;
    public const ushort GenericCloseMessage = 26951;
    public const uint GuardianOperation = 116;
    public const ushort RecallOperation = 0;
    public const ushort SummonOperation = 1;

    public static bool IsMessage(ushort message) => message is SpaceMessage or GenericMessage or
        ChoiceMessage or CloseMessage or GenericCloseMessage;

    public static EidolonSpaceRequest ParseSpace(PacketReader reader)
    {
        var result = new EidolonSpaceRequest(reader.U16(), reader.U16());
        reader.End();
        return result;
    }

    public static EidolonCommandRequest ParseCommand(PacketReader reader)
    {
        var result = new EidolonCommandRequest(reader.U16(), reader.U16(), reader.U32(), reader.U32(), reader.Byte());
        reader.End();
        return result;
    }

    public static EidolonStanceRequest ParseStance(PacketReader reader)
    {
        var result = new EidolonStanceRequest(reader.U16(), reader.U16());
        reader.End();
        return result;
    }

    public static EidolonGenericRequest ParseGeneric(PacketReader reader)
    {
        var operation = reader.U32();
        var p0 = reader.U16();
        var p1 = reader.U16();
        var p2 = reader.U16();
        var words = new ushort[4][];
        var dwords = new uint[2][];
        for (var vector = 0; vector < words.Length; vector++)
        {
            var count = reader.U16();
            if (count > reader.Remaining / 2) throw new InvalidDataException("Truncated generic-operation word vector.");
            words[vector] = new ushort[count];
            for (var index = 0; index < count; index++) words[vector][index] = reader.U16();
        }
        for (var vector = 0; vector < dwords.Length; vector++)
        {
            var count = reader.U16();
            if (count > reader.Remaining / 4) throw new InvalidDataException("Truncated generic-operation dword vector.");
            dwords[vector] = new uint[count];
            for (var index = 0; index < count; index++) dwords[vector][index] = reader.U32();
        }
        reader.End();
        return new(operation, p0, p1, p2, words, dwords);
    }

    public static ushort ParseWord(PacketReader reader)
    {
        var value = reader.U16();
        reader.End();
        return value;
    }

    public static string Describe(ushort message, PacketReader reader) => message switch
    {
        SpaceMessage => DescribeSpace(ParseSpace(reader)),
        GenericMessage => $"generic operation={ParseGeneric(reader).Operation}",
        ChoiceMessage => $"choice={ParseWord(reader)}",
        GenericCloseMessage => $"close operation={ParseWord(reader)}",
        CloseMessage => Empty(reader),
        _ => throw new InvalidDataException("Unknown eidolon request.")
    };

    private static string DescribeSpace(EidolonSpaceRequest request) =>
        $"space slot={request.TeamSlot}, operation={request.Operation}";
    private static string Empty(PacketReader reader) { reader.End(); return "close"; }
}
