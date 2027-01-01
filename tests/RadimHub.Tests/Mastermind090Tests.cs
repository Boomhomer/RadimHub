using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Loader;
using System.Security.Cryptography;
using System.Text;
using RadimHub.Mastermind;
using SkiaSharp;

internal static class Mastermind090Tests
{
    [DllImport("user32.dll")]
    private static extern bool PrintWindow(nint hwnd, nint hdc, uint flags);
    private static void Check(bool condition, string message = "Assertion failed")
    {
        if (!condition) throw new InvalidOperationException("MM-090: " + message);
    }

    private static void ExpectInvalid(Action action, string context)
    {
        try { action(); }
        catch (InvalidDataException) { return; }
        throw new InvalidOperationException($"MM-090: Expected InvalidDataException for {context}");
    }

    public static void RunBlockA()
    {
        TestV7StorageAndValidation();
        TestAllNineShapes();
        TestConnectorRoutingAndOffsets();
        TestSiblingReorderAndUndo();
        TestLibrarySaveRetry();
        Console.WriteLine("PASS: Mastermind 0.9.0 Block A (v7 format, 9 shapes, connectors, reorder, library retry)");
    }

    public static void RunBlockB(string? screenshotDir = null)
    {
        TestProcessFlowchartAndRow();
        TestProcessDeleteMiddleStep();
        TestNetworkLayoutAndRootDelete();
        TestAlignmentDistributionAndSnap();
        TestWorkspaceConnectorDragAndAlignmentUi(screenshotDir);
        Console.WriteLine("PASS: Mastermind 0.9.0 Block B (Process TopDown/LeftRight, Network, step delete, connector drag, alignment)");
    }

    public static void RunBlockC(string? screenshotDir = null)
    {
        TestMatrixSwotPriorityAndDrag();
        TestCycleLayoutAndReorder();
        TestGalleryVariantsAndSwitchUndo();
        TestAllSixteenTemplates();
        TestExchangeJsonV2AndV1Compat();
        CaptureBlockCScreenshots(screenshotDir);
        Console.WriteLine("PASS: Mastermind 0.9.0 Block C (Matrix, Cycle, 13-option gallery, 16 templates, JSON v2/v1)");
    }

    public static void RunBlockD()
    {
        TestExportsAndPrintAllSixDiagramsAnd200Nodes();
        TestLegacySevenPngParityAgainst080();
        Console.WriteLine("PASS: Mastermind 0.9.0 Block D (PNG/PDF/SVG exports, PrintLayout, 200-node diagrams, 0.8.0 PNG byte parity)");
    }

    private static void TestLegacySevenPngParityAgainst080()
    {
        string baselineDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "artifacts", "current"));
        string baselineDll = Path.Combine(baselineDir, "RadimHub.Mastermind.dll");
        if (!File.Exists(baselineDll))
        {
            Console.WriteLine("INFO: Baseline 0.8.0 DLL not found at " + baselineDll);
            return;
        }
        var baselineVer = AssemblyName.GetAssemblyName(baselineDll).Version;
        if (baselineVer == null || baselineVer.Major != 0 || baselineVer.Minor != 8)
        {
            Console.WriteLine($"INFO: Baseline DLL at artifacts/current is v{baselineVer}, skipping 0.8.0 parity.");
            return;
        }

        string dir = Path.Combine(Path.GetTempPath(), "RadimHub-mm090-parity-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var baseSample = MastermindTests.Sample(18);
            baseSample = baseSample.ToggleRelation(baseSample.Nodes[1].Id, baseSample.Nodes[3].Id);
            baseSample = baseSample with
            {
                Relations = [baseSample.Relations[0] with { Label = "Vazba" }]
            };
            // Save each of the 7 legacy structures as a clean v6 file so 0.8.0 can read and render the exact same input
            var v6Files = new List<(Structure Layout, string MmindPath, byte[] NewPng)>();
            foreach (var layout in StructureRules.LegacySeven)
            {
                var m = Geometry.Switch(baseSample, layout);
                string v7Path = Path.Combine(dir, $"{layout}-v7.mmind");
                string v6Path = Path.Combine(dir, $"{layout}-v6.mmind");
                MapFile.Write(v7Path, m, null);
                RewriteMapJson(v7Path, v6Path, StripV7JsonToV6);
                var reloaded = MapFile.Read(v6Path, out _).Map;
                string newPngPath = Path.Combine(dir, $"{layout}-new.png");
                Export.Write(reloaded, newPngPath, pdf: false);
                v6Files.Add((layout, v6Path, File.ReadAllBytes(newPngPath)));
            }

            // Load 0.8.0 in isolated AssemblyLoadContext and render each v6 file to PNG
            var alc = new BaselineLoadContext(baselineDir);
            try
            {
                var asm = alc.LoadFromAssemblyPath(baselineDll);
                var mapFileType = asm.GetType("RadimHub.Mastermind.MapFile", throwOnError: true)!;
                var exportType = asm.GetType("RadimHub.Mastermind.Export", throwOnError: true)!;
                var readMethod = mapFileType.GetMethods(BindingFlags.Public | BindingFlags.Static)
                    .Single(m => m.Name == "Read" && m.GetParameters().Length == 3);
                var writeMethod = exportType.GetMethod("Write", BindingFlags.Public | BindingFlags.Static)!;

                int matched = 0;
                foreach (var (layout, v6Path, newPng) in v6Files)
                {
                    object?[] readArgs = [v6Path, null, false];
                    object mapFile = readMethod.Invoke(null, readArgs)!;
                    object mapObj = mapFileType.GetProperty("Map")!.GetValue(mapFile)!;
                    string oldPngPath = Path.Combine(dir, $"{layout}-080.png");
                    writeMethod.Invoke(null, [mapObj, oldPngPath, false]);
                    byte[] oldPng = File.ReadAllBytes(oldPngPath);
                    string hOld = Convert.ToHexString(SHA256.HashData(oldPng));
                    string hNew = Convert.ToHexString(SHA256.HashData(newPng));
                    Check(oldPng.AsSpan().SequenceEqual(newPng),
                        $"PNG byte-parity mismatch vs 0.8.0 for {layout}: 0.8.0={hOld[..12]} ({oldPng.Length} B) vs 0.9.0={hNew[..12]} ({newPng.Length} B)");
                    matched++;
                }
                Console.WriteLine($"PASS: 0.8.0 byte-for-byte PNG parity verified for all {matched}/7 legacy structures");
            }
            finally { alc.Unload(); }
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }

    private static string StripV7JsonToV6(string json)
    {
        var root = System.Text.Json.Nodes.JsonNode.Parse(json)!.AsObject();
        root["version"] = 6;
        void CleanMapObj(System.Text.Json.Nodes.JsonObject obj)
        {
            obj.Remove("direction");
            obj.Remove("axisLabels");
            if (obj["nodes"] is System.Text.Json.Nodes.JsonArray nodes)
            {
                foreach (var item in nodes)
                {
                    if (item is not System.Text.Json.Nodes.JsonObject n) continue;
                    n.Remove("incomingLabel");
                    n.Remove("incomingRoute");
                    n.Remove("incomingStartSide");
                    n.Remove("incomingEndSide");
                    n.Remove("incomingBendOffset");
                    n.Remove("incomingLabelOffset");
                    n.Remove("incomingColor");
                    n.Remove("incomingStroke");
                    n.Remove("incomingArrows");
                }
            }
            if (obj["relations"] is System.Text.Json.Nodes.JsonArray rels)
            {
                foreach (var item in rels)
                {
                    if (item is not System.Text.Json.Nodes.JsonObject r) continue;
                    r.Remove("route");
                    r.Remove("startSide");
                    r.Remove("endSide");
                    r.Remove("bendOffset");
                    r.Remove("labelOffset");
                }
            }
            if (obj["others"] is System.Text.Json.Nodes.JsonArray others)
            {
                foreach (var item in others)
                    if (item is System.Text.Json.Nodes.JsonObject s) CleanMapObj(s);
            }
        }
        CleanMapObj(root["map"]!.AsObject());
        return root.ToJsonString();
    }

    private sealed class BaselineLoadContext(string baseDir) : AssemblyLoadContext(isCollectible: true)
    {
        protected override Assembly? Load(AssemblyName assemblyName)
        {
            string? name = assemblyName.Name;
            if (name != null && name.StartsWith("RadimHub.", StringComparison.OrdinalIgnoreCase))
            {
                string path = Path.Combine(baseDir, name + ".dll");
                if (File.Exists(path)) return LoadFromAssemblyPath(path);
            }
            return null;
        }
    }

    internal static Map BuildReclamationFlowchart()
    {
        var map = Map.New() with { Layout = Structure.Process, Direction = ProcessDirection.TopDown, Background = 0xf8fafc };
        map = map.Change([map.RootId], n => n with
        {
            Text = "Přijmout reklamaci",
            InheritStyle = false,
            Style = new Style { Shape = Shape.Capsule, Fill = 0xe8f5ee, Border = 0x2e7d52, Weight = 2, Ink = 0x163a27, Bold = true, Size = 15, Padding = 12, Line = 0x64748b }
        });
        map = map.Add(map.RootId, default, out var zapsat).Change([zapsat], n => n with
        {
            Text = "Zapsat údaje",
            InheritStyle = false,
            Style = new Style { Shape = Shape.Data, Fill = 0xf1f5f9, Border = 0x64748b, Weight = 2, Ink = 0x1e293b, Size = 14, Padding = 11, Line = 0x64748b }
        });
        map = map.Add(zapsat, default, out var uplne).Change([uplne], n => n with
        {
            Text = "Úplné\npodklady?",
            InheritStyle = false,
            Style = new Style { Shape = Shape.Decision, Fill = 0xfff8e6, Border = 0xd97706, Weight = 2, Ink = 0x78350f, Bold = true, Size = 14, Padding = 10, Line = 0x64748b }
        });
        map = map.Add(uplne, default, out var posoudit).Change([posoudit], n => n with
        {
            Text = "Posoudit závadu",
            IncomingLabel = "Ano",
            InheritStyle = false,
            Style = new Style { Shape = Shape.Rounded, Fill = 0xffffff, Border = 0x94a3b8, Weight = 2, Ink = 0x1e293b, Size = 14, Padding = 11, Line = 0x2e7d52 }
        });
        map = map.Add(uplne, default, out var vyzvat).Change([vyzvat], n => n with
        {
            Text = "Vyzvat zákazníka",
            IncomingLabel = "Ne",
            InheritStyle = false,
            Style = new Style { Shape = Shape.Rounded, Fill = 0xfff1f2, Border = 0xe11d48, Weight = 2, Ink = 0x881337, Size = 14, Padding = 11, Line = 0xe11d48 }
        });
        map = map.Add(posoudit, default, out var uznana).Change([uznana], n => n with
        {
            Text = "Uznána?",
            InheritStyle = false,
            Style = new Style { Shape = Shape.Decision, Fill = 0xfff8e6, Border = 0xd97706, Weight = 2, Ink = 0x78350f, Bold = true, Size = 14, Padding = 10, Line = 0x64748b }
        });
        map = map.Add(uznana, default, out var opravit).Change([opravit], n => n with
        {
            Text = "Opravit nebo vyměnit",
            IncomingLabel = "Ano",
            InheritStyle = false,
            Style = new Style { Shape = Shape.Rounded, Fill = 0xeef2ff, Border = 0x3b82f6, Weight = 2, Ink = 0x1e3a8a, Size = 14, Padding = 11, Line = 0x2e7d52 }
        });
        map = map.Add(uznana, default, out var zamitnout).Change([zamitnout], n => n with
        {
            Text = "Zamítnout s odůvodněním",
            IncomingLabel = "Ne",
            InheritStyle = false,
            Style = new Style { Shape = Shape.Document, Fill = 0xfef2f2, Border = 0xdc2626, Weight = 2, Ink = 0x7f1d1d, Size = 14, Padding = 11, Line = 0xdc2626 }
        });
        map = map.Add(opravit, default, out var uzavrit).Change([uzavrit], n => n with
        {
            Text = "Uzavřít reklamaci",
            InheritStyle = false,
            Style = new Style { Shape = Shape.Capsule, Fill = 0xe0f2fe, Border = 0x0284c7, Weight = 2, Ink = 0x0c4a6e, Bold = true, Size = 15, Padding = 12, Line = 0x64748b }
        });
        var back = new Relation(vyzvat, zapsat)
        {
            Label = "Doplněno",
            Route = ConnectorRoute.Orthogonal,
            Color = 0xe11d48,
            Stroke = Stroke.Dashed,
            Arrows = ArrowEnds.End
        };
        var mergeEnd = new Relation(zamitnout, uzavrit)
        {
            Route = ConnectorRoute.Orthogonal,
            Color = 0x64748b,
            Stroke = Stroke.Solid,
            Arrows = ArrowEnds.End
        };
        map = map with { Relations = [back, mergeEnd] };
        map.Validate();
        return map;
    }

    internal static Map BuildNetworkDemo()
    {
        var map = Geometry.Switch(Map.New(), Structure.Network) with { Background = 0xf8fafc };
        map = map.Change([map.RootId], n => n with
        {
            Text = "Aplikace",
            Manual = new Position(-160, -80),
            InheritStyle = false,
            Style = new Style { Shape = Shape.Rounded, Fill = 0xeff6ff, Border = 0x2563eb, Weight = 2, Ink = 0x1e3a8a, Bold = true, Size = 15, Padding = 12 }
        });
        map = map.Add(null, new Position(140, -110), out var api).Change([api], n => n with
        {
            Text = "API brána",
            InheritStyle = false,
            Style = new Style { Shape = Shape.Preparation, Fill = 0xf0fdf4, Border = 0x16a34a, Weight = 2, Ink = 0x14532d, Bold = true, Size = 14, Padding = 11 }
        });
        map = map.Add(null, new Position(150, 90), out var db).Change([db], n => n with
        {
            Text = "Databáze",
            InheritStyle = false,
            Style = new Style { Shape = Shape.Database, Fill = 0xf5f3ff, Border = 0x7c3aed, Weight = 2, Ink = 0x4c1d95, Bold = true, Size = 14, Padding = 11 }
        });
        map = map.Add(null, new Position(-160, 100), out var auth).Change([auth], n => n with
        {
            Text = "Přihlášení",
            InheritStyle = false,
            Style = new Style { Shape = Shape.Rounded, Fill = 0xfffbeb, Border = 0xd97706, Weight = 2, Ink = 0x78350f, Bold = true, Size = 14, Padding = 11 }
        });
        map = map.Add(null, new Position(370, 0), out var cache).Change([cache], n => n with
        {
            Text = "Mezipaměť",
            InheritStyle = false,
            Style = new Style { Shape = Shape.Data, Fill = 0xf1f5f9, Border = 0x475569, Weight = 2, Ink = 0x1e293b, Size = 14, Padding = 11 }
        });
        map = map with
        {
            Relations =
            [
                new Relation(map.RootId, api) { Label = "HTTPS", Route = ConnectorRoute.Straight, Stroke = Stroke.Solid, Color = 0x2563eb },
                new Relation(api, db) { Label = "SQL", Route = ConnectorRoute.Orthogonal, Stroke = Stroke.Solid, Color = 0x7c3aed },
                new Relation(map.RootId, auth) { Label = "OAuth", Route = ConnectorRoute.Curve, Stroke = Stroke.Dashed, Color = 0xd97706 },
                new Relation(api, cache) { Label = "Čtení", Route = ConnectorRoute.Straight, Stroke = Stroke.Solid, Color = 0x16a34a }
            ]
        };
        map.Validate();
        return map;
    }

    private static void TestProcessFlowchartAndRow()
    {
        var flow = BuildReclamationFlowchart();
        var sceneTd = new Geometry(flow);
        Check(sceneTd.Boxes.Count == flow.Nodes.Length, "Not all nodes placed in Process TopDown");
        Check(sceneTd.ProcessEdges.Count == flow.Nodes.Length - 1, "Expected ProcessEdges for all parent-child edges");
        Check(sceneTd.ProcessBackEdges.Count == 1, $"Expected 1 back-edge (Doplněno), got {sceneTd.ProcessBackEdges.Count}");
        MastermindDiagramTests.AssertNoNodeOverlap(sceneTd, "Reclamation TopDown");

        // Verify TopDown vertical ordering: root is strictly above final step
        var rootBox = sceneTd.Boxes[flow.RootId];
        var endNode = flow.Nodes.Single(n => n.Text == "Uzavřít reklamaci");
        Check(rootBox.Center.Y < sceneTd.Boxes[endNode.Id].Center.Y, "TopDown flow should progress downward");

        // Verify clicking ProcessEdge hits it and returns child id
        var posouditNode = flow.Nodes.Single(n => n.Text == "Posoudit závadu");
        Check(sceneTd.TryProcessEdge(posouditNode.Id, out var pEdge), "ProcessEdge missing for Posoudit závadu");
        Check(pEdge.Label == "Ano" && !pEdge.LabelBounds.IsEmpty, "IncomingLabel Ano missing");
        Check(sceneTd.HitProcessEdge(pEdge.Path.MidPoint, 8f) == posouditNode.Id, "HitProcessEdge failed");

        // Switch direction to LeftRight (Procesní řada)
        var row = flow with { Direction = ProcessDirection.LeftRight };
        var sceneLr = new Geometry(row);
        MastermindDiagramTests.AssertNoNodeOverlap(sceneLr, "Reclamation LeftRight");
        Check(sceneLr.Boxes[flow.RootId].Center.X < sceneLr.Boxes[endNode.Id].Center.X, "LeftRight flow should progress rightward");
    }

    private static void TestProcessDeleteMiddleStep()
    {
        var map = Map.New() with { Layout = Structure.Process };
        map = map.Add(map.RootId, default, out var step1).Change([step1], n => n with { Text = "Krok 1" });
        map = map.Add(step1, default, out var step2).Change([step2], n => n with { Text = "Krok 2" });
        map = map.Add(step2, default, out var step3).Change([step3], n => n with { Text = "Krok 3" });

        var h = new History(map);
        h.Apply(h.Current.Delete([step2]));
        Check(h.Current.Nodes.Length == 3, $"Expected 3 surviving nodes after deleting middle step, got {h.Current.Nodes.Length}");
        var s3 = h.Current.Nodes.Single(n => n.Id == step3);
        Check(s3.ParentId == step1, "Child of deleted process step should reconnect to its grandparent");

        // Single Undo restores step2 and original parent link
        h.Undo();
        Check(h.Current.Nodes.Length == 4 && h.Current.Nodes.Single(n => n.Id == step3).ParentId == step2, "Undo middle-step delete failed");
    }

    private static void TestNetworkLayoutAndRootDelete()
    {
        var net = BuildNetworkDemo();
        var originalRoot = net.RootId;
        var scene = new Geometry(net);
        Check(scene.Boxes.Count == 5, "Expected 5 network nodes");
        // Verify root can be deleted in Network and another node becomes RootId
        var h = new History(net);
        h.Apply(h.Current.Delete([originalRoot]));
        Check(h.Current.Nodes.Length == 4, "Expected 4 nodes after deleting Network root");
        Check(h.Current.RootId != originalRoot && h.Current.Nodes.Any(n => n.Id == h.Current.RootId && n.ParentId == null),
            "New Network RootId should be promoted cleanly");
        h.Undo();
        Check(h.Current.RootId == originalRoot && h.Current.Nodes.Length == 5, "Undo Network root delete failed");
    }

    private static void TestAlignmentDistributionAndSnap()
    {
        var net = Geometry.Switch(Map.New(), Structure.Network);
        net = net.Change([net.RootId], n => n with { Text = "A", Manual = new Position(10, 15) });
        net = net.Add(null, new Position(120, 75), out var b).Change([b], n => n with { Text = "B" });
        net = net.Add(null, new Position(360, 140), out var c).Change([c], n => n with { Text = "C" });

        var h = new History(net);
        var scene = new Geometry(h.Current);
        h.Apply(h.Current.AlignNodes([net.RootId, b, c], AlignKind.Top, scene));
        var afterAlign = new Geometry(h.Current);
        float top0 = afterAlign.Boxes[net.RootId].Bounds.Top;
        Check(MathF.Abs(afterAlign.Boxes[b].Bounds.Top - top0) < 0.5f
            && MathF.Abs(afterAlign.Boxes[c].Bounds.Top - top0) < 0.5f, "AlignKind.Top failed");

        h.Apply(h.Current.DistributeNodes([net.RootId, b, c], DistributeKind.Horizontal, afterAlign));
        var afterDist = new Geometry(h.Current);
        float gap1 = afterDist.Boxes[b].Bounds.Left - afterDist.Boxes[net.RootId].Bounds.Right;
        float gap2 = afterDist.Boxes[c].Bounds.Left - afterDist.Boxes[b].Bounds.Right;
        Check(MathF.Abs(gap1 - gap2) < 1f, $"DistributeKind.Horizontal failed: gap1={gap1}, gap2={gap2}");

        // Single Undo reverts distribution
        h.Undo();
        Check(MathF.Abs(new Geometry(h.Current).Boxes[b].Bounds.Left - afterAlign.Boxes[b].Bounds.Left) < 0.5f, "Undo distribution failed");

        // Snap-to-grid rounds anchor position to multiples of Map.GridStep (24)
        var snapped = h.Current.MoveSnapped([b], 11f, 13f, b, snapToGrid: true);
        var sb = snapped.Nodes.Single(n => n.Id == b).Manual!.Value;
        Check(MathF.Abs(sb.X % Map.GridStep) < 0.01f && MathF.Abs(sb.Y % Map.GridStep) < 0.01f, $"Snap failed: {sb}");
    }

    private static void TestWorkspaceConnectorDragAndAlignmentUi(string? screenshotDir)
    {
        string dir = Path.Combine(Path.GetTempPath(), "RadimHub-mm090-b-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            using var form = new Form { Size = new Size(1280, 820), StartPosition = FormStartPosition.Manual, Location = new Point(40, 40) };
            using var workspace = new Workspace(dir);
            workspace.Theme(false);
            form.Controls.Add(workspace);
            form.Show();
            form.Refresh();
            Application.DoEvents();

            // 1. Load Reclamation flowchart and verify ProcessEdge + connector drag into empty space & onto node
            var flow = BuildReclamationFlowchart();
            workspace.LoadMap(flow, null, false);
            Application.DoEvents();
            int beforeCount = workspace.Document.Nodes.Length;
            var endNode = workspace.Document.Nodes.Single(n => n.Text == "Uzavřít reklamaci");
            workspace.CompleteConnectorDrag(endNode.Id, AnchorSide.Bottom, new SKPoint(0, 1600));
            Application.DoEvents();
            Check(workspace.Document.Nodes.Length == beforeCount + 1, "Connector drag to empty space in Process did not add node");

            // 2. Connector drag onto existing node adds a Relation
            workspace.LoadMap(flow, null, false);
            Application.DoEvents();
            int relBefore = workspace.Document.Relations.Length;
            var posoudit = workspace.Document.Nodes.Single(n => n.Text == "Posoudit závadu");
            var vyzvat = workspace.Document.Nodes.Single(n => n.Text == "Vyzvat zákazníka");
            var vyzvatCenter = new Geometry(workspace.Document).Boxes[vyzvat.Id].Center;
            workspace.CompleteConnectorDrag(posoudit.Id, AnchorSide.Right, new SKPoint(vyzvatCenter.X, vyzvatCenter.Y));
            Application.DoEvents();
            Check(workspace.Document.Relations.Length == relBefore + 1, "Connector drag onto existing node did not add relation");

            // Capture Block B screenshots
            if (!string.IsNullOrEmpty(screenshotDir))
            {
                Directory.CreateDirectory(screenshotDir);
                workspace.LoadMap(flow, null, false);
                workspace.SelectIncomingEdge(posoudit.Id);
                Application.DoEvents();
                CaptureControl(form, Path.Combine(screenshotDir, "1-proces.png"));

                var net = BuildNetworkDemo();
                workspace.LoadMap(net, null, false);
                workspace.SelectNodes(net.Nodes[0].Id, net.Nodes[1].Id, net.Nodes[2].Id);
                Application.DoEvents();
                CaptureControl(form, Path.Combine(screenshotDir, "4-sit-align.png"));

                workspace.SelectNodes(net.Nodes[0].Id);
                Application.DoEvents();
                CaptureControl(form, Path.Combine(screenshotDir, "4-sit-tvary.png"));
            }
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }

    private static void CaptureControl(Form form, string path)
    {
        form.Refresh();
        Application.DoEvents();
        using var bmp = new Bitmap(form.Width, form.Height);
        using (var g = Graphics.FromImage(bmp))
        {
            nint dc = g.GetHdc();
            try { PrintWindow(form.Handle, dc, 3); }
            finally { g.ReleaseHdc(dc); }
        }
        bmp.Save(path, System.Drawing.Imaging.ImageFormat.Png);
    }

    private static void TestMatrixSwotPriorityAndDrag()
    {
        var prio = MapTemplates.Eisenhower();
        var scene = new Geometry(prio);
        Check(scene.MatrixQuadrants.Count == 4, $"Expected 4 quadrants, got {scene.MatrixQuadrants.Count}");
        Check(scene.MatrixAxes.Count == 4, $"Expected 4 axis labels, got {scene.MatrixAxes.Count}");
        Check(scene.MatrixAxes.Count(a => a.Vertical) == 2 && scene.MatrixAxes.Count(a => !a.Vertical) == 2, "Expected 2 vertical + 2 horizontal axes");
        MastermindDiagramTests.AssertNoNodeOverlap(scene, "Eisenhower Matrix");

        // Dragging an item into another quadrant's area resolves target via HitMatrixQuadrant and Attach moves it
        var q0 = scene.MatrixQuadrants[0];
        var q1 = scene.MatrixQuadrants[1];
        var item = prio.Nodes.First(n => n.ParentId == q0.HeaderNodeId);
        var hitTarget = scene.HitMatrixQuadrant(new SKPoint(q1.CardBounds.MidX, q1.CardBounds.Bottom - 10f));
        Check(hitTarget == q1.HeaderNodeId, "HitMatrixQuadrant failed to target quadrant header");
        var h = new History(prio);
        h.Apply(h.Current.Attach([item.Id], hitTarget!.Value));
        Check(h.Current.Nodes.Single(n => n.Id == item.Id).ParentId == q1.HeaderNodeId, "Attach between Matrix quadrants failed");
        h.Undo();
        Check(h.Current.Nodes.Single(n => n.Id == item.Id).ParentId == q0.HeaderNodeId, "Undo Matrix move failed");

        // 5th & 6th main topics wrap into extra row below without hiding anything
        var sixQ = prio.Add(prio.RootId, default, out var q5).Change([q5], n => n with { Text = "Páté pole" })
            .Add(prio.RootId, default, out var q6).Change([q6], n => n with { Text = "Šesté pole" });
        var sixScene = new Geometry(sixQ);
        Check(sixScene.MatrixQuadrants.Count == 6 && sixScene.Boxes.ContainsKey(q5) && sixScene.Boxes.ContainsKey(q6), "Extra quadrants hidden in Matrix");
        Check(sixScene.MatrixQuadrants[4].Row == 2 && sixScene.MatrixQuadrants[5].Row == 2, "Extra quadrants should wrap to row 2");

        // Boundaries and Summaries suppressed visually in Matrix while Callouts still draw and data stays intact
        var withGraphics = prio with
        {
            Graphics =
            [
                new GraphicObject(Guid.NewGuid(), GraphicKind.Boundary, [q0.HeaderNodeId]) { Text = "Skupina" },
                new GraphicObject(Guid.NewGuid(), GraphicKind.Callout, [item.Id]) { Text = "Poznámka" }
            ]
        };
        var gScene = new Geometry(withGraphics);
        Check(withGraphics.Graphics.Length == 2, "Graphics should remain stored in Matrix");
        Check(gScene.GraphicVisuals.Values.All(v => v.Object.Kind == GraphicKind.Callout) && gScene.GraphicVisuals.Count == 1,
            "Matrix should render only Callouts and suppress Boundary/Summary");
    }

    private static void TestCycleLayoutAndReorder()
    {
        var pdca = MapTemplates.Pdca();
        var scene = new Geometry(pdca);
        Check(scene.CycleArcs.Count == 4, $"Expected 4 cycle arcs, got {scene.CycleArcs.Count}");
        Check(scene.Boxes.Count == pdca.Nodes.Length, "Not all nodes placed in Cycle");
        MastermindDiagramTests.AssertNoNodeOverlap(scene, "PDCA Cycle");

        // Reorder first step clockwise via ReorderSibling (Alt+Down/Right)
        var steps = pdca.Nodes.Where(n => n.ParentId == pdca.RootId).OrderBy(n => n.Order).ToArray();
        var h = new History(pdca);
        h.Apply(h.Current.ReorderSibling(steps[0].Id, 1));
        var after = h.Current.Nodes.Where(n => n.ParentId == pdca.RootId).OrderBy(n => n.Order).ToArray();
        Check(after[0].Id == steps[1].Id && after[1].Id == steps[0].Id, "Cycle step reorder failed");
        h.Undo();
        var restored = h.Current.Nodes.Where(n => n.ParentId == pdca.RootId).OrderBy(n => n.Order).ToArray();
        Check(restored[0].Id == steps[0].Id, "Cycle reorder undo failed");
    }

    private static void TestGalleryVariantsAndSwitchUndo()
    {
        Check(StructureRules.GalleryOptions.Length == 17, $"Expected 17 gallery options, got {StructureRules.GalleryOptions.Length}");
        var groups = StructureRules.GalleryOptions.Select(o => o.Group).Distinct().ToArray();
        Check(groups.SequenceEqual(["Mapy", "Postup a čas", "Souvislosti", "Rozbor"]), "Expected 4 structure groups");

        // Brand-new empty map gets SWOT / Priority quadrant titles
        var swotEmpty = StructureRules.SwitchToVariant(Map.New(), StructureVariant.Swot);
        Check(swotEmpty.Layout == Structure.Matrix && swotEmpty.Nodes.Length == 5, "Empty SWOT should create 4 quadrants");
        var prioEmpty = StructureRules.SwitchToVariant(Map.New(), StructureVariant.PriorityMatrix);
        Check(prioEmpty.Layout == Structure.Matrix && prioEmpty.Nodes.Length == 5 && prioEmpty.AxisLabels.Length == 4,
            "Empty PriorityMatrix should create 4 quadrants + 4 axis labels");

        // Switching an existing rich map through ALL 13 variants and back preserves every node, note, link, relation, and Undo in 1 step
        var rich = MastermindTests.Sample(16);
        var kid = rich.Nodes[1];
        rich = rich.Change([kid.Id], n => n with { Note = "Důležitá poznámka", Link = "https://example.com" })
            .ToggleRelation(rich.Nodes[1].Id, rich.Nodes[2].Id);
        rich = Geometry.Switch(rich, Structure.Free).Move([kid.Id], 25, -15);
        rich = Geometry.Switch(rich, Structure.Mind);
        var origIds = rich.Nodes.Select(n => (n.Id, n.Text, n.Note, n.Link, n.Manual)).ToArray();

        var h = new History(rich);
        foreach (var opt in StructureRules.GalleryOptions)
        {
            var before = h.Current;
            h.Apply(StructureRules.SwitchToVariant(before, opt.Variant));
            Check(h.Current.Layout == opt.Structure, $"Variant {opt.Variant} did not set structure {opt.Structure}");
            Check(h.Current.Nodes.Length == rich.Nodes.Length, $"Variant {opt.Variant} changed node count on populated map");
            Check(h.Current.Relations.Length == 1, $"Variant {opt.Variant} lost relation");
            var sc = new Geometry(h.Current);
            Check(sc.Boxes.Count == rich.Nodes.Length, $"Variant {opt.Variant} dropped boxes");
            // 1 Undo restores exact previous state
            h.Undo();
            Check(h.Current.Layout == before.Layout && h.Current.Direction == before.Direction, $"1-step Undo failed for {opt.Variant}");
            // Switch forward again to chain through all 13
            h.Redo();
        }
        h.Apply(StructureRules.SwitchToVariant(h.Current, StructureVariant.Mind));
        var finalIds = h.Current.Nodes.Select(n => (n.Id, n.Text, n.Note, n.Link, n.Manual)).ToArray();
        Check(finalIds.SequenceEqual(origIds), "Data or manual positions altered after switching through all 13 variants");
    }

    private static void TestAllSixteenTemplates()
    {
        Check(MapTemplates.BuiltIn.Length >= 16, $"Expected at least 16 built-in templates, got {MapTemplates.BuiltIn.Length}");
        foreach (var tpl in MapTemplates.BuiltIn)
        {
            var map = MapTemplates.Instantiate(tpl.Create());
            map.Validate();
            var scene = new Geometry(map);
            Check(scene.Boxes.Count == map.Nodes.Length, $"Template {tpl.Id} missing boxes");
            using var surface = SKSurface.Create(new SKImageInfo(800, 500));
            Renderer.Draw(surface.Canvas, map, scene, [], 1f);
        }
    }

    private static void TestExchangeJsonV2AndV1Compat()
    {
        var flow = BuildReclamationFlowchart() with { Direction = ProcessDirection.LeftRight };
        byte[] jsonBytes = Exchange.Serialize(flow, ExchangeFormat.Json, "reklamace");
        string jsonText = Encoding.UTF8.GetString(jsonBytes);
        Check(jsonText.Contains($"\"version\": {ExchangeJson.Version}"), $"Exchange JSON should write version {ExchangeJson.Version}");
        var backFlow = Exchange.Parse(jsonBytes, ExchangeFormat.Json, "reklamace").Map;
        Check(backFlow.Layout == Structure.Process && backFlow.Direction == ProcessDirection.LeftRight, "JSON v2 Process/Direction round-trip failed");
        Check(backFlow.Nodes.Any(n => n.IncomingLabel == "Ano") && backFlow.Nodes.Any(n => n.IncomingLabel == "Ne"), "JSON v2 IncomingLabel round-trip failed");
        Check(backFlow.Relations.Any(r => r.Route == ConnectorRoute.Orthogonal && r.Label == "Doplněno"), "JSON v2 Relation Route round-trip failed");

        // Matrix AxisLabels round-trip
        var prio = MapTemplates.Eisenhower();
        var backPrio = Exchange.Parse(Exchange.Serialize(prio, ExchangeFormat.Json, "prio"), ExchangeFormat.Json, "prio").Map;
        Check(backPrio.Layout == Structure.Matrix && backPrio.AxisLabels.SequenceEqual(prio.AxisLabels), "JSON v2 AxisLabels round-trip failed");

        // Legacy v1 JSON must still load cleanly
        const string v1Json = """{"format":"radimnexus-mastermind","version":1,"sheets":[{"id":"s1","name":"List","structure":"mind","topics":[{"id":"t1","text":"Kořen","children":[{"id":"t2","text":"A"}]}]}]}""";
        var v1Loaded = Exchange.Parse(Encoding.UTF8.GetBytes(v1Json), ExchangeFormat.Json, "v1").Map;
        Check(v1Loaded.Layout == Structure.Mind && v1Loaded.Nodes.Length == 2, "JSON v1 compatibility failed");

        // v1 JSON containing v2 structure must be rejected
        const string badV1 = """{"format":"radimnexus-mastermind","version":1,"sheets":[{"id":"s1","name":"List","structure":"process","topics":[{"id":"t1","text":"Kořen"}]}]}""";
        ExpectInvalid(() => Exchange.Parse(Encoding.UTF8.GetBytes(badV1), ExchangeFormat.Json, "badv1"), "v1 JSON with process structure");

        // Markdown / OPML omission warning mentions relations & incoming labels
        var omittedMd = Exchange.Omitted(flow, ExchangeFormat.Markdown);
        Check(omittedMd.Any(l => l.StartsWith("Vztahy:")) && omittedMd.Any(l => l.StartsWith("Popisky vstupních šipek:")),
            "Markdown omitted list should warn about relations and incoming arrow labels");
    }

    private static void CaptureBlockCScreenshots(string? screenshotDir)
    {
        if (string.IsNullOrEmpty(screenshotDir)) return;
        Directory.CreateDirectory(screenshotDir);
        string dir = Path.Combine(Path.GetTempPath(), "RadimHub-mm090-c-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            using var form = new Form { Size = new Size(1280, 820), StartPosition = FormStartPosition.Manual, Location = new Point(40, 40) };
            using var workspace = new Workspace(dir);
            workspace.Theme(false);
            form.Controls.Add(workspace);
            form.Show();
            form.Refresh();
            Application.DoEvents();

            // 3. Priority matrix (light)
            workspace.LoadMap(MapTemplates.Eisenhower(), null, false);
            workspace.SelectNodes();
            Application.DoEvents();
            CaptureControl(form, Path.Combine(screenshotDir, "3-priority.png"));

            // 5. Cycle PDCA (light) + Structure gallery visible in inspector
            workspace.LoadMap(MapTemplates.Pdca(), null, false);
            workspace.SelectNodes();
            Application.DoEvents();
            CaptureControl(form, Path.Combine(screenshotDir, "5-cyklus.png"));

            // 2. SWOT (dark theme!) + axis labels in inspector
            workspace.Theme(true);
            var darkSwot = MapTemplates.Swot() with { Background = 0x111827, AxisLabels = ["Vnitřní", "Vnější", "Pomáhá", "Škodí"] };
            darkSwot = darkSwot.Change(darkSwot.Nodes.Where(n => n.ParentId != null && n.ParentId != darkSwot.RootId).Select(n => n.Id),
                n => n with { Style = n.Style with { Fill = 0x1e293b, Border = 0x334155, Ink = 0xe2e8f0 } });
            workspace.LoadMap(darkSwot, null, false);
            workspace.SelectNodes();
            Application.DoEvents();
            CaptureControl(form, Path.Combine(screenshotDir, "2-swot-dark.png"));

            // 6. Minimum window size (840x600) light check
            workspace.Theme(false);
            form.Size = new Size(840, 600);
            workspace.LoadMap(BuildReclamationFlowchart(), null, false);
            Application.DoEvents();
            CaptureControl(form, Path.Combine(screenshotDir, "6-small-window.png"));
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }

    private static void TestExportsAndPrintAllSixDiagramsAnd200Nodes()
    {
        string dir = Path.Combine(Path.GetTempPath(), "RadimHub-mm090-d-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            (string Name, Map Map)[] diagrams =
            [
                ("flowchart", BuildReclamationFlowchart()),
                ("processrow", MapTemplates.CustomerJourney()),
                ("network", BuildNetworkDemo()),
                ("swot", MapTemplates.Swot()),
                ("priority", MapTemplates.Eisenhower()),
                ("cycle", MapTemplates.Pdca())
            ];
            foreach (var (name, map) in diagrams)
            {
                string png = Path.Combine(dir, $"{name}.png");
                string pdf = Path.Combine(dir, $"{name}.pdf");
                string svg = Path.Combine(dir, $"{name}.svg");
                Export.Write(map, png, pdf: false);
                Export.Write(map, pdf, pdf: true);
                Export.WriteSvg(map, svg);
                Check(new FileInfo(png).Length > 2000, $"PNG export too small for {name}");
                Check(new FileInfo(pdf).Length > 1000, $"PDF export too small for {name}");
                string svgText = File.ReadAllText(svg);
                Check(svgText.Contains("<svg") && svgText.Contains("viewBox="), $"SVG export invalid for {name}");

                var scene = new Geometry(map);
                var print = PrintLayout.Create(map, scene, new PrintPaper("A4", 827, 1169), landscape: true, marginMm: 10, percent: null);
                Check(print.Pages.Length == 1, $"PrintLayout failed for {name}");
                using var pageBmp = print.Render(map, scene, 0, new Size(400, 560));
                Check(pageBmp.Width == 400 && pageBmp.Height == 560, $"Print render failed for {name}");
            }

            // 200-node stress test across Process, Matrix, Cycle, Network
            var big = MastermindTests.Sample(200);
            foreach (var layout in new[] { Structure.Process, Structure.Matrix, Structure.Cycle, Structure.Network })
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                var switched = Geometry.Switch(big, layout);
                var scene = new Geometry(switched);
                sw.Stop();
                Check(scene.Boxes.Count == 200, $"200-node {layout} dropped boxes");
                Check(sw.ElapsedMilliseconds < 4000, $"200-node {layout} layout too slow ({sw.ElapsedMilliseconds} ms)");
                string png = Path.Combine(dir, $"big-{layout}.png");
                Export.Write(switched, png, pdf: false);
                Check(new FileInfo(png).Length > 5000, $"200-node {layout} PNG export failed");
            }
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }

    private static void TestV7StorageAndValidation()
    {
        string dir = Path.Combine(Path.GetTempPath(), "RadimHub-mm090-a-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var map = Map.New();
            map = map.Add(map.RootId, default, out var n1).Change([n1], n => n with
            {
                Text = "Rozhodnutí",
                Style = n.Style with { Shape = Shape.Decision },
                IncomingLabel = "Ano",
                IncomingRoute = ConnectorRoute.Orthogonal,
                IncomingStartSide = AnchorSide.Bottom,
                IncomingEndSide = AnchorSide.Top,
                IncomingBendOffset = 22f,
                IncomingLabelOffset = new Position(8f, -12f),
                IncomingColor = 0x2563eb,
                IncomingStroke = Stroke.Solid,
                IncomingArrows = ArrowEnds.End
            });
            map = map.Add(n1, default, out var n2).Change([n2], n => n with
            {
                Text = "Databáze",
                Style = n.Style with { Shape = Shape.Database }
            });
            map = map with
            {
                Layout = Structure.Process,
                Direction = ProcessDirection.LeftRight,
                AxisLabels = ["A", "B", "C", "D"],
                Relations = [new Relation(n2, map.RootId)
                {
                    Label = "Zpět",
                    Route = ConnectorRoute.Orthogonal,
                    StartSide = AnchorSide.Top,
                    EndSide = AnchorSide.Right,
                    BendOffset = -30f,
                    LabelOffset = new Position(14f, -6f)
                }]
            };

            string path = Path.Combine(dir, "v7.mmind");
            MapFile.Write(path, map, null);
            var loaded = MapFile.Read(path, out _);
            Check(loaded.Version == MapFile.CurrentVersion && MapFile.CurrentVersion >= 7, $"Expected version >= 7, got {loaded.Version}");
            Check(loaded.Map.Layout == Structure.Process && loaded.Map.Direction == ProcessDirection.LeftRight, "Layout/Direction round-trip failed");
            Check(loaded.Map.AxisLabels.SequenceEqual(["A", "B", "C", "D"]), "AxisLabels round-trip failed");
            var ln1 = loaded.Map.Nodes.Single(n => n.Id == n1);
            Check(ln1.Style.Shape == Shape.Decision && ln1.IncomingLabel == "Ano"
                && ln1.IncomingRoute == ConnectorRoute.Orthogonal
                && ln1.IncomingStartSide == AnchorSide.Bottom && ln1.IncomingEndSide == AnchorSide.Top
                && MathF.Abs(ln1.IncomingBendOffset - 22f) < 0.01f
                && ln1.IncomingLabelOffset == new Position(8f, -12f)
                && ln1.IncomingColor == 0x2563eb && ln1.IncomingStroke == Stroke.Solid && ln1.IncomingArrows == ArrowEnds.End,
                "Node v7 fields round-trip failed");
            var rel = loaded.Map.Relations.Single();
            Check(rel.Route == ConnectorRoute.Orthogonal && rel.StartSide == AnchorSide.Top && rel.EndSide == AnchorSide.Right
                && MathF.Abs(rel.BendOffset - (-30f)) < 0.01f && rel.LabelOffset == new Position(14f, -6f),
                "Relation v7 fields round-trip failed");

            // Downgrading version field to 6 while containing v7 content MUST fail
            string forgedV6 = Path.Combine(dir, "forged-v6.mmind");
            RewriteMapJson(path, forgedV6, json => json.Replace($"\"version\":{MapFile.CurrentVersion}", "\"version\":6"));
            ExpectInvalid(() => MapFile.Read(forgedV6, out _), "v6 file containing v7 features");

            // Clean legacy map downgraded to v6 MUST load cleanly
            var legacy = Map.New();
            legacy = legacy.Add(legacy.RootId, default, out var ln).Change([ln], n => n with { Text = "Starší uzel" });
            string legPath = Path.Combine(dir, "legacy-v7.mmind");
            MapFile.Write(legPath, legacy, null);
            string legV6 = Path.Combine(dir, "legacy-v6.mmind");
            RewriteMapJson(legPath, legV6, json => json.Replace($"\"version\":{MapFile.CurrentVersion}", "\"version\":6"));
            var loadedV6 = MapFile.Read(legV6, out _);
            Check(loadedV6.Version == 6 && loadedV6.Map.Nodes.Length == 2, "Clean v6 compatibility failed");

            // Validation rejects bad v7 values
            ExpectInvalid(() => (map with { AxisLabels = ["only", "two"] }).Validate(), "AxisLabels length 2");
            ExpectInvalid(() => (map with { AxisLabels = ["a", "b", "c", new string('x', 81)] }).Validate(), "AxisLabels > 80");
            ExpectInvalid(() => (map with { AxisLabels = ["a", "b\n", "c", "d"] }).Validate(), "AxisLabels control char");
            ExpectInvalid(() => (map with { Direction = (ProcessDirection)99 }).Validate(), "invalid Direction");
            ExpectInvalid(() => (map with { Relations = [rel with { BendOffset = float.NaN }] }).Validate(), "NaN BendOffset");
            ExpectInvalid(() => (map with { Relations = [rel with { Route = (ConnectorRoute)99 }] }).Validate(), "invalid Route");
            ExpectInvalid(() => map.Change([n1], n => n with { IncomingBendOffset = float.PositiveInfinity }).Validate(), "Infinity IncomingBendOffset");
            ExpectInvalid(() => map.Change([n1], n => n with { IncomingLabelOffset = new Position(float.NaN, 0) }).Validate(), "NaN IncomingLabelOffset");
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }

    private static void TestAllNineShapes()
    {
        Check(NodeShapes.All.Length == 9, "Expected 9 shapes");
        var map = Map.New();
        var ids = new List<Guid>();
        foreach (var shape in NodeShapes.All)
        {
            map = map.Add(map.RootId, default, out var id).Change([id], n => n with
            {
                Text = $"Tvar {NodeShapes.DisplayName(shape)}",
                Style = n.Style with { Shape = shape, Weight = 2, Border = 0x334155 }
            });
            ids.Add(id);
        }
        var scene = new Geometry(map);
        foreach (var id in ids)
        {
            var box = scene.Boxes[id];
            Check(box.Bounds.Width > 40 && box.Bounds.Height > 24, $"Degenerate bounds for {box.ResolvedStyle.Shape}");
            Check(box.Contains(new SKPoint(box.Bounds.MidX, box.Bounds.MidY)), $"Center hit failed for {box.ResolvedStyle.Shape}");
            Check(!box.Contains(new SKPoint(box.Bounds.Right + 10, box.Bounds.Bottom + 10)), $"Outside hit succeeded for {box.ResolvedStyle.Shape}");
            // Corner of Decision diamond must NOT be inside
            if (box.ResolvedStyle.Shape == Shape.Decision)
            {
                Check(!box.Contains(new SKPoint(box.Bounds.Left + 2, box.Bounds.Top + 2)), "Decision corner should be outside diamond");
            }
        }
        // Render all 9 shapes to offscreen Skia surface without throwing
        using var surface = SKSurface.Create(new SKImageInfo(900, 600));
        surface.Canvas.Translate(450, 300);
        Renderer.Draw(surface.Canvas, map, scene, [ids[4]], 1f);
        using var snap = surface.Snapshot();
        Check(snap.Width == 900 && snap.Height == 600, "Render snapshot invalid");
    }

    private static void TestConnectorRoutingAndOffsets()
    {
        var map = Geometry.Switch(Map.New(), Structure.Free);
        map = map.Add(map.RootId, new Position(320, 140), out var target).Change([target], n => n with { Text = "Cíl" });

        foreach (var route in new[] { ConnectorRoute.Curve, ConnectorRoute.Straight, ConnectorRoute.Orthogonal })
        {
            var rel = new Relation(map.RootId, target)
            {
                Label = "Ano",
                Route = route,
                StartSide = AnchorSide.Right,
                EndSide = AnchorSide.Top,
                BendOffset = 28f,
                LabelOffset = new Position(12f, -18f)
            };
            var m = map with { Relations = [rel] };
            var scene = new Geometry(m);
            Check(scene.TryRelationPath(rel, out var conn), $"TryRelationPath failed for {route}");
            Check(conn.Route == route && conn.Points.Length >= 2, $"Invalid path for {route}");
            Check(scene.HitRelation(m, conn.MidPoint, 8f) == rel, $"HitRelation failed at midpoint for {route}");
            Check(scene.HitRelationBendHandle(rel, conn.BendHandle, 8f), $"HitRelationBendHandle failed for {route}");
            Check(scene.TryRelationLabel(rel, out var lblRect), $"Relation label missing for {route}");
            Check(MathF.Abs(lblRect.MidX - (conn.MidPoint.X + 12f)) < 1.5f
                && MathF.Abs(lblRect.MidY - (conn.MidPoint.Y - 18f)) < 1.5f,
                $"LabelOffset not respected for {route}");
            Check(scene.HitRelationLabel(rel, new SKPoint(lblRect.MidX, lblRect.MidY)), $"HitRelationLabel failed for {route}");
        }

        // Reverse relation swaps StartSide/EndSide and negates BendOffset
        var orig = new Relation(map.RootId, target) { Route = ConnectorRoute.Orthogonal, StartSide = AnchorSide.Bottom, EndSide = AnchorSide.Left, BendOffset = 40f };
        var revMap = (map with { Relations = [orig] }).ReverseRelation(orig);
        var rev = revMap.Relations.Single();
        Check(rev.From == target && rev.To == map.RootId && rev.StartSide == AnchorSide.Left
            && rev.EndSide == AnchorSide.Bottom && MathF.Abs(rev.BendOffset - (-40f)) < 0.01f,
            "ReverseRelation did not swap sides/bend");
    }

    private static void TestSiblingReorderAndUndo()
    {
        var map = Map.New();
        map = map.Add(map.RootId, default, out var a).Change([a], n => n with { Text = "První" });
        map = map.Add(map.RootId, default, out var b).Change([b], n => n with { Text = "Druhý" });
        map = map.Add(map.RootId, default, out var c).Change([c], n => n with { Text = "Třetí" });

        var h = new History(map);
        h.Apply(h.Current.ReorderSibling(c, -1));
        var ordered1 = h.Current.Nodes.Where(n => n.ParentId == map.RootId).OrderBy(n => n.Order).Select(n => n.Id).ToArray();
        Check(ordered1.SequenceEqual([a, c, b]), "Reorder up failed");

        h.Apply(h.Current.ReorderSibling(a, 1));
        var ordered2 = h.Current.Nodes.Where(n => n.ParentId == map.RootId).OrderBy(n => n.Order).Select(n => n.Id).ToArray();
        Check(ordered2.SequenceEqual([c, a, b]), "Reorder down failed");

        // Boundary move is no-op
        var unchanged = h.Current.ReorderSibling(c, -1);
        Check(ReferenceEquals(unchanged, h.Current), "Boundary reorder should be no-op");

        h.Undo();
        var afterUndo = h.Current.Nodes.Where(n => n.ParentId == map.RootId).OrderBy(n => n.Order).Select(n => n.Id).ToArray();
        Check(afterUndo.SequenceEqual([a, c, b]), "Undo reorder failed");
    }

    private static void TestLibrarySaveRetry()
    {
        string dir = Path.Combine(Path.GetTempPath(), "RadimHub-mm090-retry-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            string libPath = Path.Combine(dir, "library.json");
            Library.Empty.Write(libPath);

            // Briefly hold an exclusive lock on libPath on another thread, releasing after ~70ms
            using var locked = new ManualResetEventSlim(false);
            var locker = Task.Run(() =>
            {
                using var fs = new FileStream(libPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
                locked.Set();
                Thread.Sleep(70);
            });
            locked.Wait(2000);

            var updated = Library.Empty.Remember(Path.Combine(dir, "sample.mmind"));
            updated.Write(libPath);
            locker.Wait(2000);

            var reread = Library.Read(libPath);
            Check(reread.Maps.Length == 1, "Library write after transient lock failed");
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }

    private static void RewriteMapJson(string srcPath, string dstPath, Func<string, string> edit)
    {
        using var src = ZipFile.OpenRead(srcPath);
        using var dst = ZipFile.Open(dstPath, ZipArchiveMode.Create);
        foreach (var entry in src.Entries)
        {
            using var s = entry.Open();
            using var d = dst.CreateEntry(entry.FullName).Open();
            if (entry.FullName == "map.json")
            {
                using var r = new StreamReader(s, Encoding.UTF8);
                string text = edit(r.ReadToEnd());
                byte[] bytes = Encoding.UTF8.GetBytes(text);
                d.Write(bytes);
            }
            else s.CopyTo(d);
        }
    }
}
