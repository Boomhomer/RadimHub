using System.Xml;
using System.Xml.Linq;
using RadimHub.Restore;
using SkiaSharp;

namespace RadimHub.Mastermind;

internal static class Export
{
    public static void Write(Map map, string path, bool pdf)
    {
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
        Publish(path, pdf ? ".pdf" : ".png", output =>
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
        });
    }

    /// <summary>Aktivní list jako vektorový obrázek ze stejného vykreslení jako PNG a PDF.</summary>
    public static void WriteSvg(Map map, string path)
    {
        byte[] bytes = Svg(map);
        Publish(path, ".svg", output => output.Write(bytes));
    }

    internal static byte[] Svg(Map map)
    {
        var scene = new Geometry(map);
        var bounds = SKRect.Inflate(scene.Bounds, 40, 40);
        float width = MathF.Ceiling(bounds.Width), height = MathF.Ceiling(bounds.Height);
        using var buffer = new MemoryStream();
        using (var canvas = SKSvgCanvas.Create(SKRect.Create(width, height), buffer))
        {
            canvas.Translate(-bounds.Left, -bounds.Top);
            Renderer.Draw(canvas, map, scene, [], 1);
        }
        // Řídicí znaky XML zapsat neumí, na plátně také nic nekreslí.
        string drawing = ExchangeOpml.Clean(System.Text.Encoding.UTF8.GetString(buffer.ToArray()));
        XDocument document;
        try
        {
            using var reader = XmlReader.Create(new StringReader(drawing), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
            document = XDocument.Load(reader, LoadOptions.PreserveWhitespace);
        }
        catch (XmlException e) { throw new InvalidDataException("Mapu se nepodařilo převést do SVG.", e); }
        // Pozadí Skia zapíše i s posunem mapy, patří ale na celou plochu.
        document.Root!.Elements().First(e => e.Name.LocalName == "rect").SetAttributeValue("transform", null);
        // Skia zapisuje jen rozměry. S viewBox lze obrázek libovolně zvětšit.
        document.Root.SetAttributeValue("viewBox", FormattableString.Invariant($"0 0 {width} {height}"));
        foreach (var family in document.Descendants().Attributes("font-family")) family.Value += ", sans-serif";
        // Skia zapisuje tučné písmo jako 600, takže by ho prohlížeč nahradil polotučným řezem. Jinou váhu mapa nepoužívá.
        foreach (var weight in document.Descendants().Attributes("font-weight")) weight.Value = "700";
        // Znak, který v počítači nemá písmo, Skia zapíše jako prázdný text bez polohy.
        document.Descendants().Where(e => e.Name.LocalName == "text" && string.IsNullOrEmpty((string?)e.Attribute("x"))).Remove();
        // Za souřadnicemi písmen nechává Skia čárku, kterou norma nedovoluje a přísnější programy by text posunuly.
        foreach (var place in document.Descendants().Where(e => e.Name.LocalName == "text").Attributes().Where(a => a.Name.LocalName is "x" or "y"))
            place.Value = place.Value.TrimEnd(',', ' ');
        using var result = new MemoryStream();
        document.Save(result, SaveOptions.DisableFormatting);
        return result.ToArray();
    }

    /// <summary>Zapíše výstup vedle cíle a přesune ho na místo až hotový, takže chyba původní soubor nepoškodí.</summary>
    internal static void Publish(string path, string extension, Action<Stream> write)
    {
        LocalStoragePath.Require(path);
        if (!path.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Zkontrolujte příponu souboru.");
        string temp = Path.Combine(Path.GetDirectoryName(path)!, $"{Guid.NewGuid():N}.tmp");
        using var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        try
        {
            write(output);
            output.Flush(true);
            output.Dispose();
            File.Move(temp, path, true);
        }
        finally { output.Dispose(); File.Delete(temp); }
    }
}
