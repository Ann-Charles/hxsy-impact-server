namespace Impact.Server.Domain;

public static class PlayerSkillPreparationPolicy
{
    public static bool IsOrdinary(uint kind, ulong flags, IReadOnlyList<string> fields)
    {
        if (kind is not (2 or 18) || fields.Count != 87 || fields[31] is "8" or "34"
            || (flags & (1UL << 34)) != 0) return false;
        // Bit37 is a hidden/replacement registration flag, not itself a
        // preparation mode. Current ordinary replacement rows retain a real
        // preparation action and warning duration, while carrying only37+5.
        // Held/holy/release owners stay separate and cannot gain two timers.
        var ordinary = (flags & (1UL << 41)) != 0 || flags == ((1UL << 37) | 0x20UL);
        return ordinary && CurrentSpellWarningBaseTime.TryReadTenths(fields[36], out var tenths)
            && tenths is > 0 and <= short.MaxValue
            && int.TryParse(fields[2], System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out var action) && action > 0;
    }
}
