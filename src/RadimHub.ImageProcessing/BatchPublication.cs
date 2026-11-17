namespace RadimHub.ImageProcessing;

/// <summary>Owns a CREATE_NEW handle, never deletes a file selected again by pathname.</summary>
internal sealed class BatchTemporary : IDisposable
{
    internal FileStream Stream { get; }
    internal PublicationTransaction? Transaction { get; }
    internal bool Published;
    internal BatchTemporary(string directory, bool transactional)
    {
        string path = Path.Combine(directory, ".radimhub-batch-" + Guid.NewGuid().ToString("N") + ".tmp");
        Transaction = transactional ? new PublicationTransaction() : null;
        try
        {
            var handle = Transaction is null ? WindowsFileSafety.Open(path, WindowsFileSafety.Read | WindowsFileSafety.Write | WindowsFileSafety.Delete,
                1, 1, WindowsFileSafety.Overlapped) : Transaction.Open(path, WindowsFileSafety.Read | WindowsFileSafety.Write | WindowsFileSafety.Delete, 1, WindowsFileSafety.Overlapped);
            try { Stream = new FileStream(handle, FileAccess.ReadWrite, 65536, isAsync: true); }
            catch { try { if (Transaction is null) WindowsFileSafety.Discard(handle); } finally { handle.Dispose(); } throw; }
        }
        catch { Transaction?.Dispose(); throw; }
    }
    public void Dispose()
    {
        try { if (!Published && Transaction is null) WindowsFileSafety.Discard(Stream.SafeFileHandle); }
        finally { try { Stream.Dispose(); } finally { Transaction?.Dispose(); } }
    }
}

internal static class BatchPublication
{
    // Serializes cooperating batches. A transacted writer binds the exact target
    // entry against external replacement until commit/rollback.
    private static readonly object Gate = new();
    internal static string Publish(BatchTemporary temporary, BatchPlan plan, string requested,
        BatchCollisionPolicy policy, CancellationToken token, Action<string>? beforeRename = null, Action? beforeCommit = null)
    {
        string directory = Path.GetDirectoryName(requested)!;
        var pinned = plan.Directories.Pin(directory, create: true);
        string stem = Path.GetFileNameWithoutExtension(requested), extension = Path.GetExtension(requested);
        lock (Gate)
        {
            for (int number = 0; number <= 100_000; number++)
            {
                token.ThrowIfCancellationRequested();
                string name = number == 0 ? Path.GetFileName(requested) : stem + " (" + number + ")" + extension;
                string path = Path.Combine(pinned.Canonical, name);
                bool exists = EntryExists(path);
                bool source = plan.Paths.Contains(path) || plan.Paths.Contains(Path.Combine(directory, name));
                using var target = exists ? WindowsFileSafety.Open(path, WindowsFileSafety.Read, 7, 3, WindowsFileSafety.Backup | WindowsFileSafety.Reparse) : null;
                if (exists)
                {
                    source |= plan.Identities.Contains(WindowsFileSafety.Id(target!));
                    if ((WindowsFileSafety.Attributes(target!) & FileAttributes.ReparsePoint) != 0)
                    {
                        // Reparse targets are never overwritten, even if not a source.
                        if (policy == BatchCollisionPolicy.Number) continue;
                        throw new ProcessingFailure(source ? ImageErrorCode.SourceDestinationConflict : ImageErrorCode.Collision,
                            "Cíl je reparse odkaz; nebyl přepsán.");
                    }
                }
                if (source)
                {
                    if (policy == BatchCollisionPolicy.Number) continue;
                    throw new ProcessingFailure(ImageErrorCode.SourceDestinationConflict, "Cíl je zdrojem celé dávky; nebyl přepsán.");
                }
                if (exists && policy == BatchCollisionPolicy.Number) continue;
                if (exists && policy == BatchCollisionPolicy.Skip)
                    throw new ProcessingFailure(ImageErrorCode.Collision, "Cíl již existuje; nebyl přepsán.");
                if (exists && temporary.Transaction is { } transaction)
                {
                    target!.Dispose();
                    using var isolated = transaction.Open(path, WindowsFileSafety.Read | 0x100, 3, WindowsFileSafety.Backup | WindowsFileSafety.Reparse);
                    Validation.Require(!plan.Identities.Contains(WindowsFileSafety.Id(isolated)), ImageErrorCode.SourceDestinationConflict,
                        "Cíl byl zaměněn za zdroj dávky; nebyl přepsán.");
                    Validation.Require((WindowsFileSafety.Attributes(isolated) & (FileAttributes.ReparsePoint | FileAttributes.Directory)) == 0,
                        ImageErrorCode.Collision, "Cíl byl zaměněn za reparse odkaz nebo adresář.");
                }
                // The transacted writer reservation survives handle close. External
                // rename/unlink cannot swap this identity before commit/rollback.
                beforeRename?.Invoke(path);
                int error = WindowsFileSafety.Rename(temporary.Stream.SafeFileHandle, pinned.Handle, path,
                    exists && policy == BatchCollisionPolicy.Overwrite);
                if (error == 0)
                {
                    target?.Dispose(); temporary.Stream.Dispose();
                    if (temporary.Transaction is { } tx) { beforeCommit?.Invoke(); token.ThrowIfCancellationRequested(); tx.Commit(); }
                    temporary.Published = true; return path;
                }
                if (policy == BatchCollisionPolicy.Number && error is 80 or 183) continue;
                if (policy == BatchCollisionPolicy.Skip && (error is 80 or 183 || EntryExists(path)))
                    throw new ProcessingFailure(ImageErrorCode.Collision, "Cíl vznikl souběžně; nebyl přepsán.");
                throw WindowsFileSafety.Io(error);
            }
        }
        throw new ProcessingFailure(ImageErrorCode.ResourceLimit, "Vyčerpáno bezpečné číslování názvů.");
    }
    private static bool EntryExists(string path)
    {
        try { _ = File.GetAttributes(path); return true; }
        catch (FileNotFoundException) { return false; }
        catch (DirectoryNotFoundException) { return false; }
    }
}
