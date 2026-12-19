using System.Text.Json.Nodes;
using RadimHub.Archivist;

internal static partial class Program
{
    private static readonly (string Name, Action Run)[] MapGeoTests =
    [
        ("AR-06B: coordinate parsing accepts comma and dot, zero and negative, rejects invalid/NaN/Infinity/out-of-range", GeoParsingTests),
        ("AR-06B: Web Mercator round-trip and geodesic heading/destination across 0/360 and southern hemisphere", GeoProjectionAndGeodesicTests),
        ("AR-06B: view heading FOV (30-120) and range (0-5000) bounds and 180-degree flip", GeoHeadingBoundsTests),
        ("AR-06B: NativeCatalog SetLocationAndHeading preserves other metadata, location.label and unknown fields; restart persistence", GeoCatalogPersistenceTests),
        ("AR-06B: RecordDraft geo edit, clear, cancel leaves catalog untouched, save persists", GeoDraftTests),
        ("AR-06B: OsmMapTileService disk cache path hygiene and graceful offline fallback", GeoTileServiceCacheTests),
    ];

    private static void GeoParsingTests()
    {
        // Decimal dot & comma, zero & negative
        Check(GeoMath.TryParseLatitude("50.0875", out double lat1) && Math.Abs(lat1 - 50.0875) < 1e-9, "dot lat");
        Check(GeoMath.TryParseLatitude("50,0875", out double lat2) && Math.Abs(lat2 - 50.0875) < 1e-9, "comma lat");
        Check(GeoMath.TryParseLatitude("0", out double lat0) && lat0 == 0.0, "zero lat");
        Check(GeoMath.TryParseLongitude("0,0", out double lon0) && lon0 == 0.0, "zero lon");
        Check(GeoMath.TryParseLatitude("-33,8688", out double latS) && Math.Abs(latS - (-33.8688)) < 1e-9, "negative lat (Sydney)");
        Check(GeoMath.TryParseLongitude("-122.4194", out double lonW) && Math.Abs(lonW - (-122.4194)) < 1e-9, "negative lon (SF)");
        Check(GeoMath.TryParseLatitude("90", out double lat90) && lat90 == 90.0, "north pole");
        Check(GeoMath.TryParseLatitude("-90", out double latM90) && latM90 == -90.0, "south pole");
        Check(GeoMath.TryParseLongitude("180", out double lon180) && lon180 == 180.0, "antimeridian +180");
        Check(GeoMath.TryParseLongitude("-180", out double lonM180) && lonM180 == -180.0, "antimeridian -180");

        // Reject invalid, out-of-range, NaN, Infinity, whitespace
        foreach (string bad in new[] { "", "   ", "abc", "NaN", "Infinity", "-Infinity", "90.0001", "-90.1", "1 2", "50.08.75" })
            Check(!GeoMath.TryParseLatitude(bad, out _), $"must reject lat '{bad}'");
        foreach (string bad in new[] { "", "180.0001", "-180.1", "NaN", "Infinity", "14 42" })
            Check(!GeoMath.TryParseLongitude(bad, out _), $"must reject lon '{bad}'");
    }

    private static void GeoProjectionAndGeodesicTests()
    {
        // Web Mercator round-trip across hemispheres and prime meridian/equator
        foreach (var (lat, lon) in new[] { (50.0875, 14.4213), (0.0, 0.0), (-33.8688, 151.2093), (64.1466, -21.9426), (-54.8019, -68.3030) })
        {
            foreach (int z in new[] { 2, 7, 13, 17 })
            {
                var (wx, wy) = GeoMath.LatLonToWorldPixel(lat, lon, z);
                var (lat2, lon2) = GeoMath.WorldPixelToLatLon(wx, wy, z);
                Check(Math.Abs(lat - lat2) < 1e-5, $"lat round-trip z={z} ({lat} vs {lat2})");
                Check(Math.Abs(lon - lon2) < 1e-5, $"lon round-trip z={z} ({lon} vs {lon2})");
            }
        }

        // Geodesic destination + bearing + distance across 0/360 and high/southern latitudes
        foreach (var (lat, lon, heading, dist) in new[]
        {
            (50.0875, 14.4213, 0.0, 1000.0),
            (50.0875, 14.4213, 355.0, 800.0),
            (50.0875, 14.4213, 5.0, 800.0),
            (68.0, 18.0, 270.0, 2500.0),
            (-33.8688, 151.2093, 180.0, 1500.0),
            (-54.8019, -68.3030, 45.0, 3000.0),
            (0.0, 0.0, 90.0, 5000.0),
        })
        {
            var (dLat, dLon) = GeoMath.DestinationPoint(lat, lon, heading, dist);
            double gotDist = GeoMath.DistanceMeters(lat, lon, dLat, dLon);
            double gotBrng = GeoMath.BearingDegrees(lat, lon, dLat, dLon);
            Check(Math.Abs(gotDist - dist) < 2.0, $"distance mismatch: expected {dist}, got {gotDist}");
            double angleDiff = Math.Abs(((gotBrng - heading + 540.0) % 360.0) - 180.0);
            Check(angleDiff < 0.5, $"bearing mismatch for ({lat},{lon}) h={heading}: got {gotBrng}");
        }
    }

    private static void GeoHeadingBoundsTests()
    {
        Equal(0.0, GeoMath.NormalizeHeading(360.0), "360 -> 0");
        Equal(350.0, GeoMath.NormalizeHeading(-10.0), "-10 -> 350");
        Equal(180.0, GeoMath.FlipHeading(0.0), "flip 0 -> 180");
        Equal(0.0, GeoMath.FlipHeading(180.0), "flip 180 -> 0");
        Equal(175.0, GeoMath.FlipHeading(355.0), "flip 355 -> 175");
        Equal(185.0, GeoMath.FlipHeading(5.0), "flip 5 -> 185");

        Check(GeoMath.TryParseHeading("0", out double h0) && h0 == 0, "heading 0");
        Check(GeoMath.TryParseHeading("359,5", out double h359) && Math.Abs(h359 - 359.5) < 1e-9, "heading 359.5");
        Check(GeoMath.TryParseHeading("360", out double h360) && h360 == 0, "heading 360 normalizes to 0");
        Check(!GeoMath.TryParseHeading("-1", out _), "reject negative heading");
        Check(!GeoMath.TryParseHeading("360.1", out _), "reject > 360 heading");

        Check(GeoMath.TryParseFov("30", out double fMin) && fMin == 30, "fov 30");
        Check(GeoMath.TryParseFov("120", out double fMax) && fMax == 120, "fov 120");
        Check(!GeoMath.TryParseFov("29.9", out _), "reject fov < 30");
        Check(!GeoMath.TryParseFov("120.1", out _), "reject fov > 120");

        Check(GeoMath.TryParseRange("0", out double rMin) && rMin == 0, "range 0");
        Check(GeoMath.TryParseRange("5000", out double rMax) && rMax == 5000, "range 5000");
        Check(!GeoMath.TryParseRange("-1", out _), "reject range < 0");
        Check(!GeoMath.TryParseRange("5001", out _), "reject range > 5000");
    }

    private static void GeoCatalogPersistenceTests()
    {
        var store = new CatalogStore(At("store"));
        var open = store.CreateEmpty("GeoTest");

        // Add record with unknown field and location.label
        string id = "";
        open = store.Commit(open, c =>
        {
            var draft = RecordDraft.New();
            draft.SetText("title", "Praha – Staroměstské náměstí");
            draft.SetText("city", "Praha");
            draft.SetText("location.label", "Orloj");
            id = c.Add(draft, DateTimeOffset.UtcNow);
            // Attach custom unknown field to verify preservation
            var item = c.Items.Single(i => i.Id == id);
            item.Raw["customUnknownField"] = "keep-me-intact";
            ((JsonObject)item.Raw["location"]!)["customLocProp"] = 42;
        });

        // Set GPS (including polar lat > 85.05 to verify no silent Mercator clamping of stored data) and heading
        open = store.Commit(open, c => c.SetLocationAndHeading(id, new GeoEdit(87.5, -14.4213, 355.0, 90.0, 1200.0), DateTimeOffset.UtcNow));

        // Re-open from disk (simulated restart)
        var reopened = store.Open("GeoTest");
        var rec = reopened.Catalog.Items.Single(i => i.Id == id);
        Check(rec.Position is { } pos && Math.Abs(pos.Latitude - 87.5) < 1e-9 && Math.Abs(pos.Longitude - (-14.4213)) < 1e-9, "stored polar lat/lon preserved without Mercator clamping");
        Equal(355.0, rec.ViewHeading, "heading persisted");
        Equal(90.0, rec.ViewFov, "fov persisted");
        Equal(1200.0, rec.ViewRange, "range persisted");
        Equal("Orloj", StrictJson.Text(rec.Raw["location"]?["label"]), "location.label preserved");
        Equal("keep-me-intact", StrictJson.Text(rec.Raw["customUnknownField"]), "unknown root field preserved");
        Equal(42, (int)rec.Raw["location"]!["customLocProp"]!.GetValue<int>(), "unknown location property preserved");

        // Zero coordinates (0, 0) must NOT be treated as missing
        reopened = store.Commit(reopened, c => c.SetLocationAndHeading(id, new GeoEdit(0.0, 0.0, 0.0, 60.0, 0.0), DateTimeOffset.UtcNow));
        var recZero = store.Open("GeoTest").Catalog.Items.Single(i => i.Id == id);
        Check(recZero.Position is { Latitude: 0.0, Longitude: 0.0 }, "(0,0) preserved as valid GPS");
        Equal(0.0, recZero.ViewHeading, "heading 0 preserved");
        Equal(0.0, recZero.ViewRange, "range 0 preserved");
        var searchZero = new CatalogSearch(store.Open("GeoTest").Catalog);
        Check(searchZero.Find(id)!.HasGps, "CatalogSearch recognizes (0,0) as HasGps");
        Check(searchZero.Find(id)!.HasHeading, "CatalogSearch recognizes heading 0 as HasHeading");

        // Clear GPS also clears heading while preserving location.label
        reopened = store.Commit(reopened, c => c.SetLocationAndHeading(id, new GeoEdit(null, null, null, null, null), DateTimeOffset.UtcNow));
        var recCleared = store.Open("GeoTest").Catalog.Items.Single(i => i.Id == id);
        Check(recCleared.Position == null, "GPS cleared");
        Check(recCleared.ViewHeading == null && recCleared.ViewFov == null && recCleared.ViewRange == null, "heading cleared");
        Equal("Orloj", StrictJson.Text(recCleared.Raw["location"]?["label"]), "location.label still preserved after clearing GPS");
    }

    private static void GeoDraftTests()
    {
        var store = new CatalogStore(At("draftStore"));
        var open = store.CreateEmpty("DraftGeo");
        string id = "";
        open = store.Commit(open, c =>
        {
            var d = RecordDraft.New();
            d.SetText("title", "Brno");
            id = c.Add(d, DateTimeOffset.UtcNow);
        });

        // Edit in draft but do NOT commit (cancel) -> catalog untouched
        var item = open.Catalog.Items.Single(i => i.Id == id);
        var canceledDraft = RecordDraft.Edit(item);
        Check(canceledDraft.CanEditLocation, "can edit location");
        Check(!canceledDraft.IsDirty, "fresh draft not dirty");
        canceledDraft.SetLocation(49.1951, 16.6068);
        canceledDraft.SetViewHeading(120, 60, 800);
        Check(canceledDraft.IsDirty, "draft dirty after geo change");
        // Revert back to original (null) -> not dirty
        canceledDraft.SetLocation(null, null);
        canceledDraft.SetViewHeading(null, null, null);
        Check(!canceledDraft.IsDirty, "reverting geo back to original clears IsDirty");
        Check(store.Open("DraftGeo").Catalog.Items.Single(i => i.Id == id).Position == null, "canceled draft wrote nothing");

        // Edit and commit -> persisted
        var savedDraft = RecordDraft.Edit(item);
        savedDraft.SetLocation(49.1951, 16.6068);
        savedDraft.SetViewHeading(245, 75, 1500);
        store.Commit(open, c => c.Edit(savedDraft, DateTimeOffset.UtcNow));

        var after = store.Open("DraftGeo").Catalog.Items.Single(i => i.Id == id);
        Check(after.Position is { } p && Math.Abs(p.Latitude - 49.1951) < 1e-9 && Math.Abs(p.Longitude - 16.6068) < 1e-9, "saved draft GPS persisted");
        Equal(245.0, after.ViewHeading, "saved draft heading persisted");
        Equal(75.0, after.ViewFov, "saved draft fov persisted");
        Equal(1500.0, after.ViewRange, "saved draft range persisted");
    }

    private static void GeoTileServiceCacheTests()
    {
        Check(OsmMapTileService.AttributionText.Contains("OpenStreetMap", StringComparison.OrdinalIgnoreCase), "OSM attribution present");
        string cacheRoot = At("tileCache");
        using var svc = new OsmMapTileService(cacheRoot);
        // Out-of-bounds tile coordinates are rejected immediately without network call
        var invalidY = svc.GetTileAsync(7, 0, -1, CancellationToken.None).GetAwaiter().GetResult();
        Check(invalidY == null, "negative tile y rejected");
        var invalidZ = svc.GetTileAsync(99, 0, 0, CancellationToken.None).GetAwaiter().GetResult();
        Check(invalidZ == null, "out-of-range zoom rejected");

        // Pre-populated fresh disk cache with valid PNG signature (>=16 bytes) returns cached bytes without touching network
        string tileFile = Path.Combine(cacheRoot, "cache", "tiles", "7", "69", "43.png");
        Directory.CreateDirectory(Path.GetDirectoryName(tileFile)!);
        byte[] sample = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, 0x49, 0x48, 0x44, 0x52, 0, 0, 0, 1];
        File.WriteAllBytes(tileFile, sample);
        var cached = svc.GetTileAsync(7, 69, 43, CancellationToken.None).GetAwaiter().GetResult();
        Check(cached != null && cached.SequenceEqual(sample), "fresh disk cache hit returned exact bytes");
    }
}
