using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using RadimHub.VisualIdentity;

namespace RadimHub.Controls;

/// <summary>
/// Raster module artwork that replaces the vector Hero and Background motifs of the modules (the Shell uses the same
/// rendering for its Settings artwork); modules without an image keep the vector motif. Small Compact glyphs stay vector. The sources are glowing images made for dark surfaces:
/// on light ones they are darkened to keep their contrast. All results are owned by the caller.
/// </summary>
public static class ModuleArtworkImage
{
    /// <summary>The square artwork extends past its fitted square, because the sources have a wide transparent margin.</summary>
    public const float Overscan = .08f;

    public static bool Has(string moduleId) => Resource(ModuleIdentity.For(moduleId).Motif) is not null;

    /// <summary>The full-size source of the module's artwork, or null when the module has only vector artwork.</summary>
    public static Bitmap? CreateSource(string moduleId) => CreateSource(ModuleIdentity.For(moduleId).Motif);

    internal static Bitmap? CreateSource(ModuleMotif motif)
    {
        if (Resource(motif) is not { } name) return null;
        using Stream stream = typeof(ModuleArtworkImage).Assembly.GetManifestResourceStream("RadimHub.Controls.Artwork." + name)
            ?? throw new InvalidOperationException("Chybí vložený artwork modulu: " + name);
        using Image image = Image.FromStream(stream, useEmbeddedColorManagement: true, validateImageData: true);
        return new Bitmap(image);
    }

    private static string? Resource(ModuleMotif motif) => motif switch
    {
        ModuleMotif.Notebook => "Memoir",
        ModuleMotif.Compass => "Pathfinder",
        ModuleMotif.ImageLayers => "Prism",
        ModuleMotif.XmlDocument => "Synapse",
        ModuleMotif.DeskCalendar => "Calendar",
        _ => null
    };

    /// <summary>
    /// The artwork fitted uniformly and centered in <paramref name="bounds"/> by the aspect of <paramref name="source"/>,
    /// including <see cref="Overscan"/>.
    /// </summary>
    public static RectangleF Target(RectangleF bounds, Size source)
    {
        float scale = Math.Min(bounds.Width / Math.Max(1, source.Width), bounds.Height / Math.Max(1, source.Height));
        float width = source.Width * scale, height = source.Height * scale;
        var fitted = new RectangleF(bounds.X + (bounds.Width - width) / 2, bounds.Y + (bounds.Height - height) / 2, width, height);
        return RectangleF.Inflate(fitted, width * Overscan, height * Overscan);
    }

    /// <summary>A high-quality copy at the exact device size for the surface theme, with an overall opacity.</summary>
    public static Bitmap Render(Image source, Size size, bool darkSurface, float opacity = 1)
    {
        size = new(Math.Max(1, size.Width), Math.Max(1, size.Height));
        var result = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppPArgb);
        using Graphics graphics = Graphics.FromImage(result);
        using var attributes = new ImageAttributes();
        attributes.SetWrapMode(WrapMode.TileFlipXY);
        // A mild darkening on light surfaces: stronger values turn the sources' dark glass bodies almost black.
        float alpha = (darkSurface ? 1 : 1.1f) * opacity;
        attributes.SetColorMatrix(darkSurface
            ? new ColorMatrix([[1, 0, 0, 0, 0], [0, 1, 0, 0, 0], [0, 0, 1, 0, 0], [0, 0, 0, alpha, 0], [0, 0, 0, 0, 1]])
            : new ColorMatrix([[.8f, 0, 0, 0, 0], [0, .82f, 0, 0, 0], [0, 0, .86f, 0, 0], [0, 0, 0, alpha, 0], [0, 0, 0, 0, 1]]));
        graphics.Clear(Color.Transparent);
        graphics.CompositingMode = CompositingMode.SourceCopy;
        graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
        graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
        graphics.CompositingQuality = CompositingQuality.HighQuality;
        graphics.DrawImage(source, new Rectangle(Point.Empty, size), 0, 0, source.Width, source.Height, GraphicsUnit.Pixel, attributes);
        return result;
    }
}
