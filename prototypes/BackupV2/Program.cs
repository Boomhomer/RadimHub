namespace BackupV2;

internal static class Program
{
    private static async Task<int> Main(string[] args)
    {
        if (args is not ["roundtrip"])
        {
            Console.Error.WriteLine("Usage: BackupV2 roundtrip");
            return 2;
        }

        string artifacts = Path.GetFullPath("artifacts");
        OwnedStage.RejectReparseAncestors(artifacts);
        string root = Path.Combine(artifacts, "spb-v2-02");
        Directory.CreateDirectory(root);
        OwnedStage.RejectReparseAncestors(root);
        await RoundTrip.RunAsync(root);
        return 0;
    }
}
