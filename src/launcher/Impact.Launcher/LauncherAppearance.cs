using System.Drawing.Drawing2D;

namespace Impact.Launcher;

internal static class LauncherAppearance
{
    internal static readonly Color Ink = Color.FromArgb(30, 47, 65);
    internal static readonly Color Muted = Color.FromArgb(83, 102, 119);
    internal static readonly Color Accent = Color.FromArgb(21, 105, 113);
    internal static readonly Color Border = Color.FromArgb(207, 217, 225);
    internal static readonly Color Error = Color.FromArgb(174, 45, 55);

    internal static Label Label(string text, float size = 9.5f, bool bold = false) => new()
    {
        Text = text, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft,
        Font = new Font("Microsoft YaHei UI", size, bold ? FontStyle.Bold : FontStyle.Regular),
        ForeColor = bold ? Ink : Muted, Margin = Padding.Empty,
    };

    internal static void Button(Button button, bool primary = false, bool quiet = false)
    {
        button.AutoSize = false;
        button.FlatStyle = FlatStyle.Flat;
        button.FlatAppearance.BorderSize = quiet ? 0 : 1;
        button.FlatAppearance.BorderColor = primary ? Accent : Border;
        button.BackColor = primary ? Accent : Color.White;
        button.ForeColor = primary ? Color.White : Accent;
        button.FlatAppearance.MouseOverBackColor = primary ? Color.FromArgb(17, 88, 97) : Color.FromArgb(235, 245, 245);
        button.FlatAppearance.MouseDownBackColor = primary ? Color.FromArgb(12, 73, 80) : Color.FromArgb(218, 237, 237);
        button.UseVisualStyleBackColor = false;
        button.Cursor = Cursors.Hand;
        button.Font = new Font("Microsoft YaHei UI", 9.5f, primary ? FontStyle.Bold : FontStyle.Regular);
        button.Margin = Padding.Empty;
    }

    internal static Control Field(TextBox input, string accessibleName)
    {
        input.AccessibleName = accessibleName;
        input.BorderStyle = BorderStyle.None;
        input.BackColor = Color.FromArgb(248, 250, 252);
        input.ForeColor = Ink;
        input.Dock = DockStyle.Fill;
        input.Margin = Padding.Empty;
        return new InputFrame(input);
    }

    private sealed class InputFrame : Panel
    {
        private readonly TextBox input;

        internal InputFrame(TextBox input)
        {
            this.input = input;
            DoubleBuffered = true;
            Dock = DockStyle.Fill;
            Padding = new Padding(12, 10, 12, 8);
            Margin = Padding.Empty;
            BackColor = input.BackColor;
            Controls.Add(input);
            input.Enter += (_, _) => Invalidate();
            input.Leave += (_, _) => Invalidate();
            input.EnabledChanged += (_, _) => Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var focused = input.Focused;
            using var pen = new Pen(focused ? Accent : Border, focused ? 2 : 1);
            e.Graphics.DrawRectangle(pen, 1, 1, Width - 3, Height - 3);
        }
    }
}

// Code-drawn ornament: no image download, external font or unofficial brand logo.
internal sealed class LauncherBrandPanel : Panel
{
    internal LauncherBrandPanel()
    {
        DoubleBuffered = true;
        ResizeRedraw = true;
        BackColor = Color.FromArgb(19, 43, 62);
        Dock = DockStyle.Fill;
        Margin = Padding.Empty;
        Padding = new Padding(28);

        var wordmark = LauncherAppearance.Label("AURA KINGDOM  /  IMPACT", 8.5f, true);
        wordmark.ForeColor = Color.FromArgb(151, 210, 211);
        wordmark.Dock = DockStyle.Top;
        wordmark.Height = 32;
        var title = LauncherAppearance.Label("源神启动", 28, true);
        title.ForeColor = Color.White;
        title.Dock = DockStyle.Top;
        title.Height = 76;
        var subtitle = LauncherAppearance.Label("你的冒险，由此开始。", 10);
        subtitle.ForeColor = Color.FromArgb(184, 207, 219);
        subtitle.Dock = DockStyle.Top;
        subtitle.Height = 34;
        var footer = LauncherAppearance.Label("LOCAL IMPACT\n本地游戏客户端", 9);
        footer.ForeColor = Color.FromArgb(184, 207, 219);
        footer.Dock = DockStyle.Bottom;
        footer.Height = 64;
        Controls.Add(subtitle);
        Controls.Add(title);
        Controls.Add(wordmark);
        Controls.Add(footer);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var center = new PointF(Width / 2f, Height * .55f);
        using var orbit = new Pen(Color.FromArgb(49, 85, 105), 1);
        using var accent = new Pen(Color.FromArgb(118, 206, 201), 1.5f);
        using var star = new SolidBrush(Color.FromArgb(223, 201, 147));
        var radius = Math.Min(Width * .34f, 106);
        foreach (var scale in new[] { 1f, 1.35f, 1.7f })
            g.DrawEllipse(orbit, center.X - radius * scale, center.Y - radius * scale,
                radius * 2 * scale, radius * 2 * scale);
        var diamond = new[]
        {
            new PointF(center.X, center.Y - 65), new PointF(center.X + 43, center.Y),
            new PointF(center.X, center.Y + 65), new PointF(center.X - 43, center.Y),
        };
        g.DrawPolygon(accent, diamond);
        g.DrawLine(accent, center.X - 19, center.Y, center.X + 19, center.Y);
        g.DrawLine(accent, center.X, center.Y - 28, center.X, center.Y + 28);
        g.FillEllipse(star, center.X - 3, center.Y - radius - 3, 6, 6);
        g.FillEllipse(star, center.X + radius * .88f - 2, center.Y + radius * .48f - 2, 4, 4);
    }
}
