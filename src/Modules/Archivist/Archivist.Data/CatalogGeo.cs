using System.Globalization;
using System.Text.Json.Nodes;

namespace RadimHub.Archivist;

/// <summary>Web Mercator projection, geodesic bearing/wedge geometry, and strict Czech/invariant coordinate parsing for AR-06B.</summary>
public static class GeoMath
{
    public const int TileSize = 256;
    public const int MinZoom = 1, MaxZoom = 18;
    public const double MaxMercatorLat = 85.05112878;
    public const double EarthRadiusMeters = 6_371_000.0;
    public const double DefaultFovDegrees = 60.0;
    public const double DefaultRangeMeters = 800.0;
    public const double MinFovDegrees = 30.0, MaxFovDegrees = 120.0;
    public const double MinRangeMeters = 0.0, MaxRangeMeters = 5_000.0;

    /// <summary>Normalizes longitude to [-180, 180], wrapping cleanly across the antimeridian.</summary>
    public static double NormalizeLongitude(double lon)
    {
        double wrapped = ((lon + 180.0) % 360.0 + 360.0) % 360.0 - 180.0;
        return wrapped == -180.0 && lon > 0 ? 180.0 : wrapped;
    }

    public static (double X, double Y) LatLonToWorldPixel(double lat, double lon, int zoom)
    {
        double clampedLat = Math.Clamp(lat, -MaxMercatorLat, MaxMercatorLat);
        double normLon = NormalizeLongitude(lon);
        double sinLat = Math.Sin(clampedLat * Math.PI / 180.0);
        double mapSize = (double)TileSize * (1 << Math.Clamp(zoom, MinZoom, MaxZoom));
        double x = (normLon + 180.0) / 360.0 * mapSize;
        double y = (0.5 - Math.Log((1.0 + sinLat) / (1.0 - sinLat)) / (4.0 * Math.PI)) * mapSize;
        return (x, y);
    }

    public static (double Lat, double Lon) WorldPixelToLatLon(double wx, double wy, int zoom)
    {
        double mapSize = (double)TileSize * (1 << Math.Clamp(zoom, MinZoom, MaxZoom));
        double lon = NormalizeLongitude((wx / mapSize) * 360.0 - 180.0);
        double n = Math.PI - 2.0 * Math.PI * (wy / mapSize);
        double lat = Math.Clamp(180.0 / Math.PI * Math.Atan(0.5 * (Math.Exp(n) - Math.Exp(-n))), -MaxMercatorLat, MaxMercatorLat);
        return (lat, lon);
    }

    /// <summary>Normalizes any heading angle to [0, 360).</summary>
    public static double NormalizeHeading(double degrees)
    {
        double v = degrees % 360.0;
        return v < 0 ? v + 360.0 : v;
    }

    /// <summary>Flips a heading by 180 degrees, wrapping cleanly across 0/360.</summary>
    public static double FlipHeading(double degrees) => NormalizeHeading(degrees + 180.0);

    /// <summary>Computes destination (lat, lon) from origin along initial bearing (degrees CW from North) and distance (meters).</summary>
    public static (double Lat, double Lon) DestinationPoint(double latDeg, double lonDeg, double bearingDeg, double distanceMeters)
    {
        if (distanceMeters <= 0) return (latDeg, lonDeg);
        double d = distanceMeters / EarthRadiusMeters;
        double brng = NormalizeHeading(bearingDeg) * Math.PI / 180.0;
        double lat1 = latDeg * Math.PI / 180.0;
        double lon1 = lonDeg * Math.PI / 180.0;

        double lat2 = Math.Asin(Math.Sin(lat1) * Math.Cos(d) + Math.Cos(lat1) * Math.Sin(d) * Math.Cos(brng));
        double lon2 = lon1 + Math.Atan2(Math.Sin(brng) * Math.Sin(d) * Math.Cos(lat1), Math.Cos(d) - Math.Sin(lat1) * Math.Sin(lat2));
        double outLon = ((lon2 * 180.0 / Math.PI) + 540.0) % 360.0 - 180.0;
        return (Math.Clamp(lat2 * 180.0 / Math.PI, -90.0, 90.0), outLon);
    }

    /// <summary>Initial bearing in degrees [0, 360) from point 1 to point 2.</summary>
    public static double BearingDegrees(double lat1Deg, double lon1Deg, double lat2Deg, double lon2Deg)
    {
        double lat1 = lat1Deg * Math.PI / 180.0;
        double lat2 = lat2Deg * Math.PI / 180.0;
        double dLon = (lon2Deg - lon1Deg) * Math.PI / 180.0;
        double y = Math.Sin(dLon) * Math.Cos(lat2);
        double x = Math.Cos(lat1) * Math.Sin(lat2) - Math.Sin(lat1) * Math.Cos(lat2) * Math.Cos(dLon);
        return NormalizeHeading(Math.Atan2(y, x) * 180.0 / Math.PI);
    }

    /// <summary>Great-circle distance in meters between two WGS-84 points.</summary>
    public static double DistanceMeters(double lat1Deg, double lon1Deg, double lat2Deg, double lon2Deg)
    {
        double dLat = (lat2Deg - lat1Deg) * Math.PI / 180.0;
        double dLon = (lon2Deg - lon1Deg) * Math.PI / 180.0;
        double lat1 = lat1Deg * Math.PI / 180.0;
        double lat2 = lat2Deg * Math.PI / 180.0;
        double a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) + Math.Cos(lat1) * Math.Cos(lat2) * Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
        return 2.0 * EarthRadiusMeters * Math.Asin(Math.Min(1.0, Math.Sqrt(a)));
    }

    /// <summary>Parses a decimal number accepting both decimal comma and decimal dot, rejecting out-of-range and non-finite values.</summary>
    public static bool TryParseDecimal(string? text, double min, double max, out double value)
    {
        value = 0;
        if (string.IsNullOrWhiteSpace(text)) return false;
        string normalized = text.Trim().Replace(',', '.');
        if (!double.TryParse(normalized, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed))
            return false;
        if (!double.IsFinite(parsed) || parsed < min || parsed > max) return false;
        value = parsed;
        return true;
    }

    public static bool TryParseLatitude(string? text, out double lat) => TryParseDecimal(text, -90.0, 90.0, out lat);
    public static bool TryParseLongitude(string? text, out double lon) => TryParseDecimal(text, -180.0, 180.0, out lon);
    public static bool TryParseFov(string? text, out double fov) => TryParseDecimal(text, MinFovDegrees, MaxFovDegrees, out fov);
    public static bool TryParseRange(string? text, out double meters) => TryParseDecimal(text, MinRangeMeters, MaxRangeMeters, out meters);

    public static bool TryParseHeading(string? text, out double heading)
    {
        heading = 0;
        if (!TryParseDecimal(text, 0.0, 360.0, out double raw)) return false;
        heading = NormalizeHeading(raw);
        return true;
    }
}

/// <summary>Location and directional view cone edit payload with explicit per-field change tracking.</summary>
public sealed record GeoEdit(
    double? Latitude,
    double? Longitude,
    double? ViewHeading,
    double? ViewFov,
    double? ViewRange,
    bool LocationChanged = true,
    bool HeadingChanged = true,
    bool FovChanged = true,
    bool RangeChanged = true)
{
    public bool AnyChanged => LocationChanged || HeadingChanged || FovChanged || RangeChanged;
}

public sealed partial class NativeCatalog
{
    /// <summary>
    /// Updates only the explicitly changed GPS coordinates and/or view heading/FOV/range fields for one record,
    /// preserving original precision, missing optional fields, location.label, unknown properties, and refusing
    /// to overwrite unusual JSON shapes.
    /// </summary>
    public void SetLocationAndHeading(string recordId, GeoEdit edit, DateTimeOffset now)
    {
        if (!edit.AnyChanged) return;

        var record = Record(recordId);

        if (edit.LocationChanged)
        {
            if (edit.Latitude.HasValue != edit.Longitude.HasValue)
                throw new MigrationException("invalidGps", "Zeměpisná šířka i délka musejí být buď obě vyplněné, nebo obě prázdné.");
            if (edit.Latitude is { } lat && (!double.IsFinite(lat) || lat < -90.0 || lat > 90.0))
                throw new MigrationException("invalidGps", "Zeměpisná šířka musí být v rozsahu -90 až 90.");
            if (edit.Longitude is { } lon && (!double.IsFinite(lon) || lon < -180.0 || lon > 180.0))
                throw new MigrationException("invalidGps", "Zeměpisná délka musí být v rozsahu -180 až 180.");
            if (StrictJson.Kind(record["location"]) is not (System.Text.Json.JsonValueKind.Null or System.Text.Json.JsonValueKind.Object))
                throw new MigrationException("unusualLocation", "Uložená poloha má neobvyklou podobu a nelze ji bezpečně přepsat.");
            if (record["location"] is JsonObject checkLoc
                && (StrictJson.Kind(checkLoc["latitude"]) is System.Text.Json.JsonValueKind.Object or System.Text.Json.JsonValueKind.Array
                    || StrictJson.Kind(checkLoc["longitude"]) is System.Text.Json.JsonValueKind.Object or System.Text.Json.JsonValueKind.Array))
                throw new MigrationException("unusualLocation", "Uložené souřadnice mají neobvyklou podobu a nelze je bezpečně přepsat.");
        }

        if (edit.HeadingChanged)
        {
            if (edit.ViewHeading is { } h && !double.IsFinite(h))
                throw new MigrationException("invalidHeading", "Azimut musí být platné číslo.");
            if (StrictJson.Kind(record["viewHeading"]) is System.Text.Json.JsonValueKind.Object or System.Text.Json.JsonValueKind.Array)
                throw new MigrationException("unusualHeading", "Uložený směr pohledu má neobvyklou podobu a nelze jej bezpečně přepsat.");
        }
        if (edit.FovChanged)
        {
            if (edit.ViewFov is { } fov && (!double.IsFinite(fov) || fov < GeoMath.MinFovDegrees || fov > GeoMath.MaxFovDegrees))
                throw new MigrationException("invalidHeading", "Úhel záběru musí být v rozsahu 30 až 120 stupňů.");
            if (StrictJson.Kind(record["viewFov"]) is System.Text.Json.JsonValueKind.Object or System.Text.Json.JsonValueKind.Array)
                throw new MigrationException("unusualHeading", "Uložený úhel záběru má neobvyklou podobu a nelze jej bezpečně přepsat.");
        }
        if (edit.RangeChanged)
        {
            if (edit.ViewRange is { } range && (!double.IsFinite(range) || range < GeoMath.MinRangeMeters || range > GeoMath.MaxRangeMeters))
                throw new MigrationException("invalidHeading", "Dosah směru musí být v rozsahu 0 až 5 000 metrů.");
            if (StrictJson.Kind(record["viewRange"]) is System.Text.Json.JsonValueKind.Object or System.Text.Json.JsonValueKind.Array)
                throw new MigrationException("unusualHeading", "Uložený dosah směru má neobvyklou podobu a nelze jej bezpečně přepsat.");
        }

        if (edit.LocationChanged)
        {
            if (edit.Latitude is { } newLat && edit.Longitude is { } newLon)
            {
                if (record["location"] is not JsonObject loc)
                    record["location"] = loc = new JsonObject();
                loc["latitude"] = newLat;
                loc["longitude"] = newLon;
            }
            else if (record["location"] is JsonObject existingLoc)
            {
                existingLoc.Remove("latitude");
                existingLoc.Remove("longitude");
            }
        }

        if (edit.HeadingChanged)
        {
            if (edit.ViewHeading is { } h)
                record["viewHeading"] = GeoMath.NormalizeHeading(h);
            else
            {
                record.Remove("viewHeading");
                if (edit.FovChanged || edit.ViewFov == null) record.Remove("viewFov");
                if (edit.RangeChanged || edit.ViewRange == null) record.Remove("viewRange");
            }
        }

        if (edit.FovChanged && (!edit.HeadingChanged || edit.ViewHeading != null))
        {
            if (edit.ViewFov is { } f) record["viewFov"] = f;
            else record.Remove("viewFov");
        }

        if (edit.RangeChanged && (!edit.HeadingChanged || edit.ViewHeading != null))
        {
            if (edit.ViewRange is { } r) record["viewRange"] = r;
            else record.Remove("viewRange");
        }

        Touch(record, now);
    }
}
