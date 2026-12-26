using System.ComponentModel;
using System.Drawing.Drawing2D;
using RadimHub.Controls;

namespace RadimHub.Modules.ArchiveTool.UI;

/// <summary>The shared button with an icon of the module; it can shrink to the icon alone and can open a menu.</summary>
internal sealed class IconButton : FluentButton
{
    private readonly string _icon;
    private readonly string _caption;
    private bool _compact;

    public IconButton(string name, string caption, string icon, bool iconOnly = false)
    {
        Name = name;
        _icon = icon;
        _caption = caption;
        AccessibleName = caption;
        IconOnly = iconOnly;
        UseMnemonic = false;
        Margin = Padding.Empty;
        Text = iconOnly ? "" : caption;
    }

    public string Caption => _caption;
    /// <summary>The caption is always only a tip.</summary>
    public bool IconOnly { get; }
    /// <summary>The menu under the button; the button then has an arrow.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public ContextMenuStrip? Menu { get; init; }

    /// <summary>The caption stays also in a narrow header.</summary>
    [DefaultValue(false)]
    public bool KeepCaption { get; init; }

    /// <summary>Whether the button belongs to the current state; Visible also depends on hidden parents.</summary>
    [DefaultValue(true)]
    public bool Offered { get; set { field = value; Visible = value; } } = true;

    /// <summary>Only the icon is shown because the row is too narrow.</summary>
    [DefaultValue(false)]
    public bool Compact
    {
        get => _compact;
        set { if (_compact != value) { _compact = value; Text = value || IconOnly ? "" : _caption; Invalidate(); } }
    }

    private int Px(int value) => LogicalToDeviceUnits(value);
    private int TextWidth => Text.Length == 0 ? 0 : TextRenderer.MeasureText(Text, Font, Size.Empty, TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding).Width;

    /// <summary>The width that cuts nothing.</summary>
    public int FitWidth => Text.Length == 0 ? Px(ControlTokens.Height) + (Menu is null ? 0 : Px(16)) : ContentWidth + Px(32);
    private int ContentWidth => Px(16) + (Text.Length == 0 ? 0 : Px(9) + TextWidth) + (Menu is null ? 0 : Px(8 + 14));

    protected override void OnClick(EventArgs e)
    {
        base.OnClick(e);
        Menu?.Show(this, new Point(0, Height));
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) Menu?.Dispose();
        base.Dispose(disposing);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Color ink, paper;
        if (ArchiveLook.Contrast)
        {
            bool strong = Enabled && (Primary || Hovered || Focused);
            paper = strong ? SystemColors.Highlight : SystemColors.Control;
            ink = !Enabled ? SystemColors.GrayText : strong ? SystemColors.HighlightText : SystemColors.ControlText;
            g.Clear(paper);
            using var edge = new Pen(ink, Px(1));
            g.DrawRectangle(edge, 0, 0, Width - 1, Height - 1);
            if (Focused) ControlPaint.DrawFocusRectangle(g, Rectangle.Inflate(ClientRectangle, -Px(3), -Px(3)), ink, paper);
        }
        else
        {
            paper = Primary ? Accent : BackColor;
            Color owner = Parent?.BackColor ?? BackColor;
            if (Enabled) { PaintSurface(g, paper, ForeColor); ink = ForeColor; }
            else
            {
                PaintSurface(g, BackColor, ForeColor);
                ink = ArchiveLook.Mix(owner, Parent?.ForeColor ?? ForeColor, 50);
            }
        }
        int content = ContentWidth, x = Math.Max(Px(8), (Width - content) / 2), size = Px(16);
        ArchiveIcons.Draw(g, _icon, new RectangleF(x, (Height - size) / 2f, size, size), ink, paper);
        x += size;
        int arrow = Menu is null ? 0 : Px(8 + 14);
        if (Text.Length > 0)
        {
            x += Px(9);
            TextRenderer.DrawText(g, Text, Font, new Rectangle(x, 0, Math.Max(1, Math.Min(TextWidth + Px(2), Width - arrow - x - Px(4))), Height), ink,
                TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
            x += TextWidth;
        }
        if (Menu is not null) ArchiveIcons.Draw(g, ArchiveIcons.Chevron, new RectangleF(x + Px(8), (Height - Px(14)) / 2f, Px(14), Px(14)), ink, paper);
    }
}

/// <summary>Two exclusive choices under each other; they share no group with other choices of the panel.</summary>
internal sealed class ChoicePair : Panel
{
    private readonly FluentRadioButton _first, _second;
    public event EventHandler? SelectedIndexChanged;

    public ChoicePair(string name, string caption, string first, string second)
    {
        Name = name;
        AccessibleName = caption;
        AccessibleRole = AccessibleRole.Grouping;
        Height = 60;
        _first = Radio(name + "0", first, 0);
        _second = Radio(name + "1", second, 1);
        _first.Checked = true;
        Controls.AddRange([_first, _second]);
        _second.CheckedChanged += (_, _) => { _first.TabStop = !(_second.TabStop = _second.Checked); SelectedIndexChanged?.Invoke(this, EventArgs.Empty); };
    }

    private static FluentRadioButton Radio(string name, string text, int index) => new()
    { Name = name, Text = text, AutoSize = false, UseMnemonic = false, Dock = index == 0 ? DockStyle.Top : DockStyle.Bottom, Height = 30, TabIndex = index };

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int SelectedIndex
    {
        get => _second.Checked ? 1 : 0;
        set => (value == 1 ? _second : _first).Checked = true;
    }

    public void ApplyTheme(ArchiveLook look, Color surface)
    {
        BackColor = surface;
        foreach (var radio in (FluentRadioButton[])[_first, _second])
        {
            radio.BackColor = surface;
            radio.ForeColor = look.Tokens.Text;
            radio.Accent = look.Accent;
        }
    }
}

/// <summary>A path field with a button that picks the folder.</summary>
internal sealed class PathField : Panel
{
    public FluentTextBox Box { get; }
    public IconButton Pick { get; }

    public PathField(string boxName, string pickName, string placeholder)
    {
        Height = ControlTokens.Height;
        Box = new() { Name = boxName, PlaceholderText = placeholder, AccessibleName = placeholder, TabIndex = 0 };
        Pick = new(pickName, "Vybrat složku…", ArchiveIcons.OpenFolder, iconOnly: true) { TabIndex = 1 };
        Controls.AddRange([Box, Pick]);
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        if (Pick is null) return;
        int gap = LogicalToDeviceUnits(8);
        Pick.SetBounds(Width - Height, 0, Height, Height);
        Box.SetBounds(0, 0, Math.Max(1, Width - Height - gap), Height);
    }
}

/// <summary>A thin progress bar; without a known size a part of it moves.</summary>
internal sealed class ThinProgress : Control
{
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 30 };
    private ArchiveLook _look = new(true);
    private double? _value;
    private int _step;

    public ThinProgress()
    {
        DoubleBuffered = true;
        ResizeRedraw = true;
        SetStyle(ControlStyles.Selectable, false);
        AccessibleRole = AccessibleRole.ProgressBar;
        AccessibleName = "Průběh úlohy";
        _timer.Tick += (_, _) => { _step = (_step + 2) % 140; Invalidate(); };
    }

    /// <summary>0 to 1, or null when the size of the work is not known.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public double? Value
    {
        get => _value;
        set
        {
            _value = value;
            AccessibleDescription = value is { } v ? $"{v:P0}" : "Probíhá";
            Animate();
            Invalidate();
        }
    }

    protected override void OnVisibleChanged(EventArgs e) { base.OnVisibleChanged(e); Animate(); }
    private void Animate() => _timer.Enabled = Visible && _value is null && !SystemInformation.HighContrast;
    public void ApplyTheme(ArchiveLook look) { _look = look; BackColor = look.Tokens.Panel; Invalidate(); }
    protected override void Dispose(bool disposing) { if (disposing) _timer.Dispose(); base.Dispose(disposing); }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        Bar(0, Width - 1, ArchiveLook.Contrast ? SystemColors.GrayText : ArchiveLook.Mix(_look.Tokens.Raised, _look.Tokens.Border, 40));
        if (_value is { } value) { if (value > 0) Bar(0, Math.Max(Height, (int)((Width - 1) * value)), _look.Accent); return; }
        int from = Math.Max(0, (Width - 1) * (_step - 40) / 100), to = Math.Min(Width - 1, (Width - 1) * _step / 100);
        Bar(from, to - from, _look.Accent);

        void Bar(int x, int width, Color color)
        {
            if (width < Height || Height < 2) return;
            using var brush = new SolidBrush(color);
            e.Graphics.FillRoundedRectangle(brush, new Rectangle(x, 0, width, Height - 1), new Size(Height - 1, Height - 1));
        }
    }
}

/// <summary>A small question of the module in its colours: a name to fill in, or a confirmation.</summary>
internal sealed class AskDialog : Form
{
    private readonly ArchiveLook _look;
    private readonly FluentTextBox? _box;
    private readonly Label _error = new() { Dock = DockStyle.Fill, UseMnemonic = false, Margin = new(0, 4, 0, 4) };
    public FluentButton Confirm { get; }
    public FluentButton Decline { get; }
    public string Value => _box?.Text.Trim() ?? "";

    /// <param name="initial">The offered text; null asks only for a confirmation, whose default is to decline.</param>
    /// <param name="save">Does the work; returns the reason when it could not, and the dialog stays open.</param>
    public AskDialog(ArchiveLook look, string name, string title, string question, string? initial, string confirm, string decline, Func<string, string?>? save = null)
    {
        _look = look;
        SuspendLayout();
        Name = name;
        Text = title;
        AutoScaleDimensions = new(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = new Font("Segoe UI", 9.5f);
        ClientSize = new(420, initial is null ? 150 : 190);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = MinimizeBox = ShowInTaskbar = false;
        BackColor = look.Tokens.Panel;
        ForeColor = look.Tokens.Text;

        var rows = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Padding = new(16, 14, 16, 12) };
        rows.ColumnStyles.Add(new(SizeType.Percent, 100));
        rows.RowStyles.Add(new(SizeType.AutoSize));
        rows.RowStyles.Add(new(SizeType.AutoSize));
        rows.RowStyles.Add(new(SizeType.Percent, 100));
        rows.RowStyles.Add(new(SizeType.AutoSize));
        rows.Controls.Add(new Label { Text = question, AutoSize = true, MaximumSize = new(388, 0), UseMnemonic = false, Margin = Padding.Empty }, 0, 0);
        if (initial is not null)
        {
            _box = new() { Name = name + "Text", AccessibleName = question, Text = initial, MaxLength = 100, Dock = DockStyle.Fill, Margin = new(0, 6, 0, 0) };
            _box.TextChanged += (_, _) => { _error.Text = ""; _box.InvalidInput = false; };
            look.Apply(_box);
            rows.Controls.Add(_box, 0, 1);
        }
        rows.Controls.Add(_error, 0, 2);
        _error.ForeColor = look.Of(Tone.Error);
        // Only a name has a highlighted confirmation; deleting is not the offered choice.
        Confirm = new() { Name = name + "Ok", Text = confirm, Primary = initial is not null, Size = new(Math.Max(96, 28 + 8 * confirm.Length), 36), Margin = new(8, 0, 0, 0) };
        Decline = new() { Name = name + "Cancel", Text = decline, Size = new(Math.Max(96, 28 + 8 * decline.Length), 36), DialogResult = DialogResult.Cancel, Margin = new(8, 0, 0, 0) };
        var buttons = new FlowLayoutPanel { AutoSize = true, Anchor = AnchorStyles.Right, WrapContents = false, Margin = Padding.Empty };
        buttons.Controls.AddRange(initial is null ? [Confirm, Decline] : [Decline, Confirm]);
        rows.Controls.Add(buttons, 0, 3);
        Controls.Add(rows);
        look.Apply(Confirm);
        look.Apply(Decline);
        AcceptButton = initial is null ? Decline : Confirm;
        CancelButton = Decline;
        Confirm.Click += (_, _) =>
        {
            string? problem = _box is not null && Value.Length == 0 ? "Zadejte název." : save?.Invoke(Value);
            if (problem is null) { DialogResult = DialogResult.OK; return; }
            _error.Text = problem;
            if (_box is not null) { _box.InvalidInput = true; _box.Focus(); }
        };
        ActiveControl = _box is null ? Decline : _box;
        ResumeLayout(true);
    }

    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); _look.TitleBar(this); }
}
