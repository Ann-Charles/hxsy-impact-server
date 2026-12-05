using Impact.Server.Domain;

internal static class MallPurchaseLimitCalendarTests
{
    // Pure policy boundaries; run in the user-arranged concentrated test batch.
    public static Task Run()
    {
        var weekly = new MallPurchaseLimit("calendar-week", MallPurchaseLimitPeriod.Weekly, 1);
        var monthly = weekly with { QuotaKey = "calendar-month", Period = MallPurchaseLimitPeriod.Monthly };
        var lifetime = weekly with { QuotaKey = "calendar-life", Period = MallPurchaseLimitPeriod.Lifetime };
        Require(weekly.PeriodStart(DateTimeOffset.Parse("2026-10-11T15:59:59Z")) == "2026-10-05", "Week reset happened before Beijing Monday midnight.");
        Require(weekly.PeriodStart(DateTimeOffset.Parse("2026-10-11T16:00:00Z")) == "2026-10-12", "Week did not reset at Beijing Monday midnight.");
        Require(monthly.PeriodStart(DateTimeOffset.Parse("2026-09-30T15:59:59Z")) == "2026-09-01", "Month reset happened early.");
        Require(monthly.PeriodStart(DateTimeOffset.Parse("2026-09-30T16:00:00Z")) == "2026-10-01", "Month did not reset at Beijing midnight.");
        Require(monthly.PeriodStart(DateTimeOffset.Parse("2024-02-29T16:00:00Z")) == "2024-03-01", "Leap-day month boundary changed.");
        Require(lifetime.PeriodStart(DateTimeOffset.Parse("2026-12-31T16:00:00Z")) == "0001-01-01", "Lifetime quota reset at year boundary.");
        Expect(() => weekly with { MaximumUnits = 0 });
        Expect(() => weekly with { QuotaKey = "invalid key" });
        Expect(() => weekly with { Period = (MallPurchaseLimitPeriod)4 });
        return Task.CompletedTask;
    }
    private static void Require(bool value, string message) { if (!value) throw new Exception(message); }
    private static void Expect(Func<MallPurchaseLimit> factory)
    {
        try { factory().Validate(); } catch (ArgumentException) { return; }
        throw new Exception("Invalid quota policy was accepted.");
    }
}
