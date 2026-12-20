using System.Drawing.Drawing2D;
using System.Globalization;
using RadimHub.Archivist;
using RadimHub.Controls;

namespace RadimHub.Modules.Archivist.UI;

/// <summary>One record marker plotted on <see cref="MapCanvas"/>.</summary>
internal sealed record MapMarker(string RecordId, double Latitude, double Longitude, double? ViewHeading, double? ViewFov, double? ViewRange, string Label);

internal enum MapInteractionMode { Browse, PickLocation, EditHeading }

/// <summary>
/// Native WinForms Web Mercator map control (AR-06B-02, P-33..P-36).
/// Renders OSM tiles asynchronously via <see cref="IMapTileProvider"/> with bounded LRU bitmap cache,
/// pan/zoom, visible OSM attribution, offline coordinate grid fallback, 1 000+ marker rendering,
/// geodesic directional view wedge, and interactive location/heading editing.
/// </summary>
internal sealed class MapCanvas : Control
{
    private const int MaxTileBitmaps = 128;
    private const int MaxFailedTiles = 256;

    private IMapTileProvider _tiles;
    private readonly Dictionary<(int Z, int X, int Y), Bitmap> _tileCache = new();
    private readonly LinkedList<(int Z, int X, int Y)> _tileLru = new();
    private readonly Dictionary<(int Z, int X, int Y), DateTime> _failedUntil = new();
    private readonly Queue<(int Z, int X, int Y)> _failedOrder = new();
    private readonly HashSet<(int Z, int X, int Y)> _inFlight = new();
    private readonly System.Windows.Forms.Timer _retryTimer = new() { Interval = 2500 };
    private CancellationTokenSource _tileCts = new();

    private DialogTheme _look = new(true);
    private IReadOnlyList<MapMarker> _markers = [];
    private string? _selectedId;
    private double _centerLat = 49.8175, _centerLon = 15.4730; // Czechia default
    private int _zoom = 7;
    private bool _offlineNotice;
    private MapInteractionMode _mode = MapInteractionMode.Browse;

    // Interactive pin / heading state for PickLocation & EditHeading modes
    private double? _editLat, _editLon, _editHeading, _editFov, _editRange;
    private bool _panning, _draggingHeading;
    private Point _dragStart;
    private double _panStartWx, _panStartWy;
    private bool _movedDuringDrag;
    private bool _disposed;

    public MapCanvas(IMapTileProvider tiles)
    {
        _tiles = tiles;
        Name = "ArchivistMapCanvas";
        AccessibleName = "Mapa záznamů";
        TabStop = true;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        _retryTimer.Tick += (_, _) =>
        {
            if (_disposed || !Visible) { _retryTimer.Stop(); return; }
            var now = UtcNow();
            bool anyExpired = false;
            foreach (var kv in _failedUntil)
                if (now >= kv.Value) { anyExpired = true; break; }
            if (_failedUntil.Count == 0) _retryTimer.Stop();
            else if (anyExpired) Invalidate();
        };
    }

    /// <summary>Cooldown before retrying a failed tile (configurable in tests).</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal TimeSpan RetryInterval { get; set; } = TimeSpan.FromSeconds(5);
    /// <summary>Clock seam for deterministic retry/backoff testing.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Func<DateTime> UtcNow { get; set; } = () => DateTime.UtcNow;

    public event Action<IReadOnlyList<MapMarker>>? MarkersSelected;
    public event Action<double, double>? LocationPicked;
    public event Action<double, double>? HeadingDragged;

    public int ZoomLevel => _zoom;
    public double CenterLat => _centerLat;
    public double CenterLon => _centerLon;
    public bool OfflineFallbackActive => _offlineNotice;
    public int CachedTileCount => _tileLru.Count;
    public int FailedTileCount => _failedUntil.Count;

    public void SetTileProvider(IMapTileProvider tiles)
    {
        CancelTileRequests();
        _tiles = tiles;
        foreach (var bmp in _tileCache.Values) bmp.Dispose();
        _tileCache.Clear();
        _tileLru.Clear();
        _failedUntil.Clear();
        _failedOrder.Clear();
        _retryTimer.Stop();
        _inFlight.Clear();
        _offlineNotice = false;
        Invalidate();
    }

    public void ApplyTheme(DialogTheme look)
    {
        _look = look;
        BackColor = look.Dark ? Color.FromArgb(20, 26, 36) : Color.FromArgb(232, 238, 245);
        Invalidate();
    }

    public void SetMode(MapInteractionMode mode)
    {
        _mode = mode;
        Cursor = mode == MapInteractionMode.PickLocation ? Cursors.Cross : Cursors.Hand;
        Invalidate();
    }

    public void SetMarkers(IReadOnlyList<MapMarker> markers, string? selectedId = null)
    {
        _markers = markers;
        _selectedId = selectedId;
        Invalidate();
    }

    public void SelectMarker(string? recordId)
    {
        _selectedId = recordId;
        Invalidate();
    }

    public void SetEditableGeo(double? lat, double? lon, double? heading, double? fov, double? range)
    {
        _editLat = lat;
        _editLon = lon;
        _editHeading = heading;
        _editFov = fov;
        _editRange = range;
        Invalidate();
    }

    public void CenterOn(double lat, double lon, int? zoom = null)
    {
        _centerLat = Math.Clamp(lat, -GeoMath.MaxMercatorLat, GeoMath.MaxMercatorLat);
        _centerLon = GeoMath.NormalizeLongitude(lon);
        if (zoom is { } z) _zoom = Math.Clamp(z, GeoMath.MinZoom, GeoMath.MaxZoom);
        CancelTileRequests();
        Invalidate();
    }

    public void ZoomIn() => SetZoom(_zoom + 1);
    public void ZoomOut() => SetZoom(_zoom - 1);

    public void SetZoom(int targetZoom)
    {
        int clamped = Math.Clamp(targetZoom, GeoMath.MinZoom, GeoMath.MaxZoom);
        if (clamped == _zoom) return;
        _zoom = clamped;
        CancelTileRequests();
        Invalidate();
    }

    public void FitToMarkers()
    {
        if (_markers.Count == 0) { CenterOn(49.8175, 15.4730, 7); return; }
        if (_markers.Count == 1) { CenterOn(_markers[0].Latitude, _markers[0].Longitude, 14); return; }

        double minLat = _markers.Min(m => m.Latitude), maxLat = _markers.Max(m => m.Latitude);
        double midLat = (minLat + maxLat) / 2.0;

        // Shortest bounding arc on the longitude circle so points straddling +-180° stay zoomed in
        var lons = _markers.Select(m => GeoMath.NormalizeLongitude(m.Longitude)).OrderBy(x => x).ToArray();
        double maxGap = (lons[0] + 360.0) - lons[^1];
        double gapEnd = lons[0];
        for (int i = 1; i < lons.Length; i++)
        {
            double gap = lons[i] - lons[i - 1];
            if (gap > maxGap) { maxGap = gap; gapEnd = lons[i]; }
        }
        double lonSpan = Math.Max(0.0, 360.0 - maxGap);
        double midLon = GeoMath.NormalizeLongitude(gapEnd + lonSpan / 2.0);

        int w = Math.Max(200, ClientSize.Width - 60);
        int h = Math.Max(200, ClientSize.Height - 60);
        int bestZoom = GeoMath.MinZoom;
        for (int z = GeoMath.MaxZoom - 2; z >= GeoMath.MinZoom; z--)
        {
            double mapSize = (double)GeoMath.TileSize * (1 << z);
            double spanPxX = (lonSpan / 360.0) * mapSize;
            var p1 = GeoMath.LatLonToWorldPixel(maxLat, midLon, z);
            var p2 = GeoMath.LatLonToWorldPixel(minLat, midLon, z);
            if (spanPxX <= w && Math.Abs(p2.Y - p1.Y) <= h)
            {
                bestZoom = z;
                break;
            }
        }
        CenterOn(midLat, midLon, bestZoom);
    }

    public PointF LatLonToScreen(double lat, double lon)
    {
        double mapSize = (double)GeoMath.TileSize * (1 << _zoom);
        var (cx, cy) = GeoMath.LatLonToWorldPixel(_centerLat, _centerLon, _zoom);
        var (px, py) = GeoMath.LatLonToWorldPixel(lat, lon, _zoom);
        double dx = px - cx;
        while (dx > mapSize / 2.0) dx -= mapSize;
        while (dx < -mapSize / 2.0) dx += mapSize;
        return new PointF((float)(dx + ClientSize.Width / 2.0), (float)(py - cy + ClientSize.Height / 2.0));
    }

    private PointF LatLonToScreenNear(double lat, double lon, PointF anchor)
    {
        var pt = LatLonToScreen(lat, lon);
        float mapSize = (float)GeoMath.TileSize * (1 << _zoom);
        float dx = pt.X - anchor.X;
        while (dx > mapSize / 2f) { pt.X -= mapSize; dx -= mapSize; }
        while (dx < -mapSize / 2f) { pt.X += mapSize; dx += mapSize; }
        return pt;
    }

    public (double Lat, double Lon) ScreenToLatLon(PointF pt)
    {
        var (cx, cy) = GeoMath.LatLonToWorldPixel(_centerLat, _centerLon, _zoom);
        double wx = cx + (pt.X - ClientSize.Width / 2.0);
        double wy = cy + (pt.Y - ClientSize.Height / 2.0);
        return GeoMath.WorldPixelToLatLon(wx, wy, _zoom);
    }

    public void CancelTileRequests()
    {
        if (_disposed) return;
        _tileCts.Cancel();
        _tileCts.Dispose();
        _tileCts = new CancellationTokenSource();
        _inFlight.Clear();
    }

    // ---- Input --------------------------------------------------------------------------------------------------------

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        int delta = e.Delta > 0 ? 1 : -1;
        int next = Math.Clamp(_zoom + delta, GeoMath.MinZoom, GeoMath.MaxZoom);
        if (next == _zoom) return;

        // Keep geographic point under cursor stable while zooming.
        var (latUnder, lonUnder) = ScreenToLatLon(e.Location);
        _zoom = next;
        var (wx, wy) = GeoMath.LatLonToWorldPixel(latUnder, lonUnder, _zoom);
        double newCx = wx - (e.X - ClientSize.Width / 2.0);
        double newCy = wy - (e.Y - ClientSize.Height / 2.0);
        (_centerLat, _centerLon) = GeoMath.WorldPixelToLatLon(newCx, newCy, _zoom);
        CancelTileRequests();
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();
        if (e.Button != MouseButtons.Left) return;

        if (_mode == MapInteractionMode.EditHeading && _editLat is { } elat && _editLon is { } elon)
        {
            var handle = HeadingHandleScreenPoint(elat, elon, _editHeading ?? 0, _editRange ?? GeoMath.DefaultRangeMeters);
            float dx = e.X - handle.X, dy = e.Y - handle.Y;
            if (dx * dx + dy * dy <= 24 * 24)
            {
                _draggingHeading = true;
                Cursor = Cursors.Cross;
                return;
            }
        }

        _panning = true;
        _movedDuringDrag = false;
        _dragStart = e.Location;
        (_panStartWx, _panStartWy) = GeoMath.LatLonToWorldPixel(_centerLat, _centerLon, _zoom);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_draggingHeading && _editLat is { } elat && _editLon is { } elon)
        {
            var (tLat, tLon) = ScreenToLatLon(e.Location);
            double heading = GeoMath.BearingDegrees(elat, elon, tLat, tLon);
            double range = Math.Clamp(GeoMath.DistanceMeters(elat, elon, tLat, tLon), GeoMath.MinRangeMeters, GeoMath.MaxRangeMeters);
            _editHeading = Math.Round(heading, 1);
            _editRange = Math.Round(range, 0);
            HeadingDragged?.Invoke(_editHeading.Value, _editRange.Value);
            Invalidate();
            return;
        }

        if (!_panning) return;
        int dx = e.X - _dragStart.X, dy = e.Y - _dragStart.Y;
        if (Math.Abs(dx) > 4 || Math.Abs(dy) > 4) _movedDuringDrag = true;
        if (!_movedDuringDrag) return;
        (_centerLat, _centerLon) = GeoMath.WorldPixelToLatLon(_panStartWx - dx, _panStartWy - dy, _zoom);
        Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (_draggingHeading)
        {
            _draggingHeading = false;
            Cursor = Cursors.Hand;
            return;
        }
        if (!_panning) return;
        _panning = false;

        if (_movedDuringDrag)
        {
            CancelTileRequests();
            Invalidate();
            return;
        }

        if (_mode == MapInteractionMode.PickLocation)
        {
            var (lat, lon) = ScreenToLatLon(e.Location);
            _editLat = Math.Round(lat, 6);
            _editLon = Math.Round(lon, 6);
            LocationPicked?.Invoke(_editLat.Value, _editLon.Value);
            Invalidate();
            return;
        }

        if (_mode == MapInteractionMode.EditHeading && _editLat is { } elat && _editLon is { } elon)
        {
            var (tLat, tLon) = ScreenToLatLon(e.Location);
            double heading = Math.Round(GeoMath.BearingDegrees(elat, elon, tLat, tLon), 1);
            double range = Math.Round(Math.Clamp(GeoMath.DistanceMeters(elat, elon, tLat, tLon), GeoMath.MinRangeMeters, GeoMath.MaxRangeMeters), 0);
            _editHeading = heading;
            _editRange = range;
            HeadingDragged?.Invoke(heading, range);
            Invalidate();
            return;
        }

        // Browse mode: hit-test markers (collect ALL co-located markers within 14 px so same-GPS records are all accessible!)
        var hit = HitTestMarkers(e.Location, 14f);
        if (hit.Count > 0)
        {
            _selectedId = hit[0].RecordId;
            Invalidate();
            MarkersSelected?.Invoke(hit);
        }
    }

    internal List<MapMarker> HitTestMarkers(PointF pt, float radiusPx)
    {
        float r2 = radiusPx * radiusPx;
        var found = new List<MapMarker>();
        foreach (var m in _markers)
        {
            var sp = LatLonToScreen(m.Latitude, m.Longitude);
            float dx = sp.X - pt.X, dy = sp.Y - pt.Y;
            if (dx * dx + dy * dy <= r2) found.Add(m);
        }
        return found;
    }

    // ---- Painting -----------------------------------------------------------------------------------------------------

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var t = _look.Tokens;

        DrawTiles(g);

        // Draw view wedge for selected marker (Browse mode) or edited marker (Pick/Heading mode)
        if (_mode == MapInteractionMode.Browse)
        {
            var sel = _markers.FirstOrDefault(m => m.RecordId == _selectedId);
            if (sel is { ViewHeading: { } h })
                DrawViewWedge(g, sel.Latitude, sel.Longitude, h, sel.ViewFov ?? GeoMath.DefaultFovDegrees, sel.ViewRange ?? GeoMath.DefaultRangeMeters, drawHandle: false);
            DrawBrowseMarkers(g);
        }
        else if (_editLat is { } elat && _editLon is { } elon)
        {
            if (_editHeading is { } eh)
                DrawViewWedge(g, elat, elon, eh, _editFov ?? GeoMath.DefaultFovDegrees, _editRange ?? GeoMath.DefaultRangeMeters, drawHandle: _mode == MapInteractionMode.EditHeading);
            DrawSinglePin(g, LatLonToScreen(elat, elon), selected: true, count: 1);
        }

        DrawAttribution(g, t);
    }

    private void DrawTiles(Graphics g)
    {
        var (cx, cy) = GeoMath.LatLonToWorldPixel(_centerLat, _centerLon, _zoom);
        double left = cx - ClientSize.Width / 2.0;
        double top = cy - ClientSize.Height / 2.0;
        int minTx = (int)Math.Floor(left / GeoMath.TileSize);
        int maxTx = (int)Math.Floor((left + ClientSize.Width) / GeoMath.TileSize);
        int minTy = (int)Math.Floor(top / GeoMath.TileSize);
        int maxTy = (int)Math.Floor((top + ClientSize.Height) / GeoMath.TileSize);
        int maxIndex = 1 << _zoom;

        Color gridLine = _look.Dark ? Color.FromArgb(40, 52, 70) : Color.FromArgb(204, 214, 226);
        using var gridPen = new Pen(gridLine);
        bool anyMissing = false;
        DateTime now = UtcNow();
        // Whole pixels: a smoothed edge would mix with the background and show as a line between two tiles.
        var (pixels, quality) = (g.PixelOffsetMode, g.InterpolationMode);
        (g.PixelOffsetMode, g.InterpolationMode) = (PixelOffsetMode.Half, InterpolationMode.NearestNeighbor);

        for (int ty = minTy; ty <= maxTy; ty++)
        {
            if (ty < 0 || ty >= maxIndex) continue;
            for (int tx = minTx; tx <= maxTx; tx++)
            {
                int normX = ((tx % maxIndex) + maxIndex) % maxIndex;
                int screenX = (int)Math.Round(tx * GeoMath.TileSize - left);
                int screenY = (int)Math.Round(ty * GeoMath.TileSize - top);
                var key = (_zoom, normX, ty);

                if (_tileCache.TryGetValue(key, out var bmp))
                {
                    g.DrawImage(bmp, new Rectangle(screenX, screenY, GeoMath.TileSize, GeoMath.TileSize));
                }
                else if (_failedUntil.TryGetValue(key, out var retryAt) && now < retryAt)
                {
                    anyMissing = true;
                    g.DrawRectangle(gridPen, screenX, screenY, GeoMath.TileSize, GeoMath.TileSize);
                }
                else
                {
                    _failedUntil.Remove(key);
                    g.DrawRectangle(gridPen, screenX, screenY, GeoMath.TileSize, GeoMath.TileSize);
                    RequestTile(key);
                }
            }
        }
        (g.PixelOffsetMode, g.InterpolationMode) = (pixels, quality);
        _offlineNotice = anyMissing;
    }

    private void RecordTileFailure((int Z, int X, int Y) key)
    {
        if (!_failedUntil.ContainsKey(key))
            _failedOrder.Enqueue(key);
        _failedUntil[key] = UtcNow() + RetryInterval;
        while (_failedUntil.Count > MaxFailedTiles && _failedOrder.Count > 0)
        {
            var oldest = _failedOrder.Dequeue();
            _failedUntil.Remove(oldest);
        }
        int intervalMs = Math.Clamp((int)(RetryInterval.TotalMilliseconds / 2), 50, 2500);
        if (_retryTimer.Interval != intervalMs) _retryTimer.Interval = intervalMs;
        if (!_retryTimer.Enabled && Visible && !_disposed) _retryTimer.Start();
    }

    private void RequestTile((int Z, int X, int Y) key)
    {
        if (_disposed || !_inFlight.Add(key)) return;
        var token = _tileCts.Token;
        _ = Task.Run(async () =>
        {
            byte[]? bytes = await _tiles.GetTileAsync(key.Z, key.X, key.Y, token).ConfigureAwait(false);
            if (_disposed || token.IsCancellationRequested) return;
            Bitmap? bmp = null;
            if (bytes is { Length: > 0 })
            {
                try
                {
                    using var ms = new MemoryStream(bytes, writable: false);
                    using var tmp = new Bitmap(ms);
                    bmp = new Bitmap(tmp);
                }
                catch { bmp?.Dispose(); bmp = null; }
            }
            try
            {
                if (IsHandleCreated && !IsDisposed)
                    BeginInvoke(() =>
                    {
                        if (_disposed || token.IsCancellationRequested) { bmp?.Dispose(); return; }
                        _inFlight.Remove(key);
                        if (bmp != null)
                        {
                            _failedUntil.Remove(key);
                            if (_failedUntil.Count == 0) _retryTimer.Stop();
                            if (_tileCache.TryGetValue(key, out var old))
                            {
                                old.Dispose();
                                _tileLru.Remove(key);
                            }
                            _tileCache[key] = bmp;
                            _tileLru.AddFirst(key);
                            while (_tileLru.Count > MaxTileBitmaps && _tileLru.Last is { } tail)
                            {
                                var victim = tail.Value;
                                _tileLru.RemoveLast();
                                if (_tileCache.Remove(victim, out var vb)) vb.Dispose();
                            }
                        }
                        else
                        {
                            RecordTileFailure(key);
                        }
                        Invalidate();
                    });
                else bmp?.Dispose();
            }
            catch { bmp?.Dispose(); }
        }, token);
    }

    private void DrawBrowseMarkers(Graphics g)
    {
        if (_markers.Count == 0) return;
        // Group markers that project onto the same 8px screen cell so 1 000+ markers render fast and co-located pins show a count badge.
        var buckets = new Dictionary<(int GX, int GY), (PointF Pos, int Count, bool HasSelected)>();
        foreach (var m in _markers)
        {
            var sp = LatLonToScreen(m.Latitude, m.Longitude);
            if (sp.X < -24 || sp.Y < -24 || sp.X > ClientSize.Width + 24 || sp.Y > ClientSize.Height + 24) continue;
            var cell = ((int)Math.Round(sp.X / 8f), (int)Math.Round(sp.Y / 8f));
            bool isSel = m.RecordId == _selectedId;
            if (buckets.TryGetValue(cell, out var b))
                buckets[cell] = (b.Pos, b.Count + 1, b.HasSelected || isSel);
            else
                buckets[cell] = (sp, 1, isSel);
        }

        // Draw non-selected pins first, then selected pin on top.
        foreach (var b in buckets.Values) if (!b.HasSelected) DrawSinglePin(g, b.Pos, selected: false, b.Count);
        foreach (var b in buckets.Values) if (b.HasSelected) DrawSinglePin(g, b.Pos, selected: true, b.Count);
    }

    private void DrawSinglePin(Graphics g, PointF pt, bool selected, int count)
    {
        float r = selected ? 10f : count > 1 ? 9f : 7f;
        var rect = new RectangleF(pt.X - r, pt.Y - r, r * 2, r * 2);
        using var fill = new SolidBrush(selected ? _look.Accent : Color.FromArgb(220, 44, 108, 178));
        using var border = new Pen(selected ? Color.White : Color.FromArgb(235, 255, 255, 255), selected ? 2.5f : 1.5f);
        g.FillEllipse(fill, rect);
        g.DrawEllipse(border, rect);
        if (count > 1)
        {
            using var font = new Font("Segoe UI", 7.5f, FontStyle.Bold);
            string txt = count > 99 ? "99+" : count.ToString(CultureInfo.InvariantCulture);
            TextRenderer.DrawText(g, txt, font, Rectangle.Round(rect), Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }
    }

    private void DrawViewWedge(Graphics g, double lat, double lon, double headingDeg, double fovDeg, double rangeMeters, bool drawHandle)
    {
        if (rangeMeters <= 0) return;
        double half = Math.Clamp(fovDeg, GeoMath.MinFovDegrees, GeoMath.MaxFovDegrees) / 2.0;
        const int segments = 18;
        var pts = new PointF[segments + 2];
        pts[0] = LatLonToScreen(lat, lon);
        for (int i = 0; i <= segments; i++)
        {
            double bearing = GeoMath.NormalizeHeading(headingDeg - half + (fovDeg * i / segments));
            var (dLat, dLon) = GeoMath.DestinationPoint(lat, lon, bearing, rangeMeters);
            pts[i + 1] = LatLonToScreenNear(dLat, dLon, pts[0]);
        }

        using var fill = new SolidBrush(Color.FromArgb(72, _look.Accent));
        using var edge = new Pen(Color.FromArgb(210, _look.Accent), 2f);
        g.FillPolygon(fill, pts);
        g.DrawPolygon(edge, pts);

        // Center direction line
        var tip = HeadingHandleScreenPoint(lat, lon, headingDeg, rangeMeters);
        using var ray = new Pen(Color.FromArgb(220, _look.Accent), 1.5f) { DashStyle = DashStyle.Dash };
        g.DrawLine(ray, pts[0], tip);

        if (drawHandle)
        {
            var hRect = new RectangleF(tip.X - 7, tip.Y - 7, 14, 14);
            using var hFill = new SolidBrush(_look.Accent);
            using var hPen = new Pen(Color.White, 2f);
            g.FillEllipse(hFill, hRect);
            g.DrawEllipse(hPen, hRect);
        }
    }

    private PointF HeadingHandleScreenPoint(double lat, double lon, double headingDeg, double rangeMeters)
    {
        double dist = Math.Max(80, rangeMeters);
        var origin = LatLonToScreen(lat, lon);
        var (dLat, dLon) = GeoMath.DestinationPoint(lat, lon, headingDeg, dist);
        return LatLonToScreenNear(dLat, dLon, origin);
    }

    private void DrawAttribution(Graphics g, ControlTokens t)
    {
        using var font = new Font("Segoe UI", 8f);
        string text = _offlineNotice
            ? $"Mapové dlaždice nedostupné · {OsmMapTileService.AttributionText}"
            : OsmMapTileService.AttributionText;
        var size = TextRenderer.MeasureText(text, font);
        var box = new Rectangle(Math.Max(4, Width - size.Width - 14), Math.Max(4, Height - size.Height - 8), size.Width + 10, size.Height + 4);
        using var bg = new SolidBrush(Color.FromArgb(215, t.Panel));
        using var pen = new Pen(t.Border);
        g.FillRectangle(bg, box);
        g.DrawRectangle(pen, box);
        TextRenderer.DrawText(g, text, font, box, t.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !_disposed)
        {
            _disposed = true;
            _retryTimer.Stop();
            _retryTimer.Dispose();
            _tileCts.Cancel();
            _tileCts.Dispose();
            foreach (var bmp in _tileCache.Values) bmp.Dispose();
            _tileCache.Clear();
            _tileLru.Clear();
            _failedUntil.Clear();
            _failedOrder.Clear();
            _inFlight.Clear();
        }
        base.Dispose(disposing);
    }
}
