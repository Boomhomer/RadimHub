using System.IO.Compression;
using System.Text.Json;
using RadimHub.Archivist;
using RadimHub.Backup;
using RadimHub.Backup.V2;
using RadimHub.Contracts;
using RadimHub.Core;
using RadimHub.Integration;
using RadimHub.Modules.Archivist;
using RadimHub.Modules.Archivist.UI;
using RadimHub.Restore;
using RadimHub.Shell;
using RadimHub.Shell.BackupV2;
using RadimHub.Shell.UI;

/// <summary>AR-07A: Archivist in the production composition of Backup V2. Only synthetic data below the given folder; nothing here reads the profile of the user.</summary>
internal static partial class BackupLab
{
    private static readonly string[] OnlyArchivist = [ArchivistModule.Id];

    private static string ArchivistFixture(string name)
    {
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder != null; folder = folder.Parent)
            if (Path.Combine(folder.FullName, "migration", "archivist", "fixtures", name) is var path && File.Exists(path)) return path;
        throw new FileNotFoundException(name);
    }

    private static OpenCatalog ArchivistImport(CatalogStore store, string source, string name)
    {
        var plan = ImportPlan.Create(CatalogFolder.ReadSource(source));
        return store.Import(source, plan, plan.Id, name);
    }

    private static Dictionary<string, string> ArchivistFiles(CatalogStore store) =>
        Directory.GetFiles(store.Root).ToDictionary(p => Path.GetFileName(p), p => StrictJson.Sha256(File.ReadAllBytes(p)), StringComparer.Ordinal);
    private static bool SameFiles(Dictionary<string, string> a, Dictionary<string, string> b) => a.Count == b.Count && a.All(x => b.GetValueOrDefault(x.Key) == x.Value);

    private static string Tree(string folder) => !Directory.Exists(folder) ? "" : string.Join('\n', Directory.GetFiles(folder, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal).Select(p => Path.GetRelativePath(folder, p) + " " + StrictJson.Sha256(File.ReadAllBytes(p))));

    private static ArchivedCatalogs? Identity(string archive) => Pumped(() => ArchivedCatalogs.ReadAsync(archive));

    private static string Published(LiveShell shell, params string[] ids)
    {
        var review = shell.V2.InspectSelection(ids);
        var result = Pumped(() => shell.V2.Publish(review, true, null));
        Require(result.State == V2PublicationState.Verified && File.Exists(review.File), "publikovaná záloha " + result.State);
        return review.File;
    }

    private static string Imported(LiveShell shell, string archive)
    {
        var copy = Pumped(() => shell.V2.ImportAsync(archive, CancellationToken.None));
        Require(copy is { State: V2PublicationState.Verified, Receipt.FileName: not null }, "import zálohy " + copy.State);
        string file = Path.Combine(shell.V2.Archives, copy.Receipt!.FileName!);
        Pumped(() => shell.V2.Verify(file, CancellationToken.None));
        return file;
    }

    private static void Restored(LiveShell shell, string archive, Action<V2RestorePreview>? inspect = null, params string[] ids)
    {
        var plan = Pumped(() => shell.V2.Preview(archive, ids.Length == 0 ? OnlyArchivist : ids, RestoreMode.Replace, false, []));
        try
        {
            inspect?.Invoke(plan);
            var result = Ui(() => shell.V2.ApplyAsync(plan, plan.ConfirmationHash, CancellationToken.None));
            Require(result.Transaction.Outcome == RestoreOutcome.Committed, "obnova " + result.Transaction.Outcome);
            Require(Ui(() => shell.V2.RestartAsync()) && shell.Composition.RestartRequested, "restart po obnově");
        }
        finally { Pumped(async () => { await plan.DisposeAsync(); return true; }); }
    }

    internal static void ArchivistRoundTrip(string folder)
    {
        string root = Path.Combine(Path.GetFullPath(folder), Guid.NewGuid().ToString("N"));
        var source = new LiveRoot(Path.Combine(root, "source"));
        var destination = new LiveRoot(Path.Combine(root, "destination"));
        string module = source.Paths.ModuleDirectory(ArchivistModule.Id), targetModule = destination.Paths.ModuleDirectory(ArchivistModule.Id);
        CatalogStore store = new(module), target = new(targetModule);
        string media = Path.Combine(root, "originály – žluťoučký kůň");
        Directory.CreateDirectory(media);
        File.WriteAllText(Path.Combine(media, "P000001_front.jpg"), "synthetic original");
        string originals = Tree(media), archive, edited, old;
        Dictionary<string, string> expected;
        ArchivedCatalogs identity;
        string[] ids;
        using (var shell = new LiveShell(source))
        {
            var v2 = shell.V2;
            Require(v2.Engine.Registry.DefaultSelection.Contains(ArchivistModule.Id) && v2.Engine.Registry.DefaultSelection.Count == 13, "registrace Archivistu");
            Require(v2.Engine.Registry.DefaultSelection.Select(V2Page.Caption).SequenceEqual(["Nastavení RadimNexusu", "Pathfinder", "Prism", "Synapse", "Calendar", "Memoir", "Memoir – obrázky a soubory", "Mastermind", "Singularity", "Heritage", "Scribe", "Cookbook", "Harvester"]) &&
                v2.Engine.Registry.DefaultSelection.All(i => V2Page.Describe(i) != "rozsah nedoložen"), "názvy komponent: " + string.Join(", ", v2.Engine.Registry.DefaultSelection.Select(V2Page.Caption)));
            Step("prázdný profil");
            Require(Identity(Published(shell, ArchivistModule.Id)) is { Snapshot.CatalogIds.Count: 0 } empty && empty.Snapshot.Files.Single().Id == "index", "prázdný profil");
            old = Published(shell, [.. v2.Engine.Registry.DefaultSelection.Where(i => i is not (ArchivistModule.Id or BackupComponentIds.XmlFeedExplorer))]);
            Require(Identity(old) == null, "záloha bez Archivistu není záloha s prázdným Archivistem");

            Step("obsah zálohy");
            var one = ArchivistImport(store, ArchivistFixture("edge-cases.json"), "Příbor – pohlednice");
            one = store.Commit(one, c =>
            {
                c.Root["budoucnost"] = new System.Text.Json.Nodes.JsonObject { ["neznámé"] = 1 };
                c.SetPrintSettings(LabelSettings.Default with { OffsetX = 7.5 });
                c.SetPrinted([c.Items.First().Id], true, DateTimeOffset.UnixEpoch);
                c.AddPlace("Frýdlant", "Friedland", [], DateTimeOffset.UnixEpoch, "CZ"); // Heritage 1.2.0 RV-07B: the country of a place
            });
            var two = store.CreateEmpty("Druhý katalog");
            store.Commit(two, c => { var draft = RecordDraft.New(); draft.SetText("title", "Vlastní záznam"); c.Add(draft, DateTimeOffset.UnixEpoch); });
            store.Gallery = new(120, CatalogSort.NewestFirst, true);
            store.SetMediaFolder(one.Name, media);
            Directory.CreateDirectory(Path.Combine(store.ThumbnailFolder, "ab"));
            File.WriteAllText(Path.Combine(store.ThumbnailFolder, "ab", "x.jpg"), "náhled");
            File.WriteAllText(Path.Combine(module, "managed", "rozepsane.tmp"), "nedokončeno");
            expected = ArchivistFiles(store);
            ids = [one.Id, two.Id];
            archive = Published(shell, ArchivistModule.Id, BackupComponentIds.Shell);
            Require(SameFiles(expected, ArchivistFiles(store)), "záloha nic nezměnila");
            using (var zip = ZipFile.OpenRead(archive))
            {
                using var input = zip.GetEntry("manifest.json")!.Open();
                using var manifest = JsonDocument.Parse(input);
                var component = manifest.RootElement.GetProperty("components").EnumerateArray().Single(c => c.GetProperty("id").GetString() == ArchivistModule.Id);
                var names = component.GetProperty("files").EnumerateArray().Select(e => e.GetProperty("id").GetString()!).ToHashSet();
                Require(names.SetEquals(["index", "preferences", $"c-{ids[0]}-catalog", $"c-{ids[0]}-source", $"c-{ids[0]}-report", $"c-{ids[1]}-catalog"]), "soubory komponenty: " + string.Join(' ', names));
                foreach (var entry in zip.Entries)
                {
                    using var reader = new StreamReader(entry.Open());
                    string text = reader.ReadToEnd();
                    Require(!text.Contains("žluťoučký kůň", StringComparison.Ordinal) && !text.Contains("synthetic original", StringComparison.Ordinal) && !text.Contains("nedokončeno", StringComparison.Ordinal) && !text.Contains("mediaFolders", StringComparison.Ordinal), "do zálohy patří jen katalogy: " + entry.FullName);
                }
            }

            Step("otisk");
            var live = Pumped(() => Task.FromResult(CatalogSnapshot.OfStore(module)));
            identity = Identity(archive)!;
            Require(identity.Snapshot.Fingerprint == live.Fingerprint && identity.ComponentId == "Archivist" && identity.Snapshot.CatalogIds.ToHashSet().SetEquals(ids) && identity.BackupId != Guid.Empty, "otisk zálohy a živého katalogu");
            string renamed = Path.Combine(root, "jiný název.zip");
            File.Copy(archive, renamed);
            var moved = Identity(renamed)!;
            Require((moved.BackupId, moved.Snapshot.Fingerprint) == (identity.BackupId, identity.Snapshot.Fingerprint), "identita nezávisí na názvu ani umístění");
            string twin = Published(shell, ArchivistModule.Id);
            Require(Identity(twin) is { } same && same.Snapshot.Fingerprint == live.Fingerprint && same.BackupId != identity.BackupId, "stejný obsah má stejný otisk i v jiné záloze");

            Step("odmítnuté zálohy");
            void Rejected(string reason, Action damage, Action repair)
            {
                damage();
                var review = v2.InspectSelection([ArchivistModule.Id, BackupComponentIds.Shell]);
                var result = Pumped(() => v2.Publish(review, true, null));
                Require(result.State == V2PublicationState.Failed && !File.Exists(review.File) && ArchivistTransfer.Refusal(module)!.Contains(reason, StringComparison.Ordinal), $"neúplná záloha nevznikne: {reason}, {result.State}");
                repair();
            }
            string file = one.Place.At(CatalogFolder.CatalogName), journal = one.Place.Beside(ImageRenameEngine.JournalFileName);
            byte[] good = File.ReadAllBytes(file);
            Rejected("„Příbor – pohlednice“", () => File.WriteAllBytes(file, good[..^9]), () => File.WriteAllBytes(file, good));
            Rejected("nedokončené přejmenování", () => File.WriteAllText(journal, "{}"), () => File.Delete(journal));
            using (var cancel = new CancellationTokenSource())
            {
                cancel.Cancel();
                var review = v2.InspectSelection(OnlyArchivist);
                V2PublicationState? state = null;
                var error = Fails(() => state = Pumped(() => v2.Publish(review, true, null, cancel.Token)).State);
                Require((error is OperationCanceledException || state == V2PublicationState.Cancelled) && !File.Exists(review.File), "zrušená záloha nic nenechá");
            }

            Step("stránka Ruční záloha");
            var page = shell.Pages.Select(p => p.Page).OfType<ManualPage>().Single();
            using (var host = new Form { StartPosition = FormStartPosition.Manual, Location = new(-4000, 20), Size = new(1000, 800) })
            {
                host.Controls.Add(page);
                host.Show();
                Label Named(string name) => LiveTree(page).OfType<Label>().Single(l => l.Name == name);
                foreach (var box in LiveTree(page).OfType<CheckBox>().Where(b => b.Tag is string)) box.Checked = (string)box.Tag! == ArchivistModule.Id;
                Require(Named("selection").Text.Contains("Původní obrázky v záloze nejsou", StringComparison.Ordinal), "upozornění na obrázky");
                File.WriteAllBytes(file, good[..^9]);
                Ui(async () => { await page.Export(); return true; });
                Require(Named("publication").Text is var refused && refused.StartsWith("Záloha nevznikla. Katalog Heritage „Příbor – pohlednice“", StringComparison.Ordinal), "důvod je vidět: " + Named("publication").Text);
                File.WriteAllBytes(file, good);
                Ui(async () => { await page.Export(); return true; });
                Require(Named("publication").Text.StartsWith("Záloha vytvořena", StringComparison.Ordinal), "po opravě: " + Named("publication").Text);
                host.Controls.Remove(page);
            }

            Step("záloha během ukládání");
            bool stop = false;
            Exception? failed = null;
            int saves = 0;
            var writer = new Thread(() =>
            {
                try { var open = store.Open("Druhý katalog"); while (!Volatile.Read(ref stop)) { open = store.Commit(open, c => c.Items.First().Set("title", "stav " + ++saves)); Thread.Sleep(20); } }
                catch (Exception error) { failed = error; }
            });
            writer.Start();
            string busy = Published(shell, ArchivistModule.Id), later = Published(shell, ArchivistModule.Id);
            Volatile.Write(ref stop, true);
            writer.Join();
            Require(failed == null && saves > 1 && Identity(busy)!.Snapshot.Fingerprint != identity.Snapshot.Fingerprint, $"ukládání během zálohy: {saves} {failed}");
            store.Commit(store.Open(one.Name), c => c.Items.First().Set("title", "Novější stav"));
            edited = Published(shell, ArchivistModule.Id);
            Require(Identity(edited)!.Snapshot.Fingerprint != Identity(later)!.Snapshot.Fingerprint, "změna mění otisk");
        }

        Step("poškozené archivy");
        byte[] bytes = File.ReadAllBytes(archive);
        string bad = Path.Combine(root, "poskozeny.rhbackup");
        for (int part = 1; part < 8; part++)
        {
            byte[] broken = [.. bytes];
            broken[(int)((long)broken.Length * part / 8)] ^= 0x55;
            File.WriteAllBytes(bad, broken);
            Require(Fails(() => Identity(bad)) is InvalidDataException, "poškozený bajt " + part);
        }
        File.WriteAllBytes(bad, bytes[..(bytes.Length / 2)]);
        Require(Fails(() => Identity(bad)) is InvalidDataException, "zkrácený archiv");

        Step("obnova do jiného profilu");
        Seed(destination, "Ponechat Calendar", HubTheme.Dark);
        string local = target.CreateEmpty("Místní").Id;
        target.SetMediaFolder("Místní", media);
        string backups = Path.Combine(root, "zálohy médií");
        Require(target.SetMediaBackup(new(MediaBackupMode.CatalogOnly, backups)), "místní volba");
        string workspace = Path.Combine(targetModule, "workspace.json");
        byte[] notes = File.ReadAllBytes(destination.Calendar), settings = File.ReadAllBytes(destination.Settings), mine = File.ReadAllBytes(workspace);
        string untouched = Tree(target.Root);
        using (var shell = new LiveShell(destination))
        {
            var v2 = shell.V2;
            V2PublicationState? state = null;
            var refused = Fails(() => state = Pumped(() => v2.ImportAsync(bad, CancellationToken.None)).State);
            Require(refused != null || state == V2PublicationState.Failed, "poškozený archiv nejde importovat");
            string imported = Imported(shell, archive);
            Require(Identity(imported) is { } copy && copy.BackupId == identity.BackupId && copy.Snapshot.Fingerprint == identity.Snapshot.Fingerprint, "identita po importu");
            Require(Fails(() => Pumped(() => v2.Preview(imported, OnlyArchivist, RestoreMode.Merge, false, []))) is InvalidDataException, "sloučení není nabízeno");
            // A preview says what happens to whole catalogues and leaving it changes nothing.
            var given = Pumped(() => v2.Preview(imported, OnlyArchivist, RestoreMode.Replace, false, []));
            Pumped(async () => { await given.DisposeAsync(); return true; });
            Require(Tree(target.Root) == untouched, "opuštěný náhled nic nemění");
            Restored(shell, imported, plan =>
            {
                var changes = plan.Disk.Single().Changes;
                Require(changes.Count == 3 && changes.Single(c => c.Kind == RestoreChangeKind.Removed) is { BeforeName: "Místní" } gone && gone.ItemId == Guid.ParseExact(local, "N")
                    && changes.Where(c => c.Kind == RestoreChangeKind.Added).Select(c => c.AfterName!).ToHashSet().SetEquals(["Příbor – pohlednice", "Druhý katalog"]), "náhled změn: " + string.Join(", ", changes));
            });
        }
        void Kept(string when)
        {
            Require(File.ReadAllBytes(destination.Calendar).SequenceEqual(notes) && File.ReadAllBytes(destination.Settings).SequenceEqual(settings), when + ": ostatní moduly beze změny");
            Require(File.ReadAllBytes(workspace).SequenceEqual(mine) && target.MediaBackup == new MediaBackupSettings(MediaBackupMode.CatalogOnly, backups) && !Directory.Exists(backups), when + ": místní cesty a režim beze změny");
            Require(Tree(media) == originals, when + ": originály beze změny");
        }
        Kept("po obnově");
        Require(SameFiles(expected, ArchivistFiles(target)), "přesná shoda obnovených katalogů");
        Require(Directory.GetFiles(target.Root).Select(File.ReadAllText).Any(t => System.Text.RegularExpressions.Regex.IsMatch(t, @"""countryCode"":\s*""CZ""")), "země místa po obnově (RV-07B)");
        Require(CatalogSnapshot.OfStore(targetModule).Fingerprint == identity.Snapshot.Fingerprint, "otisk obnoveného profilu");
        Require(target.Names().Count == 2 && target.Open("Příbor – pohlednice").Id == ids[0] && target.MediaFolder("Příbor – pohlednice") == null && target.Gallery == new GalleryPreferences(120, CatalogSort.NewestFirst, true), "identita, vzhled a nenastavená složka médií");
        mine = File.ReadAllBytes(workspace); // opening a catalogue notes it as the last one

        using (var shell = new LiveShell(destination))
        {
            Step("restart a práce po obnově");
            shell.Form.OpenModule(ArchivistModule.Id);
            var view = LiveTree(shell.Form).OfType<ArchivistWorkspace>().Single();
            Ui(async () => { while (view.Busy || view.Catalog == null) await Task.Delay(10); return true; });
            Require(view.Catalog is { Name: "Příbor – pohlednice" }, "otevřený obnovený katalog");
            Require(target.Commit(target.Open("Druhý katalog"), c => c.Items.First().Set("title", "po obnově")).Catalog.Items.First().Title == "po obnově", "katalog jde dál upravovat");
            view.Dispose();
        }
        // A repair of a damaged store; a failure in the middle returns the original.
        Step("obnova poškozeného úložiště a návrat po chybě");
        File.WriteAllText(Path.Combine(target.Root, CatalogSet.IndexName), "{");
        mine = File.ReadAllBytes(workspace);
        settings = File.ReadAllBytes(destination.Settings); // the Shell noted its window when it was closed by the user
        string damaged = Tree(target.Root);
        using (var shell = new LiveShell(destination))
        {
            string imported = Imported(shell, edited);
            var coordinator = (RestoreCoordinator)typeof(RecoveryLifecycle).GetField("_restore", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(shell.Composition.Lifecycle)!;
            coordinator.Checkpoint = (point, _) => { if (point == RestorePoint.AfterApply) throw new IOException("simulated"); };
            var plan = Pumped(() => shell.V2.Preview(imported, OnlyArchivist, RestoreMode.Replace, false, []));
            RestoreOutcome? outcome = null;
            var error = Fails(() => outcome = Ui(() => shell.V2.ApplyAsync(plan, plan.ConfirmationHash, CancellationToken.None)).Transaction.Outcome);
            Pumped(async () => { await plan.DisposeAsync(); return true; });
            coordinator.Checkpoint = null;
            Require(outcome == RestoreOutcome.RolledBack && Tree(target.Root) == damaged, $"návrat po chybě: {outcome} {error}");
            Restored(shell, imported);
        }
        Kept("po opravě");
        Require(target.Problem == null && CatalogSnapshot.OfStore(targetModule).Fingerprint == Identity(edited)!.Snapshot.Fingerprint, "oprava obnovou");

        Step("starší záloha bez Archivistu");
        untouched = Tree(target.Root);
        using (var shell = new LiveShell(destination))
        {
            string imported = Imported(shell, old);
            Require(Fails(() => { var plan = Pumped(() => shell.V2.Preview(imported, OnlyArchivist, RestoreMode.Replace, false, [])); Pumped(async () => { await plan.DisposeAsync(); return true; }); }) != null, "Archivist nejde obnovit ze zálohy, ve které není");
            Restored(shell, imported, null, BackupComponentIds.Shell);
        }
        Require(Tree(target.Root) == untouched && File.ReadAllBytes(workspace).SequenceEqual(mine) && Tree(media) == originals, "obnova jiného modulu se Archivistu nedotkla");
        ArchivistRenames(root, archive);
    }

    /// <summary>Time and size for a catalogue of the given number of records, together with the evidence of its import.</summary>
    internal static void ArchivistVolume(string folder, int records)
    {
        string root = Path.Combine(Path.GetFullPath(folder), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        string file = Path.Combine(root, "v.json");
        var template = JsonDocument.Parse(File.ReadAllBytes(ArchivistFixture("typical.json"))).RootElement;
        var samples = template.GetProperty("postcards").EnumerateArray().Select(p => p.GetRawText()).ToArray();
        var all = new System.Text.StringBuilder();
        for (int i = 0; i < records; i++)
        {
            var node = System.Text.Json.Nodes.JsonNode.Parse(samples[i % samples.Length])!.AsObject();
            node["id"] = $"P{i + 1:D6}";
            node["notes"] = $"Syntetická poznámka k záznamu {i + 1}. " + new string((char)('a' + i % 26), 200);
            foreach (string link in (string[])["frontImage", "backImage", "frontImagePath", "backImagePath"]) node.Remove(link);
            all.Append(all.Length == 0 ? "" : ",").Append(node.ToJsonString());
        }
        File.WriteAllText(file, "{\"postcards\":[" + all + "],\"collections\":[]}");
        var source = new LiveRoot(Path.Combine(root, "source"));
        var destination = new LiveRoot(Path.Combine(root, "destination"));
        var store = new CatalogStore(source.Paths.ModuleDirectory(ArchivistModule.Id));
        var open = ArchivistImport(store, file, "Velký");
        Require(open.Catalog.Records.Count == records, "počet záznamů");
        long live = Directory.GetFiles(store.Root).Sum(f => new FileInfo(f).Length);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        string fingerprint = CatalogSnapshot.OfStore(store.ModuleDirectory).Fingerprint;
        double print = Lap();
        string archive;
        using (var shell = new LiveShell(source)) { Lap(); archive = Published(shell, ArchivistModule.Id); }
        double backup = Lap();
        Require(Identity(archive)!.Snapshot.Fingerprint == fingerprint, "otisk");
        double read = Lap(), preview = 0, apply = 0;
        using (var shell = new LiveShell(destination))
        {
            string imported = Imported(shell, archive);
            Lap();
            Restored(shell, imported, _ => preview = Lap());
            apply = Lap();
        }
        Require(CatalogSnapshot.OfStore(destination.Paths.ModuleDirectory(ArchivistModule.Id)).Fingerprint == fingerprint, "obnovený obsah");
        Console.WriteLine($"  {records} záznamů: katalog {live / 1048576.0:F1} MB, záloha {new FileInfo(archive).Length / 1048576.0:F1} MB; otisk {print:F1} s, záloha {backup:F1} s, čtení identity {read:F1} s, náhled {preview:F1} s, obnova {apply:F1} s");

        double Lap() { double s = watch.Elapsed.TotalSeconds; watch.Restart(); return s; }
    }
}
