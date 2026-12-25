using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text.Json.Serialization;
using SkiaSharp;

namespace RadimHub.Mastermind;

internal enum IconCategory
{
    Status,
    Priority,
    Ideas,
    Planning,
    Technology,
    Organization
}

internal sealed record BuiltInIcon(string Id, string Name, IconCategory Category, string Keywords);

internal sealed record CustomIconRef(string Sha256, string Name, int Width, int Height)
{
    internal const int MaxBytes = 256 * 1024;
    internal const int MaxDimension = 512;
    internal const int MaxNameLength = 80;

    [JsonIgnore]
    public byte[]? Bytes { get; init; }

    [JsonIgnore]
    public bool Valid => AttachmentRules.IsValidSha256(Sha256)
        && !string.IsNullOrWhiteSpace(Name) && Name.Length <= MaxNameLength
        && Name == Name.Trim() && !Name.Any(char.IsControl)
        && Width is >= 1 and <= MaxDimension && Height is >= 1 and <= MaxDimension;

    public bool Equals(CustomIconRef? other)
    {
        if (ReferenceEquals(this, other)) return true;
        if (other is null) return false;
        return Sha256 == other.Sha256 && Name == other.Name && Width == other.Width && Height == other.Height;
    }

    public override int GetHashCode() => HashCode.Combine(Sha256, Name, Width, Height);
}

internal sealed record NodeIcon(string? BuiltInId = null, CustomIconRef? Custom = null)
{
    [JsonIgnore]
    public bool Valid => (BuiltInId != null) ^ (Custom != null)
        && (BuiltInId == null || IconLibrary.IsBuiltIn(BuiltInId))
        && (Custom == null || Custom.Valid);

    [JsonIgnore]
    public string AccessibleLabel => BuiltInId != null
        ? IconLibrary.FindBuiltIn(BuiltInId)?.Name ?? BuiltInId
        : Custom?.Name ?? "";

    [JsonIgnore]
    public string FavoriteKey => BuiltInId != null ? "builtin:" + BuiltInId : Custom != null ? "custom:" + Custom.Sha256 : "";

    public static NodeIcon FromBuiltIn(string id) => new(BuiltInId: id);
    public static NodeIcon FromCustom(CustomIconRef custom) => new(Custom: custom);
}

internal sealed record LibraryIconEntry(string Sha256, string Name, int Width, int Height)
{
    [JsonIgnore]
    public bool Valid => AttachmentRules.IsValidSha256(Sha256)
        && !string.IsNullOrWhiteSpace(Name) && Name.Length <= CustomIconRef.MaxNameLength
        && Name == Name.Trim() && !Name.Any(char.IsControl)
        && Width is >= 1 and <= CustomIconRef.MaxDimension && Height is >= 1 and <= CustomIconRef.MaxDimension;

    public CustomIconRef ToRef(byte[] bytes) => new(Sha256, Name, Width, Height) { Bytes = bytes };
}

internal static class IconLibrary
{
    private static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    private static readonly ConcurrentDictionary<string, SKImage> ImageCache = new(StringComparer.Ordinal);

    public static string CategoryName(IconCategory category) => category switch
    {
        IconCategory.Status => "Stav",
        IconCategory.Priority => "Priority",
        IconCategory.Ideas => "Myšlenky",
        IconCategory.Planning => "Plánování",
        IconCategory.Technology => "Technologie",
        IconCategory.Organization => "Organizace",
        _ => "Ostatní"
    };

    public static readonly BuiltInIcon[] BuiltIn =
    [
        // Stav (8)
        new("status-check", "Hotovo", IconCategory.Status, "ok splneno hotovo fajfka"),
        new("status-cross", "Zamítnuto", IconCategory.Status, "chyba zruseno krizek stop"),
        new("status-progress", "Rozpracováno", IconCategory.Status, "prubeh proces bezi"),
        new("status-pause", "Pozastaveno", IconCategory.Status, "pauza cekani stop"),
        new("status-warning", "Varování", IconCategory.Status, "riziko pozor vykricnik"),
        new("status-info", "Informace", IconCategory.Status, "info detail napoveda"),
        new("status-question", "Otázka", IconCategory.Status, "dotaz otaznik nejiste"),
        new("status-lock", "Uzamčeno", IconCategory.Status, "zamek bezpecnost uzavreno"),

        // Priority (8)
        new("prio-star", "Hvězda", IconCategory.Priority, "oblibene dulezite top"),
        new("prio-flag", "Vlajka", IconCategory.Priority, "milnik oznaceni cil"),
        new("prio-fire", "Urgentní", IconCategory.Priority, "ohen hori kriticke"),
        new("prio-bolt", "Rychlá akce", IconCategory.Priority, "blesk okamzite energie"),
        new("prio-up", "Vysoká priorita", IconCategory.Priority, "nahoru zvysit"),
        new("prio-down", "Nízká priorita", IconCategory.Priority, "dolu snizit"),
        new("prio-shield", "Ochrana", IconCategory.Priority, "stit obrana pojistka"),
        new("prio-crown", "Klíčové", IconCategory.Priority, "koruna hlavni klicove"),

        // Myšlenky (8)
        new("idea-bulb", "Nápad", IconCategory.Ideas, "zarovka myslenka inspirace"),
        new("idea-heart", "Oblíbené", IconCategory.Ideas, "srdce laska libi"),
        new("idea-target", "Cíl", IconCategory.Ideas, "terc zamer fokus"),
        new("idea-compass", "Směr", IconCategory.Ideas, "kompas strategie orientace"),
        new("idea-spark", "Inovace", IconCategory.Ideas, "jiskra nove kreativita"),
        new("idea-puzzle", "Souvislost", IconCategory.Ideas, "puzzle dil reseni"),
        new("idea-book", "Znalost", IconCategory.Ideas, "kniha studium dokument"),
        new("idea-chat", "Diskuse", IconCategory.Ideas, "bublina komentar komunikace"),

        // Plánování (8)
        new("plan-calendar", "Termín", IconCategory.Planning, "kalendar datum harmonogram"),
        new("plan-clock", "Čas", IconCategory.Planning, "hodiny lhuta deadline"),
        new("plan-milestone", "Milník", IconCategory.Planning, "kosoctverec bod etapa"),
        new("plan-checklist", "Seznam úkolů", IconCategory.Planning, "ukoly kontrola checklist"),
        new("plan-chart", "Vývoj", IconCategory.Planning, "graf metrika trend"),
        new("plan-repeat", "Iterace", IconCategory.Planning, "opakovat cyklus smycka"),
        new("plan-pin", "Připnuto", IconCategory.Planning, "spendlik bod misto"),
        new("plan-rocket", "Start", IconCategory.Planning, "raketa vydani spusteni"),

        // Technologie (8)
        new("tech-code", "Kód", IconCategory.Technology, "vyvoj programovani skript"),
        new("tech-bug", "Chyba", IconCategory.Technology, "bug vada defekt"),
        new("tech-gear", "Nastavení", IconCategory.Technology, "ozubene kolo konfigurace"),
        new("tech-db", "Databáze", IconCategory.Technology, "data uloziste server"),
        new("tech-cloud", "Cloud", IconCategory.Technology, "mrak sit sluzba"),
        new("tech-wrench", "Oprava", IconCategory.Technology, "klic udrzba nastroj"),
        new("tech-terminal", "Konzole", IconCategory.Technology, "prikaz cli terminal"),
        new("tech-link", "Integrace", IconCategory.Technology, "odkaz propojeni api"),

        // Organizace (8)
        new("org-user", "Osoba", IconCategory.Organization, "clovek vlastnik role"),
        new("org-team", "Tým", IconCategory.Organization, "skupina lide oddeleni"),
        new("org-building", "Firma", IconCategory.Organization, "budova organizace urad"),
        new("org-folder", "Složka", IconCategory.Organization, "kategorie archiv projekt"),
        new("org-briefcase", "Projekt", IconCategory.Organization, "kufrik prace zakazka"),
        new("org-money", "Rozpočet", IconCategory.Organization, "penize cena naklady"),
        new("org-doc", "Dokument", IconCategory.Organization, "soubor smlouva zapis"),
        new("org-home", "Domov", IconCategory.Organization, "dum zakladna centrala")
    ];

    private static readonly Dictionary<string, BuiltInIcon> BuiltInById =
        BuiltIn.ToDictionary(i => i.Id, StringComparer.Ordinal);

    public static bool IsBuiltIn(string? id) => id != null && BuiltInById.ContainsKey(id);
    public static BuiltInIcon? FindBuiltIn(string? id) => id != null && BuiltInById.TryGetValue(id, out var icon) ? icon : null;

    public static string? LegacySymbolToBuiltInId(Symbol symbol) => symbol switch
    {
        Symbol.Star => "prio-star",
        Symbol.Flag => "prio-flag",
        Symbol.Idea => "idea-bulb",
        Symbol.Heart => "idea-heart",
        Symbol.Question => "status-question",
        Symbol.Warning => "status-warning",
        _ => null
    };

    public static CustomIconRef LoadAndValidatePng(byte[] bytes, string displayName)
    {
        if (bytes == null || bytes.Length < 24 || bytes.Length > CustomIconRef.MaxBytes)
            throw new InvalidDataException($"Vlastní ikona musí být PNG soubor o velikosti nejvýše {CustomIconRef.MaxBytes / 1024} KiB.");
        for (int i = 0; i < PngSignature.Length; i++)
        {
            if (bytes[i] != PngSignature[i])
                throw new InvalidDataException("Podporovány jsou pouze platné PNG ikony.");
        }
        using var data = SKData.CreateCopy(bytes);
        using var codec = SKCodec.Create(data) ?? throw new InvalidDataException("Soubor PNG je poškozený nebo nečitelný.");
        if (codec.EncodedFormat != SKEncodedImageFormat.Png)
            throw new InvalidDataException("Podporovány jsou pouze platné PNG ikony.");
        var info = codec.Info;
        if (info.Width is < 1 or > CustomIconRef.MaxDimension || info.Height is < 1 or > CustomIconRef.MaxDimension)
            throw new InvalidDataException($"Rozměry vlastní ikony musí být v rozmezí 1×1 až {CustomIconRef.MaxDimension}×{CustomIconRef.MaxDimension} px.");
        using var bmp = SKBitmap.Decode(codec) ?? throw new InvalidDataException("PNG obrázek nelze dekódovat.");
        if (bmp.Width != info.Width || bmp.Height != info.Height)
            throw new InvalidDataException("PNG obrázek má nekonzistentní rozměry.");

        string cleanName = SanitizeName(displayName);
        string sha = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        return new CustomIconRef(sha, cleanName, info.Width, info.Height) { Bytes = bytes.ToArray() };
    }

    public static string SanitizeName(string? raw)
    {
        string s = new((raw ?? "").Trim().Where(c => !char.IsControl(c)).ToArray());
        if (s.Length > CustomIconRef.MaxNameLength) s = s[..CustomIconRef.MaxNameLength].Trim();
        return s.Length == 0 ? "Vlastní ikona" : s;
    }

    public static void DrawNodeIcon(SKCanvas canvas, NodeIcon icon, SKRect rect, SKColor fallbackInk)
    {
        if (icon.BuiltInId != null)
        {
            DrawBuiltIn(canvas, icon.BuiltInId, rect, fallbackInk);
            return;
        }
        if (icon.Custom?.Bytes is { Length: > 0 } bytes)
        {
            var img = ImageCache.GetOrAdd(icon.Custom.Sha256, _ => SKImage.FromEncodedData(bytes));
            if (img != null)
            {
                float scale = Math.Min(rect.Width / img.Width, rect.Height / img.Height);
                float w = img.Width * scale, h = img.Height * scale;
                var dst = SKRect.Create(rect.MidX - w / 2f, rect.MidY - h / 2f, w, h);
                canvas.DrawImage(img, dst, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
            }
        }
    }

    public static void DrawBuiltIn(SKCanvas canvas, string id, SKRect rect, SKColor ink)
    {
        float cx = rect.MidX, cy = rect.MidY;
        float s = Math.Min(rect.Width, rect.Height);
        float r = s * 0.44f;
        float sw = Math.Max(1.4f, s * 0.11f);

        using var stroke = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = sw,
            StrokeCap = SKStrokeCap.Round,
            StrokeJoin = SKStrokeJoin.Round,
            Color = AccentFor(id, ink)
        };
        using var fill = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Fill,
            Color = stroke.Color
        };

        switch (id)
        {
            // Stav
            case "status-check":
                canvas.DrawCircle(cx, cy, r, stroke);
                DrawPolyline(canvas, stroke, (cx - r * 0.42f, cy + r * 0.02f), (cx - r * 0.10f, cy + r * 0.36f), (cx + r * 0.46f, cy - r * 0.32f));
                break;
            case "status-cross":
                canvas.DrawCircle(cx, cy, r, stroke);
                canvas.DrawLine(cx - r * 0.38f, cy - r * 0.38f, cx + r * 0.38f, cy + r * 0.38f, stroke);
                canvas.DrawLine(cx + r * 0.38f, cy - r * 0.38f, cx - r * 0.38f, cy + r * 0.38f, stroke);
                break;
            case "status-progress":
                canvas.DrawArc(SKRect.Create(cx - r, cy - r, r * 2, r * 2), -90, 260, false, stroke);
                canvas.DrawCircle(cx, cy, r * 0.25f, fill);
                break;
            case "status-pause":
                canvas.DrawCircle(cx, cy, r, stroke);
                canvas.DrawLine(cx - r * 0.26f, cy - r * 0.38f, cx - r * 0.26f, cy + r * 0.38f, stroke);
                canvas.DrawLine(cx + r * 0.26f, cy - r * 0.38f, cx + r * 0.26f, cy + r * 0.38f, stroke);
                break;
            case "status-warning":
                DrawPolygon(canvas, stroke, true, (cx, cy - r * 0.92f), (cx + r * 0.96f, cy + r * 0.80f), (cx - r * 0.96f, cy + r * 0.80f));
                canvas.DrawLine(cx, cy - r * 0.28f, cx, cy + r * 0.24f, stroke);
                canvas.DrawCircle(cx, cy + r * 0.52f, sw * 0.55f, fill);
                break;
            case "status-info":
                canvas.DrawCircle(cx, cy, r, stroke);
                canvas.DrawCircle(cx, cy - r * 0.38f, sw * 0.55f, fill);
                canvas.DrawLine(cx, cy - r * 0.08f, cx, cy + r * 0.44f, stroke);
                break;
            case "status-question":
                canvas.DrawCircle(cx, cy, r, stroke);
                using (var qp = new SKPath())
                {
                    qp.MoveTo(cx - r * 0.28f, cy - r * 0.24f);
                    qp.QuadTo(cx - r * 0.28f, cy - r * 0.54f, cx + r * 0.02f, cy - r * 0.54f);
                    qp.QuadTo(cx + r * 0.32f, cy - r * 0.54f, cx + r * 0.30f, cy - r * 0.22f);
                    qp.QuadTo(cx + r * 0.28f, cy - r * 0.02f, cx, cy + r * 0.08f);
                    qp.LineTo(cx, cy + r * 0.22f);
                    canvas.DrawPath(qp, stroke);
                }
                canvas.DrawCircle(cx, cy + r * 0.48f, sw * 0.52f, fill);
                break;
            case "status-lock":
                canvas.DrawRoundRect(SKRect.Create(cx - r * 0.70f, cy - r * 0.05f, r * 1.40f, r * 0.95f), r * 0.2f, r * 0.2f, stroke);
                canvas.DrawArc(SKRect.Create(cx - r * 0.42f, cy - r * 0.88f, r * 0.84f, r * 0.88f), 180, 180, false, stroke);
                canvas.DrawLine(cx - r * 0.42f, cy - r * 0.44f, cx - r * 0.42f, cy - r * 0.05f, stroke);
                canvas.DrawLine(cx + r * 0.42f, cy - r * 0.44f, cx + r * 0.42f, cy - r * 0.05f, stroke);
                break;

            // Priority
            case "prio-star":
                DrawStar(canvas, fill, cx, cy, r, r * 0.45f, 5);
                break;
            case "prio-flag":
                canvas.DrawLine(cx - r * 0.55f, cy - r * 0.88f, cx - r * 0.55f, cy + r * 0.88f, stroke);
                DrawPolygon(canvas, fill, true, (cx - r * 0.50f, cy - r * 0.82f), (cx + r * 0.78f, cy - r * 0.42f), (cx - r * 0.50f, cy + r * 0.06f));
                break;
            case "prio-fire":
                using (var fp = new SKPath())
                {
                    fp.MoveTo(cx, cy - r * 0.95f);
                    fp.CubicTo(cx + r * 0.78f, cy - r * 0.22f, cx + r * 0.72f, cy + r * 0.85f, cx, cy + r * 0.92f);
                    fp.CubicTo(cx - r * 0.72f, cy + r * 0.85f, cx - r * 0.78f, cy - r * 0.22f, cx, cy - r * 0.95f);
                    fp.Close();
                    canvas.DrawPath(fp, stroke);
                }
                canvas.DrawCircle(cx, cy + r * 0.28f, r * 0.26f, fill);
                break;
            case "prio-bolt":
                DrawPolygon(canvas, fill, true,
                    (cx + r * 0.14f, cy - r * 0.94f), (cx - r * 0.62f, cy + r * 0.06f),
                    (cx - r * 0.04f, cy + r * 0.06f), (cx - r * 0.22f, cy + r * 0.94f),
                    (cx + r * 0.62f, cy - r * 0.08f), (cx + r * 0.06f, cy - r * 0.08f));
                break;
            case "prio-up":
                canvas.DrawLine(cx, cy + r * 0.78f, cx, cy - r * 0.72f, stroke);
                DrawPolyline(canvas, stroke, (cx - r * 0.52f, cy - r * 0.18f), (cx, cy - r * 0.74f), (cx + r * 0.52f, cy - r * 0.18f));
                break;
            case "prio-down":
                canvas.DrawLine(cx, cy - r * 0.78f, cx, cy + r * 0.72f, stroke);
                DrawPolyline(canvas, stroke, (cx - r * 0.52f, cy + r * 0.18f), (cx, cy + r * 0.74f), (cx + r * 0.52f, cy + r * 0.18f));
                break;
            case "prio-shield":
                DrawPolygon(canvas, stroke, true,
                    (cx, cy - r * 0.92f), (cx + r * 0.78f, cy - r * 0.56f),
                    (cx + r * 0.66f, cy + r * 0.34f), (cx, cy + r * 0.94f),
                    (cx - r * 0.66f, cy + r * 0.34f), (cx - r * 0.78f, cy - r * 0.56f));
                break;
            case "prio-crown":
                DrawPolygon(canvas, stroke, true,
                    (cx - r * 0.82f, cy + r * 0.56f), (cx - r * 0.86f, cy - r * 0.42f),
                    (cx - r * 0.34f, cy + r * 0.04f), (cx, cy - r * 0.64f),
                    (cx + r * 0.34f, cy + r * 0.04f), (cx + r * 0.86f, cy - r * 0.42f),
                    (cx + r * 0.82f, cy + r * 0.56f));
                break;

            // Myšlenky
            case "idea-bulb":
                canvas.DrawCircle(cx, cy - r * 0.22f, r * 0.56f, stroke);
                canvas.DrawLine(cx - r * 0.28f, cy + r * 0.54f, cx + r * 0.28f, cy + r * 0.54f, stroke);
                canvas.DrawLine(cx - r * 0.20f, cy + r * 0.82f, cx + r * 0.20f, cy + r * 0.82f, stroke);
                break;
            case "idea-heart":
                using (var hp = new SKPath())
                {
                    hp.MoveTo(cx, cy + r * 0.84f);
                    hp.CubicTo(cx - r * 1.15f, cy + r * 0.12f, cx - r * 0.85f, cy - r * 0.92f, cx, cy - r * 0.28f);
                    hp.CubicTo(cx + r * 0.85f, cy - r * 0.92f, cx + r * 1.15f, cy + r * 0.12f, cx, cy + r * 0.84f);
                    hp.Close();
                    canvas.DrawPath(hp, fill);
                }
                break;
            case "idea-target":
                canvas.DrawCircle(cx, cy, r * 0.90f, stroke);
                canvas.DrawCircle(cx, cy, r * 0.50f, stroke);
                canvas.DrawCircle(cx, cy, r * 0.18f, fill);
                break;
            case "idea-compass":
                canvas.DrawCircle(cx, cy, r * 0.92f, stroke);
                DrawPolygon(canvas, fill, true, (cx + r * 0.42f, cy - r * 0.42f), (cx + r * 0.14f, cy + r * 0.14f), (cx - r * 0.42f, cy + r * 0.42f), (cx - r * 0.14f, cy - r * 0.14f));
                break;
            case "idea-spark":
                DrawStar(canvas, fill, cx, cy, r * 0.95f, r * 0.28f, 4);
                break;
            case "idea-puzzle":
                canvas.DrawRoundRect(SKRect.Create(cx - r * 0.64f, cy - r * 0.64f, r * 1.28f, r * 1.28f), r * 0.18f, r * 0.18f, stroke);
                canvas.DrawCircle(cx, cy - r * 0.68f, r * 0.22f, fill);
                canvas.DrawCircle(cx + r * 0.68f, cy, r * 0.22f, fill);
                break;
            case "idea-book":
                canvas.DrawRoundRect(SKRect.Create(cx - r * 0.78f, cy - r * 0.72f, r * 1.56f, r * 1.44f), r * 0.14f, r * 0.14f, stroke);
                canvas.DrawLine(cx, cy - r * 0.72f, cx, cy + r * 0.72f, stroke);
                break;
            case "idea-chat":
                canvas.DrawRoundRect(SKRect.Create(cx - r * 0.86f, cy - r * 0.68f, r * 1.72f, r * 1.12f), r * 0.28f, r * 0.28f, stroke);
                DrawPolyline(canvas, stroke, (cx - r * 0.34f, cy + r * 0.44f), (cx - r * 0.56f, cy + r * 0.86f), (cx + r * 0.04f, cy + r * 0.44f));
                break;

            // Plánování
            case "plan-calendar":
                canvas.DrawRoundRect(SKRect.Create(cx - r * 0.80f, cy - r * 0.62f, r * 1.60f, r * 1.42f), r * 0.18f, r * 0.18f, stroke);
                canvas.DrawLine(cx - r * 0.80f, cy - r * 0.16f, cx + r * 0.80f, cy - r * 0.16f, stroke);
                canvas.DrawLine(cx - r * 0.38f, cy - r * 0.88f, cx - r * 0.38f, cy - r * 0.44f, stroke);
                canvas.DrawLine(cx + r * 0.38f, cy - r * 0.88f, cx + r * 0.38f, cy - r * 0.44f, stroke);
                break;
            case "plan-clock":
                canvas.DrawCircle(cx, cy, r * 0.90f, stroke);
                DrawPolyline(canvas, stroke, (cx, cy - r * 0.50f), (cx, cy), (cx + r * 0.40f, cy + r * 0.22f));
                break;
            case "plan-milestone":
                DrawPolygon(canvas, fill, true, (cx, cy - r * 0.92f), (cx + r * 0.92f, cy), (cx, cy + r * 0.92f), (cx - r * 0.92f, cy));
                break;
            case "plan-checklist":
                canvas.DrawLine(cx - r * 0.24f, cy - r * 0.52f, cx + r * 0.80f, cy - r * 0.52f, stroke);
                canvas.DrawLine(cx - r * 0.24f, cy, cx + r * 0.80f, cy, stroke);
                canvas.DrawLine(cx - r * 0.24f, cy + r * 0.52f, cx + r * 0.80f, cy + r * 0.52f, stroke);
                canvas.DrawCircle(cx - r * 0.64f, cy - r * 0.52f, sw * 0.65f, fill);
                canvas.DrawCircle(cx - r * 0.64f, cy, sw * 0.65f, fill);
                canvas.DrawCircle(cx - r * 0.64f, cy + r * 0.52f, sw * 0.65f, fill);
                break;
            case "plan-chart":
                DrawPolyline(canvas, stroke, (cx - r * 0.82f, cy + r * 0.64f), (cx - r * 0.24f, cy + r * 0.10f), (cx + r * 0.16f, cy + r * 0.34f), (cx + r * 0.82f, cy - r * 0.56f));
                break;
            case "plan-repeat":
                canvas.DrawArc(SKRect.Create(cx - r * 0.82f, cy - r * 0.82f, r * 1.64f, r * 1.64f), -40, 270, false, stroke);
                DrawPolyline(canvas, stroke, (cx + r * 0.32f, cy - r * 0.76f), (cx + r * 0.78f, cy - r * 0.54f), (cx + r * 0.58f, cy - r * 0.10f));
                break;
            case "plan-pin":
                canvas.DrawCircle(cx, cy - r * 0.34f, r * 0.42f, stroke);
                canvas.DrawLine(cx, cy + r * 0.08f, cx, cy + r * 0.90f, stroke);
                break;
            case "plan-rocket":
                DrawPolygon(canvas, stroke, true, (cx, cy - r * 0.94f), (cx + r * 0.50f, cy + r * 0.34f), (cx, cy + r * 0.14f), (cx - r * 0.50f, cy + r * 0.34f));
                canvas.DrawLine(cx, cy + r * 0.36f, cx, cy + r * 0.88f, stroke);
                break;

            // Technologie
            case "tech-code":
                DrawPolyline(canvas, stroke, (cx - r * 0.34f, cy - r * 0.52f), (cx - r * 0.84f, cy), (cx - r * 0.34f, cy + r * 0.52f));
                DrawPolyline(canvas, stroke, (cx + r * 0.34f, cy - r * 0.52f), (cx + r * 0.84f, cy), (cx + r * 0.34f, cy + r * 0.52f));
                break;
            case "tech-bug":
                canvas.DrawOval(SKRect.Create(cx - r * 0.46f, cy - r * 0.54f, r * 0.92f, r * 1.24f), stroke);
                canvas.DrawLine(cx - r * 0.84f, cy - r * 0.12f, cx - r * 0.46f, cy - r * 0.12f, stroke);
                canvas.DrawLine(cx + r * 0.46f, cy - r * 0.12f, cx + r * 0.84f, cy - r * 0.12f, stroke);
                canvas.DrawLine(cx - r * 0.84f, cy + r * 0.34f, cx - r * 0.46f, cy + r * 0.34f, stroke);
                canvas.DrawLine(cx + r * 0.46f, cy + r * 0.34f, cx + r * 0.84f, cy + r * 0.34f, stroke);
                break;
            case "tech-gear":
                canvas.DrawCircle(cx, cy, r * 0.62f, stroke);
                canvas.DrawCircle(cx, cy, r * 0.22f, fill);
                for (int k = 0; k < 6; k++)
                {
                    float a = k * MathF.PI / 3f;
                    canvas.DrawLine(cx + MathF.Cos(a) * r * 0.62f, cy + MathF.Sin(a) * r * 0.62f,
                        cx + MathF.Cos(a) * r * 0.94f, cy + MathF.Sin(a) * r * 0.94f, stroke);
                }
                break;
            case "tech-db":
                canvas.DrawOval(SKRect.Create(cx - r * 0.72f, cy - r * 0.82f, r * 1.44f, r * 0.50f), stroke);
                canvas.DrawLine(cx - r * 0.72f, cy - r * 0.57f, cx - r * 0.72f, cy + r * 0.56f, stroke);
                canvas.DrawLine(cx + r * 0.72f, cy - r * 0.57f, cx + r * 0.72f, cy + r * 0.56f, stroke);
                canvas.DrawArc(SKRect.Create(cx - r * 0.72f, cy + r * 0.30f, r * 1.44f, r * 0.52f), 0, 180, false, stroke);
                break;
            case "tech-cloud":
                canvas.DrawRoundRect(SKRect.Create(cx - r * 0.88f, cy - r * 0.12f, r * 1.76f, r * 0.76f), r * 0.38f, r * 0.38f, stroke);
                canvas.DrawCircle(cx - r * 0.18f, cy - r * 0.24f, r * 0.44f, stroke);
                break;
            case "tech-wrench":
                canvas.DrawLine(cx - r * 0.66f, cy + r * 0.66f, cx + r * 0.34f, cy - r * 0.34f, stroke);
                canvas.DrawArc(SKRect.Create(cx + r * 0.08f, cy - r * 0.88f, r * 0.80f, r * 0.80f), 45, 270, false, stroke);
                break;
            case "tech-terminal":
                canvas.DrawRoundRect(SKRect.Create(cx - r * 0.86f, cy - r * 0.70f, r * 1.72f, r * 1.40f), r * 0.18f, r * 0.18f, stroke);
                DrawPolyline(canvas, stroke, (cx - r * 0.48f, cy - r * 0.22f), (cx - r * 0.14f, cy + r * 0.04f), (cx - r * 0.48f, cy + r * 0.30f));
                canvas.DrawLine(cx + r * 0.06f, cy + r * 0.30f, cx + r * 0.52f, cy + r * 0.30f, stroke);
                break;
            case "tech-link":
                canvas.DrawRoundRect(SKRect.Create(cx - r * 0.86f, cy - r * 0.34f, r * 1.00f, r * 0.68f), r * 0.34f, r * 0.34f, stroke);
                canvas.DrawRoundRect(SKRect.Create(cx - r * 0.14f, cy - r * 0.34f, r * 1.00f, r * 0.68f), r * 0.34f, r * 0.34f, stroke);
                break;

            // Organizace
            case "org-user":
                canvas.DrawCircle(cx, cy - r * 0.40f, r * 0.36f, stroke);
                canvas.DrawArc(SKRect.Create(cx - r * 0.72f, cy + r * 0.08f, r * 1.44f, r * 1.10f), 180, 180, false, stroke);
                break;
            case "org-team":
                canvas.DrawCircle(cx - r * 0.34f, cy - r * 0.38f, r * 0.28f, stroke);
                canvas.DrawCircle(cx + r * 0.38f, cy - r * 0.30f, r * 0.24f, stroke);
                canvas.DrawArc(SKRect.Create(cx - r * 0.86f, cy + r * 0.06f, r * 1.04f, r * 0.96f), 180, 180, false, stroke);
                canvas.DrawArc(SKRect.Create(cx - r * 0.06f, cy + r * 0.12f, r * 0.92f, r * 0.86f), 180, 180, false, stroke);
                break;
            case "org-building":
                canvas.DrawRect(SKRect.Create(cx - r * 0.64f, cy - r * 0.82f, r * 1.28f, r * 1.64f), stroke);
                canvas.DrawLine(cx - r * 0.26f, cy - r * 0.38f, cx - r * 0.26f, cy - r * 0.22f, stroke);
                canvas.DrawLine(cx + r * 0.26f, cy - r * 0.38f, cx + r * 0.26f, cy - r * 0.22f, stroke);
                canvas.DrawLine(cx - r * 0.26f, cy + r * 0.06f, cx - r * 0.26f, cy + r * 0.22f, stroke);
                canvas.DrawLine(cx + r * 0.26f, cy + r * 0.06f, cx + r * 0.26f, cy + r * 0.22f, stroke);
                break;
            case "org-folder":
                DrawPolygon(canvas, stroke, true,
                    (cx - r * 0.86f, cy - r * 0.64f), (cx - r * 0.16f, cy - r * 0.64f),
                    (cx + r * 0.06f, cy - r * 0.38f), (cx + r * 0.86f, cy - r * 0.38f),
                    (cx + r * 0.86f, cy + r * 0.68f), (cx - r * 0.86f, cy + r * 0.68f));
                break;
            case "org-briefcase":
                canvas.DrawRoundRect(SKRect.Create(cx - r * 0.86f, cy - r * 0.40f, r * 1.72f, r * 1.14f), r * 0.16f, r * 0.16f, stroke);
                canvas.DrawRect(SKRect.Create(cx - r * 0.34f, cy - r * 0.74f, r * 0.68f, r * 0.34f), stroke);
                break;
            case "org-money":
                canvas.DrawCircle(cx, cy, r * 0.88f, stroke);
                canvas.DrawLine(cx, cy - r * 0.56f, cx, cy + r * 0.56f, stroke);
                canvas.DrawLine(cx - r * 0.30f, cy - r * 0.24f, cx + r * 0.30f, cy - r * 0.24f, stroke);
                canvas.DrawLine(cx - r * 0.30f, cy + r * 0.24f, cx + r * 0.30f, cy + r * 0.24f, stroke);
                break;
            case "org-doc":
                DrawPolygon(canvas, stroke, true,
                    (cx - r * 0.64f, cy - r * 0.84f), (cx + r * 0.24f, cy - r * 0.84f),
                    (cx + r * 0.64f, cy - r * 0.44f), (cx + r * 0.64f, cy + r * 0.84f),
                    (cx - r * 0.64f, cy + r * 0.84f));
                canvas.DrawLine(cx - r * 0.34f, cy, cx + r * 0.34f, cy, stroke);
                canvas.DrawLine(cx - r * 0.34f, cy + r * 0.36f, cx + r * 0.20f, cy + r * 0.36f, stroke);
                break;
            case "org-home":
                DrawPolyline(canvas, stroke, (cx - r * 0.86f, cy - r * 0.04f), (cx, cy - r * 0.86f), (cx + r * 0.86f, cy - r * 0.04f));
                DrawPolyline(canvas, stroke, (cx - r * 0.62f, cy + r * 0.04f), (cx - r * 0.62f, cy + r * 0.80f), (cx + r * 0.62f, cy + r * 0.80f), (cx + r * 0.62f, cy + r * 0.04f));
                break;

            default:
                canvas.DrawCircle(cx, cy, r * 0.65f, stroke);
                break;
        }
    }

    private static SKColor AccentFor(string id, SKColor fallback)
    {
        int? rgb = id switch
        {
            "status-check" => 0x16a34a,
            "status-cross" => 0xdc2626,
            "status-warning" => 0xd97706,
            "status-progress" => 0x2563eb,
            "prio-star" => 0xeab308,
            "prio-flag" => 0xe11d48,
            "prio-fire" => 0xea580c,
            "prio-bolt" => 0xf59e0b,
            "idea-bulb" => 0xd97706,
            "idea-heart" => 0xe11d48,
            "tech-bug" => 0xdc2626,
            _ => null
        };
        if (rgb is null) return fallback;
        // Blend slightly with fallback or keep readable? Use vivid semantic accent when visible against ink polarity
        bool lightInk = (0.299 * fallback.Red + 0.587 * fallback.Green + 0.114 * fallback.Blue) > 160;
        int c = rgb.Value;
        byte r = (byte)((c >> 16) & 0xff), g = (byte)((c >> 8) & 0xff), b = (byte)(c & 0xff);
        if (lightInk)
        {
            r = (byte)Math.Min(255, r + (255 - r) * 0.35f);
            g = (byte)Math.Min(255, g + (255 - g) * 0.35f);
            b = (byte)Math.Min(255, b + (255 - b) * 0.35f);
        }
        return new SKColor(r, g, b);
    }

    private static void DrawPolyline(SKCanvas canvas, SKPaint paint, params (float X, float Y)[] pts)
    {
        if (pts.Length < 2) return;
        using var path = new SKPath();
        path.MoveTo(pts[0].X, pts[0].Y);
        for (int i = 1; i < pts.Length; i++) path.LineTo(pts[i].X, pts[i].Y);
        canvas.DrawPath(path, paint);
    }

    private static void DrawPolygon(SKCanvas canvas, SKPaint paint, bool close, params (float X, float Y)[] pts)
    {
        if (pts.Length < 2) return;
        using var path = new SKPath();
        path.MoveTo(pts[0].X, pts[0].Y);
        for (int i = 1; i < pts.Length; i++) path.LineTo(pts[i].X, pts[i].Y);
        if (close) path.Close();
        canvas.DrawPath(path, paint);
    }

    private static void DrawStar(SKCanvas canvas, SKPaint paint, float cx, float cy, float outerR, float innerR, int points)
    {
        using var path = new SKPath();
        for (int i = 0; i < points * 2; i++)
        {
            float rad = i % 2 == 0 ? outerR : innerR;
            float ang = -MathF.PI / 2f + i * MathF.PI / points;
            float x = cx + MathF.Cos(ang) * rad;
            float y = cy + MathF.Sin(ang) * rad;
            if (i == 0) path.MoveTo(x, y); else path.LineTo(x, y);
        }
        path.Close();
        canvas.DrawPath(path, paint);
    }
}
