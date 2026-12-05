namespace Impact.Server.Domain;

// Current Impact original37 is a warning-base DWORD, not a recovered final
// server cast duration. Parser1411EC750 ->1411E5680 ->140201E08 uses a base10
// integer prefix. Qualify only the current ASCII integer/decimal source shape;
// do not reproduce the CRT's permissive signs, whitespace or arbitrary tails.
public static class CurrentSpellWarningBaseTime
{
    public static bool TryReadTenths(string raw, out int tenths)
    {
        tenths = 0;
        // An empty canonical cell supplies known zero. A preparing shell must
        // separately require a positive, bounded value before admitting a cast.
        if (raw.Length == 0) return true;
        var index = 0;
        var prefix = 0;
        while (index < raw.Length && raw[index] is >= '0' and <= '9')
        {
            var digit = raw[index++] - '0';
            if (prefix > (int.MaxValue - digit) / 10) return false;
            prefix = prefix * 10 + digit;
        }
        if (index == 0) return false;
        if (index < raw.Length)
        {
            if (raw[index++] != '.' || index == raw.Length) return false;
            for (; index < raw.Length; index++)
                if (raw[index] is < '0' or > '9') return false;
        }
        tenths = prefix;
        return true;
    }
}
