using System.Text;
using RadimHub.Mastermind;
using SkiaSharp;

internal static class MastermindDiagramTests
{
    private static void Check(bool condition, string message = "Assertion failed")
    {
        if (!condition) throw new InvalidOperationException("MM-DS: " + message);
    }

    public static void RunMinimap()
    {
        // 1. Negative coordinates & exact inverse transform
        var negBounds = new SKRect(-2400, -1600, -400, -200);
        var vp = new SKRect(-1800, -1200, -900, -600);
        var t = MinimapTransform.Create(negBounds, vp, 184, 124);
        Check(t.Scale > 0 && float.IsFinite(t.Scale), "Scale must be positive finite");
        var probe = new SKPoint(-1350.5f, -720.25f);
        var mini = t.WorldToMini(probe);
        var back = t.MiniToWorld(mini);
        Check(MathF.Abs(back.X - probe.X) < 0.01f && MathF.Abs(back.Y - probe.Y) < 0.01f, "Round-trip world<->mini failed");
        var vpMini = t.WorldRectToMini(vp);
        Check(vpMini.Left >= 0 && vpMini.Top >= 0 && vpMini.Right <= 184 && vpMini.Bottom <= 124, "Viewport rect out of minimap bounds");

        // 2. Empty bounds & extreme aspect ratios
        var emptyT = MinimapTransform.Create(SKRect.Empty, SKRect.Empty, 184, 124);
        Check(emptyT.Scale > 0 && float.IsFinite(emptyT.Scale), "Empty map transform failed");
        var wideT = MinimapTransform.Create(new SKRect(0, 0, 5000, 120), new SKRect(0, 0, 400, 300), 184, 124);
        var tallT = MinimapTransform.Create(new SKRect(0, 0, 120, 5000), new SKRect(0, 0, 400, 300), 184, 124);
        Check(wideT.Scale > 0 && tallT.Scale > 0, "Extreme aspect ratio transform failed");

        // 3. WorkspaceLayout persistence + backward compatibility without minimapOpen
        string dir = Path.Combine(Path.GetTempPath(), "RadimHub-mmds-mini-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var store = new WorkspaceLayoutStore(dir);
            // Old workspace.json without minimapOpen must load cleanly with MinimapOpen = true
            File.WriteAllText(store.FilePath,
                """{"schemaVersion":1,"libraryOpen":true,"inspectorOpen":false,"libraryWidth":240,"inspectorWidth":310,"showGrid":false}""",
                new UTF8Encoding(false));
            var legacy = store.Load();
            Check(legacy.Error == null && legacy.CanSave && legacy.Layout.MinimapOpen && !legacy.Layout.ShowGrid, "Legacy workspace.json failed");

            Check(store.Save(legacy.Layout with { MinimapOpen = false }, out var err) && err == null, "Save minimapOpen=false failed");
            var reloaded = new WorkspaceLayoutStore(dir).Load();
            Check(reloaded.Error == null && !reloaded.Layout.MinimapOpen && reloaded.Layout.LibraryWidth == 240, "Reload minimapOpen=false failed");
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
        Console.WriteLine("PASS: MM-DS-05 minimap transform and workspace.json");
    }
}
