using RadimHub.Archivist;
using RadimHub.Controls;

namespace RadimHub.Modules.Archivist.UI;

/// <summary>
/// Read-only page of one record (HER-12-REVIEW-FIX, FIX-03): a header with the title, the ID, the type, the place and the
/// tags, the images, and all other data in sections below. One vertical scroll bar for everything. The two zoom targets own
/// their images, independently of the thumbnail LRU.
/// </summary>
internal sealed class RecordProfile : Panel
{
    /// <summary>The data that the header shows; the sections below do not repeat them.</summary>
    internal static readonly string[] ShownAbove = ["Typ dokumentu", "ID", "Štítky"];
    private readonly Panel _hero = new() { Name = "ProfileHero", Margin = Padding.Empty };
    private readonly Panel _tags = new() { Name = "ProfileTags", Margin = Padding.Empty };
    private CatalogIndex? _index;
    private DialogTheme _theme = new(true);
    private readonly Panel _sheet = new() { Location = Point.Empty, Margin = Padding.Empty };
    private readonly Label _badge = new() { Name = "ProfileWanted", AutoSize = false, UseMnemonic = false, Text = "WANTED", TextAlign = ContentAlignment.MiddleCenter };
    private readonly Label _eyebrow = new() { Name = "ProfileEyebrow", AutoSize = false, UseMnemonic = false };
    private readonly Label _heading = new() { Name = "ProfileHeading", AutoSize = false, UseMnemonic = false };
    private readonly Label _subhead = new() { Name = "ProfileSubheading", AutoSize = false, UseMnemonic = false };
    private readonly FactSheet _facts = new();
    private readonly FluentComboBox _pages = new() { Name = "ProfilePages", AccessibleName = "Součásti a strany", DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly PictureBox[] _pictures = [new(), new()];
    private readonly FluentButton[] _zoom = [new(), new()];
    private readonly SemaphoreSlim _slots = new(2);
    private readonly Font _headingFont = new("Segoe UI", 16, FontStyle.Bold);
    private readonly Font _eyebrowFont = new("Segoe UI", 9.5f, FontStyle.Bold);
    private CancellationTokenSource? _pending;
    private ArchivistImageService? _service;
    private IReadOnlyList<RecordImageSlot> _sources = [];
    private CatalogItem? _item;
    private string? _folder;
    private object? _catalog;
    private long _generation;
    private bool _changing;
    private int _edge;
    private int Px(int n) => LogicalToDeviceUnits(n);
    internal int PictureCount => _pictures.Count(p => p.Image != null);
    /// <summary>The sections of the data; the screen reader and Ctrl+C get the whole text of the record.</summary>
    internal FactSheet Sheet => _facts;
    internal ReportText Report => _facts.Report;
    internal CatalogItem? Item => _item;
    /// <summary>How high all tags of the record are at the width of the header.</summary>
    internal int TagsNeeded => _item == null || _index == null ? 0 : DrawTags(null, _tags.Width);
    internal event Action<string, string>? Enlarge;

    public RecordProfile()
    {
        Name = "RecordProfile";
        AutoScroll = true;
        Margin = Padding.Empty;
        _heading.Font = _headingFont;
        _eyebrow.Font = _badge.Font = _eyebrowFont;
        _hero.Controls.AddRange([_badge, _eyebrow, _heading, _subhead, _tags]);
        _hero.Paint += (_, e) =>
        {
            using var bar = new SolidBrush(SystemInformation.HighContrast ? SystemColors.WindowText : _theme.Accent);
            e.Graphics.FillRectangle(bar, 0, 0, Px(4), _hero.Height);
        };
        _sheet.Controls.AddRange([_hero, _pages, _facts]);
        _tags.Paint += (_, e) => { if (_item != null && _index != null) DrawTags(e.Graphics, _tags.Width); };
        for (int i = 0; i < 2; i++)
        {
            int side = i;
            _pictures[i].Name = "ProfileSide" + i;
            _pictures[i].SizeMode = PictureBoxSizeMode.Zoom;
            _pictures[i].Click += (_, _) => _zoom[side].PerformClick();
            _zoom[i].Name = "ProfileZoom" + i;
            _zoom[i].AccessibleName = i == 0 ? "Zvětšit líc" : "Zvětšit rub";
            _zoom[i].Click += (_, _) =>
            {
                if (_item != null && Source(side) is { } source) Enlarge?.Invoke(_item.Id, source.Role);
            };
            _sheet.Controls.AddRange([_pictures[i], _zoom[i]]);
        }
        Controls.Add(_sheet);
        _pages.SelectedIndexChanged += (_, _) => { if (!_changing) LayoutPage(true); };
        SizeChanged += (_, _) => LayoutPage(false);
        VisibleChanged += (_, _) => { if (!Visible) Release(); else LayoutPage(true); };
    }

    private IReadOnlyList<RecordImageSlot> PrimarySides()
    {
        var front = _sources.FirstOrDefault(s => s.Role == "front");
        var back = _sources.FirstOrDefault(s => s.Role == "back");
        if (front != null && back != null) return [front, back];
        if (front != null) return [front];
        if (back != null) return [back];
        return [];
    }

    private RecordImageSlot? Source(int side)
    {
        if (_pages.SelectedIndex > 0)
            return side == 0 ? _sources.Where(s => s.Role is not ("front" or "back")).ElementAtOrDefault(_pages.SelectedIndex - 1) : null;
        var primary = PrimarySides();
        return side >= 0 && side < primary.Count ? primary[side] : null;
    }

    internal void Present(object? catalog, CatalogEntry? entry, CatalogIndex? index, string? folder, ArchivistImageService? service)
    {
        if (ReferenceEquals(catalog, _catalog) && ReferenceEquals(entry?.Item, _item) && folder == _folder) return;
        Release();
        (_catalog, _item, _folder, _service) = (catalog, entry?.Item, folder, service);
        _index = entry == null ? null : index;
        _sheet.Visible = _item != null;
        _tags.Invalidate();
        if (_item == null || index == null || entry == null) { _sources = []; return; }
        var item = _item;
        _sources = RecordImageStrip.ExtractSlots(item);
        var primary = PrimarySides();
        _changing = true;
        _pages.Items.Clear();
        _pages.Items.Add(primary.Count == 2 ? "Líc a rub" : primary.Count == 1 ? primary[0].Label : "Hlavní snímek");
        foreach (var slot in _sources.Where(s => s.Role is not ("front" or "back"))) _pages.Items.Add(slot.Label);
        _pages.SelectedIndex = _pages.Items.Count > 1 && primary.Count == 0 ? 1 : 0;
        _changing = false;

        static string Join(params string[] values) => string.Join("   ·   ", values.Where(v => !string.IsNullOrWhiteSpace(v)));
        _badge.Visible = item.IsWishlist;
        _eyebrow.Text = Join(CatalogText.OneLine(item.Id, 60), CatalogText.Type(item));
        _heading.Text = CatalogText.Title(item);
        // Place, time and the rest are in the sections below: the header repeats nothing of them.
        _subhead.Text = _sources.Count == 0 ? "Dokument bez snímku" : "";
        _facts.Show(CatalogText.Item(item, index), ShownAbove);
        AutoScrollPosition = Point.Empty;
        LayoutPage(true);
    }

    private int DrawTags(Graphics? g, int width) => TagPaint.DrawTags(g, new(0, 0, width, Math.Max(Px(26), TextRenderer.MeasureText("Ágj", Font).Height + Px(6))),
        _item!.Tags.ToArray(), _index!.StyleOf, _theme, Font, true);

    private static int Wrapped(string text, Font font, int width) =>
        TextRenderer.MeasureText(text.Length == 0 ? " " : text, font, new(Math.Max(1, width), int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.TextBoxControl).Height;

    private void LayoutPage(bool refresh)
    {
        if (_changing || _item == null || !Visible || Width < 60 || IsDisposed) return;
        _changing = true;
        int pad = Px(16), gap = Px(12), width = Math.Max(1, ClientSize.Width - (VerticalScroll.Visible ? 0 : SystemInformation.VerticalScrollBarWidth) - pad * 2);
        bool wide = width >= Px(760);
        int half = wide ? (width - gap) / 2 : width;
        int y = Px(12);

        // The header: a band with the accent edge, everything wraps, nothing is cut off.
        int heroPad = Px(18), inner = Math.Max(Px(60), width - heroPad - Px(14)), hy = Px(14);
        int eyebrowH = TextRenderer.MeasureText("Ágj", _eyebrowFont).Height;
        int ex = heroPad;
        if (_badge.Visible)
        {
            int badgeW = TextRenderer.MeasureText(_badge.Text, _eyebrowFont).Width + Px(16);
            _badge.SetBounds(ex, hy - Px(2), badgeW, eyebrowH + Px(4));
            ex += badgeW + Px(10);
        }
        _eyebrow.SetBounds(ex, hy, Math.Max(Px(40), heroPad + inner - ex), eyebrowH);
        hy += eyebrowH + Px(6);
        int headH = Wrapped(_heading.Text, _headingFont, inner) + Px(2);
        _heading.SetBounds(heroPad, hy, inner, headH);
        hy += headH + Px(2);
        _subhead.Visible = _subhead.Text.Length > 0;
        if (_subhead.Visible)
        {
            int subH = Wrapped(_subhead.Text, Font, inner) + Px(2);
            _subhead.SetBounds(heroPad, hy, inner, subH);
            hy += subH + Px(4);
        }
        int tagH = DrawTags(null, inner);
        _tags.Visible = tagH > 0;
        if (tagH > 0) { _tags.SetBounds(heroPad, hy + Px(6), inner, tagH); hy = _tags.Bottom; }
        _hero.SetBounds(pad, y, width, hy + Px(16));
        y = _hero.Bottom + gap;

        // RV-05: a missing back never reserves half the area; a single image gets a centered dominant canvas.
        int count = _sources.Count == 0 ? 0 : _pages.SelectedIndex > 0 ? 1 : PrimarySides().Count;
        int w = count == 1 ? Math.Min(width, Px(900)) : half;
        int tallest = Math.Max(Px(200), ClientSize.Height * 3 / 5);
        int h = Math.Min(Math.Min(Px(count == 1 ? 560 : 480), tallest), (int)(w * (count == 1 ? .62 : .66)));
        for (int i = 0; i < 2; i++)
        {
            _pictures[i].Visible = _zoom[i].Visible = i < count;
            if (i >= count) continue;
            int x = count == 1 ? pad + (width - w) / 2 : pad + (wide ? i * (half + gap) : 0);
            _pictures[i].SetBounds(x, y, w, h);
            _zoom[i].SetBounds(x, y + h + Px(6), w, Px(34));
            if (count == 1 || !wide || i == count - 1) y += h + Px(6) + Px(34) + gap;
        }

        _pages.Visible = _pages.Items.Count > 1;
        if (_pages.Visible) { _pages.SetBounds(pad, y, Math.Min(width, Px(440)), Px(36)); y += Px(36) + gap; }

        // All other data in sections, exactly as high as they are: the profile has the only scroll bar.
        int factsH = _facts.Arrange(width);
        _facts.SetBounds(pad, y, width, factsH);
        y += factsH + Px(20);
        _sheet.Size = new(width + pad * 2, y);
        _changing = false;
        int edge = Math.Clamp(w, 1, 1536);
        if (!refresh && _edge == edge) return;
        Release();
        _edge = edge;
        _pending = new();
        for (int i = 0; i < count; i++)
        {
            var slot = Source(i);
            _zoom[i].Enabled = false;
            _zoom[i].Text = (slot?.Label ?? (i == 0 ? "Líc" : "Rub")) + (slot == null ? "   ·   Bez snímku" : "   ·   Načítám…");
            if (slot != null && _service != null) _ = LoadSide(i, slot, _catalog, _folder, edge, _generation, _service, _pending.Token);
        }
    }

    private async Task LoadSide(int side, RecordImageSlot source, object? catalog, string? folder, int edge,
        long generation, ArchivistImageService service, CancellationToken token)
    {
        Bitmap? bitmap = null;
        try
        {
            await _slots.WaitAsync(token).ConfigureAwait(false);
            ImageLoadStatus status;
            try
            {
                var decoded = await Task.Run(() => source.RelativePath.Length > 0
                    ? service.DecodeFileAsync(folder, source.RelativePath, edge, true, token)
                    : service.DecodeEmbeddedAsync(source.EmbeddedDataUrl ?? "", edge, true, token), token).ConfigureAwait(false);
                status = decoded.Status;
                token.ThrowIfCancellationRequested();
                bitmap = ThumbnailManager.TryDecodeBitmap(decoded);
            }
            finally { _slots.Release(); }
            token.ThrowIfCancellationRequested();
            await InvokeAsync(() =>
            {
                if (token.IsCancellationRequested || IsDisposed || !Visible || generation != _generation ||
                    !ReferenceEquals(catalog, _catalog) || source.RecordId != _item?.Id || source != Source(side) ||
                    folder != _folder || edge != _edge) return;
                _pictures[side].Image = bitmap;
                bitmap = null;
                bool ready = _pictures[side].Image != null;
                _zoom[side].Enabled = ready;
                _zoom[side].Text = source.Label + "   ·   " + (ready ? "Zvětšit" : RecordImageStrip.StatusText(status));
            }, token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) { }
        catch (InvalidOperationException) when (token.IsCancellationRequested || IsDisposed || !IsHandleCreated) { }
        finally { bitmap?.Dispose(); }
    }

    private void Release()
    {
        _generation++;
        _pending?.Cancel();
        _pending?.Dispose();
        _pending = null;
        _edge = 0;
        foreach (var picture in _pictures)
        {
            var old = picture.Image;
            picture.Image = null;
            old?.Dispose();
        }
    }

    internal void Apply(DialogTheme theme)
    {
        _theme = theme;
        var tokens = theme.Tokens;
        BackColor = _sheet.BackColor = tokens.Canvas;
        ForeColor = tokens.Text;
        _hero.BackColor = _tags.BackColor = GalleryView.Mix(tokens.Panel, theme.Accent, theme.Dark ? 10 : 6);
        foreach (var label in new[] { _eyebrow, _heading, _subhead }) label.BackColor = _hero.BackColor;
        _heading.ForeColor = tokens.Text;
        _eyebrow.ForeColor = theme.Ink;
        _subhead.ForeColor = tokens.Muted;
        _badge.BackColor = theme.Accent;
        _badge.ForeColor = theme.OnAccent;
        _facts.Apply(theme);
        _pages.BackColor = tokens.Raised;
        _pages.ForeColor = ForeColor;
        _pages.Accent = theme.Accent;
        foreach (var picture in _pictures) picture.BackColor = tokens.Raised;
        foreach (var button in _zoom) theme.Apply(button, BackColor);
        _tags.Invalidate();
        _hero.Invalidate();
        PanelScroll.ApplyTheme(this, theme.Dark);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { Release(); _headingFont.Dispose(); _eyebrowFont.Dispose(); }
        base.Dispose(disposing);
    }
}
