using System.Globalization;
using RadimHub.Archivist;
using RadimHub.Controls;

namespace RadimHub.Modules.Archivist.UI;

/// <summary>
/// Dedicated native Map page in Archivist navigation (AR-06B-03 / P-33 &amp; P-34).
/// Displays all records with valid GPS coordinates, directional view wedge for the selected record,
/// co-located (same-GPS) record switcher, thumbnail preview reusing AR-06A's <see cref="ThumbnailManager"/>,
/// and actions to open the record in Gallery, open the Image Viewer, or edit Location/Heading.
/// </summary>
internal sealed class MapView : UserControl
{
    private readonly MapCanvas _canvas;
    private readonly FlowLayoutPanel _toolbar = new() { Name = "ArchivistMapTools", Dock = DockStyle.Top, AutoSize = true, WrapContents = true, Padding = new(14, 6, 14, 6) };
    private readonly Label _status = new() { Name = "ArchivistMapStatus", AutoSize = true, UseMnemonic = false, Margin = new(0, 7, 12, 0) };
    private readonly FluentButton _fit = new() { Name = "ArchivistMapFit", Text = "Přizpůsobit vše", Size = new(132, 32), Margin = new(0, 0, 6, 0) };
    private readonly FluentButton _zoomIn = new() { Name = "ArchivistMapZoomIn", Text = "+", AccessibleName = "Přiblížit mapu", Size = new(34, 32), Margin = new(0, 0, 4, 0) };
    private readonly FluentButton _zoomOut = new() { Name = "ArchivistMapZoomOut", Text = "−", AccessibleName = "Oddálit mapu", Size = new(34, 32), Margin = new(0, 0, 8, 0) };
    private readonly FluentButton _scopeBtn = new() { Name = "ArchivistMapScope", Text = "Celý katalog", Size = new(126, 32), Margin = new(0, 0, 0, 0) };

    // Selected-marker detail card (docked right, hidden until a marker is clicked)
    private readonly Panel _card = new() { Name = "ArchivistMapCard", Dock = DockStyle.Right, Width = 290, Padding = new(12), Visible = false };
    private readonly Panel _cardBody = new() { Dock = DockStyle.Fill, AutoScroll = true };
    private readonly Label _groupLabel = new() { Name = "ArchivistMapGroupLabel", AutoSize = true, Dock = DockStyle.Top, UseMnemonic = false, Visible = false, Padding = new(0, 0, 0, 4) };
    private readonly ListBox _groupList = new() { Name = "ArchivistMapGroupList", Height = 64, Dock = DockStyle.Top, Visible = false, IntegralHeight = false };
    private readonly Panel _thumbBox = new() { Name = "ArchivistMapThumb", Height = 128, Dock = DockStyle.Top, Padding = new(0, 6, 0, 6) };
    private readonly Label _cardTitle = new() { Name = "ArchivistMapCardTitle", Font = new Font("Segoe UI", 10.5f, FontStyle.Bold), AutoSize = false, Height = 44, AutoEllipsis = true, UseMnemonic = false, Dock = DockStyle.Top, Padding = new(0, 6, 0, 0) };
    private readonly Label _cardMeta = new() { Name = "ArchivistMapCardMeta", AutoSize = true, UseMnemonic = false, Dock = DockStyle.Top, MaximumSize = new(260, 0) };
    private readonly FlowLayoutPanel _cardButtons = new() { Dock = DockStyle.Bottom, AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false };
    private readonly FluentButton _openDetail = new() { Name = "ArchivistMapOpenDetail", Text = "Otevřít v galerii", Primary = true, Size = new(260, 34), Margin = new(0, 4, 0, 0) };
    private readonly FluentButton _openImage = new() { Name = "ArchivistMapOpenImage", Text = "Zobrazit obrázek", Size = new(260, 34), Margin = new(0, 4, 0, 0) };
    private readonly FluentButton _editGeo = new() { Name = "ArchivistMapEditGeo", Text = "Poloha a směr…", Size = new(260, 34), Margin = new(0, 4, 0, 0) };
    private readonly FluentButton _closeCard = new() { Name = "ArchivistMapCloseCard", Text = "Zavřít panel", Size = new(260, 32), Margin = new(0, 4, 0, 0) };

    private DialogTheme _look = new(true);
    private ThumbnailManager? _thumbs;
    private CatalogIndex? _index;
    private IReadOnlyList<CatalogEntry> _filtered = [];
    private string _catalogName = "";
    private string? _mediaFolder;
    private bool _filteredOnly, _syncingGroup;
    private List<MapMarker> _currentGroup = [];
    private CatalogEntry? _selectedEntry;

    public MapView(IMapTileProvider tiles)
    {
        Name = "ArchivistMapView";
        AccessibleName = "Mapa katalogu";
        Dock = DockStyle.Fill;
        _canvas = new MapCanvas(tiles) { Dock = DockStyle.Fill };

        _toolbar.Controls.AddRange([_status, _fit, _zoomIn, _zoomOut, _scopeBtn]);
        _cardButtons.Controls.AddRange([_openDetail, _openImage, _editGeo, _closeCard]);

        _cardBody.Controls.Add(_cardMeta);
        _cardBody.Controls.Add(_cardTitle);
        _cardBody.Controls.Add(_thumbBox);
        _cardBody.Controls.Add(_groupList);
        _cardBody.Controls.Add(_groupLabel);
        _card.Controls.Add(_cardBody);
        _card.Controls.Add(_cardButtons);

        Controls.Add(_canvas);
        Controls.Add(_card);
        Controls.Add(_toolbar);

        _fit.Click += (_, _) => _canvas.FitToMarkers();
        _zoomIn.Click += (_, _) => _canvas.ZoomIn();
        _zoomOut.Click += (_, _) => _canvas.ZoomOut();
        _scopeBtn.Click += (_, _) => { _filteredOnly = !_filteredOnly; RebuildMarkers(fit: true); };
        _closeCard.Click += (_, _) => ClearSelection();
        _openDetail.Click += (_, _) => { if (_selectedEntry != null) OpenRecordRequested?.Invoke(_selectedEntry.Id); };
        _openImage.Click += (_, _) => { if (_selectedEntry != null) OpenImageRequested?.Invoke(_selectedEntry.Id); };
        _editGeo.Click += (_, _) => { if (_selectedEntry != null) EditGeoRequested?.Invoke(_selectedEntry.Id); };

        _canvas.MarkersSelected += OnMarkersSelected;
        _groupList.SelectedIndexChanged += (_, _) =>
        {
            if (!_syncingGroup && _groupList.SelectedIndex >= 0 && _groupList.SelectedIndex < _currentGroup.Count)
                ShowEntry(_currentGroup[_groupList.SelectedIndex].RecordId);
        };
        _thumbBox.Paint += PaintThumb;
        _groupList.HandleCreated += (_, _) => ReportView.Scrollbars(_groupList, _look.Dark);
    }

    public event Action<string>? OpenRecordRequested;
    public event Action<string>? OpenImageRequested;
    public event Action<string>? EditGeoRequested;

    internal MapCanvas Canvas => _canvas;
    internal bool CardVisible => _card.Visible;
    internal string? SelectedRecordId => _selectedEntry?.Id;
    internal int CoLocatedCount => _currentGroup.Count;

    public void SetTileProvider(IMapTileProvider tiles) => _canvas.SetTileProvider(tiles);

    public void AttachThumbnails(ThumbnailManager thumbs)
    {
        _thumbs = thumbs;
        _thumbs.Ready += _ => { if (Visible && _card.Visible && !IsDisposed) _thumbBox.Invalidate(); };
    }

    public void ApplyTheme(DialogTheme look)
    {
        _look = look;
        var t = look.Tokens;
        PanelScroll.ApplyTheme(_cardBody, look.Dark);
        if (_groupList.IsHandleCreated) ReportView.Scrollbars(_groupList, look.Dark);
        BackColor = t.Canvas;
        _toolbar.BackColor = t.Canvas;
        _status.ForeColor = t.Muted;
        _card.BackColor = t.Panel;
        _groupLabel.ForeColor = t.Muted;
        _groupList.BackColor = t.Raised;
        _groupList.ForeColor = t.Text;
        _thumbBox.BackColor = t.Canvas;
        _cardTitle.ForeColor = t.Text;
        _cardMeta.ForeColor = t.Muted;
        _cardButtons.BackColor = t.Panel;
        foreach (var b in (FluentButton[])[_fit, _zoomIn, _zoomOut, _scopeBtn]) look.Apply(b, t.Canvas);
        foreach (var b in (FluentButton[])[_openDetail, _openImage, _editGeo, _closeCard]) look.Apply(b, t.Panel);
        _canvas.ApplyTheme(look);
        _thumbBox.Invalidate();
    }

    public void ShowCatalog(CatalogIndex? index, IReadOnlyList<CatalogEntry> filtered, string catalogName, string? mediaFolder, bool fit)
    {
        bool catalogChanged = !string.Equals(_catalogName, catalogName, StringComparison.Ordinal);
        _index = index;
        _filtered = filtered;
        _catalogName = catalogName;
        _mediaFolder = mediaFolder;
        if (catalogChanged || index == null)
            ClearSelection();
        RebuildMarkers(fit);
    }

    public void CancelPendingWork() => _canvas.CancelTileRequests();

    /// <summary>HER-DETAIL „Na mapě“: the record in the middle of the map with its card, as when its point is clicked.</summary>
    internal bool ShowRecord(string recordId)
    {
        if (_index?.Search.Find(recordId) is not { } entry || !entry.HasGps || entry.Item.Position is not { } at) return false;
        var marker = new MapMarker(entry.Id, at.Latitude, at.Longitude, entry.Item.ViewHeading, entry.Item.ViewFov, entry.Item.ViewRange, CatalogText.Title(entry.Item));
        _canvas.CenterOn(at.Latitude, at.Longitude, Math.Max(_canvas.ZoomLevel, 15));
        OnMarkersSelected([marker]);
        return true;
    }

    private void ClearSelection()
    {
        _selectedEntry = null;
        _currentGroup.Clear();
        _groupList.Items.Clear();
        _groupLabel.Visible = _groupList.Visible = false;
        _card.Visible = false;
        _canvas.SelectMarker(null);
    }

    private void RebuildMarkers(bool fit)
    {
        _scopeBtn.Text = _filteredOnly ? "Jen filtrované" : "Celý katalog";
        if (_index == null)
        {
            _status.Text = "Žádný otevřený katalog.";
            _canvas.SetMarkers([]);
            ClearSelection();
            return;
        }

        var source = _filteredOnly ? _filtered : _index.Search.Entries;
        var markers = new List<MapMarker>();
        var markersById = new Dictionary<string, MapMarker>(StringComparer.Ordinal);
        foreach (var e in source)
        {
            if (!e.HasGps || e.Item.Position is not { } pos) continue;
            var marker = new MapMarker(e.Id, pos.Latitude, pos.Longitude, e.Item.ViewHeading, e.Item.ViewFov, e.Item.ViewRange, CatalogText.Title(e.Item));
            markers.Add(marker);
            markersById[e.Id] = marker;
        }

        _status.Text = source.Count == 0
            ? "Katalog je prázdný."
            : markers.Count == 0
                ? $"Žádný z {source.Count:N0} záznamů nemá platné GPS souřadnice."
                : $"Na mapě: {markers.Count:N0} z {source.Count:N0} záznamů s platnou polohou GPS";

        string? keepId = _selectedEntry != null && markersById.ContainsKey(_selectedEntry.Id) ? _selectedEntry.Id : null;
        _canvas.SetMarkers(markers, keepId);
        if (fit) _canvas.FitToMarkers();

        if (keepId != null)
        {
            var selectedMarker = markersById[keepId];
            // Recompute the co-located group from the currently visible marker set (respecting active filter & updated GPS)
            var refreshedGroup = markers
                .Where(m => Math.Abs(m.Latitude - selectedMarker.Latitude) < 1e-6 && Math.Abs(GeoMath.NormalizeLongitude(m.Longitude - selectedMarker.Longitude)) < 1e-6)
                .ToList();
            if (refreshedGroup.Count == 0) refreshedGroup.Add(selectedMarker);
            SyncGroupSelection(refreshedGroup, keepId);
            ShowEntry(keepId);
        }
        else
        {
            ClearSelection();
        }
    }

    internal void OnMarkersSelected(IReadOnlyList<MapMarker> hit)
    {
        if (hit.Count == 0) { ClearSelection(); return; }
        SyncGroupSelection(hit, hit[0].RecordId);
        ShowEntry(hit[0].RecordId);
    }

    private void SyncGroupSelection(IReadOnlyList<MapMarker> hit, string activeId)
    {
        _currentGroup = [.. hit];
        bool multi = hit.Count > 1;
        _groupLabel.Visible = _groupList.Visible = multi;
        _syncingGroup = true;
        _groupList.BeginUpdate();
        try
        {
            _groupList.Items.Clear();
            if (multi)
            {
                _groupLabel.Text = $"Záznamy na tomto místě ({hit.Count:N0}):";
                int activeIndex = 0;
                for (int i = 0; i < hit.Count; i++)
                {
                    _groupList.Items.Add($"{hit[i].RecordId} · {CatalogText.OneLine(hit[i].Label, 32)}");
                    if (hit[i].RecordId == activeId) activeIndex = i;
                }
                _groupList.SelectedIndex = activeIndex;
            }
        }
        finally { _groupList.EndUpdate(); _syncingGroup = false; }
    }

    private void ShowEntry(string recordId)
    {
        if (_index?.Search.Find(recordId) is not { } entry) return;
        _selectedEntry = entry;
        _canvas.SelectMarker(recordId);
        _cardTitle.Text = CatalogText.Title(entry.Item);
        var pos = entry.Item.Position;
        string gps = pos is { } p ? string.Create(CultureInfo.GetCultureInfo("cs-CZ"), $"{p.Latitude:0.######}, {p.Longitude:0.######}") : "—";
        string heading = entry.Item.ViewHeading is { } h
            ? string.Create(CultureInfo.GetCultureInfo("cs-CZ"), $"{h:0.#}° ({GalleryView.Wind(h)}), úhel {entry.Item.ViewFov ?? GeoMath.DefaultFovDegrees:0.#}°, dosah {entry.Item.ViewRange ?? GeoMath.DefaultRangeMeters:0} m")
            : "nezadán";
        _cardMeta.Text = $"ID: {entry.Id}\n{CatalogText.PlaceAndTime(entry.Item)}\nGPS: {gps}\nSměr: {heading}";
        _openImage.Enabled = MediaSlot.Declared(entry.Item).Any();
        _look.Apply(_openImage, _look.Tokens.Panel);
        _card.Visible = true;
        _thumbBox.Invalidate();
    }

    private void PaintThumb(object? sender, PaintEventArgs e)
    {
        var g = e.Graphics;
        var t = _look.Tokens;
        using var pen = new Pen(t.Border);
        g.DrawRectangle(pen, 0, 0, _thumbBox.Width - 1, _thumbBox.Height - 1);
        if (_selectedEntry == null || _thumbs == null) return;

        var slot = MediaSlot.Declared(_selectedEntry.Item).FirstOrDefault(s => s.Role == "front")
            ?? MediaSlot.Declared(_selectedEntry.Item).FirstOrDefault();
        if (slot == null)
        {
            TextRenderer.DrawText(g, "Bez obrázku", Font, _thumbBox.ClientRectangle, t.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            return;
        }

        string? emb = slot.Embedded && slot.Role == "front" ? StrictJson.Text(_selectedEntry.Item.Raw["imageFront"]) : null;
        var (bmp, status, loading) = _thumbs.GetOrRequest(_catalogName, _mediaFolder, slot.Path, emb, ThumbnailCache.GalleryEdge);
        if (bmp != null)
            RecordImageStrip.DrawAspectFit(g, bmp, Rectangle.Inflate(_thumbBox.ClientRectangle, -4, -4));
        else
            TextRenderer.DrawText(g, loading ? "Načítám…" : RecordImageStrip.StatusText(status), Font, _thumbBox.ClientRectangle, t.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
    }
}
