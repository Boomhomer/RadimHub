using System.Security.Cryptography;

namespace RadimHub.Storage;

public readonly record struct DocumentRevision
{
    private DocumentRevision(string hash) => Hash = hash;

    private string? Hash { get; }
    public bool Exists => Hash is not null;

    public static DocumentRevision Of(ReadOnlySpan<byte> bytes) =>
        new(Convert.ToHexString(SHA256.HashData(bytes)));

    internal static DocumentRevision Of(Stream stream) =>
        new(Convert.ToHexString(SHA256.HashData(stream)));
}

public sealed record DocumentSnapshot(byte[]? Bytes, DocumentRevision Revision);

public sealed class DocumentChangedException(bool deleted)
    : IOException(deleted ? "Datový soubor mezitím zmizel." : "Datový soubor se od načtení změnil.")
{
    public bool Deleted { get; } = deleted;
}

/// <summary>Optimistic byte storage for cooperating writers using the same local path.</summary>
public sealed class DocumentFile(string path)
{
    public string FilePath { get; } = Path.GetFullPath(path);

    public DocumentSnapshot Read()
    {
        try
        {
            byte[] bytes = File.ReadAllBytes(FilePath);
            return new(bytes, DocumentRevision.Of(bytes));
        }
        catch (FileNotFoundException) { return new(null, default); }
        catch (DirectoryNotFoundException) { return new(null, default); }
    }

    public DocumentRevision Write(DocumentRevision expected, ReadOnlySpan<byte> candidate) =>
        Write(expected, candidate, null);

    /// <summary>Runs a caller's final checks under the writer lock after flushing the staged bytes,
    /// before the revision check and each attempt to publish them.</summary>
    public DocumentRevision Write(DocumentRevision expected, ReadOnlySpan<byte> candidate, Action? checkBeforePublish)
    {
        using var lease = AcquireWriter();
        return Publish(candidate, expected, checkBeforePublish);
    }

    /// <summary>
    /// Publishes an owner-validated migration only after writing and verifying an exact local
    /// copy of the expected original. The copy is a recovery artifact and can contain private data.
    /// </summary>
    public (DocumentRevision Revision, string RecoveryFile) WriteMigration(
        DocumentRevision expected, ReadOnlySpan<byte> candidate, string recoveryDirectory)
    {
        if (!expected.Exists) throw new ArgumentException("Migrace vyžaduje existující zdroj.", nameof(expected));
        using var lease = AcquireWriter();
        var original = Read();
        EnsureRevision(expected, original.Revision);

        string directory = Directory.CreateDirectory(recoveryDirectory).FullName;
        string recovery = Path.Combine(directory, $"{Path.GetFileName(FilePath)}.{Guid.NewGuid():N}.pre-migration");
        PublishBytes(recovery, original.Bytes!, overwrite: false);
        using var verified = File.OpenRead(recovery);
        if (DocumentRevision.Of(verified) != expected)
            throw new IOException("Bezpečnostní kopie neodpovídá původním datům.");
        return (Publish(candidate, expected), recovery);
    }

    /// <summary>Excludes cooperating writers for a handle-based operation on this document.</summary>
    public FileStream AcquireWriter()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        // Keep the sidecar after closing the handle. Deleting it would race the next opener.
        return new FileStream(FilePath + ".write.lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
    }

    private DocumentRevision Publish(ReadOnlySpan<byte> bytes, DocumentRevision expected, Action? checkBeforePublish = null)
    {
        var next = DocumentRevision.Of(bytes);
        try
        {
            PublishBytes(FilePath, bytes, expected.Exists, () =>
            {
                checkBeforePublish?.Invoke();
                EnsureRevision(expected, Read().Revision);
            });
        }
        catch (IOException error) when (error is not DocumentChangedException && !expected.Exists && File.Exists(FilePath))
        {
            throw new DocumentChangedException(deleted: false);
        }
        return next;
    }

    private static void EnsureRevision(DocumentRevision expected, DocumentRevision actual)
    {
        if (actual != expected) throw new DocumentChangedException(deleted: !actual.Exists);
    }

    private static void PublishBytes(string target, ReadOnlySpan<byte> bytes, bool overwrite, Action? check = null)
    {
        string temporary = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
        bool owned = false;
        try
        {
            using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
            {
                owned = true;
                file.Write(bytes);
                file.Flush(flushToDisk: true);
            }
            TransientFileSystem.Run(() => File.Move(temporary, target, overwrite), check);
            owned = false;
        }
        finally
        {
            if (owned)
            {
                try { File.Delete(temporary); }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException) { }
            }
        }
    }
}
