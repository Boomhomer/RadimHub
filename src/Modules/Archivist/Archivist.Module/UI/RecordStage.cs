using System.Drawing.Drawing2D;
using System.Text.Json.Nodes;
using RadimHub.Archivist;
using RadimHub.Controls;

namespace RadimHub.Modules.Archivist.UI;

/// <summary>Colours, fonts and small drawings of the record detail (HER-DETAIL). New values only where the design names them.</summary>
internal static class DetailLook
{
    /// <summary>Tests only: paints the detail as in high contrast, which cannot be switched on for one process.</summary>
    internal static bool ContrastForTests;
    internal static bool Contrast => ContrastForTests || SystemInformation.HighContrast;
    /// <summary>The muted ground of the pictures (design § 3): #E9EDF5 light, #070C17 dark.</summary>
    internal static Color Stage(DialogTheme theme) => Contrast ? SystemColors.Window : theme.Dark ? Color.FromArgb(0x07, 0x0C, 0x17) : Color.FromArgb(0xE9, 0xED, 0xF5);
    internal static Color Surface(DialogTheme theme) => Contrast ? SystemColors.Window : theme.Tokens.Panel;
    internal static Color Text(DialogTheme theme) => Contrast ? SystemColors.WindowText : theme.Tokens.Text;
    internal static Color Muted(DialogTheme theme) => Contrast ? SystemColors.WindowText : theme.Tokens.Muted;
    internal static Color Border(DialogTheme theme) => Contrast ? SystemColors.WindowText : theme.Tokens.Border;
    internal static Color Link(DialogTheme theme) => Contrast ? SystemColors.HotTrack : theme.Ink;
    /// <summary>The green of a „yes“ in the post tiles (design § 6), at least 3 : 1 on the panel.</summary>
    internal static Color Yes(DialogTheme theme) => Contrast ? SystemColors.WindowText : theme.Dark ? Color.FromArgb(0x4A, 0xDE, 0x80) : Color.FromArgb(0x15, 0x80, 0x3D);
    /// <summary>A soft frame of a quiet box on the panel.</summary>
    internal static Color Quiet(DialogTheme theme) => Contrast ? SystemColors.Window : GalleryView.Mix(theme.Tokens.Panel, theme.Tokens.Canvas, theme.Dark ? 60 : 70);

    internal static void Pill(Graphics g, Rectangle box, Color fill, Color? edge, int radius)
    {
        var mode = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var shape = GalleryView.Round(new(box.X, box.Y, box.Width - 1, box.Height - 1), radius))
        {
            using var brush = new SolidBrush(fill);
            g.FillPath(brush, shape);
            if (edge is { } line) { using var pen = new Pen(line); g.DrawPath(pen, shape); }
        }
        g.SmoothingMode = mode;
    }

    /// <summary>The small symbols of the detail, drawn as lines in a square box.</summary>
    internal enum Glyph { Pin, Clock, Envelope, Stamp, Postmark, Lines, Expand, Document }

    internal static void Draw(Graphics g, Glyph glyph, Rectangle box, Color color, float width)
    {
        var mode = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var pen = new Pen(color, width) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        float x = box.X, y = box.Y, s = Math.Min(box.Width, box.Height);
        PointF P(float a, float b) => new(x + a * s, y + b * s);
        switch (glyph)
        {
            case Glyph.Pin:
                g.DrawArc(pen, x + .22f * s, y + .08f * s, .56f * s, .56f * s, 150, 240);
                g.DrawLines(pen, [P(.26f, .5f), P(.5f, .92f), P(.74f, .5f)]);
                g.DrawEllipse(pen, x + .41f * s, y + .27f * s, .18f * s, .18f * s);
                break;
            case Glyph.Clock:
                g.DrawEllipse(pen, x + .1f * s, y + .1f * s, .8f * s, .8f * s);
                g.DrawLines(pen, [P(.5f, .28f), P(.5f, .5f), P(.68f, .6f)]);
                break;
            case Glyph.Envelope:
                g.DrawRectangle(pen, x + .1f * s, y + .22f * s, .8f * s, .56f * s);
                g.DrawLines(pen, [P(.12f, .26f), P(.5f, .54f), P(.88f, .26f)]);
                break;
            case Glyph.Stamp:
                g.DrawRectangle(pen, x + .14f * s, y + .14f * s, .72f * s, .72f * s);
                g.DrawRectangle(pen, x + .32f * s, y + .32f * s, .36f * s, .36f * s);
                break;
            case Glyph.Postmark:
                g.DrawEllipse(pen, x + .1f * s, y + .1f * s, .8f * s, .8f * s);
                g.DrawEllipse(pen, x + .3f * s, y + .3f * s, .4f * s, .4f * s);
                break;
            case Glyph.Lines:
                foreach (var (from, to) in new[] { (.14f, .86f), (.14f, .86f), (.14f, .6f) }.Select((l, i) => (P(l.Item1, .3f + i * .2f), P(l.Item2, .3f + i * .2f))))
                    g.DrawLine(pen, from, to);
                break;
            case Glyph.Expand:
                g.DrawLines(pen, [P(.58f, .18f), P(.82f, .18f), P(.82f, .42f)]);
                g.DrawLine(pen, P(.82f, .18f), P(.56f, .44f));
                g.DrawLines(pen, [P(.18f, .58f), P(.18f, .82f), P(.42f, .82f)]);
                g.DrawLine(pen, P(.18f, .82f), P(.44f, .56f));
                break;
            case Glyph.Document:
                g.DrawLines(pen, [P(.62f, .06f), P(.2f, .06f), P(.2f, .94f), P(.8f, .94f), P(.8f, .24f), P(.62f, .06f), P(.62f, .24f), P(.8f, .24f)]);
                for (int i = 0; i < 3; i++) g.DrawLine(pen, P(.32f, .46f + i * .14f), P(.68f, .46f + i * .14f));
                break;
        }
        g.SmoothingMode = mode;
    }
}

/// <summary>
/// HER-DETAIL: the pictures of a record as physical cards on a muted ground (design § 3–4). Front and back, or one part or
/// page at a time; the parts below. The stage owns the pictures it shows, independently of the thumbnail LRU, and loads them
/// asynchronously: a newer record or view cancels and throws away the older answers (<c>_pending</c>, <c>_generation</c>).
/// </summary>
internal sealed class RecordStage : Control
{
    internal enum Sides { Both, Front, Back }
    /// <summary>One thing that can be looked at: the front and back together, or one page of a part.</summary>
    internal sealed record StageView(string Caption, string Chip, IReadOnlyList<RecordImageSlot> Slots, bool Primary, string Group);

    private static readonly string[] SideNames = ["Líc a rub", "Jen líc", "Jen rub"];
    private readonly SideSwitch _switch = new(SideNames) { Name = "StageSides", AccessibleName = "Zobrazené strany" };
    private readonly StageCard[] _cards = [new() { Name = "StageCard0" }, new() { Name = "StageCard1" }];
    private readonly BackPrompt _prompt = new() { Name = "StageAddBack" };
    private readonly FluentButton _addImage = new() { Name = "StageAddImage", Text = "Upravit a přidat snímek", Size = new(196, 34) };
    private readonly FluentButton _diagnose = new() { Name = "StageDiagnose", Text = "Diagnostika médií…", Size = new(160, 34) };
    private readonly FluentButton _previousPage = new() { Name = "StagePrevious", Text = "‹", AccessibleName = "Předchozí strana nebo součást", Size = new(40, 40) };
    private readonly FluentButton _nextPage = new() { Name = "StageNext", Text = "›", AccessibleName = "Další strana nebo součást", Size = new(40, 40) };
    private readonly List<PartTile> _tiles = [];
    private readonly SemaphoreSlim _decoding = new(2);
    private readonly Dictionary<RecordImageSlot, Bitmap> _bitmaps = [];
    private readonly Dictionary<RecordImageSlot, ImageLoadStatus> _failed = [];
    private readonly Font _small = new("Segoe UI", 8.5f), _bold = new("Segoe UI", 10.5f, FontStyle.Bold), _ribbon = new("Segoe UI", 9f, FontStyle.Bold);
    private CancellationTokenSource? _pending;
    private long _generation;
    private int _edge;
    private readonly HashSet<Control> _showing = [];
    private List<StageView> _views = [];
    private int _view;
    private Sides _sides;
    private CatalogItem? _item;
    private object? _catalog;
    private string? _folder;
    private ArchivistImageService? _service;
    private ThumbnailManager? _thumbs;
    private Func<string> _catalogName = () => "";
    private DialogTheme _theme = new(true);
    private Rectangle _infoBox, _emptyBox, _partsBox;
    private string _info = "", _partsText = "";
    private bool _compact;

    internal event Action<string, string>? Enlarge;
    internal event Action? EditAsked, DiagnoseAsked;

    public RecordStage()
    {
        TabStop = false; // a group without a command of its own: Tab goes to what can be done
        Name = "RecordStage";
        AccessibleName = "Snímky záznamu";
        AccessibleRole = AccessibleRole.Grouping;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Controls.AddRange([_switch, _cards[0], _cards[1], _prompt, _addImage, _diagnose, _previousPage, _nextPage]);
        _switch.Changed += () => { _sides = (Sides)_switch.Selected; Arrange(); Invalidate(); };
        foreach (var card in _cards)
        {
            card.Activated += () => { if (_item != null && card.Slot is { } slot && card.Image != null) Enlarge?.Invoke(_item.Id, slot.Role); };
            card.Step += Step;
        }
        _prompt.Click += (_, _) => EditAsked?.Invoke();
        _addImage.Click += (_, _) => EditAsked?.Invoke();
        _diagnose.Click += (_, _) => DiagnoseAsked?.Invoke();
        _previousPage.Click += (_, _) => Step(-1);
        _nextPage.Click += (_, _) => Step(1);
        VisibleChanged += (_, _) => { if (!Visible) Release(); else { Arrange(); Load(); } };
    }

    private int Px(int n) => LogicalToDeviceUnits(n);
    internal IReadOnlyList<StageView> Views => _views;
    internal int ViewIndex => _view;
    internal Sides Shown => _sides;
    internal SideSwitch Switch => _switch;
    internal IReadOnlyList<StageCard> Cards => _cards;
    internal IReadOnlyList<PartTile> Tiles => _tiles;
    internal BackPrompt Prompt => _prompt;
    internal FluentButton AddImage => _addImage;
    internal FluentButton Diagnose => _diagnose;
    internal string InfoText => _info;
    internal string PartsText => _partsText;
    /// <summary>The pictures that are on the screen now.</summary>
    internal int PictureCount => _cards.Count(c => c.Visible && c.Image != null);
    /// <summary>A shown picture is still being read.</summary>
    internal bool Loading => _service != null && _cards.Any(c => c.Visible && c.Image == null && !c.Failed);

    internal void Attach(ThumbnailManager? thumbs, Func<string> catalogName)
    {
        _thumbs = thumbs;
        _catalogName = catalogName;
        if (thumbs != null) thumbs.Ready += _ => { if (Visible && !IsDisposed) foreach (var tile in _tiles) tile.Invalidate(); };
    }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal bool Compact
    {
        get => _compact;
        set { if (_compact == value) return; _compact = value; Arrange(); }
    }

    internal void Present(object? catalog, CatalogItem? item, string? folder, ArchivistImageService? service)
    {
        Release();
        (_catalog, _item, _folder, _service) = (catalog, item, folder, service);
        _views = item == null ? [] : ViewsOf(item);
        _view = 0;
        _sides = Sides.Both;
        _switch.Select(0, false);
        foreach (var tile in _tiles) { Controls.Remove(tile); tile.Dispose(); }
        _tiles.Clear();
        if (_views.Count > 1)
            for (int i = 0; i < _views.Count; i++)
            {
                var tile = new PartTile(this, i) { Name = "StagePart" + i, AccessibleName = _views[i].Caption };
                tile.Chosen += Go;
                tile.Step += Step;
                _tiles.Add(tile);
                Controls.Add(tile);
            }
        _partsText = PartsSummary();
        ApplyThemeToChildren();
        Arrange();
        Invalidate();
        Load();
    }

    /// <summary>What there is to look at, in the order of the parts row: the front and back first, then every page.</summary>
    internal static List<StageView> ViewsOf(CatalogItem item)
    {
        var views = new List<StageView>();
        var slots = RecordImageStrip.ExtractSlots(item);
        var front = slots.FirstOrDefault(s => s.Role == "front");
        var back = slots.FirstOrDefault(s => s.Role == "back");
        if (front != null || back != null)
            views.Add(new(front != null && back != null ? "Líc a rub" : front != null ? "Líc" : "Rub", "", [.. new[] { front, back }.OfType<RecordImageSlot>()], true, "primary"));
        var parts = item.Raw["components"] as JsonArray;
        // 1.7.0: a multi-page document is told by its own pages, not by a front and a back.
        var document = RecordSchema.IsMultiPageType(item.DocumentType) ? DocumentStructure.Read(item) : null;
        if (views is [{ Slots.Count: 1 }] && document?.CoverPage is { Label.Length: > 0 } cover) views[0] = views[0] with { Caption = CatalogText.OneLine(cover.Label, 40), Chip = CatalogText.OneLine(cover.Label, 40) };
        foreach (var slot in slots.Where(s => s.Role is not ("front" or "back")))
        {
            var role = slot.Role.Split('/');
            JsonObject? part = role.Length == 4 && int.TryParse(role[1], out int ci) && parts != null && ci >= 0 && ci < parts.Count ? parts[ci] as JsonObject : null;
            int page = role.Length == 4 && int.TryParse(role[3], out int pi) ? pi + 1 : 1;
            string type = part != null ? CatalogText.Part(part).Type : slot.Label;
            int count = part != null ? CatalogItem.Pages(part).Count() : 1;
            if (document is { DocumentType: "accordionFold" } && part != null && document.Pages.FirstOrDefault(p => p.Ref.ComponentId == StrictJson.Text(part["id"]) && p.Ref.PageId == StrictJson.Text(CatalogItem.Pages(part).ElementAtOrDefault(page - 1)?["id"])) is { Label.Length: > 0 } shown)
            {
                string name = CatalogText.OneLine(shown.IsMainDocument ? shown.Label : $"{shown.ComponentLabel}: {shown.Label}", 60);
                views.Add(new(name, name, [slot], false, role[1]));
                continue;
            }
            string chip = count > 1 ? $"Strana {page} z {count}" : type;
            views.Add(new(count > 1 ? $"{type}, strana {page} z {count}" : type, chip, [slot], false, role.Length == 4 ? role[1] : slot.Role));
        }
        return views;
    }

    private string PartsSummary()
    {
        if (_views.Count < 2) return "";
        if (_item is { } item && RecordSchema.IsMultiPageType(item.DocumentType))
        {
            var document = DocumentStructure.Read(item);
            string pages = item.DocumentType == "accordionFold" ? CatalogText.Count(document.Panels.Count, "panel", "panely", "panelů") : CatalogText.Count(document.MainPages.Count, "strana", "strany", "stran");
            return string.Join(" · ", document.AttachmentPages.GroupBy(p => p.Ref.ComponentId).Select(g => CatalogText.OneLine(g.First().ComponentLabel, 40)).Prepend(pages)) + " · ←/→ listuje";
        }
        var groups = _views.GroupBy(v => v.Group).Select(g => g.First().Primary ? g.First().Caption
            : g.Count() > 1 ? CatalogText.Count(g.Count(), "strana", "strany", "stran") : g.First().Chip);
        return string.Join(" · ", groups) + " · ←/→ listuje";
    }

    private IReadOnlyList<RecordImageSlot> ShownSlots()
    {
        if (_views.Count == 0) return [];
        var view = _views[_view];
        if (!view.Primary || view.Slots.Count < 2) return view.Slots;
        return _sides switch { Sides.Front => [view.Slots[0]], Sides.Back => [view.Slots[1]], _ => view.Slots };
    }

    internal void Go(int index)
    {
        if (index < 0 || index >= _views.Count || index == _view) return;
        _view = index;
        _sides = Sides.Both;
        _switch.Select(0, false);
        Arrange();
        Invalidate();
        Load();
        foreach (var tile in _tiles) tile.Invalidate();
    }

    internal void Step(int delta)
    {
        if (_views.Count < 2) return;
        Go(Math.Clamp(_view + delta, 0, _views.Count - 1));
    }

    private double Aspect(RecordImageSlot slot) =>
        _bitmaps.TryGetValue(slot, out var image) && image.Height > 0 ? (double)image.Width / image.Height : slot.Role is "front" or "back" ? 1.5 : 0.71;

    /// <summary>The height the stage needs at a width when it stands above the data (the small window, design § 5).</summary>
    internal int HeightFor(int width)
    {
        int pad = Px(16), top = pad + Px(34) + Px(12), parts = _views.Count > 1 ? Px(12) + Px(56) : 0;
        var shown = ShownSlots();
        int cards;
        if (shown.Count == 0) cards = Px(220);
        else
        {
            int frame = Px(8), room = width - 2 * pad;
            int w = shown.Count == 2 ? (room - Px(16)) / 2 : Math.Min(room, Px(460));
            cards = shown.Max(s => (int)((w - 2 * frame) / Aspect(s)) + 2 * frame);
            cards = Math.Clamp(cards, Px(150), Px(340));
        }
        return top + cards + parts + pad;
    }

    private static Rectangle Fit(Rectangle box, double aspect, int frame)
    {
        int innerW = Math.Max(1, box.Width - 2 * frame), innerH = Math.Max(1, box.Height - 2 * frame);
        int w = innerW, h = (int)Math.Round(w / aspect);
        if (h > innerH) { h = innerH; w = (int)Math.Round(h * aspect); }
        w += 2 * frame;
        h += 2 * frame;
        return new(box.X + (box.Width - w) / 2, box.Y + (box.Height - h) / 2, w, h);
    }

    internal void Arrange()
    {
        if (ClientSize.Width < 40 || ClientSize.Height < 40) return;
        int width = ClientSize.Width, height = ClientSize.Height, pad = Px(_compact ? 16 : 24), gap = Px(16), frame = Px(8);
        bool wanted = _item?.IsWishlist == true;
        var view = _views.Count > 0 ? _views[_view] : null;
        var shown = ShownSlots();

        // The top row: which sides, and a note on the shape of the picture.
        int row = Px(34), x = pad + (wanted ? Px(64) : 0);
        _switch.Visible = view is { Primary: true, Slots.Count: 2 };
        if (_switch.Visible) { _switch.SetBounds(x, pad, _switch.PreferredWidth, row); x = _switch.Right + gap; }
        _info = InfoLine(shown, view);
        _infoBox = Rectangle.FromLTRB(x, pad, width - pad, pad + row);

        int top = pad + row + Px(12);
        bool parts = _tiles.Count > 0;
        int partsHeight = parts ? Px(56) : 0;
        int bottom = height - pad - (parts ? partsHeight + Px(12) : 0);
        var area = Rectangle.FromLTRB(pad, top, width - pad, Math.Max(top + Px(40), bottom));

        // What is shown is collected first and set once at the end: hiding and showing windows on every pass costs the most.
        _showing.Clear();
        _emptyBox = Rectangle.Empty;

        if (shown.Count == 0)
        {
            _emptyBox = area;
            int textBottom = area.Y + area.Height / 2 + Px(44);
            _addImage.Width = TextRenderer.MeasureText(_addImage.Text, _addImage.Font).Width + Px(32);
            _addImage.SetBounds(area.X + (area.Width - _addImage.Width) / 2, Math.Min(textBottom, area.Bottom - _addImage.Height), _addImage.Width, Px(34));
            if (_item != null) _showing.Add(_addImage);
        }
        else if (shown.Count == 2)
        {
            bool stacked = !_compact && Aspect(shown[0]) >= 1;
            for (int i = 0; i < 2; i++)
            {
                var box = stacked ? new Rectangle(area.X, area.Y + i * ((area.Height - gap) / 2 + gap), area.Width, (area.Height - gap) / 2)
                    : new Rectangle(area.X + i * ((area.Width - gap) / 2 + gap), area.Y, (area.Width - gap) / 2, area.Height);
                Place(_cards[i], shown[i], Fit(box, Aspect(shown[i]), frame), wanted);
            }
        }
        else
        {
            var box = area;
            bool pages = !view!.Primary && _views.Count > 1;
            if (pages)
            {
                int arrow = Px(40);
                _previousPage.SetBounds(box.X, box.Y + (box.Height - arrow) / 2, arrow, arrow);
                _nextPage.SetBounds(box.Right - arrow, box.Y + (box.Height - arrow) / 2, arrow, arrow);
                _showing.Add(_previousPage);
                _showing.Add(_nextPage);
                _previousPage.Enabled = _view > 0;
                _nextPage.Enabled = _view < _views.Count - 1;
                box = Rectangle.FromLTRB(box.X + arrow + gap, box.Y, box.Right - arrow - gap, box.Bottom);
            }
            // RV-05: a missing back never takes half of the area, only a narrow invitation next to the front.
            // 1.7.0: a multi-page document has pages; one with fronts only misses nothing.
            bool invite = !RecordSchema.IsMultiPageType(_item!.DocumentType) && view.Primary && view.Slots.Count == 1 && view.Slots[0].Role == "front" && !wanted && _sides == Sides.Both;
            int promptWidth = Px(_compact ? 84 : 104);
            if (invite) box = Rectangle.FromLTRB(box.X, box.Y, box.Right - promptWidth - gap, box.Bottom);
            if (!_compact && !pages && !invite) box = Rectangle.Inflate(box, -Math.Max(0, (box.Width - Px(900)) / 2), 0);
            var card = Fit(box, Aspect(shown[0]), frame);
            if (invite)
            {
                // The front next to the invitation, both together in the middle of the area.
                card.X = area.X + (area.Width - (card.Width + gap + promptWidth)) / 2;
                int ph = Math.Min(card.Height, Px(200));
                _prompt.SetBounds(card.Right + gap, card.Y + (card.Height - ph) / 2, promptWidth, ph);
                _showing.Add(_prompt);
            }
            Place(_cards[0], shown[0], card, wanted);
        }

        // A picture that could not be read: the way to the diagnostics, under the card.
        var broken = _cards.FirstOrDefault(c => _showing.Contains(c) && c.Image == null && c.Failed);
        if (broken != null)
        {
            _diagnose.Width = TextRenderer.MeasureText(_diagnose.Text, _diagnose.Font).Width + Px(28);
            _diagnose.SetBounds(broken.Left + (broken.Width - _diagnose.Width) / 2, Math.Min(broken.Bottom - Px(34) - Px(12), broken.Top + broken.Height / 2 + Px(18)), _diagnose.Width, Px(34));
            if (broken.Height > Px(110)) { _showing.Add(_diagnose); _diagnose.BringToFront(); }
        }
        foreach (Control piece in (Control[])[_cards[0], _cards[1], _prompt, _addImage, _diagnose, _previousPage, _nextPage])
            piece.Visible = _showing.Contains(piece); // the same value again costs nothing

        // The parts: as many tiles as fit, the chosen one always among them.
        _partsBox = parts ? new Rectangle(pad, height - pad - partsHeight, width - 2 * pad, partsHeight) : Rectangle.Empty;
        if (parts)
        {
            int label = TextRenderer.MeasureText("Součásti", _bold).Width + Px(16), tileW = Px(64), tileGap = Px(8);
            int room = Math.Max(tileW, _partsBox.Width - label - Px(8));
            int capacity = Math.Max(1, (room + tileGap) / (tileW + tileGap));
            int first = Math.Clamp(_view - capacity / 2, 0, Math.Max(0, _tiles.Count - capacity));
            for (int i = 0; i < _tiles.Count; i++)
            {
                bool seen = i >= first && i < first + capacity;
                _tiles[i].Visible = seen;
                if (seen) _tiles[i].SetBounds(_partsBox.X + label + (i - first) * (tileW + tileGap), _partsBox.Y + Px(4), tileW, partsHeight - Px(8));
            }
        }
    }

    private void Place(StageCard card, RecordImageSlot slot, Rectangle bounds, bool wanted)
    {
        var view = _views[_view];
        card.Slot = slot;
        card.Chip = !view.Primary ? view.Chip : wanted && view.Slots.Count == 1 ? "Ukázka" : view.Chip.Length > 0 ? view.Chip : slot.Label;
        card.Image = _bitmaps.GetValueOrDefault(slot);
        card.Failed = _failed.ContainsKey(slot);
        card.Status = card.Failed ? RecordImageStrip.StatusText(_failed[slot]) : _service == null ? "Bez obrázku" : "Načítám…";
        card.AccessibleName = card.Image != null ? $"{card.Chip} – zvětšit" : $"{card.Chip} – {card.Status}";
        card.SetBounds(bounds.X, bounds.Y, bounds.Width, bounds.Height);
        _showing.Add(card);
        card.Invalidate();
    }

    private string InfoLine(IReadOnlyList<RecordImageSlot> shown, StageView? view)
    {
        var image = shown.Select(s => _bitmaps.GetValueOrDefault(s)).FirstOrDefault(b => b != null);
        if (image == null) return "";
        string shape = image.Width >= image.Height ? "Na šířku" : "Na výšku";
        return view is { Primary: false } ? $"{view.Caption} · klik na snímek = zvětšit" : $"{shape} · klik na snímek = zvětšit";
    }

    // ---- Loading ------------------------------------------------------------------------------------------------------

    private int NeededEdge()
    {
        int edge = _cards.Where(c => c.Visible).Select(c => Math.Max(c.Width, c.Height)).DefaultIfEmpty(0).Max();
        if (edge == 0) edge = Math.Max(ClientSize.Width, ClientSize.Height) / 2;
        return Math.Clamp(edge, Px(200), 1536);
    }

    private void Load()
    {
        if (_item == null || _service == null || !Visible || IsDisposed || _views.Count == 0) return;
        var wanted = _views[_view].Slots;
        foreach (var slot in _bitmaps.Keys.Where(s => !wanted.Contains(s)).ToArray())
        {
            foreach (var card in _cards.Where(c => c.Slot == slot)) card.Image = null;
            _bitmaps.Remove(slot, out var old);
            old?.Dispose();
        }
        int edge = NeededEdge();
        bool grow = edge > _edge * 5 / 4;
        if (grow) _edge = edge;
        _pending ??= new();
        foreach (var slot in wanted)
            if ((grow && !_failed.ContainsKey(slot)) || (!_bitmaps.ContainsKey(slot) && !_failed.ContainsKey(slot)))
                _ = LoadSlot(slot, _catalog, _folder, _edge, _generation, _service, _pending.Token);
    }

    private async Task LoadSlot(RecordImageSlot slot, object? catalog, string? folder, int edge, long generation, ArchivistImageService service, CancellationToken token)
    {
        Bitmap? bitmap = null;
        try
        {
            ImageLoadStatus status;
            await _decoding.WaitAsync(token).ConfigureAwait(false);
            try
            {
                var decoded = await Task.Run(() => slot.RelativePath.Length > 0
                    ? service.DecodeFileAsync(folder, slot.RelativePath, edge, true, token)
                    : service.DecodeEmbeddedAsync(slot.EmbeddedDataUrl ?? "", edge, true, token), token).ConfigureAwait(false);
                status = decoded.Status;
                token.ThrowIfCancellationRequested();
                bitmap = ThumbnailManager.TryDecodeBitmap(decoded);
            }
            finally { _decoding.Release(); }
            token.ThrowIfCancellationRequested();
            await InvokeAsync(() =>
            {
                if (token.IsCancellationRequested || IsDisposed || generation != _generation || !ReferenceEquals(catalog, _catalog) ||
                    slot.RecordId != _item?.Id || folder != _folder || _views.Count == 0 || !_views[_view].Slots.Contains(slot)) return;
                if (bitmap == null) { if (!_bitmaps.ContainsKey(slot)) _failed[slot] = status; }
                else if (!_bitmaps.TryGetValue(slot, out var had) || had.Width * had.Height < bitmap.Width * bitmap.Height)
                {
                    foreach (var card in _cards.Where(c => c.Slot == slot)) card.Image = null;
                    _bitmaps[slot] = bitmap;
                    bitmap = null;
                    had?.Dispose();
                }
                Arrange();
                Invalidate();
            }, token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) { }
        catch (InvalidOperationException) when (token.IsCancellationRequested || IsDisposed || !IsHandleCreated) { }
        finally { bitmap?.Dispose(); }
    }

    /// <summary>Forgets the pictures: a new record, a hidden page or the end.</summary>
    private void Release()
    {
        _generation++;
        _pending?.Cancel();
        _pending?.Dispose();
        _pending = null;
        _edge = 0;
        foreach (var card in _cards) card.Image = null;
        foreach (var bitmap in _bitmaps.Values) bitmap.Dispose();
        _bitmaps.Clear();
        _failed.Clear();
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        Arrange();
        if (Visible) Load();
    }

    // ---- Painting -----------------------------------------------------------------------------------------------------

    internal void Apply(DialogTheme theme)
    {
        _theme = theme;
        BackColor = DetailLook.Stage(theme);
        ApplyThemeToChildren();
        Invalidate(true);
    }

    private void ApplyThemeToChildren()
    {
        _switch.Theme = _theme;
        foreach (var card in _cards) card.Theme = _theme;
        _prompt.Theme = _theme;
        foreach (var tile in _tiles) tile.Theme = _theme;
        foreach (var button in new[] { _addImage, _diagnose, _previousPage, _nextPage }) _theme.Apply(button, BackColor);
    }

    internal void PaintThumbnail(Graphics g, int index, Rectangle box)
    {
        if (index < 0 || index >= _views.Count || _thumbs == null) return;
        var slots = _views[index].Slots;
        int gap = slots.Count > 1 ? Px(2) : 0, w = (box.Width - gap * (slots.Count - 1)) / Math.Max(1, slots.Count);
        for (int i = 0; i < slots.Count; i++)
        {
            var part = new Rectangle(box.X + i * (w + gap), box.Y, w, box.Height);
            var (bitmap, _, _) = _thumbs.GetOrRequest(_catalogName(), _folder, slots[i].RelativePath, slots[i].EmbeddedDataUrl, ThumbnailCache.GalleryEdge);
            if (bitmap != null) RecordImageStrip.DrawAspectFit(g, bitmap, part);
            else { using var fill = new SolidBrush(GalleryView.Mix(DetailLook.Surface(_theme), DetailLook.Text(_theme), 8)); g.FillRectangle(fill, part); }
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        Color text = DetailLook.Text(_theme), muted = DetailLook.Muted(_theme);
        // The cards lie on the ground: a soft shadow under each.
        if (!DetailLook.Contrast)
            foreach (var card in _cards.Where(c => c.Visible))
                for (int i = 1; i <= 3; i++)
                {
                    using var shade = new SolidBrush(Color.FromArgb(_theme.Dark ? 34 : 14, 0, 0, 0));
                    g.FillRectangle(shade, new Rectangle(card.Left - i + 1, card.Top + i, card.Width + 2 * i - 2, card.Height + i));
                }
        if (_info.Length > 0)
            TextRenderer.DrawText(g, _info, _small, _infoBox, muted, TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
        if (!_emptyBox.IsEmpty)
        {
            int icon = Px(48), y = _emptyBox.Y + _emptyBox.Height / 2 - Px(96);
            DetailLook.Draw(g, DetailLook.Glyph.Document, new(_emptyBox.X + (_emptyBox.Width - icon) / 2, y, icon, icon), muted, Px(2));
            y += icon + Px(12);
            TextRenderer.DrawText(g, "Dokument bez snímku", _bold, new Rectangle(_emptyBox.X, y, _emptyBox.Width, _bold.Height + Px(4)), text, TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            y += _bold.Height + Px(8);
            string where = _compact ? "Všechny údaje záznamu jsou níže. Snímek lze doplnit v editoru." : "Všechny údaje záznamu jsou vpravo. Snímek lze doplnit v editoru.";
            int width = Math.Min(_emptyBox.Width, Px(320));
            TextRenderer.DrawText(g, where, Font, new Rectangle(_emptyBox.X + (_emptyBox.Width - width) / 2, y, width, Math.Max(1, _addImage.Top - y - Px(8))), muted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.TextBoxControl);
        }
        if (!_partsBox.IsEmpty)
        {
            TextRenderer.DrawText(g, "Součásti", _bold, new Rectangle(_partsBox.X, _partsBox.Y, _partsBox.Width, _partsBox.Height), text, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
            int after = _tiles.Where(t => t.Visible).Select(t => t.Right).DefaultIfEmpty(_partsBox.X).Max() + Px(12);
            if (after < _partsBox.Right - Px(40))
                TextRenderer.DrawText(g, _partsText, _small, Rectangle.FromLTRB(after, _partsBox.Y, _partsBox.Right, _partsBox.Bottom), muted,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
        }
        if (_item?.IsWishlist == true) PaintRibbon(g);
    }

    /// <summary>The WANTED band across the corner (design § 4); the word stays English on purpose.</summary>
    private void PaintRibbon(Graphics g)
    {
        var state = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TranslateTransform(Px(46), Px(46));
        g.RotateTransform(-45);
        var band = new Rectangle(-Px(100), -Px(13), Px(200), Px(26));
        using (var fill = new SolidBrush(DetailLook.Contrast ? SystemColors.Highlight : _theme.Accent)) g.FillRectangle(fill, band);
        // TextRenderer ignores the rotation of the transform; GDI+ text follows it.
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        using (var ink = new SolidBrush(DetailLook.Contrast ? SystemColors.HighlightText : _theme.OnAccent))
        using (var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap })
            g.DrawString("WANTED", _ribbon, ink, band, format);
        g.Restore(state);
    }

    protected override void OnDpiChangedAfterParent(EventArgs e) { base.OnDpiChangedAfterParent(e); Arrange(); }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { Release(); _small.Dispose(); _bold.Dispose(); _ribbon.Dispose(); }
        base.Dispose(disposing);
    }
}

/// <summary>One picture as a card of paper: a frame, the side on a small label, the sign of enlarging. A click enlarges.</summary>
internal sealed class StageCard : Control
{
    private readonly Font _chip = new("Segoe UI", 8.5f, FontStyle.Bold);
    private bool _hot;

    public StageCard()
    {
        TabStop = true;
        AccessibleRole = AccessibleRole.PushButton;
        Cursor = Cursors.Hand;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
    }

    internal event Action? Activated;
    internal event Action<int>? Step;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Bitmap? Image { get; set; }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal RecordImageSlot? Slot { get; set; }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal string Chip { get; set; } = "";
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal string Status { get; set; } = "";
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal bool Failed { get; set; }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal DialogTheme Theme { get; set; } = new(true);
    private int Px(int n) => LogicalToDeviceUnits(n);
    /// <summary>Where the picture is drawn inside the frame.</summary>
    internal Rectangle Picture => Rectangle.Inflate(ClientRectangle, -Px(8), -Px(8));
    internal Rectangle ChipBox => new(Px(14), Px(14), TextRenderer.MeasureText(Chip, _chip).Width + Px(16), TextRenderer.MeasureText("Ág", _chip).Height + Px(4));

    protected override void OnMouseEnter(EventArgs e) { _hot = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hot = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnClick(EventArgs e) { base.OnClick(e); Focus(); Activated?.Invoke(); }
    protected override bool IsInputKey(Keys keyData) => (keyData & Keys.KeyCode) is Keys.Left or Keys.Right || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyCode is Keys.Enter or Keys.Space) { Activated?.Invoke(); e.Handled = true; }
        else if (e.KeyCode is Keys.Left or Keys.Right) { Step?.Invoke(e.KeyCode == Keys.Left ? -1 : 1); e.Handled = true; }
    }

    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        bool contrast = DetailLook.Contrast;
        g.Clear(Parent?.BackColor ?? DetailLook.Stage(Theme));
        var paper = contrast ? SystemColors.Window : Theme.Dark ? GalleryView.Mix(Theme.Tokens.Panel, Color.Black, 20) : Color.White;
        using (var fill = new SolidBrush(paper)) g.FillRectangle(fill, ClientRectangle);
        using (var edge = new Pen(contrast ? SystemColors.WindowText : Color.FromArgb(Theme.Dark ? 70 : 40, Theme.Tokens.Border))) g.DrawRectangle(edge, 0, 0, Width - 1, Height - 1);
        var picture = Picture;
        if (Image != null) RecordImageStrip.DrawAspectFit(g, Image, picture);
        else
        {
            using (var empty = new SolidBrush(contrast ? SystemColors.Window : GalleryView.Mix(paper, Theme.Tokens.Text, 6))) g.FillRectangle(empty, picture);
            var font = Font;
            TextRenderer.DrawText(g, Status, font, new Rectangle(picture.X, picture.Y + picture.Height / 2 - Px(36), picture.Width, Px(28)), DetailLook.Muted(Theme),
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
        if (Chip.Length > 0)
        {
            var chip = ChipBox;
            chip.Width = Math.Min(chip.Width, Math.Max(Px(24), Width - Px(28)));
            DetailLook.Pill(g, chip, contrast ? SystemColors.WindowText : Color.FromArgb(220, 40, 48, 64), null, chip.Height / 2);
            TextRenderer.DrawText(g, Chip, _chip, chip, contrast ? SystemColors.Window : Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        }
        if (Image != null && Width > Px(120))
        {
            int size = Px(30);
            var zoom = new Rectangle(Width - Px(14) - size, Px(14), size, size);
            DetailLook.Pill(g, zoom, contrast ? SystemColors.WindowText : Color.FromArgb(_hot ? 235 : 200, 40, 48, 64), null, Px(6));
            DetailLook.Draw(g, DetailLook.Glyph.Expand, Rectangle.Inflate(zoom, -Px(7), -Px(7)), contrast ? SystemColors.Window : Color.White, Px(2));
        }
        if (Focused && ShowFocusCues)
        {
            using var focus = new Pen(contrast ? SystemColors.Highlight : Theme.Accent, Px(2));
            g.DrawRectangle(focus, Px(1), Px(1), Width - Px(3), Height - Px(3));
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { Image = null; _chip.Dispose(); }
        base.Dispose(disposing);
    }
}

/// <summary>„Rub nenaskenován · Přidat v editoru“: a narrow dashed invitation instead of an empty half (design § 4).</summary>
internal sealed class BackPrompt : Control
{
    private readonly Font _bold = new("Segoe UI", 9f, FontStyle.Bold), _small = new("Segoe UI", 8.5f);

    public BackPrompt()
    {
        TabStop = true;
        AccessibleRole = AccessibleRole.PushButton;
        AccessibleName = "Rub nenaskenován – přidat v editoru";
        Cursor = Cursors.Hand;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
    }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal DialogTheme Theme { get; set; } = new(true);
    private int Px(int n) => LogicalToDeviceUnits(n);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyCode is Keys.Enter or Keys.Space) { OnClick(EventArgs.Empty); e.Handled = true; }
    }

    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? DetailLook.Stage(Theme));
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var shape = GalleryView.Round(new(1, 1, Width - 3, Height - 3), Px(8)))
        using (var pen = new Pen(Focused && ShowFocusCues ? (DetailLook.Contrast ? SystemColors.Highlight : Theme.Accent) : DetailLook.Muted(Theme), Px(Focused && ShowFocusCues ? 2 : 1)) { DashStyle = DashStyle.Dash })
            g.DrawPath(pen, shape);
        g.SmoothingMode = SmoothingMode.Default;
        const TextFormatFlags centre = TextFormatFlags.HorizontalCenter | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.TextBoxControl;
        int line = TextRenderer.MeasureText("Ág", _small).Height, inner = Width - Px(12);
        int linkHeight = TextRenderer.MeasureText(g, "Přidat v editoru", _bold, new(inner, int.MaxValue), centre).Height;
        int total = line + Px(4) + line + Px(10) + linkHeight, y = Math.Max(Px(6), (Height - total) / 2);
        TextRenderer.DrawText(g, "Rub", _bold, new Rectangle(Px(6), y, inner, line + Px(2)), DetailLook.Text(Theme), centre);
        y += line + Px(4);
        TextRenderer.DrawText(g, "nenaskenován", _small, new Rectangle(Px(6), y, inner, line + Px(2)), DetailLook.Muted(Theme), centre);
        y += line + Px(10);
        TextRenderer.DrawText(g, "Přidat v editoru", _bold, new Rectangle(Px(6), y, inner, linkHeight), DetailLook.Link(Theme), centre);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { _bold.Dispose(); _small.Dispose(); }
        base.Dispose(disposing);
    }
}

/// <summary>One part in the row under the pictures; the chosen one has the accent frame.</summary>
internal sealed class PartTile : Control
{
    private readonly RecordStage _stage;
    private readonly int _index;

    public PartTile(RecordStage stage, int index)
    {
        _stage = stage;
        _index = index;
        TabStop = true;
        AccessibleRole = AccessibleRole.RadioButton;
        Cursor = Cursors.Hand;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
    }

    internal event Action<int>? Chosen;
    internal event Action<int>? Step;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal DialogTheme Theme { get; set; } = new(true);
    internal bool Selected => _stage.ViewIndex == _index;
    private int Px(int n) => LogicalToDeviceUnits(n);

    protected override void OnClick(EventArgs e) { base.OnClick(e); Focus(); Chosen?.Invoke(_index); }
    protected override bool IsInputKey(Keys keyData) => (keyData & Keys.KeyCode) is Keys.Left or Keys.Right || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyCode is Keys.Enter or Keys.Space) { Chosen?.Invoke(_index); e.Handled = true; }
        else if (e.KeyCode is Keys.Left or Keys.Right) { Step?.Invoke(e.KeyCode == Keys.Left ? -1 : 1); e.Handled = true; }
    }

    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

    protected override AccessibleObject CreateAccessibilityInstance() => new TileAccessible(this);

    private sealed class TileAccessible(PartTile owner) : ControlAccessibleObject(owner)
    {
        public override AccessibleStates State => base.State | (owner.Selected ? AccessibleStates.Checked : 0);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        bool contrast = DetailLook.Contrast;
        g.Clear(Parent?.BackColor ?? DetailLook.Stage(Theme));
        var box = new Rectangle(0, 0, Width - 1, Height - 1);
        DetailLook.Pill(g, box, DetailLook.Surface(Theme), DetailLook.Border(Theme), Px(6));
        _stage.PaintThumbnail(g, _index, Rectangle.Inflate(ClientRectangle, -Px(6), -Px(6)));
        if (Selected || (Focused && ShowFocusCues))
        {
            using var pen = new Pen(contrast ? SystemColors.Highlight : Theme.Accent, Px(2));
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using var shape = GalleryView.Round(new(Px(1), Px(1), Width - Px(3), Height - Px(3)), Px(6));
            g.DrawPath(pen, shape);
        }
    }
}

/// <summary>„Líc a rub / Jen líc / Jen rub“: a segmented switch, arrows move the choice.</summary>
internal class SideSwitch : Control
{
    private readonly string[] _items;
    private int _selected;

    public SideSwitch(string[] items)
    {
        _items = items;
        TabStop = true;
        AccessibleRole = AccessibleRole.PageTabList;
        AccessibleDescription = "Šipky vlevo a vpravo přepínají";
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
    }

    internal event Action? Changed;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal DialogTheme Theme { get; set; } = new(true);
    internal int Selected => _selected;
    internal IReadOnlyList<string> Items => _items;
    protected int Px(int n) => LogicalToDeviceUnits(n);
    protected virtual int Segment(int i) => TextRenderer.MeasureText(_items[i], Font).Width + Px(28);
    internal int PreferredWidth => _items.Select((_, i) => Segment(i)).Sum() + Px(8);

    internal void Select(int index, bool notify)
    {
        index = Math.Clamp(index, 0, _items.Length - 1);
        if (index == _selected && !notify) { Invalidate(); return; }
        _selected = index;
        AccessibleDescription = $"{_items[index]} · šipky vlevo a vpravo přepínají";
        Invalidate();
        if (notify) Changed?.Invoke();
    }

    internal Rectangle SegmentBox(int index)
    {
        int x = Px(4);
        for (int i = 0; i < index; i++) x += Segment(i);
        return new(x, Px(4), Segment(index), Height - Px(8));
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();
        for (int i = 0; i < _items.Length; i++) if (SegmentBox(i).Contains(e.Location)) { Select(i, true); return; }
    }

    protected override bool IsInputKey(Keys keyData) => (keyData & Keys.KeyCode) is Keys.Left or Keys.Right || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyCode is Keys.Left or Keys.Right) { Select(_selected + (e.KeyCode == Keys.Left ? -1 : 1), true); e.Handled = true; }
    }

    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        bool contrast = DetailLook.Contrast;
        var ground = Parent?.BackColor ?? DetailLook.Stage(Theme);
        g.Clear(ground);
        DetailLook.Pill(g, ClientRectangle, contrast ? SystemColors.Window : GalleryView.Mix(ground, Theme.Tokens.Text, Theme.Dark ? 12 : 7),
            contrast ? SystemColors.WindowText : null, Px(8));
        for (int i = 0; i < _items.Length; i++)
        {
            var box = SegmentBox(i);
            bool on = i == _selected;
            if (on) DetailLook.Pill(g, box, contrast ? SystemColors.Highlight : Theme.Dark ? Theme.Tokens.Raised : Color.White, contrast ? null : Theme.Tokens.Border, Px(6));
            DrawItem(g, i, box, on, contrast ? (on ? SystemColors.HighlightText : SystemColors.WindowText) : on ? Theme.Tokens.Text : Theme.Tokens.Muted);
        }
        if (Focused && ShowFocusCues)
        {
            using var pen = new Pen(contrast ? SystemColors.Highlight : Theme.Accent, Px(2));
            var box = SegmentBox(_selected);
            g.DrawRectangle(pen, box.X, box.Y, box.Width - 1, box.Height - 1);
        }
    }

    protected virtual void DrawItem(Graphics g, int index, Rectangle box, bool on, Color ink)
    {
        using var font = on ? new Font(Font, FontStyle.Bold) : null;
        TextRenderer.DrawText(g, _items[index], font ?? Font, box, ink, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
    }
}
