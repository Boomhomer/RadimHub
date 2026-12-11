using System.Text.Json;
using RadimHub.Restore;
using RadimHub.Storage;

namespace RadimHub.Modules.Kalendar.Data;

/// <summary>
/// Preference rozložení Calendaru (RH-077): podíl levého týdenního panelu v procentech šířky.
/// Oddělené od calendar.json, aby změna rozložení nikdy nezměnila schéma poznámek.
/// </summary>
public sealed record CalendarLayout(int WeekPercent)
{
    public const int MinPercent = 20, MaxPercent = 80, DefaultPercent = 35;
    public static CalendarLayout Default { get; } = new(DefaultPercent);

    public static string? Problem(int weekPercent) => weekPercent is < MinPercent or > MaxPercent
        ? $"Podíl týdenního panelu musí být {MinPercent}–{MaxPercent} %." : null;
}

/// <summary>Výsledek načtení preferencí; <see cref="Error"/> je důvod, proč se použily výchozí hodnoty.</summary>
public sealed record CalendarLayoutLoad(CalendarLayout Layout, string? Error, bool CanSave, bool Exists);

/// <summary>
/// Ukládá workspace.json (vlastní schéma 1) stejným protokolem jako calendar.json: dočasný soubor, kontrola
/// revize, atomické nahrazení a volitelná společná brána obnovy. Odmítá přesměrovaná a nepodporovaná umístění.
/// Poškozený, neznámý nebo nečitelný soubor znamená výchozí rozložení a zablokovaný zápis: soubor se
/// automaticky nepřepíše. Poznámek se chyba preferencí nikdy netýká.
/// </summary>
public sealed class CalendarLayoutStore
{
    public const string FileName = "workspace.json";
    public const int CurrentSchema = 1;
    private static readonly string[] Names = ["schemaVersion", "weekPercent"];
    private readonly DocumentFile _file;
    private readonly Func<IDisposable>? _enterWriter;
    private readonly object _gate = new();
    private DocumentRevision _revision;
    private string? _blocked = "Preference Calendaru ještě nebyly načteny.";

    public CalendarLayoutStore(string directory, Func<IDisposable>? enterWriter = null)
    {
        _file = new(Path.Combine(directory, FileName));
        _enterWriter = enterWriter;
    }

    public string FilePath => _file.FilePath;
    public string? BlockReason { get { lock (_gate) return _blocked; } }

    public static string PathOf(string directory) => Path.Combine(directory, FileName);

    public CalendarLayoutLoad Load()
    {
        lock (_gate)
        {
            try
            {
                LocalStoragePath.Require(FilePath, ".write.lock");
                var snapshot = _file.Read();
                CalendarLayout layout = snapshot.Bytes is { } bytes ? Decode(bytes) : CalendarLayout.Default;
                _revision = snapshot.Revision;
                _blocked = null;
                return new(layout, null, true, snapshot.Bytes is not null);
            }
            catch (Exception error) when (error is JsonException or InvalidDataException or IOException or
                UnauthorizedAccessException or NotSupportedException or System.Security.SecurityException)
            {
                _blocked = "Preference rozložení Calendaru (" + FilePath + ") nelze přečíst; používá se výchozí rozložení " +
                    "a soubor se nepřepíše. Poznámek se to netýká.";
                return new(CalendarLayout.Default, _blocked, false, true);
            }
        }
    }

    public bool Save(CalendarLayout layout, out string? error)
    {
        if (CalendarLayout.Problem(layout.WeekPercent) is { } problem) { error = problem; return false; }
        IDisposable? lease;
        try { lease = _enterWriter?.Invoke(); }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            error = "Zápis preferencí Calendaru je zablokovaný probíhající nebo dokončenou obnovou dat.";
            return false;
        }
        using (lease)
            lock (_gate)
            {
                error = _blocked;
                if (_blocked != null) return false;
                try
                {
                    LocalStoragePath.Require(FilePath, ".write.lock");
                    _revision = _file.Write(_revision, Encode(layout));
                    return true;
                }
                catch (DocumentChangedException)
                {
                    _blocked = "Preference Calendaru změnil jiný program nebo obnova dat. Zápis preferencí je zablokovaný do dalšího otevření.";
                    error = _blocked;
                    return false;
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or System.Security.SecurityException)
                {
                    error = "Preference Calendaru se nepodařilo uložit. " + exception.Message;
                    return false;
                }
            }
    }

    public static byte[] Encode(CalendarLayout layout)
    {
        if (CalendarLayout.Problem(layout.WeekPercent) is { } problem) throw new InvalidDataException(problem);
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }))
        {
            writer.WriteStartObject();
            writer.WriteNumber("schemaVersion", CurrentSchema);
            writer.WriteNumber("weekPercent", layout.WeekPercent);
            writer.WriteEndObject();
        }
        return stream.ToArray();
    }

    /// <summary>Striktní čtení schématu 1; cokoli jiného je <see cref="InvalidDataException"/>.</summary>
    public static CalendarLayout Decode(ReadOnlyMemory<byte> json)
    {
        if (json.Span.StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF])) json = json[3..];
        try
        {
            using JsonDocument document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 4 });
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Preference Calendaru nemají platnou strukturu.");
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (JsonProperty property in root.EnumerateObject())
                if (!seen.Add(property.Name) || !Names.Contains(property.Name, StringComparer.Ordinal))
                    throw new InvalidDataException("Preference Calendaru obsahují nepodporované údaje.");
            if (seen.Count != Names.Length) throw new InvalidDataException("Preferencím Calendaru chybí údaje.");
            if (!root.GetProperty("schemaVersion").TryGetInt32(out int schema) || schema != CurrentSchema)
                throw new InvalidDataException("Preference Calendaru mají nepodporované schéma.");
            if (!root.GetProperty("weekPercent").TryGetInt32(out int percent) || CalendarLayout.Problem(percent) is not null)
                throw new InvalidDataException("Preference Calendaru mají neplatný podíl panelu.");
            return new(percent);
        }
        catch (JsonException error) { throw new InvalidDataException("Preference Calendaru nejsou platný JSON.", error); }
        catch (InvalidOperationException error) { throw new InvalidDataException("Preference Calendaru mají neplatný typ údaje.", error); }
    }
}
