using System.ComponentModel;
using System.Drawing.Drawing2D;

namespace RadimHub.Shell.UI;

// SET-A (SET-01): the shared visual language of Settings forms. A page is a column of themed sections (cards) with a
// title and icon; a row puts its caption on the left and its control on the right edge, so controls of one card align.
// Short explanations are tooltips or muted hints, important notes are visible info boxes and technical text sits in a
// collapsed Podrobnosti block. Everything is plain WinForms on the Shell palette; nothing here owns data or behavior.

/// <summary>A muted explanatory text; <see cref="SettingsPage.PaintTree"/> gives it the palette's muted color.</summary>
internal sealed class MutedLabel : Label
{
    public MutedLabel() { AutoSize = true; UseMnemonic = false; }
}

/// <summary>One themed section: a rounded surface with an icon and a title above a two-column body.</summary>
internal sealed class SettingsCard : Panel
{
    internal const int Header = 46;
    internal readonly TableLayoutPanel Body = new()
    {
        Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 2,
        Margin = Padding.Empty, Padding = Padding.Empty, GrowStyle = TableLayoutPanelGrowStyle.AddRows
    };
    private ShellPalette _palette = ShellPalette.For(Contracts.HubTheme.Dark);

    internal SettingsCard(string title, HubIcon icon)
    {
        Title = title;
        Icon = icon;
        AccessibleName = title;
        AccessibleRole = AccessibleRole.Grouping;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Dock = DockStyle.Top;
        Margin = new(0, 0, 0, 14);
        Padding = new(18, Header, 18, 14);
        DoubleBuffered = true;
        ResizeRedraw = true;
        Body.ColumnStyles.Add(new(SizeType.Percent, 100));
        Body.ColumnStyles.Add(new(SizeType.AutoSize));
        Controls.Add(Body);
        // A text that grows after the first layout (a measurement, a result) must grow the card as well.
        Body.SizeChanged += (_, _) => { if (Parent is { } parent && Height != PreferredSize.Height) parent.PerformLayout(this, nameof(Bounds)); };
    }

    internal string Title { get; }
    internal HubIcon Icon { get; }

    /// <summary>SET-R02: the number of a step in a page that reads as a procedure; drawn in place of the icon.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal int? Step
    {
        get => _step;
        set { _step = value; AccessibleName = value is int n ? $"Krok {n}: {Title}" : Title; Invalidate(); }
    }
    private int? _step;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal ShellPalette Palette { get => _palette; set { _palette = value; Invalidate(); } }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        var g = e.Graphics;
        bool contrast = SystemInformation.HighContrast;
        Color canvas = Parent?.BackColor ?? _palette.Canvas;
        g.Clear(canvas);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float scale = DeviceDpi / 96f;
        var box = new RectangleF(.5f, .5f, Width - 1.5f, Height - 1.5f);
        using var path = HubDrawing.Rounded(box, 8 * scale);
        using (var fill = new SolidBrush(contrast ? SystemColors.Window : BackColor)) g.FillPath(fill, path);
        using (var edge = new Pen(contrast ? SystemColors.WindowText : _palette.Border)) g.DrawPath(edge, path);
        Color ink = contrast ? SystemColors.WindowText : _palette.Text;
        Color mark = contrast ? SystemColors.Highlight : _palette.AccentLight;
        if (_step is int step)
        {
            // A filled accent disc with the number, the same place and size as the icon.
            var disc = new RectangleF(16 * scale, 13 * scale, 22 * scale, 22 * scale);
            using (var fill = new SolidBrush(contrast ? SystemColors.Highlight : _palette.Accent)) g.FillEllipse(fill, disc);
            using var digits = HubDrawing.Font(12.5f * scale, FontStyle.Bold);
            HubDrawing.Text(g, step.ToString(System.Globalization.CultureInfo.InvariantCulture), digits,
                contrast ? SystemColors.HighlightText : _palette.PrimaryText, disc, alignment: StringAlignment.Center);
        }
        else HubDrawing.Icon(g, Icon, new RectangleF(18 * scale, 15 * scale, 18 * scale, 18 * scale), mark, 1.6f);
        using var font = HubDrawing.Font(14.5f * scale, FontStyle.Bold);
        HubDrawing.Text(g, Title, font, ink, new RectangleF(44 * scale, 10 * scale, Width - 60 * scale, 28 * scale));
    }
}

/// <summary>A visible info box for information needed to decide (SET-01); a warning uses an amber bar and icon.</summary>
internal sealed class SettingsInfo : Panel
{
    internal readonly Label Message = new() { AutoSize = true, UseMnemonic = false, Dock = DockStyle.Top, Margin = Padding.Empty };
    private ShellPalette _palette = ShellPalette.For(Contracts.HubTheme.Dark);

    internal SettingsInfo(string text, bool warning)
    {
        _warning = warning;
        Message.Text = text;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Dock = DockStyle.Top;
        Margin = new(0, 4, 0, 8);
        Padding = new(40, 10, 12, 10);
        DoubleBuffered = true;
        ResizeRedraw = true;
        AccessibleRole = AccessibleRole.StaticText;
        Controls.Add(Message);
        Message.TextChanged += (_, _) => Visible = Message.Text.Length > 0;
        Visible = text.Length > 0;
        SizeChanged += (_, _) => Fit();
    }

    /// <summary>An amber warning rather than an information (SET-R02: a result box switches between the two).</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal bool Warning { get => _warning; set { _warning = value; Palette = _palette; } }
    private bool _warning;
    internal Color Ink => SystemInformation.HighContrast ? SystemColors.Highlight
        : Warning ? _palette.IsDark ? Color.FromArgb(0xF5, 0xB5, 0x4A) : Color.FromArgb(0x9A, 0x5B, 0x00) : _palette.AccentLight;
    internal Color Tint => SystemInformation.HighContrast ? SystemColors.Window
        : Blend(_palette.Chrome, Ink, _palette.IsDark ? 12 : 9);

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal ShellPalette Palette { get => _palette; set { _palette = value; BackColor = Tint; Message.BackColor = Tint; Invalidate(); } }

    private void Fit()
    {
        var size = new Size(Math.Max(30, ClientSize.Width - Padding.Horizontal), 0);
        if (Message.MaximumSize != size) Message.MaximumSize = size;
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? _palette.Chrome);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float scale = DeviceDpi / 96f;
        using var path = HubDrawing.Rounded(new RectangleF(.5f, .5f, Width - 1.5f, Height - 1.5f), 6 * scale);
        using (var fill = new SolidBrush(Tint)) g.FillPath(fill, path);
        using (var bar = new SolidBrush(Ink)) g.FillRectangle(bar, 0, 6 * scale, 3 * scale, Math.Max(0, Height - 12 * scale));
        HubDrawing.Icon(g, Warning ? HubIcon.Warning : HubIcon.Info, new RectangleF(12 * scale, 10 * scale, 18 * scale, 18 * scale), Ink, 1.7f);
    }

    private static Color Blend(Color a, Color b, int percent) => Color.FromArgb(
        (a.R * (100 - percent) + b.R * percent) / 100, (a.G * (100 - percent) + b.G * percent) / 100,
        (a.B * (100 - percent) + b.B * percent) / 100);
}

/// <summary>A collapsed Podrobnosti block for technical text; the header is a keyboard-operable button.</summary>
internal sealed class SettingsDetails : Panel
{
    internal readonly DetailsHeader Header;
    internal readonly TableLayoutPanel Body = new()
    {
        Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 2, Visible = false,
        Margin = Padding.Empty, Padding = new(22, 2, 0, 4), GrowStyle = TableLayoutPanelGrowStyle.AddRows
    };

    internal SettingsDetails(string title, string name)
    {
        Name = name;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Dock = DockStyle.Top;
        Margin = new(0, 2, 0, 4);
        Body.ColumnStyles.Add(new(SizeType.Percent, 100));
        Body.ColumnStyles.Add(new(SizeType.AutoSize));
        Header = new DetailsHeader(title) { Name = name + "Toggle", Dock = DockStyle.Top };
        Header.Click += (_, _) => Expanded = !Expanded;
        Controls.Add(Body);
        Controls.Add(Header);
    }

    internal event EventHandler? ExpandedChanged;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal bool Expanded
    {
        get => Body.Visible;
        set
        {
            if (Body.Visible == value) return;
            Body.Visible = value;
            Header.Expanded = value;
            ExpandedChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    internal sealed class DetailsHeader : HubButton
    {
        private bool _expanded;
        internal DetailsHeader(string text)
        {
            Text = text;
            Height = 34;
            Describe(false);
        }

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        internal bool Expanded { get => _expanded; set { _expanded = value; Describe(value); Invalidate(); } }

        private void Describe(bool expanded)
        {
            AccessibleName = Text + (expanded ? ", rozbaleno" : ", sbaleno");
            AccessibleDescription = expanded ? "Skryje podrobnosti" : "Zobrazí podrobnosti";
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Color back = Parent?.BackColor ?? Palette.Chrome;
            g.Clear(back);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float scale = DeviceDpi / 96f, h = Height;
            Color ink = SystemInformation.HighContrast ? SystemColors.ControlText : Hovered ? Palette.Text : Palette.AccentLight;
            using var pen = new Pen(ink, 1.6f * scale) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
            float cx = 9 * scale, cy = h / 2;
            if (_expanded) g.DrawLines(pen, [new PointF(cx - 4 * scale, cy - 2 * scale), new PointF(cx, cy + 2 * scale), new PointF(cx + 4 * scale, cy - 2 * scale)]);
            else g.DrawLines(pen, [new PointF(cx - 2 * scale, cy - 4 * scale), new PointF(cx + 2 * scale, cy), new PointF(cx - 2 * scale, cy + 4 * scale)]);
            using var font = HubDrawing.Font(13 * scale, FontStyle.Bold);
            HubDrawing.Text(g, Text, font, ink, new RectangleF(22 * scale, 0, Width - 24 * scale, h));
            if (Focused && ShowFocusCues)
            {
                using var focus = new Pen(Palette.AccentLight, 1.5f * scale);
                using var path = HubDrawing.Rounded(new RectangleF(1.5f, 1.5f, Width - 3, h - 3), 5 * scale);
                g.DrawPath(focus, path);
            }
        }
    }
}

/// <summary>
/// SET-12: one flat item of the Settings menu. It stays a <see cref="HubButton"/> (keyboard, accessibility, existing
/// automation names); <see cref="FluentButton.Primary"/> keeps meaning the active section. The active item gets a quiet
/// accent fill and a vertical accent line, hover only a subtle fill.
/// </summary>
internal sealed class SettingsNavItem : HubButton
{
    internal SettingsNavItem(string name, string text, HubIcon icon)
    {
        Name = name;
        Text = AccessibleName = text;
        Icon = icon;
        Height = 40;
        Margin = new(0, 0, 0, 3);
        Dock = DockStyle.Top;
    }

    /// <summary>The background of the menu column.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Color Surface { get; set; } = ShellPalette.For(Contracts.HubTheme.Dark).Chrome;

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        bool contrast = SystemInformation.HighContrast;
        Color back = contrast ? SystemColors.Window : Surface;
        Color text = contrast ? SystemColors.WindowText : Palette.Text;
        Color accent = contrast ? SystemColors.Highlight : Palette.AccentLight;
        g.Clear(back);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float scale = DeviceDpi / 96f, w = Width, h = Height;
        bool active = Primary;
        int fill = active ? Palette.IsDark ? 16 : 12 : Hovered || Pressed ? 7 : 0;
        if (fill > 0 && !contrast)
        {
            using var brush = new SolidBrush(Blend(back, active ? Palette.Accent : text, fill));
            using var path = HubDrawing.Rounded(new RectangleF(.5f, .5f, w - 1, h - 1), 6 * scale);
            g.FillPath(brush, path);
        }
        if (active)
        {
            using var line = new SolidBrush(accent);
            using var bar = HubDrawing.Rounded(new RectangleF(1 * scale, 9 * scale, 3 * scale, h - 18 * scale), 1.5f * scale);
            g.FillPath(line, bar);
        }
        Color ink = !Enabled ? Palette.Muted : active ? text : Blend(Palette.Muted, text, 45);
        if (Icon is HubIcon icon)
            HubDrawing.Icon(g, icon, new RectangleF(14 * scale, (h - 19 * scale) / 2, 19 * scale, 19 * scale), active ? accent : ink, 1.6f);
        using var font = HubDrawing.Font(14 * scale, active ? FontStyle.Bold : FontStyle.Regular);
        HubDrawing.Text(g, Text, font, ink, new RectangleF(44 * scale, 0, w - 50 * scale, h));
        if (Focused && ShowFocusCues)
        {
            using var pen = new Pen(accent, 1.5f * scale);
            using var focus = HubDrawing.Rounded(new RectangleF(1.5f, 1.5f, w - 3, h - 3), 5 * scale);
            g.DrawPath(pen, focus);
        }
    }

    private static Color Blend(Color a, Color b, int percent) => Color.FromArgb(
        (a.R * (100 - percent) + b.R * percent) / 100, (a.G * (100 - percent) + b.G * percent) / 100,
        (a.B * (100 - percent) + b.B * percent) / 100);
}

/// <summary>The title of the Settings menu: the vector gear and the word Nastavení.</summary>
internal sealed class SettingsTitle : Control
{
    private ShellPalette _palette = ShellPalette.For(Contracts.HubTheme.Dark);
    internal SettingsTitle()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Text = "Nastavení";
        AccessibleName = "Nastavení";
        AccessibleRole = AccessibleRole.StaticText;
        TabStop = false;
        Height = 58;
        Dock = DockStyle.Top;
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal ShellPalette Palette { get => _palette; set { _palette = value; Invalidate(); } }

    private static readonly ModuleVisualProfile SettingsProfile = ModuleVisualProfile.For(HubHeader.SettingsId);

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        bool contrast = SystemInformation.HighContrast;
        g.Clear(contrast ? SystemColors.Window : BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float scale = DeviceDpi / 96f;
        // SET-R17: the heading shows the gear of the Settings identity (monochrome in high contrast).
        var mark = new RectangleF(12 * scale, (Height - 28 * scale) / 2, 28 * scale, 28 * scale);
        if (contrast) ModuleIllustration.DrawContrastGlyph(g, mark, SettingsProfile);
        else ModuleIllustration.DrawGlyph(g, mark, SettingsProfile, _palette);
        using var font = HubDrawing.Font(19 * scale, FontStyle.Bold);
        HubDrawing.Text(g, Text, font, contrast ? SystemColors.WindowText : _palette.Text, new RectangleF(46 * scale, 0, Width - 50 * scale, Height));
    }
}
