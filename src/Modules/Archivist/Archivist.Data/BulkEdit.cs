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
    /// <summary>The city, its German name, the country, the year and the place are written only where nothing is. As in 1.7.0 it does not concern the period and the type.</summary>
    public bool OnlyEmpty { get; init; }
    public IReadOnlyList<string> AddTags { get; init; } = [];
    public IReadOnlyList<string> RemoveTags { get; init; } = [];
    /// <summary>The title is made again from the values after the change.</summary>
    public bool Titles { get; init; }
    public bool? Wanted { get; init; }

    internal IEnumerable<(string Path, string Value, bool Optional)> Values => new (string Path, string? Value, bool Optional)[]
    {
        ("category", Category, false), ("documentType", Type, false), ("city", City, true), ("germanName", GermanName, true), ("country", Country, true), ("year", Year, true), (RecordSchema.Place + "label", Label, true)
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

    /// <summary>The title that 1.7.0 makes from the ID, the city, the country, the type and the period, as it names image files.</summary>
    public static string TitleOf(RecordDraft draft, string? id = null)
    {
        string type = draft.Type switch { "correspondenceCard" => "listek", "letter" => "dopis", "photograph" => "fotografie", "invoice" => "faktura", _ => "" };
        return string.Join('_', new[] { id ?? draft.Id ?? "", draft.Text("city"), draft.Text("country"), type, draft.Text("category") }.Where(p => !string.IsNullOrWhiteSpace(p)).Select(Part).Where(p => p.Length > 0));

        static string Part(string text)
        {
            string plain;
            try { plain = text.Trim().Normalize(NormalizationForm.FormD); } catch (ArgumentException) { plain = text.Trim(); }
            var part = new StringBuilder();
            bool space = false;
            foreach (char c in plain)
            {
                if (char.IsWhiteSpace(c)) { if (!space) part.Append('_'); space = true; continue; }
                space = false;
                if (char.IsAsciiLetterOrDigit(c) || c is '_' or '-') part.Append(c);
            }
            return part.ToString();
        }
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
