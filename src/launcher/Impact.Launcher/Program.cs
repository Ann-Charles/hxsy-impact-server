namespace Impact.Launcher;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        var workspace = args.Length > 0 ? Path.GetFullPath(args[0]) : FindWorkspace();
        Application.Run(new LauncherForm(workspace, args.Contains("--launch")));
    }

    private static string FindWorkspace()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
            if (File.Exists(Path.Combine(directory.FullName, "Taskfile.yml"))) return directory.FullName;
        throw new DirectoryNotFoundException("Cannot find workspace. Pass its full path as the first argument.");
    }
}
