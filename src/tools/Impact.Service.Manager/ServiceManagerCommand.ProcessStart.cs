using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace Impact.Service.Manager;

public static partial class ServiceManagerCommand
{
    internal static Process StartIndependentServiceProcess(ProcessStartInfo info)
    {
        if (!OperatingSystem.IsWindows())
            return Process.Start(info) ?? throw new IOException("The selected service could not start.");
        if (info.UseShellExecute || info.RedirectStandardInput || info.RedirectStandardOutput || info.RedirectStandardError
            || info.Arguments.Length != 0 || !info.CreateNoWindow)
            throw new InvalidOperationException("Independent service launch requires explicit arguments and no inherited console or redirected pipes.");

        var executable = ResolveWindowsExecutable(info.FileName);
        var commandLine = new StringBuilder(WindowsProcessArgument(executable));
        foreach (var argument in info.ArgumentList) commandLine.Append(' ').Append(WindowsProcessArgument(argument));
        if (commandLine.Length >= 32767) throw new InvalidOperationException("The service command line exceeds the Windows process limit.");
        var startup = new WindowsStartupInfo { Size = Marshal.SizeOf<WindowsStartupInfo>() };
        // A management command can run inside a tool-owned kill-on-close job.
        // No window does not detach its children from that job. Explicitly
        // break away or fail; never silently start another doomed incarnation.
        if (!WindowsCreateProcess(executable, commandLine, IntPtr.Zero, IntPtr.Zero, false,
                0x01000000 /* CREATE_BREAKAWAY_FROM_JOB */ | 0x08000000 /* CREATE_NO_WINDOW */,
                IntPtr.Zero, Path.GetFullPath(info.WorkingDirectory), ref startup, out var created))
            throw new InvalidOperationException($"Independent Windows service launch failed (Win32={Marshal.GetLastWin32Error()}); job breakaway was not granted and no fallback was attempted.");
        try
        {
            var process = Process.GetProcessById(checked((int)created.ProcessId));
            try
            {
                // Keep the creation handle open until the managed observation
                // owns this exact process. This also prevents PID reuse here.
                _ = process.SafeHandle;
                return process;
            }
            catch { process.Dispose(); throw; }
        }
        finally
        {
            WindowsCloseHandle(created.ThreadHandle);
            WindowsCloseHandle(created.ProcessHandle);
        }
    }

    private static string ResolveWindowsExecutable(string fileName)
    {
        if (Path.IsPathFullyQualified(fileName)) return Path.GetFullPath(fileName);
        if (Path.GetFileName(fileName) != fileName)
            throw new InvalidOperationException("The service executable must be absolute or an exact executable name.");
        var name = Path.HasExtension(fileName) ? fileName : fileName + ".exe";
        foreach (var directory in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator,
                     StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var candidate = Path.Combine(directory.Trim('"'), name);
            if (File.Exists(candidate)) return Path.GetFullPath(candidate);
        }
        throw new InvalidOperationException("The service executable was not found on the configured PATH.");
    }

    internal static string WindowsProcessArgument(string value)
    {
        if (value.Contains('\0')) throw new InvalidOperationException("A process argument contains an invalid null character.");
        var result = new StringBuilder("\"");
        var slashes = 0;
        foreach (var character in value)
        {
            if (character == '\\') { slashes++; continue; }
            if (character == '"') result.Append('\\', slashes * 2 + 1).Append('"');
            else result.Append('\\', slashes).Append(character);
            slashes = 0;
        }
        return result.Append('\\', slashes * 2).Append('"').ToString();
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WindowsStartupInfo
    {
        internal int Size;
        internal string? Reserved, Desktop, Title;
        internal uint X, Y, XSize, YSize, XCountChars, YCountChars, FillAttribute, Flags;
        internal ushort ShowWindow, ReservedSize;
        internal IntPtr ReservedPointer, StandardInput, StandardOutput, StandardError;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct WindowsProcessInformation
    {
        internal IntPtr ProcessHandle, ThreadHandle;
        internal uint ProcessId, ThreadId;
    }
    [DllImport("kernel32.dll", EntryPoint = "CreateProcessW", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool WindowsCreateProcess(string application, StringBuilder commandLine, IntPtr processAttributes,
        IntPtr threadAttributes, [MarshalAs(UnmanagedType.Bool)] bool inheritHandles, uint flags, IntPtr environment,
        string currentDirectory, ref WindowsStartupInfo startup, out WindowsProcessInformation created);
    [DllImport("kernel32.dll", EntryPoint = "CloseHandle")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool WindowsCloseHandle(IntPtr handle);
}
