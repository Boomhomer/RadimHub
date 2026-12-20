using System.Buffers;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Unicode;

namespace RadimHub.Archivist;

public enum DifferenceKind { Lost, Changed, Added }
public sealed record Difference(DifferenceKind Kind, string Pointer);

/// <summary>
/// Untrusted JSON without silent repairs. What System.Text.Json cannot carry unchanged is refused: repeated names, invalid
/// UTF-8 and text with an unpaired surrogate. Numbers keep their source text, so no value passes through a double.
/// </summary>
public static class StrictJson
{
    public const long MaxBytes = 256L << 20;
    public const int MaxDepth = 64;
    private static readonly JsonWriterOptions Writing = new() { Indented = true, NewLine = "\n", Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public static string Sha256(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    public static JsonNode Parse(ReadOnlyMemory<byte> bytes, int maxDepth = MaxDepth)
    {
        if (bytes.Length > MaxBytes) throw new MigrationException("tooLarge", "Soubor překračuje limit velikosti.");
        var span = bytes.Span;
        if (span is [0xFF, 0xFE, ..] or [0xFE, 0xFF, ..] || !Utf8.IsValid(span))
            throw new MigrationException("encoding", "Soubor není v kódování UTF-8.");
        if (span is [0xEF, 0xBB, 0xBF, ..]) bytes = bytes[3..];
        Check(bytes.Span, maxDepth);
        return JsonNode.Parse(bytes.Span, documentOptions: new() { MaxDepth = maxDepth })
            ?? throw new MigrationException("notACatalogue", "Soubor obsahuje jen hodnotu null.");
    }

    // One pass that classifies the refusal by position only; the messages of System.Text.Json quote the content.
    private static void Check(ReadOnlySpan<byte> bytes, int maxDepth)
    {
        var reader = new Utf8JsonReader(bytes, new JsonReaderOptions { MaxDepth = maxDepth + 1 });
        // One set per level, used again by every object of that level, and one text for each name that repeats.
        var names = new List<HashSet<string>>();
        var known = new HashSet<string>(StringComparer.Ordinal);
        int level = -1;
        try
        {
            while (reader.Read())
            {
                if (reader.TokenType is JsonTokenType.StartObject or JsonTokenType.StartArray && reader.CurrentDepth >= maxDepth)
                    throw Refuse("tooDeep", "Soubor je příliš hluboko vnořený", bytes, reader.TokenStartIndex);
                switch (reader.TokenType)
                {
                    case JsonTokenType.StartObject: if (++level == names.Count) names.Add(new(StringComparer.Ordinal)); else names[level].Clear(); break;
                    case JsonTokenType.EndObject: level--; break;
                    case JsonTokenType.PropertyName:
                        if (!names[level].Add(Name(ref reader, bytes, known))) throw Refuse("duplicateName", "Objekt obsahuje dvakrát stejný název pole", bytes, reader.TokenStartIndex);
                        break;
                    case JsonTokenType.String when reader.ValueIsEscaped: Text(ref reader, bytes); break;
                }
            }
        }
        catch (JsonException) { throw Refuse("syntax", "Soubor není platný JSON", bytes, reader.BytesConsumed); }
    }

    private static string Name(ref Utf8JsonReader reader, ReadOnlySpan<byte> bytes, HashSet<string> known)
    {
        const int Short = 64;
        if (reader.ValueSpan.Length > Short || reader.ValueIsEscaped) return Text(ref reader, bytes);
        Span<char> name = stackalloc char[Short];
        name = name[..reader.CopyString(name)];
        var lookup = known.GetAlternateLookup<ReadOnlySpan<char>>();
        if (lookup.TryGetValue(name, out string? text)) return text;
        known.Add(text = name.ToString());
        return text;
    }

    private static string Text(ref Utf8JsonReader reader, ReadOnlySpan<byte> bytes)
    {
        try { return reader.GetString()!; }
        catch (InvalidOperationException) { throw Refuse("unpairedSurrogate", "Text obsahuje neúplný znak Unicode", bytes, reader.TokenStartIndex); }
    }

    private static MigrationException Refuse(string code, string message, ReadOnlySpan<byte> bytes, long position)
    {
        var before = bytes[..(int)Math.Min(position, bytes.Length)];
        return new(code, $"{message} (řádek {before.Count((byte)'\n') + 1}, bajt {before.Length - before.LastIndexOf((byte)'\n')}).");
    }

    /// <param name="expected">About how long the result will be, so that a large document does not grow by copying.</param>
    public static byte[] Write(JsonNode node, int expected = 0)
    {
        var buffer = expected > 0 ? new ArrayBufferWriter<byte>(expected) : new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer, Writing)) node.WriteTo(writer);
        buffer.Write("\n"u8);
        return buffer.WrittenSpan.ToArray();
    }

    public static JsonValueKind Kind(JsonNode? node) => node?.GetValueKind() ?? JsonValueKind.Null;
    public static string? Text(JsonNode? node) => Kind(node) == JsonValueKind.String ? node!.GetValue<string>() : null;

    /// <summary>The same document: names in the same order, text code unit by code unit, numbers by their source text.</summary>
    public static bool Identical(JsonNode? a, JsonNode? b)
    {
        var kind = Kind(a);
        if (kind != Kind(b)) return false;
        switch (kind)
        {
            case JsonValueKind.Object:
                JsonObject x = a!.AsObject(), y = b!.AsObject();
                return x.Count == y.Count && x.Zip(y).All(p => p.First.Key == p.Second.Key && Identical(p.First.Value, p.Second.Value));
            case JsonValueKind.Array:
                JsonArray m = a!.AsArray(), n = b!.AsArray();
                return m.Count == n.Count && m.Zip(n).All(p => Identical(p.First, p.Second));
            case JsonValueKind.String: return Text(a) == Text(b);
            case JsonValueKind.Number: return a!.ToJsonString() == b!.ToJsonString();
            default: return true;
        }
    }

    /// <summary>Semantic differences: names unordered, numbers by exact decimal value, a missing member differs from null.
    /// Lists of objects with unique text IDs are paired by ID, so one dropped record is one difference.</summary>
    public static List<Difference> Differences(JsonNode? before, JsonNode? after)
    {
        var result = new List<Difference>();
        Compare(before, after, "", result);
        return result;
    }

    private static void Compare(JsonNode? a, JsonNode? b, string path, List<Difference> result)
    {
        if (a is JsonObject x && b is JsonObject y)
        {
            foreach (var (name, value) in x)
                if (y.TryGetPropertyValue(name, out var other)) Compare(value, other, Child(path, name), result);
                else result.Add(new(DifferenceKind.Lost, Child(path, name)));
            foreach (var (name, _) in y)
                if (!x.ContainsKey(name)) result.Add(new(DifferenceKind.Added, Child(path, name)));
        }
        else if (a is JsonArray m && b is JsonArray n)
        {
            if (ById(m) is { } first && ById(n) is { } second)
            {
                foreach (var (id, i) in first)
                    if (second.TryGetValue(id, out int j)) Compare(m[i], n[j], $"{path}/{i}", result);
                    else result.Add(new(DifferenceKind.Lost, $"{path}/{i}"));
                foreach (var (id, j) in second)
                    if (!first.ContainsKey(id)) result.Add(new(DifferenceKind.Added, $"{path}/{j}"));
                if (!first.Keys.Where(second.ContainsKey).SequenceEqual(n.Select(i => Text(i!["id"])!).Where(first.ContainsKey)))
                    result.Add(new(DifferenceKind.Changed, $"{path} (order)"));
                return;
            }
            for (int i = 0; i < Math.Max(m.Count, n.Count); i++)
                if (i >= n.Count) result.Add(new(DifferenceKind.Lost, $"{path}/{i}"));
                else if (i >= m.Count) result.Add(new(DifferenceKind.Added, $"{path}/{i}"));
                else Compare(m[i], n[i], $"{path}/{i}", result);
        }
        else if (Scalar(a) != Scalar(b)) result.Add(new(DifferenceKind.Changed, path));
    }

    private static Dictionary<string, int>? ById(JsonArray list)
    {
        var result = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = 0; i < list.Count; i++)
            if (list[i] is not JsonObject item || Text(item["id"]) is not { } id || !result.TryAdd(id, i)) return null;
        return result.Count > 0 ? result : null;
    }

    public static string Child(string pointer, string name) => $"{pointer}/{name.Replace("~", "~0").Replace("/", "~1")}";

    private static string Scalar(JsonNode? node) => Kind(node) switch
    {
        JsonValueKind.String => "s" + Text(node),
        JsonValueKind.Number => "n" + Number(node!.ToJsonString()),
        var kind => kind.ToString()
    };

    /// <summary>One spelling for one decimal value: 1.0, 1 and 10e-1 agree; 9007199254740992 and ...993 do not.</summary>
    public static string Number(string text)
    {
        int e = text.AsSpan().IndexOfAny('e', 'E');
        string mantissa = e < 0 ? text : text[..e];
        long exponent = 0;
        if (e >= 0 && !long.TryParse(text.AsSpan(e + 1), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out exponent)) return text;
        string unsigned = mantissa.TrimStart('-');
        int dot = unsigned.IndexOf('.');
        string digits = dot < 0 ? unsigned : unsigned.Remove(dot, 1);
        if (dot >= 0) exponent -= unsigned.Length - dot - 1;
        string significant = digits.TrimEnd('0');
        exponent += digits.Length - significant.Length;
        significant = significant.TrimStart('0');
        return significant.Length == 0 ? "0" : $"{(mantissa.StartsWith('-') ? "-" : "")}{significant}e{exponent}";
    }

    /// <summary>Digest of a value that ignores the order of names and the spelling of numbers.</summary>
    internal static string Fingerprint(JsonNode? node, int occurrence)
    {
        var text = new StringBuilder();
        Canonical(node, text);
        text.Append('#').Append(occurrence);
        return Sha256(Encoding.UTF8.GetBytes(text.ToString()));
    }

    private static void Canonical(JsonNode? node, StringBuilder text)
    {
        switch (node)
        {
            case JsonObject item:
                text.Append('{').Append(item.Count);
                foreach (var (name, value) in item.OrderBy(p => p.Key, StringComparer.Ordinal)) { text.Append(name.Length).Append(':').Append(name); Canonical(value, text); }
                break;
            case JsonArray list:
                text.Append('[').Append(list.Count);
                foreach (var value in list) Canonical(value, text);
                break;
            default:
                string scalar = Scalar(node);
                text.Append(scalar.Length).Append(':').Append(scalar);
                break;
        }
    }
}
