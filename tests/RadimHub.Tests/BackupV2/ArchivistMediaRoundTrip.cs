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
            Require(snapshot is { Complete: true, Files.Count: 3 } && snapshot.CatalogBackup!.BackupId == Identity(archive)!.BackupId, "úplná záloha médií");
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
        Require(CatalogSnapshot.OfStore(destination.Paths.ModuleDirectory(ArchivistModule.Id)).Fingerprint == snapshot.CatalogBackup!.Fingerprint, "shodný otisk");
        Require(Directory.GetFiles(restored, "*", SearchOption.AllDirectories).All(f => File.GetLastWriteTimeUtc(f) == new DateTime(2001, 2, 3, 4, 5, 6, DateTimeKind.Utc)), "časy");
        Require(Tree(repository) == stored && MediaBackup.Verify(store, repository).Healthy, "úložiště zůstalo beze změny a v pořádku");
    }

    /// <summary>
    /// AR-09: a profile, an archive of Backup V2 and a repository of originals made by an earlier build, when the module was still
    /// shown as Archivist. They are only copied; everything runs on the copies.
    /// </summary>
    internal static void ArchivistEarlierData(string folder, string earlier)
    {
        string root = Path.Combine(Path.GetFullPath(folder), Guid.NewGuid().ToString("N")), synthetic = Path.Combine(Path.GetFullPath(earlier), "synteticka-data"), profile = Path.Combine(Path.GetFullPath(earlier), "data", "Modules", "Archivist");
        var upgraded = new LiveRoot(Path.Combine(root, "upgraded"));
        var other = new LiveRoot(Path.Combine(root, "other"));
        // The private permissions of the folders belong to the data: an upgrade keeps the profile in place, a plain copy would lose them.
        void Folder(string from, string to)
        {
            if (Directory.Exists(to)) return;
            if (to != root) Folder(Path.GetDirectoryName(from)!, Path.GetDirectoryName(to)!);
            var given = new DirectoryInfo(from).GetAccessControl(System.Security.AccessControl.AccessControlSections.Access);
            if (given.AreAccessRulesProtected) new DirectoryInfo(to).Create(Same(given)); else Directory.CreateDirectory(to);
        }
        static System.Security.AccessControl.DirectorySecurity Same(System.Security.AccessControl.DirectorySecurity given)
        {
            var same = new System.Security.AccessControl.DirectorySecurity();
            same.SetSecurityDescriptorBinaryForm(given.GetSecurityDescriptorBinaryForm(), System.Security.AccessControl.AccessControlSections.Access);
            return same;
        }
        void Copy(string from, string to)
        {
            Folder(from, to);
            foreach (string file in Directory.GetFiles(from, "*", SearchOption.AllDirectories))
            {
                string copy = Path.Combine(to, Path.GetRelativePath(from, file));
                Folder(Path.GetDirectoryName(file)!, Path.GetDirectoryName(copy)!);
                File.Copy(file, copy);
                File.SetLastWriteTimeUtc(copy, File.GetLastWriteTimeUtc(file));
            }
        }
        string module = upgraded.Paths.ModuleDirectory(ArchivistModule.Id), otherModule = other.Paths.ModuleDirectory(ArchivistModule.Id);
        string photos = Path.Combine(root, "obrazky"), repository = Path.Combine(root, "uloziste"), archives = Path.Combine(root, "katalogove-zalohy"), restored = Path.Combine(root, "obnovene");
        Copy(profile, module); Copy(Path.Combine(synthetic, "obrazky"), photos); Copy(Path.Combine(synthetic, "uloziste"), repository); Copy(Path.Combine(synthetic, "katalogove-zalohy"), archives);
        Directory.CreateDirectory(Path.Combine(repository, "staging"));
        Directory.CreateDirectory(restored);
        string before = Tree(Path.Combine(module, "managed")), originals = Tree(photos);

        Step("profil vytvořený pod názvem Archivist");
        Require(module.EndsWith(Path.Combine("Modules", "Archivist"), StringComparison.Ordinal) && ArchivistModule.Id == "Archivist" && ArchivistTransfer.ComponentId == "Archivist", "identifikátor a složka se nezměnily");
        var store = new CatalogStore(module);
        Require(store.Problem == null && store.Names().SequenceEqual(["Sbírka"]) && store.Open("Sbírka").Catalog.Records.Count == 130, "katalog se otevřel: " + string.Join(", ", store.Names()));
        Require(Tree(Path.Combine(module, "managed")) == before, "otevření nic nepřepsalo");
        store.SetMediaFolder("Sbírka", photos); // the copies, not the folders of the earlier run
        Require(store.SetMediaBackup(new(MediaBackupMode.CatalogAndMedia, repository)), "připojení dřívějšího úložiště");

        Step("dřívější úložiště originálů a katalogové zálohy");
        Require(MediaRepository.Look(repository).State == RepositoryState.Ready && MediaBackup.Verify(store, repository).Healthy, "úložiště je čitelné a v pořádku");
        MediaSnapshot[] snapshots;
        using (var open = MediaRepository.Open(repository)) snapshots = [.. open.Snapshots().Select(s => s.Snapshot ?? throw new InvalidDataException(s.Problem))];
        var files = Directory.GetFiles(archives, "RadimNexus-Archivist-*.rhbackup", SearchOption.AllDirectories).ToDictionary(f => Identity(f)!.BackupId);
        var pairs = snapshots.Where(s => s.Complete && s.CatalogBackup != null && files.ContainsKey(s.CatalogBackup.BackupId)).ToArray();
        Require(pairs.Length >= 2 && pairs.All(s => Identity(files[s.CatalogBackup!.BackupId])!.Snapshot.Fingerprint == s.CatalogBackup!.Fingerprint), $"dřívější dvojice záloh: {pairs.Length} z {snapshots.Length}");
        using (var shell = new LiveShell(upgraded))
        {
            string archive = Pumped(() => Task.Run(() => shell.V2.ArchiveCatalogsAsync(archives, CancellationToken.None)));
            Require(Path.GetFileName(archive).StartsWith("RadimNexus-Heritage-", StringComparison.Ordinal) && Identity(archive) is { ComponentId: "Archivist" }, "nová záloha: " + archive);
            var plan = MediaBackup.Prepare(store, repository, archive);
            Require(MediaBackup.Run(store, plan, plan.Id, false) is { NewObjects: 0, Snapshot.Complete: true }, "nová záloha do dřívějšího úložiště nic nekopíruje znovu");
        }

        Step("společná obnova z dřívější zálohy");
        Seed(other, "Ponechat Calendar", HubTheme.Dark);
        var target = new CatalogStore(otherModule);
        var pair = pairs[0];
        string old = files[pair.CatalogBackup!.BackupId];
        using (var shell = new LiveShell(other))
        {
            var plan = MediaRestore.Prepare(target, repository, pair.Id, pair.Trees.ToDictionary(t => t.Id, _ => restored), old);
            Require(MediaRestore.Run(target, plan, plan.Id, false) is { Coordinated: true } done && done.Files == pair.Files.Count, "obnovené originály");
            Restored(shell, Imported(shell, old));
        }
        var reopened = new CatalogStore(otherModule);
        var connection = MediaConnection.Check(reopened);
        Require(connection.Problems.Count == 0, "kontrola před připojením: " + string.Join(", ", connection.Problems));
        MediaConnection.Connect(reopened, connection);
        Require(CatalogSnapshot.OfStore(otherModule).Fingerprint == pair.CatalogBackup!.Fingerprint && reopened.MediaFolder("Sbírka") == restored && MediaRestore.Pending(reopened) == null, "obnovený katalog a připojená média");
        Require(Tree(photos) == originals, "originály beze změny");
    }
}
