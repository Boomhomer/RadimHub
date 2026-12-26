using System.ComponentModel;
using RadimHub.Controls;

namespace RadimHub.Modules.ArchiveTool.UI;

/// <summary>The settings of a page: a scrolling column with captions; the main button of the page stays under it.</summary>
internal sealed class SettingsPanel : Panel
{
    private readonly List<Label> _captions = [], _sections = [];
    private readonly List<Panel> _rules = [];
    private readonly Font _bold = new("Segoe UI", 9.5f, FontStyle.Bold);
    public ModuleSidebarStack Stack { get; } = new() { Dock = DockStyle.None, Padding = new(18, 18, 18, 8) };
    public Panel Footer { get; } = new();

    public SettingsPanel(string name)
    {
        Name = name;
        DoubleBuffered = true;
        ResizeRedraw = true;
        AccessibleName = "Nastavení";
        Controls.AddRange([Stack, Footer]);
        Stack.TabIndex = 0;
        Footer.TabIndex = 1;
    }

    public void Section(string title)
    {
        var rule = new Panel { Height = 1, Margin = new(0, 16, 0, 14), TabStop = false };
        var label = new Label { Text = title, Font = _bold, Height = 22, Margin = new(0, 0, 0, 8), UseMnemonic = false };
        _rules.Add(rule);
        _sections.Add(label);
        Stack.Controls.AddRange([rule, label]);
    }

    /// <summary>Adds a field with its caption above it.</summary>
    public Label? Add(Control field, string? caption = null, int below = 12)
    {
        Label? label = null;
        if (caption is not null)
        {
            _captions.Add(label = new Label { Text = caption, Height = 21, Margin = Padding.Empty, UseMnemonic = false });
            Stack.Controls.Add(label);
            field.AccessibleName = caption;
        }
        // The native list paints a new choice over the drawn field, so the field is painted again.
        if (field is FluentComboBox combo) combo.SelectedIndexChanged += (_, _) => combo.Invalidate();
        field.Margin = new(0, 0, 0, below);
        Stack.Controls.Add(field);
        return label;
    }

    public void Hint(string text, int height)
    {
        var label = new Label { Text = text, Height = height, Margin = new(0, 4, 0, 0), UseMnemonic = false };
        _captions.Add(label);
        Stack.Controls.Add(label);
    }

    public void ApplyTheme(ArchiveLook look)
    {
        // The stack is a shared control with the panel colour; high contrast has one surface.
        BackColor = Stack.BackColor = Footer.BackColor = look.Tokens.Panel;
        ForeColor = look.Tokens.Text;
        PanelScroll.ApplyTheme(Stack, look.Dark);
        foreach (var label in _captions) label.ForeColor = look.Tokens.Muted;
        foreach (var label in _sections) label.ForeColor = look.Tokens.Text;
        foreach (var rule in _rules) rule.BackColor = look.Tokens.Border;
        foreach (Control field in Stack.Controls)
            switch (field)
            {
                case FluentComboBox combo: look.Apply(combo); break;
                case FluentTextBox box: look.Apply(box); break;
                case ChoicePair pair: pair.ApplyTheme(look, BackColor); break;
                case PathField path: path.BackColor = BackColor; look.Apply(path.Box); look.Apply(path.Pick); break;
                case FluentToggle toggle: toggle.BackColor = BackColor; toggle.ForeColor = look.Tokens.Text; toggle.Accent = look.Accent; break;
            }
        _border = look.Tokens.Border;
        Invalidate(true);
    }

    private Color _border;
    /// <summary>In a narrow window the panel stands in the place of the list and has a frame instead of the button.</summary>
    [DefaultValue(false)] public bool Framed { get; set; }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        if (Footer is null) return;
        int footer = Framed ? 0 : LogicalToDeviceUnits(68), edge = 1;
        Stack.SetBounds(edge, edge, Math.Max(1, Width - edge - (Framed ? edge : 0)), Math.Max(1, Height - footer - 2 * edge));
        Footer.Visible = !Framed;
        Footer.SetBounds(edge, Height - footer + edge, Math.Max(1, Width - edge), Math.Max(1, footer - edge));
        int pad = LogicalToDeviceUnits(18), height = LogicalToDeviceUnits(40);
        foreach (Control button in Footer.Controls) button.SetBounds(pad - edge, (Footer.Height - height) / 2, Math.Max(1, Footer.Width - 2 * pad + edge), height);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        using var pen = new Pen(_border);
        if (Framed) { e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1); return; }
        e.Graphics.DrawLine(pen, 0, 0, 0, Height);
        int y = Height - LogicalToDeviceUnits(68);
        e.Graphics.DrawLine(pen, 0, y, Width, y);
    }

    protected override void Dispose(bool disposing) { base.Dispose(disposing); if (disposing) _bold.Dispose(); }
}

/// <summary>
/// The common layout of the four pages: header with the tools, the list, the card under it and, where the page has them,
/// the settings on the right. In a narrow window the settings hide behind the button Nastavení and the main button
/// moves to the card, so it stays available.
/// </summary>
internal sealed class ArchivePage : Panel
{
    internal const int PanelWidth = 296, MinimumList = 520, Edge = 22;

    private readonly Label _title = new() { AutoSize = false, UseMnemonic = false, TextAlign = ContentAlignment.MiddleLeft, Font = new Font("Segoe UI", 14f, FontStyle.Bold) };
    private readonly Label _subtitle = new() { AutoSize = false, UseMnemonic = false, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft };
    private readonly ToolTip _tips = new();
    private readonly IconButton? _toggle;
    private bool _arranging, _settingsShown;
    private Control? _banner;

    public ArchiveTable Table { get; }
    public ArchiveCard Card { get; }
    public SettingsPanel? Settings { get; }
    public IconButton Main { get; }
    public IconButton Cancel { get; }
    public IconButton[] Tools { get; }
    /// <summary>Other actions of the card, left of the main button.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public IconButton[] More { get; init; } = [];
    /// <summary>A row between the header and the list, and a tree left of the list, shown with a loaded archive.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Control? Bar { get; init; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Control? Tree { get; init; }

    public ArchivePage(string prefix, string title, ArchiveTable table, IconButton main, IconButton[] tools, SettingsPanel? settings)
    {
        Name = prefix + "Page";
        Dock = DockStyle.Fill;
        DoubleBuffered = true;
        AccessibleName = title;
        Table = table;
        Main = main;
        main.Primary = true;
        main.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
        Tools = tools;
        Settings = settings;
        Card = new(prefix);
        Cancel = new(prefix + "Cancel", "Zrušit úlohu", ArchiveIcons.Cancel) { Offered = false };
        _title.Text = title;
        _title.Name = prefix + "Title";
        _subtitle.Name = prefix + "Count";
        Controls.AddRange([_title, _subtitle, .. tools, table, Card]);
        if (settings is not null)
        {
            _toggle = new(prefix + "Settings", "Nastavení", ArchiveIcons.Settings) { Visible = false };
            _toggle.Click += (_, _) => { _settingsShown = !_settingsShown; PerformLayout(); };
            Controls.AddRange([_toggle, settings]);
        }
        foreach (var tool in tools) _tips.SetToolTip(tool, tool.Caption);
    }

    /// <summary>Adds the controls that object initializers set.</summary>
    public ArchivePage Finish()
    {
        if (Bar is not null) Controls.Add(Bar);
        if (Tree is not null) Controls.Add(Tree);
        int tab = 0;
        foreach (var control in (Control?[])[.. Tools, _toggle, Bar, Tree, Table, Settings, Card]) if (control is not null) control.TabIndex = tab++;
        foreach (var button in More) { button.Parent = Card; Card.Actions.Add(button); }
        PlaceMain(inCard: Settings is null);
        return this;
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string Subtitle
    {
        get => _subtitle.Text;
        set { if (_subtitle.Text != value) { _subtitle.Text = value; _tips.SetToolTip(_subtitle, value); PerformLayout(); } }
    }

    /// <summary>The settings do not fit beside the list.</summary>
    public bool Narrow { get; private set; }
    public bool SettingsShown => Settings is not null && (!Narrow || _settingsShown);
    public IconButton? SettingsButton => _toggle;
    /// <summary>An archive is open: its row and tree are shown, also when no entry matches the search.</summary>
    [DefaultValue(false)] public bool Loaded { get; set { field = value; PerformLayout(); } }
    private int Px(int value) => LogicalToDeviceUnits(value);

    /// <summary>The message about an unfinished recovery; the workspace has one and lends it to the visible page.</summary>
    public void TakeBanner(Control banner) { _banner = banner; Controls.Add(banner); PerformLayout(); }
    [DefaultValue(false)] public bool BannerShown { get; set; }

    private bool _cancelFocused;
    private IconButton? _started; // the button that started the job from the keyboard or by a click
    /// <summary>The job is being cancelled; a disabled button loses the focus, the main button gets it back at the end.</summary>
    public void DisableCancel()
    {
        _cancelFocused |= Cancel.Focused;
        Cancel.Enabled = false;
    }

    public void SetRunning(bool running)
    {
        if (running) _started = More.Append(Main).FirstOrDefault(b => b.Focused);
        bool focused = running ? _started is not null : Cancel.Focused || _cancelFocused;
        _cancelFocused = false;
        Main.Offered = !running;
        Cancel.Offered = running;
        foreach (var button in More) button.Offered = !running;
        PerformLayout();
        Card.PerformLayout();
        if (focused && Visible) (running ? Cancel : _started ?? Main).Focus();
    }

    private void PlaceMain(bool inCard)
    {
        Control home = inCard ? Card : Settings!.Footer;
        if (Main.Parent == home) return;
        bool focused = Main.Focused || Cancel.Focused;
        foreach (var button in (IconButton[])[Main, Cancel])
        {
            Card.Actions.Remove(button);
            if (inCard) Card.Actions.Add(button);
            button.TabIndex = 10;
            button.Parent = home;
        }
        if (focused) (Main.Offered ? Main : Cancel).Focus();
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        if (_arranging || Card is null || ClientSize.Width < Px(200) || ClientSize.Height < Px(160)) return;
        _arranging = true;
        try { Arrange(); }
        finally { _arranging = false; }
    }

    private void Arrange()
    {
        int left = Px(Edge), right = ClientSize.Width, gap = Px(14), row = Px(ControlTokens.Height);
        Narrow = Settings is not null && right - Px(PanelWidth) - 2 * left < Px(MinimumList);
        if (Settings is not null)
        {
            PlaceMain(inCard: Narrow);
            Settings.Framed = Narrow;
            Settings.Visible = SettingsShown;
            _toggle!.Visible = Narrow;
            _toggle.AccessibleDescription = _settingsShown ? "Zobrazeno" : "Skryto";
            if (!Narrow)
            {
                right -= Px(PanelWidth);
                Settings.SetBounds(right, 0, Px(PanelWidth), ClientSize.Height);
            }
        }
        int width = right - 2 * left, y = Px(20);

        if (_banner is not null && _banner.Parent == this)
        {
            _banner.Visible = BannerShown;
            if (BannerShown)
            {
                int height = _banner.GetPreferredSize(new(width, 0)).Height;
                _banner.SetBounds(left, y, width, height);
                y += height + gap;
            }
        }

        // Header: the tools stand on the right; when the title does not fit beside them, the less important ones show only their icon.
        IconButton[] tools = Narrow ? [.. Tools, _toggle!] : Tools;
        int space = Px(8), title = TextRenderer.MeasureText(_title.Text, _title.Font).Width, count = TextRenderer.MeasureText(_subtitle.Text, Font).Width + Px(4);
        foreach (var tool in Tools) tool.Compact = false;
        int Size() => tools.Sum(t => t.FitWidth) + space * (tools.Length - 1);
        if (title + Math.Min(count, Px(120)) + Px(16) + Size() > width)
            foreach (var tool in Tools) tool.Compact = !tool.KeepCaption;
        int x = left + width - Size();
        int free = x - left - Px(12);
        foreach (var tool in tools) { tool.SetBounds(x, y, tool.FitWidth, row); x += tool.Width + space; }
        _title.SetBounds(left - Px(3), y, Math.Min(title, free), row);
        int after = _title.Right + Px(6);
        int line = Font.Height + Px(2); // one line only: the label would wrap a long path
        _subtitle.SetBounds(after, y + (row - line) / 2 + Px(2), Math.Max(0, left + free - after), line);
        y += row + gap;

        int bottom = ClientSize.Height - Px(20);
        bool loaded = Loaded;
        // An empty list needs no card, unless it carries the main button or a message.
        bool card = Card.JobShown || Settings is null || Narrow || Card.Content.State != CardState.Idle || Card.Content.Lines.Count > 0;
        Card.Visible = card;
        if (card)
        {
            int height = Math.Min(Card.MeasureHeight(width, Math.Max(Px(90), (bottom - y) / 2)), Math.Max(Px(68), bottom - y - Px(100)));
            bottom -= height;
            Card.SetBounds(left, bottom, width, height);
            bottom -= gap;
        }

        if (Settings is not null && Narrow) Settings.SetBounds(left, y, width, bottom - y);
        Table.Visible = !(Narrow && _settingsShown);
        if (Bar is not null)
        {
            Bar.Visible = loaded;
            if (loaded) { Bar.SetBounds(left, y, width, row); y += row + gap; }
        }
        int start = left;
        if (Tree is not null)
        {
            Tree.Visible = loaded;
            if (loaded)
            {
                int tree = Px(width < Px(700) ? 160 : 200);
                Tree.SetBounds(left, y, tree, bottom - y);
                start += tree + gap;
            }
        }
        Table.SetBounds(start, y, left + width - start, bottom - y);
    }

    public void ApplyTheme(ArchiveLook look)
    {
        BackColor = look.Tokens.Canvas;
        ForeColor = _title.ForeColor = look.Tokens.Text;
        _subtitle.ForeColor = look.Tokens.Muted;
        Table.ApplyTheme(look);
        Card.ApplyTheme(look);
        Settings?.ApplyTheme(look);
        foreach (var button in (IEnumerable<IconButton>)[Main, Cancel, .. Tools, .. More]) look.Apply(button);
        foreach (var tool in Tools) if (tool.Menu is { } menu) look.Apply(menu);
        if (_toggle is not null) look.Apply(_toggle);
        Invalidate(true);
    }

    protected override void Dispose(bool disposing) { if (disposing) _tips.Dispose(); base.Dispose(disposing); }
}
