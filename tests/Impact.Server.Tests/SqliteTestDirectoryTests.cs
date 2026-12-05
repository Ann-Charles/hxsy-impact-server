using Microsoft.Data.Sqlite;

internal static class SqliteTestDirectoryTests
{
    internal static Task Run()
    {
        var root = Path.GetFullPath(Path.Combine("work", "tmp", "tests", "sqlite-cleanup-" + Guid.NewGuid().ToString("N")));
        Directory.CreateDirectory(root);
        try
        {
            string successful;
            using (var fixture = new SqliteTestDirectory("cleanup-tests", root))
            {
                successful = fixture.Path;
                using (var connection = new SqliteConnection($"Data Source={Path.Combine(successful, "business.db")}"))
                {
                    connection.Open();
                    using var command = connection.CreateCommand();
                    command.CommandText = "CREATE TABLE facts(value INTEGER); INSERT INTO facts VALUES(42);";
                    command.ExecuteNonQuery();
                }
                fixture.Complete();
            }
            Require(!Directory.Exists(successful), "Successful test kept pooled SQLite files.");

            var failures = new List<string>();
            for (var index = 0; index < 5; index++)
            {
                using var fixture = new SqliteTestDirectory("cleanup-tests", root);
                failures.Add(fixture.Path);
                File.WriteAllText(Path.Combine(fixture.Path, "evidence.txt"), "failed fixture");
                Directory.SetLastWriteTimeUtc(fixture.Path, DateTime.UtcNow.AddMinutes(index));
            }
            Require(failures.Take(2).All(p => !Directory.Exists(p)) && failures.Skip(2).All(Directory.Exists),
                "Failure retention did not preserve exactly the newest three fixtures.");

            using var active = new SqliteTestDirectory("cleanup-tests", root);
            Directory.SetLastWriteTimeUtc(active.Path, DateTime.UtcNow.AddDays(-1));
            var unknown = Path.Combine(root, "cleanup-tests-not-a-guid");
            Directory.CreateDirectory(unknown);
            var nested = Path.Combine(root, "cleanup-tests-" + Guid.NewGuid().ToString("N"), "protected");
            Directory.CreateDirectory(nested);
            var otherModule = Path.Combine(root, "other-tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(otherModule);
            SqliteTestDirectory.Prune(root, "cleanup-tests", keep: 0);
            Require(Directory.Exists(active.Path) && Directory.Exists(unknown) && Directory.Exists(nested)
                && Directory.Exists(otherModule), "Cleanup deleted an active, unknown or foreign directory.");
            Require(failures.All(p => !Directory.Exists(p)), "Inactive fixtures survived a zero-retention cleanup.");
            active.Complete();
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            Directory.Delete(root, recursive: true);
        }
        return Task.CompletedTask;
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
