namespace BackupV2;

internal static class Program
{
    private static async Task<int> Main(string[] args)
    {
        AppContext.SetSwitch("System.IO.Compression.UseStrictValidation", true);
        if (args is not (["roundtrip"] or ["security"] or ["backend"] or ["boundaries"] or ["publication"]
            or ["candidates"] or ["recovery"] or ["recovery-child", _, _, _, _] or ["bench", "small" or "entries" or "large"]))
        {
            Console.Error.WriteLine("Usage: BackupV2 roundtrip|security|backend|boundaries|publication|candidates|recovery|bench small|bench entries|bench large");
            return 2;
        }

        string artifacts = Path.GetFullPath("artifacts");
        OwnedStage.RejectReparseAncestors(artifacts);
        string root = Path.Combine(artifacts, "spb-v2-02");
        Directory.CreateDirectory(root);
        OwnedStage.RejectReparseAncestors(root);
        if (args[0] == "roundtrip")
            await RoundTrip.RunAsync(root);
        else if (args[0] == "security")
            await SecurityChecks.RunAsync(root);
        else if (args[0] == "backend")
            await BackendChecks.RunAsync();
        else if (args[0] == "boundaries")
            await BoundaryChecks.RunAsync();
        else if (args[0] == "publication")
            await PublicationChecks.RunAsync(root);
        else if (args[0] == "candidates")
            await CandidateChecks.RunAsync(root);
        else if (args[0] == "recovery")
            await RecoveryChecks.RunAsync(root);
        else if (args[0] == "recovery-child")
            return RecoveryChecks.Child(root, args[1], args[2], args[3], args[4]);
        else
            await Benchmarks.RunAsync(root, args[1]);
        return 0;
    }
}
