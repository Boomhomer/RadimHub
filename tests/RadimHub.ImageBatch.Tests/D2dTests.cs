using System.Security.Cryptography;
using RadimHub.ImageProcessing;
using static Program;

internal static class D2dTests
{
    internal static async Task Run(Func<string, Func<Task>, Task> test)
    {
        foreach (var policy in Enum.GetValues<BatchCollisionPolicy>().Where(p => p != BatchCollisionPolicy.Ask))
            await test("D2d same-name roots: selected retry preserves destination and existing hashes " + policy, () => Retry(policy));
        await test("D2d retry remains stable after the first root leaves the selected/protected subset", RemovedRoot);
        await test("D2d root identity replacement is refused before any publication", ReplacedRoot);
        await test("D2d unknown root cannot be added to a frozen namespace", UnknownRoot);
        await test("D2d repeated failed retries retain the same immutable root namespace", RepeatedRetry);
        await test("D2d changed input order cannot reorder frozen labels", Reordered);
    }
    private static string Hash(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));
    private static async Task Retry(BatchCollisionPolicy policy)
    {
        using var t = new TestDirectory(); string a = t.Image("first/photos/same.png", "#1040b0"), b = t.Image("second/photos/same.png", "#b03010");
        File.WriteAllText(b, "invalid input before first conversion");
        string beforeA = Hash(a), beforeB = Hash(b);
        var settings = new ImageBatchSettings { OutputDirectory = t.PathOf("out"), OutputMode = BatchOutputMode.PreserveDirectoryTree,
            CollisionPolicy = policy, ValidateBeforeProcessing = true, Conversion = new() { Format = ImageFileFormat.Png } };
        ImageBatchInput inputA = new(a) { ImportRoot = t.PathOf("first/photos") }, inputB = new(b) { ImportRoot = t.PathOf("second/photos") };
        var initial = await new ImageBatchEngine().RunAsync(new([inputA, inputB], settings, [a, b]));
        Check(initial.Error is null && initial.Items[0].State == BatchItemState.Completed && initial.Items[1].State == BatchItemState.Failed);
        Check(beforeA == Hash(a) && beforeB == Hash(b), "First conversion changed an original");
        string firstOutput = initial.Items[0].Image!.OutputPath!, firstHash = Hash(firstOutput);
        string expected = initial.Items[1].RequestedOutputPath;
        var outputsBefore = Directory.GetFiles(t.PathOf("out"), "*", SearchOption.AllDirectories).ToDictionary(p => p, Hash);
        t.Image("second/photos/same.png", "#b03010"); string repairedB = Hash(b);
        var retryRequest = new ImageBatchRequest([inputB], settings, [a, b]) { RootMap = initial.RootMap };
        var retry = await new ImageBatchEngine().RunAsync(retryRequest);
        var result = retry.Items.Single();
        Evidence.Add(new { test = "same-name-root-retry", policy = policy.ToString(), initial, retry,
            expectedTarget = expected, actualTarget = result.Image?.OutputPath, firstOutput,
            originals = new { beforeA, afterA = Hash(a), repairedB, afterB = Hash(b) },
            firstOutputBefore = firstHash, firstOutputAfter = Hash(firstOutput), targetStable = result.RequestedOutputPath == expected });
        Check(beforeA == Hash(a) && repairedB == Hash(b), "Retry changed original bytes");
        Check(result.RequestedOutputPath == expected && result.State == BatchItemState.Completed && result.Image?.OutputPath == expected,
            $"Expected {expected}; actual requested {result.RequestedOutputPath}; actual output {result.Image?.OutputPath}; state {result.State}; first-output hash preserved: {firstHash == Hash(firstOutput)}");
        Check(firstHash == Hash(firstOutput), "Retry damaged a previously complete output");
        Check(outputsBefore.All(p => Hash(p.Key) == p.Value), "An existing result changed during retry");
        Evidence.Add(new { test = "all-result-hashes-after-retry", policy = policy.ToString(), outputsBefore,
            outputsAfter = Directory.GetFiles(t.PathOf("out"), "*", SearchOption.AllDirectories).ToDictionary(p => p, Hash) });
        Check(Directory.GetFiles(t.PathOf("out"), "*", SearchOption.AllDirectories).Length == 2);
        t.CleanTemps();
    }
    private static async Task<ImageBatchResult> Initial(TestDirectory t)
    {
        string a = t.Image("first/photos/same.png", "#1040b0"), b = t.Image("second/photos/same.png", "#b03010");
        File.WriteAllText(b, "invalid");
        var result = await new ImageBatchEngine().RunAsync(new([Input(t, "first"), Input(t, "second")], Settings(t), [a, b]));
        Check(result.Items[0].State == BatchItemState.Completed && result.Items[1].State == BatchItemState.Failed && result.RootMap?.Roots.Length == 2);
        return result;
    }
    private static ImageBatchInput Input(TestDirectory t, string prefix) => new(t.PathOf(prefix + "/photos/same.png")) { ImportRoot = t.PathOf(prefix + "/photos") };
    private static ImageBatchSettings Settings(TestDirectory t) => new() { OutputDirectory = t.PathOf("out"), OutputMode = BatchOutputMode.PreserveDirectoryTree,
        CollisionPolicy = BatchCollisionPolicy.Overwrite, ValidateBeforeProcessing = true, Conversion = new() { Format = ImageFileFormat.Png } };
    private static async Task RemovedRoot()
    {
        using var t = new TestDirectory(); var first = await Initial(t); string a = Input(t, "first").Path, aHash = Hash(a), output = first.Items[0].Image!.OutputPath!, outputHash = Hash(output);
        string b = t.Image("second/photos/same.png", "#b03010"); string bHash = Hash(b);
        var retry = await new ImageBatchEngine().RunAsync(new([Input(t, "second")], Settings(t), [b]) { RootMap = first.RootMap });
        Check(retry.Items.Single().Image?.OutputPath == first.Items[1].RequestedOutputPath && Hash(output) == outputHash && Hash(a) == aHash && Hash(b) == bHash);
        Check(ReferenceEquals(first.RootMap, retry.RootMap)); t.CleanTemps();
    }
    private static async Task ReplacedRoot()
    {
        using var t = new TestDirectory(); var first = await Initial(t); string originalOutput = first.Items[0].Image!.OutputPath!, hash = Hash(originalOutput);
        string oldRoot = t.PathOf("second/photos"), backup = t.PathOf("second/original-photos"); Directory.Move(oldRoot, backup);
        string beforeOriginal = Hash(Path.Combine(backup, "same.png")); string replacement = t.Image("second/photos/same.png", "#b03010"), replacementHash = Hash(replacement);
        var retry = await new ImageBatchEngine().RunAsync(new([Input(t, "second")], Settings(t)) { RootMap = first.RootMap });
        Check(retry.Error?.Code == ImageErrorCode.SourceDestinationConflict && retry.Items.IsEmpty && hash == Hash(originalOutput));
        Check(beforeOriginal == Hash(Path.Combine(backup, "same.png")) && replacementHash == Hash(replacement)); t.CleanTemps();
    }
    private static async Task UnknownRoot()
    {
        using var t = new TestDirectory(); var first = await Initial(t); string hash = Hash(first.Items[0].Image!.OutputPath!);
        t.Image("third/photos/same.png");
        var retry = await new ImageBatchEngine().RunAsync(new([Input(t, "third")], Settings(t)) { RootMap = first.RootMap });
        Check(retry.Error?.Code == ImageErrorCode.InvalidOptions && hash == Hash(first.Items[0].Image!.OutputPath!)); t.CleanTemps();
    }
    private static async Task RepeatedRetry()
    {
        using var t = new TestDirectory(); var first = await Initial(t);
        var failed = await new ImageBatchEngine().RunAsync(new([Input(t, "second")], Settings(t)) { RootMap = first.RootMap });
        Check(failed.Items.Single().State == BatchItemState.Failed && ReferenceEquals(first.RootMap, failed.RootMap));
        t.Image("second/photos/same.png", "#b03010");
        var completed = await new ImageBatchEngine().RunAsync(new([Input(t, "second")], Settings(t)) { RootMap = failed.RootMap });
        Check(completed.Items.Single().Image?.OutputPath == first.Items[1].RequestedOutputPath && ReferenceEquals(first.RootMap, completed.RootMap)); t.CleanTemps();
    }
    private static async Task Reordered()
    {
        using var t = new TestDirectory(); var first = await Initial(t);
        var retry = await new ImageBatchEngine().RunAsync(new([Input(t, "second"), Input(t, "first")], Settings(t)) { RootMap = first.RootMap });
        Check(retry.Items[0].RequestedOutputPath == first.Items[1].RequestedOutputPath && retry.Items[1].RequestedOutputPath == first.Items[0].RequestedOutputPath);
        Check(ReferenceEquals(first.RootMap, retry.RootMap)); t.CleanTemps();
    }
}
