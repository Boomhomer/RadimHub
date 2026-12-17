using RadimHub.Restore;
using SkiaSharp;

namespace RadimHub.Mastermind;

internal static class Export
{
    public static void Write(Map map, string path, bool pdf)
    {
        LocalStoragePath.Require(path);
        if (!path.EndsWith(pdf ? ".pdf" : ".png", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Zkontrolujte příponu souboru.");
        var scene = new Geometry(map);
        var bounds = SKRect.Inflate(scene.Bounds, 40, 40);
        float scale = Math.Min(pdf ? 1 : 2, (pdf ? 14000 : 6000) / Math.Max(bounds.Width, bounds.Height));
        int width = (int)Math.Ceiling(bounds.Width * scale), height = (int)Math.Ceiling(bounds.Height * scale);
        void Draw(SKCanvas canvas)
        {
            canvas.Scale(scale);
            canvas.Translate(-bounds.Left, -bounds.Top);
            Renderer.Draw(canvas, map, scene, [], scale);
        }
        string temp = Path.Combine(Path.GetDirectoryName(path)!, $"{Guid.NewGuid():N}.tmp");
        using var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        try
        {
            if (pdf)
            {
                using var document = SKDocument.CreatePdf(output);
                Draw(document.BeginPage(width, height));
                document.EndPage();
                document.Close();
            }
            else
            {
                using var surface = SKSurface.Create(new SKImageInfo(width, height));
                Draw(surface.Canvas);
                using var image = surface.Snapshot();
                using var data = image.Encode(SKEncodedImageFormat.Png, 100);
                data.SaveTo(output);
            }
            output.Flush(true);
            output.Dispose();
            File.Move(temp, path, true);
        }
        finally { output.Dispose(); File.Delete(temp); }
    }
}
