using RadimHub.Archivist;
using RadimHub.Controls;

namespace RadimHub.Modules.Archivist.UI;

/// <summary>Read-only page. The two zoom targets own their images, independently of the thumbnail LRU.</summary>
internal sealed class RecordProfile : Panel
{
    private readonly Panel _tags = new();
    private CatalogIndex? _index;
    private DialogTheme _theme = new(true);
    private readonly Panel _sheet = new();
    private readonly Label _heading = new() { AutoEllipsis = true, UseMnemonic = false };
    private readonly Label _facts = new() { UseMnemonic = false, Padding = new(12) };
    private readonly Label _post = new() { UseMnemonic = false, Padding = new(12) };
    private readonly FluentComboBox _pages = new() { Name = "ProfilePages", AccessibleName = "Součásti a strany", DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly PictureBox[] _pictures = [new(), new()];
    private readonly FluentButton[] _zoom = [new(), new()];
    private readonly SemaphoreSlim _slots = new(2);
    private readonly ReportView? _report;
    private readonly Font _headingFont = new("Segoe UI", 13, FontStyle.Bold);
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
        _sheet.Controls.AddRange([_heading, _pages, _facts, _post, _tags]);
        _tags.Visible = report != null;
        _tags.Paint += (_, e) => { if (_item != null && _index != null) DrawTags(e.Graphics, _tags.Width); };
        if (report != null) { report.Dock = DockStyle.None; _sheet.Controls.Add(report); }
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
        _sheet.Controls.Add(_report);
    }

    private RecordImageSlot? Source(int side) => _pages.SelectedIndex > 0
        ? (side == 0 ? _sources.Where(s => s.Role is not ("front" or "back")).ElementAtOrDefault(_pages.SelectedIndex - 1) : null)
        : _sources.FirstOrDefault(s => s.Role == (side == 0 ? "front" : "back"));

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
        _changing = true;
        _pages.Items.Clear();
        _pages.Items.Add("Líc a rub");
        foreach (var slot in _sources.Where(s => s.Role is not ("front" or "back"))) _pages.Items.Add(slot.Label);
        _pages.SelectedIndex = _pages.Items.Count > 1 && !_sources.Any(s => s.Role is "front" or "back") ? 1 : 0;
        _changing = false;
        _heading.Text = _report == null ? "Obrázky a součásti" :
            $"{(item.IsWishlist ? "WANTED    ·    " : "")}{CatalogText.Title(item)}    ·    {item.Id}    ·    {CatalogText.Type(item)}    ·    {item.Text("year")}";
        if (_sources.Count == 0) _heading.Text = "Dokument bez snímku   ·   " + _heading.Text;
        var collections = index.Collections.Where(c => entry.Collections.Contains(c.Id)).Select(c => c.Code + "  " + c.Name);
        static string Join(params string[] values) => string.Join("   ·   ", values.Where(v => !string.IsNullOrWhiteSpace(v)));
        _facts.Text = "Místo a sbírka\n\n" + Join(item.Text("city"), item.Text("germanName"), item.Text("country")) +
            (item.Position is { } gps ? $"\nGPS   {gps.Latitude:F6}, {gps.Longitude:F6}" : "") +
            "\n" + string.Join(", ", collections);
        _post.Text = "Poštovní údaje a poznámky\n\n" + Join(item.Text("sentDate"),
            item.Raw["isPosted"]?.ToJsonString() == "true" ? "Prošlá poštou" : "", item.Raw["hasStamp"]?.ToJsonString() == "true" ? "Se známkou" : "",
            item.Raw["isPostmarked"]?.ToJsonString() == "true" ? "S razítkem" : "") + "\n" + item.Text("notes");
        if (item.IsWishlist) _post.Text = "WANTED   ·   Hledám do sbírky\n\n" + item.Text("wishlistNote") + "\n" + item.Text("wishlistSourceUrl");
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
        _heading.SetBounds(pad, y, width, Px(32));
        y += Px(42);
        int count = _sources.Count == 0 ? 0 : _pages.SelectedIndex > 0 ? 1 : 2;
        int w = count == 1 ? width : half, h = Math.Min(Px(count == 1 ? 440 : 340), (int)(w * .6));
        for (int i = 0; i < 2; i++)
        {
            _pictures[i].Visible = _zoom[i].Visible = i < count;
            if (i >= count) continue;
            int x = pad + (wide ? i * (half + gap) : 0);
            _pictures[i].SetBounds(x, y, w, h);
            _zoom[i].SetBounds(x, y + h + Px(4), w, Px(36));
            if (!wide || i == count - 1) y += h + Px(52);
        }
        _pages.Visible = _pages.Items.Count > 1;
        if (_pages.Visible) { _pages.SetBounds(pad, y, Math.Min(width, Px(440)), Px(36)); y += Px(48); }
        _facts.Visible = _post.Visible = _report != null;
        if (_report != null)
        {
            _tags.SetBounds(pad, y, width, DrawTags(null, width));
            y += _tags.Height + gap;
            int height = Px(160);
            _facts.SetBounds(pad, y, half, height);
            if (!wide) y += height + gap;
            _post.SetBounds(pad + (wide ? half + gap : 0), y, half, height);
            y += height + gap;
            _report.SetBounds(pad, y, width, Px(400));
            y += Px(412);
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
