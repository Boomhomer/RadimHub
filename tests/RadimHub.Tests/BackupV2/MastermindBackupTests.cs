using System.Drawing.Imaging;
using RadimHub.Backup;
using RadimHub.Backup.V2;
using RadimHub.Contracts;
using RadimHub.Core;
using RadimHub.Mastermind;
using RadimHub.Restore;
using RadimHub.Shell;
using RadimHub.Shell.BackupV2;
using RadimHub.Shell.UI;

internal static partial class BackupLab
{
    internal static void MastermindRoundTrip(string folder)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        string root = Path.Combine(Path.GetFullPath(folder), Guid.NewGuid().ToString("N"));
        var source = new LiveRoot(Path.Combine(root, "source"));
        var destination = new LiveRoot(Path.Combine(root, "destination"));
        var sourceStore = new ManagedMaps(source.Paths.ModuleDirectory(MastermindModule.Id));
        var destinationStore = new ManagedMaps(destination.Paths.ModuleDirectory(MastermindModule.Id));
        string[] selection = [MastermindModule.Id];
        string archive;
        GraphicObject[] expectedGraphics = [];
        byte[] expectedPng = [], expectedJpeg = [];
        using (var sourceShell = new LiveShell(source))
        {
            var v2 = sourceShell.V2;
            Require(v2.Engine.Registry.DefaultSelection.Contains(MastermindModule.Id), "registrace Mastermindu");
            var blank = v2.InspectSelection(selection);
            Require(Pumped(() => v2.Publish(blank, true, null)).State == V2PublicationState.Verified
                && sourceStore.ReadLibrary().Maps.Length == 0, "prázdný profil");

            var localLink = Path.Combine(root, "odkaz.txt");
            File.WriteAllText(localLink, "odkazovaný soubor");
            var separate = Path.Combine(root, "mimo.mmind");
            MapFile.Write(separate, MastermindTests.Sample(22), null);
            var temp = Path.Combine(sourceStore.Parent, "nebude-v-zaloze.tmp");
            File.WriteAllText(temp, "technická položka");
            var small = MastermindTests.Sample(24);
            var ids = small.Nodes.Skip(1).Take(3).Select(n => n.Id).ToArray();
            using var png = new MemoryStream();
            using var jpeg = new MemoryStream();
            using (var bitmap = new Bitmap(96, 48))
            {
                using (var gfx = Graphics.FromImage(bitmap)) gfx.Clear(Color.SteelBlue);
                bitmap.SetPixel(0, 0, Color.Gold);
                bitmap.Save(png, ImageFormat.Png);
                bitmap.Save(jpeg, ImageFormat.Jpeg);
            }
            var pngBytes = png.ToArray();
            var jpegBytes = jpeg.ToArray();
            expectedPng = pngBytes;
            expectedJpeg = jpegBytes;
            var decorated = small.Change(ids, n => n with { HasPicture = true,
                Picture = Picture.Load(n.Id == ids[2] ? jpegBytes : pngBytes), Link = localLink, Note = "Obnovený obrázek" })
                .ToggleRelation(ids[0], ids[2]);
            var members = small.Nodes.Where(n => n.ParentId == small.Nodes[1].Id).Take(2).Select(n => n.Id).ToArray();
            expectedGraphics = [new(Guid.NewGuid(), GraphicKind.Boundary, members) { Text = "Hranice" },
                new(Guid.NewGuid(), GraphicKind.Summary, members) { Text = "Souhrn" },
                new(Guid.NewGuid(), GraphicKind.Callout, [ids[0]]) { Text = "Poznámka" }];
            decorated = decorated with { Graphics = expectedGraphics,
                Relations = decorated.Relations.Select(r => r with { Label = "Vztah", Stroke = Stroke.Dotted }).ToArray() };
            small = MapTheme.Forest.Apply(decorated).AddSheet("Rozpočet").OpenSheet(small.SheetId);
            var large = MastermindTests.Sample(200);
            var smallPath = Path.Combine(sourceStore.Folder, "Plan.mmind");
            var largePath = Path.Combine(sourceStore.Folder, "Velka-mapa.mmind");
            MapFile.Write(smallPath, small, null, staging: sourceStore.Parent);
            MapFile.Write(largePath, large, null, staging: sourceStore.Parent);
            Require(new FileInfo(smallPath).Length < 10_000_000 && new FileInfo(largePath).Length < 10_000_000,
                "rozpočet velikosti map");
            var library = sourceStore.ReadLibrary().Remember("Plan.mmind").Remember("Velka-mapa.mmind").Remember(separate);
            sourceStore.WriteLibrary(library.Change(library.Maps[0] with { Group = "projekty", Favorite = true })
                with { Themes = [new("Vlastní motiv", MapTheme.Night)] });

            archive = v2.InspectSelection([MastermindModule.Id, BackupComponentIds.Shell]).File;
            var published = Pumped(() => v2.Publish(v2.InspectSelection([MastermindModule.Id, BackupComponentIds.Shell]), true, null));
            Require(published.State == V2PublicationState.Verified && File.Exists(archive), "publikovaná záloha");
            using (var zip = System.IO.Compression.ZipFile.OpenRead(archive))
            {
                using var input = zip.GetEntry("manifest.json")!.Open();
                using var manifest = System.Text.Json.JsonDocument.Parse(input);
                var idsInArchive = manifest.RootElement.GetProperty("components").EnumerateArray()
                    .Single(c => c.GetProperty("id").GetString() == MastermindModule.Id).GetProperty("files")
                    .EnumerateArray().Select(e => e.GetProperty("id").GetString()).ToArray();
                Require(idsInArchive.ToHashSet().SetEquals(["library", "m-Plan", "m-Velka-mapa"]), "pouze spravované soubory");
            }
            File.Delete(largePath);
            void RejectCapture(string expected)
            {
                using var buffer = new MemoryStream();
                var failure = Fails(() => Pumped(() => v2.Engine.WriteV2CandidateAsync(buffer, selection, CancellationToken.None)));
                Require(failure is BackupExportException { InnerException: { } inner } && inner.Message.Contains(expected),
                    $"požadované odmítnutí: {expected} · {failure}");
                var review = v2.InspectSelection(selection);
                Require(Pumped(() => v2.Publish(review, true, null)).State == V2PublicationState.Failed
                    && !File.Exists(review.File), "nepublikuje se neúplná záloha");
            }
            RejectCapture("chybí");
            File.WriteAllText(largePath, "poškozený dokument");
            RejectCapture("Central Directory");
            MapFile.Write(largePath, large, MapFile.Revision(largePath), staging: sourceStore.Parent);
            Require(File.Exists(separate) && File.Exists(localLink) && File.Exists(temp), "externí data a dočasný soubor nedotčeny");
        }
        Console.WriteLine($"Záloha a odmítnutí poškozených dat: {watch.Elapsed.TotalSeconds:F1} s");

        Seed(destination, "Ponechat Calendar", HubTheme.Dark);
        var notesBefore = File.ReadAllBytes(destination.Calendar);
        var settingsBefore = File.ReadAllBytes(destination.Settings);
        using (var targetShell = new LiveShell(destination))
        {
            var v2 = targetShell.V2;
            var bad = Path.Combine(root, "poskozeny.rhbackup");
            File.WriteAllBytes(bad, [1, 2, 3]);
            V2PublicationState? badState = null;
            var badError = Fails(() => badState = Pumped(() => v2.ImportAsync(bad, CancellationToken.None)).State);
            Require(badError is not null || badState == V2PublicationState.Failed, "poškozený archiv odmítnut");
            var imported = Pumped(() => v2.ImportAsync(archive, CancellationToken.None));
            Require(imported is { State: V2PublicationState.Verified, Receipt.FileName: not null }, "import do druhého profilu");
            var archived = Path.Combine(v2.Archives, imported.Receipt?.FileName
                ?? throw new InvalidOperationException("Import nevrátil název archivu."));
            var inspection = Pumped(() => v2.Verify(archived, CancellationToken.None));
            Require(inspection.Components.Any(c => c.Id == MastermindModule.Id), "ověřený archiv obsahuje Mastermind");
            var plan = Pumped(() => v2.Preview(archived, selection, RestoreMode.Replace, false, []));
            try
            {
                var result = Ui(() => v2.ApplyAsync(plan, plan.ConfirmationHash, CancellationToken.None));
                Require(result.Transaction.Outcome == RestoreOutcome.Committed, "selektivní obnova");
                Require(Ui(() => v2.RestartAsync()) && targetShell.Composition.RestartRequested, "řízený restart po obnově");
            }
            finally { Pumped(async () => { await plan.DisposeAsync(); return true; }); }
        }
        Require(File.ReadAllBytes(destination.Calendar).SequenceEqual(notesBefore)
            && File.ReadAllBytes(destination.Settings).SequenceEqual(settingsBefore), "ostatní moduly zůstaly po obnově beze změny");

        using (var successor = new LiveShell(destination))
        {
            var library = destinationStore.ReadLibrary();
            var entry = library.Maps.Single(m => m.Path == "Plan.mmind");
            Require(entry is { Favorite: true, Group: "projekty" } && library.Themes.Single().Theme == MapTheme.Night,
                "zachovaná metadata a vlastní motiv");
            var map = MapFile.Read(destinationStore.Resolve(entry.Path), out _).Map;
            var larger = MapFile.Read(destinationStore.Resolve("Velka-mapa.mmind"), out _).Map;
            Require(map.Sheets.Count() == 2 && map.Relations.Length == 1 && map.Theme == MapTheme.Forest &&
                map.Find("Obnovený obrázek").Count() == 3 && map.Nodes.Count(n => n.Picture != null) == 3 && larger.Nodes.Length == 200,
                "obnovené mapy mají listy, vztahy a obrázky");
            Require(map.Relations[0].Label == "Vztah" && map.Relations[0].Stroke == Stroke.Dotted &&
                map.Graphics.Length == expectedGraphics.Length && expectedGraphics.All(g => map.Graphics.Any(actual =>
                    actual.Id == g.Id && actual.Kind == g.Kind && actual.Text == g.Text && actual.Style == g.Style
                    && actual.Members.SequenceEqual(g.Members))), "obnovené grafické objekty a styl vztahu");
            Require(map.Nodes.Count(n => n.Picture != null && n.Picture.Bytes.SequenceEqual(expectedPng)) == 2 &&
                map.Nodes.Count(n => n.Picture != null && n.Picture.Bytes.SequenceEqual(expectedJpeg)) == 1,
                "obnovené původní bajty obrázků");
            successor.Form.OpenModule(MastermindModule.Id);
            successor.Form.Size = new(1440, 900);
            Application.DoEvents();
            Require(successor.Form.ActiveModuleId == MastermindModule.Id && successor.Form.Text.Length > 0,
                "otevření editoru po obnově");
            Require(destinationStore.Resolve(entry.Path).StartsWith(destinationStore.Folder, StringComparison.OrdinalIgnoreCase),
                "přenosný odkaz se váže na cílový profil");
            static IEnumerable<Control> Children(Control parent) => parent.Controls.Cast<Control>()
                .SelectMany(c => Children(c).Prepend(c));
            var workspace = Children(successor.Form).OfType<Workspace>().Single();
            workspace.BeginInvoke(() =>
            {
                var dialog = Application.OpenForms.Cast<Form>().Single(f => f.Text == "Knihovna map");
                Children(dialog).OfType<TextBox>().Single().Text = "Plan";
                ((Button)dialog.AcceptButton!).PerformClick();
            });
            Children(workspace).OfType<Button>().Single(b => b.Text == "Správa knihovny…").PerformClick();
            Require(workspace.Document.DocumentId == map.DocumentId && workspace.Document.Find("Obnovený obrázek").Count() == 3,
                "obnovená mapa se otevřela z knihovny v editoru");
        }
        Console.WriteLine($"Obnova do jiného profilu a kontrola: {watch.Elapsed.TotalSeconds:F1} s celkem");
    }
}
