using System.Globalization;

namespace Impact.Server.Persistence.ClientData;

public sealed record SceneGatewayEventSlot(int SourceSlot, uint Kind, uint EventId);

// Current LoadGateway1411FD2E0: V<=1 has one implicit kind0 event;
// V>1 has two explicit (ID,kind) pairs. Kind0's event-program lookup is
// confirmed by140CDA950. Reading another kind never grants execution support.
public static class ClientSceneGatewayEventSlots
{
    public static bool TryRead(IReadOnlyList<string> fields, out IReadOnlyList<SceneGatewayEventSlot> slots)
    {
        slots = [];
        if (fields.Count is not (6 or 9 or 13)) return false;
        if (!EventNumber(fields[ClientSceneCoreFieldEvidence.GatewayFirstEventIndex], out var first)) return false;
        if (fields.Count == 6) { slots = [new(0, 0, first)]; return true; }
        if (!Number(fields[3], out var firstKind) || !EventNumber(fields[4], out var second)
            || !Number(fields[5], out var secondKind)) return false;
        var result = new List<SceneGatewayEventSlot>(2);
        // Native v12 is signed32 and positive-gated in the two-slot layouts.
        if (first is > 0 and <= int.MaxValue) result.Add(new(0, firstKind, first));
        if (second is > 0 and <= int.MaxValue) result.Add(new(1, secondKind, second));
        slots = result.AsReadOnly();
        return true;
    }

    private static bool Number(string raw, out uint value)
    {
        if (raw.Length == 0) { value = 0; return true; }
        return uint.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out value);
    }
    private static bool EventNumber(string raw, out uint value)
    {
        if (Number(raw, out value)) return true;
        // Current reader stores signed32 input then inserts only positive IDs.
        // Negative sentinels are absent slots, not malformed event definitions.
        if (!int.TryParse(raw, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var signed) || signed >= 0)
            return false;
        value = unchecked((uint)signed); return true;
    }
}
