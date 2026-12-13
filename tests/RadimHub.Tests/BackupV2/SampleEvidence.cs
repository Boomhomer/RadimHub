using RadimHub.Shell.BackupV2;
using RadimHub.Backup;
using static RadimHub.Backup.AutomaticEvidence;

// Test input created before opening the window. No archive or migration operation is executed.
internal static class SampleEvidence
{
    internal static void Seed(V2Context lab, bool foreign = false)
    {
        lab.RequireOwned(lab.Managed);
        lab.SampleEvidence = true;
        File.WriteAllText(Path.Combine(lab.Root, "sample-evidence"), "fixture");
        var profile = foreign ? Guid.NewGuid() : lab.ProfileId;
        var root = AutomaticBackups.DirectoryIdentity(lab.Managed);
        var migration = Guid.NewGuid();
        var plan = DraftPage.Draft(lab.Engine.Registry, ManagedMode.Custom, [BackupComponentIds.Shell],
            "24", "10", "32768", false);
        var time = new DateTimeOffset(2026, 12, 12, 8, 0, 0, TimeSpan.Zero);
        var hash = Hash([1]);
        var old = new ManagedArtifact(Guid.NewGuid(), 1, 1024, hash, new(root.Volume, 1),
            true, null, null, null, null, [], [], null);
        var id = Guid.NewGuid();
        var operation = Guid.NewGuid();
        var receipt = new V2Receipt(1, operation, id, ManagedArtifact.NameOf(operation), new(root.Volume, 2), 4096, hash, true);
        var item = new ManagedArtifact(id, 2, receipt.Length, hash, receipt.Identity, false, plan.Id, plan.Scope, time,
            receipt, [new(BackupComponentIds.Shell, 1, BackupComponentStatus.Supported)], [],
            new(Guid.NewGuid(), MirrorState.NeedsDecision, 4, null, new(root.Volume, 3), null));
        var open = new List<UnresolvedOperation>
        {
            new(UnresolvedOperation.Removal, Guid.NewGuid(), plan.Id, 1, plan.Scope, time, "held", 0, id, true)
        };
        // Logically reach the shared ceiling without allocating physical archives.
        long remaining = TotalBudget - old.Size - item.Size;
        while (remaining > 0)
        {
            long bytes = Math.Min(remaining, 1L << 30);
            open.Add(new(UnresolvedOperation.Capture, Guid.NewGuid(), plan.Id, 1, plan.Scope, time, "uncertain", bytes, null, false));
            remaining -= bytes;
        }
        string path = Path.Combine(lab.Managed, "automatic-state.json");
        using var file = LocalBackupFile.CreateOwned(path);
        var self = LocalBackupFile.Identify(file.SafeFileHandle, path);
        var state = new ManagedIndex(2, profile, root, self, migration, 1, null, [old, item],
            [new(plan, time, null, null, 0, true)], new(Guid.NewGuid(), plan.Id, 1, plan.Scope, time, 1024), null, [.. open]);
        byte[] bytesOfState = Pack(state);
        file.Write(bytesOfState);
        var candidate = new { Identity = self, Length = bytesOfState.Length, Digest = Hash(bytesOfState) };
        byte[] intent = Encode(new { Version = 1, Profile = profile, Operation = migration, Root = root,
            Source = (object?)null, Copy = (object?)null, Candidate = candidate });
        void Write(string name, byte[] data)
        {
            using var output = LocalBackupFile.CreateOwned(Path.Combine(lab.Managed, name));
            output.Write(data);
        }
        Write(".managed-migration.intent", intent);
        Write(".managed-migration.commit", Encode(new { Operation = migration, IntentHash = Hash(intent) }));
        Write($".radimhub-v2-{Guid.NewGuid():N}.archive", [1, 2]);
    }
}
