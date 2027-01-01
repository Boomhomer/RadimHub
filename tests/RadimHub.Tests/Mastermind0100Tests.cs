using System.Drawing.Imaging;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;
using System.Xml.Linq;
using RadimHub.Mastermind;
using SkiaSharp;

internal static class Mastermind0100Tests
{
    [DllImport("user32.dll")]
    private static extern bool PrintWindow(nint hwnd, nint hdc, uint flags);

    private static void Require(bool cond, string msg)
    {
        if (!cond) throw new Exception("MM-0100: " + msg);
    }

    private static void ExpectRejected(Action action, string label)
    {
        try { action(); }
        catch (InvalidDataException) { return; }
        throw new Exception($"MM-0100: Expected InvalidDataException for {label}");
    }

    private static void AssertNoBoxOverlaps(Geometry scene, string context)
    {
        var list = scene.Boxes.Values.ToArray();
        for (int i = 0; i < list.Length; i++)
        {
            for (int j = i + 1; j < list.Length; j++)
            {
                var a = list[i].Bounds;
                var b = list[j].Bounds;
                if (a.IntersectsWith(b))
                    throw new Exception($"MM-0100: Overlap in {context} between '{list[i].Node.Text}' ({a}) and '{list[j].Node.Text}' ({b})");
            }
        }
    }

    private static readonly byte[] SamplePortraitSvg = Encoding.UTF8.GetBytes("""
        <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 80 80">
          <rect x="2" y="2" width="76" height="76" rx="38" fill="#dbeafe" stroke="#2563eb" stroke-width="3"/>
          <circle cx="40" cy="30" r="14" fill="#1e3a8a"/>
          <path d="M16 68 C16 50 64 50 64 68 Z" fill="#1e3a8a"/>
        </svg>
        """);

    public static void RunLayoutsAndInteractions()
    {
        // 1. Rodokmen (FamilyTree): 3 generace, páry vedle sebe, fotka, data narození/úmrtí, akce partnerů + Undo/Redo
        var fam = MapTemplates.FamilyTree();
        var portrait = Picture.Load(SamplePortraitSvg);
        fam = fam.Change([fam.RootId], n => n with { Picture = portrait, HasPicture = true });
        fam.Validate();

        var famScene = new Geometry(fam);
        Require(famScene.Boxes.Count == fam.Nodes.Length, "FamilyTree missing boxes");
        Require(famScene.FamilyBridges.Count == 3, $"Expected 3 couple bridges in FamilyTree template, got {famScene.FamilyBridges.Count}");
        Require(famScene.FamilyBranches.Count == 3, $"Expected 3 family branches in FamilyTree template, got {famScene.FamilyBranches.Count}");
        AssertNoBoxOverlaps(famScene, "FamilyTree template");

        var rootNode = fam.Nodes.Single(n => n.Id == fam.RootId);
        var rootPartner = fam.Nodes.Single(n => n.PartnerId == fam.RootId);
        var rootBox = famScene.Boxes[rootNode.Id];
        var partnerBox = famScene.Boxes[rootPartner.Id];
        Require(MathF.Abs(rootBox.Bounds.MidY - partnerBox.Bounds.MidY) < 1f, "Partners must align on same generation row");
        Require(partnerBox.Bounds.Left > rootBox.Bounds.Right, "Partner should stand to the right of primary");
        Require(rootBox.Card.LifeDatesText == "* 1946  † 2022", $"Unexpected LifeDatesText: '{rootBox.Card.LifeDatesText}'");
        Require(partnerBox.Card.LifeDatesText == "* 1949", $"Unexpected partner LifeDatesText: '{partnerBox.Card.LifeDatesText}'");

        // Generace pod sebou
        var gen1Child = fam.Nodes.First(n => n.ParentId == fam.RootId && n.PartnerId == null);
        var gen2Child = fam.Nodes.First(n => n.ParentId == gen1Child.Id && n.PartnerId == null);
        Require(famScene.Boxes[gen1Child.Id].Bounds.Top > rootBox.Bounds.Bottom + 20f, "Gen 1 must lie below Gen 0");
        Require(famScene.Boxes[gen2Child.Id].Bounds.Top > famScene.Boxes[gen1Child.Id].Bounds.Bottom + 20f, "Gen 2 must lie below Gen 1");

        // Přidání dítěte na partnerovi připojí dítě ke společnému primárnímu rodiči páru
        var withKidViaPartner = fam.Add(rootPartner.Id, default, out var sharedKid);
        Require(withKidViaPartner.Nodes.Single(n => n.Id == sharedKid).ParentId == fam.RootId,
            "Adding child to partner should attach under primary partner of couple");

        // AddPartner, UnlinkPartner, Delete & History Undo/Redo
        var hFam = new History(fam);
        hFam.Apply(hFam.Current.AddPartner(gen2Child.Id, out var newPart));
        Require(hFam.Current.Nodes.Single(n => n.Id == newPart).PartnerId == gen2Child.Id, "AddPartner failed");
        hFam.Apply(hFam.Current.UnlinkPartner(newPart));
        Require(hFam.Current.Nodes.Single(n => n.Id == newPart).PartnerId == null, "UnlinkPartner failed");
        hFam.Undo();
        Require(hFam.Current.Nodes.Single(n => n.Id == newPart).PartnerId == gen2Child.Id, "Undo UnlinkPartner failed");
        // Smazání primárního uzlu vyčistí PartnerId partnerovi (validace nesmí selhat)
        var afterDel = hFam.Current.Delete([gen2Child.Id]);
        afterDel.Validate();
        Require(afterDel.Nodes.Single(n => n.Id == newPart).PartnerId == null, "Deleting person did not clear surviving partner's PartnerId");

        // 2. Vennův diagram (2, 3, 4 kruhy + průnikové položky)
        var venn3 = MapTemplates.VennDiagram();
        var venn3Scene = new Geometry(venn3);
        Require(venn3Scene.VennCircles.Count == 3, $"Expected 3 Venn circles, got {venn3Scene.VennCircles.Count}");
        Require(venn3Scene.Boxes.Count == venn3.Nodes.Length, "Venn 3 missing boxes");
        AssertNoBoxOverlaps(venn3Scene, "Venn 3 template");

        var sharedNode = venn3.Nodes.Single(n => n.Text == "Skvělý produkt");
        float avgCx = venn3Scene.VennCircles.Average(c => c.Center.X);
        float avgCy = venn3Scene.VennCircles.Average(c => c.Center.Y);
        var sharedCenter = venn3Scene.Boxes[sharedNode.Id].Center;
        Require(MathF.Abs(sharedCenter.X - avgCx) < 25f && MathF.Abs(sharedCenter.Y - avgCy) < 25f,
            "Shared Venn node should sit near centroid of intersecting circles");

        // 2 kruhy s průnikem přes Relation
        var venn2 = Map.New() with { Layout = Structure.Venn };
        venn2 = venn2.Add(venn2.RootId, default, out var va).Change([va], n => n with { Text = "Množina A" });
        venn2 = venn2.Add(venn2.RootId, default, out var vb).Change([vb], n => n with { Text = "Množina B" });
        venn2 = venn2.Add(va, default, out var vOnlyA).Change([vOnlyA], n => n with { Text = "Jen A" });
        venn2 = venn2.Add(vb, default, out var vOnlyB).Change([vOnlyB], n => n with { Text = "Jen B" });
        venn2 = venn2.Add(va, default, out var vInter).Change([vInter], n => n with { Text = "Oba" });
        venn2 = venn2 with { Relations = [new Relation(vInter, vb)] };
        var venn2Scene = new Geometry(venn2);
        Require(venn2Scene.VennCircles.Count == 2, "Expected 2 Venn circles");
        AssertNoBoxOverlaps(venn2Scene, "Venn 2");
        Require(venn2Scene.Boxes[vOnlyA].Center.X < venn2Scene.Boxes[vInter].Center.X
            && venn2Scene.Boxes[vInter].Center.X < venn2Scene.Boxes[vOnlyB].Center.X,
            "Venn 2 intersection should lie horizontally between circle A and circle B items");

        // 4 kruhy
        var venn4 = Map.New() with { Layout = Structure.Venn };
        for (int i = 0; i < 4; i++)
        {
            venn4 = venn4.Add(venn4.RootId, default, out var ci).Change([ci], n => n with { Text = $"Kruh {i + 1}" });
            venn4 = venn4.Add(ci, default, out var pi).Change([pi], n => n with { Text = $"Bod {i + 1}" });
        }
        var venn4Scene = new Geometry(venn4);
        Require(venn4Scene.VennCircles.Count == 4, "Expected 4 Venn circles");
        AssertNoBoxOverlaps(venn4Scene, "Venn 4");

        // 3. Soustředné kruhy (Concentric) + Alt+šipky (ReorderSibling)
        var conc = MapTemplates.ConcentricCircles();
        var concScene = new Geometry(conc);
        Require(concScene.ConcentricRings.Count == 3, $"Expected 3 concentric rings, got {concScene.ConcentricRings.Count}");
        Require(concScene.Boxes.Count == conc.Nodes.Length, "Concentric missing boxes");
        AssertNoBoxOverlaps(concScene, "Concentric template");
        for (int i = 0; i < concScene.ConcentricRings.Count; i++)
        {
            var r = concScene.ConcentricRings[i];
            Require(r.OuterRadius > r.InnerRadius + 30f, $"Degenerate concentric ring {i}");
            if (i > 0)
                Require(MathF.Abs(r.InnerRadius - concScene.ConcentricRings[i - 1].OuterRadius) < 0.5f,
                    "Concentric rings should nest seamlessly");
        }
        var layersBefore = conc.Nodes.Where(n => n.ParentId == conc.RootId).OrderBy(n => n.Order).Select(n => n.Id).ToArray();
        var hConc = new History(conc);
        hConc.Apply(hConc.Current.ReorderSibling(layersBefore[0], 1));
        var layersAfter = hConc.Current.Nodes.Where(n => n.ParentId == conc.RootId).OrderBy(n => n.Order).Select(n => n.Id).ToArray();
        Require(layersAfter[0] == layersBefore[1] && layersAfter[1] == layersBefore[0], "Concentric ring reorder failed");
        var concAfterScene = new Geometry(hConc.Current);
        Require(concAfterScene.ConcentricRings[0].LayerNodeId == layersBefore[1], "Reordered ring did not become inner ring");
        hConc.Undo();
        Require(new Geometry(hConc.Current).ConcentricRings[0].LayerNodeId == layersBefore[0], "Undo concentric reorder failed");

        // 4. Koláčový graf (PieChart): přesně 100 %, 8 výsečí bez překryvů, přímý klik na výseč
        var thirds = Geometry.ComputeNormalizedPercents([1, 1, 1]);
        Require(Math.Abs(thirds.Sum() - 100.0) < 1e-6, $"Normalized thirds sum != 100: {thirds.Sum()}");
        var exact = Geometry.ComputeNormalizedPercents([45, 25, 18, 12]);
        Require(exact.SequenceEqual([45.0, 25.0, 18.0, 12.0]), "Exact percents mismatch");

        var pie = MapTemplates.PieChart();
        var pieScene = new Geometry(pie);
        Require(pieScene.PieSlices.Count == 4 && pieScene.PieLeaders.Count == 4, "PieChart slices/leaders count mismatch");
        Require(Math.Abs(pieScene.PieSlices.Sum(s => s.SharePercent) - 100.0) < 1e-6, "PieChart shares must sum to 100%");
        AssertNoBoxOverlaps(pieScene, "PieChart template");

        // Přímý klik na každou výseč v koláči vybere odpovídající uzel
        foreach (var sl in pieScene.PieSlices)
        {
            float midRad = (sl.StartAngleDeg + sl.SweepAngleDeg * 0.5f) * MathF.PI / 180f;
            var insidePt = new SKPoint(sl.Center.X + MathF.Cos(midRad) * sl.Radius * 0.55f,
                sl.Center.Y + MathF.Sin(midRad) * sl.Radius * 0.55f);
            var hit = pieScene.Hit(insidePt);
            Require(hit != null && hit.Node.Id == sl.SliceNodeId, $"Click inside pie slice '{sl.PercentLabel}' did not hit its node");
        }

        // 8 výsečí včetně velmi tenkých nesmí mít překryvy
        var densePie = Map.New() with { Layout = Structure.PieChart };
        double[] denseWeights = [40, 25, 12, 8, 5, 4, 3, 3];
        for (int i = 0; i < denseWeights.Length; i++)
            densePie = densePie.Add(densePie.RootId, default, out var sid)
                .Change([sid], n => n with { Text = $"Položka {i + 1}", WeightValue = denseWeights[i] });
        var denseScene = new Geometry(densePie);
        Require(denseScene.PieSlices.Count == 8 && Math.Abs(denseScene.PieSlices.Sum(s => s.SharePercent) - 100.0) < 1e-6,
            "Dense 8-slice pie chart invalid");
        AssertNoBoxOverlaps(denseScene, "Dense 8-slice PieChart");
    }

    public static void RunStorageExchangeAndTemplates()
    {
        string root = Path.Combine(Path.GetTempPath(), "rh-mm0100-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            Require(MapFile.CurrentVersion == 9, $"Expected MapFile.CurrentVersion == 9, got {MapFile.CurrentVersion}");
            Require(ExchangeJson.Version == 3, $"Expected ExchangeJson.Version == 3, got {ExchangeJson.Version}");
            Require(StructureRules.GalleryOptions.Length == 17, $"Expected 17 gallery options, got {StructureRules.GalleryOptions.Length}");
            Require(MapTemplates.BuiltIn.Length == 24, $"Expected 24 built-in templates, got {MapTemplates.BuiltIn.Length}");

            // Startovací obsah při přepnutí prázdné 1-uzlové mapy na každou ze 4 nových struktur
            foreach (var v in new[] { StructureVariant.FamilyTree, StructureVariant.Venn, StructureVariant.Concentric, StructureVariant.PieChart })
            {
                var created = StructureRules.SwitchToVariant(Map.New(), v);
                created.Validate();
                Require(created.Nodes.Length >= 4, $"Empty switch to {v} should create starter nodes");
                AssertNoBoxOverlaps(new Geometry(created), $"Starter {v}");
            }

            // 1. .mmind v9 round-trip pro všechny 4 nové struktury + export PNG/PDF/SVG + PrintLayout
            (string Name, Map Map)[] fourMaps =
            [
                ("family", MapTemplates.FamilyTree()),
                ("venn", MapTemplates.VennDiagram()),
                ("concentric", MapTemplates.ConcentricCircles()),
                ("pie", MapTemplates.PieChart())
            ];

            foreach (var (name, m) in fourMaps)
            {
                string mmPath = Path.Combine(root, $"{name}.mmind");
                MapFile.Write(mmPath, m, null);
                var loaded = MapFile.Read(mmPath, out _);
                Require(loaded.Version == 9, $"Expected v9 for {name}, got v{loaded.Version}");
                Require(loaded.Map.Layout == m.Layout && loaded.Map.Nodes.SequenceEqual(m.Nodes),
                    $"v9 round-trip mismatch for {name}");

                // Podvržený v8 archiv s v9 strukturou/poli musí být odmítnut
                string forgedV8 = Path.Combine(root, $"forged-v8-{name}.mmind");
                RewriteMapJson(mmPath, forgedV8, json => json.Replace("\"version\":9", "\"version\":8", StringComparison.Ordinal));
                ExpectRejected(() => MapFile.Read(forgedV8, out _), $"forged v8 archive with {name}");

                // Exchange JSON v3 round-trip
                byte[] jsonBytes = Exchange.Serialize(m, ExchangeFormat.Json, name);
                string jsonStr = Encoding.UTF8.GetString(jsonBytes);
                Require(jsonStr.Contains("\"version\": 3"), $"Expected JSON v3 for {name}");
                var jsonBack = Exchange.Parse(jsonBytes, ExchangeFormat.Json, name).Map;
                Require(jsonBack.Layout == m.Layout && jsonBack.Nodes.Length == m.Nodes.Length,
                    $"JSON v3 round-trip mismatch for {name}");

                // Podvržený JSON v2 s v3 strukturou musí být odmítnut
                string forgedJsonV2 = jsonStr.Replace("\"version\": 3", "\"version\": 2", StringComparison.Ordinal);
                ExpectRejected(() => Exchange.Parse(Encoding.UTF8.GetBytes(forgedJsonV2), ExchangeFormat.Json, name),
                    $"forged JSON v2 with {name}");

                // Export PNG, PDF, SVG + PrintLayout
                string pngPath = Path.Combine(root, $"{name}.png");
                string pdfPath = Path.Combine(root, $"{name}.pdf");
                string svgPath = Path.Combine(root, $"{name}.svg");
                Export.Write(loaded.Map, pngPath, pdf: false);
                Export.Write(loaded.Map, pdfPath, pdf: true);
                Export.WriteSvg(loaded.Map, svgPath);
                Require(new FileInfo(pngPath).Length > 1500, $"PNG export too small for {name}");
                Require(new FileInfo(pdfPath).Length > 1000, $"PDF export too small for {name}");
                using (var ms = new MemoryStream(File.ReadAllBytes(svgPath)))
                {
                    var svgXml = XDocument.Load(ms);
                    Require(svgXml.Root?.Name.LocalName == "svg", $"SVG export invalid for {name}");
                }
                var sc = new Geometry(loaded.Map);
                var print = PrintLayout.Create(loaded.Map, sc, new PrintPaper("A4", 827, 1169), landscape: true, marginMm: 10, percent: null);
                Require(print.Pages.Length == 1, $"PrintLayout failed for {name}");
            }

            // Ověřit konkrétní pole rodokmenu a koláčového grafu přes JSON v3
            var famJsonBack = Exchange.Parse(Exchange.Serialize(fourMaps[0].Map, ExchangeFormat.Json, "fam"), ExchangeFormat.Json, "fam").Map;
            Require(famJsonBack.Nodes.Any(n => n.BirthDate == "1946" && n.DeathDate == "2022"), "JSON v3 lost BirthDate/DeathDate");
            Require(famJsonBack.Nodes.Count(n => n.PartnerId != null) == 3, "JSON v3 lost PartnerId links");

            var pieJsonBack = Exchange.Parse(Exchange.Serialize(fourMaps[3].Map, ExchangeFormat.Json, "pie"), ExchangeFormat.Json, "pie").Map;
            Require(pieJsonBack.Nodes.Any(n => n.WeightValue == 45), "JSON v3 lost WeightValue");

            // Čistá v8 mapa se musí bez potíží načíst jako v8 (zpětná kompatibilita)
            var cleanRoot = Map.New();
            cleanRoot = cleanRoot.Add(cleanRoot.RootId, default, out var k1).Change([k1], n => n with { Text = "Klasický uzel" });
            string cleanV9 = Path.Combine(root, "clean-v9.mmind");
            string cleanV8 = Path.Combine(root, "clean-v8.mmind");
            MapFile.Write(cleanV9, cleanRoot, null);
            RewriteMapJson(cleanV9, cleanV8, json => json.Replace("\"version\":9", "\"version\":8", StringComparison.Ordinal));
            var readV8 = MapFile.Read(cleanV8, out _);
            Require(readV8.Version == 8 && readV8.Map.Nodes.Length == 2, "Clean v8 backward compatibility failed");

            // Zpětná kompatibilita JSON v1 a v2
            const string v1Json = """{"format":"radimnexus-mastermind","version":1,"sheets":[{"id":"s1","name":"List","structure":"mind","topics":[{"id":"t1","text":"A"}]}]}""";
            const string v2Json = """{"format":"radimnexus-mastermind","version":2,"sheets":[{"id":"s1","name":"List","structure":"process","direction":"leftRight","topics":[{"id":"t1","text":"Start","children":[{"id":"t2","text":"Krok","incomingLabel":"Ano"}]}]}]}""";
            Require(Exchange.Parse(Encoding.UTF8.GetBytes(v1Json), ExchangeFormat.Json, "v1").Map.Nodes.Length == 1, "JSON v1 compat failed");
            var v2Map = Exchange.Parse(Encoding.UTF8.GetBytes(v2Json), ExchangeFormat.Json, "v2").Map;
            Require(v2Map.Layout == Structure.Process && v2Map.Direction == ProcessDirection.LeftRight, "JSON v2 compat failed");

            // Validace neplatných v9 hodnot
            var badBase = Map.New();
            ExpectRejected(() => badBase.Change([badBase.RootId], n => n with { BirthDate = new string('1', 41) }).Validate(), "BirthDate > 40");
            ExpectRejected(() => badBase.Change([badBase.RootId], n => n with { DeathDate = "2020\n" }).Validate(), "DeathDate control char");
            ExpectRejected(() => badBase.Change([badBase.RootId], n => n with { PartnerId = badBase.RootId }).Validate(), "PartnerId == self");
            ExpectRejected(() => badBase.Change([badBase.RootId], n => n with { PartnerId = Guid.NewGuid() }).Validate(), "PartnerId missing");
            ExpectRejected(() => badBase.Change([badBase.RootId], n => n with { WeightValue = 0 }).Validate(), "WeightValue == 0");
            ExpectRejected(() => badBase.Change([badBase.RootId], n => n with { WeightValue = -5 }).Validate(), "WeightValue < 0");
            ExpectRejected(() => badBase.Change([badBase.RootId], n => n with { WeightValue = double.NaN }).Validate(), "WeightValue NaN");

            // Klonování šablony i duplikace přemapuje PartnerId na nová ID
            var instFam = MapTemplates.Instantiate(fourMaps[0].Map);
            instFam.Validate();
            Require(instFam.Nodes.Count(n => n.PartnerId != null) == 3, "Instantiate lost PartnerId");
            Require(instFam.Nodes.All(n => !fourMaps[0].Map.Nodes.Any(orig => orig.Id == n.Id)), "Instantiate reused original node IDs");

            // BranchExtractor na podvětvi s partnerem
            var famOrig = fourMaps[0].Map;
            var petr = famOrig.Nodes.First(n => n.Text == "Petr Novák");
            BranchExtractor.ExtractToNewMap(famOrig, petr.Id, "petr.mmind", out var extracted, out var updatedSrc);
            extracted.Validate();
            updatedSrc.Validate();
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }
    }

    public static void RunUiAndScreenshots(string? shotDir)
    {
        string root = Path.Combine(Path.GetTempPath(), "rh-mm0100-ui-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            using var form = new Form { Size = new Size(1320, 840), StartPosition = FormStartPosition.Manual, Location = new Point(40, 40) };
            using var ws = new Workspace(root);
            ws.Theme(false);
            form.Controls.Add(ws);
            form.Show();
            form.Refresh();
            Application.DoEvents();

            // 1. Rodokmen (Light) s portrétem + vybraný uzel ukazující sekci inspektoru "Rodokmen (osoba)"
            var fam = MapTemplates.FamilyTree();
            fam = fam.Change([fam.RootId], n => n with { Picture = Picture.Load(SamplePortraitSvg), HasPicture = true });
            ws.LoadMap(fam, null, false);
            ws.SelectNodes(fam.RootId);
            Application.DoEvents();

            if (shotDir != null)
            {
                Directory.CreateDirectory(shotDir);
                CaptureForm(form, Path.Combine(shotDir, "0100-family-light.png"));
            }

            // Otestovat akci AddPartnerToSelected & UnlinkPartnerFromSelected z Workspace
            int countBefore = ws.Document.Nodes.Length;
            var gen2 = ws.Document.Nodes.First(n => n.Text == "Lukáš Novák");
            ws.SelectNodes(gen2.Id);
            ws.AddPartnerToSelected();
            Application.DoEvents();
            Require(ws.Document.Nodes.Length == countBefore + 1, "Workspace.AddPartnerToSelected did not add partner");
            ws.UnlinkPartnerFromSelected();
            Application.DoEvents();
            Require(ws.Document.Nodes.All(n => n.PartnerId != gen2.Id), "Workspace.UnlinkPartnerFromSelected did not unlink partner");

            // 2. Vennův diagram (Light) + prázdný výběr ukazující galerii 17 struktur v inspektoru
            var venn = MapTemplates.VennDiagram();
            ws.LoadMap(venn, null, false);
            ws.SelectNodes();
            Application.DoEvents();
            if (shotDir != null)
                CaptureForm(form, Path.Combine(shotDir, "0100-venn-light.png"));

            // 3. Soustředné kruhy (Light)
            var conc = MapTemplates.ConcentricCircles();
            ws.LoadMap(conc, null, false);
            ws.SelectNodes();
            Application.DoEvents();
            if (shotDir != null)
                CaptureForm(form, Path.Combine(shotDir, "0100-concentric-light.png"));

            // 4. Koláčový graf (Light) + vybraná výseč ukazující sekci inspektoru "Výseč koláčového grafu"
            var pie = MapTemplates.PieChart();
            ws.LoadMap(pie, null, false);
            var firstSlice = pie.Nodes.First(n => n.ParentId == pie.RootId);
            ws.SelectNodes(firstSlice.Id);
            Application.DoEvents();
            if (shotDir != null)
                CaptureForm(form, Path.Combine(shotDir, "0100-pie-light.png"));

            // Tmavý motiv pro všechny 4 nové struktury
            ws.Theme(true);

            var darkVenn = MapTheme.Midnight.Apply(MapTemplates.VennDiagram());
            ws.LoadMap(darkVenn, null, false);
            ws.SelectNodes();
            Application.DoEvents();
            if (shotDir != null)
                CaptureForm(form, Path.Combine(shotDir, "0100-venn-dark.png"));

            var darkPie = MapTheme.Midnight.Apply(MapTemplates.PieChart());
            ws.LoadMap(darkPie, null, false);
            var darkSlice = darkPie.Nodes.First(n => n.ParentId == darkPie.RootId);
            ws.SelectNodes(darkSlice.Id);
            Application.DoEvents();
            if (shotDir != null)
                CaptureForm(form, Path.Combine(shotDir, "0100-pie-dark.png"));

            var darkFam = MapTheme.Midnight.Apply(MapTemplates.FamilyTree());
            darkFam = darkFam.Change([darkFam.RootId], n => n with { Picture = Picture.Load(SamplePortraitSvg), HasPicture = true });
            ws.LoadMap(darkFam, null, false);
            ws.SelectNodes(darkFam.RootId);
            Application.DoEvents();
            if (shotDir != null)
                CaptureForm(form, Path.Combine(shotDir, "0100-family-dark.png"));

            var darkConc = MapTheme.Midnight.Apply(MapTemplates.ConcentricCircles());
            ws.LoadMap(darkConc, null, false);
            ws.SelectNodes();
            Application.DoEvents();
            if (shotDir != null)
                CaptureForm(form, Path.Combine(shotDir, "0100-concentric-dark.png"));
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }
    }

    private static void CaptureForm(Form form, string path)
    {
        form.Refresh();
        Application.DoEvents();
        using var bmp = new Bitmap(form.Width, form.Height, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            nint hdc = g.GetHdc();
            try { PrintWindow(form.Handle, hdc, 2); }
            finally { g.ReleaseHdc(hdc); }
        }
        bmp.Save(path, ImageFormat.Png);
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
                byte[] bytes = Encoding.UTF8.GetBytes(edit(r.ReadToEnd()));
                d.Write(bytes);
            }
            else s.CopyTo(d);
        }
    }
}
