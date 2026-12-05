using System.Collections;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using RadimHub.Contracts;
using RadimHub.Modules.Rozcestnik;
using RadimHub.Shell;
using RadimHub.Shell.UI;

internal static class ArtworkRegressionTests
{
    private static readonly Assembly Module = typeof(RozcestnikModule).Assembly;
    private static readonly Assembly Shell = typeof(MainForm).Assembly;
    private static Type Type(Assembly assembly, string name) => assembly.GetType("RadimHub.VisualIdentity." + name, true)!;
    private static object Geometry(Assembly assembly) => Type(assembly, "ConnectionGeometry").GetProperty("Default")!.GetValue(null)!;
    private static T Property<T>(object value, string name) => (T)value.GetType().GetProperty(name)!.GetValue(value)!;
    private static void Check(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    public static void Register(Action<string, Action> run)
    {
        run("Artwork: one shared geometry and model edits affect all three modes", SharedModel);
        run("Artwork: Hero, Background and Compact preserve clipping and four DPI scales", Modes);
        run("Artwork: ImageConverter and fallback retain approved pixel baselines", UnchangedMotifs);
    }
    private static Bitmap Render(Assembly assembly, string mode, float scale = 1, object? geometry = null, string id = "Rozcestnik", bool dark = true, bool emphasized = false)
    {
        SizeF extent = mode == "Compact" ? new(40, 40) : new(224, 144);
        var bitmap = new Bitmap((int)Math.Ceiling((extent.Width + 16) * scale), (int)Math.Ceiling((extent.Height + 16) * scale));
        using Graphics graphics = Graphics.FromImage(bitmap); graphics.Clear(Color.Transparent);
        RectangleF bounds = new(8 * scale, 8 * scale, extent.Width * scale, extent.Height * scale);
        object style = Type(assembly, "ModuleIdentity").GetMethod("For")!.Invoke(null, [id])!;
        Color ink = (Color)style.GetType().GetMethod("Ink")!.Invoke(style, [dark])!;
        Color accent = (Color)style.GetType().GetMethod("AccentFor")!.Invoke(style, [dark])!;
        object renderMode = Enum.Parse(Type(assembly, "ArtworkMode"), mode);
        if (geometry is null)
            Type(assembly, "ModuleArtworkDrawing").GetMethod("Draw")!.Invoke(null,
                [graphics, bounds, Property<object>(style, "Motif"), ink, accent, renderMode, emphasized]);
        else
            Type(assembly, "ConnectionArtwork").GetMethod("Draw")!.Invoke(null,
                [graphics, bounds, geometry, renderMode, ink, accent, emphasized]);
        Check(graphics.Transform.IsIdentity, "Renderer leaked its transform");
        return bitmap;
    }
    private static string Hash(Bitmap image)
    {
        BitmapData data = image.LockBits(new Rectangle(Point.Empty, image.Size), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            byte[] bytes = new byte[data.Stride * data.Height]; Marshal.Copy(data.Scan0, bytes, 0, bytes.Length);
            return Convert.ToHexString(SHA256.HashData(bytes));
        }
        finally { image.UnlockBits(data); }
    }
    private static object Variant(string change)
    {
        object source = Geometry(Module);
        List<object> nodes = Property<IEnumerable>(source, "Nodes").Cast<object>().ToList();
        List<object> links = Property<IEnumerable>(source, "Links").Cast<object>().ToList();
        Type nodeType = Type(Module, "ConnectionNode"), linkType = Type(Module, "ConnectionLink");
        PointF point = Property<PointF>(nodes[0], "Position"); float size = Property<float>(nodes[0], "Size"), radius = Property<float>(nodes[0], "Radius");
        float bend = Property<float>(source, "Bend");
        switch (change)
        {
            case "position": point = new(point.X - 14, point.Y + 12); break;
            case "node-count":
                nodes.Add(Activator.CreateInstance(nodeType, [new PointF(112, 22), 18f, 4f, false])!);
                links.Add(Activator.CreateInstance(linkType, [0, nodes.Count - 1, false])!); break;
            case "curve": bend = .2f; break;
            case "shape": size = 50; radius = 2; break;
        }
        nodes[0] = Activator.CreateInstance(nodeType, [point, size, radius, true])!;
        Array typedNodes = Array.CreateInstance(nodeType, nodes.Count), typedLinks = Array.CreateInstance(linkType, links.Count);
        for (int i = 0; i < nodes.Count; i++) typedNodes.SetValue(nodes[i], i);
        for (int i = 0; i < links.Count; i++) typedLinks.SetValue(links[i], i);
        return Activator.CreateInstance(Type(Module, "ConnectionGeometry"), [Property<SizeF>(source, "Canvas"), typedNodes, typedLinks, bend])!;
    }
    private static void SharedModel()
    {
        string ModelJson(Assembly assembly) { object model = Geometry(assembly); return JsonSerializer.Serialize(model, model.GetType()); }
        string original = ModelJson(Module);
        Check(original == ModelJson(Shell), "Consumers have different geometry definitions");
        foreach (string mode in new[] { "Hero", "Background", "Compact" })
        {
            using Bitmap baseline = Render(Module, mode);
            foreach (string change in new[] { "position", "node-count", "curve", "shape" })
            {
                using Bitmap edited = Render(Module, mode, geometry: Variant(change));
                Check(Hash(edited) != Hash(baseline), $"Model {change} did not reach {mode}");
            }
        }
        Check(ModelJson(Module) == original, "Model edit test changed the shared default");
    }
    private static void Modes()
    {
        foreach (float scale in new[] { 1f, 1.25f, 1.5f, 2f })
        foreach (bool dark in new[] { false, true })
        {
            var alpha = new Dictionary<string, int>();
            foreach (string mode in new[] { "Hero", "Background", "Compact" })
            {
                using Bitmap module = Render(Module, mode, scale, dark: dark);
                using Bitmap shell = Render(Shell, mode, scale, dark: dark);
                Check(Hash(module) == Hash(shell), "Mode differs between consumers: " + mode);
                int painted = 0, maxAlpha = 0;
                for (int y = 0; y < module.Height; y++) for (int x = 0; x < module.Width; x++)
                {
                    int a = module.GetPixel(x, y).A; maxAlpha = Math.Max(maxAlpha, a);
                    if (a != 0) painted++;
                    if (x < 8 * scale || y < 8 * scale || x >= module.Width - 8 * scale || y >= module.Height - 8 * scale)
                        Check(a == 0, "Artwork escaped its clip: " + mode);
                }
                Check(painted > (mode == "Compact" ? 180 : 1800) * scale * scale, "Artwork disappeared: " + mode);
                alpha.Add(mode, maxAlpha);
            }
            Check(alpha["Background"] < alpha["Hero"] && alpha["Hero"] < alpha["Compact"], "Render modes lost their opacity hierarchy");
        }
        // Narrow background with a separate caller clip: oversized decoration must
        // respect both the panel's clip and its own requested drawing frame.
        foreach (string id in new[] { "Rozcestnik", "ImageConverter", "FutureModule" })
        {
            using var narrow = new Bitmap(80, 120); using Graphics g = Graphics.FromImage(narrow);
            g.Clear(Color.Transparent); g.SetClip(new Rectangle(10, 10, 60, 100));
            object style = Type(Module, "ModuleIdentity").GetMethod("For")!.Invoke(null, [id])!;
            Type(Module, "ModuleArtworkDrawing").GetMethod("Draw")!.Invoke(null,
                [g, new RectangleF(-70, -20, 224, 180), Property<object>(style, "Motif"), Color.Turquoise, Color.Teal,
                    Enum.Parse(Type(Module, "ArtworkMode"), "Background"), false]);
            for (int y = 0; y < narrow.Height; y++) for (int x = 0; x < narrow.Width; x++)
                if (x < 10 || x >= 70 || y < 10 || y >= 110) Check(narrow.GetPixel(x, y).A == 0, "Background ignored caller clip");
            g.ResetClip(); g.Clear(Color.Transparent);
            Type(Module, "ModuleArtworkDrawing").GetMethod("Draw")!.Invoke(null,
                [g, new RectangleF(20, 30, 40, 60), Property<object>(style, "Motif"), Color.Turquoise, Color.Teal,
                    Enum.Parse(Type(Module, "ArtworkMode"), "Background"), false]);
            for (int y = 0; y < narrow.Height; y++) for (int x = 0; x < narrow.Width; x++)
                if (x < 20 || x >= 60 || y < 30 || y >= 90) Check(narrow.GetPixel(x, y).A == 0, "Background ignored its own bounds");
        }
    }
    private static void UnchangedMotifs()
    {
        // Pixel digests captured independently from approved commit 3a10099.
        // Rozcestnik intentionally has no historical pixel baseline here.
        string[] expected = [
            "463B97912C9524AC388F43ECB42B0ECAF5C68F72B053EE41513F586D1C903197",
            "5B9EE2E9CA9D83553A757B00A4A5720858237861C455C0345CAFCE96BF2324F2",
            "9910439184C27B4A3D734B09AF546FBE2637C0A64FD82E2B5D27DC35C0580869",
            "4D10A70CE19CE96C9BC1E779AEF80718A0AD33376E950E7EDD9F5F748390FC52",
            "C56864909AB2F4DDEC53A15056C9D7D4B3E0C4461F3B217E4A93334C680B0A46",
            "399F93E3D3C16DF91FB9FAB26BCAF47493AD13135EE892DBB3C93FD8FB2C80C9",
            "822FB71154AB2B720FF9F96DFEB923C0F2D9B52AF1EE9C3EA38A1CEC55B85129",
            "01FAE7AF0C3FB9EB037D99504049B4073D494198E9B07CF9E0BAC281A6D188F7"];
        int index = 0;
        foreach (string id in new[] { "ImageConverter", "FutureModule" })
        foreach (bool dark in new[] { false, true })
        foreach (bool emphasized in new[] { false, true })
        {
            using var bitmap = new Bitmap(256, 142); using Graphics g = Graphics.FromImage(bitmap);
            // The digests cover the artwork, not the Shell palette: keep the Surface colours of the baseline commit,
            // which the style guide (a1a6020) later changed on purpose.
            g.Clear(dark ? Color.FromArgb(0x20, 0x35, 0x49) : Color.White); g.SmoothingMode = SmoothingMode.AntiAlias;
            object profile = Type(Module, "ModuleIdentity").GetMethod("For")!.Invoke(null, [id])!;
            Type(Module, "ModuleArtworkDrawing").GetMethod("DrawIllustration")!.Invoke(null,
                [g, new RectangleF(8, 8, 240, 126), Property<object>(profile, "Motif"), (Color)profile.GetType().GetMethod("Ink")!.Invoke(profile, [dark])!, emphasized]);
            Check(Hash(bitmap) == expected[index++], "Unrelated artwork changed: " + id);
        }
    }
}
