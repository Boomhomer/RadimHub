using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text.Json.Serialization;
using RadimHub.Controls;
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

    public static CustomIconRef LoadAndValidateIcon(byte[] bytes, string displayName)
    {
        if (bytes != null && SafeSvg.LooksLikeSvg(bytes))
        {
            var doc = SafeSvg.Parse(bytes, CustomIconRef.MaxBytes);
            string cleanName = SanitizeName(displayName);
            string sha = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
            return new CustomIconRef(sha, cleanName, doc.NominalWidth, doc.NominalHeight) { Bytes = bytes.ToArray() };
        }
        return LoadAndValidatePng(bytes!, displayName);
    }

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
            if (SafeSvg.LooksLikeSvg(bytes))
            {
                var svg = SafeSvg.GetOrParse("icon:" + icon.Custom.Sha256, bytes, CustomIconRef.MaxBytes);
                SafeSvg.Draw(canvas, svg, rect, fallbackInk);
                return;
            }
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

    /// <summary>Kreslí ikonu galerie ze společného katalogu. Tah je silnější než v ovládání, aby v mapě zůstal čitelný.</summary>
    public static void DrawBuiltIn(SKCanvas canvas, string id, SKRect rect, SKColor ink)
    {
        float size = Math.Min(rect.Width, rect.Height);
        if (!(size > 0)) return;
        float unit = size / 16f, stroke = Math.Max(1.4f, size * 0.11f) / unit;
        bool lightInk = 0.299 * ink.Red + 0.587 * ink.Green + 0.114 * ink.Blue > 160;
        var icon = IconCatalog.Find(id);
        using var paint = new SKPaint { IsAntialias = true, StrokeCap = SKStrokeCap.Round, StrokeJoin = SKStrokeJoin.Round };
        int state = canvas.Save();
        canvas.Translate(rect.MidX - size / 2f, rect.MidY - size / 2f);
        canvas.Scale(unit);
        foreach (var layer in icon?.Layers ?? Missing)
        {
            var tone = layer.Tone.Kind == CatalogToneKind.Ink ? icon?.Accent ?? default : layer.Tone;
            paint.Color = tone.Kind == CatalogToneKind.Fixed ? new((uint)(lightInk ? tone.Dark : tone.Light) | 0xff000000) : ink;
            paint.Style = layer.Filled ? SKPaintStyle.Fill : SKPaintStyle.Stroke;
            paint.StrokeWidth = stroke * layer.Weight;
            canvas.DrawPath(Paths.GetOrAdd(layer.Data, ParsePath), paint);
        }
        canvas.RestoreToCount(state);
    }

    // Cesty pocházejí jen z katalogu, takže jejich počet je omezený.
    private static readonly ConcurrentDictionary<string, SKPath> Paths = new(StringComparer.Ordinal);
    private static readonly CatalogIconLayer[] Missing = [new(false, "M3.5 8a4.5 4.5 0 1 0 9 0a4.5 4.5 0 1 0 -9 0z")];

    private static SKPath ParsePath(string data)
    {
        var path = SKPath.ParseSvgPathData(data) ?? throw new InvalidDataException("Neplatná kresba ikony v katalogu.");
        _ = path.Bounds; // Meze se dopočtou hned, kreslení z více vláken pak cestu jen čte.
        return path;
    }
}
