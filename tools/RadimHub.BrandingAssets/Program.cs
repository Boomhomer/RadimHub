using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using RadimHub.VisualIdentity;

// Three reproducible uses, no runtime dependency of the application:
//   RadimHub.BrandingAssets <square.png> <output.ico> [preview.png]
//   RadimHub.BrandingAssets radimnexus <assets/branding> [icon-preview.png]
//   RadimHub.BrandingAssets pathfinder <output.ico> <output.png> [icon-preview.png]
// The second derives every production asset of RadimNexus from the unchanged originals in <assets/branding>/source.
// The third draws each frame of the Pathfinder icon from the shared compass model (RN-05), so small frames use the
// compact rule of the model instead of a downscaled large image.
if (args.Length >= 2 && args[0] == "radimnexus")
{
    if (args.Length > 3) return Usage();
    RadimNexus.Derive(args[1], args.Length == 3 ? args[2] : null);
    return 0;
}
if (args.Length >= 3 && args[0] == "pathfinder")
{
    if (args.Length > 4) return Usage();
    IconFile.Write(PathfinderIcon.Frame, PathfinderIcon.Sizes, args[1], args.Length == 4 ? args[3] : null);
    using (Bitmap image = PathfinderIcon.Frame(PathfinderIcon.ImageSize)) image.Save(args[2], ImageFormat.Png);
    return 0;
}
if (args.Length is < 2 or > 3) return Usage();
using (var source = new Bitmap(args[0])) IconFile.Write(source, args[1], args.Length == 3 ? args[2] : null);
return 0;

static int Usage()
{
    Console.Error.WriteLine("Usage: RadimHub.BrandingAssets <square.png> <output.ico> [preview.png]");
    Console.Error.WriteLine("       RadimHub.BrandingAssets radimnexus <assets/branding> [icon-preview.png]");
    Console.Error.WriteLine("       RadimHub.BrandingAssets pathfinder <output.ico> <output.png> [icon-preview.png]");
    return 1;
}

internal static class PathfinderIcon
{
    public static readonly int[] Sizes = [16, 20, 24, 32, 40, 48, 64, 128, 256];
    public const int ImageSize = 512;

    /// <summary>One frame: the compact compass on its tile in the dark-surface colours of Pathfinder.</summary>
    public static Bitmap Frame(int size)
    {
        ModuleIdentity identity = ModuleIdentity.For("Rozcestnik");
        var frame = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using Graphics g = Graphics.FromImage(frame);
        g.Clear(Color.Transparent);
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        CompassArtwork.DrawTile(g, new RectangleF(0, 0, size, size), identity.Ink(true), identity.AccentFor(true));
        return frame;
    }
}

internal static class RadimNexus
{
    // Approved by the user for RN-01: the light-theme wordmark "Radim" becomes this dark navy. Only neutral light pixels
    // change; alpha, geometry, the symbol and the blue "Nexus" stay bit-identical.
    public static readonly Color LightWordmark = Color.FromArgb(0x0B, 0x16, 0x26);
    private const int ContentAlpha = 16;

    public static void Derive(string branding, string? preview)
    {
        string source = Path.Combine(branding, "source");
        using var symbol = Load(Path.Combine(source, "radimnexus-symbol.png"));
        using var logo = Load(Path.Combine(source, "radimnexus-logo-horizontal-transparent.png"));

        // Symbol: a centered square around the visible shape. Only fully transparent area is removed.
        Rectangle shape = AlphaBounds(symbol, ContentAlpha);
        int side = (int)Math.Ceiling(Math.Max(shape.Width, shape.Height) / 0.92);
        var square = new Rectangle(shape.X + shape.Width / 2 - side / 2, shape.Y + shape.Height / 2 - side / 2, side, side);
        using var icon = Crop(symbol, square);
        Save(icon, Path.Combine(branding, "radimnexus-icon.png"));
        IconFile.Write(icon, Path.Combine(branding, "radimnexus.ico"), preview);

        // Horizontal logo: the transparent margin is reduced to a uniform safe border; nothing visible is cut.
        Rectangle content = AlphaBounds(logo, ContentAlpha);
        int margin = (int)Math.Round(content.Height * 0.02);
        var bounds = Rectangle.Inflate(content, margin, margin);
        using var dark = Crop(logo, bounds);
        Save(dark, Path.Combine(branding, "radimnexus-logo-dark.png"));
        using var light = Crop(logo, bounds);
        int changed = Recolor(light);
        Save(light, Path.Combine(branding, "radimnexus-logo-light.png"));
        Console.WriteLine($"Symbol {shape} -> square {square}; logo {content} -> {bounds}; light wordmark pixels {changed}.");
    }

    private static Bitmap Load(string path)
    {
        using var file = new Bitmap(path);
        // Bitmap(path) keeps a file lock; a straight 32bpp ARGB copy keeps exact, non-premultiplied values.
        return file.Clone(new Rectangle(Point.Empty, file.Size), PixelFormat.Format32bppArgb);
    }

    private static void Save(Bitmap bitmap, string path) => bitmap.Save(path, ImageFormat.Png);

    private static Bitmap Crop(Bitmap source, Rectangle bounds)
    {
        if (!new Rectangle(Point.Empty, source.Size).Contains(bounds))
            throw new InvalidDataException($"Crop {bounds} leaves the source {source.Size}; padding would be required.");
        return source.Clone(bounds, PixelFormat.Format32bppArgb);
    }

    internal static Rectangle AlphaBounds(Bitmap bitmap, int threshold)
    {
        int[] pixels = Pixels(bitmap);
        int left = bitmap.Width, top = bitmap.Height, right = -1, bottom = -1;
        for (int y = 0; y < bitmap.Height; y++)
            for (int x = 0; x < bitmap.Width; x++)
                if ((pixels[y * bitmap.Width + x] >>> 24) >= threshold)
                { left = Math.Min(left, x); top = Math.Min(top, y); right = Math.Max(right, x); bottom = Math.Max(bottom, y); }
        if (right < 0) throw new InvalidDataException("The image has no visible content.");
        return Rectangle.FromLTRB(left, top, right + 1, bottom + 1);
    }

    // Neutral light pixels are the white wordmark and its anti-aliased edge; the blue parts have almost no red.
    internal static bool IsWordmark(int argb)
    {
        int r = (argb >> 16) & 255, g = (argb >> 8) & 255, b = argb & 255;
        return (argb >>> 24) > 0 && Math.Min(r, Math.Min(g, b)) >= 96 && Math.Max(r, Math.Max(g, b)) - Math.Min(r, Math.Min(g, b)) <= 32;
    }

    private static int Recolor(Bitmap bitmap)
    {
        int[] pixels = Pixels(bitmap), changed = [0];
        int rgb = LightWordmark.ToArgb() & 0x00FFFFFF;
        for (int i = 0; i < pixels.Length; i++)
            if (IsWordmark(pixels[i])) { pixels[i] = (int)(pixels[i] & 0xFF000000) | rgb; changed[0]++; }
        var data = bitmap.LockBits(new Rectangle(Point.Empty, bitmap.Size), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        try { for (int y = 0; y < bitmap.Height; y++) Marshal.Copy(pixels, y * bitmap.Width, data.Scan0 + y * data.Stride, bitmap.Width); }
        finally { bitmap.UnlockBits(data); }
        return changed[0];
    }

    internal static int[] Pixels(Bitmap bitmap)
    {
        var pixels = new int[bitmap.Width * bitmap.Height];
        var data = bitmap.LockBits(new Rectangle(Point.Empty, bitmap.Size), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try { for (int y = 0; y < bitmap.Height; y++) Marshal.Copy(data.Scan0 + y * data.Stride, pixels, y * bitmap.Width, bitmap.Width); }
        finally { bitmap.UnlockBits(data); }
        return pixels;
    }
}

internal static class IconFile
{
    private static readonly int[] Sizes = [16, 24, 32, 48, 64, 128, 256];

    public static void Write(Bitmap source, string output, string? preview)
    {
        if (source.Width != source.Height) throw new InvalidDataException("The icon source must be square; cropping is not allowed.");
        Write(size =>
        {
            var frame = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            using Graphics g = Graphics.FromImage(frame);
            using var edges = new ImageAttributes();
            g.Clear(Color.Transparent); g.CompositingMode = CompositingMode.SourceCopy;
            g.CompositingQuality = CompositingQuality.HighQuality;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            edges.SetWrapMode(WrapMode.TileFlipXY);
            g.DrawImage(source, new Rectangle(0, 0, size, size), 0, 0, source.Width, source.Height, GraphicsUnit.Pixel, edges);
            return frame;
        }, Sizes, output, preview);
        Console.WriteLine($"Source {source.Width} x {source.Height} retained in full.");
    }

    /// <summary>Writes an ICO whose frames are produced per size by <paramref name="render"/>.</summary>
    public static void Write(Func<int, Bitmap> render, int[] sizes, string output, string? preview)
    {
        var frames = new List<byte[]>();
        foreach (int size in sizes)
        {
            using Bitmap frame = render(size);
            using var buffer = new MemoryStream(); frame.Save(buffer, ImageFormat.Png); frames.Add(buffer.ToArray());
        }
        using (var file = File.Create(output))
        using (var writer = new BinaryWriter(file))
        {
            writer.Write((ushort)0); writer.Write((ushort)1); writer.Write((ushort)sizes.Length);
            int offset = 6 + sizes.Length * 16;
            for (int i = 0; i < sizes.Length; i++)
            {
                byte dimension = sizes[i] == 256 ? (byte)0 : (byte)sizes[i];
                writer.Write(dimension); writer.Write(dimension); writer.Write((byte)0); writer.Write((byte)0);
                writer.Write((ushort)1); writer.Write((ushort)32); writer.Write(frames[i].Length); writer.Write(offset);
                offset += frames[i].Length;
            }
            foreach (byte[] frame in frames) writer.Write(frame);
        }
        if (preview is not null) Preview(frames, sizes, preview);
        Console.WriteLine($"ICO: {string.Join(", ", sizes)} px, RGBA/PNG frames.");
    }

    // A contact sheet shows each exact ICO frame at native size and nearest-neighbor zoom.
    private static void Preview(List<byte[]> frames, int[] Sizes, string path)
    {
        using var preview = new Bitmap(Sizes.Length * 172, 260, PixelFormat.Format32bppArgb);
        using Graphics g = Graphics.FromImage(preview);
        g.Clear(Color.FromArgb(244, 247, 250));
        using var font = new Font("Segoe UI", 10);
        using var dark = new SolidBrush(Color.FromArgb(16, 29, 43));
        for (int i = 0; i < Sizes.Length; i++)
        {
            using var buffer = new MemoryStream(frames[i]); using var bitmap = new Bitmap(buffer);
            int x = i * 172;
            g.DrawString(Sizes[i] + " px", font, Brushes.Black, x + 12, 8);
            int native = Math.Min(64, Sizes[i]);
            g.FillRectangle(dark, x + 86, 40, 74, 74);
            g.DrawImage(bitmap, new Rectangle(x + 14, 45, native, native));
            g.DrawImage(bitmap, new Rectangle(x + 91, 45, native, native));
            g.InterpolationMode = InterpolationMode.NearestNeighbor; g.PixelOffsetMode = PixelOffsetMode.Half;
            g.DrawImage(bitmap, new Rectangle(x + 23, 126, 126, 126));
            g.InterpolationMode = InterpolationMode.Default; g.PixelOffsetMode = PixelOffsetMode.Default;
        }
        preview.Save(path, ImageFormat.Png);
    }
}
