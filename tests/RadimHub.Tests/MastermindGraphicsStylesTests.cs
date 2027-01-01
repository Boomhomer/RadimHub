using System.Diagnostics;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using RadimHub.Backup;
using RadimHub.Mastermind;
using RadimHub.Restore;
using SkiaSharp;

internal static class MastermindGraphicsStylesTests
{
    private static void Require(bool cond, string msg)
    {
        if (!cond) throw new Exception(msg);
    }

    private static byte[] MakeValidPng(int w, int h, SKColor color)
    {
        using var surface = SKSurface.Create(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Premul));
        surface.Canvas.Clear(color);
        using var img = surface.Snapshot();
        using var data = img.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    public static void RunBlock01Icons()
    {
        // 48 built-in vector icons across 6 categories
        Require(IconLibrary.BuiltIn.Length == 48, $"Expected 48 built-in icons, got {IconLibrary.BuiltIn.Length}");
        Require(IconLibrary.BuiltIn.Select(i => i.Id).Distinct(StringComparer.Ordinal).Count() == 48, "Duplicate built-in icon IDs");
        Require(IconLibrary.BuiltIn.Select(i => i.Category).Distinct().Count() == 6, "Expected 6 icon categories");

        // Render every built-in icon to Skia canvas without exception
        using (var surface = SKSurface.Create(new SKImageInfo(32, 32)))
        {
            foreach (var bi in IconLibrary.BuiltIn)
            {
                surface.Canvas.Clear(SKColors.Transparent);
                IconLibrary.DrawBuiltIn(surface.Canvas, bi.Id, SKRect.Create(2, 2, 28, 28), SKColors.Black);
            }
        }

        // Valid PNG import & validation
        byte[] png = MakeValidPng(32, 32, SKColors.CornflowerBlue);
        var custom = IconLibrary.LoadAndValidatePng(png, "  Moje ikona  ");
        Require(custom.Valid && custom.Name == "Moje ikona" && custom.Width == 32 && custom.Height == 32, "Valid PNG icon metadata mismatch");

        // Reject invalid bytes / non-PNG / oversized dimension
        bool rejectedCorrupt = false;
        try { IconLibrary.LoadAndValidatePng(Encoding.UTF8.GetBytes("not a png at all 1234567890"), "bad"); }
        catch (InvalidDataException) { rejectedCorrupt = true; }
        Require(rejectedCorrupt, "Corrupt PNG must be rejected");

        bool rejectedOversized = false;
        try { IconLibrary.LoadAndValidatePng(MakeValidPng(600, 32, SKColors.Red), "too-wide"); }
        catch (InvalidDataException) { rejectedOversized = true; }
        Require(rejectedOversized, "Oversized PNG (>512px) must be rejected");

        // Save v6 .mmind with built-in + custom PNG icon, reload on clean profile without library, verify export PNG+PDF
        string root = Path.Combine(Path.GetTempPath(), "rh-mmgs-01-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var map = Map.New();
            map = map.Add(map.RootId, default, out var childA).Change([childA], n => n with
            {
                Text = "Uzel s vektorovou ikonou",
                GraphicIcon = NodeIcon.FromBuiltIn("status-check")
            });
            map = map.Add(map.RootId, default, out var childB).Change([childB], n => n with
            {
                Text = "Uzel s PNG ikonou",
                GraphicIcon = NodeIcon.FromCustom(custom)
            });

            string path = Path.Combine(root, "icons.mmind");
            MapFile.Write(path, map, null);

            var loaded = MapFile.Read(path, out _);
            Require(loaded.Version == MapFile.CurrentVersion, $"Expected v6, got v{loaded.Version}");
            var loadedA = loaded.Map.Nodes.Single(n => n.Id == childA);
            var loadedB = loaded.Map.Nodes.Single(n => n.Id == childB);
            Require(loadedA.GraphicIcon?.BuiltInId == "status-check", "Built-in icon lost after reload");
            Require(loadedB.GraphicIcon?.Custom?.Sha256 == custom.Sha256 && loadedB.GraphicIcon.Custom.Bytes!.SequenceEqual(png), "Custom PNG icon lost after reload");

            // Clipboard copy/paste & Duplicate preserve custom icon
            var frag = ClipboardContent.Copy(loaded.Map, [childB]);
            var clipBytes = MapFile.ClipboardBytes(frag);
            using var ms = new MemoryStream(clipBytes);
            var clipDoc = MapFile.Read(ms);
            var pasted = ClipboardContent.Paste(loaded.Map, clipDoc.Map, map.RootId, out var inserted);
            var pastedNode = pasted.Nodes.Single(n => n.Id == inserted[0]);
            Require(pastedNode.GraphicIcon?.Custom?.Sha256 == custom.Sha256 && pastedNode.GraphicIcon.Custom.Bytes != null, "Clipboard paste lost custom icon");

            var dup = ClipboardContent.Duplicate(loaded.Map, [childB], out var dupIds);
            Require(dup.Nodes.Single(n => n.Id == dupIds[0]).GraphicIcon?.Custom?.Sha256 == custom.Sha256, "Duplicate lost custom icon");

            // Export PNG and PDF across all 3 view modes
            foreach (var vm in new[] { ViewMode.Compact, ViewMode.Standard, ViewMode.Expanded })
            {
                var vmMap = loaded.Map with { ViewMode = vm };
                string pngOut = Path.Combine(root, $"out-{vm}.png");
                string pdfOut = Path.Combine(root, $"out-{vm}.pdf");
                Export.Write(vmMap, pngOut, pdf: false);
                Export.Write(vmMap, pdfOut, pdf: true);
                Require(new FileInfo(pngOut).Length > 100 && new FileInfo(pdfOut).Length > 100, $"Export failed for {vm}");
            }
        }
        finally { Directory.Delete(root, true); }
    }

    public static void RunBlock02ThemesPalettesPresets()
    {
        Require(MapTheme.BuiltIn.Length == 16, $"Expected 16 built-in themes, got {MapTheme.BuiltIn.Length}");
        Require(BranchPalette.BuiltIn.Length == 14, $"Expected 14 built-in palettes, got {BranchPalette.BuiltIn.Length}");
        Require(StylePreset.BuiltInNodePresets.Length == 8, $"Expected 8 node presets, got {StylePreset.BuiltInNodePresets.Length}");
        Require(StylePreset.BuiltInRelationPresets.Length == 3, $"Expected 3 relation presets, got {StylePreset.BuiltInRelationPresets.Length}");

        // StylePackage round-trip & strict validation
        var pkg = new StylePackage(
            StylePackage.CurrentVersion,
            [new NamedTheme("Vlastní motiv", MapTheme.Nordic)],
            [new BranchPalette("Vlastní paleta", [0x112233, 0x445566, 0x778899])],
            [new StylePreset("Vlastní preset", PresetTarget.Node, new StyleOverride { Fill = 0xffeeaa, Bold = true })]);

        var bytes = pkg.Serialize();
        var roundTrip = StylePackage.Deserialize(bytes);
        Require(roundTrip.Themes.Length == 1 && roundTrip.Palettes.Length == 1 && roundTrip.Presets.Length == 1, "StylePackage round-trip failed");

        // Reject unknown properties in StylePackage
        bool rejectedUnknown = false;
        try
        {
            StylePackage.Deserialize(Encoding.UTF8.GetBytes("{\"version\":1,\"themes\":[],\"palettes\":[],\"presets\":[],\"evil\":true}"));
        }
        catch (Exception ex) when (MapFile.Expected(ex)) { rejectedUnknown = true; }
        Require(rejectedUnknown, "StylePackage must reject unknown JSON properties");
    }

    public static void RunBlock03StyleInheritanceAndCompat()
    {
        // 3-level map: Root -> BranchA -> Leaf1 (with LocalStyle override) & Leaf2 (pure inherited), Root -> BranchB
        var map = Map.New();
        map = map.Change([map.RootId], n => n with { InheritStyle = true });
        map = map.Add(map.RootId, default, out var branchA).Change([branchA], n => n with { Text = "Větev A" });
        map = map.Add(map.RootId, default, out var branchB).Change([branchB], n => n with { Text = "Větev B" });
        map = map.Add(branchA, default, out var leaf1).Change([leaf1], n => n with
        {
            Text = "List 1 (lokální výjimka)",
            LocalStyle = new StyleOverride { Fill = 0x123456, Bold = true }
        });
        map = map.Add(branchA, default, out var leaf2).Change([leaf2], n => n with { Text = "List 2 (děděný)" });

        var palette = BranchPalette.BuiltIn[0]; // [0x385ac9, 0x06796f, ...]
        var level2 = new LevelStyleRule(2, new StyleOverride { Italic = true, Padding = 15 });
        map = MapTheme.Forest.Apply(map, preserveLocalOverrides: true) with
        {
            StyleRules = new SheetStyleRules([level2], palette)
        };
        // Set branch-level override on branchB
        map = map.Change([branchB], n => n with { BranchStyle = new StyleOverride { Shape = Shape.Ellipse } });

        var resolved = StyleResolver.ResolveSheet(map.Active);
        Require(resolved[branchA].Fill == palette.Colors[0], "BranchA should inherit palette color 0");
        Require(resolved[branchB].Fill == palette.Colors[1], "BranchB should inherit palette color 1");
        Require(resolved[leaf2].Line == palette.Colors[0], "Leaf2 should inherit BranchA palette tint");
        Require(resolved[leaf2].Italic && resolved[leaf2].Padding == 15, "Leaf2 should inherit depth-2 level rule");
        Require(resolved[leaf1].Fill == 0x123456 && resolved[leaf1].Bold && resolved[leaf1].Italic, "Leaf1 should merge LocalStyle over Level rule");

        // Move leaf1 & leaf2 to BranchB -> inherited color & BranchB's Ellipse shape update, Leaf1's local Fill stays
        var moved = map.Attach([leaf1, leaf2], branchB);
        var movedResolved = StyleResolver.ResolveSheet(moved.Active);
        Require(movedResolved[leaf2].Line == palette.Colors[1] && movedResolved[leaf2].Shape == Shape.Ellipse, "Moved Leaf2 should inherit BranchB palette & BranchStyle");
        Require(movedResolved[leaf1].Fill == 0x123456 && movedResolved[leaf1].Shape == Shape.Ellipse, "Moved Leaf1 should keep LocalStyle Fill and inherit BranchB Shape");

        // Reset override on Leaf1
        var reset = moved.Change([leaf1], n => n with { LocalStyle = null, InheritStyle = true });
        var resetResolved = StyleResolver.ResolveSheet(reset.Active);
        Require(resetResolved[leaf1].Fill == MapTheme.Forest.Topic.Fill, "Reset Leaf1 should revert to theme topic Fill");

        // History Undo/Redo restores effective styles cleanly
        var history = new History(map);
        history.Apply(moved);
        history.Apply(reset);
        history.Undo();
        Require(StyleResolver.ResolveNode(history.Current.Active, leaf1).Fill == 0x123456, "Undo should restore LocalStyle");
        history.Undo();
        Require(StyleResolver.ResolveNode(history.Current.Active, leaf2).Line == palette.Colors[0], "Second Undo should restore BranchA inheritance");
        history.Redo();
        Require(StyleResolver.ResolveNode(history.Current.Active, leaf2).Line == palette.Colors[1], "Redo should re-apply BranchB inheritance");

        // All 7 structures resolve & build geometry cleanly
        foreach (Structure st in Enum.GetValues<Structure>())
        {
            var switched = Geometry.Switch(moved, st);
            var geom = new Geometry(switched);
            Require(geom.ResolvedStyles.Count == switched.Nodes.Length, $"Geometry missing resolved styles for {st}");
        }

        // Backward compat: legacy node with InheritStyle == false retains exact concrete Style
        var legacyStyle = new Style { Fill = 0xabcdef, Ink = 0x111111, Size = 20 };
        var legacyMap = Map.New();
        legacyMap = legacyMap.Change([legacyMap.RootId], n => n with { Style = legacyStyle, InheritStyle = false })
            with { Theme = MapTheme.Night };
        Require(StyleResolver.ResolveNode(legacyMap.Active, legacyMap.RootId) == legacyStyle, "Legacy non-inheriting node must keep concrete Style");

        // Strict v5 guard: a v5 archive containing v6 fields must be rejected
        string root = Path.Combine(Path.GetTempPath(), "rh-mmgs-v5-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            string v6Path = Path.Combine(root, "v6.mmind");
            MapFile.Write(v6Path, moved, null);
            string fakeV5Path = Path.Combine(root, "fake-v5.mmind");
            using (var srcZip = ZipFile.OpenRead(v6Path))
            using (var dstZip = ZipFile.Open(fakeV5Path, ZipArchiveMode.Create))
            {
                foreach (var entry in srcZip.Entries)
                {
                    using var s = entry.Open();
                    using var sr = new StreamReader(s, Encoding.UTF8);
                    string content = sr.ReadToEnd();
                    if (entry.FullName == "map.json")
                        content = content.Replace($"\"version\":{MapFile.CurrentVersion}", "\"version\":5", StringComparison.Ordinal);
                    using var d = dstZip.CreateEntry(entry.FullName).Open();
                    byte[] data = Encoding.UTF8.GetBytes(content);
                    d.Write(data, 0, data.Length);
                }
            }
            bool rejectedFakeV5 = false;
            try { MapFile.Read(fakeV5Path, out _); }
            catch (InvalidDataException) { rejectedFakeV5 = true; }
            Require(rejectedFakeV5, "v5 archive containing v6 style fields must be rejected");
        }
        finally { Directory.Delete(root, true); }
    }

    public static void RunBlock04TemplatesAndFloatingPalette()
    {
        Require(MapTemplates.BuiltIn.Length == 24, $"Expected 24 built-in templates, got {MapTemplates.BuiltIn.Length}");
        foreach (var bt in MapTemplates.BuiltIn)
        {
            var m = bt.Create();
            m.Validate();
            var g = new Geometry(m);
            Require(g.Boxes.Count >= 4, $"Template {bt.Name} has too few nodes");
        }

        // Custom template: default strips notes & attachments, cleans dangling InternalLink to omitted sheet
        var src = Map.New();
        src = src.Add(src.RootId, default, out var n1).Change([n1], n => n with { Text = "Úkol", Note = "Citlivá poznámka" });
        src = src.AddSheet("Tajný list");
        Guid secretSheetId = src.SheetId;
        src = src.OpenSheet(src.Others[0].SheetId);
        Guid mainSheetId = src.SheetId;
        src = src.Change([n1], n => n with
        {
            InternalLink = new InternalLink(InternalLinkKind.Sheet, TargetSheetId: secretSheetId, Label: "Odkaz na tajný list")
        });

        var tpl = MapTemplates.CreateTemplateFromMap(src, new TemplateExportOptions([mainSheetId]));
        Require(tpl.Sheets.Count() == 1, "Template should keep only selected sheet");
        var tplNode = tpl.Nodes.Single(n => n.Text == "Úkol");
        Require(tplNode.Note == "", "Default template must strip notes");
        Require(tplNode.InternalLink == null, "Template must remove dangling internal link to omitted sheet");

        // Instantiate twice -> completely independent DocumentId & Node IDs
        var inst1 = MapTemplates.Instantiate(tpl);
        var inst2 = MapTemplates.Instantiate(tpl);
        Require(inst1.DocumentId != inst2.DocumentId && inst1.DocumentId != tpl.DocumentId, "Instantiated maps must have unique DocumentId");
        Require(!inst1.Nodes.Select(n => n.Id).Intersect(inst2.Nodes.Select(n => n.Id)).Any(), "Instantiated maps must have independent Node IDs");

        // FloatingPalette must be non-selectable and clamp inside canvas avoiding minimap
        using var fp = new FloatingPalette();
        Require(!fp.TabStop && !fp.CanSelect, "FloatingPalette must never steal focus (Selectable=false)");
        var mm = new Rectangle(600, 400, 180, 120);
        fp.PositionNear(new RectangleF(620, 420, 120, 40), new Size(800, 560), mm);
        Require(fp.Left >= 0 && fp.Top >= 0 && fp.Right <= 800 && fp.Bottom <= 560, "FloatingPalette must stay within canvas bounds");
        Require(!fp.Bounds.IntersectsWith(mm), "FloatingPalette must not overlap minimap");
    }

    public static void RunBlock05BackupAndPerformance()
    {
        string root = Path.Combine(Path.GetTempPath(), "rh-mmgs-bkp-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            BackupLab.MastermindGsRoundTrip(root);

            // 200-node performance check: switch theme + palette + build geometry
            var big = Map.New();
            big = big.Change([big.RootId], n => n with { InheritStyle = true });
            for (int b = 0; b < 10; b++)
            {
                big = big.Add(big.RootId, default, out var bid).Change([bid], n => n with { Text = $"Větev {b + 1}" });
                for (int k = 0; k < 19; k++)
                {
                    big = big.Add(bid, default, out var kid).Change([kid], n => n with
                    {
                        Text = $"Téma {b + 1}.{k + 1}",
                        GraphicIcon = NodeIcon.FromBuiltIn(IconLibrary.BuiltIn[(b * 19 + k) % IconLibrary.BuiltIn.Length].Id)
                    });
                }
            }
            Require(big.Nodes.Length == 201, $"Expected 201 nodes, got {big.Nodes.Length}");
            var sw = Stopwatch.StartNew();
            var themed = MapTheme.Night.Apply(big) with { StyleRules = new SheetStyleRules([], BranchPalette.BuiltIn[1]) };
            var geom = new Geometry(themed);
            sw.Stop();
            Console.WriteLine($"  [MM-GS 200-node] theme+palette+geometry={sw.ElapsedMilliseconds} ms");
            Require(geom.Boxes.Count == 201 && sw.ElapsedMilliseconds < 2000, $"200-node geometry too slow: {sw.ElapsedMilliseconds} ms");
        }
        finally { Directory.Delete(root, true); }
    }
}
