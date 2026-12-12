using System.Diagnostics;
using RadimHub.Backup;
using RadimHub.Shell.BackupV2;

internal static partial class BackupLab
{
    private static async Task CoverageTests(string scenario)
    {
        if (scenario == "coverage")
        {
            foreach (bool saved in new[] { false, true })
            {
                var start = new ProcessStartInfo(Environment.ProcessPath!)
                {
                    UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true
                };
                if (Path.GetFileNameWithoutExtension(start.FileName).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
                    start.ArgumentList.Add(typeof(BackupLab).Assembly.Location);
                start.ArgumentList.Add("--backup-v2-lab");
                start.ArgumentList.Add(saved ? "proof-after" : "proof-before");
                using var process = Process.Start(start)!;
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(90));
                string name;
                try
                {
                    name = await process.StandardOutput.ReadLineAsync(timeout.Token) ?? "";
                    Require(name.StartsWith("v2int-", StringComparison.Ordinal) && !process.HasExited, "child checkpoint");
                }
                finally { if (!process.HasExited) process.Kill(); }
                await process.WaitForExitAsync(timeout.Token);
                using var resumed = V2Context.Resume(Lab.Grant, name);
                var backup = new AutomaticBackups(resumed.Engine, resumed.Managed);
                var index = backup.InspectManaged(resumed.ProfileId);
                var item = index.Backups.Single();
                Require((item.Qualification != null) == saved, "atomic proof");
                if (saved)
                    Require(item.Qualification!.Applies(item, index.Plans.Single().Policy, V2Context.QualificationEnvironment,
                        DateTimeOffset.UtcNow), "restart proof");
                Console.WriteLine("Recovered proof after kill: " + saved);
            }
            return;
        }
        using var lab = Lab.Create();
        var owner = new AutomaticBackups(lab.Engine, lab.Managed);
        var state = owner.MigrateManaged(lab.ProfileId, true);
        var plan = DraftPage.Draft(lab.Engine.Registry, ManagedMode.Custom,
            [BackupComponentIds.Shell], "24", "1", "1024", false) with { Enabled = true };
        owner.ConfigureManaged(lab.ProfileId, state.Revision, plan);
        var local = (await owner.CaptureManagedAsync(lab.ProfileId, plan.Id, plan.Revision)).Artifact!;
        using (await owner.OpenManagedAsync(lab.ProfileId, local.Id)) { }
        state = owner.InspectManaged(lab.ProfileId);
        Require(state.Backups.Single().Qualification == null, "verification alone");
        try { await lab.QualifyShellAsync(state.Revision, local.Id, new(true)); throw new Exception("cancel"); }
        catch (OperationCanceledException) { }
        await lab.QualifyShellAsync(state.Revision, local.Id, default, point =>
        {
            if (point != (scenario == "proof-after" ? ManagedPoint.QualificationSaved : ManagedPoint.BeforeQualification)) return;
            Console.WriteLine(Path.GetFileName(lab.Root));
            Console.Out.Flush();
            Thread.Sleep(Timeout.Infinite);
        });
        throw new Exception("missing proof checkpoint");
    }
}
