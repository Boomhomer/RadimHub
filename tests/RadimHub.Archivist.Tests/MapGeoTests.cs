using System.Net;
using System.Net.Http.Headers;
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
        ("AR06B-RV-01: no-op edit, separate GPS/heading edits, missing FOV/range, full precision, polar coords and unusual location shape", GeoRv01IntegrityTests),
        ("AR06B-RV-03: OsmMapTileService Cache-Control, Expires, ETag/Last-Modified 304 revalidation, no-store and corrupt cache regeneration", GeoRv03HttpCacheTests),
        ("AR06B-RV-03: a tile with a valid PNG header and damaged content is purged with its metadata, replaced, cached and never asked for in a loop", GeoRv03CorruptContentTests),
        ("AR06B-RV-04: antimeridian longitude normalization and WorldPixelToLatLon across repeated worlds", GeoRv04AntimeridianDataTests),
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
        byte[] sample = TilePng("#e0e8d8");
        File.WriteAllBytes(tileFile, sample);
        var cached = svc.GetTileAsync(7, 69, 43, CancellationToken.None).GetAwaiter().GetResult();
        Check(cached != null && cached.SequenceEqual(sample), "fresh disk cache hit returned exact bytes");
    }

    private static void GeoRv01IntegrityTests()
    {
        var store = new CatalogStore(At("rv01"));
        var open = store.CreateEmpty("Rv01");
        string id = "", unusualId = "";
        const double highPrecLat = 50.087512345678;
        const double highPrecLon = 14.421398765432;
        open = store.Commit(open, c =>
        {
            var d = RecordDraft.New();
            d.SetText("title", "Precise");
            id = c.Add(d, DateTimeOffset.UtcNow);
            var item = c.Items.Single(i => i.Id == id);
            item.Raw["location"] = new JsonObject { ["latitude"] = highPrecLat, ["longitude"] = highPrecLon, ["label"] = "Orloj" };
            item.Raw["viewHeading"] = 123.45;
            // Intentionally leave viewFov and viewRange missing!

            var d2 = RecordDraft.New();
            d2.SetText("title", "UnusualLocation");
            unusualId = c.Add(d2, DateTimeOffset.UtcNow);
            c.Items.Single(i => i.Id == unusualId).Raw["location"] = "legacy-string-location";
        });

        // 1. No-op GeoEdit does not touch catalog or dirty RecordDraft
        var recBefore = open.Catalog.Items.Single(i => i.Id == id);
        var draftNoOp = RecordDraft.Edit(recBefore);
        draftNoOp.ApplyGeo(new GeoEdit(highPrecLat, highPrecLon, 123.45, null, null, false, false, false, false));
        Check(!draftNoOp.IsDirty, "no-op ApplyGeo must not mark draft dirty");

        // 2. Changing ONLY heading must NOT round GPS or invent missing FOV/range
        open = store.Commit(open, c => c.SetLocationAndHeading(id,
            new GeoEdit(highPrecLat, highPrecLon, 200.25, null, null, LocationChanged: false, HeadingChanged: true, FovChanged: false, RangeChanged: false),
            DateTimeOffset.UtcNow));
        var afterHead = store.Open("Rv01").Catalog.Items.Single(i => i.Id == id);
        Equal(highPrecLat, afterHead.Position!.Value.Latitude, "GPS latitude precision preserved when only heading changed");
        Equal(highPrecLon, afterHead.Position!.Value.Longitude, "GPS longitude precision preserved when only heading changed");
        Equal(200.25, afterHead.ViewHeading, "heading updated without rounding");
        Check(afterHead.Raw["viewFov"] == null, "missing viewFov not invented");
        Check(afterHead.Raw["viewRange"] == null, "missing viewRange not invented");

        // 3. Changing ONLY GPS must NOT touch heading/FOV/range
        open = store.Commit(open, c => c.SetLocationAndHeading(id,
            new GeoEdit(-89.123456789, 179.987654321, null, null, null, LocationChanged: true, HeadingChanged: false, FovChanged: false, RangeChanged: false),
            DateTimeOffset.UtcNow));
        var afterGps = store.Open("Rv01").Catalog.Items.Single(i => i.Id == id);
        Equal(-89.123456789, afterGps.Position!.Value.Latitude, "polar latitude precision preserved");
        Equal(179.987654321, afterGps.Position!.Value.Longitude, "antimeridian longitude precision preserved");
        Equal(200.25, afterGps.ViewHeading, "heading preserved when only GPS changed");

        // 4. Unusual location shape is refused by NativeCatalog and marked non-editable in RecordDraft
        var unusualRec = store.Open("Rv01").Catalog.Items.Single(i => i.Id == unusualId);
        Check(!RecordDraft.Edit(unusualRec).CanEditLocation, "string location must have CanEditLocation == false");
        Refused("unusualLocation", () => store.Commit(open, c => c.SetLocationAndHeading(unusualId,
            new GeoEdit(50, 14, null, null, null, LocationChanged: true, HeadingChanged: false, FovChanged: false, RangeChanged: false),
            DateTimeOffset.UtcNow)));
        Equal("legacy-string-location", StrictJson.Text(store.Open("Rv01").Catalog.Items.Single(i => i.Id == unusualId).Raw["location"]), "unusual location remained untouched");
    }

    private sealed class MockHttpHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(responder(request));
    }

    private static void GeoRv03HttpCacheTests()
    {
        byte[] png1 = TilePng("#e0e8d8"), png2 = TilePng("#c4def2");
        var now = new DateTimeOffset(2026, 12, 19, 12, 0, 0, TimeSpan.Zero);
        int requests = 0;
        bool sawIfNoneMatch = false, sawIfModSince = false;
        Func<HttpRequestMessage, HttpResponseMessage> responder = _ => throw new InvalidOperationException();

        string root = At("rv03-http");
        using var handler = new MockHttpHandler(req => { requests++; return responder(req); });
        using var svc = new OsmMapTileService(root, handler: handler, clock: () => now);

        // 1. max-age=60 + ETag + Last-Modified -> fresh for 60s, then conditional 304 refreshes cache
        var lastMod = new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);
        responder = _ =>
        {
            var r = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(png1) };
            r.Headers.CacheControl = new CacheControlHeaderValue { MaxAge = TimeSpan.FromSeconds(60) };
            r.Headers.ETag = new EntityTagHeaderValue("\"v1\"");
            r.Content.Headers.LastModified = lastMod;
            return r;
        };
        var t1 = svc.GetTileAsync(7, 69, 43).GetAwaiter().GetResult();
        Check(t1 != null && t1.SequenceEqual(png1), "initial 200 fetch");
        Equal(1, requests, "1 HTTP request");

        // Within max-age (t + 30s) -> served from disk without HTTP
        now = now.AddSeconds(30);
        var t2 = svc.GetTileAsync(7, 69, 43).GetAwaiter().GetResult();
        Check(t2 != null && t2.SequenceEqual(png1), "served fresh from disk");
        Equal(1, requests, "no HTTP request while fresh");

        // Past max-age (t + 90s) -> sends If-None-Match + If-Modified-Since -> 304 Not Modified extends cache
        now = now.AddSeconds(60);
        responder = req =>
        {
            sawIfNoneMatch = req.Headers.IfNoneMatch.Any(e => e.Tag == "\"v1\"");
            sawIfModSince = req.Headers.IfModifiedSince == lastMod;
            var r = new HttpResponseMessage(HttpStatusCode.NotModified);
            r.Headers.CacheControl = new CacheControlHeaderValue { MaxAge = TimeSpan.FromSeconds(120) };
            return r;
        };
        var t3 = svc.GetTileAsync(7, 69, 43).GetAwaiter().GetResult();
        Check(t3 != null && t3.SequenceEqual(png1), "304 returned cached bytes");
        Check(sawIfNoneMatch && sawIfModSince, "conditional headers sent on revalidation");
        Equal(2, requests, "2nd HTTP request for 304 revalidation");

        // Fresh again for 120s after 304 -> no HTTP
        now = now.AddSeconds(60);
        var t4 = svc.GetTileAsync(7, 69, 43).GetAwaiter().GetResult();
        Check(t4 != null && t4.SequenceEqual(png1), "still fresh after 304 extension");
        Equal(2, requests, "no HTTP request after 304 refresh");

        // 2. Corrupt cached tile is purged and regenerated from server
        string tileFile = Path.Combine(root, "cache", "tiles", "7", "69", "43.png");
        File.WriteAllBytes(tileFile, [1, 2, 3, 4, 5, 6, 7, 8]); // corrupt bytes
        responder = _ =>
        {
            var r = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(png2) };
            r.Content.Headers.Expires = now.AddHours(2);
            return r;
        };
        var t5 = svc.GetTileAsync(7, 69, 43).GetAwaiter().GetResult();
        Check(t5 != null && t5.SequenceEqual(png2), "corrupt tile regenerated from server");
        Equal(3, requests, "3rd HTTP request regenerated corrupt tile");

        // 3. Cache-Control: no-store must not persist tile on disk
        responder = _ =>
        {
            var r = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(png1) };
            r.Headers.CacheControl = new CacheControlHeaderValue { NoStore = true };
            return r;
        };
        var t6 = svc.GetTileAsync(7, 70, 43).GetAwaiter().GetResult();
        Check(t6 != null && t6.SequenceEqual(png1), "no-store tile returned");
        Check(!File.Exists(Path.Combine(root, "cache", "tiles", "7", "70", "43.png")), "no-store tile not written to disk");
    }

    private static byte[] TilePng(string color)
    {
        using var image = new ImageMagick.MagickImage(new ImageMagick.MagickColor(color), 256, 256);
        image.Draw(new ImageMagick.Drawing.Drawables().FillColor(ImageMagick.MagickColors.SteelBlue).Ellipse(128, 128, 60, 40, 0, 360).Line(0, 30, 255, 220));
        image.Format = ImageMagick.MagickFormat.Png24;
        return image.ToByteArray();
    }

    /// <summary>The header stays valid, the image data do not: each way is one that a header check cannot see.</summary>
    private static (string Name, byte[] Bytes)[] DamagedTiles(byte[] png)
    {
        int data = png.AsSpan().IndexOf("IDAT"u8) + 4;
        byte[] garbage = [.. png], flipped = [.. png];
        for (int i = data; i < png.Length - 16; i++) garbage[i] = (byte)(i * 31);
        flipped[data + (png.Length - data) / 2] ^= 0x5A;
        return [("garbage", garbage), ("one changed byte", flipped), ("truncated", png[..(data + (png.Length - data) / 2)]), ("header only", png[..33])];
    }

    private static void GeoRv03CorruptContentTests()
    {
        byte[] good = TilePng("#e0e8d8"), fresh = TilePng("#c4def2");
        var now = new DateTimeOffset(2026, 12, 20, 12, 0, 0, TimeSpan.Zero);
        int requests = 0;
        bool conditional = false;
        byte[] served = fresh;
        using var handler = new MockHttpHandler(req =>
        {
            Interlocked.Increment(ref requests);
            conditional |= req.Headers.IfNoneMatch.Count > 0 || req.Headers.IfModifiedSince != null;
            var r = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(served) };
            r.Headers.CacheControl = new CacheControlHeaderValue { MaxAge = TimeSpan.FromHours(1) };
            r.Headers.ETag = new EntityTagHeaderValue("\"new\"");
            return r;
        });
        string root = At("rv03-content");
        using var svc = new OsmMapTileService(root, handler: handler, clock: () => now);
        byte[]? Get(int x) => svc.GetTileAsync(7, x, 43).GetAwaiter().GetResult();
        string FileOf(int x) => Path.Combine(root, "cache", "tiles", "7", x.ToString(), "43.png");

        // 1. A damaged tile in the cache that its metadata call fresh for another month.
        int at = 60;
        foreach (var (name, bytes) in DamagedTiles(good))
        {
            string file = FileOf(++at), meta = file + ".meta.json";
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllBytes(file, bytes);
            File.WriteAllText(meta, $$"""{"ExpiresUtc":"{{now.AddDays(30):O}}","ETag":"\"old\"","LastModifiedUtc":null}""");
            requests = 0; conditional = false; served = fresh;
            Check(Get(at) is { } replaced && replaced.SequenceEqual(fresh), name + ": valid replacement");
            Equal(1, requests, name + ": one request");
            Check(!conditional, name + ": a purged tile must not be revalidated by its old metadata");
            Check(File.ReadAllBytes(file).SequenceEqual(fresh) && File.ReadAllText(meta).Contains("new", StringComparison.Ordinal), name + ": the cache holds the replacement and its metadata");
            Check(Get(at) is { } again && again.SequenceEqual(fresh), name + ": read back");
            Equal(1, requests, name + ": the second read comes from the cache");
        }

        // 2. Offline, the damaged tile and its metadata are gone and nothing is shown instead of it.
        using (var offline = new MockHttpHandler(_ => throw new HttpRequestException("offline")))
        using (var alone = new OsmMapTileService(root, handler: offline, clock: () => now))
        {
            string file = FileOf(80);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllBytes(file, DamagedTiles(good)[0].Bytes);
            File.WriteAllText(file + ".meta.json", $$"""{"ExpiresUtc":"{{now.AddDays(30):O}}","ETag":null,"LastModifiedUtc":null}""");
            Check(alone.GetTileAsync(7, 80, 43).GetAwaiter().GetResult() == null, "offline: no damaged tile");
            Check(!File.Exists(file) && !File.Exists(file + ".meta.json"), "offline: the tile and its metadata are removed");
        }

        // 3. A server that sends a damaged tile is not asked in a loop; the pause grows and ends with a valid tile.
        requests = 0; served = DamagedTiles(good)[0].Bytes;
        for (int i = 0; i < 20; i++) Check(Get(90) == null, "a damaged answer is not shown");
        Equal(1, requests, "one request, then a pause");
        Check(!File.Exists(FileOf(90)), "a damaged answer is not stored");
        now = now.AddSeconds(61);
        for (int i = 0; i < 20; i++) Get(90);
        Equal(2, requests, "one attempt after the pause");
        now = now.AddSeconds(61); Get(90);
        Equal(2, requests, "the second pause is longer");
        now = now.AddSeconds(61); served = fresh;
        Check(Get(90) is { } healed && healed.SequenceEqual(fresh), "the tile recovers");
        Get(90);
        Equal(3, requests, "and is then read from the cache");

        // 4. Many at once keep the limit of two downloads.
        int running = 0, most = 0;
        using var slow = new MockHttpHandler(_ =>
        {
            int now2 = Interlocked.Increment(ref running);
            lock (handler) most = Math.Max(most, now2);
            Thread.Sleep(15);
            Interlocked.Decrement(ref running);
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(fresh) };
        });
        using var busy = new OsmMapTileService(At("rv03-busy"), handler: slow, clock: () => now);
        Check(Task.WhenAll(Enumerable.Range(0, 12).Select(i => busy.GetTileAsync(7, i, 20))).GetAwaiter().GetResult().All(t => t != null), "all tiles arrive");
        Check(most is 1 or 2, "at most two downloads at once, got " + most);
    }

    private static void GeoRv04AntimeridianDataTests()
    {
        Equal(-179.5, Math.Round(GeoMath.NormalizeLongitude(180.5), 6), "+180.5 wraps to -179.5");
        Equal(179.5, Math.Round(GeoMath.NormalizeLongitude(-180.5), 6), "-180.5 wraps to +179.5");
        Equal(180.0, GeoMath.NormalizeLongitude(180.0), "+180 stays +180");
        Equal(-180.0, GeoMath.NormalizeLongitude(-180.0), "-180 stays -180");

        // WorldPixelToLatLon on horizontally repeated world (+mapSize and -mapSize) must wrap cleanly instead of clamping
        int z = 5;
        double mapSize = GeoMath.TileSize * (1 << z);
        var (wx, wy) = GeoMath.LatLonToWorldPixel(10.0, 179.0, z);
        var (latRight, lonRight) = GeoMath.WorldPixelToLatLon(wx + (2.0 / 360.0) * mapSize, wy, z);
        Check(Math.Abs(latRight - 10.0) < 1e-4 && Math.Abs(lonRight - (-179.0)) < 1e-4, $"wrapping east across +180 expected -179, got {lonRight}");
        var (wxW, wyW) = GeoMath.LatLonToWorldPixel(-16.5, -179.0, z);
        var (latLeft, lonLeft) = GeoMath.WorldPixelToLatLon(wxW - (2.0 / 360.0) * mapSize, wyW, z);
        Check(Math.Abs(latLeft - (-16.5)) < 1e-4 && Math.Abs(lonLeft - 179.0) < 1e-4, $"wrapping west across -180 expected +179, got {lonLeft}");
    }
}
