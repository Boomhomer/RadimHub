using System.Drawing.Imaging;
using RadimHub.VisualIdentity;

namespace Rozcestnik;

// The module and tray icon are rendered from the shared compass model, so they always
// match the artwork on the home card and in the sidebar. No bitmap asset is embedded.
internal static class AppIcon
{
    private static readonly int[] Sizes = [16, 20, 24, 32, 40, 48, 64, 256];

    public static Icon Create()
    {
        using var stream = new MemoryStream(IconFile());
        return new Icon(stream, SystemInformation.SmallIconSize);
    }

    public static Bitmap CreateBitmap() => Render(256);

    private static Bitmap Render(int size)
    {
        var bitmap = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using Graphics graphics = Graphics.FromImage(bitmap);
        graphics.Clear(Color.Transparent);
        ModuleIdentity identity = ModuleIdentity.For("Rozcestnik");
        CompassArtwork.DrawIcon(graphics, new RectangleF(0, 0, size, size), CompassGeometry.Default,
            identity.Accent, identity.LightAccent);
        return bitmap;
    }

    // A multi-resolution .ico with PNG entries, so Windows picks a sharp image for
    // the tray, the taskbar and every DPI instead of scaling one bitmap.
    private static byte[] IconFile()
    {
        var images = new List<byte[]>();
        foreach (int size in Sizes)
        {
            using Bitmap bitmap = Render(size);
            using var png = new MemoryStream();
            bitmap.Save(png, ImageFormat.Png);
            images.Add(png.ToArray());
        }
        using var file = new MemoryStream();
        using var writer = new BinaryWriter(file);
        writer.Write((short)0); writer.Write((short)1); writer.Write((short)Sizes.Length);
        int offset = 6 + 16 * Sizes.Length;
        for (int i = 0; i < Sizes.Length; i++)
        {
            byte dimension = (byte)(Sizes[i] >= 256 ? 0 : Sizes[i]);
            writer.Write(dimension); writer.Write(dimension); writer.Write((byte)0); writer.Write((byte)0);
            writer.Write((short)1); writer.Write((short)32);
            writer.Write(images[i].Length); writer.Write(offset);
            offset += images[i].Length;
        }
        foreach (byte[] image in images) writer.Write(image);
        writer.Flush();
        return file.ToArray();
    }
}
