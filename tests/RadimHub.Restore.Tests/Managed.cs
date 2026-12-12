using RadimHub.Backup;
using RadimHub.Restore;
using static DiskPreviewTests;

internal static partial class TransactionTests
{
    private static readonly Guid Profile = Guid.Parse("63252c98-b885-4fa7-8981-397803d63720");
    private static readonly Guid Plan = Guid.Parse("ee74bb7b-d2e7-401e-9487-5583d37902e3");
    private static BackupEngine NotesEngine(RestoreGate gate) => new(new([
        BackupAdapter.Create("Notes", 1, _ => ValueTask.FromResult(new { value = "new" }))]), null, gate.EnterWriter);

    private static QualificationWorkspace Workspace(AutomaticBackups owner, string root) =>
        QualificationWorkspace.CreateSynthetic(owner, Profile, new RestoreGate(Path.Combine(root, "capture")),
            Path.GetDirectoryName(Path.GetFullPath(root))!);

    private static void WorkspaceOwnership(AutomaticBackups owner, string root)
    {
        var clean = Workspace(owner, root);
        string file = Path.Combine(clean.Targets, "single.txt");
        clean.SeedTarget(file, "owned"u8);
        clean.RequireTarget(file);
        Reject(() => Directory.Move(clean.Targets, clean.Targets + ".old"));
        clean.Dispose();
        Require(!clean.Residue && !Directory.Exists(clean.Root));

        var space = Workspace(owner, root);
        using var sentinel = Workspace(owner, root);
        string outside = Path.Combine(sentinel.Targets, "readonly.txt");
        File.WriteAllText(outside, "original");
        File.SetAttributes(outside, FileAttributes.ReadOnly);
        string link = Path.Combine(space.Targets, "linked.txt");
        Require(CreateHardLinkW(link, outside, IntPtr.Zero));
        string owned = Path.Combine(space.Targets, "owned.txt");
        space.SeedTarget(owned, "inside"u8);
        string other = Path.Combine(root, "second-link");
        Require(CreateHardLinkW(other, owned, IntPtr.Zero));
        string unknown = Path.Combine(space.Targets, "foreign.txt");
        File.WriteAllText(unknown, "foreign");
        Reject(() => space.RequireTarget(unknown));
        Reject(() => space.RequireTarget(owned));
        Reject(() => space.RequireTarget(link));
        string locked = Path.Combine(space.Targets, "locked.txt");
        space.SeedTarget(locked, "locked"u8);
        using var hold = File.Open(locked, FileMode.Open, FileAccess.Read, FileShare.None);
        Reject(() => space.RequireTarget(locked));
        var before = Snapshot(outside);
        space.Dispose();
        Require(space.Residue && File.Exists(locked) && File.Exists(unknown) && File.Exists(link) &&
            File.Exists(owned) && File.Exists(other) && Snapshot(outside) == before && File.ReadAllText(outside) == "original");
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetFileInformationByHandle(Microsoft.Win32.SafeHandles.SafeFileHandle handle,
        [System.Runtime.InteropServices.Out] uint[] information);

    private static string Snapshot(string path)
    {
        using var handle = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        var info = new uint[13]; // BY_HANDLE_FILE_INFORMATION including all timestamps, volume and file index
        Require(GetFileInformationByHandle(handle, info) && info[10] == 2);
        return string.Join(",", info) + new FileInfo(path).GetAccessControl().GetSecurityDescriptorSddlForm(
            System.Security.AccessControl.AccessControlSections.Owner | System.Security.AccessControl.AccessControlSections.Group |
            System.Security.AccessControl.AccessControlSections.Access);
    }

    private static async Task Qualify(string root, AutomaticBackups owner, BackupEngine engine, ManagedCoverage proof, ManagedArtifact item)
    {
        using var workspace = Workspace(owner, root);
        var gate = new RestoreGate(workspace.Recovery);
        string path = Path.Combine(root, "managed", item.Name);
        string target = Path.Combine(workspace.Targets, "notes.txt");
        workspace.SeedTarget(target, "old"u8);
        var planner = new RestorePlanner(engine, [new Notes("A.notes", target)]);
        var coordinator = new RestoreCoordinator(gate, planner);
        if (item.Format == 1)
        {
            var plan = planner.Preview(File.ReadAllBytes(path), ["Notes"], RestoreMode.Replace);
            Expect(coordinator.Apply(plan, plan.ConfirmationHash), RestoreOutcome.Committed);
        }
        else
        {
            await using var preview = await planner.PreviewV2Async(path, workspace.Staging, gate.Root, ["Notes"], RestoreMode.Replace);
            proof.Qualify(coordinator, preview, workspace);
            Require(proof.Covers(item));
        }
        Require(File.ReadAllText(target) == "new");
    }

    // R13-E: qualification refuses everything outside a workspace it did not create, before any claim or write.
    internal static async Task QualificationIsolation(string root)
    {
        root = Path.GetFullPath(root);
        var (owner, coverage) = await Prepare(root, ManagedMode.Custom, 1);
        var item = owner.InspectManaged(Profile).Backups.Last();
        string archive = Path.Combine(root, "managed", item.Name);
        var engine = NotesEngine(new RestoreGate(Path.Combine(root, "capture")));
        var protectedGate = new RestoreGate(Path.Combine(root, "capture"));
        string parent = Path.GetDirectoryName(root)!;
        Reject(() => QualificationWorkspace.CreateSynthetic(owner, Profile, protectedGate, root).Dispose());
        Reject(() => QualificationWorkspace.CreateSynthetic(owner, Profile, protectedGate, root.ToUpperInvariant()).Dispose());
        Reject(() => QualificationWorkspace.CreateSynthetic(owner, Profile, protectedGate, Path.Combine(root, "managed")).Dispose());
        Reject(() => QualificationWorkspace.CreateSynthetic(owner, Profile, protectedGate, parent, parent).Dispose());
        Reject(() => QualificationWorkspace.CreateSynthetic(owner, Profile, protectedGate, parent, @"\\?\" + root).Dispose());
        WorkspaceOwnership(owner, root);
        string live = Path.Combine(root, "live.txt");
        string outside = Path.Combine(root, "outside");
        CreatePrivate(outside);
        using var workspace = Workspace(owner, root);
        string junction = Path.Combine(workspace.Targets, "alias");
        // A junction needs no privilege; it is the alias a caller could slip under the targets directory.
        using (var mklink = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe") { ArgumentList = { "/c", "mklink", "/J", junction, outside }, CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true })!)
        {
            mklink.WaitForExit();
            Require(mklink.ExitCode == 0 && Directory.Exists(junction));
        }
        async Task Refused(string target, string gateRoot, string stage, ManagedCoverage proof)
        {
            File.WriteAllText(live, "live");
            if (target != live && Directory.Exists(Path.GetDirectoryName(target))) File.WriteAllText(target, "old");
            var gate = new RestoreGate(gateRoot);
            var planner = new RestorePlanner(engine, [new Notes("A.notes", target)]);
            await using var preview = await planner.PreviewV2Async(archive, stage, gate.Root, ["Notes"], RestoreMode.Replace);
            Reject(() => proof.Qualify(new RestoreCoordinator(gate, planner), preview, workspace));
            Require(!proof.Covers(item) && File.ReadAllText(live) == "live" &&
                (target == live || !File.Exists(target) || File.ReadAllText(target) == "old"));
        }
        var fresh = new ManagedCoverage();
        await Refused(live, workspace.Recovery, workspace.Staging, fresh);
        // An alias under Targets is refused by the workspace itself (preview storage checks refuse it independently).
        File.WriteAllText(Path.Combine(outside, "notes.txt"), "old");
        Reject(() => workspace.RequireTarget(Path.Combine(junction, "notes.txt")));
        Reject(() => workspace.RequireTarget(Path.Combine(junction, "deeper", "notes.txt")));
        Reject(() => workspace.RequireTarget(Path.Combine(workspace.Targets, "..", "recovery", "x.txt")));
        Reject(() => workspace.RequireTarget(workspace.Targets));
        Reject(() => workspace.RequireRoot(Path.Combine(workspace.Recovery, "nested"), workspace.Recovery));
        await Refused(Path.Combine(workspace.Root, "notes.txt"), workspace.Recovery, workspace.Staging, fresh);
        await Refused(Path.Combine(workspace.Targets, "notes.txt"), Path.Combine(root, "restore"), workspace.Staging, fresh);
        await Refused(Path.Combine(workspace.Targets, "notes.txt"), workspace.Recovery, Path.Combine(root, "stage"), fresh);
        // A coordinator whose planner differs from the preview's is refused as well.
        string good = Path.Combine(workspace.Targets, "notes.txt");
        var goodGate = new RestoreGate(workspace.Recovery);
        var goodPlanner = new RestorePlanner(engine, [new Notes("A.notes", good)]);
        await using (var preview = await goodPlanner.PreviewV2Async(archive, workspace.Staging, goodGate.Root, ["Notes"], RestoreMode.Replace))
            Reject(() => fresh.Qualify(new RestoreCoordinator(goodGate, new RestorePlanner(engine, [new Notes("A.notes", good)])),
                preview, workspace));
        Require(!fresh.Covers(item) && coverage.Covers(item));
        string kept = workspace.Root;
        workspace.Dispose();
        Require(workspace.Residue && Directory.Exists(kept) && Directory.Exists(junction));
        Require(File.ReadAllText(Path.Combine(outside, "notes.txt")) == "old" && File.ReadAllText(live) == "live");
    }

    private static async Task<(AutomaticBackups Owner, ManagedCoverage Coverage)> Prepare(string root, ManagedMode mode, int count)
    {
        string path = Path.Combine(root, "managed");
        CreatePrivate(path);
        CreatePrivate(Path.Combine(root, "stage"));
        CreatePrivate(Path.Combine(root, "restore"));
        var engine = NotesEngine(new RestoreGate(Path.Combine(root, "capture")));
        var owner = new AutomaticBackups(engine, path);
        await owner.RunIfDueAsync(new() { Enabled = true });
        var state = owner.MigrateManaged(Profile);
        var proof = new ManagedCoverage();
        await Qualify(root, owner, engine, proof, state.Backups.Single());
        var (hours, copies, bytes) = mode switch
        {
            ManagedMode.Configuration => (24, 10, 1L << 30),
            ManagedMode.Complete => (336, 3, 30L << 30),
            _ => (1, 1, 1L << 30)
        };
        owner.ConfigureManaged(Profile, 1, new(Plan, 1, mode, ["Notes"], true, hours, copies, bytes, false, null, [1]));
        for (int i = 0; i < count; i++)
        {
            // R13-D1: a further copy over Count needs coverage that already proves the older one can go.
            var run = (await owner.RunManagedAsync(Profile, Plan, default, proof)).Single();
            Require(run.Outcome == LocalOutcome.Verified);
            await Qualify(root, owner, engine, proof, run.Artifact!);
        }
        return (owner, proof);
    }

    internal static async Task Managed(string root)
    {
        foreach (var mode in Enum.GetValues<ManagedMode>())
            await Prepare(Directory.CreateDirectory(Path.Combine(root, mode.ToString())).FullName, mode, 1);
    }

    internal static async Task Retention(string root)
    {
        root = Path.GetFullPath(root);
        var (owner, coverage) = await Prepare(root, ManagedMode.Custom, 2);
        var state = owner.InspectManaged(Profile);
        var old = state.Backups[1];
        var keep = state.Backups[2];
        string path = Path.Combine(root, "managed");
        string target = Path.Combine(path, old.Name);
        string replacement = Path.Combine(path, keep.Name);
        string sentinel = Path.Combine(path, "manual.rhbackup");
        File.WriteAllText(sentinel, "protected");
        var pinned = owner.PinManaged(Profile, state.Revision, old.Id, true);
        Require(await owner.RetainManagedAsync(Profile, state.Revision, coverage) == RetentionStatus.Blocked);
        Require(await owner.RetainManagedAsync(Profile, pinned.Revision, coverage) == RetentionStatus.Satisfied);
        state = owner.PinManaged(Profile, pinned.Revision, old.Id, false);
        Require(await owner.RetainManagedAsync(Profile, state.Revision, new ManagedCoverage()) == RetentionStatus.Blocked);
        async Task Refused()
        {
            try { await owner.RetainManagedAsync(Profile, state.Revision, coverage); }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                Require(File.Exists(target) && owner.InspectManaged(Profile).Revision == state.Revision);
                return;
            }
            throw new Exception("Unsafe deletion");
        }
        using (await owner.OpenManagedAsync(Profile, old.Id)) await Refused();
        File.Move(replacement, replacement + ".saved");
        await Refused();
        File.Copy(replacement + ".saved", replacement);
        await Refused();
        File.Move(replacement, replacement + ".foreign");
        File.Move(replacement + ".saved", replacement);
        Require(CreateHardLinkW(target + ".link", target, IntPtr.Zero));
        await Refused();
        File.Delete(target + ".link");
        owner.Available = _ => 0;
        await Refused();
        owner.Available = null;
        owner.Checkpoint = point =>
        {
            if (point == ManagedPoint.RemovalIntent) owner.Available = _ => 0;
        };
        try { await owner.RetainManagedAsync(Profile, state.Revision, coverage); throw new Exception("No capacity refusal"); }
        catch (IOException) { Require(owner.InspectManaged(Profile).Deleting != null && File.Exists(target)); }
        owner.Available = null;
        File.Move(target, target + ".saved");
        File.Copy(target + ".saved", target);
        Require(await owner.RecoverRemovalAsync(Profile) == RetentionStatus.Uncertain);
        File.Move(target, target + ".other");
        File.Move(target + ".saved", target);
        Require(await owner.RecoverRemovalAsync(Profile) == RetentionStatus.Blocked);
        state = owner.InspectManaged(Profile);
        Require(state.Deleting == null);
        // R13-C: the target disappears after the removal intent but without its proof.
        owner.Checkpoint = point => { if (point == ManagedPoint.RemovalIntent) throw new IOException("injected"); };
        try { await owner.RetainManagedAsync(Profile, state.Revision, coverage); throw new Exception("No interruption"); }
        catch (IOException) { }
        owner.Checkpoint = null;
        var removal = owner.InspectManaged(Profile).Deleting!;
        File.Move(target, target + ".away");
        Require(await owner.RecoverRemovalAsync(Profile) == RetentionStatus.NeedsDecision);
        var held = owner.InspectManaged(Profile);
        var open = held.Open.Single();
        Require(held.Deleting == null && open.Kind == "removal" && open.Operation == removal.Operation && open.Artifact == old.Id &&
            open.Reason == "unproven-" + removal.Reason && held.Backups.Any(b => b.Id == old.Id));
        Require(await owner.RetainManagedAsync(Profile, held.Revision, coverage) == RetentionStatus.NeedsDecision);
        File.WriteAllText(target, "foreign");
        Reject(() => owner.DecideManagedAsync(Profile, held.Revision, open.Operation,
            AutomaticBackups.ManagedDecision.Reconcile).GetAwaiter().GetResult());
        Require(File.ReadAllText(target) == "foreign" && owner.InspectManaged(Profile).Revision == held.Revision);
        File.Delete(target);
        File.Move(target + ".away", target);
        Require((await owner.DecideManagedAsync(Profile, held.Revision, open.Operation, AutomaticBackups.ManagedDecision.Reconcile))
            .Outcome == LocalOutcome.Verified);
        state = owner.InspectManaged(Profile);
        Require(state.Unresolved == null && state.Backups.Any(b => b.Id == old.Id));
        owner.Checkpoint = point =>
        {
            if (point != ManagedPoint.RemovalIntent) return;
            Reject(() => owner.PinManaged(Profile, state.Revision, old.Id, true));
            Reject(() => Directory.Move(path, path + ".elsewhere"));
            Reject(() => File.Move(target, target + ".elsewhere"));
        };
        Require(await owner.RetainManagedAsync(Profile, state.Revision, coverage) == RetentionStatus.Satisfied);
        Require(!File.Exists(target) && File.ReadAllText(sentinel) == "protected");
        foreach (var b in owner.InspectManaged(Profile).Backups)
            using (await owner.OpenManagedAsync(Profile, b.Id)) Require(b.Id == keep.Id || b.Format == 1);
    }

    private static async Task<int> RemovalChild(string root, string point)
    {
        if (point == "managed-recover")
        {
            var owner = new AutomaticBackups(NotesEngine(new RestoreGate(Path.Combine(root, "capture"))), Path.Combine(root, "managed"));
            await owner.RecoverRemovalAsync(Profile);
            return 0;
        }
        var (backups, proof) = await Prepare(root, ManagedMode.Custom, 2);
        backups.Checkpoint = p =>
        {
            if ("managed-" + p != point) return;
            Console.WriteLine("STOP " + point);
            Console.Out.Flush();
            Thread.Sleep(60000);
            throw new TimeoutException();
        };
        await backups.RetainManagedAsync(Profile, backups.InspectManaged(Profile).Revision, proof);
        throw new Exception("Expected stop");
    }

    internal static async Task RemovalCrash(string root)
    {
        foreach (var p in new[] { ManagedPoint.BeforeRemoval, ManagedPoint.RemovalIntent, ManagedPoint.Removed,
                     ManagedPoint.RemovalProved, ManagedPoint.RemovalCommitted })
        {
            string dir = Directory.CreateDirectory(Path.Combine(root, p.ToString())).FullName;
            await Run(dir, "managed-" + p, true);
            var owner = new AutomaticBackups(NotesEngine(new RestoreGate(Path.Combine(dir, "capture"))), Path.Combine(dir, "managed"));
            var before = owner.InspectManaged(Profile);
            if (p == ManagedPoint.RemovalProved)
            {
                string path = Path.Combine(dir, "managed", before.Backups[1].Name);
                File.WriteAllText(path, "foreign");
                await Run(dir, "managed-recover", false);
                Require(owner.InspectManaged(Profile).Deleting != null && File.ReadAllText(path) == "foreign");
                File.Move(path, path + ".sentinel");
            }
            for (int i = 0; i < 2; i++)
            {
                await Run(dir, "managed-recover", false);
                var state = owner.InspectManaged(Profile);
                // R13-C: after a kill between deletion and its proof the removal is an isolated decision, never a
                // whole-profile block, and the missing item stays recorded.
                Require(state.Deleting == null && (state.Open.SingleOrDefault() is { Kind: "removal", Acknowledged: false } u
                    ? p == ManagedPoint.Removed && u.Artifact == before.Backups[1].Id && u.Operation == before.Deleting?.Operation
                    : p != ManagedPoint.Removed));
                Require(state.Backups.Length == (p >= ManagedPoint.RemovalProved ? 2 : 3));
                foreach (var item in new[] { before.Backups.First(), before.Backups.Last() })
                    using (await owner.OpenManagedAsync(Profile, item.Id)) Require(state.Backups.Any(b => b.Identity == item.Identity));
            }
            if (p == ManagedPoint.Removed) await Undecided(owner, dir);
        }
    }

    private static async Task Undecided(AutomaticBackups owner, string dir)
    {
        var state = owner.InspectManaged(Profile);
        var open = state.Open.Single();
        var all = state.Backups.Select(b => b.Id).ToHashSet();
        var files = Directory.GetFiles(Path.Combine(dir, "managed")).Order().ToArray();
        var proposal = ManagedRetention.Plan(state, all);
        Require(proposal.Status == RetentionStatus.NeedsDecision && proposal.Rows.All(r => !r.Remove) &&
            proposal.Rows.Single(r => r.Artifact.Id == open.Artifact).Reason == "unresolved");
        // The same plan waits for the decision; the result is no capture and no change.
        Require((await owner.RunManagedAsync(Profile, Plan, default)).Count == 0);
        Require((await owner.DecideManagedAsync(Profile, state.Revision, open.Operation, AutomaticBackups.ManagedDecision.Reconcile))
            .Outcome == LocalOutcome.NeedsDecision && owner.InspectManaged(Profile).Revision == state.Revision);
        Reject(() => owner.DecideManagedAsync(Profile, state.Revision + 1, open.Operation,
            AutomaticBackups.ManagedDecision.Retain).GetAwaiter().GetResult());
        await owner.DecideManagedAsync(Profile, state.Revision, open.Operation, AutomaticBackups.ManagedDecision.Retain);
        var kept = owner.InspectManaged(Profile);
        var after = ManagedRetention.Plan(kept, all);
        Require(kept.Open.Single() == open with { Acknowledged = true } && kept.Backups.Length == state.Backups.Length &&
            after.Status != RetentionStatus.NeedsDecision && after.Rows.Single(r => r.Artifact.Id == open.Artifact) is { Remove: false, Reason: "unresolved" });
        // The plan is past its Count with the held item, so it waits; an independent plan captures within the budget.
        Require((await owner.RunManagedAsync(Profile, Plan, default)).Single() is { Outcome: LocalOutcome.NeedsDecision, Reason: "count-limit" });
        var independent = new ManagedPlan(Guid.NewGuid(), 1, ManagedMode.Configuration, ["Notes"], true, 24, 10, 1L << 30, false, null, [1]);
        owner.ConfigureManaged(Profile, kept.Revision, independent);
        Require((await owner.RunManagedAsync(Profile, independent.Id, default)).Single() is { Outcome: LocalOutcome.Verified } run &&
            run.Plan == independent.Id);
        Require(files.All(File.Exists));
    }
}
