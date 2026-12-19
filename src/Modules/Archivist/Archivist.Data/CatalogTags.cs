using System.Text.Json;
using System.Text.Json.Nodes;

namespace RadimHub.Archivist;

/// <summary>The look of a tag as 1.7.0 stores it. A colour is #rgb or #rrggbb, null means the default one.</summary>
public sealed record TagStyle(string? Color, string? Text, string? Border, string? Shadow, string Icon)
{
    public static readonly TagStyle None = new(null, null, null, null, "");

    public static string? ColorOf(string? text) => text?.Trim() is { Length: 4 or 7 } color && color[0] == '#' && color.Skip(1).All(char.IsAsciiHexDigit) ? color : null;
    /// <summary>At most two characters, as in 1.7.0.</summary>
    public static string IconOf(string? text) => string.Concat((text ?? "").Trim().EnumerateRunes().Take(2));
}

/// <param name="Records">Records with exactly this text among their tags.</param>
/// <param name="HasStyle">Something is stored about its look, also when no record uses the tag.</param>
/// <param name="Unusual">What is stored about the look has an unusual shape, so it is only kept.</param>
public sealed record TagInfo(string Name, int Records, TagStyle Style, bool HasStyle, bool Unusual);

/// <param name="Records">Records whose tag changes its name.</param>
/// <param name="Both">Those of them that have the new name already, so the two become one.</param>
/// <param name="Existing">Records that have the new name before the change.</param>
/// <param name="Kept">Records with this tag inside an old text or another unusual shape. They stay as they are.</param>
/// <param name="StyleKept">True when one of the stored styles has an unusual shape and cannot be safely merged, so the source style stays preserved under its original key.</param>
public sealed record TagImpact(int Records, int Both, int Existing, int Kept, bool StyleKept = false);

/// <summary>
/// Management of tags. A tag is its exact text: "Ulice" and "ulice" are two tags until the user renames one to the other.
/// </summary>
public sealed partial class NativeCatalog
{
    private static readonly string[] StyleFields = ["color", "textColor", "borderColor", "textShadowColor"];

    public IReadOnlyList<TagInfo> DescribeTags()
    {
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var item in Items)
            foreach (string tag in item.Tags.Distinct(StringComparer.Ordinal)) counts[tag] = counts.GetValueOrDefault(tag) + 1;
        var styles = Catalog["tagStyles"] as JsonObject;
        foreach (var (name, _) in styles ?? []) counts.TryAdd(name, 0);
        return [.. counts.Select(c =>
        {
            JsonNode? stored = null;
            bool has = styles?.TryGetPropertyValue(c.Key, out stored) == true;
            return new TagInfo(c.Key, c.Value, Style(stored as JsonObject), has, has && stored is not JsonObject);
        })];
    }

    private static TagStyle Style(JsonObject? stored) => stored == null ? TagStyle.None
        : new(Color(stored, 0), Color(stored, 1), Color(stored, 2), Color(stored, 3), TagStyle.IconOf(StrictJson.Text(stored["icon"])));
    private static string? Color(JsonObject stored, int field) => TagStyle.ColorOf(StrictJson.Text(stored[StyleFields[field]]));

    /// <summary>Null when the text can be the name of one tag.</summary>
    public static string? TagNameProblem(string name) => name.Trim().Length == 0 ? "Zadejte název štítku."
        : RecordDraft.SplitTags(name) is not [var only] || only != name.Trim() ? "Název štítku je jeden text bez čárky, středníku a dvojitých mezer."
        : RecordDraft.IsWhole(name) ? null : "Název obsahuje neúplný znak. Napište ho znovu.";

    public TagImpact PreviewRename(string from, string to)
    {
        int records = 0, both = 0, existing = 0, kept = 0;
        foreach (var item in Items)
        {
            string[] tags = [.. item.Tags];
            bool source = tags.Contains(from, StringComparer.Ordinal), target = tags.Contains(to, StringComparer.Ordinal);
            if (target) existing++;
            if (!source) continue;
            if (item.Raw["tags"] is not JsonArray) { kept++; continue; }
            records++;
            if (target) both++;
        }
        bool styleKept = from != to && HasUnmergeableStyle(from, to);
        return new(records, both, existing, kept, styleKept);
    }

    private bool HasUnmergeableStyle(string from, string to) =>
        Catalog["tagStyles"] is JsonObject styles
        && styles.TryGetPropertyValue(from, out var moved) && moved != null
        && styles.TryGetPropertyValue(to, out var own) && own != null
        && (own is not JsonObject || moved is not JsonObject);

    /// <summary>
    /// Renames the tag in every record with a list of tags; where the new name already is, one of the two stays. The look goes
    /// with the name. A tag that has a look of its own keeps it, the renamed one only completes what is missing.
    /// When either stored style has an unusual non-object shape and cannot be safely merged, both styles are preserved without loss.
    /// </summary>
    public TagImpact RenameTag(string from, string to, DateTimeOffset now)
    {
        to = to.Trim();
        if (TagNameProblem(to) is { } problem) throw new MigrationException("tagName", problem);
        var impact = PreviewRename(from, to);
        if (from == to) return impact;
        foreach (var item in Items.Where(i => i.Raw["tags"] is JsonArray && i.Tags.Contains(from, StringComparer.Ordinal)).ToArray())
        {
            var tags = item.Raw["tags"]!.AsArray();
            bool there = item.Tags.Contains(to, StringComparer.Ordinal);
            for (int i = 0; i < tags.Count; i++)
            {
                if (StrictJson.Text(tags[i]) != from) continue;
                if (there) tags.RemoveAt(i--); else { tags[i] = to; there = true; }
            }
            item.Raw["updatedAt"] = RecordDraft.Time(now);
        }
        if (Catalog["tagStyles"] is JsonObject styles && styles.TryGetPropertyValue(from, out var moved))
        {
            bool keepSourceStyle = impact.Kept > 0;
            if (!styles.TryGetPropertyValue(to, out var own) || own == null) styles[to] = moved?.DeepClone();
            else if (own is JsonObject target && moved is JsonObject source)
            {
                foreach (var (field, value) in source)
                    if (!target.TryGetPropertyValue(field, out var has) || StrictJson.Kind(has) == JsonValueKind.Null || field == "icon" && StrictJson.Text(has) == "") target[field] = value?.DeepClone();
            }
            else if (moved != null)
                keepSourceStyle = true;
            // Records with an old text still use the former name, and unmergeable unusual styles must not be silently dropped.
            if (!keepSourceStyle) styles.Remove(from);
        }
        return impact;
    }

    /// <summary>Stores the look of a tag, unknown members of it stay. Null removes everything that is stored about the look.</summary>
    public void SetTagStyle(string name, TagStyle? style)
    {
        if (Catalog["tagStyles"] is null)
        {
            if (style == null) return;
            Catalog["tagStyles"] = new JsonObject();
        }
        if (Catalog["tagStyles"] is not JsonObject styles) throw new MigrationException("unusualStyles", "Vzhled štítků má v katalogu neobvyklou podobu, proto se nemění.");
        if (style == null) { styles.Remove(name); return; }
        if (styles[name] is not (null or JsonObject)) throw new MigrationException("unusualStyles", "Vzhled tohoto štítku má neobvyklou podobu, proto se nemění.");
        if (styles[name] is not JsonObject stored) styles[name] = stored = [];
        string?[] colors = [style.Color, style.Text, style.Border, style.Shadow];
        for (int i = 0; i < colors.Length; i++)
            if (Color(stored, i) != TagStyle.ColorOf(colors[i]) || !stored.ContainsKey(StyleFields[i])) stored[StyleFields[i]] = TagStyle.ColorOf(colors[i]);
        if (TagStyle.IconOf(StrictJson.Text(stored["icon"])) != TagStyle.IconOf(style.Icon) || !stored.ContainsKey("icon")) stored["icon"] = TagStyle.IconOf(style.Icon);
    }
}
