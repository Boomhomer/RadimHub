using RadimHub.Shell.BackupV2;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Runtime.InteropServices;
using RadimHub.Shell;

internal static partial class BackupLab
{
    internal static int Run(string scenario)
    {
        try
        {
            if (scenario == "managed-ui") return ManagedWindow();
            if (scenario == "managed-ui-close") return ManagedWindowClose();
            if (scenario == "diagnostics") return Show(true, -1);
            if (scenario == "ui-plain") return PlainUi();
            if (scenario is "pathfinder" or "pathfinder-child") PathfinderTests(scenario == "pathfinder-child").GetAwaiter().GetResult();
            else if (scenario is "lifecycle" or "lifecycle-child") LifecycleTests(scenario == "lifecycle-child").GetAwaiter().GetResult();
            else if (scenario == "space") SpaceTests();
            else if (scenario is "live" or "live-child" or "live-visual") LiveTests(scenario);
            else if (scenario == "set-c") SetCLive();
            else if (scenario == "set-r01") SetR01Timing();
            else if (scenario == "set-r01-parts") SetR01Parts();
            else if (scenario == "set-r") SetRLive();
            else if (scenario.StartsWith("prism-context", StringComparison.Ordinal)) PrismContext(scenario).GetAwaiter().GetResult();
            else if (scenario.StartsWith("prism-crash", StringComparison.Ordinal)) PrismCrash(scenario).GetAwaiter().GetResult();
            else if (scenario == "prism-qualification") PrismQualification().GetAwaiter().GetResult();
            else if (scenario == "prism") PrismTransactions().GetAwaiter().GetResult();
            else if (scenario == "prism-set") PrismSetTests();
            else if (scenario is "coverage" or "proof-before" or "proof-after") CoverageTests(scenario).GetAwaiter().GetResult();
            else if (scenario == "commands") ManagedCommands().GetAwaiter().GetResult();
            else if (scenario == "managed") ManagedFlowTests().GetAwaiter().GetResult();
            else if (scenario == "recovery") RecoveryTests().GetAwaiter().GetResult();
            else if (scenario == "read") ReadTests();
            else if (scenario == "boundary") Boundary();
            else if (scenario == "audit-candidate") AuditCandidate();
            else if (scenario == "apply") ApplyTests().GetAwaiter().GetResult();
            else if (scenario == "preview") PreviewTests().GetAwaiter().GetResult();
            else if (scenario == "draft") DraftTests();
            else if (scenario == "manual") ManualTests().GetAwaiter().GetResult();
            else if (scenario == "matrix")
            {
                foreach (int scale in new[] { 100, 125, 150, 200 })
                    if (Show(true, scale) != 0) return 1;
            }
            else if (scenario is "ui" or "visual") return Show(scenario == "visual");
            else throw new ArgumentException("Neznámý scénář.");
            Console.WriteLine("PASS " + scenario);
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
            return 1;
        }
    }

    internal static void Require(bool ok, string detail)
    {
        if (!ok) throw new InvalidOperationException(detail);
    }

    internal static void Reject(Action run)
    {
        try { run(); }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException) { return; }
        throw new Exception("Očekáváno odmítnutí.");
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CreateHardLinkW(string link, string target, IntPtr reserved);

    // INT-7: the same static audit over the internal Release candidate, not over the test build.
    private static void AuditCandidate()
    {
        string folder = Path.Combine(Lab.Output, "candidate");
        string shell = Path.Combine(folder, "RadimHub.Shell.dll");
        Require(File.Exists(shell) && !File.Exists(Path.Combine(folder, "RadimHub.Tests.dll")), "candidate layout");
        using (var stream = File.OpenRead(shell))
        using (var pe = new PEReader(stream))
        {
            var md = pe.GetMetadataReader();
            Require(md.AssemblyReferences.All(h => md.GetString(md.GetAssemblyReference(h).Name) != "RadimHub.Tests"), "candidate references tests");
        }
        var (findings, internalTypes, methods, dormant) = BoundaryAudit.Scan(shell);
        foreach (var finding in findings) Console.WriteLine("AUDIT " + finding.Method + " -> " + finding.Target);
        var managed = BoundaryAudit.CheckInternal(shell);
        foreach (var finding in managed.Unexpected) Console.WriteLine("MANAGED " + finding.Method + " -> " + finding.Target);
        foreach (var stale in managed.Missing) Console.WriteLine("ALLOWLIST STALE " + stale.Caller + " -> " + stale.Target);
        var unused = BoundaryAudit.ProductionMissing(shell);
        foreach (var listed in unused) Console.WriteLine("PRODUCTION STALE " + listed.Caller + " -> " + listed.Target);
        Require(findings.Length == 0 && managed.Unexpected.Length == 0 && managed.Missing.Length == 0 && unused.Length == 0 &&
            internalTypes > 0 && methods > 1000, "candidate audit");
        Console.WriteLine($"CANDIDATE AUDIT PASS methods={methods} internal-types={internalTypes} managed-calls={managed.Found} " +
            $"allowlisted={BoundaryAudit.Allowed.Length} production-entries={BoundaryAudit.Production.Length} unexpected=0 " +
            $"dormant-without-caller={string.Join(",", dormant)} sha256={Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(shell)))}");
    }

    private static void Boundary()
    {
        string shell = typeof(HubComponents).Assembly.Location;
        using (var stream = File.OpenRead(shell))
        using (var pe = new PEReader(stream))
        {
            var md = pe.GetMetadataReader();
            Require(!md.AssemblyReferences.Any(r => md.GetString(md.GetAssemblyReference(r).Name) == "RadimHub.Tests"),
                "Shell závisí na testovacím projektu.");
        }
        // INT-1 (contract change against 07A-1, see BACKUP_FORMAT_V2_07B_INT.md): the Shell now contains the internal
        // composition, so its references to the V2 engine are expected inside RadimHub.Shell.BackupV2 only. Nothing else in
        // the Shell may reach that namespace or call a writing V2 entry.
        var (findings, internalTypes, methods, dormant) = BoundaryAudit.Scan(shell);
        foreach (var finding in findings) Console.WriteLine("AUDIT " + finding.Method + " -> " + finding.Target);
        var unused = BoundaryAudit.ProductionMissing(shell);
        foreach (var listed in unused) Console.WriteLine("PRODUCTION STALE " + listed.Caller + " -> " + listed.Target);
        Require(findings.Length == 0 && unused.Length == 0 && internalTypes > 0 && methods > 1000,
            $"audit {findings.Length} {unused.Length} {internalTypes} {methods}");
        // ACTIVATE-RELEASE: the production entries are exact; without the list each of them is a finding again.
        var raw = BoundaryAudit.Scan(shell, raw: true).Findings;
        Require(raw.Length == BoundaryAudit.Production.Length + findings.Length, "production control");
        Console.WriteLine($"AUDIT PASS methods={methods} internal-types={internalTypes} production-entries={BoundaryAudit.Production.Length} " +
            $"raw-findings={raw.Length} dormant-without-caller={string.Join(",", dormant)}");
        // Negative control: the same audit finds the test entry that does create the internal composition.
        var control = BoundaryAudit.Scan(typeof(BackupLab).Assembly.Location).Findings;
        Require(control.Any(f => f.Method.EndsWith("Lab::Create", StringComparison.Ordinal) && f.Target.EndsWith("V2Context::Create", StringComparison.Ordinal)), "audit control");
        Console.WriteLine($"AUDIT CONTROL findings-in-test-entry={control.Length}");
        // FIN-1: writing managed calls from the internal composition must match the explicit allowlist exactly.
        var managed = BoundaryAudit.CheckInternal(shell);
        foreach (var finding in managed.Unexpected) Console.WriteLine("MANAGED " + finding.Method + " -> " + finding.Target);
        foreach (var stale in managed.Missing) Console.WriteLine("ALLOWLIST STALE " + stale.Caller + " -> " + stale.Target);
        Require(managed.Unexpected.Length == 0 && managed.Missing.Length == 0, "managed call outside the allowlist");
        // Negative controls: the test assembly's own managed flow (INT-5) is unexpected without an entry, accepted with its
        // exact entry, and an entry without its call is reported as stale.
        string tests = typeof(BackupLab).Assembly.Location;
        var unlisted = BoundaryAudit.CheckInternal(tests, ".BackupLab", []);
        var capture = unlisted.Unexpected.FirstOrDefault(f => f.Target.EndsWith("AutomaticBackups::CaptureManagedAsync", StringComparison.Ordinal));
        Require(capture != null, "managed control");
        var entry = (BoundaryAudit.Caller(capture!), capture!.Target);
        Require(BoundaryAudit.CheckInternal(tests, ".BackupLab", [entry]).Unexpected.All(f => (BoundaryAudit.Caller(f), f.Target) != entry) &&
            BoundaryAudit.CheckInternal(tests, ".BackupLab", [entry, (".BackupLab::Nothing", entry.Target)]).Missing.Length == 1,
            "allowlist control");
        Console.WriteLine($"AUDIT MANAGED PASS internal writing calls={managed.Found} allowlisted={BoundaryAudit.Allowed.Length} " +
            $"control={entry.Item1} -> {entry.Target}");
        Guard();
        using var lab = Lab.Create();
        Require(lab.Engine.Registry.DefaultSelection.SequenceEqual(HubComponents.Required), "Registr");
        Console.WriteLine(lab.Root);
        Reject(() => lab.RequireOwned(Lab.Output));
        Reject(() => lab.RequireOwned(lab.Target + @"\."));
        Reject(() => lab.RequireOwned(@"\\?\" + lab.Target));
        string marker = Path.Combine(lab.Source, "sentinel");
        File.WriteAllText(marker, "V1");
        Require(CreateHardLinkW(Path.Combine(lab.Target, "alias"), marker, 0), "hardlink");
        Reject(() => lab.Check());
        Require(File.ReadAllText(marker) == "V1", "sentinel");
    }

    // Every refused grant fails before a side effect: the private parent keeps exactly its entries.
    private static void Guard()
    {
        string output = Lab.Output;
        string Listing() => string.Join("|", Directory.GetFileSystemEntries(output).Order(StringComparer.Ordinal));
        string shared = Path.Combine(output, "tmp", "shared-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(shared); // inherited, not protected: not a private root
        string junction = Path.Combine(output, "tmp", "alias-" + Guid.NewGuid().ToString("N"));
        var link = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", $"/c mklink /J \"{junction}\" \"{output}\"")
            { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true })!;
        link.WaitForExit();
        Require(link.ExitCode == 0, "junction fixture");
        string before = Listing();
        var live = new RadimHub.Core.HubPaths().Root;
        string[] refused =
        [
            "", "relative", output + Path.DirectorySeparatorChar, output + @"\.", @"\\?\" + output, @"\\localhost\c$\x",
            Path.Combine(output, "missing-" + Guid.NewGuid().ToString("N")), shared, junction, live,
            Path.Combine(live, "Modules"), Path.GetPathRoot(output)!, Path.GetDirectoryName(live)!,
            RadimHub.Modules.Rozcestnik.RozcestnikTransfer.StorageDirectory(null)
        ];
        foreach (string parent in refused)
        {
            Reject(() => RadimHub.Shell.BackupV2.V2Grant.ForSyntheticParent(parent));
            Require(Listing() == before, "side effect " + parent);
        }
        Reject(() => RadimHub.Shell.BackupV2.V2Context.Create(null!));
        Directory.Delete(junction);
        Directory.Delete(shared);
        Console.WriteLine($"GUARD PASS refused={refused.Length}");
    }
}
