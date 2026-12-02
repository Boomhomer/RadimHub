using System.Text.Json;
using RadimHub.Contracts;
using RadimHub.Storage;

namespace RadimHub.Core;

public sealed record ShellSettings
{
    public int SchemaVersion { get; init; } = 1;
    public HubTheme Theme { get; init; } = HubTheme.Dark;
    public int X { get; init; } = 100;
    public int Y { get; init; } = 100;
    public int Width { get; init; } = 1180;
    public int Height { get; init; } = 780;
    public bool Maximized { get; init; }
}
public sealed record SettingsLoad(ShellSettings Settings, string? Warning, bool CanSave);
public sealed class ShellSettingsStore
{
    private static readonly JsonSerializerOptions Options = new()
    { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true };
    private readonly DocumentFile _file;
    private readonly object _gate = new();
    private DocumentRevision _revision;
    private bool _allowed;
    public ShellSettingsStore(string directory) => _file = new(Path.Combine(directory, "settings.json"));
    public SettingsLoad Load()
    {
        lock (_gate) return LoadCore();
    }

    private SettingsLoad LoadCore()
    {
        _allowed = false;
        try
        {
            var snapshot = _file.Read();
            if (snapshot.Bytes is not { } bytes)
            {
                _revision = snapshot.Revision;
                _allowed = true;
                return new(new(), null, true);
            }
            ReadOnlyMemory<byte> json = bytes;
            if (bytes.AsSpan().StartsWith(new byte[] {239,187,191})) json = json[3..];
            using JsonDocument document = JsonDocument.Parse(json);
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (document.RootElement.ValueKind != JsonValueKind.Object ||
                !document.RootElement.TryGetProperty("schemaVersion", out JsonElement version) ||
                version.ValueKind != JsonValueKind.Number || !version.TryGetInt32(out int schema) || schema != 1)
                throw new InvalidDataException("Nepodporované nebo neplatné schéma nastavení.");
            string[] known = ["schemaVersion", "theme", "x", "y", "width", "height", "maximized"];
            foreach (JsonProperty property in document.RootElement.EnumerateObject())
                if (!names.Add(property.Name) || !known.Contains(property.Name))
                    throw new InvalidDataException("Nejednoznačná nebo nepodporovaná nastavení.");
            ShellSettings settings = JsonSerializer.Deserialize<ShellSettings>(json.Span, Options)!;
            Validate(settings);
            _revision = snapshot.Revision;
            _allowed = true;
            return new(settings, null, true);
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException or JsonException or NotSupportedException or System.Security.SecurityException)
        { return new(new(), "Nastavení nelze bezpečně načíst. Zápis je zablokován.\n" + exception.Message, false); }
    }
    public bool Save(ShellSettings settings, out string? error)
    {
        lock (_gate) return SaveCore(settings, out error);
    }

    private bool SaveCore(ShellSettings settings, out string? error)
    {
        error = null;
        if (!_allowed) { error = "Zápis nastavení je zablokován. Opravte soubor a restartujte RadimHub."; return false; }
        try
        {
            Validate(settings);
            byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(settings, Options);
            _revision = _file.Write(_revision, bytes);
            return true;
        }
        catch (DocumentChangedException)
        {
            _allowed = false;
            error = "Nastavení byla změněna jiným procesem. Restartujte RadimHub.";
            return false;
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException or JsonException or System.Security.SecurityException)
        { error = exception.Message; return false; }
    }
    private static void Validate(ShellSettings settings)
    {
        if (settings.SchemaVersion != 1 || !Enum.IsDefined(settings.Theme) ||
            settings.Width is < 800 or > 16000 || settings.Height is < 560 or > 16000)
            throw new InvalidDataException("Neplatné hodnoty nastavení Shellu.");
    }
}
