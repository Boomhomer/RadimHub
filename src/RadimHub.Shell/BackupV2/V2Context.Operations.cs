using System.Security.Cryptography;
using RadimHub.Backup;
using RadimHub.Backup.V2;
using RadimHub.Contracts;
using RadimHub.Modules.Kalendar.Data;
using RadimHub.Modules.XmlFeedExplorer;
using RadimHub.Restore;
using static RadimHub.Backup.BackupComponentIds;

namespace RadimHub.Shell.BackupV2;

/// <summary>A single read with its own time; independent reads are not one transaction.</summary>
internal sealed record Observation<T>(DateTimeOffset At, T? Value) where T : class;

internal sealed partial class V2Context
{
    // ---- Manual backup (07A-2) ----

    internal sealed record Review(string[] Ids, string File, string Revision, XmlBackupReview? XmlSnapshot);
    private int _number;
    internal string Next => Path.Combine(Archives, $"zkouska-{_number + 1:000}.rhbackup");
    private readonly Dictionary<string, V2Receipt> _published = new(StringComparer.Ordinal);
    internal IReadOnlyCollection<string> Published => _published.Keys;

    internal Review InspectSelection(string[] ids)
    {
        Check();
        Engine.Registry.Select(ids);
        var xml = ids.Contains(XmlFeedExplorer) ? XmlFeedExplorerBackup.Review(Xml) : null;
        // Calendar has a real, published document. Never infer a revision from timestamps.
        string revision = ids.Contains(Kalendar) ? Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Calendar))) : "";
        return new(ids.ToArray(), Next, revision, xml);
    }

    internal async Task<V2PublicationResult> Publish(Review seen, bool acceptSaved, string? approved,
        CancellationToken token = default, Action<V2PublicationPoint>? fault = null)
    {
        if (seen.Ids.Contains(Kalendar) && !acceptSaved) throw new InvalidDataException("Neuložený koncept.");
        var now = InspectSelection(seen.Ids);
        if (seen.File != now.File || now.Revision != seen.Revision ||
            now.XmlSnapshot?.Fingerprint != seen.XmlSnapshot?.Fingerprint ||
            (now.XmlSnapshot is { Text.Count: > 0 } xml && approved != xml.Fingerprint))
            throw new InvalidDataException("Změněný výběr nebo chybějící souhlas.");
        Approval = approved;
        _number++;
        try
        {
            var result = await Engine.ExportV2InternalAsync(now.File, Guid.NewGuid(), now.Ids, token: token, fault: fault);
            if (result.Local is { State: V2PublicationState.Verified, Receipt.Completed: true, Archive: not null })
                _published.Add(now.File, result.Local.Receipt);
            return result.Local;
        }
        finally { Approval = null; }
    }

    // ---- Verification and preview (07A-4) ----

    private V2Receipt Receipt(string file) =>
        _published.TryGetValue(file, out var proof) && proof.Completed && file == Path.Combine(Archives, proof.FileName)
            ? proof : throw new InvalidDataException("Neznámý zdroj.");

    internal async Task<VerifiedBackup> Verify(string file, CancellationToken token)
    {
        var proof = Receipt(file);
        Check();
        await using var stable = BackupContentReader.OpenStableFile(file);
        if (LocalBackupFile.Identify(stable.SafeFileHandle, file) != proof.Identity ||
            stable.Length != proof.Length || await DiskRestoreWorkspace.HashAsync(stable, token) != proof.Sha256)
            throw new RestorePlanChangedException();
        stable.Position = 0;
        var archive = await new BackupContentReader(Engine.Registry).ReadStableAsync(stable, null, token);
        if (archive.BackupId != proof.BackupId) throw new RestorePlanChangedException();
        return archive;
    }

    private void RequireSource(V2RestorePreview plan)
    {
        var receipt = Receipt(plan.SourcePath);
        if (plan.Owner != Planner || plan.RecoveryRoot != Recovery || plan.StagingRoot != Stage ||
            plan.Source != new V2SourceSeal(receipt.BackupId, receipt.Identity, receipt.Length, receipt.Sha256))
            throw new RestorePlanChangedException();
    }

    internal async Task<V2RestorePreview> Preview(string file, string[] ids, RestoreMode mode, bool omit,
        RestoreResolution[] choices, CancellationToken token = default, TimeProvider? clock = null)
    {
        Receipt(file);
        Check(omit);
        var plan = await Planner.PreviewV2Async(file, Stage, Recovery, ids, mode,
            omit ? [CalendarTransfer.LayoutTargetId] : [], choices, token: token, clock: clock);
        try
        {
            RequireSource(plan);
            return plan;
        }
        catch { await plan.DisposeAsync(); throw; }
    }

    // ---- Confirmation and transaction (07A-5) ----

    internal void RequireTarget(string file)
    {
        if (!Path.IsPathFullyQualified(file) || !file.StartsWith(Target + Path.DirectorySeparatorChar, StringComparison.Ordinal) ||
            file != Path.GetFullPath(file) || file.AsSpan(2).Contains(':'))
            throw new InvalidDataException("Cizí cíl.");
        // Registered targets may create a missing library folder. Every existing ancestor
        // down to the registered module root must resolve to its exact, unredirected path.
        var parent = Path.GetDirectoryName(file)!;
        while (!_owned.ContainsKey(parent))
        {
            if (RestoreGate.Exists(parent))
            {
                using var lease = LocalBackupFile.HoldDirectory(parent);
            }
            parent = Path.GetDirectoryName(parent) ?? throw new InvalidDataException();
        }
        RequireOwned(parent);
        if (RestoreGate.Exists(file))
        {
            using var stable = BackupContentReader.OpenStableFile(file);
        }
    }

    internal V2RestoreResult Apply(V2RestorePreview plan, string confirmed, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        RequireSource(plan);
        plan.RequireConfirmation(confirmed);
        Check(plan.Omitted.Count > 0);
        ValidateTargets(plan);
        return Commit(plan, confirmed, token);
    }

    /// <summary>Every target of the plan must have a documented location inside the owned target profile.</summary>
    internal void ValidateTargets(V2RestorePreview plan)
    {
        foreach (var step in plan.LegacyProjection.Steps)
            RequireTarget(step.Target switch
            {
                DocumentRestoreTarget document => document.FilePath,
                IReadOnlyPreviewCapacity { LivePath: { } path } => path,
                IRestoreCapacity => step.Target.StorageIdentity,
                _ => throw new InvalidDataException()
            });
        foreach (var step in plan.Disk)
            RequireTarget(step.Target is IDiskTransactionTarget target ? target.LivePath : throw new InvalidDataException());
    }

    /// <summary>True when every step of the plan has a location the transaction can verify (otherwise preview only).</summary>
    internal static bool Locatable(IRestoreTarget target) =>
        target is DocumentRestoreTarget or IReadOnlyPreviewCapacity { LivePath: not null } or IRestoreCapacity;

    private V2RestoreResult Commit(V2RestorePreview plan, string confirmed, CancellationToken token)
    {
        try
        {
            var result = Coordinator.ApplyV2(plan, confirmed, token);
            Observe(result.Transaction);
            return result;
        }
        catch
        {
            // Do not infer the result from a thrown callback, especially around journal publication.
            try { RestoreGate.RequireNoPendingRecovery(Recovery); }
            catch { Work.Blocked = true; }
            throw;
        }
    }

    internal void Observe(RestoreResult result)
    {
        if (result.RequiresRecovery) Work.Blocked = true;
    }

    // ---- Read-only probes (07B-RO, INT-3) ----

    /// <summary>
    /// Every probe re-checks the owned tree, needs an existing restore.lock (never creates one) and reports unavailability
    /// instead of an exception. Nothing here repairs, migrates, retries, deletes or creates.
    /// </summary>
    internal sealed class Reader
    {
        private readonly V2Context _owner;
        internal Reader(V2Context owner) => _owner = owner ?? throw new ArgumentNullException(nameof(owner));

        private Observation<T> Observe<T>(Func<T> read) where T : class
        {
            var time = DateTimeOffset.UtcNow;
            try
            {
                _owner.InspectTree(false);
                if (!File.Exists(Path.Combine(_owner.Recovery, "restore.lock"))) return new(time, null);
                return new(time, read());
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException
                or InvalidOperationException or ArgumentException or OverflowException or System.Text.Json.JsonException)
            { return new(time, null); }
        }

        private AutomaticBackups Evidence => new(_owner.Engine, _owner.Managed);
        internal Observation<ManagedIndex> Index() => Observe(() => Evidence.InspectManaged(_owner.ProfileId));
        internal Observation<ManagedFootprint> Space() => Observe(() => Evidence.DescribeManaged(_owner.ProfileId));
        internal Observation<RecoveryReport> Journal() => Observe(_owner.Coordinator.Diagnose);
        internal Observation<RecoveryArtifactKind[]> Inventory() => Observe(() =>
            RecoveryArtifacts.Inspect(new RestoreGate(_owner.Recovery)).Select(a => a.Kind).ToArray());
        /// <summary>Free space of the profile's volume for the current user; a reading, never a write permission.</summary>
        internal Observation<FreeSpace> Volume() => Observe(() => new FreeSpace(new DriveInfo(Path.GetPathRoot(_owner.Root)!).AvailableFreeSpace));
    }

    internal sealed record FreeSpace(long Bytes);

    internal string Jobs()
    {
        var entries = _tasks.Snapshot.TakeLast(12).Reverse().Select(job =>
        {
            string state = job.State switch
            {
                WorkState.Running => "probíhá", WorkState.Canceled => "zrušena",
                WorkState.Failed => "selhala", _ => "dokončena"
            };
            // Only our local adapters supply presentation text. Never include a raw exception.
            string? detail = job.Name is "Ruční záloha" or "Obnovuji testovací data"
                ? _tasks.GetDetail(job.Id)?.Split('\n')[0].Trim() : null;
            return $"{job.Name}  •  úloha {state}" + (detail == null ? "" : $"  •  {detail}");
        }).ToArray();
        return "Úlohy této relace  •  posledních 12, nejnovější nahoře\n" +
            (entries.Length == 0 ? "Dosud žádné úlohy." : string.Join("\n", entries)) +
            "\nDokončení úlohy nedokládá úplnost dat. Externí přenos nebyl vyžádán.";
    }
}
