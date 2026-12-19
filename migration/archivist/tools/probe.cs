#:property PublishAot=false
#:package Microsoft.Data.Sqlite@10.0.15
// AR-02: isolated experiments behind docs/ARCHIVIST_AUDIT.md. Not production code; it is in no solution and no Shell build.
// dotnet run probe.cs -- roundtrip <in.json> <out.json> | paths <paths.json> | storage <in.json> <temp dir> | media <count> <KiB> <temp dir>
using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Microsoft.Data.Sqlite;

Console.OutputEncoding = Encoding.UTF8;
var write = new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
switch (args[0])
{
    case "roundtrip": RoundTrip(args[1], args[2]); break;
    case "paths": Paths(args[1]); break;
    case "storage": Storage(args[1], args[2]); break;
    case "media": Media(int.Parse(args[1]), int.Parse(args[2]), args[3]); break;
}

JsonNode Parse(byte[] bytes) => JsonNode.Parse(bytes, documentOptions: new() { AllowDuplicateProperties = false })!;

// E2: untouched values stay raw JSON, the importer only resolves identities, one record is edited like in a detail.
void RoundTrip(string input, string output)
{
    byte[] source = File.ReadAllBytes(input);
    string before = Convert.ToHexString(SHA256.HashData(source));
    var root = Parse(source) is JsonArray bare ? new JsonObject { ["postcards"] = bare.DeepClone() } : Parse(source).AsObject();
    var original = root.DeepClone();
    Console.WriteLine($"unchanged document equal: {Differences(original, Parse(Encoding.UTF8.GetBytes(root.ToJsonString(write)))).Count == 0}");

    var records = root["postcards"]!.AsArray();
    var used = records.OfType<JsonObject>().Select(Id).OfType<string>().ToHashSet(StringComparer.Ordinal);
    var seen = new HashSet<string>(StringComparer.Ordinal);
    for (int i = 0; i < records.Count; i++)
    {
        if (records[i] is not JsonObject item) { Console.WriteLine($"report: postcards[{i}] is not a record, kept aside"); records[i] = null; continue; }
        string? id = Id(item);
        if (id is null || !seen.Add(id))
        {
            string fresh = Next(used);
            Console.WriteLine($"report: postcards[{i}] {(id is null ? "has no ID" : $"repeats {id}")}, assigned {fresh}");
            used.Add(fresh); seen.Add(fresh); item["id"] = fresh;
        }
        else if (item["id"]!.GetValueKind() != JsonValueKind.String)
        {
            Console.WriteLine($"report: postcards[{i}] ID {id} was a number, kept as text"); item["id"] = id;
        }
    }
    for (int i = records.Count - 1; i >= 0; i--) if (records[i] is null) records.RemoveAt(i);
    records[0]!["title"] = "Upravený název";
    File.WriteAllText(output, root.ToJsonString(write), new UTF8Encoding(false));
    // The reported non-records are compared as removed, so that every remaining record is compared field by field.
    var kept = original["postcards"]!.AsArray();
    for (int i = kept.Count - 1; i >= 0; i--) if (kept[i] is not JsonObject) kept.RemoveAt(i);
    var differences = Differences(original, Parse(File.ReadAllBytes(output)));
    Console.WriteLine($"differences after import + 1 edit ({differences.Count}):");
    foreach (string line in differences.Take(12)) Console.WriteLine("  " + line);
    Console.WriteLine($"source untouched: {before == Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(input)))}");

    // The alternative: strict typed records with extension data.
    try { _ = original["postcards"].Deserialize<List<TypedRecord>>(); Console.WriteLine("typed records + extension data: accepted"); }
    catch (JsonException error) { Console.WriteLine("typed records + extension data: refused, " + error.Path); }
}

static string? Id(JsonObject item) => item["id"] is JsonValue value && value.GetValueKind() is JsonValueKind.String or JsonValueKind.Number
    && item["id"]!.ToString().Trim() is { Length: > 0 } text ? text : null;

static string Next(HashSet<string> used)
{
    // After the highest number in the file; unlike 1.7.0 a freed number is never reused.
    int highest = used.Select(id => id.Length > 1 && id[0] is 'P' or 'p' && int.TryParse(id.AsSpan(1), out int n) ? n : 0).DefaultIfEmpty().Max();
    return $"P{highest + 1:D6}";
}

// Semantic equality: members unordered, arrays ordered, missing differs from null, text ordinal, numbers by value.
static List<string> Differences(JsonNode? a, JsonNode? b, string path = "$")
{
    if (a is JsonObject x && b is JsonObject y)
        return [.. x.Select(p => p.Key).Union(y.Select(p => p.Key)).SelectMany(key =>
            !x.ContainsKey(key) ? [$"{path}.{key} added"] : !y.ContainsKey(key) ? [$"{path}.{key} lost"] : Differences(x[key], y[key], $"{path}.{key}"))];
    if (a is JsonArray m && b is JsonArray n)
        return m.Count != n.Count ? [$"{path} count {m.Count} -> {n.Count}"] : [.. m.SelectMany((item, i) => Differences(item, n[i], $"{path}[{i}]"))];
    if (a is null || b is null) return a is null && b is null ? [] : [$"{path} null changed"];
    if (a.GetValueKind() != b.GetValueKind()) return [$"{path} {a.GetValueKind()} -> {b.GetValueKind()}"];
    bool same = a.GetValueKind() switch
    {
        JsonValueKind.String => string.Equals(a.GetValue<string>(), b.GetValue<string>(), StringComparison.Ordinal),
        JsonValueKind.Number => a.ToJsonString() == b.ToJsonString() || a.Deserialize<double>().Equals(b.Deserialize<double>()),
        _ => true
    };
    return same ? [] : [$"{path} {a.ToJsonString()} -> {b.ToJsonString()}"];
}

// E3: the textual gate, then the real file system (junction, Unicode normalization).
void Paths(string file)
{
    int wrong = 0;
    foreach (var item in Parse(File.ReadAllBytes(file)).AsArray())
    {
        string value = item!["value"]!.GetValue<string>(), verdict = Relative(value) is null ? "reject" : "ok";
        if (verdict != item["verdict"]!.GetValue<string>()) { wrong++; Console.WriteLine($"MISMATCH {JsonSerializer.Serialize(value)}: {verdict}"); }
    }
    Console.WriteLine($"path matrix mismatches: {wrong}");

    string work = Path.Combine(Path.GetTempPath(), "archivist-probe-" + Guid.NewGuid().ToString("N")), root = Path.Combine(work, "root"), outside = Path.Combine(work, "outside");
    Directory.CreateDirectory(root); Directory.CreateDirectory(outside);
    try
    {
        File.WriteAllText(Path.Combine(outside, "secret.jpg"), "x");
        File.WriteAllText(Path.Combine(root, "Pr\u030Ciklad.jpg"), "x");
        using (var link = Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{Path.Combine(root, "link")}\" \"{outside}\"") { RedirectStandardOutput = true, UseShellExecute = false })!) link.WaitForExit();
        Console.WriteLine($"junction readable without a check: {File.Exists(Path.Combine(root, "link", "secret.jpg"))}, with the check: {Resolve(root, "link/secret.jpg") ?? "rejected"}");
        Console.WriteLine($"NFD file by its NFD name: {Resolve(root, "Pr\u030Ciklad.jpg") is not null}, by its NFC name: {File.Exists(Path.Combine(root, "P\u0159iklad.jpg"))}, " +
            $"by a normalized index: {Directory.EnumerateFiles(root).Any(f => Path.GetFileName(f).Normalize() == "P\u0159iklad.jpg")}");
        Directory.Delete(Path.Combine(root, "link"));
    }
    finally { Directory.Delete(work, true); }
}

static string? Relative(string value)
{
    string path = value.Replace('\\', '/');
    if (path.Length is 0 or > 1024 || path[0] == '/' || path.IndexOfAny(['\0', ':', '*', '?', '"', '<', '>', '|']) >= 0 || path.Any(char.IsControl)) return null;
    var parts = path.Split('/').Where(p => p is not ("" or ".")).ToArray();
    return parts.Length == 0 || parts.Any(p => p == ".." || p[^1] is '.' or ' ' || Reserved(p)) ? null : string.Join('/', parts);
}

static bool Reserved(string name)
{
    string stem = name.Split('.', 2)[0].TrimEnd(' ').ToUpperInvariant();
    return stem is "CON" or "PRN" or "AUX" or "NUL" or "CONIN$" or "CONOUT$" || stem.Length == 4 && stem[..3] is "COM" or "LPT" && "0123456789¹²³".Contains(stem[3]);
}

static string? Resolve(string root, string relative)
{
    if (Relative(relative) is not { } safe) return null;
    string current = root;
    foreach (string part in safe.Split('/'))
    {
        current = Path.Combine(current, part);
        if (!Path.Exists(current) || (File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0) return null;
    }
    return current;
}

// E4: one JSON document against one SQLite row per record. Medians of 5 runs after a warm-up.
void Storage(string input, string directory)
{
    Directory.CreateDirectory(directory);
    byte[] source = File.ReadAllBytes(input);
    string json = Path.Combine(directory, "catalog.json"), database = Path.Combine(directory, "catalog.db");
    JsonObject root = null!;
    Console.WriteLine($"records {Parse(source)["postcards"]!.AsArray().Count}, document {source.Length / 1048576.0:F1} MiB");
    long memory = GC.GetTotalMemory(true);
    Time("JSON read + parse + touch every record", () => { root = Parse(File.ReadAllBytes(input)).AsObject(); _ = root["postcards"]!.AsArray().Count(r => r!["title"] is null); });
    Console.WriteLine($"  managed memory of the open catalogue {(GC.GetTotalMemory(true) - memory) / 1048576.0:F0} MiB");
    Time("JSON edit 1 record + safe full write", () =>
    {
        root["postcards"]![0]!["title"] = Guid.NewGuid().ToString();
        string temporary = json + ".tmp";
        using (var file = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16, FileOptions.WriteThrough))
        {
            using (var writer = new Utf8JsonWriter(file, new() { Indented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping })) root.WriteTo(writer);
            file.Flush(true);
        }
        if (File.Exists(json)) SHA256.HashData(File.ReadAllBytes(json));
        File.Move(temporary, json, true);
    });
    var index = root["postcards"]!.AsArray().Select(r => Fold(string.Join(' ', r!["id"], r["title"], r["city"], r["notes"], string.Join(' ', r["tags"]!.AsArray())))).ToArray();
    Time("search: folded substring over all records in memory", () => _ = index.Count(t => t.Contains("namesti", StringComparison.Ordinal)));

    File.Delete(database);
    using var connection = new SqliteConnection($"Data Source={database};Pooling=False");
    connection.Open();
    Run("PRAGMA journal_mode=WAL"); Run("PRAGMA synchronous=FULL");
    Run("CREATE TABLE items(id TEXT PRIMARY KEY, position INTEGER NOT NULL, json TEXT NOT NULL)");
    Time("SQLite insert all records in one transaction", () =>
    {
        using var transaction = connection.BeginTransaction();
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "INSERT OR REPLACE INTO items VALUES($id,$position,$json)";
        var id = command.Parameters.Add("$id", SqliteType.Text); var position = command.Parameters.Add("$position", SqliteType.Integer); var body = command.Parameters.Add("$json", SqliteType.Text);
        int i = 0;
        foreach (var record in root["postcards"]!.AsArray()) { id.Value = record!["id"]!.ToString(); position.Value = i++; body.Value = record.ToJsonString(); command.ExecuteNonQuery(); }
        transaction.Commit();
    });
    Time("SQLite edit 1 record (own transaction)", () => Run("UPDATE items SET json=json_set(json,'$.title',hex(randomblob(8))) WHERE id='P000001'"));
    Time("SQLite read + parse all records", () =>
    {
        using var command = connection.CreateCommand(); command.CommandText = "SELECT json FROM items ORDER BY position";
        using var reader = command.ExecuteReader(); while (reader.Read()) _ = JsonNode.Parse(reader.GetString(0))!["title"];
    });
    void Run(string sql) { using var command = connection.CreateCommand(); command.CommandText = sql; command.ExecuteNonQuery(); }
}

static string Fold(string text) => string.Concat(text.Normalize(NormalizationForm.FormD).Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)).ToLowerInvariant();

// E5: how expensive it is to know that a media folder is complete (size and time) and intact (SHA-256).
void Media(int count, int kibibytes, string directory)
{
    var bytes = new byte[kibibytes * 1024];
    for (int i = 0; i < count; i++)
    {
        string folder = Path.Combine(directory, (i / 500).ToString());
        Directory.CreateDirectory(folder);
        Random.Shared.NextBytes(bytes);
        File.WriteAllBytes(Path.Combine(folder, $"P{i:D6}_front.jpg"), bytes);
    }
    Console.WriteLine($"{count} files, {count * (long)kibibytes / 1024} MiB (freshly written, so the disk cache is warm)");
    Time("inventory: relative path, size, time", () => _ = new DirectoryInfo(directory).EnumerateFiles("*", SearchOption.AllDirectories).Select(f => (Path.GetRelativePath(directory, f.FullName), f.Length, f.LastWriteTimeUtc)).ToArray());
    Time("SHA-256 of everything, one thread", () =>
    {
        foreach (string file in Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories)) { using var stream = File.OpenRead(file); SHA256.HashData(stream); }
    });
}

static void Time(string name, Action action)
{
    action();
    var runs = new double[5];
    for (int i = 0; i < runs.Length; i++) { long start = Stopwatch.GetTimestamp(); action(); runs[i] = Stopwatch.GetElapsedTime(start).TotalMilliseconds; }
    Array.Sort(runs);
    Console.WriteLine($"{name}: {runs[2]:F1} ms (max {runs[4]:F1})");
}

sealed class TypedRecord
{
    [JsonPropertyName("id")] public string? Id { get; set; }
    [JsonPropertyName("year")] public string? Year { get; set; }
    [JsonPropertyName("wishlist")] public bool Wishlist { get; set; }
    [JsonExtensionData] public Dictionary<string, JsonElement>? Extra { get; set; }
}
