using System.Diagnostics;
using System.Security.Cryptography;
using RadimHub.Backup;
using RadimHub.Core;
using RadimHub.Integration;
using RadimHub.Modules.Kalendar.Data;
using RadimHub.Modules.XmlFeedExplorer;
using RadimHub.Restore;

internal static class CalendarTransaction
{
    private sealed class Provider(BackupAdapter adapter, IEnumerable<IRestoreTarget> targets,
        IComponentRestorePlanner? planner = null) : IComponentDataProvider
    {
        public string ComponentId => adapter.Id;
        public void Register(ComponentData registration)
        {
            registration.AddBackup(adapter);
            foreach (var target in targets) registration.AddRestore(target);
            if (planner != null) registration.AddRestorePlanner(planner);
        }
    }

    private static readonly string[] Selected = [BackupComponentIds.Kalendar, BackupComponentIds.XmlFeedExplorer];

    private static RecoveryLifecycle Start(string root, TaskService tasks, RestoreOutcome expected)
    {
        string calendar = Path.Combine(root, "Calendar"), xml = Path.Combine(root, "Synapse");
        var (planner, targets) = XmlFeedExplorerRestore.Component(xml, [root]);
        var registry = new ComponentRegistry([
            new Provider(CalendarTransfer.Backup(calendar), CalendarTransfer.RestoreTargets(calendar)),
            new Provider(XmlFeedExplorerBackup.Create(xml), targets, planner)]);
        var lifecycle = new RecoveryLifecycle(Gate(root), registry, Selected, tasks);
        var (result, host) = RecoveryStartup.Start(lifecycle, () => new object());
        if (result.Outcome != expected || host == null) throw new Exception($"Startup {result.Outcome}", result.Failure);
        return lifecycle;
    }

    private static RestoreGate Gate(string root) => new(Path.Combine(root, "Recovery"));

    private static Task<V2RestorePreview> Preview(string root, RestorePlanner planner, RestoreMode mode, bool omit = true) =>
        planner.PreviewV2Async(Path.Combine(root, "backup.rhbackup"), Path.Combine(root, "Stage"), Gate(root).Root,
            Selected, mode, omit ? [CalendarTransfer.LayoutTargetId] : []);

    private static void Require(bool ok)
    {
        if (!ok) throw new Exception("Calendar transaction invariant failed.");
    }

    private static void Journal(string path)
    {
        var journal = RestoreJournal.Read(path);
        Require(journal.Claim is { Incomplete: true, OmittedTarget: CalendarTransfer.LayoutTargetId } &&
            journal.Steps.Length == 3 && journal.Steps.All(s => s.TargetId != CalendarTransfer.LayoutTargetId));
    }

    internal static async Task Run(string parent, string backup)
    {
        string root = Path.Combine(parent, "transactions");
        RestoreGate.EnsurePrivateRoot(root);
        var id = DiskTransaction.DirectoryId(root);
        string calendar = Directory.CreateDirectory(Path.Combine(root, "Calendar")).FullName;
        string xml = Directory.CreateDirectory(Path.Combine(root, "Synapse")).FullName;
        string workspace = Path.Combine(calendar, "workspace.json"), notes = CalendarTransfer.FilePath(calendar);
        string settings = Path.Combine(xml, "workspace.json");
        RestoreGate.EnsurePrivateRoot(Path.Combine(root, "Stage"));
        File.Copy(backup, Path.Combine(root, "backup.rhbackup"));
        File.WriteAllText(workspace, "locked workspace");
        File.Copy(Path.Combine(parent, "Synapse", "workspace.json"), settings);
        byte[] empty = CalendarDocument.Create([], 1, CalendarDocument.CurrentSchema).ToJson();
        File.WriteAllBytes(notes, empty);
        var sentinel = DiskTransaction.Revision(workspace);
        using var tasks = new TaskService();
        var planner = Start(root, tasks, RestoreOutcome.Clean).Planner;
        var gate = Gate(root);
        using (var locked = File.Open(workspace, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            foreach (var mode in new[] { RestoreMode.Replace, RestoreMode.Merge })
            {
                try
                {
                    await using var denied = await Preview(root, planner, mode, false);
                    throw new Exception("Locked layout accepted.");
                }
                catch (Exception e) when (e is IOException or InvalidDataException or InvalidOperationException) { }
                await using (var stale = await Preview(root, planner, mode))
                {
                    var bytes = File.ReadAllBytes(settings);
                    File.AppendAllText(settings, " ");
                    try
                    {
                        new RestoreCoordinator(gate, planner).ApplyV2(stale, stale.ConfirmationHash);
                        throw new Exception("Changed Synapse dependency accepted.");
                    }
                    catch (RestorePlanChangedException) { }
                    finally { File.WriteAllBytes(settings, bytes); }
                }
                foreach (bool fail in new[] { true, false })
                {
                    await using var plan = await Preview(root, planner, mode);
                    var coordinator = new RestoreCoordinator(gate, planner);
                    bool reached = false;
                    coordinator.Checkpoint = (p, i) =>
                    {
                        if (p != RestorePoint.AfterApply || i != 2) return;
                        reached = true;
                        Journal(gate.Pending);
                        if (fail) throw new IOException("Synthetic downstream failure.");
                    };
                    var result = coordinator.ApplyV2(plan, plan.ConfirmationHash);
                    if (!reached || result.Transaction.Outcome != (fail ? RestoreOutcome.RolledBack : RestoreOutcome.Committed))
                        throw new Exception($"Calendar transaction {result.Transaction.Outcome}", result.Transaction.Failure);
                    Require(result.Incomplete && result.Omitted is [{ Id: CalendarTransfer.LayoutTargetId }] &&
                        result.Warnings is [{ Code: "calendar.layout.unreadable", Text: V2WarningText.CalendarLayoutUnreadable }]);
                    Require(fail ? File.ReadAllBytes(notes).SequenceEqual(empty) : File.ReadAllText(notes).Contains("Synthetic event"));
                    Journal(Path.Combine(gate.Root, $"completed-{plan.Operation:N}"));
                    if (!fail) File.WriteAllBytes(notes, empty);
                }
            }
            await ProcessCase(root, "kill");
            Journal(gate.Pending);
            await ProcessCase(root, "RolledBack");
            await ProcessCase(root, "Clean");
            Require(File.ReadAllBytes(notes).SequenceEqual(empty));
        }
        Require(DiskTransaction.Revision(workspace) == sentinel && DiskTransaction.DirectoryId(root) == id);
        Require(!File.Exists(gate.Active) && !Directory.Exists(gate.Pending));
        foreach (var path in Directory.GetDirectories(gate.Root, "completed-*")) Journal(path);
        Console.WriteLine("PASS CAL-R07/R09 + Synapse transactional Merge, Replace, stale dependency, rollback, killed child, lifecycle restart twice");
        Directory.Delete(root, true);
    }

    internal static async Task Child(string root, string action)
    {
        Require(Path.IsPathFullyQualified(root) && File.ReadAllText(Path.Combine(root, "tx.marker")) == action);
        using var tasks = new TaskService();
        if (action != "kill")
        {
            Start(root, tasks, Enum.Parse<RestoreOutcome>(action));
            return;
        }
        var planner = Start(root, tasks, RestoreOutcome.Clean).Planner;
        await using var preview = await Preview(root, planner, RestoreMode.Replace);
        var coordinator = new RestoreCoordinator(Gate(root), planner);
        coordinator.Checkpoint = (point, index) =>
        {
            if (point != RestorePoint.AfterApply || index != 2) return;
            Console.WriteLine("STOP");
            Console.Out.Flush();
            Thread.Sleep(60000);
            throw new TimeoutException();
        };
        throw new Exception("Expected crash checkpoint.", coordinator.ApplyV2(preview, preview.ConfirmationHash).Transaction.Failure);
    }

    private static async Task ProcessCase(string root, string action)
    {
        File.WriteAllText(Path.Combine(root, "tx.marker"), action);
        var start = new ProcessStartInfo(Environment.ProcessPath!)
        { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
        if (Path.GetFileNameWithoutExtension(start.FileName).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
            start.ArgumentList.Add(typeof(CalendarTransaction).Assembly.Location);
        foreach (string value in new[] { "--calendar-transaction", root, action }) start.ArgumentList.Add(value);
        using var process = Process.Start(start)!;
        try
        {
            if (action == "kill") Require(await process.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(45)) == "STOP");
            else
            {
                await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(45));
                Require(process.ExitCode == 0);
            }
        }
        finally
        {
            if (!process.HasExited) process.Kill();
            await process.WaitForExitAsync();
        }
    }
}
