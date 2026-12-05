namespace Impact.Server.Persistence;

public static class BusinessDatabaseAccessPolicy
{
    private static int gameArchiveOnly;
    public static bool GameArchiveOnly => Volatile.Read(ref gameArchiveOnly) != 0;
    public static void RequireArchiveForGame() => Interlocked.Exchange(ref gameArchiveOnly, 1);
}
