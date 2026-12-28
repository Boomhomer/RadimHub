using System.Text;
using System.Text.Json.Nodes;

namespace RadimHub.Archivist;

/// <summary>What one batch asks of every chosen record. Null and empty lists mean: leave it.</summary>
public sealed record BulkEdit
{
    public string? Category { get; init; }
    public string? Type { get; init; }
    public string? City { get; init; }
    public string? GermanName { get; init; }
    public string? Country { get; init; }
    public string? Year { get; init; }
    public string? Label { get; init; }
    public string? GermanLabel { get; init; }
    /// <summary>The city, its German name, the country, the year and the place are written only where nothing is. As in 1.7.0 it does not concern the period and the type.</summary>
    public bool OnlyEmpty { get; init; }
    public IReadOnlyList<string> AddTags { get; init; } = [];
    public IReadOnlyList<string> RemoveTags { get; init; } = [];
    /// <summary>The title is made again from the values after the change.</summary>
    public bool Titles { get; init; }
    public bool? Wanted { get; init; }

    internal IEnumerable<(string Path, string Value, bool Optional)> Values => new (string Path, string? Value, bool Optional)[]
    {
        ("category", Category, false), ("documentType", Type, false), ("city", City, true), ("germanName", GermanName, true), ("country", Country, true), ("year", Year, true), (RecordSchema.Place + "label", Label, true), (RecordSchema.Place + "germanLabel", GermanLabel, true)
    }.Where(v => !string.IsNullOrWhiteSpace(v.Value)).Select(v => (v.Path, v.Value!.Trim(), v.Optional));

    public bool IsEmpty => !Values.Any() && AddTags.Count == 0 && RemoveTags.Count == 0 && !Titles && Wanted == null;
}

/// <param name="Path">The field, "tags", "title" or "wishlist".</param>
/// <param name="Records">Records whose value changes.</param>
/// <param name="Overwritten">Those of them that had another value before.</param>
public sealed record BulkField(string Path, int Records, int Overwritten);

/// <summary>
/// The prepared batch: a draft for every record that would change. The same drafts are then written, so what the preview says
/// is what happens. Nothing is written before <see cref="NativeCatalog.Apply"/>, and that is one commit for all records.
/// </summary>
public sealed class BulkPlan
{
    private BulkPlan(int selected, IReadOnlyList<RecordDraft> drafts, IReadOnlyList<BulkField> fields, int kept, IReadOnlyList<DraftProblem> problems, IReadOnlyList<(string, string, string, string)> samples) =>
        (Selected, Drafts, Fields, Kept, Problems, Samples) = (selected, drafts, fields, kept, problems, samples);

    public int Selected { get; }
    public int Changed => Drafts.Count;
    public IReadOnlyList<BulkField> Fields { get; }
    /// <summary>Records where a stored value has an unusual shape, so a part of the request leaves them as they are.</summary>
    public int Kept { get; }
    /// <summary>Why the request cannot be written at all, such as half a character in a value.</summary>
    public IReadOnlyList<DraftProblem> Problems { get; }
    /// <summary>The first changes as ID, field, value before and after.</summary>
    public IReadOnlyList<(string Id, string Path, string Before, string After)> Samples { get; }
    internal IReadOnlyList<RecordDraft> Drafts { get; }

    public static BulkPlan Create(IEnumerable<CatalogItem> items, BulkEdit edit, CancellationToken token = default)
    {
        const int Shown = 20, MaxProblems = 20;
        var drafts = new List<RecordDraft>();
        var counts = new Dictionary<string, (int Records, int Overwritten)>(StringComparer.Ordinal);
        var samples = new List<(string, string, string, string)>();
        var problems = new List<DraftProblem>();
        var seenProblems = new HashSet<(string Path, string Message)>();
        int selected = 0, kept = 0;
        foreach (var item in items)
        {
            token.ThrowIfCancellationRequested();
            selected++;
            var draft = RecordDraft.Over(item);
            bool unusual = false;
            foreach (var (path, value, optional) in edit.Values)
                if (!draft.CanEdit(path)) unusual = true;
                else if (!(edit.OnlyEmpty && optional && draft.Text(path).Trim().Length > 0)) draft.SetText(path, value);
            if (edit.AddTags.Count + edit.RemoveTags.Count > 0)
                if (draft.TagsStored != TagsShape.List) unusual = true;
                else
                {
                    for (int i = draft.Tags.Count - 1; i >= 0; i--) if (edit.RemoveTags.Contains(draft.Tags[i], StringComparer.Ordinal)) draft.RemoveTag(i);
                    foreach (string tag in edit.AddTags) draft.AddTags(tag);
                }
            if (edit.Wanted is { } wanted) { if (!draft.CanEdit("wishlist")) unusual = true; else if (item.IsWishlist != wanted) draft.SetFlag("wishlist", wanted); }
            if (edit.Titles) { if (draft.CanEdit("title")) draft.SetText("title", TitleOf(draft)); else unusual = true; }
            if (unusual) kept++;
            if (!draft.IsDirty) continue;
            drafts.Add(draft);
            if (problems.Count < MaxProblems)
                foreach (var problem in draft.Problems())
                    if (seenProblems.Add((problem.Path, problem.Message)))
                    {
                        problems.Add(problem);
                        if (problems.Count >= MaxProblems) break;
                    }
            foreach (string path in draft.Changed)
            {
                string before = Before(item, path);
                var (records, overwritten) = counts.GetValueOrDefault(path);
                counts[path] = (records + 1, overwritten + (before.Trim().Length > 0 && path is not ("tags" or "wishlist") ? 1 : 0));
                if (samples.Count < Shown) samples.Add((item.Id, path, before, path == "tags" ? string.Join(", ", draft.Tags) : draft.Text(path)));
            }
        }
        return new(selected, drafts, [.. counts.Select(c => new BulkField(c.Key, c.Value.Records, c.Value.Overwritten))], kept, problems, samples);

        static string Before(CatalogItem item, string path)
        {
            if (path == "tags") return string.Join(", ", item.Tags);
            var value = path.StartsWith(RecordSchema.Place, StringComparison.Ordinal) ? (item.Raw["location"] as JsonObject)?[path[RecordSchema.Place.Length..]] : item.Raw[path];
            return StrictJson.Text(value) ?? value?.ToJsonString() ?? "";
        }
    }

    /// <summary>
    /// Natural descriptive title from available place, motif/type and period, without ID, underscores or technical codes (RV-04B).
    /// Returns an empty string when no descriptive fields are present.
    /// </summary>
    public static string TitleOf(RecordDraft draft, string? id = null)
    {
        static string Clean(string? value)
        {
            if (string.IsNullOrWhiteSpace(value)) return "";
            return string.Join(' ', value.Trim().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        }

        string city = Clean(draft.Text("city"));
        string place = Clean(draft.Text(RecordSchema.Place + "label"));
        if (place.Length == 0) place = Clean(draft.Text(RecordSchema.Place + "germanLabel"));
        if (place.Length == 0 && draft.Type == "photograph") place = Clean(draft.Text(RecordSchema.Details + "photoPlace"));
        string country = Clean(draft.Text("country"));

        string subject = draft.Type switch
        {
            "invoice" => Clean(draft.Text(RecordSchema.Details + "subject")),
            "photograph" => FirstLine(draft.Text(RecordSchema.Details + "sceneDescription"), 60),
            _ => ""
        };
        if (subject.Length == 0 && draft.Type == "invoice") subject = Clean(draft.Text(RecordSchema.Details + "issuerCompany"));

        string typeLabel = draft.Type switch
        {
            "correspondenceCard" => "Korespondenční lístek",
            "letter" => "Dopis",
            "photograph" => "Fotografie",
            "invoice" => "Faktura",
            _ => ""
        };

        var headParts = new List<string>(3);
        if (city.Length > 0) headParts.Add(city);
        else if (country.Length > 0 && place.Length == 0) headParts.Add(country);

        if (place.Length > 0 && !place.Equals(city, StringComparison.OrdinalIgnoreCase)) headParts.Add(place);
        if (subject.Length > 0 && !headParts.Any(p => p.Equals(subject, StringComparison.OrdinalIgnoreCase))) headParts.Add(subject);
        else if (typeLabel.Length > 0 && headParts.Count < 2) headParts.Add(typeLabel);

        string period = Clean(draft.Text("year"));
        if (period.Length == 0)
            period = draft.Text("category").Trim() switch
            {
                "pre1945" => "před 1945",
                "post1945" => "po 1945",
                "unknown" or "" => "",
                var other => Clean(other)
            };

        string head = string.Join(" – ", headParts);
        if (head.Length == 0) return period;
        return period.Length > 0 ? $"{head} ({period})" : head;

        static string FirstLine(string? value, int maxLen)
        {
            if (string.IsNullOrWhiteSpace(value)) return "";
            int nl = value.IndexOfAny(['\r', '\n']);
            string line = Clean(nl >= 0 ? value[..nl] : value);
            return line.Length <= maxLen ? line : line[..maxLen].TrimEnd();
        }
    }

    /// <summary>Recognizes legacy 1.7.0 generated titles matching "^&lt;ID&gt;_" without spaces or diacritics.</summary>
    public static bool IsLegacyGeneratedTitle(string? id, string? title)
    {
        if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(title)) return false;
        if (!title.StartsWith(id + "_", StringComparison.Ordinal) || title.Length <= id.Length + 1) return false;
        foreach (char c in title)
            if (!(char.IsAsciiLetterOrDigit(c) || c is '_' or '-')) return false;
        return true;
    }
}

public sealed partial class NativeCatalog
{
    /// <summary>Writes the whole plan into this copy of the catalogue. A record that is gone refuses all of it.</summary>
    public void Apply(BulkPlan plan, DateTimeOffset now)
    {
        if (plan.Problems is [var problem, ..]) throw new MigrationException("bulkValue", problem.Message);
        var records = Records.Select(r => r!.AsObject()).ToDictionary(r => StrictJson.Text(r["id"])!, StringComparer.Ordinal);
        foreach (var draft in plan.Drafts)
            draft.Apply(records.GetValueOrDefault(draft.Id!) ?? throw new MigrationException("recordMissing", "Některý z vybraných záznamů už v katalogu není. Nic nebylo uloženo."), now);
    }
}
