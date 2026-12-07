using System.Security.Cryptography;
using System.Text.Json;
using RadimHub.ImageProcessing;
using static ImageWorkspaceTests;

internal static class ImageBatchRetryTests
{
    private static readonly List<object> Evidence = [];
    internal static void Register(Action<string, Action> run)
    {
        foreach (var policy in Enum.GetValues<BatchCollisionPolicy>().Where(p => p != BatchCollisionPolicy.Ask))
            run("D2d UI same-name roots and selected retry " + policy, () => Retry(policy, removeFirst: false, commonFailure: false));
        run("D2d UI original namespace survives removing first prepared row", () => Retry(BatchCollisionPolicy.Overwrite, true, false));
        run("D2d UI original namespace survives failed retry in common-directory mode", () => Retry(BatchCollisionPolicy.Overwrite, false, true));
        Directory.CreateDirectory("TestResults/image-batch-retry-ui");
        File.WriteAllText("TestResults/image-batch-retry-ui/evidence.json", JsonSerializer.Serialize(Evidence, new JsonSerializerOptions { WriteIndented = true }));
    }
    private static void Check(bool value, string message = "Assertion failed") { if (!value) throw new InvalidOperationException(message); }
    private static T Find<T>(Control root, string name) where T : Control => root.Controls.Find(name, true).OfType<T>().Single();
    private static string Hash(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));
    private static void Finish(Session s) { Pump(() => !s.View.BatchRunning, 60); Pump(() => s.Tasks.IsQuiescent); }
    /// <summary>The selected file may be open for a moment by its preview (read without write sharing); a user repeats the copy.</summary>
    private static void CopyWhenFree(string source, string target)
    {
        for (int attempt = 0; ; attempt++)
        {
            try { File.Copy(source, target, true); return; }
            catch (IOException) when (attempt < 50) { Application.DoEvents(); Thread.Sleep(100); }
        }
    }
    private static void Retry(BatchCollisionPolicy policy, bool removeFirst, bool commonFailure)
    {
        using var s = new Session(); string a = Path.Combine(s.Root, "first", "photos", "same.png"), b = Path.Combine(s.Root, "second", "photos", "same.png");
        Directory.CreateDirectory(Path.GetDirectoryName(a)!); Directory.CreateDirectory(Path.GetDirectoryName(b)!); File.Copy(s.A, a); File.Copy(s.B, b);
        Load(s, new ImageBatchInput(Path.GetDirectoryName(a)!), new ImageBatchInput(Path.GetDirectoryName(b)!));
        File.WriteAllText(b, "invalid after import"); string beforeA = Hash(a), beforeB = Hash(b);
        Find<ComboBox>(s.View, "OutputLocation").SelectedIndex = 0;
        Find<TextBox>(s.View, "OutputDirectory").Text = Path.Combine(s.Root, "out"); Find<CheckBox>(s.View, "PreserveTree").Checked = true;
        Find<ComboBox>(s.View, "CollisionPolicy").SelectedIndex = (int)policy; s.View.StartBatch(); Finish(s);
        var initial = s.View.LastBatchResult!; var map = s.View.Outcomes[b].RootMap; string outputA = s.View.Outcomes[a].Result.Image!.OutputPath!, outputAHash = Hash(outputA);
        string expectedB = s.View.Outcomes[b].Result.RequestedOutputPath;
        Check(s.View.Outcomes[b].Result.State == BatchItemState.Failed && beforeA == Hash(a) && beforeB == Hash(b) && map?.Roots.Length == 2);
        if (removeFirst)
        { Select(s, s.View.VisibleItems.ToList().FindIndex(i => i.Path == a)); s.View.RemoveSelected(); }
        Select(s, s.View.VisibleItems.ToList().FindIndex(i => i.Path == b));
        if (commonFailure)
        {
            Find<CheckBox>(s.View, "PreserveTree").Checked = false; s.View.StartBatch(retry: true); Finish(s);
            Check(s.View.Outcomes[b].Result.State == BatchItemState.Failed && ReferenceEquals(map, s.View.Outcomes[b].RootMap));
            Find<CheckBox>(s.View, "PreserveTree").Checked = true;
        }
        CopyWhenFree(s.B, b); string repairedB = Hash(b); s.View.StartBatch(retry: true); Finish(s);
        var request = s.View.LastBatchRequest!; var result = s.View.Outcomes[b].Result;
        Check(request.Inputs.Single().Path == b && ReferenceEquals(request.RootMap, map) && ReferenceEquals(s.View.Outcomes[b].RootMap, map));
        Check(result.State == BatchItemState.Completed && result.RequestedOutputPath == expectedB && result.Image!.OutputPath == expectedB);
        Check(beforeA == Hash(a) && repairedB == Hash(b) && outputAHash == Hash(outputA)); s.SameSources();
        Evidence.Add(new { policy = policy.ToString(), removeFirst, commonFailure, initial, retry = s.View.LastBatchResult,
            expectedB, actualB = result.Image!.OutputPath, sourceA = new { beforeA, after = Hash(a) }, sourceB = new { repairedB, after = Hash(b) },
            outputA = new { before = outputAHash, after = Hash(outputA) } });
    }
}
