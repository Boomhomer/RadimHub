using System.Runtime.InteropServices;

namespace RadimHub.Controls;

public sealed class FluentComboBox : ComboBox, IAccentControl
{
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public Color Accent { get; set; } = SystemColors.Highlight;
    [StructLayout(LayoutKind.Sequential)]
    private struct PopupInfo
    {
        public int Size;
        public Rectangle ItemBounds, ArrowBounds;
        public uint State;
        public nint Combo, Edit, List;
    }
    [DllImport("user32.dll")] private static extern bool GetComboBoxInfo(nint hwnd, ref PopupInfo info);
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(nint hwnd, int attribute, ref int value, int size);
    // Otevřený seznam posouvá SelectedIndex za kurzorem myši i šipkami.
    // Značka výběru se drží položky vybrané po dokončení obsluhy otevření.
    private bool _listOpen;
    private int _committedIndex = -1;
    private object? _committedItem;
    /// <summary>Index potvrzené položky pro vykreslení značky výběru.</summary>
    [System.ComponentModel.Browsable(false)]
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public int CheckedIndex
    {
        get
        {
            if (!_listOpen) return SelectedIndex;
            if (_committedItem is null) return -1;
            if (_committedIndex >= 0 && _committedIndex < Items.Count &&
                ReferenceEquals(Items[_committedIndex], _committedItem))
                return _committedIndex;
            return Items.IndexOf(_committedItem);
        }
    }
    protected override void OnHandleDestroyed(EventArgs e) { _listOpen = false; base.OnHandleDestroyed(e); }
    protected override void OnDropDown(EventArgs e)
    {
        _listOpen = true;
        base.OnDropDown(e);
        _committedIndex = SelectedIndex;
        _committedItem = SelectedItem;
        var info = new PopupInfo { Size = Marshal.SizeOf<PopupInfo>() };
        if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000) && !SystemInformation.HighContrast &&
            GetComboBoxInfo(Handle, ref info) && info.List != 0)
        {
            int rounded = 2, edge = ColorTranslator.ToWin32(FluentPaint.Edge(this, Accent));
            DwmSetWindowAttribute(info.List, 33, ref rounded, sizeof(int));
            DwmSetWindowAttribute(info.List, 34, ref edge, sizeof(int));
        }
        Invalidate();
    }
    protected override void OnDropDownClosed(EventArgs e) { _listOpen = false; base.OnDropDownClosed(e); Invalidate(); }
    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); Invalidate(); }
    public FluentComboBox() { DrawMode = DrawMode.OwnerDrawFixed; FlatStyle = FlatStyle.Flat; ItemHeight = Font.Height + LogicalToDeviceUnits(ControlTokens.Height - 20); }
    protected override void OnFontChanged(EventArgs e)
    { base.OnFontChanged(e); ItemHeight = Font.Height + LogicalToDeviceUnits(ControlTokens.Height - 20); }
    protected override void OnDpiChangedAfterParent(EventArgs e)
    { base.OnDpiChangedAfterParent(e); ItemHeight = Font.Height + LogicalToDeviceUnits(ControlTokens.Height - 20); }
    protected override void WndProc(ref Message message)
    {
        base.WndProc(ref message);
        const int paint = 0x000F, print = 0x0317, printClient = 0x0318;
        if (message.Msg is not (paint or print or printClient) || !IsHandleCreated || Width < 24 || Height < 8 ||
            DropDownStyle != ComboBoxStyle.DropDownList || RightToLeft == RightToLeft.Yes || SystemInformation.HighContrast) return;
        using var graphics = message.Msg == paint ? Graphics.FromHwnd(Handle) : Graphics.FromHdc(message.WParam);
        int inset = LogicalToDeviceUnits(4), button = LogicalToDeviceUnits(30);
        graphics.Clear(Parent?.BackColor ?? BackColor);
        FluentPaint.Frame(this, graphics, FluentPaint.Edge(this, Accent), BackColor);
        TextRenderer.DrawText(graphics, Text, Font, Rectangle.FromLTRB(LogicalToDeviceUnits(ControlTokens.PaddingX), inset / 2, Width - button - inset, Height - inset / 2),
            Enabled ? ForeColor : FluentPaint.Blend(BackColor, ForeColor, 70),
            TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        Rectangle well = new(Width - button - inset - 2, inset + 1, button, Height - 2 * inset - 2);

        int x = well.Left + well.Width / 2, y = well.Top + well.Height / 2, half = LogicalToDeviceUnits(4);
        int dy = DroppedDown ? -half / 2 : half / 2;
        using var pen = new Pen(Enabled ? ForeColor : SystemColors.GrayText, LogicalToDeviceUnits(2))
        { StartCap = System.Drawing.Drawing2D.LineCap.Round, EndCap = System.Drawing.Drawing2D.LineCap.Round };
        graphics.DrawLines(pen, new Point[] { new(x - half, y - dy), new(x, y + dy), new(x + half, y - dy) });
    }
    protected override void OnDrawItem(DrawItemEventArgs e)
    {
        bool selected = (e.State & DrawItemState.Selected) != 0;
        Color fillColor = selected ? SystemInformation.HighContrast ? SystemColors.Highlight : FluentPaint.Blend(BackColor, Accent, 48) : BackColor;
        Color textColor = selected && SystemInformation.HighContrast ? SystemColors.HighlightText : Enabled ? ForeColor : SystemColors.GrayText;
        using var background = new SolidBrush(BackColor);
        e.Graphics.FillRectangle(background, e.Bounds);
        e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        var row = Rectangle.Inflate(e.Bounds, -LogicalToDeviceUnits(3), -LogicalToDeviceUnits(2));
        if (row.Width < 1 || row.Height < 1) return;
        if (selected)
        {
            using var highlight = new System.Drawing.Drawing2D.LinearGradientBrush(row, FluentPaint.Blend(fillColor, Accent, 20), fillColor, 90f);
            e.Graphics.FillRoundedRectangle(highlight, row, new Size(6, 6));
        }
        int gutter = LogicalToDeviceUnits(22);
        if (e.Index >= 0 && e.Index == CheckedIndex)
        {
            int x = row.Left + LogicalToDeviceUnits(12), y = row.Top + row.Height / 2;
            using var marker = new Pen(Enabled ? Accent : textColor, LogicalToDeviceUnits(2));
            e.Graphics.DrawLines(marker, new Point[] { new(x - 4, y), new(x - 1, y + 3), new(x + 5, y - 4) });
        }
        string text = e.Index >= 0 && e.Index < Items.Count ? GetItemText(Items[e.Index]) ?? "" : Text;
        var bounds = Rectangle.FromLTRB(row.Left + gutter, row.Top, row.Right - 3, row.Bottom);
        TextRenderer.DrawText(e.Graphics, text, Font, bounds, textColor, TextFormatFlags.SingleLine |
            TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }
}
