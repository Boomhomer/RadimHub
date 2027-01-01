using System.Text.Json;
using System.Text.Json.Serialization;
using RadimHub.PdfProcessing;
using RadimHub.Profiles;
using RadimHub.Restore;
using RadimHub.Storage;

namespace RadimHub.Modules.PdfConverter.Data;

/// <summary>What the window does with the files. The names are stored in profiles and settings.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<ScribeMode>))]
public enum ScribeMode { PdfToImages, Compose, ExtractImages, EditPages, Compress, PdfToText }

/// <summary>
/// Portable settings of one mode; values of the other modes keep their defaults. File lists, the name of the PDF and the
/// output folder are never part of a profile. A profile of version 1 has only Dpi and Quality and belongs to PdfToImages.
/// </summary>
public sealed record ScribeProfile(int Dpi, int Quality)
{
    public const string BuiltInName = "Energetické štítky";
    public static ScribeProfile BuiltIn { get; } = new(200, 90);

    public ScribeMode Mode { get; init; }
    // PdfToImages
    [JsonConverter(typeof(JsonStringEnumConverter<PdfImageFormat>))] public PdfImageFormat Format { get; init; }
    /// <summary>Empty for all pages, otherwise a <see cref="PageRange"/> such as "1-3, 7".</summary>
    public string Pages { get; init; } = "";
    // Compose
    public bool OnePdf { get; init; } = true;
    [JsonConverter(typeof(JsonStringEnumConverter<PdfPageSize>))] public PdfPageSize PageSize { get; init; } = PdfPageSize.A4;
    public int Margin { get; init; } = 10;
    // ExtractImages
    public int MinSize { get; init; } = 100;
    // Compress (0.4.0)
    [JsonConverter(typeof(JsonStringEnumConverter<PdfCompressionPreset>))]
    public PdfCompressionPreset CompressionPreset { get; init; } = PdfCompressionPreset.Reading;
    // PdfToText (0.4.0)
    public bool TextPageHeaders { get; init; } = true;

    /// <summary>The built-in profiles are not stored, so they cannot be changed or deleted.</summary>
    public static ScribeProfile BuiltInOf(ScribeMode mode) => BuiltIn with { Mode = mode };
    public static string BuiltInNameOf(ScribeMode mode) => mode switch
    {
        ScribeMode.Compose => "Dokument A4",
        ScribeMode.ExtractImages => "Obrázky od 100 px",
        ScribeMode.EditPages => "Upravit stránky",
        ScribeMode.Compress => "Na čtení (150 DPI)",
        ScribeMode.PdfToText => "Celý text se stránkami",
        _ => BuiltInName
    };

    public static void Validate(ScribeProfile profile)
    {
        if (!Enum.IsDefined(profile.Mode) || !Enum.IsDefined(profile.Format) || !Enum.IsDefined(profile.PageSize) || !Enum.IsDefined(profile.CompressionPreset))
            throw new InvalidDataException("Neznámá volba v profilu Scribe.");
        if (profile.Dpi is < PdfLimits.MinDpi or > PdfLimits.MaxDpi)
            throw new InvalidDataException($"Rozlišení musí být {PdfLimits.MinDpi} až {PdfLimits.MaxDpi} DPI.");
        if (profile.Quality is < 1 or > 100) throw new InvalidDataException("Kvalita JPEG musí být 1 až 100.");
        if (profile.Pages is null || profile.Pages.Length > 0 && !PageRange.TryParse(profile.Pages, out _)) throw new InvalidDataException("Rozsah stránek není platný, zadejte například 1-3, 7.");
        if (profile.Margin is < 0 or > PdfCompositionOptions.MaxMargin) throw new InvalidDataException($"Okraj musí být 0 až {PdfCompositionOptions.MaxMargin} mm.");
        if (profile.MinSize is < 1 or > PdfExtractionOptions.LargestMinSize) throw new InvalidDataException($"Nejmenší velikost musí být 1 až {PdfExtractionOptions.LargestMinSize} px.");
    }

    public string Describe() => Mode switch
    {
        ScribeMode.Compose => (OnePdf ? "jedno PDF" : "z každého souboru PDF") + (PageSize == PdfPageSize.A4 ? $" · obrázky na A4, okraj {Margin} mm" : " · stránka podle obrázku"),
        ScribeMode.ExtractImages => $"vložené obrázky od {MinSize} px",
        ScribeMode.EditPages => "úprava a rozdělení stránek PDF",
        ScribeMode.Compress => CompressionPreset switch
        {
            PdfCompressionPreset.Email => "zmenšit · na e-mail (96 DPI)",
            PdfCompressionPreset.Print => "zmenšit · na tisk (220 DPI)",
            _ => "zmenšit · na čtení (150 DPI)"
        },
        ScribeMode.PdfToText => (TextPageHeaders ? "text UTF-8 · se záhlavími stránek" : "text UTF-8 · souvislý") + (Pages.Length > 0 ? $" · stránky {Pages}" : ""),
        _ => (Format == PdfImageFormat.Png ? $"PNG · {Dpi} DPI" : $"JPEG · {Dpi} DPI · kvalita {Quality}") + (Pages.Length > 0 ? $" · stránky {Pages}" : "")
    };
}

/// <summary>
/// The remembered output folder (null means next to the first file), the last mode and the last own profiles of the new
/// modes. The last profile of PdfToImages is the last active one of the library, as in version 1.
/// </summary>
public sealed record ScribeSettings(int SchemaVersion, string? OutputDirectory)
{
    public const int Version = 3, OldestVersion = 1;
    public static ScribeSettings Empty { get; } = new(Version, null);

    public ScribeMode Mode { get; init; }
    public Guid? ComposeProfile { get; init; }
    public Guid? ExtractProfile { get; init; }
    public Guid? CompressProfile { get; init; }
    public Guid? TextProfile { get; init; }

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true,
        WriteIndented = true
    };

    public static void Validate(ScribeSettings settings)
    {
        if (settings.SchemaVersion is < OldestVersion or > Version || !Enum.IsDefined(settings.Mode)) throw new InvalidDataException("Nepodporovaná verze nastavení Scribe.");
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
            return settings with { SchemaVersion = Version };
        }
        catch (JsonException error) { throw new InvalidDataException("Nastavení Scribe nelze přečíst.", error); }
    }
}

/// <summary>Owns the profiles of all modes in one library and the settings of Scribe.</summary>
public sealed class ScribeServices
{
    public const string ComponentId = "PdfConverter";
    public static readonly ProfileFamily<ScribeProfile> Family = new(ComponentId, "convert", 3, ScribeProfile.Validate,
        1, (_, payload) => payload); // the values added in versions 2 and 3 have defaults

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
        SaveSettings(settings => settings with { OutputDirectory = path });
    }

    public void SaveMode(ScribeMode mode) => SaveSettings(settings => settings with { Mode = mode });

    /// <summary>Remembers the own profile of a mode; null is the built-in one.</summary>
    public void SaveLastProfile(ScribeMode mode, Guid? id)
    {
        if (mode == ScribeMode.PdfToImages) Profiles.SetLastActive(id);
        else if (mode == ScribeMode.EditPages) return;
        else SaveSettings(settings => mode switch
        {
            ScribeMode.Compose => settings with { ComposeProfile = id },
            ScribeMode.ExtractImages => settings with { ExtractProfile = id },
            ScribeMode.Compress => settings with { CompressProfile = id },
            ScribeMode.PdfToText => settings with { TextProfile = id },
            _ => settings
        });
    }

    /// <summary>The profile to offer first in a mode.</summary>
    public Guid? LastProfile(ScribeMode mode)
    {
        if (mode == ScribeMode.EditPages) return null;
        var library = Profiles.Inspect();
        var s = ReadSettings();
        Guid? last = mode switch
        {
            ScribeMode.Compose => s.ComposeProfile,
            ScribeMode.ExtractImages => s.ExtractProfile,
            ScribeMode.Compress => s.CompressProfile,
            ScribeMode.PdfToText => s.TextProfile,
            _ => library.LastActiveId
        };
        // The default profile is common to the library, so it counts only in its own mode.
        foreach (var id in (Guid?[])[last, library.DefaultId])
            if (library.Profiles.Any(p => p.Id == id) && Profiles.BeginDraft(id!.Value).Value.Mode == mode) return id;
        return null;
    }

    private void SaveSettings(Func<ScribeSettings, ScribeSettings> change)
    {
        using var writer = _enterWriter?.Invoke();
        string file = SettingsPath(_directory);
        RequireLocation(file);
        var document = new DocumentFile(file);
        var current = document.Read();
        // Unreadable settings are never overwritten silently.
        var settings = current.Bytes is { } bytes ? ScribeSettings.Decode(bytes) : ScribeSettings.Empty;
        var next = change(settings);
        if (next != settings) document.Write(current.Revision, next.Encode());
    }

    private static void RequireLocation(string path) => LocalStoragePath.Require(path, ".write.lock");
}
