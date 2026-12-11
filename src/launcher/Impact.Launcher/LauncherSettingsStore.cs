using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

[assembly: InternalsVisibleTo("Impact.Launcher.Tests")]

namespace Impact.Launcher;

internal sealed record LauncherSettings(string ClientPath, string Account,
    bool RememberPassword = false, string? ProtectedPassword = null, string Language = "TW");
internal sealed record LoadedLauncherSettings(LauncherSettings Settings, string? Password = null,
    bool CredentialUnavailable = false);

// Only DPAPI ciphertext is persisted. CurrentUser and account-specific entropy prevent
// reusing a saved credential under another Windows user or another account name.
internal sealed class LauncherSettingsStore(string path)
{
    internal static readonly IReadOnlyDictionary<string, string> Languages =
        new System.Collections.ObjectModel.ReadOnlyDictionary<string, string>(new Dictionary<string, string>
        {
            ["TW"] = "繁體中文（TW）", ["CN"] = "简体中文（CN）", ["US"] = "English（US）",
            ["FR"] = "Français（FR）", ["DE"] = "Deutsch（DE）", ["ES"] = "Español（ES）",
            ["PT"] = "Português（PT）", ["TH"] = "ไทย（TH）"
        });

    private const int MaximumSettingsBytes = 16 * 1024;
    private readonly string settingsPath = Path.GetFullPath(path);
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public LoadedLauncherSettings? Load()
    {
        var settings = ReadSettings();
        if (settings is null) return null;
        if (!settings.RememberPassword)
        {
            if (settings.ProtectedPassword is not null)
            {
                settings = settings with { ProtectedPassword = null };
                WriteSettings(settings);
            }
            return new(settings);
        }
        byte[]? plaintext = null;
        try
        {
            if (string.IsNullOrEmpty(settings.ProtectedPassword) || !ValidAccount(settings.Account))
                throw new CryptographicException("Saved launcher credential is unavailable.");
            var ciphertext = Convert.FromBase64String(settings.ProtectedPassword);
            plaintext = ProtectedData.Unprotect(ciphertext, Entropy(settings.Account), DataProtectionScope.CurrentUser);
            var password = StrictUtf8.GetString(plaintext);
            if (!ValidPassword(password)) throw new CryptographicException("Saved launcher credential is invalid.");
            return new(settings, password);
        }
        catch (Exception error) when (error is CryptographicException or FormatException or DecoderFallbackException)
        {
            settings = settings with { RememberPassword = false, ProtectedPassword = null };
            WriteSettings(settings);
            return new(settings, CredentialUnavailable: true);
        }
        finally { if (plaintext is not null) CryptographicOperations.ZeroMemory(plaintext); }
    }

    public void Save(string clientPath, string account, string? password, bool rememberPassword, string language = "TW")
    {
        if (!Languages.ContainsKey(language)) throw new ArgumentException("Unsupported client language.", nameof(language));
        string? protectedPassword = null;
        if (rememberPassword)
        {
            if (!ValidAccount(account) || !ValidPassword(password))
                throw new ArgumentException("Cannot remember invalid launcher credentials.");
            var plaintext = StrictUtf8.GetBytes(password!);
            try
            {
                protectedPassword = Convert.ToBase64String(ProtectedData.Protect(plaintext,
                    Entropy(account), DataProtectionScope.CurrentUser));
            }
            finally { CryptographicOperations.ZeroMemory(plaintext); }
        }
        WriteSettings(new(clientPath, account, rememberPassword, protectedPassword, language));
    }

    public void SaveLanguage(string clientPath, string account, string language)
    {
        if (!Languages.ContainsKey(language)) throw new ArgumentException("Unsupported client language.", nameof(language));
        var settings = ReadSettings() ?? new LauncherSettings(clientPath, account);
        WriteSettings(settings with { Language = language });
    }

    public void ForgetPassword()
    {
        LauncherSettings? settings;
        try { settings = ReadSettings(); }
        catch (Exception error) when (error is JsonException or InvalidDataException)
        {
            // An unreadable configuration cannot retain a hidden saved credential after opting out.
            File.Delete(settingsPath);
            return;
        }
        if (settings is null || !settings.RememberPassword && settings.ProtectedPassword is null) return;
        WriteSettings(settings with { RememberPassword = false, ProtectedPassword = null });
    }

    private LauncherSettings? ReadSettings()
    {
        if (!File.Exists(settingsPath)) return null;
        using var stream = new FileStream(settingsPath, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (stream.Length > MaximumSettingsBytes) throw new InvalidDataException("Launcher configuration is too large.");
        var settings = JsonSerializer.Deserialize<LauncherSettings>(stream, JsonOptions);
        return settings is null ? null : settings with
        {
            Language = settings.Language is not null && Languages.ContainsKey(settings.Language) ? settings.Language : "TW"
        };
    }

    private void WriteSettings(LauncherSettings settings)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(settingsPath)!);
        var temporary = settingsPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(stream, settings, JsonOptions);
                if (stream.Position > MaximumSettingsBytes)
                    throw new InvalidDataException("Launcher configuration is too large.");
                stream.Flush(flushToDisk: true);
            }
            File.Move(temporary, settingsPath, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }

    private static byte[] Entropy(string account) =>
        SHA256.HashData(StrictUtf8.GetBytes("Impact.Launcher.Password.v1\0" + account));

    private static bool ValidAccount(string? account) => account is { Length: >= 1 and <= 32 }
        && account.All(character => character is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9');

    private static bool ValidPassword(string? password) => password is { Length: >= 8 and <= 128 }
        && !password.Any(char.IsControl);
}
