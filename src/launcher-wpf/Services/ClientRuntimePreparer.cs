using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace HxsyLauncher.Services;

internal sealed class ClientPreparationException(string message) : Exception(message);

/// <summary>
/// Pure C# private runtime preparer: creates an isolated ASCII runtime copy using NTFS junctions
/// for large read-only assets, installs the embedded XLSDKWinLibR.dll bridge, writes connect.ini /
/// connects.ini pointing at the chosen server, applies the 18.0.1.62 XIGNCODE3 bypass on the private
/// game.bin copy, and launches game.bin EasyFun with the one-use server ticket.
/// </summary>
internal static class ClientRuntimePreparer
{
    private const string BridgeResourceName = "HxsyLauncher.XLSDKWinLibR.dll";
    private static readonly string[] SharedJunctionDirs = ["nfs", "bgm", "Movies", "sound"];
    private static readonly string[] PrivateCopyDirs = ["sysapi", "xigncode", "UserSetting"];
    private static readonly string[] WritableEmptyDirs = ["AgentLog", "Temp", "ScreenCapture"];

    public static async Task<(Process Process, string RuntimeDir)> PrepareAndLaunchAsync(
        string clientSourceDir,
        string serverHost,
        int loginPort,
        string account,
        string oneUseToken,
        Action<string> reportProgress,
        CancellationToken ct)
    {
        var source = Path.GetFullPath(clientSourceDir.Trim());
        var sourceGame = Path.Combine(source, "game.bin");
        if (!File.Exists(sourceGame))
            throw new ClientPreparationException("所选客户端目录中缺少 game.bin，请选择 AuraKingdomImpact 游戏根目录。");

        var bridgeBytes = LoadEmbeddedBridgeBytes();
        var bridgeHash = Convert.ToHexString(SHA256.HashData(bridgeBytes)).ToLowerInvariant();
        var runtimeBase = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "HxsyLauncher",
            "runtime");
        var runtimeDir = Path.Combine(runtimeBase, "client-" + bridgeHash[..12]);
        var runtimeGame = Path.Combine(runtimeDir, "game.bin");

        EnsureNotRunning(runtimeGame);

        await Task.Run(() =>
        {
            ct.ThrowIfCancellationRequested();
            Directory.CreateDirectory(runtimeDir);

            reportProgress("同步客户端核心文件…");
            foreach (var filePath in Directory.EnumerateFiles(source))
            {
                ct.ThrowIfCancellationRequested();
                var name = Path.GetFileName(filePath);
                if (name.EndsWith(".log", StringComparison.OrdinalIgnoreCase)) continue;
                if (name.Equals("Launcher.exe", StringComparison.OrdinalIgnoreCase)
                    || name.Equals("_Launcher.exe", StringComparison.OrdinalIgnoreCase)
                    || name.Equals("Uninstall.exe", StringComparison.OrdinalIgnoreCase))
                    continue;

                var dst = Path.Combine(runtimeDir, name);
                CopyIfChanged(filePath, dst, forceForGameBin: name.Equals("game.bin", StringComparison.OrdinalIgnoreCase));
            }

            reportProgress("挂载静态资源目录（只读链接）…");
            foreach (var dirName in SharedJunctionDirs)
            {
                var srcDir = Path.Combine(source, dirName);
                var linkDir = Path.Combine(runtimeDir, dirName);
                if (!Directory.Exists(srcDir)) continue;
                EnsureJunction(linkDir, srcDir);
            }

            foreach (var dirName in PrivateCopyDirs)
            {
                var srcDir = Path.Combine(source, dirName);
                var dstDir = Path.Combine(runtimeDir, dirName);
                if (Directory.Exists(srcDir) && !Directory.Exists(dstDir))
                    CopyDirectory(srcDir, dstDir);
            }

            foreach (var dirName in WritableEmptyDirs)
                Directory.CreateDirectory(Path.Combine(runtimeDir, dirName));

            reportProgress("安装本地 SDK 桥接与服务器连接配置…");
            var sysApiDir = Path.Combine(runtimeDir, "sysapi");
            Directory.CreateDirectory(sysApiDir);
            File.WriteAllBytes(Path.Combine(sysApiDir, "XLSDKWinLibR.dll"), bridgeBytes);

            var endpoint = $"{serverHost},{loginPort}";
            File.WriteAllText(Path.Combine(runtimeDir, "connect.ini"), $"Server={endpoint}\r\n", Encoding.ASCII);
            File.WriteAllText(Path.Combine(runtimeDir, "connects.ini"),
                $"[Connect]\r\nStream01={endpoint}\r\nStream02={endpoint}\r\nStream03={endpoint}\r\nStream04={endpoint}\r\n",
                Encoding.ASCII);
            File.WriteAllText(Path.Combine(runtimeDir, "impact-local.ini"),
                $"[Local]\r\nAccount={account}\r\nRuntime={runtimeDir}\r\n",
                Encoding.ASCII);

            var meta = new { source, bridgeSha256 = bridgeHash, endpoint, runtime = runtimeDir };
            File.WriteAllText(Path.Combine(runtimeDir, "local-client.json"),
                JsonSerializer.Serialize(meta, new JsonSerializerOptions { WriteIndented = true }),
                Encoding.UTF8);

            // Apply 18.0.1.62 XIGNCODE3 init bypass strictly on the private runtime copy of game.bin
            ApplyXigncodeBypassIfMatched(runtimeGame);
        }, ct);

        reportProgress("正在唤醒幻想神域客户端…");
        var psi = new ProcessStartInfo(runtimeGame)
        {
            WorkingDirectory = runtimeDir,
            UseShellExecute = false,
        };
        psi.Environment["IMPACT_LOCAL_ACCOUNT"] = account;
        psi.Environment["IMPACT_LOCAL_TOKEN"] = oneUseToken;
        psi.Environment["IMPACT_LOCAL_ROOT"] = runtimeDir;
        psi.Environment["IMPACT_SERVER_ENDPOINT"] = $"{serverHost},{loginPort}";
        psi.ArgumentList.Add("EasyFun");

        var process = Process.Start(psi)
            ?? throw new ClientPreparationException("游戏进程启动失败，请确认杀毒软件未拦截 game.bin。");
        return (process, runtimeDir);
    }

    private static byte[] LoadEmbeddedBridgeBytes()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(BridgeResourceName)
            ?? throw new ClientPreparationException("登录器内嵌桥接模块（XLSDKWinLibR.dll）缺失。");
        using var ms = new MemoryStream();
        stream.CopyTo(ms);
        return ms.ToArray();
    }

    private static void EnsureNotRunning(string runtimeGamePath)
    {
        foreach (var proc in Process.GetProcessesByName("game"))
        {
            try
            {
                if (string.Equals(proc.MainModule?.FileName, runtimeGamePath, StringComparison.OrdinalIgnoreCase))
                    throw new ClientPreparationException("幻想神域客户端已在运行中，请先关闭游戏窗口后再启动。");
            }
            catch (ClientPreparationException) { throw; }
            catch { /* ignore access denied on unrelated processes */ }
            finally { proc.Dispose(); }
        }
    }

    private static void CopyIfChanged(string src, string dst, bool forceForGameBin)
    {
        if (!forceForGameBin && File.Exists(dst))
        {
            var s = new FileInfo(src);
            var d = new FileInfo(dst);
            if (s.Length == d.Length && s.LastWriteTimeUtc == d.LastWriteTimeUtc)
                return;
        }
        File.Copy(src, dst, overwrite: true);
    }

    private static void EnsureJunction(string linkPath, string targetPath)
    {
        if (Directory.Exists(linkPath))
        {
            var info = new DirectoryInfo(linkPath);
            if ((info.Attributes & FileAttributes.ReparsePoint) != 0)
            {
                var currentTarget = info.LinkTarget;
                if (currentTarget is not null && string.Equals(
                    Path.GetFullPath(currentTarget).TrimEnd('\\'),
                    Path.GetFullPath(targetPath).TrimEnd('\\'),
                    StringComparison.OrdinalIgnoreCase))
                    return;
                Directory.Delete(linkPath, recursive: false);
            }
            else
            {
                return;
            }
        }

        var psi = new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{linkPath}\" \"{targetPath}\"")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        using var p = Process.Start(psi) ?? throw new ClientPreparationException($"无法创建目录链接：{linkPath}");
        p.WaitForExit(15000);
        if (p.ExitCode != 0)
            throw new ClientPreparationException($"创建资源目录链接失败：{linkPath} -> {targetPath}");
    }

    private static void CopyDirectory(string src, string dst)
    {
        Directory.CreateDirectory(dst);
        foreach (var file in Directory.EnumerateFiles(src))
            File.Copy(file, Path.Combine(dst, Path.GetFileName(file)), overwrite: true);
        foreach (var dir in Directory.EnumerateDirectories(src))
            CopyDirectory(dir, Path.Combine(dst, Path.GetFileName(dir)));
    }

    private static void ApplyXigncodeBypassIfMatched(string runtimeGamePath)
    {
        const long patchOffset = 0x22aef8;
        using var fs = new FileStream(runtimeGamePath, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        if (fs.Length <= patchOffset + 5) return;
        fs.Seek(patchOffset, SeekOrigin.Begin);
        Span<byte> buf = stackalloc byte[5];
        if (fs.Read(buf) != 5) return;
        if (buf[0] == 0xe8 && buf[1] == 0x03 && buf[2] == 0xb0 && buf[3] == 0x0c && buf[4] == 0x00)
        {
            fs.Seek(patchOffset, SeekOrigin.Begin);
            fs.Write([0xb8, 0x01, 0x00, 0x00, 0x00]);
            fs.Flush();
        }
    }
}
