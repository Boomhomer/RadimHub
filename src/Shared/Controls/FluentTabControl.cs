using System.ComponentModel;
using System.Drawing.Drawing2D;

namespace RadimHub.Controls;

/// <summary>Top-aligned tabs with native page selection, focus traversal and accessibility.</summary>
public sealed class FluentTabControl : TabControl, IAccentControl
{
    private Color accent = SystemColors.Highlight;
    private int hotIndex = -1;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color Accent
    {
        get => accent;
        set { accent = value; Invalidate(); }
    }

    public FluentTabControl()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        UpdateMetrics();
    }

    private void UpdateMetrics()
    {
        Padding = new Point(LogicalToDeviceUnits(ControlTokens.PaddingX), 0);
        ItemSize = new Size(0, Math.Max(LogicalToDeviceUnits(35), Font.Height + LogicalToDeviceUnits(8)));
    }

    protected override void OnFontChanged(EventArgs e) { base.OnFontChanged(e); UpdateMetrics(); }
    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); UpdateMetrics(); }
    protected override void OnDpiChangedAfterParent(EventArgs e) { base.OnDpiChangedAfterParent(e); UpdateMetrics(); }
    protected override void OnSelectedIndexChanged(EventArgs e) { base.OnSelectedIndexChanged(e); Invalidate(); }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }

    protected override void OnControlAdded(ControlEventArgs e)
    {
        base.OnControlAdded(e);
        if (e.Control is TabPage page) page.EnabledChanged += InvalidateHeader;
    }
    protected override void OnControlRemoved(ControlEventArgs e)
    {
        if (e.Control is TabPage page) page.EnabledChanged -= InvalidateHeader;
        base.OnControlRemoved(e);
    }
    private void InvalidateHeader(object? sender, EventArgs e) => Invalidate();

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        int index = -1;
        for (int i = 0; i < TabCount; i++)
            if (GetTabRect(i).Contains(e.Location)) { index = i; break; }
        SetHotIndex(index);
    }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); SetHotIndex(-1); }
    private void SetHotIndex(int index)
    {
        if (index == hotIndex) return;
        hotIndex = index;
        Invalidate();
    }

    protected override void OnSelecting(TabControlCancelEventArgs e)
    {
        base.OnSelecting(e);
        if (e.TabPage is { Enabled: false }) e.Cancel = true;
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        // The native control does not skip disabled TabPages.
        bool forward = keyData == (Keys.Control | Keys.Tab) || (Focused && keyData == Keys.Right);
        bool backward = keyData == (Keys.Control | Keys.Shift | Keys.Tab) || (Focused && keyData == Keys.Left);
        if ((forward || backward) && TabPages.Cast<TabPage>().Any(page => !page.Enabled))
        {
            for (int step = 1; step <= TabCount; step++)
            {
                int next = (SelectedIndex + (forward ? step : -step) + TabCount) % TabCount;
                if (TabPages[next].Enabled) { SelectedIndex = next; break; }
            }
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var tokens = ControlTokens.On(Parent?.BackColor ?? BackColor);
        bool contrast = SystemInformation.HighContrast;
        var canvas = contrast ? SystemColors.Window : tokens.Canvas;
        var surface = contrast ? SystemColors.Control : tokens.Panel;
        var ink = contrast ? SystemColors.ControlText : tokens.Text;
        var muted = contrast ? SystemColors.GrayText : tokens.Muted;
        var highlight = contrast ? SystemColors.Highlight : accent;
        var g = e.Graphics;
        g.Clear(canvas);
        if (TabCount == 0) return;

        int bottom = GetTabRect(0).Bottom;
        using var strip = new SolidBrush(surface);
        g.FillRectangle(strip, 0, 0, Width, bottom);
        using var rule = new Pen(contrast ? SystemColors.WindowText : tokens.Border);
        g.DrawLine(rule, 0, bottom, Width, bottom);
        g.SmoothingMode = SmoothingMode.AntiAlias;

        for (int i = 0; i < TabCount; i++)
        {
            var rect = Rectangle.Inflate(GetTabRect(i), -LogicalToDeviceUnits(2), -LogicalToDeviceUnits(2));
            if (rect.Width < 4 || rect.Height < 4) continue;
            bool enabled = Enabled && TabPages[i].Enabled;
            bool selected = SelectedIndex == i;
            var radius = new Size(LogicalToDeviceUnits(ControlTokens.CornerDiameter), LogicalToDeviceUnits(ControlTokens.CornerDiameter));
            if (selected || (enabled && i == hotIndex))
            {
                using var fill = new SolidBrush(contrast && selected ? highlight :
                    FluentPaint.Blend(surface, highlight, enabled ? selected ? 20 : 9 : 5));
                g.FillRoundedRectangle(fill, rect, radius);
            }
            Color text = !enabled ? muted : contrast && selected ? SystemColors.HighlightText : ink;
            TextRenderer.DrawText(g, TabPages[i].Text, Font, rect, text, TextFormatFlags.HorizontalCenter |
                TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis |
                (ShowKeyboardCues ? 0 : TextFormatFlags.HidePrefix));
            if (selected)
            {
                int pad = Math.Min(rect.Width / 4, LogicalToDeviceUnits(10));
                using var marker = new SolidBrush(enabled ? highlight : muted);
                g.FillRectangle(marker, rect.Left + pad, rect.Bottom - LogicalToDeviceUnits(2), rect.Width - 2 * pad, LogicalToDeviceUnits(2));
                if (Focused && enabled)
                {
                    using var focus = new Pen(contrast ? SystemColors.HighlightText : highlight, LogicalToDeviceUnits(ControlTokens.FocusWidth));
                    g.DrawRoundedRectangle(focus, rect, radius);
                }
            }
        }
        base.OnPaint(e);
    }
}
