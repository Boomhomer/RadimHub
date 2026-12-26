using System.Text.Json;
using System.Text.Json.Serialization;
using RadimHub.PdfProcessing;
using RadimHub.Profiles;
using RadimHub.Restore;
using RadimHub.Storage;

namespace RadimHub.Modules.PdfConverter.Data;

/// <summary>Portable conversion settings. File lists and the output folder are never part of a profile.</summary>
public sealed record ScribeProfile(int Dpi, int Quality)
{
    /// <summary>The built-in profile. It is not stored, so it cannot be changed or deleted.</summary>
    public const string BuiltInName = "Energetické štítky";
    public static ScribeProfile BuiltIn { get; } = new(200, 90);

    public static void Validate(ScribeProfile profile)
    {
        if (profile.Dpi is < PdfLimits.MinDpi or > PdfLimits.MaxDpi)
            throw new InvalidDataException($"Rozlišení musí být {PdfLimits.MinDpi} až {PdfLimits.MaxDpi} DPI.");
        if (profile.Quality is < 1 or > 100) throw new InvalidDataException("Kvalita JPEG musí být 1 až 100.");
    }

    public string Describe() => $"JPEG · {Dpi} DPI · kvalita {Quality}";
}

/// <summary>The remembered output folder; null means next to the first PDF.</summary>
public sealed record ScribeSettings(int SchemaVersion, string? OutputDirectory)
{
    public const int Version = 1;
    public static ScribeSettings Empty { get; } = new(Version, null);

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true,
        WriteIndented = true
    };

    public static void Validate(ScribeSettings settings)
    {
        if (settings.SchemaVersion != Version) throw new InvalidDataException("Nepodporovaná verze nastavení Scribe.");
        ValidateDirectory(settings.OutputDirectory);
    }

    internal static void ValidateDirectory(string? path)
    {
        if (path is not null && (path.Length > 32000 || !Path.IsPathFullyQualified(path)))
            throw new InvalidDataException("Výstupní složka v nastavení Scribe není platná úplná cesta.");
    }

    public byte[] Encode() => JsonSerializer.SerializeToUtf8Bytes(this, Json);

    public static ScribeSettings Decode(ReadOnlySpan<byte> bytes)
    {
        try
        {
            var settings = JsonSerializer.Deserialize<ScribeSettings>(bytes, Json) ?? throw new InvalidDataException("Nastavení Scribe je prázdné.");
            Validate(settings);
            return settings;
        }
        catch (JsonException error) { throw new InvalidDataException("Nastavení Scribe nelze přečíst.", error); }
    }
}

/// <summary>
/// Owns the profiles and the settings of Scribe. The last active profile of the library is the selected one; none means
/// the built-in profile.
/// </summary>
public sealed class ScribeServices
{
    public const string ComponentId = "PdfConverter";
    public static readonly ProfileFamily<ScribeProfile> Family = new(ComponentId, "convert", 1, ScribeProfile.Validate);

    private readonly string _directory;
    private readonly Func<IDisposable>? _enterWriter;
    private ProfileStore<ScribeProfile>? _profiles;

    /// <summary>Reads nothing; the documents are opened on first use.</summary>
    public ScribeServices(string dataDirectory, Func<IDisposable>? enterWriter = null)
    {
        _directory = dataDirectory;
        _enterWriter = enterWriter;
        Library = new ProfileLibrary<ScribeProfile>(() => Profiles, profile => profile.Describe(), () => ScribeProfile.BuiltIn);
    }

    public IProfileLibrary Library { get; }
    public ProfileStore<ScribeProfile> Profiles => _profiles ??= new(_directory, Family, _enterWriter, RequireLocation);

    public static string SettingsPath(string directory) => Path.Combine(directory, "settings.json");

    public ScribeSettings ReadSettings()
    {
        string path = SettingsPath(_directory);
        RequireLocation(path);
        return new DocumentFile(path).Read().Bytes is { } bytes ? ScribeSettings.Decode(bytes) : ScribeSettings.Empty;
    }

    public void SaveOutputDirectory(string? path)
    {
        ScribeSettings.ValidateDirectory(path);
        using var writer = _enterWriter?.Invoke();
        string file = SettingsPath(_directory);
        RequireLocation(file);
        var document = new DocumentFile(file);
        var current = document.Read();
        // Unreadable settings are never overwritten silently.
        var settings = current.Bytes is { } bytes ? ScribeSettings.Decode(bytes) : ScribeSettings.Empty;
        if (settings.OutputDirectory != path) document.Write(current.Revision, (settings with { OutputDirectory = path }).Encode());
    }

    private static void RequireLocation(string path) => LocalStoragePath.Require(path, ".write.lock");
}
