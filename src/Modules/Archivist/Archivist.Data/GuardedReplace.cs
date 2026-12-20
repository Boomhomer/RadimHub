using System.Security.Cryptography;
using Microsoft.Win32.SafeHandles;
using RadimHub.Restore;
using RadimHub.Storage;

namespace RadimHub.Archivist;

/// <summary>
/// Replaces catalog.json in one step. From the first check to the replacement the catalogue folder, the folder for unfinished files, the writer lock, the
/// evidence of the import and the new file are held open, so nobody can write, rename or exchange them. The old catalogue is
/// held against writing; only its name can still be given to another file, and that is compared right before the replacement.
/// What remains is the time of that one system call: a program that does not respect the lock can exchange the name just
/// then. The replacement never leaves the folder even in that case, and the result is reported as a failure, not a success.
/// Every failure says which of three things happened: nothing was replaced, the new catalogue is in place and only a later
/// check failed (<see cref="MigrationException.Published"/>), or the system does not tell ("saveUncertain").
/// </summary>
internal static class GuardedReplace
{
    private const long Reserve = 16L << 20;
    internal const string LockSuffix = ".write.lock";

    internal const string Uncertain = "Není jisté, zda se změna uložila. Načtěte katalog znovu a zkontrolujte ji.";

    /// <param name="expected">SHA-256 of every file of the opened catalogue, see <see cref="OpenCatalog.Hashes"/>.</param>
    internal static void Run(CatalogPlace place, IReadOnlyDictionary<string, string> expected, ReadOnlySpan<byte> bytes, OutputHooks? hooks, CancellationToken token)
    {
        string folder = place.Folder, path = place.At(CatalogFolder.CatalogName), staging = place.Beside($"{CatalogFolder.CatalogName}.{Guid.NewGuid():N}.tmp"), locked = place.Beside(CatalogFolder.CatalogName + LockSuffix), sha = StrictJson.Sha256(bytes);
        try { LocalStoragePath.Require(path); LocalStoragePath.Require(locked); } catch (IOException) { throw new PathRefusedException("link"); }
        var held = new List<SafeFileHandle>();
        FileStream? file = null;
        bool published = false;
        try
        {
            var owner = FileHandle.Folder(folder);
            held.Add(owner);
            // Every cooperating writer holds this lock, so it waits for its turn or is refused.
            var work = FileHandle.Folder(place.Work);
            held.Add(work);
            held.Add(FileHandle.Lock(locked));
            foreach (string name in (string[])[CatalogFolder.SourceName, CatalogFolder.ReportName])
            {
                if (!expected.TryGetValue(name, out string? evidence)) { RequireAbsent(name); continue; }
                var attached = FileHandle.Read(place.At(name));
                held.Add(attached);
                if (FileHandle.Sha256(attached) != evidence) throw CatalogStore.ChangedOutside();
            }
            var original = FileHandle.ReadReplaceable(path);
            held.Add(original);
            if (FileHandle.Sha256(original) != expected[CatalogFolder.CatalogName]) throw CatalogStore.ChangedOutside();
            var identity = FileHandle.Identity(original);
            uint links = FileHandle.Links(original);

            string drive = Path.GetPathRoot(path)!;
            if ((hooks?.FreeSpace?.Invoke(drive) ?? new DriveInfo(drive).AvailableFreeSpace) < bytes.Length + Reserve)
                throw new MigrationException("noSpace", "Na disku není dost místa. Původní katalog zůstal beze změny.");
            token.ThrowIfCancellationRequested();
            FileHandle.RequireFolder(owner, folder);
            FileHandle.RequireFolder(work, place.Work);
            file = new FileStream(FileHandle.Create(staging), FileAccess.ReadWrite, 1 << 16);
            file.Write(bytes);
            file.Flush(true);
            hooks?.Step?.Invoke("staged", staging);
            file.Position = 0;
            if (file.Length != bytes.Length || Convert.ToHexStringLower(SHA256.HashData(file)) != sha)
                throw new MigrationException("stagingDamaged", "Připravený soubor se po zápisu změnil. Původní katalog zůstal beze změny.");
            hooks?.Step?.Invoke("save", path);

            TransientFileSystem.Run(() =>
            {
                hooks?.Step?.Invoke("replace", path);
                try { FileHandle.Replace(file.SafeFileHandle, path); hooks?.Step?.Invoke("replaced", path); }
                // The system can report a failure of a replacement that took place. The file itself knows its name.
                catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                {
                    bool? there;
                    try { hooks?.Step?.Invoke("where", path); there = FileHandle.IsAt(file.SafeFileHandle, path); } catch (IOException) { there = null; }
                    if (there == false) throw;
                    if (there == null) throw new MigrationException("saveUncertain", Uncertain, error);
                }
            }, () =>
            {
                token.ThrowIfCancellationRequested(); // the last moment when a cancellation can still prevent the change
                FileHandle.RequireFolder(owner, folder);
                FileHandle.RequireFile(file.SafeFileHandle, staging);
                foreach (string name in (string[])[CatalogFolder.SourceName, CatalogFolder.ReportName]) if (!expected.ContainsKey(name)) RequireAbsent(name);
                if (FileHandle.IdentityOf(path) != identity) throw CatalogStore.ChangedOutside();
            });
            published = true;
            hooks?.Step?.Invoke("saved", path);
            // The old file must have lost exactly this name. Otherwise something else stood there in the last moment.
            FileHandle.RequireFile(file.SafeFileHandle, path);
            if (FileHandle.Links(original) >= links) throw new IOException("Byl nahrazen jiný soubor.");
            file.Position = 0;
            if (Convert.ToHexStringLower(SHA256.HashData(file)) != sha) throw new IOException("Obsah nesouhlasí.");
        }
        catch (Exception error) when (published)
        {
            throw new MigrationException("verifyFailed", "Katalog byl uložen, ale zpětná kontrola souboru selhala. Otevřete ho znovu.", error) { Published = true };
        }
        catch (Exception error)
        {
            // The handle belongs to our file, whatever stands under its name now. Unless it may already be the catalogue.
            if (error is not MigrationException { Code: "saveUncertain" } && file != null && !FileHandle.MarkDeleted(file.SafeFileHandle)) error.Data[MigrationException.LeftoverKey] = Path.GetFileName(staging);
            throw;
        }
        finally
        {
            file?.Dispose();
            foreach (var handle in held) handle.Dispose();
        }

        void RequireAbsent(string name) { if (Path.Exists(place.At(name))) throw CatalogStore.ChangedOutside(); }
    }

    /// <summary>
    /// Creates the missing folders of a path level by level, each below a parent that is held open and is not a link. A plain
    /// CreateDirectory would first create folders behind a redirected path and only then could anything be checked.
    /// </summary>
    internal static void EnsureFolder(string path)
    {
        LocalStoragePath.Require(Path.Combine(path, "x"));
        var missing = new Stack<string>();
        string existing = path;
        for (; !Path.Exists(existing); existing = Path.GetDirectoryName(existing)!) missing.Push(existing);
        var held = new List<SafeFileHandle>();
        try
        {
            var parent = FileHandle.Folder(existing);
            held.Add(parent);
            while (missing.TryPop(out string? next))
            {
                FileHandle.RequireFolder(parent, existing);
                Directory.CreateDirectory(next);
                held.Add(parent = FileHandle.Folder(existing = next));
            }
        }
        finally { foreach (var handle in held) handle.Dispose(); }
    }
}
