using System.Globalization;

namespace Impact.Server.Domain;

public enum MallPurchaseLimitPeriod { Lifetime = 1, Weekly = 2, Monthly = 3 }

// Explicit local operations policy; captured LimitRaw is not interpreted as this rule.
public sealed record MallPurchaseLimit(string QuotaKey, MallPurchaseLimitPeriod Period, ushort MaximumUnits)
{
    public void Validate(bool allowGeneratedKey = false)
    {
        if (QuotaKey is null || QuotaKey.Length > 80 || (!allowGeneratedKey && QuotaKey.Length == 0) ||
            QuotaKey.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('-' or '_' or '.' or ':')) ||
            Period is not (MallPurchaseLimitPeriod.Lifetime or MallPurchaseLimitPeriod.Weekly or MallPurchaseLimitPeriod.Monthly) || MaximumUnits == 0)
            throw new ArgumentException("限购键使用1–80位字母数字或-_.:，周期须为永久/每周/每月，份数范围1–65535。");
    }

    public string PeriodStart(DateTimeOffset now)
    {
        var date = DateOnly.FromDateTime(now.ToOffset(TimeSpan.FromHours(8)).DateTime);
        return Period switch
        {
            MallPurchaseLimitPeriod.Lifetime => "0001-01-01",
            MallPurchaseLimitPeriod.Weekly => date.AddDays(-(((int)date.DayOfWeek + 6) % 7)).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            MallPurchaseLimitPeriod.Monthly => new DateOnly(date.Year, date.Month, 1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            _ => throw new InvalidDataException("Unsupported mall purchase limit period.")
        };
    }
}
