namespace RadimHub.ImageProcessing;

internal enum PublicationState { NotAttempted, NotPublished, Published, Uncertain }

/// <summary>Never reselect an owned file by its random pathname for deletion.</summary>
internal sealed class BatchTemporary : IDisposable
{
    internal FileStream Stream { get; }
    internal string Path { get; }
    internal StorageFacts Facts { get; }
    internal PublicationTransaction? Transaction { get; }
    internal PublicationState State { get; set; }
    internal BatchTemporary(string directory, bool transactional)
    {
        Path = System.IO.Path.Combine(directory, ".radimhub-batch-" + Guid.NewGuid().ToString("N") + ".tmp");
        Transaction = transactional ? new PublicationTransaction() : null;
        try
        {
            var handle = Transaction is null ? WindowsFileSafety.Open(Path, WindowsFileSafety.Read | WindowsFileSafety.Write | WindowsFileSafety.Delete,
                1, 1, WindowsFileSafety.Overlapped) : Transaction.Open(Path, WindowsFileSafety.Read | WindowsFileSafety.Write | WindowsFileSafety.Delete, 1, WindowsFileSafety.Overlapped);
            try { Stream = new FileStream(handle, FileAccess.ReadWrite, 65536, isAsync: true); }
            catch { try { if (Transaction is null) WindowsFileSafety.Discard(handle); } finally { handle.Dispose(); } throw; }
            try { Facts = WindowsFileSafety.Describe(handle); }
            catch { try { if (Transaction is null) WindowsFileSafety.Discard(handle); } finally { Stream.Dispose(); } throw; }
        }
        catch { Transaction?.Dispose(); throw; }
    }
    public void Dispose()
    {
        try
        {
            if (Transaction is null && State is PublicationState.NotAttempted or PublicationState.NotPublished)
                WindowsFileSafety.Discard(Stream.SafeFileHandle);
        }
        catch (IOException e) { throw new IOException("Nelze uklidit vlastní nepublikovaný temp: " + Path, e); }
        finally
        {
            try { Stream.Dispose(); }
            catch (IOException) when (State == PublicationState.Uncertain) { /* Preserve the uncertain result; never retry/discard. */ }
            finally { Transaction?.Dispose(); }
        }
    }
}

internal static class BatchPublication
{
    private static readonly SemaphoreSlim Gate = new(1, 1);
    internal static async Task<string> PublishAsync(BatchTemporary temporary, BatchPlan plan, string requested,
        BatchCollisionPolicy policy, CancellationToken token, BatchTestHooks? hooks = null,
        Func<string, CancellationToken, Task<bool>>? confirmOverwrite = null, IReadOnlySet<string>? reserved = null)
    {
        string directory = Path.GetDirectoryName(requested)!;
        var pinned = plan.Directories.Pin(directory, create: true, use: StorageUse.PublishNew);
        string stem = Path.GetFileNameWithoutExtension(requested), extension = Path.GetExtension(requested);
        await Gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            bool retryCollision = policy == BatchCollisionPolicy.Overwrite && confirmOverwrite is not null;
            for (int number = 0; number <= 100_000; number++)
            {
                token.ThrowIfCancellationRequested();
                string name = number == 0 ? Path.GetFileName(requested) : stem + " (" + number + ")" + extension;
                string path = Path.Combine(pinned.Canonical, name);
                if (reserved?.Contains(path) == true)
                {
                    if (policy == BatchCollisionPolicy.Number) continue;
                    throw new ProcessingFailure(ImageErrorCode.Collision, "Cíl je rezervován pro výsledek aktuální dávky.");
                }
                bool exists = EntryExists(path);
                bool source = plan.Paths.Contains(path) || plan.Paths.Contains(Path.Combine(directory, name));
                StorageIdentity? existingIdentity = null;
                if (exists)
                {
                    using var target = WindowsFileSafety.Open(path, WindowsFileSafety.Read, 7, 3, WindowsFileSafety.Backup | WindowsFileSafety.Reparse);
                    var facts = WindowsFileSafety.Describe(target);
                    var identity = facts.Identity(target);
                    existingIdentity = identity;
                    source |= plan.Identities.Contains(identity);
                    if ((WindowsFileSafety.Attributes(target) & (FileAttributes.ReparsePoint | FileAttributes.Directory)) != 0)
                    {
                        if (policy == BatchCollisionPolicy.Number) continue;
                        throw new ProcessingFailure(source ? ImageErrorCode.SourceDestinationConflict : ImageErrorCode.Collision,
                            "Cíl je adresář nebo reparse odkaz; nebyl přepsán.");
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
                if (exists)
                {
                    if (confirmOverwrite is not null)
                    {
                        bool confirmed = await confirmOverwrite(path, token).ConfigureAwait(false);
                        token.ThrowIfCancellationRequested();
                        if (!confirmed)
                            throw new ProcessingFailure(ImageErrorCode.Collision, "Nahrazení existujícího cíle bylo přeskočeno.");
                    }
                    Validation.Require(!pinned.Facts.Remote && pinned.Facts.FileSystem == "NTFS",
                        ImageErrorCode.UnsupportedFeature, "Nahrazení existujícího cíle je ověřeno pouze na místním NTFS; nové výsledky mohou používat no-replace.");
                    Validation.Require(plan.Identities.All(i => i.Domain.StartsWith("local:", StringComparison.Ordinal)),
                        ImageErrorCode.UnsupportedFeature, "Nelze vyloučit alias existujícího místního cíle se všemi vzdálenými zdroji; overwrite nebyl proveden.");
                    return await ReplaceLocalAsync(temporary, plan, pinned, path, token, hooks,
                        confirmOverwrite is null ? null : existingIdentity).ConfigureAwait(false);
                }
                hooks?.BeforeRename?.Invoke(path);
                int error = RenameNoReplace(temporary, pinned, path, hooks);
                if (error == 0) { temporary.State = PublicationState.Published; return path; }
                if (temporary.State == PublicationState.Uncertain) throw Uncertain(temporary, path, error);
                if (policy == BatchCollisionPolicy.Number && error is 80 or 183) continue;
                if (retryCollision && error is 80 or 183)
                {
                    retryCollision = false;
                    number = -1; // Recheck the original name once, with source and confirmation checks.
                    continue;
                }
                if (error is 80 or 183)
                    throw new ProcessingFailure(ImageErrorCode.Collision, "Cíl vznikl souběžně; nebyl přepsán.");
                throw WindowsFileSafety.Io(error);
            }
        }
        finally { Gate.Release(); }
        throw new ProcessingFailure(ImageErrorCode.ResourceLimit, "Vyčerpáno bezpečné číslování názvů.");
    }
    private static int RenameNoReplace(BatchTemporary temporary, DirectoryPins.Pinned directory, string path, BatchTestHooks? hooks)
    {
        // Reserve unknown outcome BEFORE entering remote native code. A caller
        // timeout/cancel cannot close the handle or declare the operation finished.
        temporary.State = temporary.Facts.Remote ? PublicationState.Uncertain : PublicationState.NotPublished;
        if (hooks?.SimulateRenameError is { } injected)
        {
            temporary.State = IsUncertainError(remote: true, injected) ? PublicationState.Uncertain : PublicationState.NotPublished;
            return injected; // Explicit unit injection, never a successful SMB qualification.
        }
        int error;
        try { error = WindowsFileSafety.Rename(temporary.Stream.SafeFileHandle, directory.Handle, path, overwrite: false); }
        catch (Exception e) when (ImageProcessor.Handleable(e) && temporary.Facts.Remote)
        { throw new ProcessingFailure(ImageErrorCode.PublicationUncertain, "Výsledek síťové publikace nelze potvrdit; soubor nebyl automaticky smazán ani publikace opakována.", $"Temp: {temporary.Path}; cíl: {path}; {e.Message}"); }
        if (error == 0 && hooks?.SimulateLostRenameReply == true)
        { temporary.State = PublicationState.Uncertain; return 64; } // Unit fault, not proof of a real SMB failure.
        temporary.State = error == 0 ? PublicationState.Published : IsUncertainError(temporary.Facts.Remote, error)
            ? PublicationState.Uncertain : PublicationState.NotPublished;
        return error;
    }
    internal static bool IsUncertainError(bool remote, int error) => remote && error != 0 &&
        error is not (2 or 3 or 5 or 17 or 32 or 33 or 50 or 80 or 87 or 123 or 183 or 206);
    private static ProcessingFailure Uncertain(BatchTemporary temporary, string target, int error) => new(ImageErrorCode.PublicationUncertain,
        "Výsledek síťové publikace nelze potvrdit; bez automatického cleanup nebo opakování.",
        $"Temp: {temporary.Path}; možný výsledek: {target}; Win32 {error}: {WindowsFileSafety.Io(error).Message}");

    private static async Task<string> ReplaceLocalAsync(BatchTemporary encoded, BatchPlan plan, DirectoryPins.Pinned directory,
        string path, CancellationToken token, BatchTestHooks? hooks, StorageIdentity? confirmedIdentity)
    {
        hooks?.BeforeTransaction?.Invoke();
        using var transactional = new BatchTemporary(directory.Canonical, transactional: true);
        // Copy complete encoded bytes from the retained handle, never reopen its
        // pathname. Source decoding and encoding are not repeated.
        encoded.Stream.Position = 0;
        await encoded.Stream.CopyToAsync(transactional.Stream, 65536, token).ConfigureAwait(false);
        await transactional.Stream.FlushAsync(token).ConfigureAwait(false);
        transactional.Stream.Flush(flushToDisk: true);
        using (var target = transactional.Transaction!.Open(path, WindowsFileSafety.Read | 0x100, 3, WindowsFileSafety.Backup | WindowsFileSafety.Reparse))
        {
            var facts = WindowsFileSafety.Describe(target);
            var identity = facts.Identity(target);
            Validation.Require(facts.Domain == directory.Facts.Domain && !plan.Identities.Contains(identity),
                ImageErrorCode.SourceDestinationConflict, "Cíl byl zaměněn za zdroj dávky; nebyl přepsán.");
            Validation.Require((WindowsFileSafety.Attributes(target) & (FileAttributes.ReparsePoint | FileAttributes.Directory)) == 0,
                ImageErrorCode.Collision, "Cíl byl zaměněn za reparse odkaz nebo adresář.");
            Validation.Require(confirmedIdentity is null || identity == confirmedIdentity,
                ImageErrorCode.Collision, "Cílový soubor se po zobrazení dotazu změnil.");
        }
        // TxF reservation survives guard close; no check-then-replace gap.
        token.ThrowIfCancellationRequested(); hooks?.BeforeRename?.Invoke(path);
        int error = WindowsFileSafety.Rename(transactional.Stream.SafeFileHandle, directory.Handle, path, overwrite: true);
        if (error != 0) throw WindowsFileSafety.Io(error);
        transactional.Stream.Dispose();
        hooks?.BeforeCommit?.Invoke(); token.ThrowIfCancellationRequested();
        transactional.Transaction.Commit();
        transactional.State = PublicationState.Published;
        return path;
    }
    internal static bool EntryExists(string path)
    {
        try { _ = File.GetAttributes(path); return true; }
        catch (FileNotFoundException) { return false; }
        catch (DirectoryNotFoundException) { return false; }
    }
}
