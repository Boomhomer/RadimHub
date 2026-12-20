using RadimHub.Archivist;
using RadimHub.Backup;
using RadimHub.Backup.V2;
using RadimHub.Integration;
using RadimHub.Modules.Archivist;
using RadimHub.Modules.Archivist.UI;
using RadimHub.Restore;
using RadimHub.Shell.BackupV2;

/// <summary>AR-07A-REVIEW-FIX: a rename of images (R3) and the production restore of Backup V2. No journal is removed by the test, only by what the user can do.</summary>
internal static partial class BackupLab
{
    private sealed class SimulatedCrash : Exception;

    /// <summary>One catalogue with two originals, the second one changes only the case of its name.</summary>
    private sealed class RenamedCatalog(string root, string module, string name)
    {
        public string Name => name;
        public string Media { get; } = Path.Combine(root, "originály " + name);

        public void Create(CatalogStore store)
        {
            Directory.CreateDirectory(Media);
            File.WriteAllText(Path.Combine(Media, "stará.jpg"), "synthetic original 1 " + name);
            File.WriteAllText(Path.Combine(Media, "P000002_front.JPG"), "synthetic original 2 " + name);
            string source = Path.Combine(root, name + ".json");
            File.WriteAllText(source, """{"version":"1.7.0","postcards":[{"id":"P000001","title":"A","imageFrontRelativePath":"stará.jpg","imageFrontFileName":"stará.jpg"},{"id":"P000002","title":"B","imageFrontRelativePath":"P000002_front.JPG","imageFrontFileName":"P000002_front.JPG"}]}""");
            ArchivistImport(store, source, name);
            store.SetMediaFolder(name, Media);
        }

        private static CatalogStore Look(string module) => new(module);
        public OpenCatalog Open => Look(module).Open(name);
        public string Journal => Open.Place.Beside(ImageRenameEngine.JournalFileName);
        public ImageRenameResult Rename(CatalogStore store, Action<string>? step = null)
        {
            var open = store.Open(name);
            return ImageRenameEngine.ExecuteCore(store, open, Media, ImageRenamePlan.Build(open.Catalog, Media), null, default, null, new((s, _) => step?.Invoke(s)));
        }
        public void Interrupt(CatalogStore store, string at)
        {
            Require(Fails(() => Rename(store, step => { if (step == at) throw new SimulatedCrash(); })) is SimulatedCrash, "přerušení v kroku " + at);
            Require(File.Exists(Journal), "deník po přerušení v kroku " + at);
        }
        public string Files => string.Join('|', Directory.GetFiles(Media).Select(p => Path.GetFileName(p)).Order(StringComparer.Ordinal));
        public string Links => string.Join('|', MediaSlot.Declared(Open.Catalog).Where(s => s.Path.Length > 0 && !s.IsMainDocumentMirror).Select(s => s.Path).Order(StringComparer.Ordinal));
        public string Digests => string.Join('|', Directory.GetFiles(Media).Select(p => StrictJson.Sha256(File.ReadAllBytes(p))).Order(StringComparer.Ordinal));
    }

    private static int ExclusiveWaiting(string recovery)
    {
        const System.Reflection.BindingFlags any = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        var holds = (System.Collections.IDictionary)typeof(RestoreGate).GetField("Holds", any)!.GetValue(null)!;
        return holds[recovery] is { } hold ? (int)hold.GetType().GetField("ExclusiveWaiting", any)!.GetValue(hold)! : 0;
    }

    private static string Verified(LiveShell shell, string file) { Pumped(() => shell.V2.Verify(file, CancellationToken.None)); return file; }

    private static void ArchivistRenames(string root, string foreign)
    {
        var place = new LiveRoot(Path.Combine(root, "renames"));
        string module = place.Paths.ModuleDirectory(ArchivistModule.Id), managed = Path.Combine(module, "managed"), older, newer;
        RenamedCatalog one = new(root, module, "První"), two = new(root, module, "Druhý"), three = new(root, module, "Třetí");
        string Everything() => Tree(managed) + "\n" + Tree(one.Media) + "\n" + Tree(two.Media) + "\n" + Tree(three.Media);
        string originals = "";
        using (var shell = new LiveShell(place))
        {
            CatalogStore store = new(module, shell.Composition.Lifecycle.EnterWriter);
            foreach (var each in (RenamedCatalog[])[one, two, three]) each.Create(store);
            originals = one.Digests + two.Digests + three.Digests;
            older = Published(shell, ArchivistModule.Id);

            void Refused(string when, string archive, string expected)
            {
                string before = Everything();
                var error = Fails(() => { var plan = Pumped(() => shell.V2.Preview(archive, OnlyArchivist, RestoreMode.Replace, false, [])); Pumped(async () => { await plan.DisposeAsync(); return true; }); });
                Require(error is PendingRenameException && error.Message.Contains(expected, StringComparison.Ordinal) && RestorePage.Error(error) == error.Message, $"{when}: {error}");
                Require(Everything() == before, when + ": odmítnutí nic nemění");
            }

            Step("obnova a přerušené přejmenování obrázků");
            Verified(shell, older);
            string other = Imported(shell, foreign);
            // The preview was made before the rename began, the confirmation comes after its interruption.
            var early = Pumped(() => shell.V2.Preview(older, OnlyArchivist, RestoreMode.Replace, false, []));
            one.Interrupt(store, "beforeCaseSecondMove");
            string interrupted = Everything();
            var late = Fails(() => Ui(() => shell.V2.ApplyAsync(early, early.ConfirmationHash, CancellationToken.None)));
            Pumped(async () => { await early.DisposeAsync(); return true; });
            Require(late is PendingRenameException && late.Message.Contains("„První“", StringComparison.Ordinal) && Everything() == interrupted && !shell.V2.Work.Blocked, "deník vzniklý po náhledu: " + late);
            Refused("starší záloha téhož katalogu", older, "„První“");
            Refused("záloha jiných katalogů", other, "„První“");
            byte[] journal = File.ReadAllBytes(one.Journal);
            string path = one.Journal;
            File.WriteAllText(path, "{"); Refused("poškozený deník", older, "„První“"); File.WriteAllBytes(path, journal);
            Require(shell.V2.Publish(shell.V2.InspectSelection(OnlyArchivist), true, null) is var backup && Pumped(() => backup).State == V2PublicationState.Failed, "záloha s nedokončeným přejmenováním");

            // What the user does: the recovery of R3, then the same restore again.
            var resolved = PendingRenames.Resolve(store, PendingRenames.Find(store).Single());
            Require(resolved.Obstacle == null && one.Files == "P000001_front.jpg|P000002_front.jpg" && one.Links == one.Files && !File.Exists(path), "bezpečné dokončení: " + resolved.Message);
            newer = Published(shell, ArchivistModule.Id);
            Restored(shell, older);
        }
        Require(one.Links == "P000002_front.JPG|stará.jpg" && one.Files == "P000001_front.jpg|P000002_front.jpg", "obnovený starší katalog a nedotčené soubory");

        Step("obnova a přejmenování zároveň");
        using (var shell = new LiveShell(place))
        {
            CatalogStore store = new(module, shell.Composition.Lifecycle.EnterWriter);
            Verified(shell, newer);
            // The rename is first: it has the gate and no journal yet. The restore waits for it and then finds another catalogue than the confirmed one.
            var plan = Pumped(() => shell.V2.Preview(newer, OnlyArchivist, RestoreMode.Replace, false, []));
            string recovery = plan.RecoveryRoot;
            using var reached = new ManualResetEventSlim();
            ImageRenameResult? result = null;
            Exception? broken = null;
            bool waited = false;
            var rename = new Thread(() =>
            {
                try
                {
                    result = two.Rename(store, step =>
                    {
                        if (step != "beforePlanJournal") return;
                        reached.Set();
                        waited = SpinWait.SpinUntil(() => ExclusiveWaiting(recovery) > 0, TimeSpan.FromSeconds(30));
                    });
                }
                catch (Exception error) { broken = error; }
            });
            rename.Start();
            Require(reached.Wait(TimeSpan.FromSeconds(30)), "přejmenování začalo");
            var refused = Fails(() => Ui(() => shell.V2.ApplyAsync(plan, plan.ConfirmationHash, CancellationToken.None)));
            Require(rename.Join(TimeSpan.FromSeconds(60)), "uváznutí přejmenování a obnovy");
            Pumped(async () => { await plan.DisposeAsync(); return true; });
            Require(waited && broken == null && result is { CatalogCommitted: true, RenamedCount: 2 } && refused is RestorePlanChangedException, $"obnova během přejmenování: {waited} {broken} {result?.SummaryMessage} {refused}");
            Require(two.Links == two.Files && two.Files == "P000001_front.jpg|P000002_front.jpg" && !shell.V2.Work.Blocked, "přejmenování doběhlo celé");

            // The restore is first: it has the gate for itself and a rename is refused before it touches anything.
            string media = Tree(three.Media);
            Exception? late = null;
            var coordinator = (RestoreCoordinator)typeof(RecoveryLifecycle).GetField("_restore", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(shell.Composition.Lifecycle)!;
            coordinator.Checkpoint = (point, _) => { if (point == RestorePoint.AfterRevalidation) late = Fails(() => three.Rename(store)); };
            Restored(shell, newer);
            coordinator.Checkpoint = null;
            Require(late is MigrationException { Code: "writeBlocked" } && Tree(three.Media) == media && !File.Exists(three.Journal), "přejmenování během obnovy: " + late);
        }
        Require(one.Links == one.Files && originals == one.Digests + two.Digests + three.Digests, "opakovaná obnova novější zálohy");

        Step("poškozený katalog s nedokončeným přejmenováním");
        string kept, expected = Identity(newer)!.Snapshot.Fingerprint;
        byte[] evidence;
        using (var shell = new LiveShell(place))
        {
            CatalogStore store = new(module, shell.Composition.Lifecycle.EnterWriter);
            Verified(shell, newer);
            string journal = three.Journal, file = three.Open.Place.At(CatalogFolder.CatalogName);
            three.Interrupt(store, "beforeCaseSecondMove"); // one original has its new name, the other one a temporary one
            evidence = File.ReadAllBytes(journal);
            File.WriteAllBytes(file, File.ReadAllBytes(file)[..^9]);
            string media = Tree(three.Media), catalogs = Tree(store.Root);
            Exception? Attempt() => Fails(() => { var plan = Pumped(() => shell.V2.Preview(newer, OnlyArchivist, RestoreMode.Replace, false, [])); Pumped(async () => { await plan.DisposeAsync(); return true; }); });
            Require(Attempt() is PendingRenameException, "obnova poškozeného katalogu s deníkem");
            var pending = PendingRenames.Find(store).Single();
            Require(PendingRenames.Resolve(store, pending) is { Obstacle: not null } && Attempt() is PendingRenameException && File.ReadAllBytes(journal).AsSpan().SequenceEqual(evidence), "deník nejde dokončit a zůstává");
            kept = PendingRenames.SetAside(store, pending);
            Require(Tree(three.Media) == media && Tree(store.Root) == catalogs, "odložení deníku nemění originály ani katalog");
            Restored(shell, newer, _ => Require(Tree(three.Media) == media, "náhled po odložení"));
        }
        using (var shell = new LiveShell(place))
        {
            // After the restart the module opens the restored catalogue and nothing uses the old journal.
            string media = Tree(three.Media);
            shell.Form.OpenModule(ArchivistModule.Id);
            var view = LiveTree(shell.Form).OfType<ArchivistWorkspace>().Single();
            Ui(async () => { while (view.Busy) await Task.Delay(10); await view.Open(three.Name); return true; });
            Require(view.Catalog?.Name == three.Name && !File.Exists(three.Journal) && PendingRenames.Find(view.Store).Count == 0, "katalog po obnově bez deníku");
            Require(!ImageRenameEngine.RecoverPendingJournal(view.Store, view.Catalog!, three.Media).HadJournal && Tree(three.Media) == media, "odložený deník se sám nepoužije");
            Require(File.ReadAllBytes(kept).AsSpan().SequenceEqual(evidence) && originals == one.Digests + two.Digests + three.Digests, "důkaz i originály zůstaly");
            view.Dispose();
            Require(Identity(Published(shell, ArchivistModule.Id))!.Snapshot.Fingerprint == expected, "záloha po obnově");
        }

        Step("poškozený deník u zdravého katalogu");
        var four = new RenamedCatalog(root, module, "Čtvrtý");
        using (var shell = new LiveShell(place))
        {
            CatalogStore store = new(module, shell.Composition.Lifecycle.EnterWriter);
            four.Create(store);
            string digests = four.Digests, archive = Published(shell, ArchivistModule.Id);
            Verified(shell, archive);
            var early = Pumped(() => shell.V2.Preview(archive, OnlyArchivist, RestoreMode.Replace, false, []));
            four.Interrupt(store, "beforeCaseSecondMove");
            byte[] whole = File.ReadAllBytes(four.Journal), damaged = [];
            string journal = four.Journal, catalogs = Tree(store.Root), media = Tree(four.Media);
            // The preview was made before, the confirmation finds a journal that cannot be read.
            File.WriteAllText(journal, """{"version":2}""");
            var late = Fails(() => Ui(() => shell.V2.ApplyAsync(early, early.ConfirmationHash, CancellationToken.None)));
            Pumped(async () => { await early.DisposeAsync(); return true; });
            Require(late is PendingRenameException && Tree(store.Root) == catalogs && Tree(four.Media) == media, "potvrzení s poškozeným deníkem: " + late);
            foreach (string way in (string[])["bez seznamu", "seznam null", "neplatná položka", "jiná verze", "bez SHA-256"])
            {
                var doc = StrictJson.Parse(whole).AsObject();
                if (way == "bez seznamu") doc.Remove("entries");
                if (way == "seznam null") doc["entries"] = null;
                if (way == "neplatná položka") doc["entries"]!.AsArray().Add(null);
                if (way == "jiná verze") doc["version"] = 3;
                if (way == "bez SHA-256") doc["entries"]![0]!.AsObject().Remove("sourceSha256");
                File.WriteAllBytes(journal, damaged = StrictJson.Write(doc));
                var tried = PendingRenames.Resolve(store, PendingRenames.Find(store).Single());
                Require(tried is { Obstacle: not null, OnlyJournalLeft: false }, way + ": zotavení " + tried.Message);
                var preview = Fails(() => { var plan = Pumped(() => shell.V2.Preview(archive, OnlyArchivist, RestoreMode.Replace, false, [])); Pumped(async () => { await plan.DisposeAsync(); return true; }); });
                Require(preview is PendingRenameException && preview.Message.Contains("„Čtvrtý“", StringComparison.Ordinal), $"{way}: náhled {preview}");
                Require(File.ReadAllBytes(journal).AsSpan().SequenceEqual(damaged) && Tree(store.Root) == catalogs && Tree(four.Media) == media, way + ": něco se změnilo");
            }
            string aside = PendingRenames.SetAside(store, PendingRenames.Find(store).Single());
            Require(File.ReadAllBytes(aside).AsSpan().SequenceEqual(damaged) && Tree(store.Root) == catalogs && Tree(four.Media) == media && four.Digests == digests, "odložení poškozeného deníku");
            Restored(shell, archive);
            Require(File.ReadAllBytes(aside).AsSpan().SequenceEqual(damaged) && four.Digests == digests, "odložený deník a originály po obnově");
        }
        Require(four.Links == "P000002_front.JPG|stará.jpg", "katalog obnovený po odložení deníku");
    }
}
