using System.Drawing.Drawing2D;
using RadimHub.Controls;
using RadimHub.ImageProcessing;

namespace RadimHub.Modules.ImageConverter;

/// <summary>
/// The 3 × 3 anchor picker of IC-C (one anchor model for resize, crop and canvas). Arrow keys move the anchor, the mouse
/// selects a cell; the accessible value names the anchor. Default: centre.
/// </summary>
internal sealed class AnchorPicker : Control, IAccentControl
{
    // Row-major order of the cells; the index is what the arrow keys move through.
    private static readonly CropAnchor[] Cells =
    [
        CropAnchor.TopLeft, CropAnchor.Top, CropAnchor.TopRight,
        CropAnchor.Left, CropAnchor.Center, CropAnchor.Right,
        CropAnchor.BottomLeft, CropAnchor.Bottom, CropAnchor.BottomRight,
    ];
    private CropAnchor _value;

    internal AnchorPicker(string name)
    {
        Name = name;
        SetStyle(ControlStyles.Selectable | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        TabStop = true;
        AccessibleRole = AccessibleRole.ComboBox;
        Size = new(96, 96);
        UpdateAccessibility();
    }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public Color Accent { get; set; } = SystemColors.Highlight;

    internal event EventHandler? ValueChanged;

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal CropAnchor Value
    {
        get => _value;
        set
        {
            if (_value == value) return;
            _value = value;
            UpdateAccessibility();
            Invalidate();
            ValueChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private void UpdateAccessibility() => AccessibleDescription = "Umístění: " + GeometryText.Anchor(_value) + ". Změníte ho šipkami.";

    private Rectangle Cell(int index)
    {
        int size = Math.Min(ClientSize.Width, ClientSize.Height);
        int cell = size / 3;
        return new Rectangle(index % 3 * cell, index / 3 * cell, cell, cell);
    }

    protected override bool IsInputKey(Keys keyData) => keyData is Keys.Left or Keys.Right or Keys.Up or Keys.Down || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        int index = Array.IndexOf(Cells, _value);
        int row = index / 3, column = index % 3;
        switch (e.KeyCode)
        {
            case Keys.Left: column = Math.Max(0, column - 1); break;
            case Keys.Right: column = Math.Min(2, column + 1); break;
            case Keys.Up: row = Math.Max(0, row - 1); break;
            case Keys.Down: row = Math.Min(2, row + 1); break;
            default: base.OnKeyDown(e); return;
        }
        Value = Cells[row * 3 + column];
        e.Handled = true;
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();
        for (int i = 0; i < Cells.Length; i++)
            if (Cell(i).Contains(e.Location)) { Value = Cells[i]; return; }
    }

    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var tokens = ControlTokens.For(BackColor.GetBrightness() < .5f);
        g.Clear(BackColor);
        using var border = new Pen(tokens.Border);
        using var accent = new SolidBrush(Enabled ? Accent : tokens.Muted);
        using var empty = new SolidBrush(tokens.Raised);
        for (int i = 0; i < Cells.Length; i++)
        {
            var cell = Cell(i);
            cell.Inflate(-LogicalToDeviceUnits(3), -LogicalToDeviceUnits(3));
            bool selected = Cells[i] == _value;
            g.FillRectangle(selected ? accent : empty, cell);
            g.DrawRectangle(border, cell);
        }
        if (Focused)
        {
            var all = Cell(0);
            all.Width *= 3; all.Height *= 3; all.Inflate(-1, -1);
            using var focus = new Pen(Accent, ControlTokens.FocusWidth) { DashStyle = DashStyle.Dot };
            g.DrawRectangle(focus, all);
        }
    }

    protected override AccessibleObject CreateAccessibilityInstance() => new PickerAccessible(this);

    private sealed class PickerAccessible(AnchorPicker owner) : ControlAccessibleObject(owner)
    {
        public override string? Value { get => GeometryText.Anchor(owner._value); set { } }
    }
}

/// <summary>
/// Fill colour (IC-C): white, black, transparent or a custom colour with opacity; the opaque variant (JPEG background)
/// has no transparency. The button opens the system colour dialog; the opacity is a number in percent. The inner choice
/// carries the given name, so the control is found and read like the former three-colour list.
/// </summary>
internal sealed class FillColorPicker : FlowLayoutPanel
{
    private readonly (string Text, RgbaColor? Color)[] _entries;
    private readonly ComboBox _kind;
    private readonly Button _swatch;
    private readonly NumericUpDown _opacity;
    private readonly Label _opacityCaption = new ConverterLabel { Text = "Krytí (%)", AutoSize = true, Margin = new(6, 8, 4, 0) };
    private readonly bool _opaque;
    private RgbaColor _color = RgbaColor.White;
    private bool _loading;

    internal FillColorPicker(string name, string caption, bool opaque = false)
    {
        _opaque = opaque;
        _entries = opaque
            ? [("Bílá", RgbaColor.White), ("Černá", new RgbaColor(0, 0, 0)), ("Vlastní barva", null)]
            : [("Bílá", RgbaColor.White), ("Černá", new RgbaColor(0, 0, 0)), ("Průhledná", RgbaColor.Transparent), ("Vlastní barva", null)];
        Name = name + "Picker";
        AutoSize = true; WrapContents = true; FlowDirection = FlowDirection.LeftToRight; Margin = new(0, 0, 0, 8);
        MaximumSize = new(320, 0);
        _kind = new FluentComboBox { Name = name, DropDownStyle = ComboBoxStyle.DropDownList, Width = 140, AccessibleName = caption, Margin = new(0, 0, 6, 0) };
        _kind.Items.AddRange(_entries.Select(e => (object)e.Text).ToArray());
        _swatch = new FluentButton { Name = name + "Custom", Text = "Vybrat…", AutoSize = true, AccessibleName = caption + " – vybrat vlastní barvu", Margin = new(0, 0, 6, 0) };
        _opacity = new NumericUpDown { Name = name + "Opacity", Minimum = 0, Maximum = 100, Value = 100, Width = 64, BorderStyle = BorderStyle.FixedSingle, AccessibleName = caption + " – krytí v procentech" };
        Controls.AddRange([_kind, _swatch, _opacityCaption, _opacity]);
        _kind.SelectedIndex = 0;
        _kind.SelectedIndexChanged += (_, _) =>
        {
            if (_loading) return;
            if (_entries[_kind.SelectedIndex].Color is { } fixedColor) Set(fixedColor);
            else Set(_color with { A = _color.A == 0 ? (byte)255 : _color.A }, custom: true);
        };
        _opacity.ValueChanged += (_, _) => { if (!_loading) Set(_color with { A = (byte)Math.Round((double)_opacity.Value * 255 / 100) }, custom: true); };
        _swatch.Click += (_, _) =>
        {
            using var dialog = new ColorDialog { FullOpen = true, Color = System.Drawing.Color.FromArgb(_color.R, _color.G, _color.B) };
            if (dialog.ShowDialog(FindForm()) == DialogResult.OK)
                Set(new RgbaColor(dialog.Color.R, dialog.Color.G, dialog.Color.B, _color.A == 0 ? (byte)255 : _color.A), custom: true);
        };
        Refresh();
    }

    internal event EventHandler? ColorChanged;

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal RgbaColor Color
    {
        get => _color;
        set { if (_color != value || _kind.SelectedIndex < 0) Set(value, raise: false); }
    }

    /// <param name="custom">The user works with a custom colour: the choice stays "Vlastní barva" even for white or black.</param>
    private void Set(RgbaColor color, bool custom = false, bool raise = true)
    {
        if (_opaque) color = color with { A = 255 };
        _color = color;
        _loading = true;
        try
        {
            int named = Array.FindIndex(_entries, e => e.Color == color);
            _kind.SelectedIndex = custom || named < 0 ? _entries.Length - 1 : named;
            _opacity.Value = (decimal)Math.Round(color.A * 100 / 255.0);
        }
        finally { _loading = false; }
        Refresh();
        if (raise) ColorChanged?.Invoke(this, EventArgs.Empty);
    }

    private new void Refresh()
    {
        bool custom = _kind.SelectedIndex == _entries.Length - 1;
        _swatch.Visible = custom;
        _opacity.Visible = _opacityCaption.Visible = custom && !_opaque;
        _swatch.Text = custom ? $"#{_color.R:X2}{_color.G:X2}{_color.B:X2}…" : "Vybrat…";
    }
}
