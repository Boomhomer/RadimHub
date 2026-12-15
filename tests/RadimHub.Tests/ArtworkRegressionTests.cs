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
    private static object Geometry(Assembly assembly) => Type(assembly, "CompassGeometry").GetProperty("Default")!.GetValue(null)!;
    private static T Property<T>(object value, string name) => (T)value.GetType().GetProperty(name)!.GetValue(value)!;
    private static void Check(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    public static void Register(Action<string, Action> run)
    {
        run("Artwork: one shared geometry and model edits affect all three modes", SharedModel);
        run("Artwork: Hero, Background and Compact preserve clipping and four DPI scales", Modes);
        run("Artwork: ImageConverter and fallback retain approved pixel baselines", UnchangedMotifs);
        run("Artwork: every Pathfinder ICO frame is the compass tile of the shared model", PathfinderIcon);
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
            Type(assembly, "CompassArtwork").GetMethod("Draw")!.Invoke(null,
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
    // Rebuilds the positional record with one changed member, as an author editing the model would.
    private static object With(object record, string name, object value)
    {
        ConstructorInfo constructor = record.GetType().GetConstructors().Single(c => c.GetParameters().Length > 1);
        return constructor.Invoke([.. constructor.GetParameters().Select(p =>
            p.Name == name ? value : record.GetType().GetProperty(p.Name!)!.GetValue(record))]);
    }
    private static object Variant(string change)
    {
        object source = Geometry(Module);
        switch (change)
        {
            case "center": return With(source, "Center", new PointF(Property<PointF>(source, "Center").X - 8, Property<PointF>(source, "Center").Y + 6));
            case "radius": return With(source, "Radius", Property<float>(source, "Radius") - 7);
            case "needle": return With(source, "NeedleAngle", Property<float>(source, "NeedleAngle") + 30);
            default:
                // The course: the primary trace takes another route to its pad.
                Type traceType = Type(Module, "CompassTrace");
                List<object> traces = Property<IEnumerable>(source, "Traces").Cast<object>().ToList();
                int primary = traces.FindIndex(trace => Property<bool>(trace, "Primary"));
                PointF[] points = [.. Property<IEnumerable<PointF>>(traces[primary], "Points")];
                points[^2] = new(points[^2].X - 10, points[^2].Y); points[^1] = new(points[^1].X - 10, points[^1].Y + 4);
                traces[primary] = With(traces[primary], "Points", Array.AsReadOnly(points));
                Array typed = Array.CreateInstance(traceType, traces.Count);
                for (int i = 0; i < traces.Count; i++) typed.SetValue(traces[i], i);
                return With(source, "Traces", typed);
        }
    }
    private static void SharedModel()
    {
        string ModelJson(Assembly assembly) { object model = Geometry(assembly); return JsonSerializer.Serialize(model, model.GetType()); }
        string original = ModelJson(Module);
        Check(original == ModelJson(Shell), "Consumers have different geometry definitions");
        foreach (string mode in new[] { "Hero", "Background", "Compact" })
        {
            using Bitmap baseline = Render(Module, mode);
            foreach (string change in new[] { "center", "radius", "needle", "trace" })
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
                int painted = 0; var alphas = new List<int>();
                for (int y = 0; y < module.Height; y++) for (int x = 0; x < module.Width; x++)
                {
                    int a = module.GetPixel(x, y).A;
                    if (a != 0) { painted++; alphas.Add(a); }
                    if (x < 8 * scale || y < 8 * scale || x >= module.Width - 8 * scale || y >= module.Height - 8 * scale)
                        Check(a == 0, "Artwork escaped its clip: " + mode);
                }
                Check(painted > (mode == "Compact" ? 180 : 1800) * scale * scale, "Artwork disappeared: " + mode);
                // The dominant line intensity of the mode: a maximum would only measure where several translucent
                // layers stack (the hub of the compass), which saturates in Hero as well.
                alphas.Sort(); alpha.Add(mode, alphas[alphas.Count * 9 / 10]);
            }
            // SET-R17: Hero is drawn at full coverage like Compact; Background stays the faint copy of the Hero.
            Check(alpha["Background"] < alpha["Hero"] && alpha["Hero"] <= alpha["Compact"],
                $"Render modes lost their opacity hierarchy: {string.Join(", ", alpha.Select(pair => pair.Key + " " + pair.Value))}");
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
        // Pixel digests: ImageConverter (the first four) from the approved SET-R17 design (variant B, 15. 12. 2026),
        // FutureModule from approved commit 3a10099. Rozcestnik intentionally has no historical pixel baseline here.
        string[] expected = [
            "BAB92C4E3DC7F638A772BAC93073A1B57C13651BC5CF7E83C83B03AACC9DCFDB",
            "BAB92C4E3DC7F638A772BAC93073A1B57C13651BC5CF7E83C83B03AACC9DCFDB",
            "33AEE01FFBDF3A58FCB8ADC19DDCF25ED235D188E66C12CA90C12131E2D5CAD9",
            "33AEE01FFBDF3A58FCB8ADC19DDCF25ED235D188E66C12CA90C12131E2D5CAD9",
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
    private static void PathfinderIcon()
    {
        // The ICO is generated by tools/RadimHub.BrandingAssets from CompassArtwork.DrawTile. A model change without
        // regenerating the icon fails here, so the tray, the window and the application artwork cannot diverge.
        using Stream stream = Module.GetManifestResourceStream("Rozcestnik.Resources.Rozcestnik.ico")!;
        using var reader = new BinaryReader(stream);
        Check(reader.ReadUInt16() == 0 && reader.ReadUInt16() == 1, "Pathfinder icon is not an ICO");
        int count = reader.ReadUInt16();
        var frames = new List<(int Size, int Length, int Offset)>();
        for (int i = 0; i < count; i++)
        {
            int size = reader.ReadByte(); reader.ReadBytes(7);
            frames.Add((size == 0 ? 256 : size, reader.ReadInt32(), reader.ReadInt32()));
        }
        Check(new[] { 16, 20, 24, 32, 48, 256 }.All(size => frames.Any(frame => frame.Size == size)), "Pathfinder icon lacks a standard frame");
        object style = Type(Module, "ModuleIdentity").GetMethod("For")!.Invoke(null, ["Rozcestnik"])!;
        Color ink = (Color)style.GetType().GetMethod("Ink")!.Invoke(style, [true])!;
        Color accent = (Color)style.GetType().GetMethod("AccentFor")!.Invoke(style, [true])!;
        foreach ((int size, int length, int offset) in frames)
        {
            stream.Position = offset;
            using var frame = new Bitmap(new MemoryStream(reader.ReadBytes(length)));
            using var expected = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(expected))
            {
                g.Clear(Color.Transparent); g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                Type(Module, "CompassArtwork").GetMethod("DrawTile")!.Invoke(null, [g, new RectangleF(0, 0, size, size), ink, accent]);
            }
            Check(frame.Size == expected.Size, "Pathfinder icon frame has a wrong size: " + size);
            // A small tolerance absorbs anti-aliasing differences of GDI+ builds; a changed model differs far more.
            int differing = 0;
            for (int y = 0; y < size; y++) for (int x = 0; x < size; x++)
            {
                Color a = frame.GetPixel(x, y), b = expected.GetPixel(x, y);
                if (Math.Abs(a.A - b.A) + Math.Abs(a.R - b.R) + Math.Abs(a.G - b.G) + Math.Abs(a.B - b.B) > 12) differing++;
            }
            Check(differing <= size * size / 200, $"Pathfinder icon frame {size} px is not generated from the shared model ({differing} px)");
        }
    }
}
