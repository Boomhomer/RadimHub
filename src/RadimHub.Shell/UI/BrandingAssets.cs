using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace RadimHub.Shell.UI;

// Factories return owned resources. No shared disposable bitmap and no runtime asset paths.
internal static class BrandingAssets
{
    /// <summary>Display name of the application. Technical identifiers (assemblies, data, mutexes) stay RadimHub.</summary>
    public const string ProductName = "RadimNexus";

    private static Stream Open(string name) => typeof(BrandingAssets).Assembly.GetManifestResourceStream("RadimHub.Branding." + name)
        ?? throw new InvalidOperationException("Chybí vložený grafický prostředek RadimNexusu: " + name);
    public static Icon CreateIcon(int size)
    {
        using Stream stream = Open("ApplicationIcon");
        using var icon = new Icon(stream, new Size(size, size));
        return (Icon)icon.Clone();
    }
    /// <summary>The horizontal logo for the surface: white wordmark on dark, the derived navy wordmark on light.</summary>
    public static Bitmap CreateLogo(bool darkSurface) => LoadImage(darkSurface ? "LogoDark" : "LogoLight");
    /// <summary>Raster artwork of the Settings card (transparent background, both themes); small surfaces keep the vector glyph.</summary>
    public static Bitmap CreateSettingsArtwork() => LoadImage("SettingsArtwork");
    private static Bitmap LoadImage(string name)
    {
        using Stream stream = Open(name);
        using Image image = Image.FromStream(stream, useEmbeddedColorManagement: true, validateImageData: true);
        return new Bitmap(image);
    }
    /// <summary>Largest uniform fit of <paramref name="size"/> into <paramref name="bounds"/>, centered.</summary>
    public static RectangleF Fit(Size size, RectangleF bounds)
    {
        float scale = Math.Min(bounds.Width / size.Width, bounds.Height / size.Height);
        return new(bounds.X + (bounds.Width - size.Width * scale) / 2, bounds.Y + (bounds.Height - size.Height * scale) / 2,
            size.Width * scale, size.Height * scale);
    }
    /// <summary>
    /// A high-quality downscaled copy at the exact device size, so small surfaces do not resample a large source on every paint.
    /// The caller owns the result.
    /// </summary>
    public static Bitmap Scale(Image image, Size target)
    {
        var result = new Bitmap(Math.Max(1, target.Width), Math.Max(1, target.Height), PixelFormat.Format32bppPArgb);
        using Graphics graphics = Graphics.FromImage(result);
        using var edges = new ImageAttributes();
        edges.SetWrapMode(WrapMode.TileFlipXY);
        graphics.Clear(Color.Transparent);
        graphics.CompositingMode = CompositingMode.SourceCopy;
        graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
        graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
        graphics.CompositingQuality = CompositingQuality.HighQuality;
        graphics.DrawImage(image, new Rectangle(Point.Empty, result.Size), 0, 0, image.Width, image.Height, GraphicsUnit.Pixel, edges);
        return result;
    }
    public static void DrawImage(Graphics graphics, Image image, RectangleF bounds)
    {
        if (bounds.Width <= 0 || bounds.Height <= 0) return;
        RectangleF target = Fit(image.Size, bounds);
        var state = graphics.Save();
        try
        {
            graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
            graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
            graphics.CompositingQuality = CompositingQuality.HighQuality;
            graphics.DrawImage(image, target);
        }
        finally { graphics.Restore(state); }
    }
}
