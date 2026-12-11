namespace BackupV2;

internal static class Program
{
    private static async Task<int> Main(string[] args)
    {
        AppContext.SetSwitch("System.IO.Compression.UseStrictValidation", true);
        if (args is not (["roundtrip"] or ["security"] or ["backend"] or ["boundaries"] or ["publication"]
            or ["candidates"] or ["bench", "small" or "entries" or "large"]))
        {
            Console.Error.WriteLine("Usage: BackupV2 roundtrip|security|backend|boundaries|publication|candidates|bench small|bench entries|bench large");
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
        else
            await Benchmarks.RunAsync(root, args[1]);
        return 0;
    }
}
