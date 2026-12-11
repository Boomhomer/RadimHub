using System.Security.Cryptography;

namespace RadimHub.Backup;

internal static partial class BackupFiles
{
    internal static byte[] Read(string path)
    {
        using var file = File.OpenRead(path);
        if (file.Length > BackupLimits.DocumentBytes) throw new InvalidDataException("Záloha překročila velikostní limit.");
        byte[] bytes = new byte[file.Length];
        file.ReadExactly(bytes);
        if (file.ReadByte() != -1) throw new IOException("Záloha se během čtení změnila.");
        return bytes;
    }

    internal static (BackupArtifact Artifact, LocalBackupIdentity? Identity) PublishNew(
        string path, byte[] bytes, BackupDocument document, bool identify)
    {
        string directory = Path.GetDirectoryName(path)!;
        string temporary = Path.Combine(directory, $".radimhub-{Guid.NewGuid():N}.tmp");
        byte[] hash = SHA256.HashData(bytes);
        LocalBackupIdentity? identity = null;
        bool owned = false;
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 4096, FileOptions.WriteThrough))
            {
                owned = true;
                stream.Write(bytes);
                stream.Flush(flushToDisk: true);
                stream.Position = 0;
                Verify(stream, bytes.Length, hash);
                if (identify) identity = LocalBackupFile.Identify(stream.SafeFileHandle, temporary);
            }
            File.Move(temporary, path, overwrite: false);
            owned = false;
            using (var published = File.OpenRead(path))
            {
                if (identify && LocalBackupFile.Identify(published.SafeFileHandle, path) != identity)
                    throw new IOException("Identita publikované zálohy se změnila.");
                Verify(published, bytes.Length, hash);
            }
            return (new(path, document.BackupId, document.CreatedUtc, document.Kind, Convert.ToHexString(hash)), identity);
        }
        finally
        {
            if (owned)
            {
                try { File.Delete(temporary); }
                catch (Exception error) when (IsFileError(error)) { }
            }
        }
    }

    internal static void PrepareLocalDirectory(string path)
    {
        if (new DriveInfo(Path.GetPathRoot(path)!).DriveType != DriveType.Fixed)
            throw new IOException("Místní záloha vyžaduje pevný lokální svazek.");
        CheckLocalPath(path);
        Directory.CreateDirectory(path);
        CheckLocalPath(path);
    }

    private static void CheckLocalPath(string directory)
    {
        for (DirectoryInfo? path = new(directory); path is not null; path = path.Parent)
        {
            FileAttributes attributes;
            try { attributes = File.GetAttributes(path.FullName); }
            catch (FileNotFoundException) { continue; }
            catch (DirectoryNotFoundException) { continue; }
            if ((attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != FileAttributes.Directory)
                throw new IOException("Složka místní zálohy je přesměrovaná nebo neplatná.");
        }
    }

    internal static bool IsFileError(Exception error) => error is IOException or UnauthorizedAccessException or System.Security.SecurityException;

    internal static bool IsDigest(string? hash) => hash is { Length: 64 } && hash.All(char.IsAsciiHexDigit);

    internal static bool DigestMatches(byte[] bytes, string hash) =>
        IsDigest(hash) && CryptographicOperations.FixedTimeEquals(SHA256.HashData(bytes), Convert.FromHexString(hash));

    private static void Verify(FileStream file, long length, byte[] hash)
    {
        if (file.Length != length || !CryptographicOperations.FixedTimeEquals(SHA256.HashData(file), hash))
            throw new IOException("Obsah zapsané zálohy se nepodařilo ověřit.");
    }
}
