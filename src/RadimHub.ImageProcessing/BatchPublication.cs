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
    // Guards only probing and the atomic publication. Never held while a caller or a user decides (IC-B F-02).
    private static readonly SemaphoreSlim Gate = new(1, 1);
    private const int MaxDecisions = 8;

    /// <summary>Internal entry of downloads and the CSV export. A confirmation callback runs outside the publication lock;
    /// an approved replacement applies only to the file that was observed when asking.</summary>
    internal static Task<string> PublishAsync(BatchTemporary temporary, BatchPlan plan, string requested,
        BatchCollisionPolicy policy, CancellationToken token, BatchTestHooks? hooks = null,
        Func<string, CancellationToken, Task<bool>>? confirmOverwrite = null, IReadOnlySet<string>? reserved = null)
    {
        Validation.Require(policy != BatchCollisionPolicy.Ask, ImageErrorCode.InvalidOptions, "Dotaz na kolizi vyžaduje řešitele konfliktů.");
        Func<BatchConflict, CancellationToken, Task<BatchConflictChoice>>? decide = policy == BatchCollisionPolicy.Overwrite && confirmOverwrite is not null
            ? async (conflict, ct) => await confirmOverwrite(conflict.TargetPath, ct).ConfigureAwait(false) ? BatchConflictChoice.Overwrite : BatchConflictChoice.Skip
            : null;
        return PublishCoreAsync(temporary, plan, requested, policy, null, path => reserved?.Contains(path) == true, decide, -1, "", token, hooks);
    }

    /// <summary>
    /// Publishes one output. <paramref name="policy"/> Overwrite without <paramref name="decide"/> is an authorized
    /// replacement; with it (or with Ask) an existing file is replaced only after a decision taken outside the lock and
    /// re-validated by identity. <paramref name="approved"/> carries a decision made while planning for the requested name.
    /// Sources, protected originals, directories, reparse points and names reserved for others are never replaced.
    /// </summary>
    internal static async Task<string> PublishCoreAsync(BatchTemporary temporary, BatchPlan plan, string requested,
        BatchCollisionPolicy policy, StorageIdentity? approved, Func<string, bool> isReserved,
        Func<BatchConflict, CancellationToken, Task<BatchConflictChoice>>? decide, int index, string sourcePath,
        CancellationToken token, BatchTestHooks? hooks)
    {
        string directory = Path.GetDirectoryName(requested)!;
        var pinned = plan.Directories.Pin(directory, create: true, use: StorageUse.PublishNew);
        string stem = Path.GetFileNameWithoutExtension(requested), extension = Path.GetExtension(requested);
        string? approvedName = approved is null ? null : Path.GetFileName(requested);
        StorageIdentity? approvedIdentity = approved;
        bool asking = decide is not null && policy is BatchCollisionPolicy.Overwrite or BatchCollisionPolicy.Ask;
        int start = 0, rechecks = 0;
        for (int decisions = 0; ; decisions++)
        {
            BatchConflict? needed = null;
            StorageIdentity? observed = null;
            await Gate.WaitAsync(token).ConfigureAwait(false);
            try
            {
                for (int number = start; number <= 100_000; number++)
                {
                    token.ThrowIfCancellationRequested();
                    string name = number == 0 ? Path.GetFileName(requested) : stem + " (" + number + ")" + extension;
                    string path = Path.Combine(pinned.Canonical, name), plain = Path.Combine(directory, name);
                    if (isReserved(path) || isReserved(plain))
                    {
                        if (policy is BatchCollisionPolicy.Number or BatchCollisionPolicy.Ask) continue;
                        throw new ProcessingFailure(ImageErrorCode.Collision, "Cíl je rezervován pro jiný výsledek; nebyl přepsán.");
                    }
                    bool exists = EntryExists(path);
                    bool source = plan.Paths.Contains(path) || plan.Paths.Contains(plain);
                    bool special = false;
                    StorageIdentity? existingIdentity = null;
                    if (exists)
                    {
                        using var target = WindowsFileSafety.Open(path, WindowsFileSafety.Read, 7, 3, WindowsFileSafety.Backup | WindowsFileSafety.Reparse);
                        var facts = WindowsFileSafety.Describe(target);
                        existingIdentity = facts.Identity(target);
                        source |= plan.Identities.Contains(existingIdentity.Value);
                        special = (WindowsFileSafety.Attributes(target) & (FileAttributes.ReparsePoint | FileAttributes.Directory)) != 0;
                    }
                    if (source || special)
                    {
                        if (policy is BatchCollisionPolicy.Number or BatchCollisionPolicy.Ask) continue;
                        if (special) throw new ProcessingFailure(source ? ImageErrorCode.SourceDestinationConflict : ImageErrorCode.Collision,
                            "Cíl je adresář nebo reparse odkaz; nebyl přepsán.");
                        throw new ProcessingFailure(ImageErrorCode.SourceDestinationConflict, "Cíl je zdrojem celé dávky; nebyl přepsán.");
                    }
                    if (exists)
                    {
                        if (policy == BatchCollisionPolicy.Number) continue;
                        if (policy == BatchCollisionPolicy.Skip) throw new ProcessingFailure(ImageErrorCode.Collision, "Cíl již existuje; nebyl přepsán.");
                        if (approvedName is not null && string.Equals(name, approvedName, StringComparison.OrdinalIgnoreCase))
                        {
                            Validation.Require(existingIdentity == approvedIdentity, ImageErrorCode.Collision, "Cílový soubor se po zobrazení dotazu změnil.");
                            return await ReplaceCheckedAsync(temporary, plan, pinned, path, token, hooks, approvedIdentity).ConfigureAwait(false);
                        }
                        if (!asking) return await ReplaceCheckedAsync(temporary, plan, pinned, path, token, hooks, null).ConfigureAwait(false);
                        needed = new(index, sourcePath, path, BatchConflictKind.ExistingTarget, OutputPlanner.Allowed(BatchConflictKind.ExistingTarget)) { Late = true };
                        observed = existingIdentity; start = number;
                        break;
                    }
                    hooks?.BeforeRename?.Invoke(path);
                    int error = RenameNoReplace(temporary, pinned, path, hooks);
                    if (error == 0) { temporary.State = PublicationState.Published; return path; }
                    if (temporary.State == PublicationState.Uncertain) throw Uncertain(temporary, path, error);
                    if (error is not (80 or 183)) throw WindowsFileSafety.Io(error);
                    if (policy == BatchCollisionPolicy.Number) continue;
                    if (asking && rechecks++ < MaxDecisions) { number--; continue; } // Recheck the name: probe, source checks and a decision.
                    throw new ProcessingFailure(ImageErrorCode.Collision, "Cíl vznikl souběžně; nebyl přepsán.");
                }
            }
            finally { Gate.Release(); }
            if (needed is null) throw new ProcessingFailure(ImageErrorCode.ResourceLimit, "Vyčerpáno bezpečné číslování názvů.");
            Validation.Require(decisions < MaxDecisions, ImageErrorCode.Collision, "Cíl se opakovaně měnil během rozhodování; nebyl přepsán.");
            // Outside the lock: other operations keep publishing while the user decides.
            var choice = await decide!(needed, token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            Validation.Require(needed.Allowed.Contains(choice), ImageErrorCode.InvalidOptions, "Řešitel konfliktů vrátil nepovolenou volbu.");
            switch (choice)
            {
                case BatchConflictChoice.Skip:
                    throw new ProcessingFailure(ImageErrorCode.Collision, "Nahrazení existujícího cíle bylo přeskočeno.");
                case BatchConflictChoice.Number:
                    policy = BatchCollisionPolicy.Number; asking = false; break;
                default:
                    approvedName = Path.GetFileName(needed.TargetPath); approvedIdentity = observed; break;
            }
        }
    }

    private static Task<string> ReplaceCheckedAsync(BatchTemporary temporary, BatchPlan plan, DirectoryPins.Pinned pinned, string path,
        CancellationToken token, BatchTestHooks? hooks, StorageIdentity? confirmed)
    {
        Validation.Require(!pinned.Facts.Remote && pinned.Facts.FileSystem == "NTFS",
            ImageErrorCode.UnsupportedFeature, "Nahrazení existujícího cíle je ověřeno pouze na místním NTFS; nové výsledky mohou používat no-replace.");
        Validation.Require(plan.Identities.All(i => i.Domain.StartsWith("local:", StringComparison.Ordinal)),
            ImageErrorCode.UnsupportedFeature, "Nelze vyloučit alias existujícího místního cíle se všemi vzdálenými zdroji; overwrite nebyl proveden.");
        return ReplaceLocalAsync(temporary, plan, pinned, path, token, hooks, confirmed);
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
