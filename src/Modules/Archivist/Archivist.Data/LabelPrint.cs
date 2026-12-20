using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace RadimHub.Archivist;

/// <summary>One line of a label. The weight is 400, 600 or 700, the line height a multiple of the size.</summary>
public sealed record LabelFont(double SizePt, int Weight, double LineHeight)
{
    public double LineMm => SizePt * LineHeight * LabelSettings.MmPerPoint;
}

/// <summary>Something that makes the settings unusable for a print. The field is the path in printSettings.</summary>
public sealed record LabelProblem(string Field, string Message);

/// <summary>
/// The settings of the label print, "printSettings" of the catalogue as 1.7.0 stores and reads them. All sizes are in mm on an
/// A4 sheet. Settings with a problem are never printed and never adjusted: the user is told what does not fit.
/// </summary>
public sealed record LabelSettings
{
    public const double PageWidth = 210, PageHeight = 297, MmPerPoint = 25.4 / 72;
    /// <summary>The dotted outline takes a part of the label, as a border in 1.7.0.</summary>
    public const double GuideThickness = 0.2;
    /// <summary>The least width left for the text.</summary>
    public const double MinContentWidth = 5;
    private const double Tolerance = 0.005;

    public static readonly LabelSettings Default = new();

    public double Width { get; init; } = 50;
    public double Height { get; init; } = 25;
    public int Columns { get; init; } = 4;
    public int Rows { get; init; } = 11;
    public double GapX { get; init; }
    public double GapY { get; init; }
    public double OffsetX { get; init; }
    public double OffsetY { get; init; }
    public double Padding { get; init; } = 3.5;
    public bool CutMarks { get; init; } = true;
    public bool DottedGuide { get; init; } = true;
    public LabelFont Id { get; init; } = new(14, 700, 1.15);
    public LabelFont City { get; init; } = new(11, 600, 1.2);
    public LabelFont German { get; init; } = new(10, 400, 1.2);

    public double GridWidth => Columns * Width + (Columns - 1) * GapX;
    public double GridHeight => Rows * Height + (Rows - 1) * GapY;
    /// <summary>From the edge of the label to its text.</summary>
    public double Inset => Padding + (DottedGuide ? GuideThickness : 0);

    /// <summary>Every field with its path, its value and the change of it. The order is the one of the form.</summary>
    internal static readonly (string Section, string Name, Func<LabelSettings, JsonNode> Get)[] Fields =
    [
        ("labels", "labelWmm", s => s.Width), ("labels", "labelHmm", s => s.Height), ("labels", "cols", s => s.Columns), ("labels", "rows", s => s.Rows),
        ("labels", "gapXmm", s => s.GapX), ("labels", "gapYmm", s => s.GapY), ("labels", "offsetXmm", s => s.OffsetX), ("labels", "offsetYmm", s => s.OffsetY),
        ("labels", "paddingMm", s => s.Padding), ("labels", "showCutMarks", s => s.CutMarks), ("labels", "showDottedGuide", s => s.DottedGuide),
        ("typography.id", "sizePt", s => s.Id.SizePt), ("typography.id", "weight", s => s.Id.Weight), ("typography.id", "lineHeight", s => s.Id.LineHeight),
        ("typography.city", "sizePt", s => s.City.SizePt), ("typography.city", "weight", s => s.City.Weight), ("typography.city", "lineHeight", s => s.City.LineHeight),
        ("typography.de", "sizePt", s => s.German.SizePt), ("typography.de", "weight", s => s.German.Weight), ("typography.de", "lineHeight", s => s.German.LineHeight)
    ];

    /// <summary>Reads what 1.7.0 would read; a missing or unusable value is its default.</summary>
    public static LabelSettings Read(JsonNode? stored)
    {
        var all = Legacy170.Print(stored as JsonObject ?? []);
        JsonObject labels = all["labels"]!.AsObject(), fonts = all["typography"]!.AsObject();
        double Of(JsonObject from, string name) => CatalogItem.Number(from[name]) ?? 0;
        int Whole(string name) => (int)Math.Min(Of(labels, name), 100_000);
        LabelFont Font(string name) => fonts[name]!.AsObject() is var font ? new(Of(font, "sizePt"), (int)Of(font, "weight"), Of(font, "lineHeight")) : null!;
        return new()
        {
            Width = Of(labels, "labelWmm"), Height = Of(labels, "labelHmm"), Columns = Whole("cols"), Rows = Whole("rows"), GapX = Of(labels, "gapXmm"), GapY = Of(labels, "gapYmm"),
            OffsetX = Of(labels, "offsetXmm"), OffsetY = Of(labels, "offsetYmm"), Padding = Of(labels, "paddingMm"),
            CutMarks = StrictJson.Kind(labels["showCutMarks"]) == JsonValueKind.True, DottedGuide = StrictJson.Kind(labels["showDottedGuide"]) == JsonValueKind.True,
            Id = Font("id"), City = Font("city"), German = Font("de")
        };
    }

    /// <summary>Paths with something stored that is not what will be used, so that a default never replaces a size in silence.</summary>
    public static IReadOnlyList<string> Replaced(JsonNode? stored)
    {
        if (StrictJson.Kind(stored) == JsonValueKind.Null) return [];
        if (stored is not JsonObject root) return ["printSettings"];
        var result = new List<string>();
        foreach (string section in (string[])["labels", "typography", "typography.id", "typography.city", "typography.de"])
            if (Section(root, section) is not (null or JsonObject)) result.Add(section);
        var used = Read(stored);
        foreach (var (section, name, get) in Fields)
            if (Section(root, section) is JsonObject from && StrictJson.Kind(from[name]) != JsonValueKind.Null && !Same(from[name], get(used))) result.Add(section + "." + name);
        return result;
    }

    internal static JsonNode? Section(JsonObject root, string path)
    {
        JsonNode? at = root;
        foreach (string name in path.Split('.')) at = (at as JsonObject)?[name];
        return at;
    }

    /// <summary>The stored value means this one. 1.7.0 reads a number from a text as well.</summary>
    internal static bool Same(JsonNode? stored, JsonNode value) => StrictJson.Kind(value) is JsonValueKind.True or JsonValueKind.False ? StrictJson.Kind(stored) == StrictJson.Kind(value)
        : (CatalogItem.Number(stored) ?? (double.TryParse(StrictJson.Text(stored), NumberStyles.Float, CultureInfo.InvariantCulture, out double text) ? text : null)) == CatalogItem.Number(value);

    /// <summary>Everything that stops a print. Empty for settings whose labels fit on the sheet and whose ID row fits in a label.</summary>
    public IReadOnlyList<LabelProblem> Problems()
    {
        var found = new List<LabelProblem>();
        void Need(bool fine, string field, string message) { if (!fine) found.Add(new(field, message)); }
        Need(double.IsFinite(Width) && Width > 0, "labels.labelWmm", "Šířka štítku musí být větší než nula.");
        Need(double.IsFinite(Height) && Height > 0, "labels.labelHmm", "Výška štítku musí být větší než nula.");
        Need(Columns >= 1, "labels.cols", "Počet sloupců musí být alespoň 1.");
        Need(Rows >= 1, "labels.rows", "Počet řádků musí být alespoň 1.");
        Need(double.IsFinite(GapX) && GapX >= 0, "labels.gapXmm", "Vodorovná mezera nesmí být záporná.");
        Need(double.IsFinite(GapY) && GapY >= 0, "labels.gapYmm", "Svislá mezera nesmí být záporná.");
        Need(double.IsFinite(OffsetX) && OffsetX >= 0, "labels.offsetXmm", "Posun zleva nesmí být záporný.");
        Need(double.IsFinite(OffsetY) && OffsetY >= 0, "labels.offsetYmm", "Posun shora nesmí být záporný.");
        Need(double.IsFinite(Padding) && Padding >= 0, "labels.paddingMm", "Vnitřní okraj nesmí být záporný.");
        foreach (var (field, name, font) in new[] { ("id", "ID", Id), ("city", "místa", City), ("de", "německého názvu", German) })
        {
            Need(font.SizePt is >= 1 and <= 200, $"typography.{field}.sizePt", $"Velikost písma {name} musí být 1 až 200 b.");
            Need(font.LineHeight is >= 0.5 and <= 5, $"typography.{field}.lineHeight", $"Řádkování {name} musí být 0,5 až 5.");
            Need(font.Weight is 400 or 600 or 700, $"typography.{field}.weight", $"Řez písma {name} není platný.");
        }
        if (found.Count > 0) return found;

        Need(OffsetX + GridWidth <= PageWidth + Tolerance, "labels.labelWmm", $"Štítky se nevejdou na šířku A4: s posunem zabírají {Mm(OffsetX + GridWidth)} z {Mm(PageWidth)} mm.");
        Need(OffsetY + GridHeight <= PageHeight + Tolerance, "labels.labelHmm", $"Štítky se nevejdou na výšku A4: s posunem zabírají {Mm(OffsetY + GridHeight)} z {Mm(PageHeight)} mm.");
        Need(Width - 2 * Inset >= MinContentWidth - Tolerance, "labels.paddingMm", $"Vnitřní okraj nenechává místo pro text: na šířku zbývá {Mm(Math.Max(0, Width - 2 * Inset))} mm, potřeba je alespoň {Mm(MinContentWidth)} mm.");
        Need(Height - 2 * Inset >= Id.LineMm - Tolerance, "labels.labelHmm", $"Do štítku se na výšku nevejde ani řádek s ID: zbývá {Mm(Math.Max(0, Height - 2 * Inset))} mm, potřeba je {Mm(Id.LineMm)} mm. Zvětšete výšku, nebo zmenšete vnitřní okraj či písmo ID.");
        return found;
    }

    public static string Mm(double value) => Math.Round(value, 2).ToString("0.##", CultureInfo.GetCultureInfo("cs-CZ"));
}

/// <summary>
/// The text of a print in whole characters as a reader sees them. Measuring, breaking, shortening and drawing all work with
/// these pieces, so none of them can cut a letter from its accent. The stored text is never changed.
/// </summary>
public static class PrintLetters
{
    public static string[] Of(string text)
    {
        string whole;
        // Half of a surrogate pair cannot come from a catalogue; it would be drawn as the replacement character.
        try { whole = text.Normalize(); } catch (ArgumentException) { whole = string.Concat(text.EnumerateRunes()).Normalize(); }
        var letters = new List<string>(whole.Length);
        for (var each = StringInfo.GetTextElementEnumerator(whole); each.MoveNext();) letters.Add(each.GetTextElement());
        return [.. letters];
    }
}

/// <summary>A rectangle on the sheet in mm, from its top left corner.</summary>
public readonly record struct RectMm(double X, double Y, double Width, double Height)
{
    public double Right => X + Width;
    public double Bottom => Y + Height;
}

/// <summary>Where everything is on the sheet. The preview and the print both take their positions only from here.</summary>
public sealed class LabelSheet
{
    private const double MarkLength = 3, MarkDistance = 1.5, MarkThickness = 0.2;

    public LabelSheet(LabelSettings settings)
    {
        if (settings.Problems() is [var problem, ..]) throw new MigrationException("labelSettings", problem.Message);
        Settings = settings;
        Marks = settings.CutMarks ? CutMarks(settings) : [];
    }

    public LabelSettings Settings { get; }
    public int PerPage => Settings.Columns * Settings.Rows;
    public IReadOnlyList<RectMm> Marks { get; }
    public int PageCount(int labels) => labels <= 0 ? 0 : (labels - 1) / PerPage + 1;

    /// <summary>The n-th label of one page, row by row.</summary>
    public RectMm Cell(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, PerPage);
        return new(Settings.OffsetX + index % Settings.Columns * (Settings.Width + Settings.GapX), Settings.OffsetY + index / Settings.Columns * (Settings.Height + Settings.GapY), Settings.Width, Settings.Height);
    }

    // Short lines along the cuts, beside every crossing. With gaps each label has its own edges; 1.7.0 left the last ones one
    // gap too far, which would lead the cut into nothing.
    private static List<RectMm> CutMarks(LabelSettings s)
    {
        double[] across = Edges(s.OffsetX, s.Width, s.GapX, s.Columns), down = Edges(s.OffsetY, s.Height, s.GapY, s.Rows);
        var marks = new List<RectMm>();
        foreach (double y in down)
            foreach (double x in across)
            {
                Add(x, y - MarkDistance - MarkLength, MarkThickness, MarkLength);
                Add(x, y + MarkDistance, MarkThickness, MarkLength);
                Add(x - MarkDistance - MarkLength, y, MarkLength, MarkThickness);
                Add(x + MarkDistance, y, MarkLength, MarkThickness);
            }
        return marks;

        void Add(double x, double y, double width, double height)
        {
            double left = Math.Max(0, x), top = Math.Max(0, y), right = Math.Min(LabelSettings.PageWidth, x + width), bottom = Math.Min(LabelSettings.PageHeight, y + height);
            if (right - left > 1e-6 && bottom - top > 1e-6) marks.Add(new(left, top, right - left, bottom - top));
        }
        static double[] Edges(double offset, double size, double gap, int count) =>
            [.. Enumerable.Range(0, count).SelectMany(i => new[] { offset + i * (size + gap), offset + i * (size + gap) + size }).Aggregate(new List<double>(), (list, at) => { if (list.Count == 0 || at - list[^1] > 1e-6) list.Add(at); return list; })];
    }
}

/// <summary>What is printed on one label and what the choice of labels needs to know about its record.</summary>
public sealed class LabelRecord
{
    private const int MaxPlace = 30;
    private readonly string _place, _german;
    private readonly HashSet<string> _tags;

    internal LabelRecord(CatalogItem item, int order)
    {
        (RecordId, Id, Order) = (item.Id, LegacyContract.Trim(item.Id), order);
        var location = item.Raw["location"] as JsonObject;
        string main = new[] { item.Text("city"), StrictJson.Text(location?["city"]), StrictJson.Text(location?["label"]) }.Select(t => Line(t ?? "")).FirstOrDefault(t => t.Length > 0) ?? "", german = Line(item.Text("germanName"));
        (_place, _german) = (Key(main), Key(german));
        Place = Short(main.Length > 0 ? main : german);
        German = main.Length > 0 ? Short(german) : "";
        Year = YearOf(item.Text("year"));
        Number = Id.AsSpan().IndexOfAnyInRange('0', '9') < 0 ? null : CatalogSearch.NumberOf(Id);
        Title = item.Title;
        Tags = [.. item.Tags.Select(Tag).Where(t => t.Length > 0)];
        _tags = [.. Tags.Select(t => t.ToLowerInvariant())];
        var label = item.Raw["label"];
        Unusual = StrictJson.Kind(label) is not (JsonValueKind.Null or JsonValueKind.Object);
        Printed = label is JsonObject state && StrictJson.Text(state["status"]) == NativeCatalog.PrintedStatus;
        PrintedAt = Printed && DateTimeOffset.TryParse(StrictJson.Text(label!["printedAt"]), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var at) ? at : null;
    }

    public string RecordId { get; }
    public string Id { get; }
    /// <summary>The first line of the place: the city, else the place of the location, else the German name.</summary>
    public string Place { get; }
    public string German { get; }
    public string Year { get; }
    public string Title { get; }
    public IReadOnlyList<string> Tags { get; }
    public bool Printed { get; }
    public DateTimeOffset? PrintedAt { get; }
    /// <summary>The state has an unusual shape. It is kept and the record counts as not printed.</summary>
    public bool Unusual { get; }
    internal int Order { get; }
    internal double? Number { get; }

    internal bool HasPlace(string key) => _place.Contains(key, StringComparison.Ordinal) || _german.Contains(key, StringComparison.Ordinal);
    internal bool HasTag(string key) => _tags.Contains(key);

    internal static string Key(string text) => CatalogSearch.Fold(text).Trim();
    internal static string Tag(string text) => Line(text);
    /// <summary>A label has no line breaks of its own.</summary>
    private static string Line(string text) => string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    /// <summary>The limit of 1.7.0. The cut falls between whole characters, so an accent never loses its letter.</summary>
    private static string Short(string text)
    {
        string[] letters = PrintLetters.Of(text);
        if (letters.Sum(l => l.Length) <= MaxPlace) return string.Concat(letters);
        int kept = 0, length = 0;
        while (length + letters[kept].Length < MaxPlace) length += letters[kept++].Length;
        return string.Concat(letters.Take(kept)).TrimEnd() + "…";
    }

    /// <summary>A year starts the text, as parseInt reads it: "1912?" is 1912, "cca 1912" has none.</summary>
    private static string YearOf(string text)
    {
        string raw = LegacyContract.Trim(text);
        int sign = raw.StartsWith('-') || raw.StartsWith('+') ? 1 : 0, end = sign;
        while (end < raw.Length && char.IsAsciiDigit(raw[end])) end++;
        return end == sign || !long.TryParse(raw.AsSpan(0, end), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long year) || year == 0 ? "" : year.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>Numbered labels of the test page.</summary>
    public static LabelRecord Sample(int number) => new(new CatalogItem(new JsonObject { ["id"] = number.ToString(CultureInfo.InvariantCulture) }), number);
}

public enum PrintedFilter { All, Unprinted, Printed }

/// <summary>The choice of labels. Empty texts choose everything; all conditions hold together.</summary>
public sealed record LabelFilter(string Place = "", string Tag = "", PrintedFilter Status = PrintedFilter.All, string From = "", string To = "")
{
    /// <summary>The bounds as they are used, the lower one first.</summary>
    public (double? From, double? To, bool Swapped, bool FromInvalid, bool ToInvalid) Range()
    {
        double? from = Bound(From, out bool fromInvalid), to = Bound(To, out bool toInvalid);
        return from > to ? (to, from, true, fromInvalid, toInvalid) : (from, to, false, fromInvalid, toInvalid);

        static double? Bound(string text, out bool invalid)
        {
            bool number = text.AsSpan().IndexOfAnyInRange('0', '9') >= 0;
            invalid = !number && text.Trim().Length > 0;
            return number ? CatalogSearch.NumberOf(text) : null;
        }
    }
}

/// <summary>The labels of one version of a catalogue, ordered by the number in the ID as 1.7.0 prints them.</summary>
public sealed class LabelCatalog
{
    public LabelCatalog(NativeCatalog catalog, CancellationToken token = default)
    {
        var byName = StringComparer.Create(CultureInfo.GetCultureInfo("cs-CZ"), CompareOptions.IgnoreCase | CompareOptions.NumericOrdering);
        var records = new List<LabelRecord>();
        foreach (var item in catalog.Items)
        {
            token.ThrowIfCancellationRequested();
            records.Add(new(item, records.Count));
        }
        Records = [.. records.OrderBy(r => r.Number ?? 0).ThenBy(r => r.Id, byName).ThenBy(r => r.Order)];
        Places = [.. records.SelectMany(r => new[] { r.Place, r.German }).Where(p => p.Length > 0).GroupBy(p => p, byName).Select(g => g.First()).Order(byName)];
        Tags = [.. records.SelectMany(r => r.Tags).GroupBy(t => t.ToLowerInvariant(), StringComparer.Ordinal).Select(g => g.First()).Order(byName)];
        Stored = catalog.Catalog["printSettings"]?.DeepClone();
        Settings = LabelSettings.Read(Stored);
    }

    public IReadOnlyList<LabelRecord> Records { get; }
    public IReadOnlyList<string> Places { get; }
    public IReadOnlyList<string> Tags { get; }
    public LabelSettings Settings { get; }
    internal JsonNode? Stored { get; }
    public IReadOnlyList<string> ReplacedSettings => LabelSettings.Replaced(Stored);

    public IReadOnlyList<LabelRecord> Choose(LabelFilter filter)
    {
        var (from, to, _, fromInvalid, toInvalid) = filter.Range();
        // A bound without a number must not quietly mean "everything".
        if (fromInvalid || toInvalid) return [];
        string place = LabelRecord.Key(filter.Place), tag = LabelRecord.Tag(filter.Tag).ToLowerInvariant();
        return [.. Records.Where(r => (filter.Status == PrintedFilter.All || r.Printed == (filter.Status == PrintedFilter.Printed))
            && (from == null || r.Number >= from) && (to == null || r.Number <= to)
            && (place.Length == 0 || r.HasPlace(place)) && (tag.Length == 0 || r.HasTag(tag)))];
    }
}

/// <param name="Records">Records of the change that exist.</param>
/// <param name="Already">Those that have the wanted state before the change. Marking gives them a new time, as in 1.7.0.</param>
/// <param name="Kept">Those whose state has an unusual shape, so they stay as they are.</param>
/// <param name="Missing">Records that are no longer in the catalogue. Any of them refuses the whole change.</param>
public sealed record PrintedImpact(int Records, int Already, int Kept, int Missing)
{
    /// <summary>How many records the change writes to.</summary>
    public int Changed(bool printed) => printed ? Records - Kept : Records - Kept - Already;
}

public sealed partial class NativeCatalog
{
    internal const string PrintedStatus = "printed";

    /// <summary>
    /// Stores the settings of the label print into the section of 1.7.0. Only fields with another meaning are written, unknown
    /// members stay. A section of an unusual shape is not replaced.
    /// </summary>
    public void SetPrintSettings(LabelSettings settings)
    {
        if (settings.Problems() is [var problem, ..]) throw new MigrationException("labelSettings", problem.Message);
        var stored = Catalog["printSettings"];
        if (stored is not (null or JsonObject)) throw Unusual();
        var root = stored as JsonObject;
        foreach (string path in (string[])["labels", "typography", "typography.id", "typography.city", "typography.de"])
            if (root != null && LabelSettings.Section(root, path) is not (null or JsonObject)) throw Unusual();
        foreach (var (path, name, get) in LabelSettings.Fields)
        {
            var value = get(settings);
            var section = root == null ? null : LabelSettings.Section(root, path) as JsonObject;
            // What is not stored means the default and may stay so.
            if (StrictJson.Kind(section?[name]) == JsonValueKind.Null ? LabelSettings.Same(get(LabelSettings.Default), value) : LabelSettings.Same(section![name], value)) continue;
            if (root == null) Catalog["printSettings"] = root = new JsonObject { ["version"] = 1 };
            if (section == null)
            {
                section = root;
                foreach (string part in path.Split('.')) { if (section[part] is not JsonObject next) section[part] = next = []; section = next; }
            }
            section[name] = value;
        }

        static MigrationException Unusual() => new("unusualPrint", "Nastavení tisku má v katalogu neobvyklou podobu, proto se nemění.");
    }

    /// <summary>What <see cref="SetPrinted"/> would do, without doing it.</summary>
    public PrintedImpact PreviewPrinted(IReadOnlyCollection<string> ids, bool printed)
    {
        var wanted = ids.ToHashSet(StringComparer.Ordinal);
        int records = 0, already = 0, kept = 0;
        foreach (var item in Items)
        {
            if (!wanted.Contains(item.Id)) continue;
            records++;
            var label = item.Raw["label"];
            if (StrictJson.Kind(label) is not (JsonValueKind.Null or JsonValueKind.Object)) kept++;
            else if ((label is JsonObject state && StrictJson.Text(state["status"]) == PrintedStatus) == printed) already++;
        }
        return new(records, already, kept, wanted.Count - records);
    }

    /// <summary>
    /// Marks the labels of the records as printed, or takes the mark back. Nothing else of a record changes, not even the time of
    /// its last edit. Unknown members of the state stay; an empty state is removed as in 1.7.0.
    /// </summary>
    public PrintedImpact SetPrinted(IReadOnlyCollection<string> ids, bool printed, DateTimeOffset now)
    {
        var impact = PreviewPrinted(ids, printed);
        if (impact.Missing > 0) throw new MigrationException("recordMissing", "Některý z vybraných záznamů už v katalogu není. Nic nebylo uloženo.");
        var wanted = ids.ToHashSet(StringComparer.Ordinal);
        foreach (var record in Items.Where(i => wanted.Contains(i.Id)).Select(i => i.Raw).ToArray())
        {
            if (StrictJson.Kind(record["label"]) is not (JsonValueKind.Null or JsonValueKind.Object)) continue;
            var label = record["label"] as JsonObject;
            if (printed)
            {
                if (label == null) record["label"] = label = [];
                label["status"] = PrintedStatus;
                label["printedAt"] = RecordDraft.Time(now);
            }
            else if (label != null && StrictJson.Text(label["status"]) == PrintedStatus)
            {
                label.Remove("status");
                label.Remove("printedAt");
                if (label.Count == 0) record.Remove("label");
            }
        }
        return impact;
    }
}

/// <summary>Sizes on paper and in the points of a device.</summary>
public static class PrintUnits
{
    public const double MmPerInch = 25.4;
    public static double Pixels(double mm, double dpi) => mm / MmPerInch * dpi;
    public static double Millimeters(double pixels, double dpi) => pixels / dpi * MmPerInch;
    /// <summary>System.Drawing.Printing counts papers and margins in hundredths of an inch.</summary>
    public static double FromHundredths(double value) => value * MmPerInch / 100;
}
