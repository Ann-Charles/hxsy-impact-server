using Microsoft.Data.Sqlite;

internal sealed class SqliteTestDirectory : IDisposable
{
    private readonly string root;
    private readonly string prefix;
    private readonly FileStream lease;
    private bool succeeded;

    internal SqliteTestDirectory(string prefix, string? root = null)
    {
        if (string.IsNullOrWhiteSpace(prefix) || prefix.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '-'))
            throw new ArgumentException("Invalid test directory prefix.", nameof(prefix));
        this.root = System.IO.Path.GetFullPath(root ?? System.IO.Path.Combine("work", "runtime", "sqlite"));
        this.prefix = prefix;
        Path = System.IO.Path.Combine(this.root, prefix + "-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path);
        lease = new FileStream(System.IO.Path.Combine(Path, ".active"), FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);
    }

    internal string Path { get; }

    internal void Complete() => succeeded = true;

    public void Dispose()
    {
        lease.Dispose();
        // Disposed SQLite connections can still hold files through the process-local pool.
        SqliteConnection.ClearAllPools();
        if (succeeded)
            TryDelete(Path, root, prefix);
        else
            Console.Error.WriteLine($"Retained failed test database: {Path}");
        Prune(root, prefix);
    }

    internal static void Prune(string root, string prefix, int keep = 3)
    {
        if (keep < 0) throw new ArgumentOutOfRangeException(nameof(keep));
        root = System.IO.Path.GetFullPath(root);
        if (!Directory.Exists(root)) return;
        try
        {
            var candidates = new DirectoryInfo(root).EnumerateDirectories()
                .Where(d => Recognized(d, root, prefix) && Inactive(d))
                .OrderByDescending(d => d.LastWriteTimeUtc).ThenBy(d => d.Name)
                .Skip(keep).ToArray();
            foreach (var directory in candidates)
                TryDelete(directory.FullName, root, prefix);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private static bool Recognized(DirectoryInfo directory, string root, string prefix)
    {
        var start = prefix + "-";
        return string.Equals(directory.Parent?.FullName, root, StringComparison.OrdinalIgnoreCase)
            && directory.Name.StartsWith(start, StringComparison.Ordinal)
            && Guid.TryParseExact(directory.Name[start.Length..], "N", out _)
            && (directory.Attributes & FileAttributes.ReparsePoint) == 0;
    }

    private static bool Inactive(DirectoryInfo directory)
    {
        try
        {
            // These fixtures contain only files. Unknown subdirectories and links are preserved.
            foreach (var item in directory.EnumerateFileSystemInfos())
            {
                if ((item.Attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
                    return false;
                using var handle = new FileStream(item.FullName, FileMode.Open, FileAccess.Read, FileShare.None);
            }
            return true;
        }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }

    private static void TryDelete(string path, string root, string prefix)
    {
        try
        {
            var directory = new DirectoryInfo(path);
            if (directory.Exists && Recognized(directory, root, prefix) && Inactive(directory))
                Directory.Delete(directory.FullName, recursive: true);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
