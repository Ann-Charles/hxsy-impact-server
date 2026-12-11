using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Impact.Launcher;

public sealed partial class LauncherForm : Form
{
    private readonly string workspace;
    private readonly TextBox clientPath = new() { Dock = DockStyle.Fill };
    private readonly ComboBox language = new() { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly TextBox account = new() { Dock = DockStyle.Fill, MaxLength = 32 };
    private readonly TextBox password = new() { Dock = DockStyle.Fill, MaxLength = 128, UseSystemPasswordChar = true };
    private readonly CheckBox rememberPassword = new() { Text = "记住密码", AutoSize = true, Anchor = AnchorStyles.Left };
    private readonly TextBox status = new() { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical };
    private readonly Button launch = new() { Text = "登录并启动游戏", AutoSize = true };
    private readonly Button register = new() { Text = "注册本地账号", AutoSize = true };
    private readonly Button restore = new() { Text = "恢复官服连接配置", AutoSize = true };
    private readonly Button browse = new() { Text = "浏览…", AutoSize = true };
    private readonly LocalAuthenticationClient authentication = new();
    private readonly CancellationTokenSource lifetime = new();
    private readonly LauncherSettingsStore settings;
    private bool loadingSettings;

    public LauncherForm(string workspace, bool launchOnShown = false)
    {
        this.workspace = workspace;
        settings = new LauncherSettingsStore(Path.Combine(workspace, "work", "runtime", "launcher.json"));
        InitializeLauncherLayout();
        browse.Click += (_, _) =>
        {
            using var dialog = new FolderBrowserDialog { SelectedPath = clientPath.Text };
            if (dialog.ShowDialog(this) == DialogResult.OK) clientPath.Text = dialog.SelectedPath;
        };
        AcceptButton = launch;
        launch.Click += async (_, _) => await RunUiAsync(LaunchAsync);
        register.Click += async (_, _) => await RegisterAsync();
        restore.Click += async (_, _) => await RunUiAsync(async () =>
        {
            await ScriptAsync("client_endpoint.ps1", "-Mode", "restore", "-ClientPath", clientPath.Text);
            Append("官服连接配置已恢复。");
        });
        LoadSettings();
        language.SelectedValueChanged += (_, _) =>
        {
            if (loadingSettings || language.SelectedValue is not string selected) return;
            try { settings.SaveLanguage(clientPath.Text.Trim(), account.Text.Trim(), selected); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
            {
                Append("语言选择未能保存，请检查登录器配置文件权限后重试。");
            }
        };
        rememberPassword.CheckedChanged += (_, _) =>
        {
            if (!loadingSettings && !rememberPassword.Checked) ForgetSavedPassword();
        };
        account.TextChanged += (_, _) =>
        {
            if (loadingSettings) return;
            password.Clear();
            showPassword.Checked = false;
            loadingSettings = true;
            rememberPassword.Checked = false;
            loadingSettings = false;
            ForgetSavedPassword();
        };
        Append("准备就绪。填写账号密码后登录，新账号请先注册。");
        if (launchOnShown)
            Shown += async (_, _) =>
            {
                if (rememberPassword.Checked && password.Text.Length > 0)
                    await RunUiAsync(LaunchAsync);
                else
                {
                    Append("请输入本地密码后点击登录；勾选记住密码可在下次自动填入。");
                    password.Focus();
                }
            };
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        lifetime.Cancel();
        authentication.Dispose();
        lifetime.Dispose();
        base.OnFormClosed(e);
    }

    private void LoadSettings()
    {
        LoadedLauncherSettings? saved = null;
        try
        {
            saved = settings.Load();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            Append("已有登录器配置无法读取，已使用默认客户端目录。重新登录后会保存目录和账号。");
        }
        loadingSettings = true;
        clientPath.Text = saved?.Settings.ClientPath ?? @"F:\GAME\hxsy\AuraKingdom_Impact";
        language.SelectedValue = saved?.Settings.Language ?? "TW";
        account.Text = saved?.Settings.Account ?? "localplayer";
        rememberPassword.Checked = saved?.Settings.RememberPassword == true;
        password.Text = saved?.Password ?? string.Empty;
        loadingSettings = false;
        if (saved?.CredentialUnavailable == true)
            Append("保存的密码无法读取，已清除。请重新输入后勾选记住密码。");
    }

    private async Task RunUiAsync(Func<Task> operation)
    {
        SetBusy(true);
        try { await operation(); }
        catch (LocalAuthenticationException exception) { Append("失败：" + exception.Message); }
        catch (LauncherOperationException exception) { Append("失败：" + exception.Message); }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
        // Never display raw exception text: it can include a request body or local secrets.
        catch (Exception ex) { Append($"失败：本地操作未能完成（{ex.GetType().Name}: {ex.Message}）。请检查服务端状态和客户端目录后重试。"); }
        finally { if (!IsDisposed) SetBusy(false); }
    }

    private void SetBusy(bool busy)
    {
        launch.Enabled = register.Enabled = restore.Enabled = browse.Enabled = !busy;
        account.Enabled = password.Enabled = clientPath.Enabled = !busy;
        rememberPassword.Enabled = showPassword.Enabled = language.Enabled = !busy;
        launch.Text = busy ? "正在处理…" : "登录并启动游戏";
        activityProgress.Visible = busy;
    }

    private async Task RegisterAsync()
    {
        using var dialog = new RegistrationForm(account.Text.Trim());
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        await RunUiAsync(async () =>
        {
            var name = dialog.Account;
            var secret = dialog.Password;
            ValidateCredentials(name, secret);
            Append("连接登录服务，注册本地账号…");
            var existing = await authentication.RegisterAsync(name, secret, lifetime.Token);
            var remember = rememberPassword.Checked;
            loadingSettings = true;
            account.Text = name;
            password.Text = secret;
            loadingSettings = false;
            SaveSettings(clientPath.Text.Trim(), name, secret, remember);
            Append(existing ? "已为原本地账号设置密码，角色和物品保留。点击登录即可进入游戏。" : "注册成功。点击登录即可进入游戏。");
        });
    }

    private async Task LaunchAsync()
    {
        var name = account.Text.Trim();
        var secret = password.Text;
        ValidateCredentials(name, secret);
        if (string.IsNullOrWhiteSpace(clientPath.Text)) throw new LauncherOperationException("请选择客户端目录。");
        var source = Path.GetFullPath(clientPath.Text.Trim());
        if (!File.Exists(Path.Combine(source, "game.bin"))) throw new LauncherOperationException("客户端目录中没有 game.bin。");
        Append("连接登录服务，校验账号和密码…");
        var token = await authentication.LoginAsync(name, secret, lifetime.Token);
        SaveSettings(source, name, secret, rememberPassword.Checked);
        Append("准备独立运行目录…");
        var runtime = (await ScriptAsync("prepare_local_client.ps1", "-ClientPath", source, "-Language", (string)language.SelectedValue!)).Trim();
        File.WriteAllText(Path.Combine(runtime, "impact-local.ini"), $"[Local]\r\nAccount={name}\r\nRuntime={runtime}\r\n", System.Text.Encoding.ASCII);
        var gamePath = Path.Combine(runtime, "game.bin");
        var start = new ProcessStartInfo(gamePath) { WorkingDirectory = runtime, UseShellExecute = false };
        start.Environment["IMPACT_LOCAL_ACCOUNT"] = name;
        start.Environment["IMPACT_LOCAL_TOKEN"] = token;
        start.Environment["IMPACT_LOCAL_ROOT"] = runtime;
        // .58 MCP 0x1402F5330: -a/-p also enable a competing auto-login connection.
        // The local SDK callback carries the server-issued ticket and is the sole game login path.
        start.ArgumentList.Add("EasyFun");
        using var process = Process.Start(start) ?? throw new LauncherOperationException("游戏进程没有创建成功。");
        if (!rememberPassword.Checked) password.Clear();
        Append($"登录成功，游戏已启动（PID {process.Id}）。请点 Click Start 并选择 Local Impact。");
        await Task.Delay(2500, lifetime.Token);
        if (process.HasExited) Append($"游戏已退出（退出码 {process.ExitCode}）。日志在 {runtime}。");
    }

    private void SaveSettings(string source, string name, string secret, bool remember)
    {
        // Call only after registration/authentication succeeds; tickets are never persisted.
        settings.Save(source, name, secret, remember, (string)language.SelectedValue!);
    }

    private void ForgetSavedPassword()
    {
        try { settings.ForgetPassword(); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            Append("保存密码未能清除，请检查登录器配置文件权限后重试。");
        }
    }

    private static void ValidateCredentials(string name, string secret)
    {
        if (!Regex.IsMatch(name, "\\A[A-Za-z0-9]{1,32}\\z"))
            throw new LauncherOperationException("账号请使用 1–32 位英文字母或数字，大小写不同视为不同账号。");
        if (secret.Length is < 8 or > 128 || secret.Any(char.IsControl))
            throw new LauncherOperationException("密码请使用 8–128 个非控制字符，开头和结尾的空格也属于密码。");
    }

    private async Task<string> ScriptAsync(string script, params string[] arguments)
    {
        // The launcher prepares client files only. Service lifecycle belongs to
        // the independent service manager, including registration and --launch.
        if (script is not ("prepare_local_client.ps1" or "client_endpoint.ps1"))
            throw new LauncherOperationException("登录器只支持客户端准备操作。");
        var logPrefix = Path.Combine(workspace, "work", "logs", DateTime.Now.ToString("yyyyMMdd"),
            $"launcher-prepare-{DateTime.Now:HHmmss-fff}-{Guid.NewGuid():N}");
        var parameters = new Dictionary<string, string>();
        for (var i = 0; i < arguments.Length; i += 2) parameters.Add(arguments[i].TrimStart('-'), arguments[i + 1]);
        var info = new ProcessStartInfo(PreparationShell()) { WorkingDirectory = workspace, UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var arg in new[] { "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File",
            Path.Combine(workspace, "scripts", "dev", "launcher_prepare.ps1"), "-TargetScript", script,
            "-ArgumentsJson", JsonSerializer.Serialize(parameters), "-LogPrefix", logPrefix }) info.ArgumentList.Add(arg);
        using var process = Process.Start(info) ?? throw new LauncherOperationException("无法启动准备脚本。");
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        deadline.CancelAfter(TimeSpan.FromMinutes(2));
        var output = process.StandardOutput.ReadToEndAsync(deadline.Token);
        var error = process.StandardError.ReadToEndAsync(deadline.Token);
        string text;
        try
        {
            await process.WaitForExitAsync(deadline.Token);
            text = await output;
            _ = await error;
        }
        catch (OperationCanceledException)
        {
            // Stop only the client preparation shell owned by this operation.
            if (!process.HasExited) process.Kill();
            if (lifetime.IsCancellationRequested) throw;
            throw new LauncherOperationException("本地准备操作超时，请检查服务端状态和客户端目录后重试。");
        }
        if (process.ExitCode != 0)
            throw new LauncherOperationException(script == "prepare_local_client.ps1"
                ? "无法准备客户端副本。请先关闭已运行的本地游戏，并检查客户端目录。"
                : $"本地准备脚本失败（退出码 {process.ExitCode}），详情：{logPrefix}.err.log");
        var outLog = logPrefix + ".out.log";
        if (File.Exists(outLog))
        {
            var fromFile = File.ReadAllText(outLog, System.Text.Encoding.UTF8).Trim();
            if (!string.IsNullOrEmpty(fromFile)) return fromFile;
        }
        return text.Trim();
    }

    private static string PreparationShell()
    {
        var candidates = new[]
        {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "PowerShell", "7", "pwsh.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".cache", "codex-runtimes",
                "codex-primary-runtime", "dependencies", "native", "powershell", "pwsh.exe")
        }.Concat((Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator,
            StringSplitOptions.RemoveEmptyEntries).Select(path => Path.Combine(path.Trim('"'), "pwsh.exe")));
        return candidates.FirstOrDefault(File.Exists)
            ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "WindowsPowerShell", "v1.0", "powershell.exe");
    }

    private void Append(string message)
    {
        if (IsDisposed) return;
        status.AppendText($"[{DateTime.Now:HH:mm:ss}] {message}{Environment.NewLine}");
        var failed = message.StartsWith("失败：", StringComparison.Ordinal);
        activity.Text = failed ? "操作未完成，请查看运行记录。" : message;
        activity.ForeColor = failed ? LauncherAppearance.Error : LauncherAppearance.Muted;
    }
    private sealed class LauncherOperationException(string message) : Exception(message);

    private sealed class RegistrationForm : Form
    {
        private readonly TextBox account = new() { Dock = DockStyle.Fill, MaxLength = 32 };
        private readonly TextBox password = new() { Dock = DockStyle.Fill, MaxLength = 128, UseSystemPasswordChar = true };
        private readonly TextBox confirmation = new() { Dock = DockStyle.Fill, MaxLength = 128, UseSystemPasswordChar = true };
        public string Account => account.Text.Trim();
        public string Password => password.Text;

        public RegistrationForm(string name)
        {
            Text = "注册本地账号";
            Font = new Font("Microsoft YaHei UI", 9.5f);
            BackColor = Color.White;
            ForeColor = LauncherAppearance.Ink;
            ClientSize = new Size(500, 360);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;
            ShowIcon = false;
            StartPosition = FormStartPosition.CenterParent;
            account.Text = name;
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(24), ColumnCount = 2, RowCount = 6 };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 88));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            foreach (var height in new[] { 48, 48, 48, 48, 68, 44 })
                layout.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
            var title = LauncherAppearance.Label("创建你的本地账号", 17, true);
            layout.Controls.Add(title, 0, 0);
            layout.SetColumnSpan(title, 2);
            var inputs = new[] { account, password, confirmation };
            var labels = new[] { "账号", "密码", "确认密码" };
            for (var i = 0; i < inputs.Length; i++)
            {
                layout.Controls.Add(LauncherAppearance.Label(labels[i], bold: true), 0, i + 1);
                var field = LauncherAppearance.Field(inputs[i], labels[i]);
                field.Margin = new Padding(0, 3, 0, 3);
                layout.Controls.Add(field, 1, i + 1);
            }
            var hint = LauncherAppearance.Label("账号使用 1–32 位英文字母或数字，密码 8–128 个字符。\n已有免密账号使用同名注册，可保留原角色和物品。", 8.5f);
            layout.Controls.Add(hint, 0, 4);
            layout.SetColumnSpan(hint, 2);
            var submit = new Button { Text = "注册账号", Size = new Size(124, 40) };
            var cancel = new Button { Text = "取消", Size = new Size(80, 40), DialogResult = DialogResult.Cancel };
            LauncherAppearance.Button(submit, primary: true);
            LauncherAppearance.Button(cancel);
            cancel.Margin = new Padding(8, 0, 0, 0);
            var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, Margin = Padding.Empty };
            buttons.Controls.Add(cancel);
            buttons.Controls.Add(submit);
            layout.Controls.Add(buttons, 0, 5);
            layout.SetColumnSpan(buttons, 2);
            Controls.Add(layout);
            AcceptButton = submit;
            CancelButton = cancel;
            submit.Click += (_, _) =>
            {
                try
                {
                    ValidateCredentials(Account, Password);
                    if (!string.Equals(Password, confirmation.Text, StringComparison.Ordinal))
                        throw new LauncherOperationException("两次输入的密码不同，请重新输入。");
                    DialogResult = DialogResult.OK;
                }
                catch (LauncherOperationException exception)
                {
                    MessageBox.Show(this, exception.Message, "请检查注册信息", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            };
        }
    }
}
