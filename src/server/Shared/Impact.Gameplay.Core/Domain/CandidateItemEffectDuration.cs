using System.Globalization;

namespace Impact.Server.Domain;

// Impact1411E67D2/+464 and1411E67EF/+468 preserve DWORD inputs;
// the current reader maps zero value to0xFFFF. V15 InvokeItemEffect4A2EB0
// supplies the candidate units/sentinels. Do not narrow current DWORDs to
// V15's old WORD: current rows include86400 seconds.
public static class CandidateItemEffectDuration
{
    public static int Resolve(string unitRaw, string valueRaw)
    {
        var unit = unitRaw.Length == 0 ? 0 : int.Parse(unitRaw, CultureInfo.InvariantCulture);
        var value = valueRaw.Length == 0 ? 0 : int.Parse(valueRaw, CultureInfo.InvariantCulture);
        if (value == 0 || value == ushort.MaxValue) value = -1;
        return unit switch
        {
            0 => value,
            1 => checked(value * 10),
            2 => checked(value * 600),
            3 => checked(value * 36000),
            4 => checked(value * 864000),
            5 => -2,
            _ => throw new FormatException("item-effect-duration-unit-unmapped")
        };
    }
    // V15 Zone B4AAB0 ConvertDurTime: local midnight /06:00 cutoff.
    // -2 remains permanent; the native diagnostic for short durations does not abort.
    public static int ResolveCalendar(uint flags, int durationTenths, DateTimeOffset localNow)
    {
        if (durationTenths is -1 or -2 || (flags & 0x2000400) == 0) return durationTenths;
        var seconds = localNow.Hour * 3600 + localNow.Minute * 60 + localNow.Second;
        var boundary = (flags & 0x400) != 0 ? 86400 : seconds < 21601 ? 21600 : 108000;
        return seconds + durationTenths / 10L >= boundary ? checked((boundary - seconds) * 10) : durationTenths;
    }
}
