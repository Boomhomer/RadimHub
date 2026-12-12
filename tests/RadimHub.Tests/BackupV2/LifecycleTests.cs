using System.Diagnostics;
using System.Security.Cryptography;
using RadimHub.Backup;
using RadimHub.Restore;
using RadimHub.Shell.BackupV2;

// SPB-V2-07B-INT-4: one TaskService, gate and recovery owner per composition; recovery first on every start; Blocked or
// Deferred leaves only the read-only diagnostics; Dispose drains accepted work before it releases the protected tree; a
// killed own child process is recovered by restarting the same composition with its data, journal and hash intact.
internal static partial class BackupLab
{
    private static string Sha(string file) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file)));

    private static async Task LifecycleTests(bool child)
    {
        if (child) { await LifecycleChild(); return; }
        await Crash();
        await Drain();
        Blocked();
        ResumeRefusals();
    }

    // The child stops inside the transaction after the first apply step and waits to be killed by its parent.
    private static async Task LifecycleChild()
    {
        var lab = Lab.Create();
        string original = Sha(lab.Notes);
        var selection = lab.InspectSelection([BackupComponentIds.Kalendar]);
        await lab.Publish(selection, true, null);
        var plan = await lab.Preview(selection.File, selection.Ids, RestoreMode.Replace, false, []);
        lab.Coordinator.Checkpoint = (point, _) =>
        {
            if (point != RestorePoint.AfterApply) return;
            Console.WriteLine(Path.GetFileName(lab.Root) + "|" + original + "|" + Sha(lab.Notes));
            Console.Out.Flush();
            Thread.Sleep(Timeout.Infinite);
        };
        lab.Apply(plan, plan.ConfirmationHash, default);
        throw new InvalidOperationException("missing checkpoint");
    }

    private static async Task Crash()
    {
        var start = new ProcessStartInfo(Environment.ProcessPath!)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true
        };
        if (Path.GetFileNameWithoutExtension(start.FileName).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
            start.ArgumentList.Add(typeof(BackupLab).Assembly.Location);
        start.ArgumentList.Add("--backup-v2-lab");
        start.ArgumentList.Add("lifecycle-child");
        using var process = Process.Start(start)!;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        string line = await process.StandardOutput.ReadLineAsync(timeout.Token) ?? "";
        var parts = line.Split('|');
        Require(parts.Length == 3 && !process.HasExited, "child checkpoint " + line);
        // Mid-transaction: the live notes already differ from the original.
        Require(parts[1] != parts[2], "applied step");
        process.Kill(entireProcessTree: true);
        await process.WaitForExitAsync(timeout.Token);
        string root = Path.Combine(Lab.Output, parts[0]);
        var gate = new RestoreGate(Path.Combine(root, "recovery"));
        Require(Directory.Exists(gate.Pending) || File.Exists(gate.Active), "journal kept after kill");
        using (var resumed = V2Context.Resume(Lab.Grant, parts[0]))
        {
            Require(resumed.Startup.Outcome == RestoreOutcome.RolledBack && !resumed.Work.Blocked, "rollback " + resumed.Startup.Outcome);
            Require(Sha(resumed.Notes) == parts[1], "hash after rollback");
            var report = new V2Context.Reader(resumed).Journal().Value;
            var inventory = new V2Context.Reader(resumed).Inventory().Value;
            Console.WriteLine($"AFTER ROLLBACK journal={report?.Reason} state={report?.State} inventory={string.Join(",", inventory ?? [])}");
            Require(report != null && inventory != null, "journal evidence readable");
            resumed.Check();
        }
        using (var again = V2Context.Resume(Lab.Grant, parts[0]))
        {
            Require(again.Startup.Outcome == RestoreOutcome.Clean && Sha(again.Notes) == parts[1], "second start");
            // The same composition keeps working after recovery: a new verified manual backup.
            var selection = again.InspectSelection([BackupComponentIds.Shell]);
            Require((await again.Publish(selection, false, null)).State == V2PublicationState.Verified, "after restart");
        }
        Console.WriteLine("CRASH PASS rolled-back hash=" + parts[1][..12]);
    }

    // Dispose cancels accepted work but keeps the tree protected until that work has finished.
    private static async Task Drain()
    {
        var lab = Lab.Create();
        string root = lab.Root;
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var work = lab.Work.Run("Zkouška uzavření", async token =>
        {
            started.SetResult();
            try { await Task.Delay(Timeout.Infinite, token); }
            finally { await release.Task; }
            return 0;
        });
        await started.Task;
        try { await lab.Work.Run("Souběžná úloha", _ => Task.FromResult(0)); throw new Exception("reentry"); }
        catch (InvalidOperationException) { }
        lab.Dispose();
        await Task.Delay(200);
        Require(!lab.Drained.IsCompleted, "released under running work");
        // The root is still held: it cannot be renamed while the work drains.
        Reject(() => Directory.Move(root, root + "-moved"));
        release.SetResult();
        try { await work; } catch (OperationCanceledException) { }
        await lab.Drained.WaitAsync(TimeSpan.FromSeconds(30));
        try { lab.Check(); throw new Exception("disposed"); }
        catch (ObjectDisposedException) { }
        Console.WriteLine("DRAIN PASS");
    }

    // A start with unverifiable recovery evidence opens nothing that writes and changes no evidence.
    private static void Blocked()
    {
        string name;
        using (var lab = Lab.Create()) name = Path.GetFileName(lab.Root);
        string root = Path.Combine(Lab.Output, name);
        var gate = new RestoreGate(Path.Combine(root, "recovery"));
        Directory.CreateDirectory(gate.Pending);
        File.WriteAllText(RestoreJournal.JournalPath(gate.Pending), "{}");
        string before = Audit(Path.Combine(root, "recovery"));
        using var blocked = V2Context.Resume(Lab.Grant, name);
        Require(blocked.Startup.RequiresRecovery && blocked.Work.Blocked, "blocked " + blocked.Startup.Outcome);
        Reject(() => blocked.Check());
        Reject(() => blocked.InspectSelection([BackupComponentIds.Shell]));
        Require(new V2Context.Reader(blocked).Journal().Value?.Reason == "UnverifiedJournalOrMarker", "diagnostics only");
        using (var window = new V2Window(blocked))
            Require(window.Tabs.SelectedIndex == 3 && Enumerable.Range(0, 3).All(i => !window.Tabs.TabPages[i].Enabled) &&
                window.Tabs.TabPages[3].Enabled, "window opens diagnostics only");
        Require(before == Audit(Path.Combine(root, "recovery")), "evidence changed");
        Console.WriteLine("BLOCKED PASS " + blocked.Startup.Outcome);
    }

    // Resume refuses before recovery or any write: bad name, unknown root, recreated root, moved or broken marker, alias.
    private static void ResumeRefusals()
    {
        string name;
        using (var lab = Lab.Create()) name = Path.GetFileName(lab.Root);
        string root = Path.Combine(Lab.Output, name);
        string listing = string.Join("|", Directory.GetFileSystemEntries(Lab.Output).Order());
        foreach (var bad in new[] { "", "v2int-", name.ToUpperInvariant(), "v2int-" + Guid.NewGuid().ToString("D"), "..\\" + name,
            "v2int-" + Guid.NewGuid().ToString("N") })
            Reject(() => V2Context.Resume(Lab.Grant, bad).Dispose());
        Require(listing == string.Join("|", Directory.GetFileSystemEntries(Lab.Output).Order()), "refusal created");
        // A different object under the same name: move the original away and create a fresh private directory tree.
        string marker = Path.Combine(root, V2Context.MarkerName);
        byte[] saved = File.ReadAllBytes(marker);
        File.WriteAllText(marker, "{}");
        Reject(() => V2Context.Resume(Lab.Grant, name).Dispose());
        File.Delete(marker);
        Reject(() => V2Context.Resume(Lab.Grant, name).Dispose());
        File.WriteAllBytes(marker, saved);
        Directory.Move(Path.Combine(root, "stage"), Path.Combine(root, "stage-old"));
        RestoreGate.EnsurePrivateRoot(Path.Combine(root, "stage"), exclusive: true);
        string journal = Audit(Path.Combine(root, "recovery"));
        Reject(() => V2Context.Resume(Lab.Grant, name).Dispose());
        Require(journal == Audit(Path.Combine(root, "recovery")), "recovery ran before identity check");
        Directory.Delete(Path.Combine(root, "stage"));
        Directory.Move(Path.Combine(root, "stage-old"), Path.Combine(root, "stage"));
        // FIN-1: a version 1 marker carries no parent binding and is refused.
        var v1 = System.Text.Json.Nodes.JsonNode.Parse(saved)!.AsObject();
        Require(v1["Version"]!.GetValue<int>() == 2 && v1["Parent"]?["Path"]?.GetValue<string>() == "..", "marker version 2");
        v1["Version"] = 1;
        v1.Remove("Parent");
        File.WriteAllText(marker, v1.ToJsonString());
        Reject(() => V2Context.Resume(Lab.Grant, name).Dispose());
        File.WriteAllBytes(marker, saved);
        // FIN-1: the root moved below another valid private parent with its own grant is refused before recovery.
        string other = Path.Combine(Lab.Output, "v2parent-" + Guid.NewGuid().ToString("N"));
        RestoreGate.EnsurePrivateRoot(other, exclusive: true);
        var grant = V2Grant.ForSyntheticParent(other);
        Directory.Move(root, Path.Combine(other, name));
        string moved = Audit(Path.Combine(other, name, "recovery"));
        Reject(() => V2Context.Resume(grant, name).Dispose());
        Require(moved == Audit(Path.Combine(other, name, "recovery")), "moved root recovered");
        Directory.Move(Path.Combine(other, name), root);
        Directory.Delete(other);
        using (var ok = V2Context.Resume(Lab.Grant, name)) Require(ok.Startup.Outcome == RestoreOutcome.Clean, "restored tree");
        Console.WriteLine("RESUME REFUSALS PASS");
    }
}
