namespace BackupV2;

internal static class Program
{
    private static async Task<int> Main(string[] args)
    {
        AppContext.SetSwitch("System.IO.Compression.UseStrictValidation", true);
        if (args is not (["roundtrip"] or ["security"]))
        {
            Console.Error.WriteLine("Usage: BackupV2 roundtrip|security");
            return 2;
        }

        string artifacts = Path.GetFullPath("artifacts");
        OwnedStage.RejectReparseAncestors(artifacts);
        string root = Path.Combine(artifacts, "spb-v2-02");
        Directory.CreateDirectory(root);
        OwnedStage.RejectReparseAncestors(root);
        if (args[0] == "roundtrip")
            await RoundTrip.RunAsync(root);
        else
            await SecurityChecks.RunAsync(root);
        return 0;
    }
}
