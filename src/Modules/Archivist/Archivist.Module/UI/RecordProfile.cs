using RadimHub.Archivist;
using RadimHub.Controls;

namespace RadimHub.Modules.Archivist.UI;

/// <summary>Read-only page. The two zoom targets own their images, independently of the thumbnail LRU.</summary>
internal sealed class RecordProfile : Panel
{
    private readonly Panel _tags = new() { Name = "ProfileTags", Margin = Padding.Empty };
    private CatalogIndex? _index;
    private DialogTheme _theme = new(true);
    private readonly Panel _sheet = new() { Location = Point.Empty, Margin = Padding.Empty };
    private readonly Label _heading = new() { Name = "ProfileHeading", AutoSize = false, UseMnemonic = false };
    private readonly Label _subhead = new() { Name = "ProfileSubheading", AutoSize = false, UseMnemonic = false };
    private readonly Label _facts = new() { Name = "ProfileFacts", UseMnemonic = false, Padding = new(12) };
    private readonly Label _post = new() { Name = "ProfilePost", UseMnemonic = false, Padding = new(12) };
    private readonly FluentComboBox _pages = new() { Name = "ProfilePages", AccessibleName = "Součásti a strany", DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly PictureBox[] _pictures = [new(), new()];
    private readonly FluentButton[] _zoom = [new(), new()];
    private readonly SemaphoreSlim _slots = new(2);
    private readonly ReportView? _report;
    private readonly Font _headingFont = new("Segoe UI", 14, FontStyle.Bold);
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
    internal event Action<string, string>? Enlarge;

    public RecordProfile(ReportView? report)
    {
        Name = report == null ? "EditorPreview" : "RecordProfile";
        AutoScroll = true;
        Margin = Padding.Empty;
        _report = report;
        _heading.Font = _headingFont;
        _sheet.Controls.AddRange([_heading, _subhead, _pages, _facts, _post, _tags]);
        _tags.Visible = report != null;
        _tags.Paint += (_, e) => { if (_item != null && _index != null) DrawTags(e.Graphics, _tags.Width); };
        if (report != null) { report.Dock = DockStyle.None; report.Box.ScrollBars = RichTextBoxScrollBars.None; _sheet.Controls.Add(report); }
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

    internal void AttachReport()
    {
        if (_report == null) return;
        _report.Dock = DockStyle.None;
        _report.Box.ScrollBars = RichTextBoxScrollBars.None;
        _sheet.Controls.Add(_report);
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
        string customTitle = CatalogText.OneLine(item.Text("title"));
        if (_report == null)
        {
            _heading.Text = "Obrázky a součásti";
            _subhead.Text = "";
        }
        else
        {
            string wantedPrefix = item.IsWishlist ? "WANTED   ·   " : "";
            string idText = CatalogText.OneLine(item.Id, 60);
            _heading.Text = wantedPrefix + idText + (customTitle.Length > 0 && !customTitle.Equals(item.Id, StringComparison.OrdinalIgnoreCase) ? "  —  " + customTitle : "");
            _subhead.Text = Join(
                _sources.Count == 0 ? "Dokument bez snímku" : "",
                CatalogText.Type(item),
                CatalogText.PlaceAndTime(item),
                item.Text("country"));
        }

        var collections = index.Collections.Where(c => entry.Collections.Contains(c.Id)).Select(c => c.Code + " " + c.Name).ToArray();
        var factLines = new List<string> { "Lokalita a zařazení" };
        string loc = Join(item.Text("city"), item.Text("germanName"), item.Text("country"));
        if (loc.Length > 0) factLines.Add(loc);
        string placeLabel = item.Text(RecordSchema.Place + "label");
        if (placeLabel.Length > 0) factLines.Add("Místo: " + placeLabel);
        if (item.Position is { } gps) factLines.Add($"GPS: {gps.Latitude:F6}, {gps.Longitude:F6}");
        if (collections.Length > 0) factLines.Add("Kolekce: " + string.Join(", ", collections));
        _facts.Text = string.Join("\n", factLines);

        var postLines = new List<string>();
        if (item.IsWishlist)
        {
            postLines.Add("WANTED · Hledám do sbírky");
            if (item.Text("wishlistNote") is { Length: > 0 } wn) postLines.Add(wn);
            if (item.Text("wishlistSourceUrl") is { Length: > 0 } ws) postLines.Add("Zdroj: " + ws);
        }
        else
        {
            postLines.Add("Poštovní údaje a poznámky");
            string postMeta = Join(
                item.Text("sentDate"),
                item.Raw["isPosted"]?.ToJsonString() == "true" ? "Prošlá poštou" : "",
                item.Raw["hasStamp"]?.ToJsonString() == "true" ? "Se známkou" : "",
                item.Raw["isPostmarked"]?.ToJsonString() == "true" ? "S razítkem" : "");
            if (postMeta.Length > 0) postLines.Add(postMeta);
            if (item.Text("notes") is { Length: > 0 } notes) postLines.Add(notes);
        }
        _post.Text = string.Join("\n", postLines);
        AutoScrollPosition = Point.Empty;
        LayoutPage(true);
    }

    private int DrawTags(Graphics? g, int width) => TagPaint.DrawTags(g, new(0, 0, width, Px(26)),
        _item!.Tags.ToArray(), _index!.StyleOf, _theme, Font, true);

    private void LayoutPage(bool refresh)
    {
        if (_changing || _item == null || !Visible || Width < 60 || IsDisposed) return;
        _changing = true;
        int pad = Px(12), gap = Px(10), width = Math.Max(1, Width - SystemInformation.VerticalScrollBarWidth - pad * 2);
        bool wide = width >= Px(760);
        int half = wide ? (width - gap) / 2 : width;
        int y = pad;

        int headH = Math.Max(Px(28), TextRenderer.MeasureText(_heading.Text, _headingFont, new(width, int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height + Px(4)); // RV-05: a long title wraps, nothing is cut off
        _heading.SetBounds(pad, y, width, headH);
        y += headH + Px(2);

        _subhead.Visible = _subhead.Text.Length > 0;
        if (_subhead.Visible)
        {
            int subH = TextRenderer.MeasureText(_subhead.Text, Font, new(width, int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height + Px(2);
            _subhead.SetBounds(pad, y, width, subH);
            y += subH + Px(6);
        }
        else y += Px(4);

        if (_report != null)
        {
            int tagH = DrawTags(null, width);
            _tags.Visible = tagH > 0;
            if (tagH > 0)
            {
                _tags.SetBounds(pad, y, width, tagH);
                y += tagH + gap;
            }
        }

        // RV-05: Missing back side never reserves half the area; single image gets centered dominant canvas with aspect ratio preserved.
        int count = _sources.Count == 0 ? 0 : _pages.SelectedIndex > 0 ? 1 : PrimarySides().Count;
        int w = count == 1 ? Math.Min(width, Px(760)) : half;
        int h = Math.Min(Px(count == 1 ? 460 : 340), (int)(w * .62));
        for (int i = 0; i < 2; i++)
        {
            _pictures[i].Visible = _zoom[i].Visible = i < count;
            if (i >= count) continue;
            int x = count == 1 ? pad + (width - w) / 2 : pad + (wide ? i * (half + gap) : 0);
            _pictures[i].SetBounds(x, y, w, h);
            _zoom[i].SetBounds(x, y + h + Px(4), w, Px(36));
            if (count == 1 || !wide || i == count - 1) y += h + Px(52);
        }

        _pages.Visible = _pages.Items.Count > 1;
        if (_pages.Visible) { _pages.SetBounds(pad, y, Math.Min(width, Px(440)), Px(36)); y += Px(48); }

        _facts.Visible = _post.Visible = _report != null;
        if (_report != null)
        {
            int MeasureCard(Label label, int cardW)
            {
                int innerW = Math.Max(Px(60), cardW - label.Padding.Horizontal);
                int textH = TextRenderer.MeasureText(label.Text, Font, new(innerW, int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.TextBoxControl).Height;
                return Math.Max(Px(88), textH + label.Padding.Vertical + Px(8));
            }
            int factsH = MeasureCard(_facts, half);
            int postH = MeasureCard(_post, half);
            int rowH = wide ? Math.Max(factsH, postH) : factsH;
            _facts.SetBounds(pad, y, half, rowH);
            if (!wide) y += factsH + gap;
            _post.SetBounds(pad + (wide ? half + gap : 0), y, half, wide ? rowH : postH);
            y += (wide ? rowH : postH) + gap;

            // RV-05: Single main vertical scrollbar; compute full report height so bottom metadata is never clipped at any DPI.
            int reportInnerW = Math.Max(Px(120), width - Px(32));
            string reportText = _report.Box.Text;
            int reportH = reportText.Length == 0
                ? Px(60)
                : TextRenderer.MeasureText(reportText, _report.Box.Font, new(reportInnerW, int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.TextBoxControl).Height + Px(64);
            _report.SetBounds(pad, y, width, Math.Max(Px(140), reportH));
            y += _report.Height + Px(16);
        }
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
                _zoom[side].Enabled = ready && _report != null;
                _zoom[side].Text = source.Label + "   ·   " + (ready ? _report == null ? "Náhled" : "Zvětšit" : RecordImageStrip.StatusText(status));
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
        _tags.Invalidate();
        BackColor = theme.Tokens.Canvas;
        ForeColor = theme.Tokens.Text;
        _subhead.ForeColor = theme.Tokens.Muted;
        _facts.BackColor = _post.BackColor = theme.Tokens.Panel;
        _pages.BackColor = theme.Tokens.Raised;
        _pages.ForeColor = ForeColor;
        _pages.Accent = theme.Accent;
        foreach (var picture in _pictures) picture.BackColor = theme.Tokens.Raised;
        foreach (var button in _zoom) theme.Apply(button, BackColor);
        PanelScroll.ApplyTheme(this, theme.Dark);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { Release(); _headingFont.Dispose(); }
        base.Dispose(disposing);
    }
}
