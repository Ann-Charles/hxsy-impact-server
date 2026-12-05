namespace Impact.CaptureKeySearch;

internal static class WorkspacePaths
{
    private static StringComparison Comparison => OperatingSystem.IsWindows()
        ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    internal static string FindRepository()
    {
        for (DirectoryInfo? directory = new(Environment.CurrentDirectory);
             directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "Directory.Build.props"))
                && File.Exists(Path.Combine(directory.FullName, "AGENTS.md"))
                && Directory.Exists(Path.Combine(directory.FullName, "src")))
                return directory.FullName;
        }
        throw new ArgumentException("Run from this repository or one of its subdirectories.");
    }

    internal static string ResolveWorkFile(string repository, string argument, bool input)
    {
        string work = Path.GetFullPath(Path.Combine(repository, "work"));
        string path = Path.GetFullPath(argument, repository);
        string prefix = work + Path.DirectorySeparatorChar;
        if (!path.StartsWith(prefix, Comparison))
            throw new ArgumentException("Input and output must be files inside this repository's work directory.");

        // Fail closed on links: lexical containment alone permits escaping through a junction.
        CheckExistingComponent(work);
        string current = work;
        foreach (string component in Path.GetRelativePath(work, path).Split(
                     [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries))
        {
            if (component.Contains(':'))
                throw new ArgumentException("Alternate data streams are not accepted.");
            current = Path.Combine(current, component);
            CheckExistingComponent(current);
        }
        if (Directory.Exists(path))
            throw new ArgumentException("Input and output must be file paths.");
        if (input && !File.Exists(path))
            throw new ArgumentException("Input file does not exist inside work.");
        return path;
    }

    internal static bool Same(string first, string second) => string.Equals(first, second, Comparison);

    private static void CheckExistingComponent(string path)
    {
        try
        {
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                throw new ArgumentException("Input and output paths must not traverse a symlink or junction.");
        }
        catch (FileNotFoundException) { }
        catch (DirectoryNotFoundException) { }
    }
}
