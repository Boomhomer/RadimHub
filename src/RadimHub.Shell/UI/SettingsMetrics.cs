using System.ComponentModel;
using System.Drawing.Drawing2D;
using RadimHub.Controls;

namespace RadimHub.Shell.UI;

internal static class MetricColors
{
    internal static Color Blend(Color a, Color b, int percent) => Color.FromArgb(
        (a.R * (100 - percent) + b.R * percent) / 100, (a.G * (100 - percent) + b.G * percent) / 100,
        (a.B * (100 - percent) + b.B * percent) / 100);
}

/// <summary>
/// SET-R07: a row of small metric tiles (title above a value) from data the page already has; it wraps to more rows in a
/// narrow card. Painted with the card's colors; nothing is measured here.
/// </summary>
internal sealed class MetricTiles : Control, IAccentControl
{
    private (string Title, string Value)[] _items = [];

    internal MetricTiles()
    {
        SetStyle(ControlStyles.Selectable, false);
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw, true);
        AccessibleRole = AccessibleRole.Grouping;
        Margin = new(0, 6, 0, 8);
        Dock = DockStyle.Top;
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color Accent { get; set; } = SystemColors.Highlight;

    internal IReadOnlyList<(string Title, string Value)> Items => _items;

    internal void SetItems(params (string Title, string Value)[] items)
    {
        _items = items;
        AccessibleName = string.Join(", ", items.Select(i => i.Title + " " + i.Value));
        UpdateHeight();
        Invalidate();
    }

    private int Columns => Math.Max(1, Math.Min(_items.Length, (Width + Gap) / (LogicalToDeviceUnits(150) + Gap)));
    private int Gap => LogicalToDeviceUnits(10);
    private int TileHeight => LogicalToDeviceUnits(62);

    private void UpdateHeight()
    {
        int rows = _items.Length == 0 ? 0 : (_items.Length + Columns - 1) / Columns;
        int height = rows == 0 ? 0 : rows * TileHeight + (rows - 1) * Gap;
        if (Height != height) Height = height;
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        UpdateHeight();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        bool contrast = SystemInformation.HighContrast;
        Color back = contrast ? SystemColors.Window : BackColor, ink = contrast ? SystemColors.WindowText : ForeColor;
        g.Clear(back);
        if (_items.Length == 0) return;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float scale = DeviceDpi / 96f;
        int columns = Columns;
        float width = (Width - (columns - 1) * Gap) / (float)columns;
        Color tile = contrast ? SystemColors.Window : MetricColors.Blend(back, ink, 6);
        Color edge = contrast ? SystemColors.WindowText : MetricColors.Blend(back, ink, 16);
        Color muted = contrast ? SystemColors.GrayText : MetricColors.Blend(back, ink, 62);
        using var titleFont = HubDrawing.Font(12 * scale);
        using var valueFont = HubDrawing.Font(19 * scale, FontStyle.Bold);
        for (int i = 0; i < _items.Length; i++)
        {
            var box = new RectangleF(i % columns * (width + Gap) + .5f, i / columns * (TileHeight + Gap) + .5f, width - 1, TileHeight - 1);
            using (var path = HubDrawing.Rounded(box, 6 * scale))
            {
                using (var fill = new SolidBrush(tile)) g.FillPath(fill, path);
                using (var pen = new Pen(edge)) g.DrawPath(pen, path);
            }
            using (var bar = new SolidBrush(contrast ? SystemColors.Highlight : Accent))
                g.FillRectangle(bar, box.Left, box.Top + 10 * scale, 3 * scale, box.Height - 20 * scale);
            HubDrawing.Text(g, _items[i].Title, titleFont, muted, new RectangleF(box.Left + 14 * scale, box.Top + 7 * scale, box.Width - 20 * scale, 18 * scale));
            HubDrawing.Text(g, _items[i].Value, valueFont, ink, new RectangleF(box.Left + 14 * scale, box.Top + 25 * scale, box.Width - 20 * scale, 30 * scale));
        }
    }
}

/// <summary>
/// SET-R07: the share of each measured group of the internal data (module data, V2 backups, return points…) as a simple
/// bar. The bars compare only what was measured in the data folder; they say nothing about the capacity of the disk.
/// </summary>
internal sealed class StorageBars : Control, IAccentControl
{
    private (string Name, long Bytes)[] _groups = [];
    private string _empty = "Velikost se zjistí po otevření této stránky.";

    internal StorageBars()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw, true);
        AccessibleRole = AccessibleRole.Chart;
        Margin = new(0, 4, 0, 6);
        Dock = DockStyle.Top;
        UpdateHeight();
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color Accent { get; set; } = SystemColors.Highlight;

    internal IReadOnlyList<(string Name, long Bytes)> Groups => _groups;

    /// <summary>Shows a state text instead of bars (measuring, unavailable).</summary>
    internal void SetState(string text)
    {
        _groups = [];
        _empty = text;
        AccessibleName = text;
        UpdateHeight();
        Invalidate();
    }

    internal void SetGroups(params (string Name, long Bytes)[] groups)
    {
        _groups = groups;
        long total = groups.Sum(g => g.Bytes);
        AccessibleName = "Podíl na změřených interních datech: " + string.Join(", ", groups.Select(g =>
            $"{g.Name} {ShellStorageUsage.Format(g.Bytes)} ({Percent(g.Bytes, total)})"));
        UpdateHeight();
        Invalidate();
    }

    private static string Percent(long part, long total) => total <= 0 ? "0 %" :
        (part * 100.0 / total).ToString(part * 100.0 / total is > 0 and < 1 ? "0.0" : "0",
            System.Globalization.CultureInfo.GetCultureInfo("cs-CZ")) + " %";

    private int Line => LogicalToDeviceUnits(30);

    private void UpdateHeight()
    {
        int height = _groups.Length == 0 ? LogicalToDeviceUnits(24) : _groups.Length * Line + LogicalToDeviceUnits(22);
        if (Height != height) Height = height;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        bool contrast = SystemInformation.HighContrast;
        Color back = contrast ? SystemColors.Window : BackColor, ink = contrast ? SystemColors.WindowText : ForeColor;
        Color muted = contrast ? SystemColors.GrayText : MetricColors.Blend(back, ink, 62);
        g.Clear(back);
        float scale = DeviceDpi / 96f;
        using var font = HubDrawing.Font(12.5f * scale);
        if (_groups.Length == 0)
        {
            HubDrawing.Text(g, _empty, font, muted, new RectangleF(0, 0, Width, Height));
            return;
        }
        g.SmoothingMode = SmoothingMode.AntiAlias;
        long total = _groups.Sum(x => x.Bytes);
        float name = Math.Min(230 * scale, Width * .36f), size = 120 * scale;
        float barLeft = name + 8 * scale, barWidth = Math.Max(20 * scale, Width - barLeft - size - 8 * scale);
        Color track = contrast ? SystemColors.Window : MetricColors.Blend(back, ink, 10);
        for (int i = 0; i < _groups.Length; i++)
        {
            float top = i * Line;
            var (label, bytes) = _groups[i];
            HubDrawing.Text(g, label, font, ink, new RectangleF(0, top, name, Line));
            var rail = new RectangleF(barLeft, top + (Line - 8 * scale) / 2, barWidth, 8 * scale);
            using (var path = HubDrawing.Rounded(rail, 4 * scale))
            using (var fill = new SolidBrush(track)) g.FillPath(fill, path);
            if (contrast) using (var pen = new Pen(SystemColors.WindowText)) g.DrawRectangle(pen, rail.X, rail.Y, rail.Width, rail.Height);
            float share = total <= 0 ? 0 : (float)(bytes / (double)total);
            if (share > 0)
            {
                var part = rail with { Width = Math.Max(rail.Height, rail.Width * share) };
                using var path = HubDrawing.Rounded(part, 4 * scale);
                using var fill = new SolidBrush(contrast ? SystemColors.Highlight : Accent);
                g.FillPath(fill, path);
            }
            HubDrawing.Text(g, ShellStorageUsage.Format(bytes) + "  ·  " + Percent(bytes, total), font, muted,
                new RectangleF(barLeft + barWidth + 8 * scale, top, size, Line));
        }
        HubDrawing.Text(g, "Podíl na změřených interních datech (celkem " + ShellStorageUsage.Format(total) + "), nikoli na kapacitě disku.",
            font, muted, new RectangleF(0, _groups.Length * Line, Width, 22 * scale));
    }
}
