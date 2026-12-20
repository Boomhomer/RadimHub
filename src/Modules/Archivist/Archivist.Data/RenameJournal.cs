using System.Text.Json;
using System.Text.Json.Nodes;

namespace RadimHub.Archivist;

/// <summary>One rename of the journal. Everything here was checked, see <see cref="RenameJournal.Read"/>.</summary>
/// <param name="Source">The entry exactly as it is in the file.</param>
internal sealed record RenameJournalEntry(string State, string RecordId, string Role, string OldPath, string NewPath, string NewName, string? TempPath, string? ComponentId, string? PageId, string Sha256, JsonObject Source)
{
    /// <summary>The old and the new name are one file on Windows, they differ only in the case of letters.</summary>
    public bool CaseOnly => TempPath != null;
}

/// <summary>
/// The journal of a rename of images (R3) as the recovery may use it. AR07A-RV-04: it is read as a whole or not at all. A journal
/// that is not exactly what the application writes proves nothing about the files, so nothing in it is left out, repaired or
/// replaced by a default; the refusal comes before the first change and the file stays as it is.
/// <para>Two versions were ever written:</para>
/// <list type="bullet">
/// <item><b>1</b> (the first AR-06A): the list <c>renamed</c> without the name of the catalogue, states and SHA-256. It was
/// written empty before the first move. A list that names files cannot be verified and is never recovered automatically.</item>
/// <item><b>2</b>: the list <c>entries</c>, never empty, every entry with its state and SHA-256.</item>
/// </list>
/// </summary>
internal sealed record RenameJournal(int Version, string? CatalogName, string MediaFolder, IReadOnlyList<RenameJournalEntry> Entries)
{
    internal const int Current = 2;

    private static readonly string[] States = ["planned", "movingToTemp", "movedToTemp", "movingToTarget", "renamed", "rollingBack", "rolledBack", "failed", "skipped"];
    private static readonly string[] Root1 = ["version", "updatedAt", "mediaFolder", "renamed"], Root2 = ["version", "updatedAt", "catalogName", "mediaFolder", "entries"];
    private static readonly string[] Entry1 = ["recordId", "role", "oldRelativePath", "newRelativePath", "newFileName"],
        Entry2 = [.. Entry1, "sourceSha256", "isCaseOnly", "state", "tempRelativePath", "componentId", "pageId"];

    /// <exception cref="MigrationException">The journal cannot be used. The message is for the user and says why.</exception>
    internal static RenameJournal Read(ReadOnlyMemory<byte> bytes)
    {
        JsonNode node;
        try { node = StrictJson.Parse(bytes); } catch (MigrationException error) { throw Damaged(error.Message); }
        if (node is not JsonObject doc) throw Damaged("Soubor neobsahuje záznam.");
        if (StrictJson.Kind(doc["version"]) != JsonValueKind.Number) throw Damaged("Chybí číslo verze.");
        string version = doc["version"]!.ToJsonString();
        if (version is not ("1" or "2")) throw new MigrationException("journalVersion", $"Záznam o přejmenování má nepodporovanou verzi {Shown(version)}. Zotavení se neprovedlo a nic se nezměnilo.");
        bool first = version == "1";
        Known(doc, first ? Root1 : Root2, "Záznam");
        if (doc.ContainsKey("updatedAt") && StrictJson.Text(doc["updatedAt"]) == null) throw Damaged("Neplatný čas záznamu.");
        string? catalog = first ? null : Required(doc, "catalogName", "Chybí název katalogu.");
        string media = Required(doc, "mediaFolder", "Chybí složka médií.");
        string list = first ? "renamed" : "entries";
        if (!doc.ContainsKey(list)) throw Damaged("Chybí seznam položek.");
        if (doc[list] is not JsonArray array) throw Damaged("Seznam položek není seznam.");
        if (array.Count == 0 && !first) throw Damaged("Seznam položek je prázdný.");

        var entries = new List<RenameJournalEntry>(array.Count);
        HashSet<string> slots = new(StringComparer.Ordinal), olds = new(StringComparer.OrdinalIgnoreCase), news = new(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < array.Count; i++)
        {
            string where = $"Položka {i + 1}";
            if (array[i] is not JsonObject item) throw Damaged($"{where} není platná.");
            var entry = Entry(item, first, where);
            if (!slots.Add(entry.Role + "\n" + entry.RecordId) || !olds.Add(entry.OldPath) || !news.Add(entry.NewPath)) throw Damaged($"{where} opakuje jinou položku.");
            entries.Add(entry);
        }
        // Only after the whole list is known to be sound: an entry without a proof of its file is a reason of its own.
        int unproved = entries.FindIndex(e => e.Sha256.Length == 0);
        if (unproved >= 0)
            throw new MigrationException("journalSha", $"V záznamu o přejmenování chybí u položky {unproved + 1} platný otisk SHA-256, proto nejde ověřit, že jde o tentýž soubor. Zotavení se neprovedlo a nic se nezměnilo.");
        return new(first ? 1 : 2, catalog, media, entries);
    }

    private static RenameJournalEntry Entry(JsonObject item, bool first, string where)
    {
        Known(item, first ? Entry1 : Entry2, where);
        string Need(string name) => Required(item, name, $"{where} nemá platný údaj {name}.");
        string? Maybe(string name) => item.ContainsKey(name) ? Need(name) : null;

        string recordId = Need("recordId"), role = Need("role"), newName = Need("newFileName");
        var (oldFolder, oldName, oldPath) = Place("oldRelativePath");
        var (newFolder, lastName, newPath) = Place("newRelativePath");
        // R3 renames a file in its folder; it never moves it to another one.
        if (oldFolder != newFolder || lastName != newName || oldName == newName) throw Damaged($"{where} má názvy, které k sobě nepatří.");
        if (!IsRole(role)) throw Damaged($"{where} nemá platnou stranu obrázku.");
        bool caseOnly = oldName.Equals(newName, StringComparison.OrdinalIgnoreCase);
        // Version 1 has none of the following; without a SHA-256 it is never recovered automatically.
        if (first) return new("renamed", recordId, role, oldPath, newPath, newName, null, null, null, "", item);

        string state = Need("state");
        if (!States.Contains(state, StringComparer.Ordinal)) throw Damaged($"{where} má neznámý stav „{Shown(state)}“.");
        if (item.ContainsKey("isCaseOnly") && StrictJson.Kind(item["isCaseOnly"]) != (caseOnly ? JsonValueKind.True : JsonValueKind.False)) throw Damaged($"{where} neodpovídá svým názvům.");
        string? temp = null;
        if (item.ContainsKey("tempRelativePath"))
        {
            (string folder, string name, temp) = Place("tempRelativePath");
            if (folder != oldFolder || !name.StartsWith(".ar06a-case-", StringComparison.Ordinal) || !name.EndsWith(".tmp", StringComparison.Ordinal)) throw Damaged($"{where} má neplatný dočasný název.");
        }
        if (caseOnly != (temp != null) || state is "movingToTemp" or "movedToTemp" && !caseOnly || state == "movingToTarget" && caseOnly) throw Damaged($"{where} má stav, který neodpovídá jejímu přesunu.");
        string? component = Maybe("componentId"), page = Maybe("pageId");
        bool part = role is not ("front" or "back");
        if (part != (component != null) || part != (page != null)) throw Damaged($"{where} nemá platné označení součásti a strany.");
        string sha = item.ContainsKey("sourceSha256") && StrictJson.Text(item["sourceSha256"]) is { Length: 64 } text && text.All(char.IsAsciiHexDigit) ? text : "";
        return new(state, recordId, role, oldPath, newPath, newName, temp, component, page, sha, item);

        (string Folder, string Name, string Path) Place(string name)
        {
            string path = Need(name);
            if (RelativePath.Refusal(path, out var parts) != null || string.Join('/', parts) != path) throw Damaged($"{where} má neplatnou cestu {name}.");
            return (string.Join('/', parts[..^1]), parts[^1], path);
        }
    }

    /// <summary>front, back, or components/i/pages/j, see <see cref="MediaSlot"/>.</summary>
    private static bool IsRole(string role) =>
        role is "front" or "back" || role.Split('/') is ["components", var i, "pages", var j] && IsIndex(i) && IsIndex(j);
    private static bool IsIndex(string text) => text.Length is > 0 and < 10 && text.All(char.IsAsciiDigit) && (text.Length == 1 || text[0] != '0');

    private static void Known(JsonObject item, string[] names, string where)
    {
        foreach (var (name, _) in item)
            if (!names.Contains(name, StringComparer.Ordinal)) throw Damaged($"{where} obsahuje neznámý údaj „{Shown(name)}“.");
    }

    private static string Required(JsonObject item, string name, string problem) =>
        StrictJson.Text(item[name]) is { } text && !string.IsNullOrWhiteSpace(text) ? text : throw Damaged(problem);

    // What comes from a damaged file is shown, but never long or over more lines.
    private static string Shown(string text) => new([.. text.Take(40).Select(c => char.IsControl(c) ? ' ' : c)]);

    private static MigrationException Damaged(string reason) => new("journalDamaged", $"Záznam o přejmenování je poškozený. {reason} Zotavení se neprovedlo a nic se nezměnilo.");
}
