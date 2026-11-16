using System.Security.Cryptography;
using System.Text.Json;
using RadimHub.Contracts;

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
    private readonly string _path;
    private byte[]? _hash;
    private bool _allowed;
    private bool _missing;
    public ShellSettingsStore(string directory) => _path = Path.Combine(directory, "settings.json");
    public SettingsLoad Load()
    {
        _allowed = false; _hash = null; _missing = false;
        try
        {
            byte[] bytes = File.ReadAllBytes(_path);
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
            _hash = SHA256.HashData(bytes); _allowed = true;
            return new(settings, null, true);
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        { _missing = true; _allowed = true; return new(new(), null, true); }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException or JsonException or NotSupportedException or System.Security.SecurityException)
        { return new(new(), "Nastavení nelze bezpečně načíst. Zápis je zablokován.\n" + exception.Message, false); }
    }
    public bool Save(ShellSettings settings, out string? error)
    {
        error = null;
        if (!_allowed) { error = "Zápis nastavení je zablokován. Opravte soubor a restartujte RadimHub."; return false; }
        string temporary = _path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            Validate(settings);
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(settings, Options);
            using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
            { file.Write(bytes); file.Flush(true); }
            if (!_missing && !_hash!.AsSpan().SequenceEqual(SHA256.HashData(File.ReadAllBytes(_path))))
            { _allowed = false; throw new IOException("Nastavení byla změněna jiným procesem. Restartujte RadimHub."); }
            File.Move(temporary, _path, overwrite: !_missing);
            _hash = SHA256.HashData(bytes); _missing = false;
            return true;
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException or JsonException or System.Security.SecurityException)
        { error = exception.Message; return false; }
        finally { try { File.Delete(temporary); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
    }
    private static void Validate(ShellSettings settings)
    {
        if (settings.SchemaVersion != 1 || !Enum.IsDefined(settings.Theme) ||
            settings.Width is < 800 or > 16000 || settings.Height is < 560 or > 16000)
            throw new InvalidDataException("Neplatné hodnoty nastavení Shellu.");
    }
}
