using System.Diagnostics;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using RadimHub.Backup;
using RadimHub.Backup.V2;
using static V2ReaderTests;

internal static class V2PublicationTests
{
    private static readonly CancellationToken Token = CancellationToken.None;

    /// <summary>
    /// SPB-V2-08 (P-05/R13-F05): V2 publishes and mirrors only to a fixed local volume. A real UNC path (loopback onto the
    /// private work root) and a removable or network volume are refused; the local publication stays verified and nothing
    /// appears at the refused target.
    /// </summary>
    [SupportedOSPlatform("windows")]
    public static async Task RefuseAsync(string root, string unc)
    {
        string local = Path.Combine(root, "refuse-" + Guid.NewGuid().ToString("N"));
        CreatePrivate(local);
        Ensure(Directory.Exists(unc) && unc.StartsWith(@"\\", StringComparison.Ordinal));
        string external = Path.Combine(unc, "refused-" + Guid.NewGuid().ToString("N") + ".rhbackup");
        Ensure(!BackupFiles.SupportedDestination(external) && !BackupFiles.SupportedDestination(unc, directory: true));
        foreach (var type in new[] { DriveType.Removable, DriveType.Network, DriveType.CDRom, DriveType.Unknown })
            Ensure(!BackupFiles.SupportedDestination(Path.Combine(local, "x.rhbackup"), _ => type));
        var pair = await new BackupEngine(Registry()).ExportV2InternalAsync(Path.Combine(local, "published.rhbackup"), Guid.NewGuid(),
            externalPath: external, externalOperation: Guid.NewGuid());
        Ensure(pair.Local.State == V2PublicationState.Verified && pair.External.State == V2PublicationState.Failed && !File.Exists(external));
        Console.WriteLine($"PASS V2 refuses UNC {unc} and removable/network/unknown volumes; local verified, nothing written there");
    }

    /// <summary>
    /// SET-R04: a verified manual publication leaves only its archive. Foreign records and other files stay, the archive is
    /// read and imported again; a changed completion record, an interrupted publication or a second call remove nothing.
    /// </summary>
    public static async Task ForgetManualAsync(string root)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        string local = Path.Combine(root, "manual"), import = Path.Combine(root, "import");
        CreatePrivate(local);
        CreatePrivate(import);
        var registry = Registry();
        var engine = new BackupEngine(registry);
        string foreign = Path.Combine(local, $".radimhub-v2-{Guid.NewGuid():N}.intent"), note = Path.Combine(local, "poznamka.txt");
        File.WriteAllBytes(foreign, [1, 2, 3]);
        File.WriteAllText(note, "cizí soubor");
        string[] Listing() => Directory.GetFiles(local).Select(Path.GetFileName).Order(StringComparer.Ordinal).ToArray()!;

        string first = Path.Combine(local, "RadimNexus-20261216-001.rhbackup");
        var done = (await engine.ExportV2InternalAsync(first, Guid.NewGuid())).Local;
        Ensure(done is { State: V2PublicationState.Verified, Receipt.Completed: true } && Listing().Length == 8);
        Ensure(BackupFiles.ForgetCompletedManualV2(local, done.Receipt!));
        Ensure(Listing().SequenceEqual(new[] { Path.GetFileName(foreign), "RadimNexus-20261216-001.rhbackup", "poznamka.txt" }.Order(StringComparer.Ordinal)));
        Ensure((await engine.ReadInternalAsync(first)).BackupId == done.Receipt!.BackupId);
        var copy = await BackupFiles.ImportV2Async(first, Path.Combine(import, "kopie.rhbackup"), Guid.NewGuid(), registry, Token);
        Ensure(copy.State == V2PublicationState.Verified && copy.Archive!.BackupId == done.Receipt.BackupId);
        Ensure(!BackupFiles.ForgetCompletedManualV2(local, done.Receipt) && File.Exists(first));

        // A completion record that differs from the result proves nothing: every record of that operation stays.
        string second = Path.Combine(local, "RadimNexus-20261216-002.rhbackup");
        var other = (await engine.ExportV2InternalAsync(second, Guid.NewGuid())).Local;
        Ensure(other.State == V2PublicationState.Verified);
        string[] before = Listing();
        Ensure(!BackupFiles.ForgetCompletedManualV2(local, other.Receipt! with { Sha256 = new string('0', 64) }));
        Ensure(Listing().SequenceEqual(before));

        // Interrupted before the completion record: nothing is complete, nothing is removed.
        string third = Path.Combine(local, "RadimNexus-20261216-003.rhbackup");
        var cut = (await engine.ExportV2InternalAsync(third, Guid.NewGuid(),
            fault: point => { if (point == V2PublicationPoint.BeforeConfirmation) throw new IOException("přerušeno"); })).Local;
        Ensure(cut.State == V2PublicationState.Uncertain && cut.Receipt is { Completed: false });
        before = Listing();
        Ensure(!BackupFiles.ForgetCompletedManualV2(local, cut.Receipt! with { Completed = true }));
        Ensure(Listing().SequenceEqual(before) && File.Exists(foreign) && File.Exists(note));
        Console.WriteLine("PASS SET-R04 manual publication leaves its archive only; doubt keeps every record");
    }

    /// <summary>
    /// SET-R03: a removable NTFS medium as the target of a manual backup and the source of a restore import. No physical
    /// removable medium is used: the rules take the drive type and format from the existing seam, and the publication with
    /// the flag runs on the isolated fixed NTFS work folder, where every private-folder check still applies.
    /// </summary>
    public static async Task RemovableAsync(string root)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        Ensure(PrivateBackupDirectory.Supported(DriveType.Removable, "NTFS", removable: true) &&
            PrivateBackupDirectory.Supported(DriveType.Fixed, "NTFS", removable: false));
        Ensure(!PrivateBackupDirectory.Supported(DriveType.Removable, "NTFS", removable: false));
        foreach (string format in new[] { "exFAT", "FAT32", "FAT", "" })
            Ensure(!PrivateBackupDirectory.Supported(DriveType.Removable, format, removable: true) &&
                !PrivateBackupDirectory.Supported(DriveType.Fixed, format, removable: true));
        foreach (var type in new[] { DriveType.Network, DriveType.CDRom, DriveType.Unknown, DriveType.NoRootDirectory, DriveType.Ram })
            Ensure(!PrivateBackupDirectory.Supported(type, "NTFS", removable: true));
        string usb = @"E:\Zalohy\RadimNexus-20261216-001.rhbackup";
        Ensure(BackupFiles.SupportedDestination(usb, _ => DriveType.Removable, removable: true, format: _ => "NTFS"));
        Ensure(!BackupFiles.SupportedDestination(usb, _ => DriveType.Removable, removable: true, format: _ => "exFAT"));
        Ensure(!BackupFiles.SupportedDestination(usb, _ => DriveType.Removable, format: _ => "NTFS"));
        Ensure(!BackupFiles.SupportedDestination(usb, _ => DriveType.Network, removable: true, format: _ => "NTFS"));
        Ensure(!BackupFiles.SupportedDestination(@"\\server\share\RadimNexus-20261216-001.rhbackup", removable: true));

        var registry = Registry();
        var engine = new BackupEngine(registry);
        // The flag weakens nothing: a folder with an inherited (shared) ACL is still refused and nothing appears in it.
        string shared = Path.Combine(root, "shared");
        Directory.CreateDirectory(shared);
        V2PublicationState refused;
        try { refused = (await engine.ExportV2InternalAsync(Path.Combine(shared, "RadimNexus-20261216-001.rhbackup"), Guid.NewGuid(), removable: true)).Local.State; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { refused = V2PublicationState.Failed; }
        Ensure(refused != V2PublicationState.Verified && !Directory.EnumerateFiles(shared, "*.rhbackup").Any());

        // A private folder: publication, verification, cleanup of its own records and a verified import copy as before.
        string medium = Path.Combine(root, "medium"), import = Path.Combine(root, "import");
        CreatePrivate(medium);
        CreatePrivate(import);
        string first = Path.Combine(medium, "RadimNexus-20261216-001.rhbackup");
        var done = (await engine.ExportV2InternalAsync(first, Guid.NewGuid(), removable: true)).Local;
        Ensure(done is { State: V2PublicationState.Verified, Receipt.Completed: true });
        Ensure(BackupFiles.ForgetCompletedManualV2(medium, done.Receipt!));
        Ensure(Directory.GetFiles(medium).Select(Path.GetFileName).SequenceEqual(["RadimNexus-20261216-001.rhbackup"]));
        Ensure((await engine.ReadInternalAsync(first)).BackupId == done.Receipt!.BackupId);
        var copy = await BackupFiles.ImportV2Async(first, Path.Combine(import, "kopie.rhbackup"), Guid.NewGuid(), registry, Token,
            removableSource: true);
        Ensure(copy.State == V2PublicationState.Verified && copy.Archive!.BackupId == done.Receipt.BackupId);

        // A disconnected medium (the folder is gone): no false success, nothing is reported as verified.
        string gone = Path.Combine(root, "odpojeno", "RadimNexus-20261216-001.rhbackup");
        V2PublicationState lost;
        try { lost = (await engine.ExportV2InternalAsync(gone, Guid.NewGuid(), removable: true)).Local.State; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { lost = V2PublicationState.Failed; }
        Ensure(lost != V2PublicationState.Verified && !File.Exists(gone));
        var missing = await BackupFiles.ImportV2Async(gone, Path.Combine(import, "chybi.rhbackup"), Guid.NewGuid(), registry, Token,
            removableSource: true);
        Ensure(missing.State != V2PublicationState.Verified && !File.Exists(Path.Combine(import, "chybi.rhbackup")));
        Console.WriteLine("PASS SET-R03 removable NTFS allowed for manual target and restore source only; FAT/exFAT and network refused");
    }

    public static Task RunAsync(string root)
    {
        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException();
        return RunWindowsAsync(root);
    }

    [SupportedOSPlatform("windows")]
    private static async Task RunWindowsAsync(string root)
    {
        string local = Path.Combine(root, "local"), mirror = Path.Combine(root, "mirror");
        CreatePrivate(local);
        CreatePrivate(mirror);
        var registry = Registry();
        var engine = new BackupEngine(registry);
        string sentinel = Path.Combine(local, "sentinel.bin");
        File.WriteAllBytes(sentinel, [42]);

        string target = Path.Combine(local, "published.rhbackup");
        string mirrorTarget = Path.Combine(mirror, "mirror.rhbackup");
        Guid operation = Guid.NewGuid(), externalOperation = Guid.NewGuid();
        var result = await engine.ExportV2InternalAsync(target, operation, externalPath: mirrorTarget, externalOperation: externalOperation);
        Ensure(result.Local.State == V2PublicationState.Verified && result.External.State == V2PublicationState.Verified
            && result.Local.Receipt is { Completed: true } && result.Local.Receipt.Sha256 == result.External.Receipt!.Sha256);
        byte[] published = File.ReadAllBytes(target), mirrored = File.ReadAllBytes(mirrorTarget);
        Ensure(published.SequenceEqual(mirrored));
        Ensure((await BackupFiles.ReconcileV2Async(local, operation, registry, Token)).State == V2PublicationState.Verified);
        Ensure((await engine.ExportV2InternalAsync(target, operation)).Local.Receipt == result.Local.Receipt);
        Ensure(!BackupFiles.SupportedDestination(target, _ => DriveType.Network));
        foreach (var error in new Exception[] { new ArgumentException(), new OverflowException(), new FormatException() })
        {
            var rejecting = new BackupEngine(new([BackupAdapter.Create("Fixture", 1,
                _ => ValueTask.FromResult(new Fixture("test-backup")), _ => throw error)]));
            try { await rejecting.ReadInternalAsync(target); throw new Exception("Validator accepted invalid payload."); }
            catch (BackupReadException ex) when (ex.Issue == BackupReadIssue.Domain) { }
        }
        foreach (var invalid in new[] { @"\\unavailable.invalid\share\x.rhbackup", Path.Combine(mirror, "záloha.rhbackup"),
                     Path.Combine(mirror, "missing", "x.rhbackup"), mirrorTarget })
        {
            var pair = await engine.ExportV2InternalAsync(target, operation, externalPath: invalid,
                externalOperation: invalid == mirrorTarget ? Guid.Empty : Guid.NewGuid());
            Ensure(pair.Local.State == V2PublicationState.Verified && pair.External.State == V2PublicationState.Failed);
        }
        Ensure((await BackupFiles.CloseUnusedAsync(local, operation, registry, Token)).State == V2PublicationState.Uncertain);
        foreach (var phase in new[] { V2PublicationPoint.BeforeIntent, V2PublicationPoint.Intent, V2PublicationPoint.Renamed })
        {
            using var cancel = new CancellationTokenSource();
            Guid id = Guid.NewGuid();
            var pair = await engine.ExportV2InternalAsync(Path.Combine(local, $"{id:N}.rhbackup"), id,
                token: cancel.Token, fault: current => { if (current == phase) cancel.Cancel(); });
            Ensure(pair.Local.State == (phase == V2PublicationPoint.BeforeIntent ? V2PublicationState.Cancelled : V2PublicationState.Uncertain));
            if (phase == V2PublicationPoint.Intent)
            {
                string staged = Path.Combine(local, $".radimhub-v2-{id:N}.archive");
                File.Move(staged, staged + ".saved");
                File.Copy(staged + ".saved", staged);
                Ensure((await BackupFiles.CloseUnusedAsync(local, id, registry, Token)).State == V2PublicationState.Uncertain &&
                    File.Exists(staged));
            }
            if (phase == V2PublicationPoint.Renamed)
                Ensure((await BackupFiles.ReconcileV2Async(local, id, registry, Token)).State == V2PublicationState.Verified);
        }

        var conflict = await engine.ExportV2InternalAsync(target, Guid.NewGuid(), externalPath: mirrorTarget);
        Ensure(conflict.Local.State == V2PublicationState.Conflict && conflict.External.State == V2PublicationState.NotPerformed
            && File.ReadAllBytes(target).SequenceEqual(published));
        var externalConflict = await engine.ExportV2InternalAsync(Path.Combine(local, "second.rhbackup"), Guid.NewGuid(),
            externalPath: mirrorTarget);
        Ensure(externalConflict.Local.State == V2PublicationState.Verified && externalConflict.External.State == V2PublicationState.Conflict
            && File.ReadAllBytes(mirrorTarget).SequenceEqual(mirrored));

        foreach (var point in new[] { V2PublicationPoint.Created, V2PublicationPoint.BeforeFlush, V2PublicationPoint.Flushed,
            V2PublicationPoint.BeforeVerify, V2PublicationPoint.Verified, V2PublicationPoint.BeforeIntent, V2PublicationPoint.Intent,
            V2PublicationPoint.BeforeRename, V2PublicationPoint.Renamed, V2PublicationPoint.BeforeConfirmation,
            V2PublicationPoint.Confirmed })
        {
            string failing = Path.Combine(local, $"fault-{point}.rhbackup");
            Guid id = Guid.NewGuid();
            bool reached = false;
            var failure = await engine.ExportV2InternalAsync(failing, id, fault: current =>
            {
                if (current != point)
                    return;
                reached = true;
                throw new IOException("Synthetic fault.");
            });
            bool intent = point >= V2PublicationPoint.Intent, moved = point >= V2PublicationPoint.Renamed;
            Ensure(reached && failure.Local.State == (intent ? V2PublicationState.Uncertain : V2PublicationState.Failed));
            Ensure(File.Exists(failing) == moved);
            Ensure(File.Exists(Path.Combine(local, $".radimhub-v2-{id:N}.intent")) == intent);
            Ensure(File.Exists(Path.Combine(local, $".radimhub-v2-{id:N}.archive")) == (intent && !moved));
            if (moved)
                Ensure((await BackupFiles.ReconcileV2Async(local, id, registry, Token)).State == V2PublicationState.Verified);
        }

        string interrupted = Path.Combine(local, "interrupted.rhbackup");
        foreach (var write in new Func<Stream, CancellationToken, Task>[]
        {
            async (file, ct) => { await file.WriteAsync(new byte[8], ct); throw new IOException("Interrupted writer."); },
            (file, ct) => engine.WriteV2CandidateAsync(file, null, ct,
                beforeArchiveCompletion: () => throw new IOException("Interrupted ZIP finalization.")),
            async (file, ct) =>
            {
                using var cap = new BoundedArchive(file, 32);
                await engine.WriteV2CandidateAsync(cap, null, ct);
            },
            (file, ct) => file.WriteAsync(new byte[] { 1, 2, 3 }, ct).AsTask()
        })
        {
            var failure = await BackupFiles.PublishV2Async(interrupted, Guid.NewGuid(), registry, write, Token);
            Ensure(failure.State == V2PublicationState.Failed && !File.Exists(interrupted));
        }
        using (var cancellation = new CancellationTokenSource())
        {
            var cancelled = await BackupFiles.PublishV2Async(interrupted, Guid.NewGuid(), registry,
                (file, ct) => engine.WriteV2CandidateAsync(file, null, ct, _ => cancellation.Cancel()), cancellation.Token);
            Ensure(cancelled.State == V2PublicationState.Cancelled && !File.Exists(interrupted));
        }
        using (var cancellation = new CancellationTokenSource())
        {
            long copied = 0;
            var cancelled = await BackupFiles.CopyV2Async(local, result.Local.Receipt!, Path.Combine(mirror, "cancel.rhbackup"),
                Guid.NewGuid(), registry, cancellation.Token, progress: count =>
                {
                    copied += count;
                    cancellation.Cancel();
                });
            Ensure(copied > 0 && cancelled.State == V2PublicationState.Cancelled && !File.Exists(Path.Combine(mirror, "cancel.rhbackup")));
            Ensure((await BackupFiles.ReconcileV2Async(local, operation, registry, Token)).State == V2PublicationState.Verified);
        }
        Guid uncertainCopy = Guid.NewGuid();
        var lostCopyReceipt = await BackupFiles.CopyV2Async(local, result.Local.Receipt!, Path.Combine(mirror, "lost-ack.rhbackup"),
            uncertainCopy, registry, Token, current =>
            {
                if (current == V2PublicationPoint.Renamed)
                    throw new IOException("Synthetic lost external acknowledgement.");
            });
        Ensure(lostCopyReceipt.State == V2PublicationState.Uncertain &&
            (await BackupFiles.ReconcileV2Async(mirror, uncertainCopy, registry, Token)).State == V2PublicationState.Verified &&
            (await BackupFiles.ReconcileV2Async(local, operation, registry, Token)).State == V2PublicationState.Verified);

        string reparse = Path.Combine(local, "alias.rhbackup");
        File.CreateSymbolicLink(reparse, sentinel);
        Ensure((await engine.ExportV2InternalAsync(reparse, Guid.NewGuid())).Local.State != V2PublicationState.Verified);
        Ensure(File.ReadAllBytes(sentinel).SequenceEqual(new byte[] { 42 }));
        File.Delete(reparse);
        string aliasDirectory = Path.Combine(root, "aliasDirectory");
        Directory.CreateSymbolicLink(aliasDirectory, mirror);
        try
        {
            Ensure((await engine.ExportV2InternalAsync(Path.Combine(aliasDirectory, "through.rhbackup"), Guid.NewGuid()))
                .Local.State == V2PublicationState.Failed);
            Ensure(!File.Exists(Path.Combine(mirror, "through.rhbackup")));
        }
        finally { Directory.Delete(aliasDirectory); }
        bool renameDenied = false;
        var anchored = await engine.ExportV2InternalAsync(Path.Combine(local, "anchored.rhbackup"), Guid.NewGuid(), fault: point =>
        {
            if (point != V2PublicationPoint.BeforeRename)
                return;
            try { Directory.Move(local, Path.Combine(root, "movedLocal")); }
            catch (IOException) { renameDenied = true; }
        });
        Ensure(renameDenied && anchored.Local.State == V2PublicationState.Verified);

        string publicDir = Path.Combine(root, "inherited");
        Directory.CreateDirectory(publicDir);
        Ensure((await engine.ExportV2InternalAsync(Path.Combine(publicDir, "unprotected.rhbackup"), Guid.NewGuid())).Local.State ==
            V2PublicationState.Failed);

        string contest = Path.Combine(local, "contested.rhbackup");
        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using (var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30)))
        {
            int contestants = 0;
            var competitors = await Task.WhenAll(ContestAsync(), ContestAsync());
            Ensure(competitors.Count(attempt => attempt.State == V2PublicationState.Verified) == 1
                && competitors.Count(attempt => attempt.State == V2PublicationState.Conflict) == 1);

            Task<V2PublicationResult> ContestAsync() => BackupFiles.PublishV2Async(contest, Guid.NewGuid(), registry,
                async (file, ct) =>
                {
                    if (Interlocked.Increment(ref contestants) == 2)
                        ready.SetResult();
                    await ready.Task.WaitAsync(ct);
                    await engine.WriteV2CandidateAsync(file, null, ct);
                }, deadline.Token);
        }

        // Lock and replace the completed artefact; its current hash alone cannot satisfy the receipt identity.
        using (var locked = new FileStream(target, FileMode.Open, FileAccess.Read, FileShare.None))
            Ensure((await BackupFiles.ReconcileV2Async(local, operation, registry, Token)).State == V2PublicationState.Uncertain);
        File.Move(target, Path.Combine(local, "displaced.rhbackup"));
        File.WriteAllBytes(target, published);
        Ensure((await BackupFiles.ReconcileV2Async(local, operation, registry, Token)).State == V2PublicationState.Uncertain);
        Ensure(File.ReadAllBytes(Path.Combine(local, "displaced.rhbackup")).SequenceEqual(published));

        string corrupt = Path.Combine(mirror, $".radimhub-v2-{externalOperation:N}.complete");
        File.WriteAllText(corrupt, "{");
        Ensure((await BackupFiles.ReconcileV2Async(mirror, externalOperation, registry, Token)).State == V2PublicationState.Uncertain
            && File.ReadAllBytes(mirrorTarget).SequenceEqual(mirrored)
            && File.ReadAllText(corrupt) == "{");
        string corruptIntent = Path.Combine(mirror, $".radimhub-v2-{externalOperation:N}.intent");
        File.WriteAllText(corruptIntent, "{");
        Ensure((await engine.ExportV2InternalAsync(mirrorTarget, externalOperation)).Local.State == V2PublicationState.Uncertain
            && File.ReadAllBytes(mirrorTarget).SequenceEqual(mirrored) && File.ReadAllText(corruptIntent) == "{");

        string restartRoot = Path.Combine(root, "restart");
        CreatePrivate(restartRoot);
        foreach (var point in new[] { V2PublicationPoint.BeforeIntent, V2PublicationPoint.Intent,
            V2PublicationPoint.Renamed, V2PublicationPoint.Confirmed })
            await RestartAsync(restartRoot, point);
        foreach (var point in new[] { V2PublicationPoint.Closing, V2PublicationPoint.Discarded, V2PublicationPoint.Closed })
            await RestartAsync(restartRoot, point);
        Console.WriteLine("V2 publication: 11 publication failpoints, 7 process terminations including explicit closure");
    }

    [SupportedOSPlatform("windows")]
    internal static void CreatePrivate(string path)
    {
        using var id = WindowsIdentity.GetCurrent();
        var acl = new DirectorySecurity();
        acl.SetOwner(id.User!);
        acl.SetAccessRuleProtection(true, false);
        acl.AddAccessRule(new FileSystemAccessRule(id.User!, FileSystemRights.FullControl,
            InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
        new DirectoryInfo(path).Create(acl);
    }

    [SupportedOSPlatform("windows")]
    private static async Task RestartAsync(string directory, V2PublicationPoint point)
    {
        Guid operation = Guid.NewGuid();
        string marker = Path.Combine(directory, $"{operation:N}.test-marker");
        File.WriteAllText(marker, operation.ToString("N"));
        if (point >= V2PublicationPoint.Closing)
        {
            await RunChildAsync("close", point.ToString(), "CHECKPOINT", true);
            await RunChildAsync("close", "-", "Unused", false);
            await RunChildAsync("reconcile", "-", "Unused", false);
            Ensure(!File.Exists(Path.Combine(directory, $"{operation:N}.rhbackup")));
            return;
        }
        await RunChildAsync("crash", point.ToString(), "CHECKPOINT", kill: true);
        string expected = point >= V2PublicationPoint.Renamed ? "Verified" : "Uncertain";
        await RunChildAsync("reconcile", "-", expected, kill: false);
        await RunChildAsync("reconcile", "-", expected, kill: false);
        string target = Path.Combine(directory, $"{operation:N}.rhbackup");
        Ensure(File.Exists(target) == (expected == "Verified"));
        // Uncertain pre-rename results keep the staged archive available but never publish it.
        if (expected == "Uncertain")
            Ensure(File.Exists(Path.Combine(directory, $".radimhub-v2-{operation:N}.archive")));

        async Task RunChildAsync(string mode, string checkpoint, string expectedLine, bool kill)
        {
            var config = new ProcessStartInfo(Environment.ProcessPath!)
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true
            };
            if (Path.GetFileNameWithoutExtension(config.FileName).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
                config.ArgumentList.Add(typeof(V2PublicationTests).Assembly.Location);
            foreach (string value in new[] { directory, "--v2-publication-child", operation.ToString("N"), mode, checkpoint })
                config.ArgumentList.Add(value);
            using var child = Process.Start(config) ?? throw new IOException("Unable to start own publication child.");
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
            try
            {
                string? status = await child.StandardOutput.ReadLineAsync(timeout.Token);
                if (status != expectedLine)
                    throw new InvalidOperationException($"Expected {expectedLine} at {point}, child reported {status}.");
                if (kill)
                    child.Kill();
                await child.WaitForExitAsync(timeout.Token);
                Ensure(kill ? child.ExitCode != 0 : child.ExitCode == 0);
            }
            finally
            {
                if (!child.HasExited)
                {
                    child.Kill();
                    await child.WaitForExitAsync();
                }
            }
        }
    }

    internal static async Task<int> ChildAsync(string directory, string id, string mode, string point)
    {
        if (!OperatingSystem.IsWindows() || !Guid.TryParseExact(id, "N", out var operation) || operation.ToString("N") != id)
            return 2;
        using var lease = new PrivateBackupDirectory(directory);
        if (File.ReadAllText(Path.Combine(lease.Path, $"{id}.test-marker")) != id)
            return 2;
        var registry = Registry();
        if (mode == "reconcile")
        {
            Console.WriteLine((await BackupFiles.ReconcileV2Async(lease.Path, operation, registry, Token)).State);
            return 0;
        }
        if (mode == "close")
        {
            if (point != "-")
            {
                var prepared = await new BackupEngine(registry).ExportV2InternalAsync(Path.Combine(lease.Path, $"{id}.rhbackup"),
                    operation, fault: p => { if (p == V2PublicationPoint.Intent) throw new IOException("injected"); });
                Ensure(prepared.Local.State == V2PublicationState.Uncertain);
            }
            var closed = await BackupFiles.CloseUnusedAsync(lease.Path, operation, registry, Token, p =>
            {
                if (p.ToString() != point) return;
                Console.WriteLine("CHECKPOINT");
                Console.Out.Flush();
                Thread.Sleep(Timeout.Infinite);
            });
            Console.WriteLine(closed.State);
            return 0;
        }
        if (mode != "crash" || !Enum.TryParse<V2PublicationPoint>(point, out var selected))
            return 2;
        var engine = new BackupEngine(registry);
        var result = await engine.ExportV2InternalAsync(Path.Combine(lease.Path, $"{id}.rhbackup"), operation,
            fault: current =>
            {
                if (current != selected)
                    return;
                Console.WriteLine("CHECKPOINT");
                Console.Out.Flush();
                Thread.Sleep(Timeout.Infinite);
            });
        Console.WriteLine(result.Local.State);
        return 0;
    }

    private static BackupRegistry Registry() => new([BackupAdapter.Create("Fixture", 1,
        _ => ValueTask.FromResult(new Fixture("test-backup")))]);
    private sealed record Fixture(string Value);
}
