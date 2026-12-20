using System.IO.Compression;
using RadimHub.Archivist;
using RadimHub.Backup;
using RadimHub.Contracts;
using RadimHub.Modules.Archivist;

/// <summary>AR-07B: the originals in their own repository and the catalogues in a real archive of Backup V2, restored together into another profile.</summary>
internal static partial class BackupLab
{
    internal static void ArchivistMediaRoundTrip(string folder)
    {
        string root = Path.Combine(Path.GetFullPath(folder), Guid.NewGuid().ToString("N"));
        var source = new LiveRoot(Path.Combine(root, "source"));
        var destination = new LiveRoot(Path.Combine(root, "destination"));
        CatalogStore store = new(source.Paths.ModuleDirectory(ArchivistModule.Id)), target = new(destination.Paths.ModuleDirectory(ArchivistModule.Id));
        string New(string name) => Directory.CreateDirectory(Path.Combine(root, name)).FullName;
        string photos = New("originály – žluťoučký kůň"), repository = New("úložiště"), elsewhere = New("katalogové zálohy"), restored = New("obnovené"), local = New("místní obrázky");
        Directory.CreateDirectory(Path.Combine(photos, "Praha"));
        foreach (string name in (string[])["P000001_front.jpg", "Praha/P000002_front.jpg", "nespárovaný.txt"])
        {
            string file = Path.Combine(photos, name);
            File.WriteAllText(file, "synthetic original " + name);
            File.SetLastWriteTimeUtc(file, new DateTime(2001, 2, 3, 4, 5, 6, DateTimeKind.Utc));
        }
        File.WriteAllText(Path.Combine(local, "místní.jpg"), "synthetic local");
        string originals = Tree(photos), archive, other;
        string json = Path.Combine(root, "in.json");
        File.WriteAllText(json, """{"version":"1.7.0","postcards":[{"id":"P000001","title":"A","imageFrontRelativePath":"P000001_front.jpg"},{"id":"P000002","title":"B","imageFrontRelativePath":"Praha/P000002_front.jpg"}]}""");
        MediaSnapshot snapshot;
        using (var shell = new LiveShell(source))
        {
            Step("záloha katalogů a médií");
            var open = ArchivistImport(store, json, "Sbírka");
            store.SetMediaFolder("Sbírka", photos);
            MediaRepository.Create(repository).Dispose();
            Require(store.SetMediaBackup(new(MediaBackupMode.CatalogAndMedia, repository)), "režim B");
            string Archive() => Pumped(() => Task.Run(() => shell.V2.ArchiveCatalogsAsync(elsewhere, CancellationToken.None)));
            archive = Archive();
            Require(Path.GetDirectoryName(archive) == Path.Combine(elsewhere, "RadimNexus zálohy") && Identity(archive)!.Snapshot.Fingerprint == CatalogSnapshot.OfStore(source.Paths.ModuleDirectory(ArchivistModule.Id)).Fingerprint, "archiv z průvodce: " + archive);
            using (var zip = ZipFile.OpenRead(archive))
                foreach (var entry in zip.Entries)
                {
                    using var reader = new StreamReader(entry.Open());
                    Require(!reader.ReadToEnd().Contains("synthetic original", StringComparison.Ordinal), "originál v Backup V2: " + entry.FullName);
                }
            var plan = MediaBackup.Prepare(store, repository, archive);
            snapshot = MediaBackup.Run(store, plan, plan.Id, false).Snapshot;
            Require(snapshot is { Complete: true, Files.Count: 3 } && snapshot.CatalogBackup.BackupId == Identity(archive)!.BackupId, "úplná záloha médií");
            // The next state of both. The earlier pair stays whole, and its archive does not fit the newer one.
            store.Commit(open, c => c.Items.First().Set("title", "Novější"));
            File.WriteAllText(Path.Combine(photos, "P000001_front.jpg"), "synthetic newer");
            Require(Fails(() => MediaBackup.Prepare(store, repository, archive)) is MigrationException, "starý archiv k novým katalogům");
            other = Archive();
            plan = MediaBackup.Prepare(store, repository, other);
            Require(MediaBackup.Run(store, plan, plan.Id, false) is { NewObjects: 1, Snapshot.Complete: true }, "druhá záloha");
            // An ordinary backup of the application says nothing about the images and needs no repository.
            Require(Identity(Published(shell, ArchivistModule.Id)) != null, "běžná záloha");
        }

        Step("společná obnova do jiného profilu");
        Seed(destination, "Ponechat Calendar", HubTheme.Dark);
        target.CreateEmpty("Místní");
        target.SetMediaFolder("Místní", local);
        string stored = Tree(repository);
        Require(MediaRepository.Look(repository) is { State: RepositoryState.Ready } && target.SetMediaBackup(new(MediaBackupMode.CatalogOnly, repository)), "připojení úložiště z druhého profilu");
        Require(Tree(repository) == stored, "připojení nic nezapsalo");
        using (var shell = new LiveShell(destination))
        {
            var targets = new Dictionary<string, string> { [snapshot.Trees.Single().Id] = restored };
            Require(Fails(() => MediaRestore.Prepare(target, repository, snapshot.Id, targets, other)) is MigrationException, "archiv jiné zálohy");
            var plan = MediaRestore.Prepare(target, repository, snapshot.Id, targets, archive);
            Require(MediaRestore.Run(target, plan, plan.Id, false) is { Files: 3, Coordinated: true } && Tree(restored) == originals, "obnovené originály");
            Require(target.Names().SequenceEqual(["Místní"]) && MediaRestore.Pending(target) is { Stage: MediaRestoreStage.Restored }, "katalogy se obnovou médií nemění");
            Require(Fails(() => MediaConnection.Check(target)) is MigrationException, "připojení před obnovou katalogů");
            Restored(shell, Imported(shell, archive));
        }
        var reopened = new CatalogStore(destination.Paths.ModuleDirectory(ArchivistModule.Id));
        Require(reopened.Names().SequenceEqual(["Sbírka"]) && reopened.MediaFolder("Sbírka") == null && reopened.MediaBackup == new MediaBackupSettings(MediaBackupMode.CatalogOnly, repository), "katalog je zpět, místní volby zůstaly a média nikdo sám nepřipojil");
        var connection = MediaConnection.Check(reopened);
        Require(connection.Problems.Count == 0 && connection.Rows.Single() is { Links: 2 }, "kontrola před připojením");
        MediaConnection.Connect(reopened, connection);
        var back = reopened.Open("Sbírka");
        Require(reopened.MediaFolder("Sbírka") == restored && MediaRestore.Pending(reopened) == null && back.Catalog.Items.First().Title == "A", "připojení");
        Require(MediaSlot.Declared(back.Catalog).All(slot => File.Exists(Path.Combine(restored, slot.Path!))), "vazby vedou na soubory");
        Require(CatalogSnapshot.OfStore(destination.Paths.ModuleDirectory(ArchivistModule.Id)).Fingerprint == snapshot.CatalogBackup.Fingerprint, "shodný otisk");
        Require(Directory.GetFiles(restored, "*", SearchOption.AllDirectories).All(f => File.GetLastWriteTimeUtc(f) == new DateTime(2001, 2, 3, 4, 5, 6, DateTimeKind.Utc)), "časy");
        Require(Tree(repository) == stored && MediaBackup.Verify(store, repository).Healthy, "úložiště zůstalo beze změny a v pořádku");
    }
}
