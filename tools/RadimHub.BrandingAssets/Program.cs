using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

if (args.Length is < 2 or > 3)
{
    Console.Error.WriteLine("Usage: RadimHub.BrandingAssets <square.png> <output.ico> [preview.png]");
    return 1;
}
using var source = new Bitmap(args[0]);
if (source.Width != source.Height) throw new InvalidDataException("The icon source must be square; cropping is not allowed.");
int[] sizes = [16, 24, 32, 48, 64, 128, 256];
var frames = new List<byte[]>();
foreach (int size in sizes)
{
    using var frame = new Bitmap(size, size, PixelFormat.Format32bppArgb);
    using (Graphics g = Graphics.FromImage(frame))
    using (var edges = new ImageAttributes())
    {
        g.Clear(Color.Transparent); g.CompositingMode = CompositingMode.SourceCopy;
        g.CompositingQuality = CompositingQuality.HighQuality;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        edges.SetWrapMode(WrapMode.TileFlipXY);
        g.DrawImage(source, new Rectangle(0, 0, size, size), 0, 0, source.Width, source.Height, GraphicsUnit.Pixel, edges);
    }
    using var buffer = new MemoryStream(); frame.Save(buffer, ImageFormat.Png); frames.Add(buffer.ToArray());
}
using (var file = File.Create(args[1]))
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
if (args.Length == 3)
{
    // A contact sheet shows each exact ICO frame at native size and nearest-neighbor zoom.
    using var preview = new Bitmap(7 * 172, 260, PixelFormat.Format32bppArgb);
    using Graphics g = Graphics.FromImage(preview);
    g.Clear(Color.FromArgb(244, 247, 250));
    using var font = new Font("Segoe UI", 10);
    using var dark = new SolidBrush(Color.FromArgb(16, 29, 43));
    for (int i = 0; i < sizes.Length; i++)
    {
        using var buffer = new MemoryStream(frames[i]); using var bitmap = new Bitmap(buffer);
        int x = i * 172;
        g.DrawString(sizes[i] + " px", font, Brushes.Black, x + 12, 8);
        int native = Math.Min(64, sizes[i]);
        g.FillRectangle(dark, x + 86, 40, 74, 74);
        g.DrawImage(bitmap, new Rectangle(x + 14, 45, native, native));
        g.DrawImage(bitmap, new Rectangle(x + 91, 45, native, native));
        g.InterpolationMode = InterpolationMode.NearestNeighbor; g.PixelOffsetMode = PixelOffsetMode.Half;
        g.DrawImage(bitmap, new Rectangle(x + 23, 126, 126, 126));
        g.InterpolationMode = InterpolationMode.Default; g.PixelOffsetMode = PixelOffsetMode.Default;
    }
    preview.Save(args[2], ImageFormat.Png);
}
Console.WriteLine($"ICO: {string.Join(", ", sizes)} px, RGBA/PNG frames; source {source.Width} x {source.Height} retained in full.");
return 0;
