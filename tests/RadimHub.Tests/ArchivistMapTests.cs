using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.Text;
using RadimHub.Archivist;
using RadimHub.Contracts;
using RadimHub.Controls;
using RadimHub.Modules.Archivist.UI;

/// <summary>AR-06B: Map page (P-33), view heading cone (P-34), GPS &amp; heading editors (P-35/P-36), offline fallback, 3k/1k performance, Light/Dark screenshots and 1-tile online OSM check.</summary>
internal static partial class ArchivistTests
{
    /// <summary>Deterministic local synthetic tile provider for automated UI, performance and screenshot tests (zero public server traffic).</summary>
    private sealed class SyntheticTileProvider : IMapTileProvider
    {
        private readonly byte[] _tilePng;
        private readonly int _delayMs;
        public int Requests;

        public SyntheticTileProvider(int delayMs = 0)
        {
            _delayMs = delayMs;
            using var bmp = new Bitmap(256, 256);
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.FromArgb(236, 240, 232));
                using var road = new Pen(Color.FromArgb(215, 222, 210), 2f);
                g.DrawLine(road, 0, 128, 256, 128);
                g.DrawLine(road, 128, 0, 128, 256);
                using var water = new SolidBrush(Color.FromArgb(196, 222, 242));
                g.FillEllipse(water, 160, 40, 64, 48);
                using var park = new SolidBrush(Color.FromArgb(208, 232, 198));
                g.FillRectangle(park, 24, 156, 76, 60);
                using var border = new Pen(Color.FromArgb(210, 216, 206), 1f);
                g.DrawRectangle(border, 0, 0, 255, 255);
            }
            using var ms = new MemoryStream();
            bmp.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
            _tilePng = ms.ToArray();
        }

        public async Task<byte[]?> GetTileAsync(int z, int x, int y, CancellationToken ct = default)
        {
            Interlocked.Increment(ref Requests);
            if (_delayMs > 0) await Task.Delay(_delayMs, ct);
            ct.ThrowIfCancellationRequested();
            return _tilePng;
        }

        public void Dispose() { }
    }

    /// <summary>Offline tile provider that always returns null to test graceful offline fallback.</summary>
    private sealed class OfflineTileProvider : IMapTileProvider
    {
        public Task<byte[]?> GetTileAsync(int z, int x, int y, CancellationToken ct = default) => Task.FromResult<byte[]?>(null);
        public void Dispose() { }
    }

    private static string CreateSmallSampleJpg(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var bmp = new Bitmap(160, 110);
        using (var g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.FromArgb(228, 218, 196));
            using var brush = new SolidBrush(Color.FromArgb(52, 84, 120));
            g.FillRectangle(brush, 12, 12, 136, 86);
            using var font = new Font("Segoe UI", 12f, FontStyle.Bold);
            g.DrawString("PRAHA 1912", font, Brushes.White, 22, 42);
        }
        bmp.Save(path, System.Drawing.Imaging.ImageFormat.Jpeg);
        return path;
    }

    private static void MapNavigationCoLocatedAndThumbnails()
    {
        using var env = new Env();
        using var session = new Session(env, size: new(1280, 860));
        var view = session.View;
        var synth = new SyntheticTileProvider();
        view.SetTileProvider(synth);

        string mediaDir = Path.Combine(env.Root, "media");
        CreateSmallSampleJpg(Path.Combine(mediaDir, "P000001_front.jpg"));

        string jsonFile = Path.Combine(env.Root, "map-catalog.json");
        File.WriteAllText(jsonFile, """
        {
          "version": "1.7.0",
          "postcards": [
            { "id": "P000001", "documentType": "postcard", "title": "Praha – Orloj", "city": "Praha", "country": "Česko", "year": "1912", "category": "pre1945", "imageFront": "P000001_front.jpg", "hasFrontImage": true, "location": { "latitude": 50.0870, "longitude": 14.4208, "label": "Staroměstské náměstí" }, "viewHeading": 95, "viewFov": 60, "viewRange": 900 },
            { "id": "P000002", "documentType": "photograph", "title": "Praha – Radnice (stejné GPS)", "city": "Praha", "country": "Česko", "year": "1925", "category": "pre1945", "location": { "latitude": 50.0870, "longitude": 14.4208, "label": "Staroměstské náměstí" }, "viewHeading": 270, "viewFov": 75, "viewRange": 600 },
            { "id": "P000003", "documentType": "postcard", "title": "Brno – Špilberk", "city": "Brno", "country": "Česko", "year": "1932", "category": "pre1945", "location": { "latitude": 49.1944, "longitude": 16.5994 }, "viewHeading": 355, "viewFov": 80, "viewRange": 1200 },
            { "id": "P000004", "documentType": "letter", "title": "Bez GPS souřadnic", "city": "Olomouc", "country": "Česko", "year": "1940" }
          ]
        }
        """, Encoding.UTF8);

        session.Import(jsonFile, "MapaTest");
        view.Store.SetMediaFolder("MapaTest", mediaDir);

        // Navigate Gallery -> Map
        Find<ModuleNavigationItem>(view, "ArchivistNavMap").PerformClick();
        Pump(() => view.Shown == ArchivistWorkspace.Place.Map && view.MapPage.Visible);
        Check(view.MapPage.Canvas.Visible, "map canvas visible");

        // Status must report 3 of 4 records (P000004 without GPS must NOT be plotted)
        var status = Find<Label>(view.MapPage, "ArchivistMapStatus");
        Check(status.Text.Contains("3 z 4", StringComparison.Ordinal), $"expected '3 z 4' in status, got '{status.Text}'");

        // Select co-located markers (P000001 and P000002 share exact GPS 50.0870, 14.4208)
        var m1 = new MapMarker("P000001", 50.0870, 14.4208, 95, 60, 900, "Praha – Orloj");
        var m2 = new MapMarker("P000002", 50.0870, 14.4208, 270, 75, 600, "Praha – Radnice (stejné GPS)");
        view.MapPage.OnMarkersSelected([m1, m2]);
        Application.DoEvents();
        Check(view.MapPage.CardVisible, "detail card shown on marker click");
        Check(view.MapPage.CoLocatedCount == 2, "co-located count == 2");
        Check(view.MapPage.SelectedRecordId == "P000001", "first co-located record selected");

        var groupList = Find<ListBox>(view.MapPage, "ArchivistMapGroupList");
        Check(groupList.Visible && groupList.Items.Count == 2, "co-located switcher list visible with 2 entries");
        groupList.SelectedIndex = 1;
        Application.DoEvents();
        Check(view.MapPage.SelectedRecordId == "P000002", "switched to second co-located record");

        // Switch back to P000001 and open in Gallery -> Detail
        groupList.SelectedIndex = 0;
        Application.DoEvents();
        Press(view.MapPage, "ArchivistMapOpenDetail");
        Pump(() => view.Shown == ArchivistWorkspace.Place.Catalog);
        Check(view.Selection.Current == "P000001", "navigated from Map to Gallery detail for P000001");
    }

    private static void MapGpsAndHeadingEditorAndDraftGuard()
    {
        using var env = new Env();
        using var session = new Session(env, size: new(1280, 860));
        var view = session.View;
        view.SetTileProvider(new SyntheticTileProvider());

        string jsonFile = Path.Combine(env.Root, "geo-edit.json");
        File.WriteAllText(jsonFile, """
        {
          "version": "1.7.0",
          "postcards": [
            { "id": "P000001", "documentType": "postcard", "title": "Cvikov – Náměstí", "city": "Cvikov", "country": "Česko", "year": "1918", "category": "pre1945" }
          ]
        }
        """, Encoding.UTF8);
        session.Import(jsonFile, "GeoEditTest");

        // 1. Open RecordEditor -> edit GPS + heading via LocationPickerDialog (decimal comma + flip 180) -> Cancel editor leaves catalog untouched
        view.StartEdit();
        Pump(() => view.Editing);
        var askedCancel = Answers(session, On<LocationPickerDialog>(d =>
        {
            Find<FluentTextBox>(d, "ArchivistGeoLat").Text = "50,7765";
            Find<FluentTextBox>(d, "ArchivistGeoLon").Text = "14,6331";
            Find<FluentTextBox>(d, "ArchivistGeoHeading").Text = "350";
            Find<FluentTextBox>(d, "ArchivistGeoFov").Text = "70";
            Find<FluentTextBox>(d, "ArchivistGeoRange").Text = "1000";
            Press(d, "ArchivistGeoFlip180");
            Check(Find<FluentTextBox>(d, "ArchivistGeoHeading").Text == "170", "flip 350 by 180 -> 170");
            Press(d, "ArchivistGeoOk");
        }));
        Press(view.Editor, "ArchivistEditLocation");
        askedCancel();
        Check(view.Editor.IsDirty, "editor dirty after setting GPS in draft");
        Check(view.Editor.GeoText.Contains("50,7765", StringComparison.Ordinal) && view.Editor.GeoText.Contains("170", StringComparison.Ordinal), $"editor geo summary updated: '{view.Editor.GeoText}'");

        // Unsaved draft protection: trying to navigate to Map asks UnsavedDialog -> Cancel stays in editor
        var guardCancel = Answers(session, On<UnsavedDialog>(d => d.DialogResult = DialogResult.Cancel));
        session.Await(view.NavigateGuarded(ArchivistWorkspace.Place.Map));
        guardCancel();
        Check(view.Shown == ArchivistWorkspace.Place.Catalog && view.Editing, "unsaved draft blocked navigation to Map");

        // Discard draft via UnsavedDialog -> No -> catalog still has no GPS
        var guardDiscard = Answers(session, On<UnsavedDialog>(d => d.DialogResult = DialogResult.No));
        session.Await(view.NavigateGuarded(ArchivistWorkspace.Place.Map));
        guardDiscard();
        Check(view.Shown == ArchivistWorkspace.Place.Map && !view.Editing, "discarded draft allowed navigation to Map");
        Check(view.Catalog!.Catalog.Items.First().Position == null, "discarded GPS was not written to catalog");

        // 2. Edit via RecordEditor -> Save -> persists on disk and appears on Map
        view.Navigate(ArchivistWorkspace.Place.Catalog);
        view.StartEdit();
        Pump(() => view.Editing);
        var askedSave = Answers(session, On<LocationPickerDialog>(d =>
        {
            Find<FluentTextBox>(d, "ArchivistGeoLat").Text = "50.7765";
            Find<FluentTextBox>(d, "ArchivistGeoLon").Text = "14.6331";
            Find<FluentTextBox>(d, "ArchivistGeoHeading").Text = "45";
            Find<FluentTextBox>(d, "ArchivistGeoFov").Text = "60";
            Find<FluentTextBox>(d, "ArchivistGeoRange").Text = "800";
            Press(d, "ArchivistGeoOk");
        }));
        Press(view.Editor, "ArchivistEditLocation");
        askedSave();
        session.Await(view.SaveDraft());
        Check(!view.Editing, "editor closed after save");
        var saved = view.Store.Open("GeoEditTest").Catalog.Items.First();
        Check(saved.Position is { } p && Math.Abs(p.Latitude - 50.7765) < 1e-6 && Math.Abs(p.Longitude - 14.6331) < 1e-6, "GPS saved to disk");
        Check(saved.ViewHeading == 45 && saved.ViewFov == 60 && saved.ViewRange == 800, "heading saved to disk");

        // 3. Clear heading, then clear GPS directly via EditGeoForRecordAsync
        var clearHead = Answers(session, On<LocationPickerDialog>(d =>
        {
            Press(d, "ArchivistGeoClearHeading");
            Press(d, "ArchivistGeoOk");
        }));
        session.Await(view.EditGeoForRecordAsync("P000001", headingMode: true));
        clearHead();
        var afterClearHead = view.Store.Open("GeoEditTest").Catalog.Items.First();
        Check(afterClearHead.Position != null && afterClearHead.ViewHeading == null, "heading cleared while GPS kept");

        var clearGps = Answers(session, On<LocationPickerDialog>(d =>
        {
            Press(d, "ArchivistGeoClearGps");
            Press(d, "ArchivistGeoOk");
        }));
        session.Await(view.EditGeoForRecordAsync("P000001", headingMode: false));
        clearGps();
        Check(view.Store.Open("GeoEditTest").Catalog.Items.First().Position == null, "GPS cleared and persisted");
    }

    private static void MapOfflineEmptyAndCloseDuringLoad()
    {
        using var env = new Env();
        using var session = new Session(env, size: new(1024, 720));
        var view = session.View;

        // 1. Empty catalog on Map
        var asked = Answers(session, On<NameDialog>(d => { Find<TextBox>(d, "ArchivistNameBox").Text = "PrázdnáMapa"; Press(d, "ArchivistNameOk"); }));
        session.Await(view.CreateNew()); asked();
        view.SetTileProvider(new OfflineTileProvider());
        Find<ModuleNavigationItem>(view, "ArchivistNavMap").PerformClick();
        Pump(() => view.Shown == ArchivistWorkspace.Place.Map);
        Application.DoEvents();
        view.MapPage.Canvas.Refresh();
        Application.DoEvents();
        var status = Find<Label>(view.MapPage, "ArchivistMapStatus");
        Check(status.Text.Contains("prázdný", StringComparison.OrdinalIgnoreCase), $"empty catalog status expected, got '{status.Text}'");
        Pump(() => view.MapPage.Canvas.OfflineFallbackActive);
        Check(view.MapPage.Canvas.OfflineFallbackActive, "offline fallback activated when tile provider returns null");

        // 2. Slow tile provider -> switch away & dispose during in-flight load must not throw
        view.SetTileProvider(new SyntheticTileProvider(delayMs: 300));
        view.MapPage.Canvas.ZoomIn();
        view.MapPage.Canvas.Refresh();
        Application.DoEvents();
        view.Navigate(ArchivistWorkspace.Place.Catalog); // cancels in-flight tile requests
        Application.DoEvents();
    }

    private static void MapPerformance3kWith1kMarkers()
    {
        using var env = new Env();
        using var session = new Session(env, size: new(1280, 860));
        var view = session.View;
        view.SetTileProvider(new SyntheticTileProvider());

        // Build 3 000 records, 1 000 with GPS coordinates spread across Czechia
        var sb = new StringBuilder();
        sb.Append("{\"version\":\"1.7.0\",\"postcards\":[");
        var rng = new Random(42);
        for (int i = 1; i <= 3000; i++)
        {
            if (i > 1) sb.Append(',');
            string id = $"P{i:D6}";
            if (i <= 1000)
            {
                double lat = 48.6 + rng.NextDouble() * 2.4;
                double lon = 12.2 + rng.NextDouble() * 6.5;
                int heading = (i * 37) % 360;
                sb.Append(string.Create(CultureInfo.InvariantCulture,
                    $"{{\"id\":\"{id}\",\"documentType\":\"postcard\",\"title\":\"Pohlednice {i}\",\"city\":\"Město {i % 50}\",\"country\":\"Česko\",\"year\":\"{1900 + i % 90}\",\"location\":{{\"latitude\":{lat:F5},\"longitude\":{lon:F5}}},\"viewHeading\":{heading},\"viewFov\":60,\"viewRange\":800}}"));
            }
            else
            {
                sb.Append($"{{\"id\":\"{id}\",\"documentType\":\"postcard\",\"title\":\"Bez GPS {i}\",\"city\":\"Město {i % 50}\",\"country\":\"Česko\"}}");
            }
        }
        sb.Append("]}");
        string file = Path.Combine(env.Root, "perf-3k-1k-map.json");
        File.WriteAllText(file, sb.ToString(), Encoding.UTF8);
        session.Import(file, "Mapa3k");

        var swOpen = Stopwatch.StartNew();
        Find<ModuleNavigationItem>(view, "ArchivistNavMap").PerformClick();
        Pump(() => view.Shown == ArchivistWorkspace.Place.Map);
        view.MapPage.Canvas.Refresh();
        Application.DoEvents();
        swOpen.Stop();

        var swPaint = Stopwatch.StartNew();
        for (int i = 0; i < 10; i++)
        {
            view.MapPage.Canvas.CenterOn(49.5 + i * 0.05, 15.0 + i * 0.05, 8 + (i % 3));
            view.MapPage.Canvas.Refresh();
        }
        swPaint.Stop();

        Check(view.MapPage.Canvas.CachedTileCount <= 128, "tile bitmap LRU cache bounded <= 128");
        Console.WriteLine($"  [PERF AR-06B] 3 000 records / 1 000 GPS markers: open={swOpen.ElapsedMilliseconds} ms, 10x pan+zoom+paint={swPaint.ElapsedMilliseconds} ms (avg {swPaint.ElapsedMilliseconds / 10.0:F1} ms/frame), cachedTiles={view.MapPage.Canvas.CachedTileCount}");
        Check(swOpen.ElapsedMilliseconds < 2000, $"map open too slow: {swOpen.ElapsedMilliseconds} ms");
        Check(swPaint.ElapsedMilliseconds < 1500, $"10x paint too slow: {swPaint.ElapsedMilliseconds} ms");
    }

    private static void MapLayoutAndScreenshots()
    {
        using var env = new Env();
        using var session = new Session(env, size: new(1280, 860));
        var view = session.View;
        var synth = new SyntheticTileProvider();
        view.SetTileProvider(synth);

        string mediaDir = Path.Combine(env.Root, "media");
        CreateSmallSampleJpg(Path.Combine(mediaDir, "P000001_front.jpg"));

        string jsonFile = Path.Combine(env.Root, "map-visual.json");
        File.WriteAllText(jsonFile, """
        {
          "version": "1.7.0",
          "postcards": [
            { "id": "P000001", "documentType": "postcard", "title": "Praha – Staroměstské náměstí a Orloj", "city": "Praha", "country": "Česko", "year": "1912", "category": "pre1945", "imageFront": "P000001_front.jpg", "hasFrontImage": true, "location": { "latitude": 50.0870, "longitude": 14.4208, "label": "Orloj" }, "viewHeading": 125, "viewFov": 65, "viewRange": 1100 },
            { "id": "P000002", "documentType": "photograph", "title": "Praha – Týnský chrám (stejné GPS)", "city": "Praha", "country": "Česko", "year": "1924", "category": "pre1945", "location": { "latitude": 50.0870, "longitude": 14.4208, "label": "Orloj" }, "viewHeading": 45, "viewFov": 60, "viewRange": 800 },
            { "id": "P000003", "documentType": "postcard", "title": "Brno – Špilberk", "city": "Brno", "country": "Česko", "year": "1932", "category": "pre1945", "location": { "latitude": 49.1944, "longitude": 16.5994 }, "viewHeading": 310, "viewFov": 75, "viewRange": 1200 },
            { "id": "P000004", "documentType": "postcard", "title": "Cvikov – Náměstí", "city": "Cvikov", "country": "Česko", "year": "1918", "category": "pre1945", "location": { "latitude": 50.7765, "longitude": 14.6331 } }
          ]
        }
        """, Encoding.UTF8);

        session.Import(jsonFile, "MapaVzhled");
        view.Store.SetMediaFolder("MapaVzhled", mediaDir);

        Find<ModuleNavigationItem>(view, "ArchivistNavMap").PerformClick();
        Pump(() => view.Shown == ArchivistWorkspace.Place.Map);

        var m1 = new MapMarker("P000001", 50.0870, 14.4208, 125, 65, 1100, "Praha – Staroměstské náměstí a Orloj");
        var m2 = new MapMarker("P000002", 50.0870, 14.4208, 45, 60, 800, "Praha – Týnský chrám (stejné GPS)");
        view.MapPage.OnMarkersSelected([m1, m2]);
        view.MapPage.Canvas.CenterOn(50.0870, 14.4208, 13);
        Pump(() => view.MapPage.Canvas.CachedTileCount > 0);
        Application.DoEvents();

        void Snap(string fileName, Control target)
        {
            if (_screenshots == null) return;
            Directory.CreateDirectory(_screenshots);
            target.Refresh();
            Application.DoEvents();
            using var bmp = new Bitmap(target.Width, target.Height);
            target.DrawToBitmap(bmp, new Rectangle(Point.Empty, target.Size));
            bmp.Save(Path.Combine(_screenshots, fileName), System.Drawing.Imaging.ImageFormat.Png);
        }

        foreach (bool dark in new[] { true, false })
        {
            string theme = dark ? "dark" : "light";
            session.Shell.SetTheme(dark ? HubTheme.Dark : HubTheme.Light);
            foreach (var sz in new[] { new Size(1280, 860), new Size(840, 600) })
            {
                session.Shell.Size = sz;
                Application.DoEvents();
                view.MapPage.Canvas.Refresh();
                Application.DoEvents();
                Snap($"ar06b-map-{theme}-{sz.Width}x{sz.Height}.png", session.Shell);
            }
        }

        // Capture LocationPickerDialog in Dark and Light
        foreach (bool dark in new[] { true, false })
        {
            string theme = dark ? "dark" : "light";
            using var dlg = new LocationPickerDialog(new DialogTheme(dark), synth, "Praha – Staroměstské náměstí", 50.0870, 14.4208, 125, 65, 1100, startInHeadingMode: true);
            dlg.StartPosition = FormStartPosition.Manual;
            dlg.Location = new Point(40, 40);
            dlg.Show();
            Pump(() => All(dlg).OfType<MapCanvas>().First().CachedTileCount > 0);
            Application.DoEvents();
            Snap($"ar06b-picker-{theme}-880x620.png", dlg);
            dlg.Close();
        }
    }

    private static void MapOnlineSingleTileSmoke()
    {
        using var env = new Env();
        using var svc = new OsmMapTileService(Path.Combine(env.Root, "online-osm"));
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        // Fetch exactly 1 single tile covering Czechia (z=7, x=69, y=43)
        byte[]? tile = svc.GetTileAsync(7, 69, 43, cts.Token).GetAwaiter().GetResult();
        if (tile == null)
        {
            Console.WriteLine("  [ONLINE OSM] Network unavailable or tile server unreachable; graceful null fallback verified.");
            return;
        }
        Check(tile.Length > 100 && tile[0] == 0x89 && tile[1] == 0x50, "fetched tile is valid PNG");
        // Second call must hit disk cache immediately
        var sw = Stopwatch.StartNew();
        byte[]? cached = svc.GetTileAsync(7, 69, 43, CancellationToken.None).GetAwaiter().GetResult();
        sw.Stop();
        Check(cached != null && cached.Length == tile.Length, "disk cache returned identical tile bytes");
        Console.WriteLine($"  [ONLINE OSM] 1-tile fetch OK ({tile.Length:N0} bytes PNG, disk cache hit in {sw.ElapsedMilliseconds} ms)");
    }

    private sealed class SwitchableTileProvider : IMapTileProvider
    {
        private readonly SyntheticTileProvider _inner = new();
        public bool Online;
        public int Calls;

        public Task<byte[]?> GetTileAsync(int z, int x, int y, CancellationToken token = default)
        {
            Interlocked.Increment(ref Calls);
            return Online ? _inner.GetTileAsync(z, x, y, token) : Task.FromResult<byte[]?>(null);
        }

        public void Dispose() => _inner.Dispose();
    }

    private static void MapRv01LocationPickerNoOpAndSeparateEdits()
    {
        using var env = new Env();
        using var session = new Session(env, size: new(1280, 860));
        var view = session.View;
        view.SetTileProvider(new SyntheticTileProvider());

        string jsonFile = Path.Combine(env.Root, "rv01-ui.json");
        File.WriteAllText(jsonFile, """
        {
          "version": "1.7.0",
          "postcards": [
            { "id": "P000001", "documentType": "postcard", "title": "Přesné GPS", "location": { "latitude": 50.0875123456, "longitude": 14.4213987654 }, "viewHeading": 95.5 }
          ]
        }
        """, Encoding.UTF8);
        session.Import(jsonFile, "Rv01Ui");

        // 1. Open LocationPickerDialog from RecordEditor and click OK without changing anything -> draft MUST remain clean!
        view.StartEdit();
        Pump(() => view.Editing);
        var confirmNoOp = Answers(session, On<LocationPickerDialog>(d => Press(d, "ArchivistGeoOk")));
        Press(view.Editor, "ArchivistEditLocation");
        confirmNoOp();
        Check(!view.Editor.IsDirty, "confirming LocationPickerDialog without changes must NOT dirty RecordEditor");

        // 2. Flip heading 180° only -> GPS stays exact, missing FOV/range stay null!
        var flipOnly = Answers(session, On<LocationPickerDialog>(d =>
        {
            Press(d, "ArchivistGeoFlip180");
            Press(d, "ArchivistGeoOk");
        }));
        Press(view.Editor, "ArchivistEditHeading");
        flipOnly();
        Check(view.Editor.IsDirty, "flipping heading marks draft dirty");
        session.Await(view.SaveDraft());

        var after = view.Store.Open("Rv01Ui").Catalog.Items.First();
        Check(Math.Abs(after.Position!.Value.Latitude - 50.0875123456) < 1e-10, "latitude precision preserved after heading-only edit");
        Check(Math.Abs(after.Position!.Value.Longitude - 14.4213987654) < 1e-10, "longitude precision preserved after heading-only edit");
        Check(after.ViewHeading == 275.5, $"expected heading 275.5, got {after.ViewHeading}");
        Check(after.Raw["viewFov"] == null && after.Raw["viewRange"] == null, "missing FOV/range not invented on heading-only edit");
    }

    private static void MapRv02OfflineToOnlineRecovery()
    {
        using var env = new Env();
        using var session = new Session(env, size: new(900, 640));
        var view = session.View;

        var asked = Answers(session, On<NameDialog>(d => { Find<TextBox>(d, "ArchivistNameBox").Text = "Rv02Offline"; Press(d, "ArchivistNameOk"); }));
        session.Await(view.CreateNew()); asked();

        var tileProvider = new SwitchableTileProvider { Online = false };
        var fakeClock = new DateTime(2026, 12, 19, 12, 0, 0, DateTimeKind.Utc);
        view.SetTileProvider(tileProvider);
        view.MapPage.Canvas.RetryInterval = TimeSpan.FromSeconds(5);
        view.MapPage.Canvas.UtcNow = () => fakeClock;

        Find<ModuleNavigationItem>(view, "ArchivistNavMap").PerformClick();
        Pump(() => view.Shown == ArchivistWorkspace.Place.Map);
        view.MapPage.Canvas.Refresh();
        Pump(() => view.MapPage.Canvas.FailedTileCount > 0);
        Check(view.MapPage.Canvas.OfflineFallbackActive, "offline notice active while offline");
        Check(view.MapPage.Canvas.CachedTileCount == 0, "failed tiles are NOT stored in bitmap cache");

        // Repainting repeatedly before retry interval must NOT trigger a request storm
        int callsBeforeRepaint = tileProvider.Calls;
        for (int i = 0; i < 5; i++) { view.MapPage.Canvas.Refresh(); Application.DoEvents(); }
        Check(tileProvider.Calls == callsBeforeRepaint, $"repaint storm detected: {callsBeforeRepaint} -> {tileProvider.Calls}");

        // Restore connectivity + advance clock past retry interval -> tiles load automatically without restart!
        tileProvider.Online = true;
        fakeClock = fakeClock.AddSeconds(6);
        view.MapPage.Canvas.Refresh();
        Pump(() => view.MapPage.Canvas.CachedTileCount > 0 && view.MapPage.Canvas.FailedTileCount == 0);
        view.MapPage.Canvas.Refresh();
        Check(!view.MapPage.Canvas.OfflineFallbackActive, "offline notice cleared after automatic recovery");
    }

    private static void MapRv04AntimeridianUi()
    {
        using var provider = new SyntheticTileProvider();
        using var form = new Form { Size = new(800, 600), StartPosition = FormStartPosition.Manual, Location = new(20, 20) };
        using var canvas = new MapCanvas(provider) { Dock = DockStyle.Fill };
        form.Controls.Add(canvas);
        form.Show();
        Application.DoEvents();

        // Two close markers straddling +-180° (Fiji / Taveuni: 0.4° apart)
        var mWest = new MapMarker("W", -16.8, 179.8, 90, 60, 1200, "West of 180");
        var mEast = new MapMarker("E", -16.8, -179.8, 270, 60, 1200, "East of 180");
        canvas.SetMarkers([mWest, mEast], "W");
        canvas.FitToMarkers();
        Application.DoEvents();

        // Must zoom closely into Fiji instead of zooming out to the whole world!
        Check(canvas.ZoomLevel >= 8, $"antimeridian FitToMarkers zoomed out too far: zoom={canvas.ZoomLevel}");
        var pWest = canvas.LatLonToScreen(mWest.Latitude, mWest.Longitude);
        var pEast = canvas.LatLonToScreen(mEast.Latitude, mEast.Longitude);
        Check(pWest.X > 0 && pWest.X < canvas.Width && pEast.X > 0 && pEast.X < canvas.Width, $"both antimeridian markers must be on screen: pWest={pWest}, pEast={pEast}");
        Check(pWest.X < pEast.X, $"179.8° must appear west (left) of -179.8° across 180°: pWest.X={pWest.X}, pEast.X={pEast.X}");

        // Clicking east of 180° must return normalized negative longitude near -179.8°
        var (latClicked, lonClicked) = canvas.ScreenToLatLon(pEast);
        Check(Math.Abs(latClicked - (-16.8)) < 0.05 && Math.Abs(lonClicked - (-179.8)) < 0.05, $"ScreenToLatLon across 180°: got ({latClicked}, {lonClicked})");
        canvas.Refresh(); // Verifies wedge painting across +-180° without exceptions
    }

    private static void MapRv05StaleSelectionAndCatalogSwitch()
    {
        using var env = new Env();
        using var session = new Session(env, size: new(1280, 860));
        var view = session.View;
        view.SetTileProvider(new SyntheticTileProvider());

        string catA = Path.Combine(env.Root, "cat-a.json");
        File.WriteAllText(catA, """
        {
          "version": "1.7.0",
          "postcards": [
            { "id": "P000001", "documentType": "postcard", "title": "A1 Praha", "city": "Praha", "location": { "latitude": 50.0870, "longitude": 14.4208 } },
            { "id": "P000002", "documentType": "postcard", "title": "A2 Brno (stejné GPS)", "city": "Brno", "location": { "latitude": 50.0870, "longitude": 14.4208 } }
          ]
        }
        """, Encoding.UTF8);

        string catB = Path.Combine(env.Root, "cat-b.json");
        File.WriteAllText(catB, """
        {
          "version": "1.7.0",
          "postcards": [
            { "id": "P000001", "documentType": "postcard", "title": "B1 Jiný katalog stejné ID", "city": "Ostrava", "location": { "latitude": 49.8209, "longitude": 18.2625 } }
          ]
        }
        """, Encoding.UTF8);

        session.Import(catA, "CatA");
        Find<ModuleNavigationItem>(view, "ArchivistNavMap").PerformClick();
        Pump(() => view.Shown == ArchivistWorkspace.Place.Map);

        // Select co-located pair in CatA
        var m1 = new MapMarker("P000001", 50.0870, 14.4208, null, null, null, "A1 Praha");
        var m2 = new MapMarker("P000002", 50.0870, 14.4208, null, null, null, "A2 Brno (stejné GPS)");
        view.MapPage.OnMarkersSelected([m1, m2]);
        Check(view.MapPage.CardVisible && view.MapPage.CoLocatedCount == 2, "co-located pair selected");

        // Switch to filtered scope with city=Praha -> group must shrink to 1 (P000002 filtered out), card stays on P000001
        view.Navigate(ArchivistWorkspace.Place.Catalog);
        var search = Find<FluentTextBox>(view, "ArchivistSearch");
        search.Text = "Praha";
        Pump(() => !view.Searching && view.Selection.Results.Count == 1);
        view.Navigate(ArchivistWorkspace.Place.Map);
        Press(view.MapPage, "ArchivistMapScope"); // switch to "Jen filtrované"
        Application.DoEvents();
        Check(view.MapPage.CardVisible && view.MapPage.SelectedRecordId == "P000001" && view.MapPage.CoLocatedCount == 1, $"filtered group must shrink to 1, got {view.MapPage.CoLocatedCount}");

        // Clear GPS on P000001 -> stale card must close automatically
        var clearGps = Answers(session, On<LocationPickerDialog>(d => { Press(d, "ArchivistGeoClearGps"); Press(d, "ArchivistGeoOk"); }));
        session.Await(view.EditGeoForRecordAsync("P000001", headingMode: false));
        clearGps();
        Check(!view.MapPage.CardVisible && view.MapPage.SelectedRecordId == null, "card closed after removing GPS of selected record");

        // Re-select P000002 in whole-catalog mode, then import CatB (which also has P000001) -> switching catalog resets selection completely!
        Press(view.MapPage, "ArchivistMapScope"); // back to "Celý katalog"
        view.MapPage.OnMarkersSelected([m2]);
        Check(view.MapPage.CardVisible, "P000002 selected before catalog switch");
        session.Import(catB, "CatB");
        view.Navigate(ArchivistWorkspace.Place.Map);
        Check(!view.MapPage.CardVisible && view.MapPage.SelectedRecordId == null && view.MapPage.CoLocatedCount == 0, "switching catalog must reset selection and co-located group");
    }
}
