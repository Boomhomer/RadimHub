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

    internal static void AssertNoNodeOverlap(Geometry scene, string context)
    {
        var list = scene.Boxes.Values.ToArray();
        for (int i = 0; i < list.Length; i++)
            for (int j = i + 1; j < list.Length; j++)
                Check(!list[i].Bounds.IntersectsWith(list[j].Bounds),
                    $"{context}: overlap between '{list[i].Node.Text}' ({list[i].Bounds}) and '{list[j].Node.Text}' ({list[j].Bounds})");
    }

    public static void RunTimeline()
    {
        var map = MastermindTests.Sample(36);
        var originalIds = map.Nodes.Select(n => (n.Id, n.ParentId, n.Order, n.Text)).ToArray();
        var history = new History(map);
        history.Apply(Geometry.Switch(history.Current, Structure.Timeline));
        var tl = history.Current;
        Check(tl.Layout == Structure.Timeline, "Layout did not switch to Timeline");
        Check(tl.Nodes.Select(n => (n.Id, n.ParentId, n.Order, n.Text)).SequenceEqual(originalIds), "Timeline switch altered hierarchy/data");

        var scene = new Geometry(tl);
        var scene2 = new Geometry(tl);
        Check(scene.Boxes.Count == tl.Nodes.Length, "Not all nodes placed in Timeline");
        Check(scene.Spines.Count == 1 && scene.Spines[0].ArrowHead, "Timeline axis spine missing");
        AssertNoNodeOverlap(scene, "Timeline 36");

        // Determinism
        foreach (var kv in scene.Boxes)
            Check(scene2.Boxes[kv.Key].Bounds == kv.Value.Bounds, "Timeline layout not deterministic");

        // Root at left, milestones strictly left-to-right and alternating above/below axis
        var rootBox = scene.Boxes[tl.RootId];
        var milestones = tl.Nodes.Where(n => n.ParentId == tl.RootId).OrderBy(n => n.Order).ToArray();
        Check(milestones.Length >= 3, "Expected >= 3 milestones");
        float prevX = rootBox.Bounds.Right;
        for (int i = 0; i < milestones.Length; i++)
        {
            var mb = scene.Boxes[milestones[i].Id];
            Check(mb.Center.X > prevX, $"Milestone {i} not strictly to the right of previous");
            if (i % 2 == 0) Check(mb.Bounds.Bottom < rootBox.Center.Y, $"Even milestone {i} should be above axis");
            else Check(mb.Bounds.Top > rootBox.Center.Y, $"Odd milestone {i} should be below axis");
            prevX = mb.Center.X;
            Check(scene.Hit(new(mb.Center.X, mb.Center.Y)) == mb, "Timeline hit-test failed");

            // Subtopics expand away from axis
            foreach (var child in tl.Nodes.Where(n => n.ParentId == milestones[i].Id))
            {
                var cb = scene.Boxes[child.Id];
                if (i % 2 == 0) Check(cb.Bounds.Bottom < mb.Bounds.Top, "Above-axis subtopic should expand upward");
                else Check(cb.Bounds.Top > mb.Bounds.Bottom, "Below-axis subtopic should expand downward");
            }
        }

        // Folding milestone hides descendants
        var folded = tl.Change([milestones[0].Id], n => n with { Folded = true });
        var foldedScene = new Geometry(folded);
        Check(foldedScene.Boxes.Count < scene.Boxes.Count, "Folding milestone did not hide subtopics");
        AssertNoNodeOverlap(foldedScene, "Timeline folded");

        // Undo/redo is 1 step
        history.Undo();
        Check(history.Current.Layout == map.Layout, "Undo Timeline switch failed");
        history.Redo();
        Check(history.Current.Layout == Structure.Timeline, "Redo Timeline switch failed");

        // 200-node zero overlap check
        var big = Geometry.Switch(MastermindTests.Sample(200), Structure.Timeline);
        AssertNoNodeOverlap(new Geometry(big), "Timeline 200");

        Console.WriteLine("PASS: MM-DS-01 Timeline geometry, chronology, alternation, fold and 200-node overlap");
    }

    public static void RunIshikawa()
    {
        var map = MastermindTests.Sample(40);
        // Make some texts long and multi-line to verify adaptive rib sizing
        map = map.Change([map.Nodes[1].Id], n => n with { Text = "Velmi dlouhý název hlavní kategorie příčin\nna dva řádky" });
        var ish = Geometry.Switch(map, Structure.Ishikawa);
        var scene = new Geometry(ish);
        var scene2 = new Geometry(ish);
        Check(scene.Boxes.Count == ish.Nodes.Length, "Not all nodes placed in Ishikawa");
        Check(scene.Spines.Count == 1 && scene.Spines[0].ArrowHead, "Ishikawa main spine missing");
        AssertNoNodeOverlap(scene, "Ishikawa 40");

        // Determinism
        foreach (var kv in scene.Boxes)
            Check(scene2.Boxes[kv.Key].Bounds == kv.Value.Bounds, "Ishikawa layout not deterministic");

        // Root head on right; spine ends at root left edge
        var rootBox = scene.Boxes[ish.RootId];
        Check(scene.Spines[0].End.X <= rootBox.Bounds.Left + 1f && scene.Spines[0].Start.X < scene.Spines[0].End.X,
            "Ishikawa spine must point right into root head");

        var ribs = ish.Nodes.Where(n => n.ParentId == ish.RootId).OrderBy(n => n.Order).ToArray();
        Check(ribs.Length >= 3, "Expected >= 3 main ribs");
        for (int i = 0; i < ribs.Length; i++)
        {
            var rb = scene.Boxes[ribs[i].Id];
            Check(rb.Bounds.Right < rootBox.Bounds.Left + 40f, "Rib category should be to the left of root head");
            if (i % 2 == 0) Check(rb.Bounds.Bottom < rootBox.Center.Y, $"Even rib {i} should be above spine");
            else Check(rb.Bounds.Top > rootBox.Center.Y, $"Odd rib {i} should be below spine");
            Check(scene.Hit(new(rb.Center.X, rb.Center.Y)) == rb, "Ishikawa hit-test failed");
        }

        // Works with arbitrary category count (e.g. 2 categories, no 6M requirement)
        var small = Map.New();
        small = small.Add(small.RootId, default, out var c1).Add(small.RootId, default, out var c2);
        small = small.Add(c1, default, out var sub1).Add(sub1, default, out _);
        small = Geometry.Switch(small, Structure.Ishikawa);
        AssertNoNodeOverlap(new Geometry(small), "Ishikawa 2-rib");

        // 200-node zero overlap check
        var big = Geometry.Switch(MastermindTests.Sample(200), Structure.Ishikawa);
        AssertNoNodeOverlap(new Geometry(big), "Ishikawa 200");

        Console.WriteLine("PASS: MM-DS-02 Ishikawa geometry, spine, slanted ribs, 2-rib and 200-node overlap");
    }

    public static void RunRadial()
    {
        // Asymmetric map: one heavy branch with 6 leaves, two light branches with 1 leaf each, plus long title
        var map = Map.New();
        map = map.Add(map.RootId, default, out var b1)
                 .Add(map.RootId, default, out var b2)
                 .Add(map.RootId, default, out var b3);
        map = map.Change([b1], n => n with { Text = "Hlavní rozsáhlá větev s delším názvem" });
        for (int i = 0; i < 3; i++)
        {
            map = map.Add(b1, default, out var c);
            map = map.Add(c, default, out _).Add(c, default, out _);
        }
        map = map with
        {
            Graphics =
            [
                new GraphicObject(Guid.NewGuid(), GraphicKind.Boundary, [b1, b2]) { Text = "Ohraničení" },
                new GraphicObject(Guid.NewGuid(), GraphicKind.Summary, [b1, b2]) { Text = "Radiální souhrn" },
                new GraphicObject(Guid.NewGuid(), GraphicKind.Callout, [b3]) { Text = "Poznámka" }
            ]
        };
        var rad = Geometry.Switch(map, Structure.Radial);
        var scene = new Geometry(rad);
        var scene2 = new Geometry(rad);
        Check(scene.Boxes.Count == rad.Nodes.Length, "Not all nodes placed in Radial");
        Check(scene.Rings.Count >= 3, "Expected >= 3 concentric rings");
        AssertNoNodeOverlap(scene, "Radial asymmetric");

        // Determinism
        foreach (var kv in scene.Boxes)
            Check(scene2.Boxes[kv.Key].Bounds == kv.Value.Bounds, "Radial layout not deterministic");

        // Ring radii strictly increase
        for (int i = 1; i < scene.Rings.Count; i++)
            Check(scene.Rings[i].Radius > scene.Rings[i - 1].Radius, "Concentric ring radii must strictly increase");

        // Radial summary has radial arc
        var sumVis = scene.GraphicVisuals.Values.Single(v => v.Object.Kind == GraphicKind.Summary);
        Check(sumVis.Arc.HasValue && sumVis.Arc.Value.Radius > 0, "Radial summary must render radial arc");

        // Folding shrinks visible set & stays overlap-free
        var folded = rad.Change([b1], n => n with { Folded = true });
        var foldedScene = new Geometry(folded);
        Check(foldedScene.Boxes.Count < scene.Boxes.Count, "Radial fold did not hide descendants");
        AssertNoNodeOverlap(foldedScene, "Radial folded");

        // 200-node zero overlap check
        var big = Geometry.Switch(MastermindTests.Sample(200), Structure.Radial);
        var bigScene = new Geometry(big);
        AssertNoNodeOverlap(bigScene, "Radial 200");

        Console.WriteLine("PASS: MM-DS-04 Radial concentric rings, asymmetric sectors, summary arc, fold and 200-node overlap");
    }

    public static void RunMixedBranches()
    {
        // Full 3x3 matrix: sheet in {Mind, Tree, Organization} x branch in {Mind, Tree, Organization}
        foreach (var sheetLayout in StructureRules.BranchSupported)
        {
            foreach (var branchLayout in StructureRules.BranchSupported)
            {
                var map = Geometry.Switch(MastermindTests.Sample(32), sheetLayout);
                var kids = map.Nodes.Where(n => n.ParentId == map.RootId).OrderBy(n => n.Order).ToArray();
                var target = kids[0];
                var mixed = map.Change([target.Id], n => n with { BranchLayout = branchLayout });
                var scene = new Geometry(mixed);
                var scene2 = new Geometry(mixed);
                Check(scene.Boxes.Count == mixed.Nodes.Length, $"Mixed {sheetLayout}/{branchLayout}: missing nodes");
                Check(scene.EffectiveLayouts[target.Id] == branchLayout, $"Mixed {sheetLayout}/{branchLayout}: effective layout mismatch");
                AssertNoNodeOverlap(scene, $"Mixed {sheetLayout}/{branchLayout}");
                foreach (var kv in scene.Boxes)
                    Check(scene2.Boxes[kv.Key].Bounds == kv.Value.Bounds, $"Mixed {sheetLayout}/{branchLayout}: non-deterministic");
            }
        }

        // Multi-branch nested overrides (Mind sheet -> Org branch -> Tree sub-branch + Mind sub-branch)
        var baseMap = Geometry.Switch(MastermindTests.Sample(45), Structure.Mind);
        var rootKids = baseMap.Nodes.Where(n => n.ParentId == baseMap.RootId).OrderBy(n => n.Order).ToArray();
        var subKid = baseMap.Nodes.First(n => n.ParentId == rootKids[0].Id);
        var nested = baseMap
            .Change([rootKids[0].Id], n => n with { BranchLayout = Structure.Organization })
            .Change([rootKids[1].Id], n => n with { BranchLayout = Structure.Tree })
            .Change([subKid.Id], n => n with { BranchLayout = Structure.Tree });
        var nestedScene = new Geometry(nested);
        AssertNoNodeOverlap(nestedScene, "Nested mixed 45");

        // Switching to unsupported sheet (Timeline, Ishikawa, Radial, Free) preserves BranchLayout and Manual positions
        var history = new History(nested);
        history.Apply(Geometry.Switch(history.Current, Structure.Free));
        var freeSaved = history.Current.Move([rootKids[0].Id], 45, -30);
        history.Apply(freeSaved);
        var savedManual = freeSaved.Nodes.Single(n => n.Id == rootKids[0].Id).Manual!.Value;

        foreach (var unsupported in new[] { Structure.Timeline, Structure.Ishikawa, Structure.Radial, Structure.Free })
        {
            history.Apply(Geometry.Switch(history.Current, unsupported));
            Check(history.Current.Nodes.Single(n => n.Id == rootKids[0].Id).BranchLayout == Structure.Organization,
                $"BranchLayout lost when switching to {unsupported}");
            AssertNoNodeOverlap(new Geometry(history.Current), $"Roundtrip {unsupported}");
        }
        // Return to Free: exact Manual position preserved (not recomputed)
        Check(history.Current.Nodes.Single(n => n.Id == rootKids[0].Id).Manual == savedManual, "Free Manual position not preserved across switch");

        // Return to Mind: BranchLayout reactivates cleanly
        history.Apply(Geometry.Switch(history.Current, Structure.Mind));
        var backScene = new Geometry(history.Current);
        Check(backScene.EffectiveLayouts[rootKids[0].Id] == Structure.Organization, "BranchLayout did not reactivate on return to Mind");
        AssertNoNodeOverlap(backScene, "Returned to Mind");

        // Clipboard Copy/Paste/Duplicate preserves BranchLayout, and invalid BranchLayout falls back to inheritance
        var frag = ClipboardContent.Copy(nested, [rootKids[0].Id]);
        var pasted = ClipboardContent.Paste(nested, frag, rootKids[2].Id, out var inserted);
        Check(pasted.Nodes.Single(n => n.Id == inserted[0]).BranchLayout == Structure.Organization, "Paste lost BranchLayout");
        var dup = ClipboardContent.Duplicate(nested, [rootKids[0].Id], out var dupIds);
        Check(dup.Nodes.Single(n => n.Id == dupIds[0]).BranchLayout == Structure.Organization, "Duplicate lost BranchLayout");

        var invalidBranch = baseMap.Change([rootKids[0].Id], n => n with { BranchLayout = Structure.Free });
        invalidBranch.Validate();
        var invScene = new Geometry(invalidBranch);
        AssertNoNodeOverlap(invScene, "Invalid BranchLayout fallback");
        Check(invalidBranch.Nodes.Single(n => n.Id == rootKids[0].Id).BranchLayout == Structure.Free, "Stored invalid BranchLayout should remain preserved");

        // Undo/Redo of BranchLayout change is 1 step
        var h2 = new History(baseMap);
        h2.Apply(baseMap.Change([rootKids[0].Id], n => n with { BranchLayout = Structure.Organization }));
        Check(h2.Current.Nodes.Single(n => n.Id == rootKids[0].Id).BranchLayout == Structure.Organization);
        h2.Undo();
        Check(h2.Current.Nodes.Single(n => n.Id == rootKids[0].Id).BranchLayout == null);
        h2.Redo();
        Check(h2.Current.Nodes.Single(n => n.Id == rootKids[0].Id).BranchLayout == Structure.Organization);

        Console.WriteLine("PASS: MM-DS-03 3x3 matrix, nested overrides, Free/unsupported roundtrip, clipboard and undo/redo");
    }

    public static void RunReviewRegressions()
    {
        // DS-RV-01: Radial ring with > 24 nodes (32 nodes on ring 1) and drastically different sizes
        var radBig = Map.New();
        for (int i = 0; i < 32; i++)
        {
            radBig = radBig.Add(radBig.RootId, default, out var cid);
            bool huge = i % 10 == 0;
            radBig = radBig.Change([cid], n => huge
                ? n with
                {
                    Text = $"Velmi široký uzel č. {i}\nDruhý dlouhý řádek s textem\nTřetí řádek",
                    Style = n.Style with { Size = 26, Padding = 18 }
                }
                : n with { Text = $"{i}" });
        }
        radBig = Geometry.Switch(radBig, Structure.Radial);
        var radScene1 = new Geometry(radBig);
        var radScene2 = new Geometry(radBig);
        Check(radScene1.Boxes.Count == 33, "DS-RV-01: expected 33 boxes");
        AssertNoNodeOverlap(radScene1, "DS-RV-01 Radial 32-node single ring");
        foreach (var kv in radScene1.Boxes)
        {
            Check(radScene2.Boxes[kv.Key].Bounds == kv.Value.Bounds, "DS-RV-01: non-deterministic");
            Check(radScene1.Hit(new(kv.Value.Center.X, kv.Value.Center.Y)) == kv.Value, "DS-RV-01: hit-test failed");
        }

        // DS-RV-02: Mixed subtree Offset consistency (descendant manual Offset reserved by parent, user drag preserved)
        var mixedBase = Geometry.Switch(MastermindTests.Sample(28), Structure.Mind);
        var rk = mixedBase.Nodes.Where(n => n.ParentId == mixedBase.RootId).OrderBy(n => n.Order).ToArray();
        var b0Kids = mixedBase.Nodes.Where(n => n.ParentId == rk[0].Id).OrderBy(n => n.Order).ToArray();
        mixedBase = mixedBase
            .Change([rk[0].Id], n => n with { BranchLayout = Structure.Organization })
            .Change([rk[1].Id], n => n with { BranchLayout = Structure.Tree });
        var beforeOffset = new Geometry(mixedBase);
        var shifted = mixedBase.Change([b0Kids[0].Id], n => n with { Offset = new Position(140, 110) });
        var afterOffset = new Geometry(shifted);
        AssertNoNodeOverlap(afterOffset, "DS-RV-02 Mixed with descendant Offset(140,110)");
        // Verify manual Offset actually moved the node relative to its parent (not swallowed!)
        var relBefore = new SKPoint(
            beforeOffset.Boxes[b0Kids[0].Id].Center.X - beforeOffset.Boxes[rk[0].Id].Center.X,
            beforeOffset.Boxes[b0Kids[0].Id].Center.Y - beforeOffset.Boxes[rk[0].Id].Center.Y);
        var relAfter = new SKPoint(
            afterOffset.Boxes[b0Kids[0].Id].Center.X - afterOffset.Boxes[rk[0].Id].Center.X,
            afterOffset.Boxes[b0Kids[0].Id].Center.Y - afterOffset.Boxes[rk[0].Id].Center.Y);
        Check(MathF.Abs((relAfter.X - relBefore.X) - 140f) < 1f && MathF.Abs((relAfter.Y - relBefore.Y) - 110f) < 1f,
            "DS-RV-02: descendant manual Offset was not preserved");
        // Also verify switching to Free and back keeps exact Manual positions
        var asFree = Geometry.Switch(shifted, Structure.Free).Move([rk[1].Id], 35, -25);
        var savedManual = asFree.Nodes.Single(n => n.Id == rk[1].Id).Manual!.Value;
        var backToFree = Geometry.Switch(Geometry.Switch(asFree, Structure.Mind), Structure.Free);
        Check(backToFree.Nodes.Single(n => n.Id == rk[1].Id).Manual == savedManual, "DS-RV-02: Free Manual lost");

        // DS-RV-03: BranchLayout validation, serialization (v4) and lossless fallback
        string tmpDir = Path.Combine(Path.GetTempPath(), "RadimHub-dsrv03-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tmpDir);
        try
        {
            // 1. Defined non-subtree BranchLayout round-trips losslessly through v4 and falls back to inheritance
            var fallbackMap = mixedBase.Change([rk[0].Id], n => n with { BranchLayout = Structure.Timeline });
            string fbPath = Path.Combine(tmpDir, "fallback.mmind");
            MapFile.Write(fbPath, fallbackMap, null);
            var fbRead = MapFile.Read(fbPath, out _);
            Check(fbRead.Version == MapFile.CurrentVersion && fbRead.Map.Nodes.Single(n => n.Id == rk[0].Id).BranchLayout == Structure.Timeline,
                "DS-RV-03: non-subtree BranchLayout did not round-trip losslessly");
            var fbScene = new Geometry(fbRead.Map);
            AssertNoNodeOverlap(fbScene, "DS-RV-03 fallback scene");

            // 2. Undefined numeric branchLayout (99) is strictly rejected without modifying file
            string badEnumPath = Path.Combine(tmpDir, "bad-enum.mmind");
            RewriteMapJson(fbPath, badEnumPath, json => json.Replace("\"branchLayout\":4", "\"branchLayout\":99"));
            var badEnumHash = System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(badEnumPath));
            bool rejectedEnum = false;
            try { _ = MapFile.Read(badEnumPath, out _); }
            catch (InvalidDataException) { rejectedEnum = true; }
            Check(rejectedEnum, "DS-RV-03: undefined branchLayout=99 was accepted");
            Check(badEnumHash.SequenceEqual(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(badEnumPath))),
                "DS-RV-03: rejected bad-enum file was modified");

            // 3. Unknown JSON field is strictly rejected without modifying file
            string badPropPath = Path.Combine(tmpDir, "bad-prop.mmind");
            RewriteMapJson(fbPath, badPropPath, json => json.Replace($"\"version\":{MapFile.CurrentVersion}", $"\"version\":{MapFile.CurrentVersion},\"futureField\":true"));
            var badPropHash = System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(badPropPath));
            bool rejectedProp = false;
            try { _ = MapFile.Read(badPropPath, out _); }
            catch (System.Text.Json.JsonException) { rejectedProp = true; }
            Check(rejectedProp, "DS-RV-03: unknown JSON property was accepted");
            Check(badPropHash.SequenceEqual(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(badPropPath))),
                "DS-RV-03: rejected bad-prop file was modified");

            // 4. Valid BranchLayout on unsupported sheet round-trips through v4 and reactivates on Mind
            var onTimeline = Geometry.Switch(mixedBase, Structure.Timeline);
            string tlPath = Path.Combine(tmpDir, "on-timeline.mmind");
            MapFile.Write(tlPath, onTimeline, null);
            var tlRead = MapFile.Read(tlPath, out _).Map;
            Check(tlRead.Nodes.Single(n => n.Id == rk[0].Id).BranchLayout == Structure.Organization,
                "DS-RV-03: BranchLayout lost on Timeline save/load");
            var reactivated = new Geometry(Geometry.Switch(tlRead, Structure.Mind));
            Check(reactivated.EffectiveLayouts[rk[0].Id] == Structure.Organization,
                "DS-RV-03: BranchLayout did not reactivate after v4 reload");
        }
        finally
        {
            if (Directory.Exists(tmpDir)) Directory.Delete(tmpDir, true);
        }

        // DS-RV-04 (safe DataObject round-trip without overwriting user's Windows clipboard):
        // preserves BranchLayout + Boundary + Summary + Callout + Relation
        var clipSrc = mixedBase with
        {
            Graphics =
            [
                new GraphicObject(Guid.NewGuid(), GraphicKind.Boundary, [rk[0].Id, b0Kids[0].Id]) { Text = "Hranice" },
                new GraphicObject(Guid.NewGuid(), GraphicKind.Summary, b0Kids.Take(2).Select(n => n.Id).ToArray()) { Text = "Souhrn" },
                new GraphicObject(Guid.NewGuid(), GraphicKind.Callout, [rk[0].Id]) { Text = "Komentář" }
            ]
        };
        clipSrc = clipSrc.ToggleRelation(rk[0].Id, b0Kids[0].Id);
        var fragBytes = MapFile.ClipboardBytes(ClipboardContent.Copy(clipSrc, [rk[0].Id]));
        var dataObj = new DataObject();
        dataObj.SetData(ClipboardContent.Format, false, fragBytes);
        Check(dataObj.TryGetData<byte[]>(ClipboardContent.Format, out var payload) && payload != null, "DS-RV-04: DataObject TryGetData failed");
        Check(payload!.AsSpan().SequenceEqual(fragBytes), "DS-RV-04: DataObject round-trip mismatch");
        using var ms = new MemoryStream(payload!, false);
        var decodedFrag = MapFile.Read(ms).Map;
        var targetMap = Map.New();
        var pastedReal = ClipboardContent.Paste(targetMap, decodedFrag, targetMap.RootId, out var pastedTops);
        Check(pastedTops.Length == 1
            && pastedReal.Nodes.Single(n => n.Id == pastedTops[0]).BranchLayout == Structure.Organization
            && pastedReal.Graphics.Length == 3
            && pastedReal.Relations.Length == 1,
            "DS-RV-04: DataObject paste did not preserve BranchLayout and all 3 graphic objects");

        Console.WriteLine("PASS: MM-DS-REVIEW DS-RV-01 (32-node ring), DS-RV-02 (Offset), DS-RV-03 (v4 validation/fallback), DS-RV-04 (DataObject)");
    }

    private static void RewriteMapJson(string sourceZip, string destZip, Func<string, string> transform)
    {
        using var inputZip = System.IO.Compression.ZipFile.OpenRead(sourceZip);
        using var outputZip = System.IO.Compression.ZipFile.Open(destZip, System.IO.Compression.ZipArchiveMode.Create);
        foreach (var entry in inputZip.Entries)
        {
            using var input = entry.Open();
            using var output = outputZip.CreateEntry(entry.FullName).Open();
            if (entry.FullName == "map.json")
            {
                using var reader = new StreamReader(input);
                using var writer = new StreamWriter(output);
                writer.Write(transform(reader.ReadToEnd()));
            }
            else input.CopyTo(output);
        }
    }
}
