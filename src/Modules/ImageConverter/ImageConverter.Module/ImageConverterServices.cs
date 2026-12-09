using System.Globalization;
using RadimHub.ImageProcessing;
using RadimHub.Profiles;
using RadimHub.Storage;

namespace RadimHub.Modules.ImageConverter;

/// <summary>
/// One per application and data folder: the single writer gate and the single profile library shared by the module and the
/// host's central profile management. The gate is reentrant, so the module's settings store and the library join one lease.
/// The library opens on first use and only reads; when it cannot be opened, every use reports why.
/// </summary>
[System.Runtime.Versioning.SupportedOSPlatform("windows")]
public sealed class ImageConverterServices
{
    private readonly Lazy<(ProfileStore<ConverterProfile>? Store, string? Error)> _profiles;
    private readonly ReentrantWriterGate? _gate;

    /// <param name="enterWriter">The shared restore gate, or null while the host has none.</param>
    public ImageConverterServices(string dataDirectory, Func<IDisposable>? enterWriter = null)
    {
        DataDirectory = Path.GetFullPath(dataDirectory);
        SharedWriter = enterWriter;
        _gate = enterWriter is null ? null : new ReentrantWriterGate(enterWriter);
        _profiles = new(Open);
        // IC-D: export and import of central management carry the graphic assets of a profile.
        Library = new PrismProfileLibrary(new ProfileLibrary<ConverterProfile>(
            () => Profiles ?? throw new InvalidDataException(ProfilesError), Summary, () => ConverterRules.Factory), this);
        Assets = new PrismAssetLibrary(DataDirectory, EnterWriter, this);
    }

    public string DataDirectory { get; }

    /// <summary>Central management view: profile operations without editing content, which belongs to the module.</summary>
    public IProfileLibrary Library { get; }

    internal Func<IDisposable>? EnterWriter => _gate is null ? null : _gate.Enter;

    /// <summary>
    /// The host's shared restore gate itself (IC-E6). Writers of different threads hold it together, so background writes
    /// of the work list never refuse a settings save of the user interface thread through the reentrant gate.
    /// </summary>
    internal Func<IDisposable>? SharedWriter { get; }

    /// <summary>The library of graphic assets (IC-D), shared by every workspace and conversion of this data folder.</summary>
    internal PrismAssetLibrary Assets { get; }

    /// <summary>Uses of assets by open drafts and running conversions, checked before an asset is removed.</summary>
    internal PrismAssetUsage AssetUsage { get; } = new();
    internal ProfileStore<ConverterProfile>? Profiles => _profiles.Value.Store;
    internal string? ProfilesError => _profiles.Value.Error;

    private (ProfileStore<ConverterProfile>?, string?) Open()
    {
        try { return (new(DataDirectory, ConverterRules.Family, EnterWriter, ConverterSettingsStore.RequireLocal), null); }
        catch (Exception error) when (error is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            return (null, ConverterSettingsStore.LibraryError(error));
        }
    }

    /// <summary>A size in the decimal units of the user interface: 1 kB = 1 000 B, 1 MB = 1 000 000 B.</summary>
    internal static string SizeText(long bytes, CultureInfo culture) =>
        bytes >= 1_000_000 && bytes % 10_000 == 0 ? (bytes / 1_000_000m).ToString("0.##", culture) + " MB"
        : bytes >= 1000 && bytes % 1000 == 0 ? (bytes / 1000).ToString("N0", culture) + " kB"
        : bytes.ToString("N0", culture) + " B";

    /// <summary>The compression to a target size, e.g. "soubor nejvýše 250 kB (kvalita 40–90, zmenšení až na 50 %, jinak chyba)".</summary>
    internal static string TargetSizeText(ConverterTargetSize target, int quality, CultureInfo culture) =>
        $"soubor nejvýše {SizeText(target.MaxBytes, culture)} (kvalita {target.MinQuality}–{target.MaxQuality ?? quality}" +
        (target.AllowDownscale ? $", zmenšení až na {target.MinScalePercent} %" : "") +
        (target.Policy == TargetSizePolicy.Fail ? ", jinak chyba)" : ", jinak nejmenší výsledek)");

    /// <summary>Read-only summary of a profile in the terms of the settings panel.</summary>
    internal static string Summary(ConverterProfile profile)
    {
        var c = profile.Conversion;
        var o = profile.Output;
        var culture = CultureInfo.GetCultureInfo("cs-CZ");
        string format = ImageFormats.Label(c.Format) + (c.Format switch
        {
            ImageFileFormat.Jpeg => $" · kvalita {c.Quality}" + (c.JpegProgressive ? " · progresivní" : ""),
            ImageFileFormat.WebP => c.WebPLossless ? " · bezztrátový" : $" · kvalita {c.Quality}",
            ImageFileFormat.Avif => $" · kvalita {c.Quality}",
            ImageFileFormat.Png => $" · komprese {c.PngCompression}",
            ImageFileFormat.Tiff => " · komprese " + c.TiffCompression switch
            {
                TiffCompression.None => "žádná", TiffCompression.Zip => "ZIP", _ => "LZW"
            },
            ImageFileFormat.Gif => $" · {c.GifColors} barev",
            _ => ""
        }) + (c.TargetSize is { } target ? " · " + TargetSizeText(target, c.Quality, culture) : "");
        var pipeline = profile.Pipeline();
        // The default sequence keeps the summary of earlier versions; another sequence lists its steps in order.
        string edits = ConverterRules.IsDefaultOrder(pipeline)
            ? "Rozměry: " + GeometryText.Resize((ResizeOperation)pipeline.Operations[1], culture) +
                (pipeline.Operations[0].Enabled ? " · ořez bílých okrajů" : "")
            : "Úpravy: " + (pipeline.Operations.IsEmpty ? "žádné" : string.Join(" → ", pipeline.Operations.Select(operation =>
                Step(operation, culture) + (operation.Enabled ? "" : " (vypnuto)"))));
        string output = o.Mode switch
        {
            BatchOutputMode.BesideSource => "přímo vedle originálů",
            BatchOutputMode.ConvertedBesideSource => $"do podsložky „{o.Subfolder}“ u originálů",
            BatchOutputMode.PreserveDirectoryTree => (o.Directory ?? "složka nevybraná") + " se strukturou zdrojů",
            _ => o.Directory ?? "složka nevybraná"
        };
        string collision = o.Collision switch
        {
            BatchCollisionPolicy.Skip => "přeskočit", BatchCollisionPolicy.Number => "číslovat", _ => "přepsat po potvrzení"
        };
        return format + "\r\n" + edits +
            " · metadata " + (c.Metadata == ImageMetadataMode.Preserve ? "zachovat" + (c.PreserveGps ? " i s GPS" : "") : "odstranit") + "\r\n" +
            "Výstup: " + output + " · existující soubor: " + collision;
    }

    /// <summary>One editing step in the terms of the settings panel.</summary>
    internal static string Step(ImageEditOperation operation, CultureInfo culture) => operation switch
    {
        WhiteBorderTrimOperation trim => $"ořez bílých okrajů (práh {trim.Threshold}, okraj {trim.Padding} px)",
        ResizeOperation resize => GeometryText.Resize(resize, culture),
        _ => GeometryText.Step(operation, culture) ?? "neznámá úprava"
    };

    internal static string Size(ImageResizeOptions r, CultureInfo culture) => r.Mode switch
    {
        ImageResizeMode.None => "původní rozměry",
        ImageResizeMode.Width => $"šířka {r.Width} px",
        ImageResizeMode.Height => $"výška {r.Height} px",
        ImageResizeMode.Percentage => string.Format(culture, "{0:0.##} %", r.Percent),
        ImageResizeMode.Pad => $"doplnit do {r.Width} × {r.Height} px",
        ImageResizeMode.FillCrop => $"vyplnit a oříznout {r.Width} × {r.Height} px",
        _ => $"vměstnat do {r.Width} × {r.Height} px"
    };
}
