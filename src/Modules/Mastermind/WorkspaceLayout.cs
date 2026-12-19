using System.Text.Json;
using RadimHub.Restore;
using RadimHub.Storage;

namespace RadimHub.Mastermind;

internal sealed record WorkspaceLayout(
    bool LibraryOpen,
    bool InspectorOpen,
    int LibraryWidth,
    int InspectorWidth,
    bool ShowGrid,
    bool MinimapOpen = true)
{
    public const int MinLibraryWidth = 200, MaxLibraryWidth = 340, DefaultLibraryWidth = 232;
    public const int MinInspectorWidth = 260, MaxInspectorWidth = 420, DefaultInspectorWidth = 300;
    public const int CurrentSchema = 1;

    public static WorkspaceLayout Default { get; } = new(true, true, DefaultLibraryWidth, DefaultInspectorWidth, true);

    public WorkspaceLayout Clamp() => this with
    {
        LibraryWidth = Math.Clamp(LibraryWidth, MinLibraryWidth, MaxLibraryWidth),
        InspectorWidth = Math.Clamp(InspectorWidth, MinInspectorWidth, MaxInspectorWidth)
    };
}

internal sealed record WorkspaceLayoutLoad(WorkspaceLayout Layout, string? Error, bool CanSave);

/// <summary>
/// Ukládá lokální preference rozložení Mastermindu do Modules/Mastermind/workspace.json (schéma 1)
/// mimo složku managed/maps, takže nemění kontrakt Backup V2. Používá RadimHub.Storage.DocumentFile
/// a stejná ochranná pravidla jako CalendarLayoutStore (poškozený soubor nepřepíše).
/// </summary>
internal sealed class WorkspaceLayoutStore
{
    public const string FileName = "workspace.json";
    private static readonly string[] AllowedFields =
        ["schemaVersion", "libraryOpen", "inspectorOpen", "libraryWidth", "inspectorWidth", "showGrid", "minimapOpen"];

    private readonly DocumentFile file;
    private readonly Func<IDisposable>? enterWriter;
    private readonly object gate = new();
    private DocumentRevision revision;
    private string? blocked = "Preference rozložení Mastermindu ještě nebyly načteny.";

    public WorkspaceLayoutStore(string directory, Func<IDisposable>? enterWriter = null)
    {
        file = new(Path.Combine(directory, FileName));
        this.enterWriter = enterWriter;
    }

    public string FilePath => file.FilePath;

    public WorkspaceLayoutLoad Load()
    {
        lock (gate)
        {
            try
            {
                LocalStoragePath.Require(FilePath, ".write.lock");
                var snapshot = file.Read();
                var layout = snapshot.Bytes is { } bytes ? Decode(bytes) : WorkspaceLayout.Default;
                revision = snapshot.Revision;
                blocked = null;
                return new(layout, null, true);
            }
            catch (Exception error) when (error is JsonException or InvalidDataException or IOException or
                UnauthorizedAccessException or NotSupportedException or System.Security.SecurityException)
            {
                blocked = "Preference rozložení Mastermindu nelze přečíst; používá se výchozí rozložení a soubor se nepřepíše.";
                return new(WorkspaceLayout.Default, blocked, false);
            }
        }
    }

    public bool Save(WorkspaceLayout layout, out string? error)
    {
        var clean = layout.Clamp();
        IDisposable? lease;
        try { lease = enterWriter?.Invoke(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            error = "Zápis preferencí rozložení je dočasně zablokován obnovou dat.";
            return false;
        }
        using (lease)
            lock (gate)
            {
                error = blocked;
                if (blocked != null) return false;
                try
                {
                    LocalStoragePath.Require(FilePath, ".write.lock");
                    revision = file.Write(revision, Encode(clean));
                    error = null;
                    return true;
                }
                catch (DocumentChangedException)
                {
                    blocked = "Preference rozložení Mastermindu změnil jiný program nebo obnova dat. Zápis je zablokovaný do dalšího otevření.";
                    error = blocked;
                    return false;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or NotSupportedException or System.Security.SecurityException)
                {
                    error = ex.Message;
                    return false;
                }
            }
    }

    private static byte[] Encode(WorkspaceLayout layout)
    {
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true }))
        {
            writer.WriteStartObject();
            writer.WriteNumber("schemaVersion", WorkspaceLayout.CurrentSchema);
            writer.WriteBoolean("libraryOpen", layout.LibraryOpen);
            writer.WriteBoolean("inspectorOpen", layout.InspectorOpen);
            writer.WriteNumber("libraryWidth", layout.LibraryWidth);
            writer.WriteNumber("inspectorWidth", layout.InspectorWidth);
            writer.WriteBoolean("showGrid", layout.ShowGrid);
            writer.WriteBoolean("minimapOpen", layout.MinimapOpen);
            writer.WriteEndObject();
        }
        return buffer.ToArray();
    }

    private static WorkspaceLayout Decode(byte[] bytes)
    {
        if (bytes.Length is 0 or > 65536) throw new InvalidDataException("Neplatná velikost souboru preferencí.");
        using var doc = JsonDocument.Parse(bytes);
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Neplatný kořenový objekt.");
        foreach (var prop in root.EnumerateObject())
            if (!AllowedFields.Contains(prop.Name, StringComparer.Ordinal))
                throw new InvalidDataException($"Neznámé pole preferencí: {prop.Name}");

        if (!root.TryGetProperty("schemaVersion", out var v) || v.ValueKind != JsonValueKind.Number
            || !v.TryGetInt32(out int schema) || schema != WorkspaceLayout.CurrentSchema)
            throw new InvalidDataException("Nepodporovaná verze schématu preferencí.");

        bool ReadBool(string name, bool fallback) =>
            root.TryGetProperty(name, out var p)
                ? (p.ValueKind is JsonValueKind.True or JsonValueKind.False ? p.GetBoolean()
                    : throw new InvalidDataException($"Neplatná hodnota {name}."))
                : fallback;

        int ReadInt(string name, int min, int max, int fallback)
        {
            if (!root.TryGetProperty(name, out var p)) return fallback;
            if (p.ValueKind != JsonValueKind.Number || !p.TryGetInt32(out int value) || value < min || value > max)
                throw new InvalidDataException($"Neplatná hodnota {name}.");
            return value;
        }

        return new(
            ReadBool("libraryOpen", WorkspaceLayout.Default.LibraryOpen),
            ReadBool("inspectorOpen", WorkspaceLayout.Default.InspectorOpen),
            ReadInt("libraryWidth", WorkspaceLayout.MinLibraryWidth, WorkspaceLayout.MaxLibraryWidth, WorkspaceLayout.DefaultLibraryWidth),
            ReadInt("inspectorWidth", WorkspaceLayout.MinInspectorWidth, WorkspaceLayout.MaxInspectorWidth, WorkspaceLayout.DefaultInspectorWidth),
            ReadBool("showGrid", WorkspaceLayout.Default.ShowGrid),
            ReadBool("minimapOpen", WorkspaceLayout.Default.MinimapOpen));
    }
}
