namespace Impact.Launcher;

public sealed partial class LauncherForm
{
    private readonly CheckBox showPassword = new() { Text = "显示", Appearance = Appearance.Button, TextAlign = ContentAlignment.MiddleCenter };
    private readonly Label activity = LauncherAppearance.Label("等待登录", 8.5f);
    private readonly ProgressBar activityProgress = new() { Dock = DockStyle.Bottom, Height = 3, Style = ProgressBarStyle.Marquee, Visible = false };

    private void InitializeLauncherLayout()
    {
        SuspendLayout();
        Text = "源神启动 · 本地登录器";
        Font = new Font("Microsoft YaHei UI", 9.5f);
        ForeColor = LauncherAppearance.Ink;
        BackColor = Color.White;
        ClientSize = new Size(940, 660);
        MinimumSize = new Size(900, 690);
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        StartPosition = FormStartPosition.CenterScreen;
        MaximizeBox = false;
        ShowIcon = false;

        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 270));
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.Controls.Add(new LauncherBrandPanel(), 0, 0);

        var content = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 15,
            Padding = new Padding(30, 24, 30, 20), Margin = Padding.Empty,
        };
        content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        foreach (var height in new[] { 66, 22, 44, 10, 22, 44, 34, 48, 20, 24, 40, 28, 24 })
            content.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
        content.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        content.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));

        var header = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 2, ColumnCount = 1, Margin = Padding.Empty };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        header.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
        header.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        header.Controls.Add(LauncherAppearance.Label("登录游戏", 20, true), 0, 0);
        header.Controls.Add(LauncherAppearance.Label("使用本地账号，继续你的冒险。"), 0, 1);
        content.Controls.Add(header, 0, 0);

        content.Controls.Add(LauncherAppearance.Label("账号", bold: true), 0, 1);
        account.PlaceholderText = "输入本地账号";
        content.Controls.Add(LauncherAppearance.Field(account, "本地账号"), 0, 2);
        content.Controls.Add(LauncherAppearance.Label("密码", bold: true), 0, 4);
        password.PlaceholderText = "输入密码";

        var passwordRow = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
        passwordRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        passwordRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 62));
        passwordRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        passwordRow.Controls.Add(LauncherAppearance.Field(password, "本地密码"), 0, 0);
        showPassword.Dock = DockStyle.Fill;
        showPassword.Margin = new Padding(8, 0, 0, 0);
        showPassword.FlatStyle = FlatStyle.Flat;
        showPassword.FlatAppearance.BorderColor = LauncherAppearance.Border;
        showPassword.ForeColor = LauncherAppearance.Accent;
        showPassword.BackColor = Color.White;
        showPassword.Cursor = Cursors.Hand;
        showPassword.AccessibleName = "显示密码";
        showPassword.CheckedChanged += (_, _) =>
        {
            password.UseSystemPasswordChar = !showPassword.Checked;
            showPassword.Text = showPassword.Checked ? "隐藏" : "显示";
            showPassword.AccessibleName = showPassword.Checked ? "隐藏密码" : "显示密码";
        };
        passwordRow.Controls.Add(showPassword, 1, 0);
        content.Controls.Add(passwordRow, 0, 5);

        var options = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
        options.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        options.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 112));
        rememberPassword.Margin = Padding.Empty;
        rememberPassword.Cursor = Cursors.Hand;
        rememberPassword.ForeColor = LauncherAppearance.Muted;
        options.Controls.Add(rememberPassword, 0, 0);
        LauncherAppearance.Button(register, quiet: true);
        register.Text = "注册新账号";
        register.Dock = DockStyle.Fill;
        options.Controls.Add(register, 1, 0);
        content.Controls.Add(options, 0, 6);

        LauncherAppearance.Button(launch, primary: true);
        launch.Dock = DockStyle.Fill;
        launch.AccessibleName = "登录并启动游戏";
        content.Controls.Add(launch, 0, 7);
        content.Controls.Add(LauncherAppearance.Label("客户端目录", bold: true), 0, 9);
        var pathRow = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
        pathRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        pathRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 88));
        pathRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        clientPath.Font = new Font("Microsoft YaHei UI", 9);
        pathRow.Controls.Add(LauncherAppearance.Field(clientPath, "游戏客户端目录"), 0, 0);
        LauncherAppearance.Button(browse);
        browse.Text = "选择目录";
        browse.Dock = DockStyle.Fill;
        browse.Margin = new Padding(8, 0, 0, 0);
        pathRow.Controls.Add(browse, 1, 0);
        content.Controls.Add(pathRow, 0, 10);
        LauncherAppearance.Button(restore, quiet: true);
        restore.Text = "恢复官服连接配置";
        restore.Dock = DockStyle.Left;
        restore.Width = 150;
        restore.TextAlign = ContentAlignment.MiddleLeft;
        restore.Font = new Font("Microsoft YaHei UI", 8.5f);
        var localeRow = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1, Margin = Padding.Empty };
        localeRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 72));
        localeRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        localeRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 166));
        localeRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        localeRow.Controls.Add(LauncherAppearance.Label("游戏语言"), 0, 0);
        language.AccessibleName = "游戏语言";
        language.DisplayMember = "Value";
        language.ValueMember = "Key";
        language.BindingContext = new BindingContext();
        language.DataSource = LauncherSettingsStore.Languages.ToArray();
        language.Margin = new Padding(0, 0, 12, 0);
        localeRow.Controls.Add(language, 1, 0);
        localeRow.Controls.Add(restore, 2, 0);
        content.Controls.Add(localeRow, 0, 11);

        content.Controls.Add(LauncherAppearance.Label("运行记录", 9, true), 0, 12);
        status.BorderStyle = BorderStyle.None;
        status.BackColor = Color.FromArgb(245, 248, 251);
        status.ForeColor = LauncherAppearance.Muted;
        status.Font = new Font("Microsoft YaHei UI", 8.5f);
        status.AccessibleName = "登录和游戏启动记录";
        status.Margin = Padding.Empty;
        var logFrame = new Panel { Dock = DockStyle.Fill, BackColor = status.BackColor, Padding = new Padding(10, 8, 10, 8), Margin = Padding.Empty };
        logFrame.Controls.Add(status);
        content.Controls.Add(logFrame, 0, 13);
        activity.AutoEllipsis = true;
        var footer = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty };
        footer.Controls.Add(activity);
        footer.Controls.Add(activityProgress);
        content.Controls.Add(footer, 0, 14);
        root.Controls.Add(content, 1, 0);
        Controls.Add(root);
        ResumeLayout(true);
    }
}
