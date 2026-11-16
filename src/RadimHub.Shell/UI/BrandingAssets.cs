using System.Drawing.Drawing2D;

namespace RadimHub.Shell.UI;

// Factories return owned resources. No shared disposable bitmap and no runtime asset paths.
internal static class BrandingAssets
{
    private static Stream Open(string name) => typeof(BrandingAssets).Assembly.GetManifestResourceStream("RadimHub.Branding." + name)
        ?? throw new InvalidOperationException("Chybí vložený grafický prostředek RadimHubu: " + name);
    public static Icon CreateIcon(int size)
    {
        using Stream stream = Open("ApplicationIcon");
        using var icon = new Icon(stream, new Size(size, size));
        return (Icon)icon.Clone();
    }
    public static Bitmap CreateSymbol() => LoadImage("Symbol");
    public static Bitmap CreateLogo() => LoadImage("Logo");
    private static Bitmap LoadImage(string name)
    {
        using Stream stream = Open(name);
        using Image image = Image.FromStream(stream, useEmbeddedColorManagement: true, validateImageData: true);
        return new Bitmap(image);
    }
    public static void DrawImage(Graphics graphics, Image image, RectangleF bounds)
    {
        if (bounds.Width <= 0 || bounds.Height <= 0) return;
        float scale = Math.Min(bounds.Width / image.Width, bounds.Height / image.Height);
        var target = new RectangleF(bounds.X + (bounds.Width - image.Width * scale) / 2,
            bounds.Y + (bounds.Height - image.Height * scale) / 2, image.Width * scale, image.Height * scale);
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
