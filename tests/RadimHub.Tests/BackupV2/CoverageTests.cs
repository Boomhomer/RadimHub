using System.Diagnostics;
using RadimHub.Backup;
using RadimHub.Shell.BackupV2;

internal static partial class BackupLab
{
    private static async Task RetentionProof(V2Context lab, AutomaticBackups owner, ManagedIndex index,
        ManagedArtifact first, IManagedCoverage coverage)
    {
        Guid profile = lab.ProfileId;
        Require(!owner.PersistedCoverage(profile, "other").Covers(first), "environment");
        string file = Path.Combine(lab.Managed, first.Name);
        var original = File.ReadAllBytes(file);
        File.Move(file, file + ".aside");
        File.WriteAllBytes(file, original);
        Require(!coverage.Covers(first), "other identity");
        File.Move(file + ".aside", file, true);
        File.AppendAllText(file, " ");
        Require(!coverage.Covers(first), "length");
        File.WriteAllBytes(file, original);
        Require(coverage.Covers(first), "return");
        var plan = index.Plans.Single().Policy;
        var next = await owner.CaptureManagedAsync(profile, plan.Id, plan.Revision, runNow: true, coverage: coverage);
        Require(next.Artifact?.Sequence == 2, "rollover " + next.Outcome);
        var state = owner.InspectManaged(profile);
        Require(await owner.RetainManagedAsync(profile, state.Revision, coverage) == RetentionStatus.Blocked &&
            File.ReadAllBytes(file).SequenceEqual(original), "unqualified replacement");
        var qualified = await lab.QualifyShellAsync(state.Revision, next.Artifact!.Id, default);
        var second = qualified.Index.Backups.Single(b => b.Id == next.Artifact.Id);
        Require(coverage.Covers(second), "second");
        var revoked = owner.RevokeQualification(profile, qualified.Index.Revision, second.Id, second.Qualification!.Operation);
        Require(!coverage.Covers(second) && await owner.RetainManagedAsync(profile, revoked.Revision, coverage) ==
            RetentionStatus.Blocked && File.Exists(file), "revoked");
        Reject(() => owner.RevokeQualification(profile, qualified.Index.Revision, second.Id, second.Qualification.Operation));
        var again = await lab.QualifyShellAsync(revoked.Revision, second.Id, default);
        Require(await owner.RetainManagedAsync(profile, again.Index.Revision, coverage) == RetentionStatus.Satisfied &&
            !File.Exists(file) && owner.InspectManaged(profile).Backups.Single().Id == second.Id, "qualified removal");
        Require(coverage.Covers(owner.InspectManaged(profile).Backups.Single()), "retained proof");
        Console.WriteLine("Retention protected without proof and after revocation, then removed only sequence 1");
    }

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
                var coverage = backup.PersistedCoverage(resumed.ProfileId, V2Context.QualificationEnvironment);
                Require(coverage.Covers(item) == saved, "restart proof");
                if (saved) await RetentionProof(resumed, backup, index, item, coverage);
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
