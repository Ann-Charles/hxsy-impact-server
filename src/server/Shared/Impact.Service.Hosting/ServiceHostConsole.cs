using System.Text;

namespace Impact.Service.Hosting;

internal sealed class ServiceHostConsole : IDisposable
{
    private readonly TextWriter originalOutput = Console.Out, originalError = Console.Error;
    private readonly StreamWriter output, error;
    internal ServiceHostConsole(ServiceHostContext context)
    {
        ServiceHostConfiguration.RequireContained(Path.Combine(context.Options.Workspace, "work", "logs"), context.LogDirectory);
        Directory.CreateDirectory(context.LogDirectory);
        output = Open(context.StandardOutputLogPath);
        try { error = Open(context.StandardErrorLogPath); }
        catch { output.Dispose(); throw; }
        Console.SetOut(TextWriter.Synchronized(output)); Console.SetError(TextWriter.Synchronized(error));
    }
    private static StreamWriter Open(string path) => new(new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.Read),
        new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)) { AutoFlush = true };
    public void Dispose()
    {
        Console.SetOut(originalOutput); Console.SetError(originalError);
        output.Dispose(); error.Dispose();
    }
}
