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
            if (scenario == "diagnostics") return Show(true, -1);
            if (scenario is "pathfinder" or "pathfinder-child") PathfinderTests(scenario == "pathfinder-child").GetAwaiter().GetResult();
            else if (scenario == "space") SpaceTests();
            else if (scenario == "recovery") RecoveryTests().GetAwaiter().GetResult();
            else if (scenario == "read") ReadTests();
            else if (scenario == "boundary") Boundary();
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

    private static void Boundary()
    {
        using var stream = File.OpenRead(typeof(HubComponents).Assembly.Location);
        using var pe = new PEReader(stream);
        var md = pe.GetMetadataReader();
        Require(!md.AssemblyReferences.Any(r => md.GetString(md.GetAssemblyReference(r).Name) == "RadimHub.Tests"),
            "Shell závisí na testovacím projektu.");
        foreach (var member in md.MemberReferences)
        {
            var name = md.GetString(md.GetMemberReference(member).Name);
            Require(name is not ("ExportV2InternalAsync" or "PreviewV2Async" or "ApplyV2" or "MigrateManaged" or
                "CaptureManagedAsync" or "DecideManagedAsync" or "RetainManagedAsync" or "Qualify"), name);
        }
        using var lab = new LabProfile();
        Require(lab.Engine.Registry.DefaultSelection.SequenceEqual(HubComponents.Required), "Registr");
        Console.WriteLine(lab.Root);
        Reject(() => lab.RequireOwned(LabProfile.Output));
        Reject(() => lab.RequireOwned(lab.Target + @"\."));
        Reject(() => lab.RequireOwned(@"\\?\" + lab.Target));
        string marker = Path.Combine(lab.Source, "sentinel");
        File.WriteAllText(marker, "V1");
        Require(CreateHardLinkW(Path.Combine(lab.Target, "alias"), marker, 0), "hardlink");
        Reject(() => lab.Check());
        Require(File.ReadAllText(marker) == "V1", "sentinel");
    }
}
