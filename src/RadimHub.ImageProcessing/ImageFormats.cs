using ImageMagick;

namespace RadimHub.ImageProcessing;

public static class ImageFormats
{
    private sealed record Profile(string Label, MagickFormat Coder, bool UsesQuality, params string[] Extensions);

    private static readonly Dictionary<ImageFileFormat, Profile> Profiles = new()
    {
        [ImageFileFormat.Jpeg] = new("JPG", MagickFormat.Jpeg, true, ".jpg", ".jpeg"),
        [ImageFileFormat.Png] = new("PNG", MagickFormat.Png, false, ".png"),
        [ImageFileFormat.WebP] = new("WebP", MagickFormat.WebP, true, ".webp"),
        [ImageFileFormat.Avif] = new("AVIF", MagickFormat.Avif, true, ".avif"),
        [ImageFileFormat.Tiff] = new("TIFF", MagickFormat.Tiff, false, ".tif", ".tiff"),
        [ImageFileFormat.Bmp] = new("BMP", MagickFormat.Bmp, false, ".bmp"),
        [ImageFileFormat.Gif] = new("GIF", MagickFormat.Gif, false, ".gif")
    };

    private static readonly HashSet<string> InputExtensions = Profiles.Values.SelectMany(p => p.Extensions).ToHashSet(StringComparer.OrdinalIgnoreCase);
    public static string FileFilter { get; } = "Obrázky|" + string.Join(";", Profiles.Values.SelectMany(p => p.Extensions).Select(ext => "*" + ext)) + "|Všechny soubory|*.*";
    public static bool IsImagePath(string path) => InputExtensions.Contains(Path.GetExtension(path));
    public static string Extension(ImageFileFormat format) => Profiles[format].Extensions[0];
    public static string Label(ImageFileFormat format) => Profiles[format].Label;
    public static bool UsesQuality(ImageFileFormat format) => Profiles[format].UsesQuality;
    internal static MagickFormat NativeFormat(ImageFileFormat format) => Profiles[format].Coder;
}
