using System.Drawing.Drawing2D;
using System.Text.Json.Nodes;
using RadimHub.Archivist;
using RadimHub.Controls;

namespace RadimHub.Modules.Archivist.UI;

/// <summary>One image slot shown in the detail strip or the full-size image viewer.</summary>
internal sealed record RecordImageSlot(string RecordId, string Role, string Label, string RelativePath, string? EmbeddedDataUrl, string DocumentType);

/// <summary>
/// Compact horizontal strip of image thumbnails for the currently selected record (Front, Back, and component pages).
/// Clicking a thumbnail opens the native <see cref="ImageViewerForm"/> at that slot.
/// </summary>
internal sealed class RecordImageStrip : Panel
{
    private readonly List<RecordImageSlot> _slots = [];
    private readonly List<Rectangle> _rects = [];
    private ThumbnailManager? _thumbs;
    private DialogTheme _look = new(true);
    private string _catalogName = "";
    private string? _mediaFolder;
    private int _hot = -1;

    public RecordImageStrip()
    {
        Name = "ArchivistDetailImages";
        AccessibleName = "Obrázky vybraného záznamu";
        Dock = DockStyle.Top;
        Height = 112;
        Visible = false;
        DoubleBuffered = true;
        Cursor = Cursors.Hand;
    }

    public event Action<int>? SlotClicked;

    public IReadOnlyList<RecordImageSlot> Slots => _slots;

    public void Attach(ThumbnailManager thumbs)
    {
        _thumbs = thumbs;
        _thumbs.Ready += _ => { if (Visible && !IsDisposed) Invalidate(); };
    }

    public void ApplyTheme(DialogTheme look)
    {
        _look = look;
        BackColor = look.Tokens.Canvas;
        Invalidate();
    }

    public void Show(CatalogItem? item, string catalogName, string? mediaFolder)
    {
        _catalogName = catalogName;
        _mediaFolder = mediaFolder;
        _slots.Clear();
        _hot = -1;

        if (item != null) _slots.AddRange(ExtractSlots(item));
        Height = LogicalToDeviceUnits(112);
        Visible = _slots.Count > 0;
        Invalidate();
    }

    internal static List<RecordImageSlot> ExtractSlots(CatalogItem item)
    {
        var result = new List<RecordImageSlot>();
        string docType = CatalogSearch.TypeOf(item);
        var declared = MediaSlot.Declared(item).ToArray();
        var frontBackPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var s in declared.Where(d => !d.IsPage))
        {
            string? emb = s.Embedded ? StrictJson.Text(item.Raw[s.Role == "front" ? "imageFront" : "imageBack"]) : null;
            if (s.Path.Length > 0) frontBackPaths.Add(s.Path.Replace('\\', '/').Trim());
            result.Add(new(item.Id, s.Role, s.Role == "front" ? "Líc" : "Rub", s.Path, emb, docType));
        }

        foreach (var s in declared.Where(d => d.IsPage))
        {
            if (s.Path.Length > 0 && frontBackPaths.Contains(s.Path.Replace('\\', '/').Trim())) continue;
            string? emb = null;
            if (s.Embedded)
            {
                var parts = s.Role.Split('/');
                if (parts.Length == 4 && int.TryParse(parts[1], out int ci) && int.TryParse(parts[3], out int pi) &&
                    item.Raw["components"] is JsonArray comps && ci < comps.Count && comps[ci] is JsonObject comp &&
                    comp["pages"] is JsonArray pages && pi < pages.Count && pages[pi] is JsonObject page)
                    emb = StrictJson.Text(page["image"]);
            }
            result.Add(new(item.Id, s.Role, StableImageNaming.DescribeRole(s), s.Path, emb, docType));
        }

        return result;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        int hit = HitTest(e.Location);
        if (hit != _hot) { _hot = hit; Invalidate(); }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (_hot != -1) { _hot = -1; Invalidate(); }
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        if (e.Button == MouseButtons.Left && HitTest(e.Location) is >= 0 and var idx)
            SlotClicked?.Invoke(idx);
    }

    private int HitTest(Point pt)
    {
        for (int i = 0; i < _rects.Count; i++)
            if (_rects[i].Contains(pt)) return i;
        return -1;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var t = _look.Tokens;
        _rects.Clear();

        int padX = LogicalToDeviceUnits(13), padY = LogicalToDeviceUnits(6);
        int tileW = LogicalToDeviceUnits(120), tileH = Height - padY * 2;
        int gap = LogicalToDeviceUnits(8);
        int x = padX;

        using var smallFont = new Font("Segoe UI", 8.5f);
        for (int i = 0; i < _slots.Count; i++)
        {
            var slot = _slots[i];
            var box = new Rectangle(x, padY, tileW, tileH);
            _rects.Add(box);

            Color bg = i == _hot ? GalleryView.Mix(t.Panel, _look.Accent, 16) : t.Panel;
            using (var br = new SolidBrush(bg)) g.FillRectangle(br, box);
            using (var pen = new Pen(i == _hot ? _look.Accent : t.Border)) g.DrawRectangle(pen, box.X, box.Y, box.Width - 1, box.Height - 1);

            int labelH = LogicalToDeviceUnits(20);
            var imgArea = new Rectangle(box.X + 4, box.Y + 4, box.Width - 8, Math.Max(16, box.Height - labelH - 6));

            if (_thumbs != null)
            {
                var (bmp, status, loading) = _thumbs.GetOrRequest(_catalogName, _mediaFolder, slot.RelativePath, slot.EmbeddedDataUrl, ThumbnailCache.DetailEdge);
                if (bmp != null)
                {
                    DrawAspectFit(g, bmp, imgArea);
                }
                else
                {
                    string hint = loading ? "Načítám…" : StatusText(status);
                    TextRenderer.DrawText(g, hint, smallFont, imgArea, t.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                }
            }

            var lblRect = new Rectangle(box.X + 4, box.Bottom - labelH, box.Width - 8, labelH - 2);
            TextRenderer.DrawText(g, slot.Label, smallFont, lblRect, t.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            x += tileW + gap;
            if (x + tileW > Width - padX) break;
        }
    }

    internal static void DrawAspectFit(Graphics g, Image image, Rectangle bounds)
    {
        if (bounds.Width <= 0 || bounds.Height <= 0 || image.Width <= 0 || image.Height <= 0) return;
        float scale = Math.Min((float)bounds.Width / image.Width, (float)bounds.Height / image.Height);
        int w = Math.Max(1, (int)Math.Round(image.Width * scale));
        int h = Math.Max(1, (int)Math.Round(image.Height * scale));
        int x = bounds.X + (bounds.Width - w) / 2;
        int y = bounds.Y + (bounds.Height - h) / 2;
        var prev = g.InterpolationMode;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.DrawImage(image, x, y, w, h);
        g.InterpolationMode = prev;
    }

    internal static string StatusText(ImageLoadStatus status) => status switch
    {
        ImageLoadStatus.NoMediaFolder => "Bez složky médií",
        ImageLoadStatus.Missing => "Chybí soubor",
        ImageLoadStatus.InvalidPath => "Neplatná cesta",
        ImageLoadStatus.TooLarge => "Příliš velký",
        ImageLoadStatus.UnsupportedOrCorrupt => "Chyba obrázku",
        _ => "Bez obrázku"
    };
}
