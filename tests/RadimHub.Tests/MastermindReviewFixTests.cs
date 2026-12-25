using System.Diagnostics;
using System.IO.Compression;
using System.Text;
using RadimHub.Mastermind;
using SkiaSharp;

internal static class MastermindReviewFixTests
{
    private static void Require(bool cond, string msg)
    {
        if (!cond) throw new InvalidOperationException("MM-GS-RF: " + msg);
    }

    private static byte[] MakePng(int w, int h, SKColor color)
    {
        using var surface = SKSurface.Create(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Premul));
        surface.Canvas.Clear(color);
        using var img = surface.Snapshot();
        using var data = img.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    private static Form HostWorkspace(string dataDir, Size size, bool dark, out Workspace ws)
    {
        var form = new Form
        {
            Text = "MM-GS-RF Host",
            FormBorderStyle = FormBorderStyle.None,
            StartPosition = FormStartPosition.Manual,
            Location = new Point(-32000, -32000),
            ClientSize = size,
            ShowInTaskbar = false
        };
        ws = new Workspace(dataDir, null) { Dock = DockStyle.Fill };
        form.Controls.Add(ws);
        form.CreateControl();
        ws.Theme(dark);
        form.PerformLayout();
        ws.PerformLayout();
        Application.DoEvents();
        return form;
    }

    public static void RunRv01PreserveLocalStyles()
    {
        string root = Path.Combine(Path.GetTempPath(), "rh-mmrf-rv01-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            using var form = HostWorkspace(root, new Size(1280, 860), dark: false, out var ws);
            var map = Map.New();
            map = map.Change([map.RootId], n => n with { InheritStyle = true });
            map = map.Add(map.RootId, default, out var branchA).Change([branchA], n => n with { Text = "Větev A" });
            map = map.Add(branchA, default, out var customNode).Change([customNode], n => n with
            {
                Text = "Výjimka",
                LocalStyle = new StyleOverride { Fill = 0xdd2233, Shape = Shape.Ellipse, Bold = true, Size = 22 }
            });
            map = map.Add(branchA, default, out var plainNode).Change([plainNode], n => n with { Text = "Děděný uzel" });
            map = map with
            {
                StyleRules = new SheetStyleRules([new LevelStyleRule(2, new StyleOverride { Italic = true })], BranchPalette.BuiltIn[0])
            };
            ws.ApplyForTest(map);

            // Real UI application path: ApplyThemeToDocument (without clearing local overrides)
            ws.ApplyThemeToDocument(MapTheme.Night);

            var resolved = StyleResolver.ResolveSheet(ws.Document.Active);
            Require(ws.Document.Background == MapTheme.Night.Background, "Theme background should update to Night");
            Require(ws.Document.StyleRules?.Palette?.Name == BranchPalette.BuiltIn[0].Name, "Branch palette must be preserved");
            Require(ws.Document.StyleRules?.Levels.Length == 1 && ws.Document.StyleRules.Levels[0].Depth == 2, "Level rules must be preserved");

            var customStyle = resolved[customNode];
            Require(customStyle.Fill == 0xdd2233, $"Local Fill lost after theme change: {customStyle.Fill:X6}");
            Require(customStyle.Shape == Shape.Ellipse, "Local Shape lost after theme change");
            Require(customStyle.Bold && customStyle.Size == 22, "Local typography lost after theme change");
            Require(customStyle.Italic, "Level rule (Italic) must still apply alongside LocalStyle");

            var plainStyle = resolved[plainNode];
            Require(plainStyle.Fill == MapTheme.Night.Topic.Fill, "Non-overridden node should inherit Night topic fill");

            // Save, reload & PNG export
            string mmPath = Path.Combine(root, "rv01.mmind");
            MapFile.Write(mmPath, ws.Document, null);
            var reloaded = MapFile.Read(mmPath, out _);
            var reloadedCustom = StyleResolver.ResolveNode(reloaded.Map.Active, customNode);
            Require(reloadedCustom.Fill == 0xdd2233 && reloadedCustom.Shape == Shape.Ellipse && reloadedCustom.Bold, "Reload lost preserved local style");
            Export.Write(reloaded.Map, Path.Combine(root, "rv01.png"), pdf: false);
            Require(new FileInfo(Path.Combine(root, "rv01.png")).Length > 100, "Export PNG failed");
        }
        finally { Directory.Delete(root, true); }
    }

    public static void RunRv02IconStoreIntegrityAndBackup()
    {
        string root = Path.Combine(Path.GetTempPath(), "rh-mmrf-rv02-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var store = new ManagedMaps(Path.Combine(root, "full-capacity"));
            store.EnsureStore();

            // 1. Import 128 unique PNG icons
            byte[] firstPng = [];
            LibraryIconEntry? firstEntry = null;
            for (int i = 0; i < ManagedMaps.IconLimit; i++)
            {
                var color = new SKColor((byte)(i * 2), (byte)(255 - i), (byte)((i * 7) % 256), 255);
                byte[] png = MakePng(16, 16, color);
                store.ImportCustomIconTransactional(png, $"Ikona {i + 1}", null, out var entry, out bool dedup);
                Require(!dedup, $"Icon {i + 1} should not be deduplicated");
                if (i == 0) { firstPng = png; firstEntry = entry; }
            }
            Require(store.ReadLibrary().CustomIcons.Length == ManagedMaps.IconLimit, "Expected 128 icons in library");

            // 2. Reject 129th unique icon without leaving orphan file
            byte[] icon129 = MakePng(16, 16, new SKColor(1, 2, 3, 255));
            bool rejected129 = false;
            try { store.ImportCustomIconTransactional(icon129, "Ikona 129", null, out _, out _); }
            catch (InvalidDataException) { rejected129 = true; }
            Require(rejected129, "129th unique icon must be rejected");
            var (missing1, orphan1) = store.DiagnoseAssets();
            Require(missing1.Length == 0 && orphan1.Length == 0, $"Orphan/missing after 129th rejection: missing={missing1.Length}, orphan={orphan1.Length}");
            using (var z = ZipFile.OpenRead(Path.Combine(store.Folder, ManagedMaps.IconsArchive)))
                Require(z.Entries.Count == ManagedMaps.IconLimit, $"Icons archive must contain exactly {ManagedMaps.IconLimit} entries");

            // 3. Duplicate icon at full capacity (128/128) succeeds cleanly
            store.ImportCustomIconTransactional(firstPng, "Duplicita", null, out var dupEntry, out bool wasDedup);
            Require(wasDedup && dupEntry.Sha256 == firstEntry!.Sha256, "Duplicate at full capacity must deduplicate");
            Require(store.ReadLibrary().CustomIcons.Length == ManagedMaps.IconLimit, "Duplicate must not increase count");

            // 4. Backup V2 transfer adapter validation succeeds cleanly after rejected 129th import
            var restoreTarget = MastermindTransfer.Restore(Path.Combine(root, "full-capacity"));
            var rev = restoreTarget.ReadRevision();
            Require(rev != default, "MastermindTransfer revision must succeed after rejected 129th import");

            // 5. Simulated catalog write failure cleans up newly created icon file (and keeps existing files untouched)
            var failStore = new ManagedMaps(Path.Combine(root, "fail-store"));
            failStore.EnsureStore();
            byte[] failPng = MakePng(16, 16, SKColors.Purple);
            bool threwIo = false;
            try
            {
                failStore.ImportCustomIconTransactional(failPng, "Selhani", null, out _, out _,
                    writeLibraryOverride: _ => throw new IOException("Simulated catalog write failure"));
            }
            catch (IOException) { threwIo = true; }
            Require(threwIo, "Simulated IOException must propagate");
            Require(!File.Exists(Path.Combine(failStore.Folder, ManagedMaps.IconsArchive)), "Failed catalog write must roll back newly created icons archive");
            var (mFail, oFail) = failStore.DiagnoseAssets();
            Require(mFail.Length == 0 && oFail.Length == 0, "Fail-store must have zero orphans after rollback");

            // 6. Simulated catalog write failure for template cleans up newly created .mmtemplate file
            bool threwTplIo = false;
            try
            {
                failStore.SaveCustomTemplateTransactional(MapTemplates.Plan(), "Selhana sablona", "Test", null, out _,
                    writeLibraryOverride: _ => throw new IOException("Simulated template catalog write failure"));
            }
            catch (IOException) { threwTplIo = true; }
            Require(threwTplIo, "Simulated template IOException must propagate");
            Require(!File.Exists(Path.Combine(failStore.Folder, ManagedMaps.TemplatesArchive)), "Failed template catalog write must roll back templates archive");

            // 7. Oversized file rejected before reading full bytes into memory
            string hugePath = Path.Combine(root, "huge.png");
            using (var fs = File.Create(hugePath)) fs.SetLength(CustomIconRef.MaxBytes + 4096);
            bool rejectedHuge = false;
            try { ManagedMaps.ReadValidatedIconFileBytes(hugePath); }
            catch (InvalidDataException) { rejectedHuge = true; }
            Require(rejectedHuge, "Oversized icon file (>256 KiB) must be rejected before read");

            // 8. Deleting icon from library does NOT break existing saved .mmind map containing that icon
            var validatedFirst = IconLibrary.LoadAndValidatePng(firstPng, "Embedded");
            var mapWithIcon = Map.New();
            mapWithIcon = mapWithIcon.Add(mapWithIcon.RootId, default, out var nid).Change([nid], n => n with { GraphicIcon = NodeIcon.FromCustom(validatedFirst) });
            string savedMap = Path.Combine(root, "keep-icon.mmind");
            MapFile.Write(savedMap, mapWithIcon, null);
            store.DeleteCustomIconTransactional(firstEntry!.Sha256, null);
            var reloadedMap = MapFile.Read(savedMap, out _);
            Require(reloadedMap.Map.Nodes.Single(n => n.Id == nid).GraphicIcon?.Custom?.Bytes!.SequenceEqual(firstPng) == true,
                "Saved map must retain embedded icon after library deletion");
        }
        finally { Directory.Delete(root, true); }
    }

    public static void RunRv03LegacyV5InheritanceMigration()
    {
        string root = Path.Combine(Path.GetTempPath(), "rh-mmrf-rv03-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            // Build a legacy v5-style map: InheritStyle = false on every node, one node has explicit custom Fill + Shape + Bold
            var legacy = Map.New();
            legacy = legacy.Add(legacy.RootId, default, out var b1).Change([b1], n => n with
            {
                Text = "Hlavní větev",
                InheritStyle = false,
                Style = MapTheme.Blue.Main
            });
            legacy = legacy.Add(b1, default, out var customLegacy).Change([customLegacy], n => n with
            {
                Text = "Individuální v5 uzel",
                InheritStyle = false,
                Style = MapTheme.Blue.Topic with { Fill = 0xffe4e6, Border = 0xe11d48, Shape = Shape.Capsule, Bold = true }
            });
            legacy = legacy.Add(b1, default, out var standardLegacy).Change([standardLegacy], n => n with
            {
                Text = "Standardní v5 uzel",
                InheritStyle = false,
                Style = MapTheme.Blue.Topic
            });
            legacy = legacy with { Theme = MapTheme.Blue };

            // Before any 0.6.x operation, exact concrete styles are preserved
            Require(StyleResolver.ResolveNode(legacy.Active, customLegacy).Fill == 0xffe4e6, "Legacy v5 custom fill must match on load");

            using var form = HostWorkspace(root, new Size(1280, 860), dark: false, out var ws);
            ws.ApplyForTest(legacy);

            // Apply branch palette on legacy map -> customLegacy keeps its explicit Fill/Shape/Bold, standardLegacy inherits palette tint!
            ws.ApplyBranchPalette(BranchPalette.BuiltIn[0]);
            var afterPalette = StyleResolver.ResolveSheet(ws.Document.Active);
            Require(afterPalette[customLegacy].Fill == 0xffe4e6 && afterPalette[customLegacy].Shape == Shape.Capsule && afterPalette[customLegacy].Bold,
                "Legacy explicit Fill/Shape/Bold must survive palette application");
            Require(afterPalette[standardLegacy].Line == BranchPalette.BuiltIn[0].Colors[0],
                "Standard legacy node must inherit branch palette line color");

            // Apply theme change -> customLegacy still keeps its explicit Fill/Shape/Bold, standardLegacy switches to Night!
            ws.ApplyThemeToDocument(MapTheme.Night);
            var afterTheme = StyleResolver.ResolveSheet(ws.Document.Active);
            Require(afterTheme[customLegacy].Fill == 0xffe4e6 && afterTheme[customLegacy].Shape == Shape.Capsule && afterTheme[customLegacy].Bold,
                "Legacy explicit Fill/Shape/Bold must survive theme switch");
            Require(afterTheme[standardLegacy].Fill == MapTheme.Night.Topic.Fill,
                "Standard legacy node must adopt Night topic fill");
        }
        finally { Directory.Delete(root, true); }
    }

    public static void RunRv04AndRv05CustomStylesAndMixedSelection()
    {
        string root = Path.Combine(Path.GetTempPath(), "rh-mmrf-rv0405-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            // RV-04: Custom palette & relation preset round-trip in library + .mmstyle.json + built-in protection
            var store = new ManagedMaps(root);
            store.EnsureStore();
            var customPal = new BranchPalette("Moje firemní", [0x112233, 0x334455, 0x556677]);
            var customNodePreset = new StylePreset("Moje akce", PresetTarget.Node, new StyleOverride { Fill = 0xfef9c3, Bold = true });
            var customRelPreset = new StylePreset("Kritická vazba", PresetTarget.Relation, RelationColor: 0xb91c1c, RelationThickness: 3, RelationStroke: Stroke.Solid, RelationArrows: ArrowEnds.Both);

            var lib = Library.Empty with { Palettes = [customPal], Presets = [customNodePreset, customRelPreset] };
            store.WriteLibrary(lib);
            var readLib = store.ReadLibrary();
            Require(readLib.Palettes.Length == 1 && readLib.Palettes[0].Colors.SequenceEqual([0x112233, 0x334455, 0x556677]), "Custom palette not persisted");
            Require(readLib.Presets.Length == 2 && readLib.Presets.Any(p => p.Target == PresetTarget.Relation && p.Name == "Kritická vazba"), "Custom relation preset not persisted");

            var pkgBytes = new StylePackage(StylePackage.CurrentVersion, [], readLib.Palettes, readLib.Presets).Serialize();
            var pkgRead = StylePackage.Deserialize(pkgBytes);
            Require(pkgRead.Palettes.Length == 1 && pkgRead.Presets.Length == 2, "StylePackage must preserve custom palettes and relation presets");

            // RV-05: Mixed selection where target Fill == Primary node's existing Fill must update ALL selected nodes without altering other properties
            using var form = HostWorkspace(root, new Size(1280, 860), dark: false, out var ws);
            var map = Map.New();
            map = map.Add(map.RootId, default, out var nA).Change([nA], n => n with
            {
                Text = "Uzel A (červený)",
                LocalStyle = new StyleOverride { Fill = 0xdc2626, Shape = Shape.Rounded }
            });
            map = map.Add(map.RootId, default, out var nB).Change([nB], n => n with
            {
                Text = "Uzel B (modrý)",
                LocalStyle = new StyleOverride { Fill = 0x2563eb, Shape = Shape.Rectangle }
            });
            map = map.Add(map.RootId, default, out var nC).Change([nC], n => n with
            {
                Text = "Uzel C (zelený)",
                LocalStyle = new StyleOverride { Fill = 0x16a34a, Shape = Shape.Capsule }
            });
            ws.ApplyForTest(map);
            ws.SelectNodesForTest(nA, nB, nC);

            // Apply primary node's own Fill (0xdc2626) to the mixed selection
            ws.ApplyStyleOverrideToSelection(new StyleOverride { Fill = 0xdc2626 });

            var res = StyleResolver.ResolveSheet(ws.Document.Active);
            Require(res[nA].Fill == 0xdc2626 && res[nB].Fill == 0xdc2626 && res[nC].Fill == 0xdc2626,
                $"All 3 selected nodes must become 0xDC2626, got A={res[nA].Fill:X6}, B={res[nB].Fill:X6}, C={res[nC].Fill:X6}");
            Require(res[nA].Shape == Shape.Rounded && res[nB].Shape == Shape.Rectangle && res[nC].Shape == Shape.Capsule,
                "Mixed selection Fill update must NOT alter unrelated Shape properties");

            // Single Undo reverts all 3 nodes atomically
            ws.UndoForTest();
            var afterUndo = StyleResolver.ResolveSheet(ws.Document.Active);
            Require(afterUndo[nB].Fill == 0x2563eb && afterUndo[nC].Fill == 0x16a34a, "Single Undo must revert mixed selection edit");
        }
        finally { Directory.Delete(root, true); }
    }

    public static void CaptureVisualEvidence(string outputDir)
    {
        Directory.CreateDirectory(outputDir);
        string root = Path.Combine(Path.GetTempPath(), "rh-mmrf-vis-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            byte[] pngIcon = MakePng(28, 28, SKColors.DeepSkyBlue);
            var customIcon = IconLibrary.LoadAndValidatePng(pngIcon, "Projekt");

            var map = MapTemplates.Plan();
            map = map.Add(map.RootId, default, out var hi).Change([hi], n => n with
            {
                Text = "Klíčové rozhodnutí",
                GraphicIcon = NodeIcon.FromBuiltIn("prio-star"),
                LocalStyle = new StyleOverride { Fill = 0xfffbeb, Border = 0xd97706, Weight = 2, Ink = 0x92400e, Bold = true, Shape = Shape.Capsule }
            });
            map = map.Add(hi, default, out var sub).Change([sub], n => n with
            {
                Text = "Vlastní PNG ikona",
                GraphicIcon = NodeIcon.FromCustom(customIcon)
            });

            var specs = new (string Name, Size Size, bool Dark)[]
            {
                ("editor-light-1280x860.png", new Size(1280, 860), false),
                ("editor-dark-1280x860.png", new Size(1280, 860), true),
                ("editor-light-840x600.png", new Size(840, 600), false),
                ("editor-dark-840x600.png", new Size(840, 600), true)
            };

            foreach (var (name, size, dark) in specs)
            {
                using var form = HostWorkspace(root, size, dark, out var ws);
                form.Show();
                ws.ApplyForTest(map);
                ws.SelectNodesForTest(hi);
                form.PerformLayout();
                ws.PerformLayout();
                Application.DoEvents();
                ws.Refresh();
                Application.DoEvents();
                using var bmp = new Bitmap(size.Width, size.Height);
                ws.DrawToBitmap(bmp, new Rectangle(Point.Empty, size));
                string dest = Path.Combine(outputDir, name);
                bmp.Save(dest, System.Drawing.Imaging.ImageFormat.Png);
                Require(new FileInfo(dest).Length > 10000, $"Captured image {name} is unexpectedly small ({new FileInfo(dest).Length} B)");
            }
        }
        finally { Directory.Delete(root, true); }
    }
}
