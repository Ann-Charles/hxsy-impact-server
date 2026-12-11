using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Impact.Launcher;

var workspace = Directory.GetCurrentDirectory();
var temporary = Path.Combine(workspace, "work", "tmp", "tests", "launcher-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(temporary);
var tests = new (string Name, Action Run)[]
{
    ("Language preferences preserve credentials and legacy defaults", TestLanguageSettings),
    ("Language selector restores and saves choices", TestLanguageForm),
    ("Language preparation updates both client INI files", TestLanguagePreparation),
    ("Missing settings and legacy account/path compatibility", TestLegacySettings),
    ("DPAPI remembered password survives a fresh store without plaintext persistence", TestPasswordRoundTrip),
    ("Saved credential independently decrypts with CurrentUser DPAPI and account entropy", TestIndependentDpapi),
    ("Remembered password removal preserves account and path", TestOptOut),
    ("ForgetPassword removes saved credentials without deleting identity", TestForgetPassword),
    ("Saved ciphertext is bound to the exact account including case", TestAccountBinding),
    ("Malformed Base64 credential is cleared with safe recovery", TestInvalidBase64),
    ("Valid Base64 with invalid DPAPI data is cleared with safe recovery", TestInvalidCiphertext),
    ("Tampered DPAPI data is cleared with safe recovery", TestTamperedCiphertext),
    ("DPAPI data containing invalid UTF-8 is cleared with safe recovery", TestInvalidProtectedUtf8),
    ("Remembered-password validation rejects invalid input without changing old settings", TestInvalidPassword),
    ("Remembered-account validation rejects invalid identity without changing old settings", TestInvalidAccount),
    ("Damaged settings JSON remains visible as a recoverable configuration error", TestDamagedJson),
    ("Oversized settings are rejected without replacing old credentials and can be forgotten", TestOversizedSettings),
    ("Failed atomic replacement preserves the previous saved configuration", TestAtomicFailure),
    ("WinForms restores remembered credentials and immediately removes them on opt-out", TestFormOptOut),
    ("WinForms account changes clear the password and saved credential immediately", TestFormAccountChange),
    ("Launcher rejects service-management scripts without starting them", TestServerManagementRejected),
    ("Client preparation still captures the runtime path", TestScriptOutput),
};
var failures = 0;
foreach (var (name, run) in tests.Where(test => args.Length == 0 || args.Contains(test.Name)))
{
    try
    {
        run();
        Console.WriteLine($"PASS {name}");
    }
    catch (Exception error)
    {
        failures++;
        // Raw exception messages can include private values. Only print safe test labels and types.
        Console.Error.WriteLine($"FAIL {name}: {error.GetType().Name}");
    }
}
return failures == 0 ? 0 : 1;

void TestLanguageSettings()
{
    var path = CasePath("language-settings");
    var store = new LauncherSettingsStore(path);
    File.WriteAllText(path, JsonSerializer.Serialize(new { ClientPath = "F:/Synthetic/Impact", Account = "LanguageAccount" }));
    Require(Required(store.Load()).Settings.Language == "TW", "Legacy settings lost the TW default");
    store.Save("F:/Synthetic/Impact", "LanguageAccount", "Synthetic password 42!", true, "CN");
    var ciphertext = ReadStored(path).ProtectedPassword;
    store.SaveLanguage("F:/Other", "OtherAccount", "US");
    var loaded = Required(store.Load());
    Require(loaded.Settings.Language == "US" && loaded.Settings.ProtectedPassword == ciphertext
        && loaded.Settings.Account == "LanguageAccount" && loaded.Password == "Synthetic password 42!", "Language selection changed credentials");
    store.ForgetPassword();
    Require(Required(store.Load()).Settings.Language == "US", "Password removal reset the selected language");
    Expect<ArgumentException>(() => store.SaveLanguage("", "", "invalid"));
    Require(Required(store.Load()).Settings.Language == "US", "Invalid language changed settings");
    File.WriteAllText(path, JsonSerializer.Serialize(ReadStored(path) with { Language = "invalid" }));
    Require(Required(store.Load()).Settings.Language == "TW", "Unknown saved language did not recover to TW");
}

void TestLanguageForm() => RunSta(() =>
{
    var fakeWorkspace = Path.Combine(temporary, "language-form");
    var path = Path.Combine(fakeWorkspace, "work", "runtime", "launcher.json");
    new LauncherSettingsStore(path).Save("F:/Synthetic/Impact", "LanguageAccount", "Synthetic password 42!", true, "CN");
    using var form = new LauncherForm(fakeWorkspace);
    var selector = FormField<ComboBox>(form, "language");
    Require((string?)selector.SelectedValue == "CN" && selector.Items.Count == 8, "Language selector did not restore saved choice");
    selector.SelectedValue = "TW";
    Require(ReadStored(path).Language == "TW" && Required(new LauncherSettingsStore(path).Load()).Password == "Synthetic password 42!",
        "Language selector failed to save choice while preserving credentials");
    typeof(LauncherForm).GetMethod("SetBusy", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(form, [true]);
    Require(!selector.Enabled, "Language can change during preparation");
});

void TestLanguagePreparation() => RunSta(() =>
{
    var fakeWorkspace = Path.Combine(temporary, "language-preparation");
    var scripts = Path.Combine(fakeWorkspace, "scripts", "dev");
    var client = Path.Combine(fakeWorkspace, "source");
    var bridge = Path.Combine(fakeWorkspace, "work", "build", "Impact.LocalPlatform");
    Directory.CreateDirectory(scripts);
    Directory.CreateDirectory(Path.Combine(client, "sysapi"));
    Directory.CreateDirectory(bridge);
    foreach (var script in new[] { "launcher_prepare.ps1", "prepare_local_client.ps1" })
        File.Copy(Path.Combine(workspace, "scripts", "dev", script), Path.Combine(scripts, script));
    File.WriteAllBytes(Path.Combine(client, "game.bin"), [0, 1, 2, 3]);
    File.WriteAllBytes(Path.Combine(bridge, "XLSDKWinLibR.dll"), [0, 1, 2, 3]);
    File.WriteAllText(Path.Combine(client, "client.ini"), "[Other]\r\nLocate=us\r\n");
    File.WriteAllText(Path.Combine(client, "locate.ini"), "[Setting]\r\nLocate=US\r\n");
    using var form = new LauncherForm(fakeWorkspace);
    foreach (var language in LauncherSettingsStore.Languages.Keys)
    {
        var runtime = RunFormScript(form, "prepare_local_client.ps1", "-ClientPath", client, "-Language", language).GetAwaiter().GetResult();
        foreach (var file in new[] { "client.ini", "locate.ini" })
            Require(File.ReadAllText(Path.Combine(runtime, file)).Contains("Locate=" + language), "Prepared client language differs");
    }
    Require(File.ReadAllText(Path.Combine(client, "client.ini")).Contains("Locate=us"), "Client source language changed");
});

void TestLegacySettings()
{
    var path = CasePath("legacy");
    var store = new LauncherSettingsStore(path);
    Require(store.Load() is null, "Missing file must not fabricate account settings");
    File.WriteAllText(path, JsonSerializer.Serialize(new { ClientPath = @"F:\Synthetic\Impact", Account = "LegacyAccount" }));
    var loaded = Required(store.Load());
    Require(loaded.Settings.ClientPath == @"F:\Synthetic\Impact" && loaded.Settings.Account == "LegacyAccount", "Legacy identity changed");
    Require(!loaded.Settings.RememberPassword && loaded.Settings.ProtectedPassword is null && loaded.Password is null, "Legacy settings fabricated credentials");
    Require(!loaded.CredentialUnavailable, "Missing legacy password is not a damaged credential");
}

void TestPasswordRoundTrip()
{
    var path = CasePath("roundtrip");
    const string name = "RememberedAccount";
    const string secret = " 记住 Synthetic password 42! ";
    var store = new LauncherSettingsStore(path);
    store.Save(@"F:\Synthetic\Impact", name, secret, true);
    var text = File.ReadAllText(path);
    Require(!text.Contains(secret, StringComparison.Ordinal) && !text.Contains("Synthetic password", StringComparison.Ordinal), "Password is present in settings text");
    var saved = ReadStored(path);
    Require(saved.RememberPassword && !string.IsNullOrEmpty(saved.ProtectedPassword), "DPAPI credential missing");
    var bytes = Convert.FromBase64String(saved.ProtectedPassword!);
    Require(bytes.Length > Encoding.UTF8.GetByteCount(secret), "Credential does not contain a DPAPI envelope");
    Require(!Convert.ToBase64String(Encoding.UTF8.GetBytes(secret)).Equals(saved.ProtectedPassword, StringComparison.Ordinal), "Credential is merely encoded plaintext");
    var loaded = Required(new LauncherSettingsStore(path).Load());
    Require(loaded.Settings.ClientPath == saved.ClientPath && loaded.Settings.Account == name, "Remembered identity changed");
    Require(loaded.Settings.RememberPassword && loaded.Password == secret && !loaded.CredentialUnavailable, "Remembered password did not roundtrip exactly");
    Require(!Directory.EnumerateFiles(Path.GetDirectoryName(path)!, "*.tmp").Any(), "Successful save left a temporary credential file");
}

void TestOptOut()
{
    var path = CasePath("optout");
    var store = new LauncherSettingsStore(path);
    store.Save(@"F:\Synthetic\Impact", "OptOutAccount", "Synthetic password 42!", true);
    store.Save(@"F:\Synthetic\Impact", "OptOutAccount", "Synthetic replacement 43!", false);
    CheckRemoved(path, @"F:\Synthetic\Impact", "OptOutAccount");
    Require(!File.ReadAllText(path).Contains("Synthetic replacement", StringComparison.Ordinal), "Opt-out password leaked into settings");
    store.Save(@"F:\Synthetic\Changed", "ChangedAccount", null, false);
    CheckRemoved(path, @"F:\Synthetic\Changed", "ChangedAccount");
}

void TestIndependentDpapi()
{
    var path = CasePath("independent");
    const string name = "IndependentAccount";
    const string secret = "独立 Synthetic password 42! ";
    new LauncherSettingsStore(path).Save(@"F:\Synthetic\Impact", name, secret, true);
    var saved = ReadStored(path);
    var encoded = Convert.FromBase64String(saved.ProtectedPassword!);
    var plaintext = ProtectedData.Unprotect(encoded, AccountEntropy(name), DataProtectionScope.CurrentUser);
    try { Require(new UTF8Encoding(false, true).GetString(plaintext) == secret, "Independent CurrentUser DPAPI decryption differs"); }
    finally { CryptographicOperations.ZeroMemory(plaintext); }
}

void TestForgetPassword()
{
    var path = CasePath("forget");
    var store = new LauncherSettingsStore(path);
    store.Save(@"F:\Synthetic\Impact", "ForgetAccount", "Synthetic password 42!", true);
    var oldCiphertext = ReadStored(path).ProtectedPassword!;
    store.ForgetPassword();
    CheckRemoved(path, @"F:\Synthetic\Impact", "ForgetAccount");
    Require(!File.ReadAllText(path).Contains(oldCiphertext, StringComparison.Ordinal), "ForgetPassword retained the old ciphertext");
    store.ForgetPassword();
    CheckRemoved(path, @"F:\Synthetic\Impact", "ForgetAccount");
}

void TestAccountBinding()
{
    var path = CasePath("binding");
    new LauncherSettingsStore(path).Save(@"F:\Synthetic\Impact", "CaseAccount", "Synthetic password 42!", true);
    var saved = ReadStored(path);
    File.WriteAllText(path, JsonSerializer.Serialize(saved with { Account = "caseAccount" }));
    CheckCredentialRecovery(path, @"F:\Synthetic\Impact", "caseAccount", saved.ProtectedPassword!);
}

void TestInvalidBase64()
{
    var path = CasePath("base64");
    const string invalid = "%not-a-base64-credential%";
    File.WriteAllText(path, JsonSerializer.Serialize(new LauncherSettings(@"F:\Synthetic\Impact", "Base64Account", true, invalid)));
    CheckCredentialRecovery(path, @"F:\Synthetic\Impact", "Base64Account", invalid);
}

void TestInvalidCiphertext()
{
    var path = CasePath("invalidcipher");
    var invalid = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48));
    File.WriteAllText(path, JsonSerializer.Serialize(new LauncherSettings(@"F:\Synthetic\Impact", "InvalidCipherAccount", true, invalid)));
    CheckCredentialRecovery(path, @"F:\Synthetic\Impact", "InvalidCipherAccount", invalid);
}

void TestTamperedCiphertext()
{
    var path = CasePath("tampered");
    new LauncherSettingsStore(path).Save(@"F:\Synthetic\Impact", "TamperedAccount", "Synthetic password 42!", true);
    var saved = ReadStored(path);
    var bytes = Convert.FromBase64String(saved.ProtectedPassword!);
    bytes[bytes.Length / 2] ^= 0x80;
    var altered = Convert.ToBase64String(bytes);
    File.WriteAllText(path, JsonSerializer.Serialize(saved with { ProtectedPassword = altered }));
    CheckCredentialRecovery(path, @"F:\Synthetic\Impact", "TamperedAccount", altered);
}

void TestInvalidPassword()
{
    var path = CasePath("validation");
    var store = new LauncherSettingsStore(path);
    store.Save(@"F:\Synthetic\Impact", "ValidationAccount", "Synthetic password 42!", true);
    var before = File.ReadAllBytes(path);
    foreach (var invalid in new string?[] { null, "", "short", new('x', 129), "password\ninvalid", "password\uD800invalid" })
    {
        Expect<ArgumentException>(() => store.Save(@"F:\Synthetic\Other", "OtherAccount", invalid, true));
        Require(File.ReadAllBytes(path).AsSpan().SequenceEqual(before), "Invalid password changed saved settings");
    }
    var validMaximum = new string('x', 128);
    store.Save(@"F:\Synthetic\Impact", "ValidationAccount", validMaximum, true);
    Require(Required(new LauncherSettingsStore(path).Load()).Password == validMaximum, "Maximum permitted password did not roundtrip");
}

void TestInvalidAccount()
{
    var path = CasePath("accountvalidation");
    var store = new LauncherSettingsStore(path);
    store.Save(@"F:\Synthetic\Impact", "ValidationAccount", "Synthetic password 42!", true);
    var before = File.ReadAllBytes(path);
    foreach (var invalid in new[] { "", "account space", "中文账号", new string('A', 33) })
    {
        Expect<ArgumentException>(() => store.Save(@"F:\Synthetic\Other", invalid, "Synthetic replacement 43!", true));
        Require(File.ReadAllBytes(path).AsSpan().SequenceEqual(before), "Invalid account changed saved settings");
    }
}

void TestInvalidProtectedUtf8()
{
    var path = CasePath("invalidutf8");
    const string name = "InvalidUtf8Account";
    var invalid = ProtectedData.Protect([0xC3, 0x28], AccountEntropy(name), DataProtectionScope.CurrentUser);
    var encoded = Convert.ToBase64String(invalid);
    File.WriteAllText(path, JsonSerializer.Serialize(new LauncherSettings(@"F:\Synthetic\Impact", name, true, encoded)));
    CheckCredentialRecovery(path, @"F:\Synthetic\Impact", name, encoded);
}

void TestDamagedJson()
{
    var path = CasePath("damagedjson");
    const string damaged = "{malformed-settings";
    File.WriteAllText(path, damaged);
    Expect<JsonException>(() => new LauncherSettingsStore(path).Load());
    Require(File.ReadAllText(path) == damaged, "Damaged configuration was silently rewritten");
    new LauncherSettingsStore(path).ForgetPassword();
    Require(!File.Exists(path), "Forgetting damaged configuration retained a hidden credential file");
}

void TestOversizedSettings()
{
    var path = CasePath("oversized");
    var store = new LauncherSettingsStore(path);
    const string secret = "Synthetic password 42!";
    store.Save(@"F:\Synthetic\Impact", "OversizedAccount", secret, true);
    var before = File.ReadAllBytes(path);
    var saved = ReadStored(path);
    var largeClientPath = new string('x', 32 * 1024);
    Expect<InvalidDataException>(() => store.Save(largeClientPath, "OversizedAccount", "Synthetic replacement 43!", true));
    Require(File.ReadAllBytes(path).AsSpan().SequenceEqual(before), "Oversized save changed the previous configuration");
    Require(!Directory.EnumerateFiles(Path.GetDirectoryName(path)!, "*.tmp").Any(), "Oversized save left a temporary credential file");
    Require(Required(new LauncherSettingsStore(path).Load()).Password == secret, "Oversized save damaged the previous credential");

    File.WriteAllText(path, JsonSerializer.Serialize(saved with { ClientPath = largeClientPath }));
    Require(new FileInfo(path).Length > 16 * 1024, "Oversized fixture does not exceed the settings limit");
    Expect<InvalidDataException>(() => store.Load());
    Require(File.Exists(path), "Reading oversized configuration silently deleted it");
    store.ForgetPassword();
    Require(!File.Exists(path) && store.Load() is null, "Forgetting oversized configuration retained a hidden credential file");
}

void TestAtomicFailure()
{
    var path = CasePath("atomic");
    var store = new LauncherSettingsStore(path);
    store.Save(@"F:\Synthetic\Impact", "AtomicAccount", "Synthetic password 42!", true);
    var before = File.ReadAllBytes(path);
    var attributes = File.GetAttributes(path);
    File.SetAttributes(path, attributes | FileAttributes.ReadOnly);
    var rejected = false;
    try
    {
        try { store.Save(@"F:\Synthetic\Other", "OtherAtomicAccount", "Synthetic replacement 43!", true); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { rejected = true; }
        Require(rejected, "Read-only destination did not reject replacement");
        Require(File.ReadAllBytes(path).AsSpan().SequenceEqual(before), "Failed replacement damaged the previous settings");
    }
    finally { File.SetAttributes(path, attributes); }
    Require(!Directory.EnumerateFiles(Path.GetDirectoryName(path)!, "*.tmp").Any(), "Failed save retained a temporary credential file");
    Require(Required(new LauncherSettingsStore(path).Load()).Password == "Synthetic password 42!", "Previous saved credential could not be reopened after failure");
}

void CheckCredentialRecovery(string path, string clientPath, string account, string rejectedCiphertext)
{
    var loaded = Required(new LauncherSettingsStore(path).Load());
    Require(loaded.Settings.ClientPath == clientPath && loaded.Settings.Account == account, "Credential recovery changed identity");
    Require(loaded.CredentialUnavailable && loaded.Password is null, "Invalid credential did not report safe recovery");
    Require(!loaded.Settings.RememberPassword && loaded.Settings.ProtectedPassword is null, "Invalid credential remained enabled in memory");
    Require(!File.ReadAllText(path).Contains(rejectedCiphertext, StringComparison.Ordinal), "Invalid ciphertext remained on disk");
    CheckRemoved(path, clientPath, account);
}

void TestFormOptOut() => RunSta(() =>
{
    var fakeWorkspace = Path.Combine(temporary, "form-optout");
    var path = Path.Combine(fakeWorkspace, "work", "runtime", "launcher.json");
    const string name = "FormOptOutAccount";
    const string secret = "Synthetic form password 42!";
    new LauncherSettingsStore(path).Save(@"F:\Synthetic\Impact", name, secret, true);
    using var form = new LauncherForm(fakeWorkspace);
    Require(!form.Visible, "Form unexpectedly opened a visible window");
    var account = FormField<TextBox>(form, "account");
    var password = FormField<TextBox>(form, "password");
    var remember = FormField<CheckBox>(form, "rememberPassword");
    Require(account.Text == name && password.Text == secret && remember.Checked, "Form did not restore remembered credentials");
    Require(password.UseSystemPasswordChar, "Form revealed password characters");
    var previousCiphertext = ReadStored(path).ProtectedPassword!;
    remember.Checked = false;
    Require(!remember.Checked, "Form ignored remember-password opt-out");
    CheckRemoved(path, @"F:\Synthetic\Impact", name);
    Require(!File.ReadAllText(path).Contains(previousCiphertext, StringComparison.Ordinal), "Form opt-out retained the saved ciphertext");
});

void TestFormAccountChange() => RunSta(() =>
{
    var fakeWorkspace = Path.Combine(temporary, "form-accountchange");
    var path = Path.Combine(fakeWorkspace, "work", "runtime", "launcher.json");
    const string oldAccount = "FormOldAccount";
    new LauncherSettingsStore(path).Save(@"F:\Synthetic\Impact", oldAccount, "Synthetic form password 42!", true);
    using var form = new LauncherForm(fakeWorkspace);
    Require(!form.Visible, "Form unexpectedly opened a visible window");
    var account = FormField<TextBox>(form, "account");
    var password = FormField<TextBox>(form, "password");
    var remember = FormField<CheckBox>(form, "rememberPassword");
    Require(password.Text.Length > 0 && remember.Checked, "Fixture did not load remembered credentials");
    account.Text = "FormNewAccount";
    Require(account.Text == "FormNewAccount" && password.Text.Length == 0 && !remember.Checked, "Changing account retained the prior password or remember flag");
    // Editing the account field is not authentication; the prior saved identity stays intact.
    CheckRemoved(path, @"F:\Synthetic\Impact", oldAccount);
});

void CheckRemoved(string path, string clientPath, string account)
{
    var saved = ReadStored(path);
    Require(saved.ClientPath == clientPath && saved.Account == account, "Credential removal changed identity");
    Require(!saved.RememberPassword && saved.ProtectedPassword is null, "Stored credential was not removed");
    var loaded = Required(new LauncherSettingsStore(path).Load());
    Require(loaded.Password is null && !loaded.CredentialUnavailable, "Removed credential was still used or reported damaged");
}

void TestServerManagementRejected() => RunSta(() =>
{
    var fakeWorkspace = Path.Combine(temporary, "server-management-rejected");
    var scripts = Path.Combine(fakeWorkspace, "scripts", "dev");
    Directory.CreateDirectory(scripts);
    var marker = Path.Combine(scripts, "server-started.txt");
    File.WriteAllText(Path.Combine(scripts, "local_server.ps1"), "Set-Content -LiteralPath (Join-Path $PSScriptRoot 'server-started.txt') 'unexpected'");
    using var form = new LauncherForm(fakeWorkspace);
    var rejected = false;
    try { RunFormScript(form, "local_server.ps1", "-Mode", "start").GetAwaiter().GetResult(); }
    catch (Exception error) when (error.GetBaseException().GetType().Name == "LauncherOperationException") { rejected = true; }
    Require(rejected, "Launcher allowed a service-management script");
    Require(!File.Exists(marker), "Launcher executed a service-management script");
});

void TestScriptOutput() => RunSta(() =>
{
    var fakeWorkspace = Path.Combine(temporary, "script-output");
    var scripts = Path.Combine(fakeWorkspace, "scripts", "dev");
    Directory.CreateDirectory(scripts);
    File.Copy(Path.Combine(workspace, "scripts", "dev", "launcher_prepare.ps1"), Path.Combine(scripts, "launcher_prepare.ps1"));
    File.WriteAllText(Path.Combine(scripts, "prepare_local_client.ps1"), "Write-Output 'F:\\Synthetic Client\\runtime'; [Console]::Error.WriteLine('Synthetic diagnostic')");
    using var form = new LauncherForm(fakeWorkspace);
    var operation = RunFormScript(form, "prepare_local_client.ps1");
    Require(operation.Wait(TimeSpan.FromSeconds(8)), "Preparation script did not finish");
    Require(operation.Result == @"F:\Synthetic Client\runtime", "Runtime path output changed");
});

static Task<string> RunFormScript(LauncherForm form, string script, params string[] arguments) => Task.Run(async () =>
{
    var method = typeof(LauncherForm).GetMethod("ScriptAsync", BindingFlags.Instance | BindingFlags.NonPublic)!;
    return await (Task<string>)method.Invoke(form, [script, arguments])!;
});

LauncherSettings ReadStored(string path) => JsonSerializer.Deserialize<LauncherSettings>(File.ReadAllText(path))
    ?? throw new InvalidOperationException("Expected saved settings");

string CasePath(string name)
{
    var directory = Path.Combine(temporary, name);
    Directory.CreateDirectory(directory);
    return Path.Combine(directory, "launcher.json");
}

static LoadedLauncherSettings Required(LoadedLauncherSettings? loaded) => loaded ?? throw new InvalidOperationException("Expected loaded settings");

static TControl FormField<TControl>(LauncherForm form, string name) where TControl : Control =>
    typeof(LauncherForm).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(form) as TControl
        ?? throw new InvalidOperationException("Expected launcher control is missing");

static void RunSta(Action operation)
{
    Exception? failure = null;
    var thread = new Thread(() =>
    {
        try { operation(); }
        catch (Exception error) { failure = error; }
    })
    { IsBackground = true };
    thread.SetApartmentState(ApartmentState.STA);
    thread.Start();
    Require(thread.Join(TimeSpan.FromSeconds(20)), "STA control test did not finish");
    if (failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
}

static byte[] AccountEntropy(string account) => SHA256.HashData(new UTF8Encoding(false, true).GetBytes("Impact.Launcher.Password.v1\0" + account));

static void Require(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

static void Expect<TException>(Action operation) where TException : Exception
{
    try { operation(); }
    catch (TException) { return; }
    throw new InvalidOperationException("Expected rejection was not raised");
}
