using System.Globalization;
using System.Text.Json;
using RadimHub.Archivist;
using RadimHub.Controls;

namespace RadimHub.Modules.Archivist.UI;

/// <summary>
/// HER-DETAIL: the data of a record as a description next to its pictures (design § 3). The header, then Kolekce, Pošta,
/// Lokalita, Korespondence, Hledám, Poznámky and the footer. Everything comes from the same <see cref="ReportText"/> as the
/// whole text of the record; what a section shows is marked, and all the rest is under „Všechna pole záznamu“, so no value
/// disappears. The screen reader and Ctrl+C get the whole text. A section without data is left out.
/// </summary>
internal sealed class RecordSheet : Control
{
    internal const string Basic = "Základní údaje", Post = "Pošta", Place = "Lokalita", Document = "Údaje dokumentu", Record = "Záznam";
    internal const string Unknown = "neuvedeno";
    private readonly HeadBlock _head = new() { Name = "SheetHead" };
    private readonly FactBlock _collections = new("Kolekce") { Name = "SheetCollections", Boxed = true };
    private readonly FactBlock _post = new("Pošta") { Name = "SheetPost" };
    private readonly FactBlock _place = new("Lokalita") { Name = "SheetPlace" };
    private readonly FactBlock _letters = new("Korespondence") { Name = "SheetLetters" };
    private readonly FactBlock _wanted = new("Hledám") { Name = "SheetWanted" };
    private readonly FactBlock _notes = new("Poznámky") { Name = "SheetNotes" };
    private readonly FactBlock _footer = new("") { Name = "SheetFooter", Rule = true };
    private readonly FactSheet _rest = new() { Name = "ProfileFacts", AccessibleName = "Další pole záznamu" };
    private readonly LinkLabel _all = new() { Name = "SheetAllFields", Text = "Všechna pole záznamu", AutoSize = true, UseMnemonic = false };
    private readonly LinkLabel _onMap = new() { Name = "SheetOnMap", Text = "Otevřít na mapě", AutoSize = true, UseMnemonic = false };
    private readonly List<CollectionChip> _chips = [];
    private readonly HashSet<string> _shown = new(StringComparer.Ordinal);
    private readonly List<PostTile> _tiles = [];
    private ReportText _report = new();
    private CatalogItem? _item;
    private DialogTheme _theme = new(true);
    private ThumbnailManager? _thumbs;
    private Func<IMapTileProvider?> _maps = () => null;
    private Func<string> _catalogName = () => "";
    private string? _folder;
    private Bitmap? _map;
    private long _mapGeneration;
    private bool _expanded, _compact;

    internal event Action<string>? CollectionAsked;
    internal event Action? MapAsked;
    internal event Action<Uri>? SourceAsked;
    internal event Action? Resized;

    internal sealed record PostTile(DetailLook.Glyph Glyph, string Label, string Value, bool Known, bool Yes);

    public RecordSheet()
    {
        Name = "RecordSheet";
        AccessibleName = "Detail záznamu";
        AccessibleRole = AccessibleRole.Document;
        TabStop = true;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable, true);
        Controls.AddRange([_head, _collections, _post, _place, _letters, _wanted, _notes, _footer, _rest]);
        _place.HeadLink = _onMap;
        _footer.TailLink = _all;
        _onMap.LinkClicked += (_, _) => MapAsked?.Invoke();
        _all.LinkClicked += (_, _) => { _expanded = !_expanded; _all.Text = _expanded ? "Skrýt další pole" : "Všechna pole záznamu"; Resized?.Invoke(); if (_expanded) _rest.Focus(); };
        _post.AboveHeight = PostHeight;
        _post.PaintAbove = PaintPost;
        _place.Beside = new(150, 98);
        _place.PaintBeside = PaintMap;
        var menu = new ContextMenuStrip();
        menu.Items.Add("Kopírovat údaje", null, (_, _) => Copy());
        ContextMenuStrip = menu;
    }

    private int Px(int n) => LogicalToDeviceUnits(n);
    internal ReportText Report => _report;
    /// <summary>„Section|Label“ of every value that a section above shows.</summary>
    internal IReadOnlySet<string> ShownKeys => _shown;
    internal FactSheet Rest => _rest;
    internal bool Expanded => _expanded;
    internal LinkLabel AllFields => _all;
    internal LinkLabel OnMap => _onMap;
    internal HeadBlock Head => _head;
    internal IReadOnlyList<FactBlock> Blocks => [_collections, _post, _place, _letters, _wanted, _notes, _footer];
    internal IReadOnlyList<CollectionChip> Chips => _chips;
    internal IReadOnlyList<PostTile> Tiles => _tiles;
    internal bool MapFromCache => _map != null;
    internal static string Key(string section, string label) => section + "|" + label;

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal bool Compact { get => _compact; set => _compact = value; }

    internal void Attach(ThumbnailManager? thumbs, Func<IMapTileProvider?> maps, Func<string> catalogName)
    {
        (_thumbs, _maps, _catalogName) = (thumbs, maps, catalogName);
        if (thumbs != null) thumbs.Ready += _ => { if (Visible && !IsDisposed) foreach (var chip in _chips) chip.Invalidate(); };
    }

    /// <summary>A part of the panel changed its height, the text opened or closed.</summary>
    internal void Relayout() => Resized?.Invoke();

    internal void Collapse()
    {
        if (!_expanded) return;
        _expanded = false;
        _all.Text = "Všechna pole záznamu";
    }

    internal void Present(CatalogItem item, CatalogIndex index, string? folder)
    {
        _item = item;
        _folder = folder;
        _report = CatalogText.Item(item, index);
        _shown.Clear();
        Collapse();
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        string section = "";
        foreach (var line in _report.Lines)
            if (line.Kind == ReportText.Kind.Section) section = line.Text;
            else if (line.Kind == ReportText.Kind.Pair) values.TryAdd(Key(section, line.Text), line.Value);
        string? Value(string where, string label) => values.TryGetValue(Key(where, label), out var value) ? value : null;
        string? Use(string where, string label) { var value = Value(where, label); if (value != null) _shown.Add(Key(where, label)); return value; }

        // The header: type, ID, title, place, time, tags; a warning about the record too.
        string type = Use("", "Typ dokumentu") ?? CatalogText.Type(item);
        string id = Use("", "ID") ?? CatalogText.OneLine(item.Id);
        if (Value(Basic, "Název") == CatalogText.Title(item)) Use(Basic, "Název");
        string? city = Use(Basic, "Město"), german = Use(Basic, "Město německy"), country = Use(Basic, "Země");
        string? code = Value(Place, "Země") is { Length: 2 } iso && iso.All(char.IsAsciiLetterUpper) ? Use(Place, "Země") : null;
        string? time = Use(Basic, "Rok / období") ?? Use(Basic, "Kategorie");
        if (Value(Basic, "Štítky") != null) Use(Basic, "Štítky");
        if (item.IsWishlist && Value(Basic, "Hledám") != null) Use(Basic, "Hledám");
        var warnings = new List<string>();
        section = "";
        foreach (var line in _report.Lines)
        {
            if (line.Kind == ReportText.Kind.Section) { section = line.Text; continue; }
            if (section.Length == 0 && line.Kind == ReportText.Kind.Warning) { warnings.Add(line.Text); _shown.Add(Key("", "!" + line.Text)); }
        }
        string where = string.Join(" · ", new[] { german, country is { } c ? code is { } cc ? $"{c} ({cc})" : c : code }.Where(v => !string.IsNullOrWhiteSpace(v)));
        _head.Show(type, id, CatalogText.Title(item), item.IsWishlist, city ?? "", where, time ?? "", [.. item.Tags], index.StyleOf, warnings);

        // Kolekce: the collections of the record, each a way to its gallery.
        foreach (var chip in _chips) { _collections.Controls.Remove(chip); chip.Dispose(); }
        _chips.Clear();
        if (index.Search.Find(item.Id) is { } entry)
            foreach (var collection in index.Collections.Where(c => entry.Collections.Contains(c.Id)).Take(CatalogText.OtherFields))
            {
                Use("Kolekce", CatalogText.OneLine(collection.Code, 30) is { Length: > 0 } label ? label : "Kolekce");
                string title = CatalogText.CollectionTitle(collection);
                var chip = new CollectionChip(this, collection.Cover) { Name = "SheetCollection." + collection.Id, Caption = title,
                    Count = collection.Members.Count.ToString("N0", CultureInfo.CurrentCulture) + (collection.Cover == item.Id ? " · titulní" : ""),
                    AccessibleName = $"Kolekce {title}, {CatalogText.Records(collection.Members.Count)}" + (collection.Cover == item.Id ? ", titulní záznam" : "") };
                string target = collection.Id;
                chip.Click += (_, _) => CollectionAsked?.Invoke(target);
                _chips.Add(chip);
                _collections.Controls.Add(chip);
            }
        _collections.Flow = [.. _chips];
        _collections.Visible = _chips.Count > 0;

        // Pošta: four tiles. A missing value is „neuvedeno“, never „Ne“ or a zero.
        _tiles.Clear();
        string? posted = Value(Post, "Odesláno"), date = Use(Post, "Datum odeslání");
        if (date != null) { if (posted == "ano") Use(Post, "Odesláno"); }
        else if (posted != null) Use(Post, "Odesláno");
        PostTile Tile(DetailLook.Glyph glyph, string label, string? value) => new(glyph, label, value == null ? Unknown : Spoken(value), value != null, value == "ano");
        _tiles.Add(date != null ? new(DetailLook.Glyph.Envelope, "Odesláno", Day(date), true, true) : Tile(DetailLook.Glyph.Envelope, "Odesláno", posted));
        _tiles.Add(Tile(DetailLook.Glyph.Stamp, "Známka", Use(Post, "Známka")));
        _tiles.Add(Tile(DetailLook.Glyph.Postmark, "Razítko", Use(Post, "Razítko")));
        _tiles.Add(Tile(DetailLook.Glyph.Lines, "Popsáno", Use(Post, "Popsáno")));
        _post.Visible = _tiles.Any(t => t.Known) || posted != null;
        _post.AccessibleDescription = string.Join(", ", _tiles.Select(t => $"{t.Label}: {t.Value}"));

        // Lokalita: the small map only with coordinates, and only from tiles already on the disk.
        var place = new List<FactBlock.Line>();
        void Row(string label, string? value) { if (value != null) place.Add(new(label, value)); }
        Row("Název", Use(Place, "Název"));
        Row("Německy", Use(Place, "Název německy"));
        Row("Popis", Use(Place, "Popis"));
        if (code == null) Row("Země", Use(Place, "Země"));
        Row("Místo", string.Join(" · ", new[] { Use(Place, "Město"), Use(Place, "Oblast") }.OfType<string>()) is { Length: > 0 } spot ? spot : null);
        if (item.Position is { } at && Value(Place, "Zeměpisná šířka") != null && Value(Place, "Zeměpisná délka") != null)
        {
            Use(Place, "Zeměpisná šířka"); Use(Place, "Zeměpisná délka");
            Row("Souřadnice", Coordinates(at.Latitude, at.Longitude));
        }
        if (item.ViewHeading is { } heading && Value(Place, "Směr pohledu") != null)
        {
            Use(Place, "Směr pohledu");
            string view = $"na {GalleryView.Wind(heading)} ({Number(heading)}°)";
            if (item.ViewFov is { } fov && Value(Place, "Úhel záběru") != null) { Use(Place, "Úhel záběru"); view += $", záběr {Number(fov)}°"; }
            Row("Pohled", view);
        }
        Row("Přesnost", Use(Place, "Přesnost"));
        _place.Lines = place;
        _place.ShowBeside = item.Position != null;
        _onMap.Visible = item.Position != null;
        _place.Visible = place.Count > 0 || item.Position != null;

        // Korespondence: who wrote to whom, and the text, shortened until asked for.
        var letters = new List<FactBlock.Line>();
        if (Use(Document, "Odesílatel") is { } sender) letters.Add(new("Odesílatel", sender));
        if (Use(Document, "Příjemce") is { } recipient) letters.Add(new("Příjemce", recipient));
        if (Use(Document, "Text") is { } message) letters.Add(new("Text", $"„{message}“", Italic: true, MaxLines: 3));
        _letters.Lines = letters;
        _letters.Visible = letters.Count > 0;

        // Hledám: where the wanted piece was seen and what to look for.
        var wanted = new List<FactBlock.Line>();
        if (Use(Basic, "Zdroj (webová adresa)") is { } source)
        {
            var link = ArchivistWorkspace.SourceOf(item);
            wanted.Add(new("Zdroj", source, Link: link == null ? null : () => SourceAsked?.Invoke(link)));
        }
        if (Use(Basic, "Poznámka k hledání") is { } note) wanted.Add(new("Poznámka", note));
        _wanted.Lines = wanted;
        _wanted.Visible = wanted.Count > 0;

        if (Use(Basic, "Poznámky") is { } notes) _notes.Lines = [new("", notes)];
        else _notes.Lines = [];
        _notes.Visible = _notes.Lines.Count > 0;

        // The footer: the times of the record and the way to all its fields.
        var times = new[] { Use(Record, "Vytvořeno") is { } made ? "Vytvořeno " + Day(made) : null, Use(Record, "Změněno") is { } changed ? "Změněno " + Day(changed) : null }.OfType<string>();
        _footer.Lines = [new("", string.Join(" · ", times), Muted: true)];

        _rest.Show(_report, (where, key) => _shown.Contains(Key(where, key)));
        Text = _report.ToString();
        AccessibleDescription = CatalogText.Title(item);
        ApplyTheme();
        StartMap(item);
    }

    private static string Spoken(string value) => value switch { "ano" => "Ano", "ne" => "Ne", _ => value };
    private static string Number(double value) => value.ToString("0.#", CultureInfo.GetCultureInfo("cs-CZ"));

    internal static string Coordinates(double latitude, double longitude)
    {
        var cs = CultureInfo.GetCultureInfo("cs-CZ");
        return $"{Math.Abs(latitude).ToString("0.######", cs)} {(latitude >= 0 ? "N" : "S")}, {Math.Abs(longitude).ToString("0.######", cs)} {(longitude >= 0 ? "E" : "W")}";
    }

    /// <summary>A stored date as a day („12. 7. 1905“); anything else exactly as stored.</summary>
    internal static string Day(string stored)
    {
        string text = stored.Trim();
        if (text.Length >= 10 && DateTime.TryParseExact(text[..10], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day))
        {
            if (text.Length > 10 && DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var moment)) day = moment.LocalDateTime.Date;
            return day.ToString("d. M. yyyy", CultureInfo.GetCultureInfo("cs-CZ"));
        }
        return text;
    }

    // ---- Layout -------------------------------------------------------------------------------------------------------

    internal int Arrange(int width)
    {
        int pad = Px(_compact ? 16 : 28), inner = Math.Max(Px(120), width - 2 * pad), y = Px(_compact ? 16 : 24), gap = Px(20);
        int h = _head.Arrange(inner);
        _head.SetBounds(pad, y, inner, h);
        y += h + gap;
        foreach (var block in Blocks)
        {
            if (!block.Visible) continue;
            h = block.Arrange(inner);
            block.SetBounds(pad, y, inner, h);
            y += h + (block == _footer ? Px(12) : gap);
        }
        _rest.Visible = _expanded;
        if (_expanded)
        {
            h = _rest.Cards.Count == 0 ? 0 : _rest.Arrange(inner);
            _rest.Visible = h > 0;
            if (h > 0) { _rest.SetBounds(pad, y, inner, h); y += h + Px(16); }
        }
        return y + Px(12);
    }

    // ---- Post tiles ---------------------------------------------------------------------------------------------------

    private int TileColumns(int width) => width >= Px(4 * 92 + 3 * 10) ? 4 : 2;

    private int PostHeight(int width)
    {
        int rows = (_tiles.Count + TileColumns(width) - 1) / TileColumns(width);
        return rows * Px(82) + (rows - 1) * Px(10);
    }

    internal Rectangle TileBox(int index, Rectangle area)
    {
        int columns = TileColumns(area.Width), gap = Px(10), w = (area.Width - (columns - 1) * gap) / columns;
        return new(area.X + index % columns * (w + gap), area.Y + index / columns * (Px(82) + gap), w, Px(82));
    }

    private void PaintPost(Graphics g, Rectangle area, Font font)
    {
        using var bold = new Font(font, FontStyle.Bold);
        for (int i = 0; i < _tiles.Count; i++)
        {
            var tile = _tiles[i];
            var box = TileBox(i, area);
            DetailLook.Pill(g, box, DetailLook.Surface(_theme), DetailLook.Border(_theme), Px(8));
            int inset = Px(11);
            DetailLook.Draw(g, tile.Glyph, new(box.X + inset, box.Y + Px(11), Px(16), Px(16)), tile.Yes ? DetailLook.Yes(_theme) : DetailLook.Muted(_theme), Px(2) * .8f);
            const TextFormatFlags line = TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis;
            int lh = TextRenderer.MeasureText("Ág", font).Height;
            TextRenderer.DrawText(g, tile.Label, font, new Rectangle(box.X + inset, box.Y + Px(34), box.Width - 2 * inset, lh), DetailLook.Muted(_theme), line);
            TextRenderer.DrawText(g, tile.Value, tile.Known ? bold : font, new Rectangle(box.X + inset, box.Y + Px(36) + lh, box.Width - 2 * inset, lh + Px(2)),
                tile.Known ? DetailLook.Text(_theme) : DetailLook.Muted(_theme), line);
        }
    }

    // ---- The small map -------------------------------------------------------------------------------------------------

    private void StartMap(CatalogItem item)
    {
        long generation = ++_mapGeneration;
        var old = _map;
        _map = null;
        old?.Dispose();
        if (item.Position is not { } at || _maps() is not IMapTileCache cache) return;
        var size = new Size(Px(_place.Beside.Width), Px(_place.Beside.Height));
        _ = Task.Run(() => Compose(cache, at.Latitude, at.Longitude, size)).ContinueWith(task =>
        {
            var bitmap = task.IsCompletedSuccessfully ? task.Result : null;
            if (bitmap == null) return;
            try
            {
                BeginInvoke(() =>
                {
                    if (IsDisposed || generation != _mapGeneration) { bitmap.Dispose(); return; }
                    _map = bitmap;
                    _place.Invalidate();
                });
            }
            catch (InvalidOperationException) { bitmap.Dispose(); }
        }, TaskScheduler.Default);
    }

    /// <summary>The map around a point from the tiles in the cache only, the closest zoom that has all of them. No request.</summary>
    internal static Bitmap? Compose(IMapTileCache cache, double latitude, double longitude, Size size)
    {
        int tile = GeoMath.TileSize;
        for (int zoom = 16; zoom >= 11; zoom--)
        {
            var (wx, wy) = GeoMath.LatLonToWorldPixel(latitude, longitude, zoom);
            double left = wx - size.Width / 2.0, top = wy - size.Height / 2.0;
            int x0 = (int)Math.Floor(left / tile), x1 = (int)Math.Floor((left + size.Width - 1) / tile);
            int y0 = (int)Math.Floor(top / tile), y1 = (int)Math.Floor((top + size.Height - 1) / tile);
            var parts = new List<(int X, int Y, byte[] Data)>();
            for (int ty = y0; ty <= y1 && parts.Count >= 0; ty++)
                for (int tx = x0; tx <= x1; tx++)
                {
                    var data = cache.CachedTile(zoom, tx, ty);
                    if (data == null) { parts.Clear(); ty = y1 + 1; break; }
                    parts.Add((tx, ty, data));
                }
            if (parts.Count != (x1 - x0 + 1) * (y1 - y0 + 1)) continue;
            var bitmap = new Bitmap(size.Width, size.Height);
            try
            {
                using var g = Graphics.FromImage(bitmap);
                foreach (var (x, y, data) in parts)
                {
                    using var stream = new MemoryStream(data);
                    using var image = Image.FromStream(stream);
                    g.DrawImage(image, (int)Math.Round(x * (double)tile - left), (int)Math.Round(y * (double)tile - top), tile, tile);
                }
                return bitmap;
            }
            catch (ArgumentException) { bitmap.Dispose(); }
        }
        return null;
    }

    private void PaintMap(Graphics g, Rectangle box, Font font)
    {
        if (_item?.Position is null) return;
        var state = g.Save();
        using (var clip = GalleryView.Round(box, Px(8))) g.SetClip(clip);
        if (_map != null) g.DrawImage(_map, box);
        else
        {
            // Without cached tiles only a quiet plan: the point and the view are still clear.
            using var ground = new SolidBrush(GalleryView.Mix(DetailLook.Surface(_theme), DetailLook.Text(_theme), 6));
            g.FillRectangle(ground, box);
            using var grid = new Pen(GalleryView.Mix(DetailLook.Surface(_theme), DetailLook.Text(_theme), 14), Px(1));
            for (int x = box.X + Px(24); x < box.Right; x += Px(32)) g.DrawLine(grid, x, box.Y, x, box.Bottom);
            for (int y = box.Y + Px(20); y < box.Bottom; y += Px(28)) g.DrawLine(grid, box.X, y, box.Right, y);
        }
        g.Restore(state);
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        var centre = new Point(box.X + box.Width / 2, box.Y + box.Height / 2);
        Color accent = DetailLook.Contrast ? SystemColors.Highlight : _theme.Accent;
        if (_item.ViewHeading is { } heading)
        {
            float fov = (float)(_item.ViewFov ?? 60), radius = box.Height * .42f;
            using var sector = new SolidBrush(Color.FromArgb(80, accent));
            using var edge = new Pen(accent, Px(1));
            var arc = new RectangleF(centre.X - radius, centre.Y - radius, 2 * radius, 2 * radius);
            g.FillPie(sector, arc.X, arc.Y, arc.Width, arc.Height, (float)heading - 90 - fov / 2, fov);
            g.DrawPie(edge, arc.X, arc.Y, arc.Width, arc.Height, (float)heading - 90 - fov / 2, fov);
        }
        int dot = Px(6);
        using (var white = new SolidBrush(Color.White)) g.FillEllipse(white, centre.X - dot - Px(2), centre.Y - dot - Px(2), 2 * (dot + Px(2)), 2 * (dot + Px(2)));
        using (var fill = new SolidBrush(accent)) g.FillEllipse(fill, centre.X - dot, centre.Y - dot, 2 * dot, 2 * dot);
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.Default;
        using var frame = new Pen(DetailLook.Border(_theme));
        using var outline = GalleryView.Round(new(box.X, box.Y, box.Width - 1, box.Height - 1), Px(8));
        g.DrawPath(frame, outline);
    }

    // ---- Collections chips ---------------------------------------------------------------------------------------------

    internal void PaintCover(Graphics g, string? cover, Rectangle box)
    {
        Bitmap? bitmap = null;
        if (cover != null && _thumbs != null && _item != null)
        {
            var slot = Owner(cover);
            if (slot != null) bitmap = _thumbs.GetOrRequest(_catalogName(), _folder, slot.RelativePath, slot.EmbeddedDataUrl, ThumbnailCache.GalleryEdge).Bitmap;
        }
        if (bitmap != null) { var state = g.Save(); g.SetClip(box); RecordImageStrip.DrawAspectFit(g, bitmap, Rectangle.Inflate(box, box.Width / 3, box.Height / 3)); g.Restore(state); }
        else { using var fill = new SolidBrush(GalleryView.Mix(DetailLook.Surface(_theme), _theme.Accent, 28)); g.FillRectangle(fill, box); }
    }

    private readonly Dictionary<string, RecordImageSlot?> _covers = new(StringComparer.Ordinal);
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Func<string, CatalogItem?>? Lookup { get; set; }

    private RecordImageSlot? Owner(string id)
    {
        if (_covers.TryGetValue(id, out var known)) return known;
        var item = Lookup?.Invoke(id);
        var slot = item == null ? null : RecordImageStrip.ExtractSlots(item).FirstOrDefault();
        if (_covers.Count > 200) _covers.Clear();
        _covers[id] = slot;
        return slot;
    }

    internal void ForgetCovers() => _covers.Clear();

    // ---- Theme, keys, text ---------------------------------------------------------------------------------------------

    internal void Apply(DialogTheme theme) { _theme = theme; ApplyTheme(); }

    private void ApplyTheme()
    {
        var surface = DetailLook.Surface(_theme);
        BackColor = surface;
        ForeColor = DetailLook.Text(_theme);
        _head.Theme = _theme;
        foreach (var block in Blocks) { block.Theme = _theme; block.BackColor = block.Boxed ? DetailLook.Quiet(_theme) : surface; }
        foreach (var chip in _chips) chip.Theme = _theme;
        foreach (var link in new[] { _all, _onMap }.Concat(Blocks.SelectMany(b => b.Links)))
        {
            link.LinkColor = link.VisitedLinkColor = DetailLook.Link(_theme);
            link.ActiveLinkColor = DetailLook.Contrast ? SystemColors.HotTrack : _theme.Accent;
            link.LinkBehavior = LinkBehavior.AlwaysUnderline;
            link.BackColor = link.Parent?.BackColor ?? surface;
            link.ForeColor = DetailLook.Text(_theme);
        }
        _rest.Apply(_theme);
        _rest.BackColor = surface;
        Invalidate(true);
    }

    private void Copy()
    {
        try { Clipboard.SetText(_report.ToString()); } catch (System.Runtime.InteropServices.ExternalException) { }
    }

    protected override bool IsInputKey(Keys keyData) => (keyData & Keys.KeyCode) is Keys.Up or Keys.Down or Keys.PageUp or Keys.PageDown or Keys.Home or Keys.End || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyData == (Keys.Control | Keys.C)) { Copy(); e.Handled = true; return; }
        if (Parent is not ScrollableControl scroller) return;
        int top = -scroller.AutoScrollPosition.Y, page = Math.Max(Px(40), scroller.ClientSize.Height - Px(40));
        int? to = e.KeyCode switch
        {
            Keys.Up => top - Px(40), Keys.Down => top + Px(40), Keys.PageUp => top - page, Keys.PageDown => top + page,
            Keys.Home => 0, Keys.End => int.MaxValue / 2, _ => null
        };
        if (to is not { } next) return;
        scroller.AutoScrollPosition = new(0, Math.Max(0, next));
        e.Handled = true;
    }

    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(e.Graphics, new(0, 0, Width, Math.Min(Height, Px(8))));
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { _mapGeneration++; _map?.Dispose(); _map = null; ContextMenuStrip?.Dispose(); }
        base.Dispose(disposing);
    }
}

/// <summary>The header of the record: type, ID, title, place and time, tags (design § 3.1).</summary>
internal sealed class HeadBlock : Control
{
    private readonly Font _badge = new("Segoe UI", 8f, FontStyle.Bold), _mono = new("Consolas", 9f, FontStyle.Bold), _title = new("Segoe UI", 19.5f, FontStyle.Bold);
    private string _type = "", _id = "", _heading = "", _city = "", _where = "", _time = "";
    private string[] _tags = [];
    private Func<string, TagStyle> _styleOf = _ => TagStyle.None;
    private List<string> _warnings = [];
    private bool _wanted;
    private Rectangle _badges, _titleBox, _placeBox, _tagsBox;
    private int _warningsTop;

    public HeadBlock()
    {
        TabStop = false; // a group without a command of its own: Tab goes to what can be done
        AccessibleRole = AccessibleRole.Grouping;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
    }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal DialogTheme Theme { get; set; } = new(true);
    internal string Heading => _heading;
    internal Rectangle TitleBox => _titleBox;
    internal Rectangle PlaceBox => _placeBox;
    internal Rectangle TagsBox => _tagsBox;
    internal Rectangle BadgesBox => _badges;
    internal Font TitleFont => _title;
    private int Px(int n) => LogicalToDeviceUnits(n);
    private const TextFormatFlags Wrap = TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.TextBoxControl;

    internal void Show(string type, string id, string heading, bool wanted, string city, string where, string time, string[] tags, Func<string, TagStyle> styleOf, List<string> warnings)
    {
        (_type, _id, _heading, _wanted, _city, _where, _time, _tags, _styleOf, _warnings) = (type, id, heading, wanted, city, where, time, tags, styleOf, warnings);
        AccessibleName = heading;
        AccessibleDescription = string.Join(", ", new[] { type, "ID " + id, wanted ? "hledám" : "", city, where, time, tags.Length > 0 ? "štítky " + string.Join(", ", tags) : "" }.Where(p => p.Length > 0));
        Invalidate();
    }

    private int TagHeight => Math.Max(Px(26), TextRenderer.MeasureText("Ágj", Font).Height + Px(6));

    private IEnumerable<(Rectangle Box, string Text, bool Mono)> Badges()
    {
        int x = 0, h = TextRenderer.MeasureText("Ág", _mono).Height + Px(6);
        foreach (var (text, mono) in new[] { (_type.ToUpper(CultureInfo.CurrentCulture), false), (_wanted ? "HLEDÁM" : "", false), (_id, true) })
        {
            if (text.Length == 0) continue;
            int w = Math.Min(Math.Max(Px(20), Width - x), TextRenderer.MeasureText(text, mono ? _mono : _badge).Width + Px(16));
            yield return (new(x, 0, w, h), text, mono);
            x += w + Px(8);
        }
    }

    internal int Arrange(int width)
    {
        int badge = TextRenderer.MeasureText("Ág", _mono).Height + Px(6), y = badge + Px(10);
        _badges = new(0, 0, width, badge);
        int title = TextRenderer.MeasureText(_heading.Length == 0 ? " " : _heading, _title, new(width, int.MaxValue), Wrap).Height;
        _titleBox = new(0, y, width, title);
        y += title + Px(8);
        int line = TextRenderer.MeasureText("Ág", Font).Height;
        bool place = _city.Length + _where.Length + _time.Length > 0;
        int placeHeight = place ? (PlaceWidth() > width ? 2 * line + Px(6) : line) : 0;
        _placeBox = new(0, y, width, placeHeight);
        if (place) y += placeHeight + Px(10);
        int tags = TagPaint.DrawTags(null, new(0, 0, width, TagHeight), _tags, _styleOf, Theme, Font, true);
        _tagsBox = new(0, y, width, tags);
        if (tags > 0) y += tags + Px(8);
        _warningsTop = y;
        foreach (var warning in _warnings) y += TextRenderer.MeasureText(warning, Font, new(width, int.MaxValue), Wrap).Height + Px(4);
        return y;
    }

    private int PlaceWidth()
    {
        using var bold = new Font(Font, FontStyle.Bold);
        int icon = Px(16) + Px(6);
        int place = _city.Length + _where.Length > 0 ? icon + TextRenderer.MeasureText(_city, bold).Width + (_where.Length > 0 ? TextRenderer.MeasureText(" · " + _where, Font).Width : 0) : 0;
        int time = _time.Length > 0 ? icon + TextRenderer.MeasureText(_time, bold).Width : 0;
        return place + (place > 0 && time > 0 ? Px(18) : 0) + time;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        bool contrast = DetailLook.Contrast;
        g.Clear(BackColor);
        foreach (var (box, text, mono) in Badges())
        {
            var fill = contrast ? SystemColors.Window : mono ? Theme.Tokens.Raised : GalleryView.Mix(Theme.Tokens.Panel, Theme.Accent, Theme.Dark ? 24 : 12);
            DetailLook.Pill(g, box, fill, contrast ? SystemColors.WindowText : null, Px(4));
            TextRenderer.DrawText(g, text, mono ? _mono : _badge, box, contrast ? SystemColors.WindowText : mono ? Theme.Tokens.Text : DetailLook.Link(Theme),
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
        }
        TextRenderer.DrawText(g, _heading, _title, _titleBox, DetailLook.Text(Theme), Wrap);
        if (_placeBox.Height > 0) PaintPlace(g);
        if (_tagsBox.Height > 0) TagPaint.DrawTags(g, new(_tagsBox.X, _tagsBox.Y, _tagsBox.Width, TagHeight), _tags, _styleOf, Theme, Font, true);
        int y = _warningsTop;
        foreach (var warning in _warnings)
        {
            int h = TextRenderer.MeasureText(warning, Font, new(Width, int.MaxValue), Wrap).Height;
            TextRenderer.DrawText(g, warning, Font, new Rectangle(0, y, Width, h), contrast ? SystemColors.WindowText : Theme.Tokens.Error, Wrap);
            y += h + Px(4);
        }
    }

    private void PaintPlace(Graphics g)
    {
        using var bold = new Font(Font, FontStyle.Bold);
        const TextFormatFlags one = TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding;
        int line = TextRenderer.MeasureText("Ág", Font).Height, x = 0, y = _placeBox.Y, icon = Px(16);
        Color muted = DetailLook.Muted(Theme), text = DetailLook.Text(Theme);
        void Part(DetailLook.Glyph glyph, string strong, string rest)
        {
            DetailLook.Draw(g, glyph, new(x, y + (line - icon) / 2, icon, icon), muted, Px(2) * .75f);
            x += icon + Px(6);
            int w = Math.Min(Width - x, TextRenderer.MeasureText(strong, bold, Size.Empty, TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding).Width);
            TextRenderer.DrawText(g, strong, bold, new Rectangle(x, y, Math.Max(0, w), line), text, one);
            x += w;
            if (rest.Length > 0)
            {
                int r = Math.Min(Width - x, TextRenderer.MeasureText(rest, Font, Size.Empty, TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding).Width);
                TextRenderer.DrawText(g, rest, Font, new Rectangle(x, y, Math.Max(0, r), line), muted, one);
                x += r;
            }
        }
        bool place = _city.Length + _where.Length > 0;
        if (place) Part(DetailLook.Glyph.Pin, _city, _where.Length == 0 ? "" : (_city.Length > 0 ? " · " : "") + _where);
        if (_time.Length > 0)
        {
            if (place && _placeBox.Height > line) { x = 0; y += line + Px(6); } else if (place) x += Px(18);
            Part(DetailLook.Glyph.Clock, _time, "");
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { _badge.Dispose(); _mono.Dispose(); _title.Dispose(); }
        base.Dispose(disposing);
    }
}

/// <summary>One section of the panel: a heading in capitals, a drawing above or beside, lines of label and value, links.</summary>
internal sealed class FactBlock : Control
{
    internal sealed record Line(string Label, string Value, bool Italic = false, int MaxLines = 0, Action? Link = null, bool Muted = false);
    private readonly Font _caps = new("Segoe UI", 9f, FontStyle.Bold);
    private readonly List<LinkLabel> _links = [];
    private readonly List<(Rectangle Label, Rectangle Value, Line Line)> _places = [];
    private readonly LinkLabel _more = new() { Name = "SheetMore", Text = "Celý text", AutoSize = true, UseMnemonic = false, Visible = false };
    private List<Line> _lines = [];
    private bool _open;
    private Rectangle _headingBox, _above, _beside;

    public FactBlock(string heading)
    {
        TabStop = false; // a group without a command of its own: Tab goes to what can be done
        HeadingText = heading;
        AccessibleName = heading.Length > 0 ? heading : "Záznam";
        AccessibleRole = AccessibleRole.Grouping;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Controls.Add(_more);
        _more.LinkClicked += (_, _) => { _open = !_open; _more.Text = _open ? "Zkrátit" : "Celý text"; (Parent as RecordSheet)?.Relayout(); };
    }

    internal string HeadingText { get; }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal DialogTheme Theme { get; set; } = new(true);
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal bool Boxed { get; init; }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal bool Rule { get; init; }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Func<int, int>? AboveHeight { get; set; }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Action<Graphics, Rectangle, Font>? PaintAbove { get; set; }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Size Beside { get; set; }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal bool ShowBeside { get; set; }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Action<Graphics, Rectangle, Font>? PaintBeside { get; set; }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal IReadOnlyList<Control> Flow { get; set; } = [];
    internal Rectangle AboveBox => _above;
    internal Rectangle BesideBox => _beside;
    internal Rectangle HeadingBox => _headingBox;
    internal IReadOnlyList<(Rectangle Label, Rectangle Value, Line Line)> Places => _places;
    internal IEnumerable<LinkLabel> Links => _links.Concat([_more]).Concat(new[] { HeadLink, TailLink }.OfType<LinkLabel>());
    internal bool Open => _open;
    internal LinkLabel More => _more;

    private LinkLabel? _headLink, _tailLink;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal LinkLabel? HeadLink { get => _headLink; set { _headLink = value; if (value != null) Controls.Add(value); } }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal LinkLabel? TailLink { get => _tailLink; set { _tailLink = value; if (value != null) Controls.Add(value); } }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal List<Line> Lines
    {
        get => _lines;
        set
        {
            _lines = value;
            _open = false;
            _more.Text = "Celý text";
            foreach (var link in _links) { Controls.Remove(link); link.Dispose(); }
            _links.Clear();
            foreach (var line in value.Where(l => l.Link != null))
            {
                var link = new LinkLabel { Name = "SheetLink", Text = line.Value, AutoSize = false, UseMnemonic = false, AccessibleName = line.Label + ": " + line.Value };
                var run = line.Link!;
                link.LinkClicked += (_, _) => run();
                _links.Add(link);
                Controls.Add(link);
            }
            AccessibleDescription = string.Join(", ", value.Select(l => l.Label.Length > 0 ? $"{l.Label}: {l.Value}" : l.Value));
        }
    }

    private int Px(int n) => LogicalToDeviceUnits(n);
    private const TextFormatFlags Wrap = TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.TextBoxControl;
    private Font LineFont(Line line) => line.Italic ? _italic ??= new Font(Font, FontStyle.Italic) : Font;
    private Font? _italic;

    private int Measure(string text, Font font, int width) =>
        Math.Max(TextRenderer.MeasureText("Ág", font).Height, TextRenderer.MeasureText(text.Length == 0 ? " " : text, font, new(Math.Max(1, width), int.MaxValue), Wrap).Height);

    internal int Arrange(int width)
    {
        int pad = Boxed ? Px(16) : 0, inner = width - 2 * pad, y = pad;
        if (Rule) y += Px(14);
        _headingBox = Rectangle.Empty;
        if (HeadingText.Length > 0)
        {
            int h = TextRenderer.MeasureText("ÁG", _caps).Height;
            // The link next to the heading is higher than the capitals: the row takes its height, nothing reaches above the block.
            if (HeadLink is { Visible: true } link) { link.AutoSize = true; h = Math.Max(h, link.PreferredSize.Height); }
            _headingBox = new(pad, y, inner, h);
            if (HeadLink is { Visible: true } head)
            {
                head.Location = new(pad + inner - head.PreferredSize.Width, y + (h - head.PreferredSize.Height) / 2);
                _headingBox.Width = Math.Max(0, head.Left - pad - Px(8));
            }
            y += h + Px(10);
        }
        // Chips flow in rows below the heading.
        if (Flow.Count > 0)
        {
            int x = pad, rowHeight = 0;
            foreach (var control in Flow)
            {
                var size = control is CollectionChip chip ? chip.Measure(inner) : control.PreferredSize;
                if (x > pad && x + size.Width > pad + inner) { x = pad; y += rowHeight + Px(8); rowHeight = 0; }
                control.SetBounds(x, y, size.Width, size.Height);
                x += size.Width + Px(8);
                rowHeight = Math.Max(rowHeight, size.Height);
            }
            y += rowHeight;
        }
        _above = Rectangle.Empty;
        if (AboveHeight != null && PaintAbove != null)
        {
            int h = AboveHeight(inner);
            _above = new(pad, y, inner, h);
            y += h + (_lines.Count > 0 ? Px(10) : 0);
        }
        _beside = Rectangle.Empty;
        int x0 = pad, top = y, room = inner;
        bool beside = ShowBeside && PaintBeside != null && inner >= Px(Beside.Width + 260);
        if (ShowBeside && PaintBeside != null)
        {
            var size = new Size(Px(Beside.Width), Px(Beside.Height));
            _beside = new(pad, y, size.Width, size.Height);
            if (beside) { x0 = pad + size.Width + Px(14); room = inner - size.Width - Px(14); }
            else y += size.Height + Px(10);
        }
        _places.Clear();
        _more.Visible = false;
        int widest = _lines.Where(l => l.Label.Length > 0).Select(l => TextRenderer.MeasureText(l.Label, Font).Width).DefaultIfEmpty(0).Max();
        int label = widest > 0 ? Math.Min(Math.Max(widest, Px(72)), Math.Min(Px(104), room / 2)) : 0, linesTop = y;
        int linkIndex = 0;
        foreach (var line in _lines)
        {
            int valueX = x0 + (label > 0 ? label + Px(10) : 0), valueWidth = Math.Max(Px(40), x0 + room - valueX);
            var font = LineFont(line);
            int lh = label > 0 ? Measure(line.Label, Font, label) : 0, vh = Measure(line.Value, font, valueWidth), one = TextRenderer.MeasureText("Ág", font).Height;
            if (line.MaxLines > 0 && vh > line.MaxLines * one)
            {
                if (!_open) vh = line.MaxLines * one;
                _more.Visible = true;
            }
            _places.Add((new(x0, y, label, lh), new(valueX, y, valueWidth, vh), line));
            if (line.Link != null && linkIndex < _links.Count) _links[linkIndex++].SetBounds(valueX, y, valueWidth, vh);
            y += Math.Max(lh, vh) + Px(6);
            if (_more.Visible && line.MaxLines > 0)
            {
                _more.AutoSize = true;
                _more.Location = new(valueX, y - Px(2));
                y += _more.PreferredSize.Height + Px(4);
            }
        }
        if (_lines.Count > 0) y -= Px(6);
        if (_more.Visible) y = Math.Max(y, _more.Bottom); // the rounding of the scale must not cut the link
        if (beside) y = Math.Max(y, top + _beside.Height);
        if (TailLink != null)
        {
            TailLink.AutoSize = true;
            var lastText = _places.Count > 0 ? _places[^1].Value : new Rectangle(pad, y, 0, 0);
            int textWidth = _places.Count > 0 ? TextRenderer.MeasureText(_places[^1].Line.Value, Font).Width : 0;
            int lx = pad + textWidth + (textWidth > 0 ? Px(6) : 0);
            if (lx + TailLink.PreferredSize.Width > pad + inner || _places.Count == 0) { lx = pad; y += Px(4); TailLink.Location = new(lx, y); y += TailLink.PreferredSize.Height; }
            else TailLink.Location = new(lx, lastText.Y + (lastText.Height - TailLink.PreferredSize.Height) / 2);
        }
        return Math.Max(y, linesTop) + pad;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        bool contrast = DetailLook.Contrast;
        g.Clear(Parent?.BackColor ?? BackColor);
        if (Boxed) DetailLook.Pill(g, ClientRectangle, BackColor, DetailLook.Border(Theme), Px(10));
        if (Rule) { using var rule = new Pen(DetailLook.Border(Theme)); g.DrawLine(rule, 0, 0, Width, 0); }
        if (!_headingBox.IsEmpty)
            TextRenderer.DrawText(g, HeadingText.ToUpper(CultureInfo.CurrentCulture), _caps, _headingBox, contrast ? SystemColors.WindowText : Theme.Tokens.Muted,
                TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter);
        if (!_above.IsEmpty) PaintAbove?.Invoke(g, _above, Font);
        if (!_beside.IsEmpty) PaintBeside?.Invoke(g, _beside, Font);
        foreach (var (label, value, line) in _places)
        {
            if (label.Width > 0) TextRenderer.DrawText(g, line.Label, Font, label, DetailLook.Muted(Theme), Wrap);
            if (line.Link != null) continue;
            var flags = Wrap | (line.MaxLines > 0 && !_open ? TextFormatFlags.EndEllipsis : 0);
            TextRenderer.DrawText(g, line.Value, LineFont(line), value, line.Muted ? DetailLook.Muted(Theme) : DetailLook.Text(Theme), flags);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { _caps.Dispose(); _italic?.Dispose(); }
        base.Dispose(disposing);
    }
}

/// <summary>A collection of the record: its cover, name and size. A click opens the collection.</summary>
internal sealed class CollectionChip : Control
{
    private readonly RecordSheet _sheet;
    private readonly string? _cover;
    private bool _hot;

    public CollectionChip(RecordSheet sheet, string? cover)
    {
        _sheet = sheet;
        _cover = cover;
        TabStop = true;
        AccessibleRole = AccessibleRole.Link;
        Cursor = Cursors.Hand;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
    }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal string Caption { get; init; } = "";
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal string Count { get; init; } = "";
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal DialogTheme Theme { get; set; } = new(true);
    private int Px(int n) => LogicalToDeviceUnits(n);
    private int Thumb => Px(32);

    internal Size Measure(int room)
    {
        int text = TextRenderer.MeasureText(Caption, Font).Width + TextRenderer.MeasureText(" · " + Count, Font).Width;
        return new(Math.Min(room, Px(8) + Thumb + Px(8) + text + Px(12)), Math.Max(Px(34), TextRenderer.MeasureText("Ág", Font).Height + Px(12)));
    }

    protected override void OnMouseEnter(EventArgs e) { _hot = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hot = false; Invalidate(); base.OnMouseLeave(e); }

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
        bool contrast = DetailLook.Contrast;
        g.Clear(Parent?.BackColor ?? BackColor);
        var edge = contrast ? SystemColors.WindowText : _hot || Focused ? Theme.Accent : Theme.Tokens.Border;
        DetailLook.Pill(g, ClientRectangle, DetailLook.Surface(Theme), edge, Px(6));
        if (Focused && ShowFocusCues) { using var pen = new Pen(contrast ? SystemColors.Highlight : Theme.Accent, Px(2)); g.DrawRectangle(pen, Px(1), Px(1), Width - Px(3), Height - Px(3)); }
        var cover = new Rectangle(Px(6), (Height - Px(22)) / 2, Thumb, Px(22));
        _sheet.PaintCover(g, _cover, cover);
        const TextFormatFlags one = TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis;
        int x = cover.Right + Px(8), count = TextRenderer.MeasureText(" · " + Count, Font).Width;
        int name = Math.Max(Px(20), Math.Min(TextRenderer.MeasureText(Caption, Font).Width, Width - x - count - Px(8)));
        TextRenderer.DrawText(g, Caption, Font, new Rectangle(x, 0, name, Height), DetailLook.Text(Theme), one);
        TextRenderer.DrawText(g, " · " + Count, Font, new Rectangle(x + name, 0, Math.Max(0, Width - x - name - Px(6)), Height), DetailLook.Muted(Theme), one);
    }
}
