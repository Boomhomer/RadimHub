using System.Diagnostics;
using System.Text.Json;
using ImageMagick;
using RadimHub.ImageProcessing;

internal static class Program
{
    internal static void Check(bool value, string message = "Assertion failed") { if (!value) throw new InvalidOperationException(message); }
    internal static readonly List<object> Evidence = [];
    private static async Task<int> Main(string[] args)
    {
        var results = new List<object>(); int failed = 0, notVerified = 0;
        if (args.Length > 0 && args[0].StartsWith("--c4-child", StringComparison.Ordinal)) return await C4Children.Run(args);
        async Task Test(string name, Func<Task> action)
        {
            var watch = Stopwatch.StartNew(); string? error = null;
            string? limit = null;
            try { await action(); Console.WriteLine("PASS: " + name); }
            catch (NotVerifiedException e) { limit = e.Message; notVerified++; Console.WriteLine("NOT VERIFIED: " + name + " | " + e.Message); }
            catch (Exception e) { error = e.ToString(); failed++; Console.WriteLine("FAIL: " + name + " | " + e); }
            results.Add(new { name, passed = error is null && limit is null, notVerified = limit, milliseconds = watch.Elapsed.TotalMilliseconds, error });
        }
        if (args.Contains("--ice-preview")) await IcePreviewTests.Run(Test);
        else if (args.Contains("--ice-crop")) await IceCropTests.Run(Test);
        else if (args.Contains("--ice-naming")) await IceNamingTests.Run(Test);
        else if (args.Contains("--ice-dryrun")) await IceDryRunTests.Run(Test);
        else if (args.Contains("--icb-import-bench")) await ImportBenchmark.Run(Test);
        else if (args.Contains("--icb-pipeline")) await IcbPipelineTests.Run(Test);
        else if (args.Contains("--icc")) { await IccGeometryTests.Run(Test); await IccOperationTests.Run(Test); await IccReviewTests.Run(Test); }
        else if (args.Contains("--icd-target-measure")) await IcdTargetMeasure.Run(Test);
        else if (args.Contains("--icd7")) await IcdReviewTests.Run(Test);
        else if (args.Contains("--icd")) { await IcdOverlayTests.Run(Test); await IcdTargetSizeTests.Run(Test); await IcdReviewTests.Run(Test); }
        else if (args.Contains("--icb")) await IcbTests.Run(Test);
        else if (args.Contains("--csv-safety")) await CsvSafetyTests.Run(Test);
        else if (args.Contains("--e1")) await E1Tests.Run(Test);
        else if (args.Contains("--e1-symlinks"))
            await BatchTests.Run((name, action) => name is "C1 real symlink and junction aliases, recursive junction cycle" or
                "C1 source symlink node is retained and output symlinks are refused" ? Test(name, action) : Task.CompletedTask);
        else if (args.Contains("--d2d")) await D2dTests.Run(Test);
        else if (args.Contains("--d2")) await D2Tests.Run(Test);
        else if (args.Contains("--c4")) await C4Tests.Run(Test);
        else
        {
        await Test("C1 real NTFS pins, snapshot, conversion and atomic rename", async () =>
        {
            using var t = new TestDirectory();
            string source = t.Image("input.png");
            var inputs = new List<ImageBatchInput> { new(source) };
            var request = t.Request(inputs); inputs.Clear();
            var result = await new ImageBatchEngine().RunAsync(request);
            Check(result.Error is null, result.Error?.ToString() ?? "");
            Check(result.Items.Length == 1 && result.Items[0].State == BatchItemState.Completed, JsonSerializer.Serialize(result));
            using var decoded = new MagickImage(result.Items[0].Image!.OutputPath!);
            Check(decoded.Width == 32 && decoded.Height == 24);
            t.CleanTemps();
        });
        await Test("Output destinations, child exclusion and explicit output import", async () =>
        {
            using var t = new TestDirectory();
            string first = t.Image("photos/a/same.png"), second = t.Image("photos/b/same.png");
            var engine = new ImageBatchEngine();
            foreach (var mode in new[] { BatchOutputMode.ConvertedBesideSource, BatchOutputMode.BesideSource })
            {
                var settings = new ImageBatchSettings { OutputMode = mode, SubfolderName = "Hotové",
                    Conversion = new() { Format = ImageFileFormat.WebP } };
                var result = await engine.RunAsync(t.Request([new(first), new(second)], settings));
                Check(result.Items.Length == 2 && result.Items.All(i => i.State == BatchItemState.Completed));
                foreach (string source in new[] { first, second })
                {
                    string parent = Path.GetDirectoryName(source)!;
                    string output = Path.Combine(parent, mode == BatchOutputMode.BesideSource ? "" : "Hotové", "same.webp");
                    Check(File.Exists(output));
                }
                if (mode == BatchOutputMode.ConvertedBesideSource)
                {
                    var scan = await new ImageSourceCatalog().ScanAsync([new(t.PathOf("photos"), true)], destinations: settings);
                    Check(scan.Items.Length == 2);
                    string folder = t.PathOf("photos/a/Hotové");
                    var explicitResult = await engine.RunAsync(t.Request([new(folder)], settings with { Conversion = new() { Format = ImageFileFormat.Bmp } }));
                    Check(explicitResult.Error is null && File.Exists(Path.Combine(folder, "same.bmp")) && !Directory.Exists(Path.Combine(folder, "Hotové")));
                }
            }
            foreach (string bad in new[] { "..", "a/b", @"a\b", "CON.txt", "x.", "z:", "a*" })
                Check(!ImageBatchSettings.ValidSubfolder(bad));
        });
        await BatchTests.Run(Test);
        }
        string resultsDirectory = args.Contains("--ice-preview") || args.Contains("--ice-crop") || args.Contains("--ice-naming") || args.Contains("--ice-dryrun") ? "TestResults/image-batch-ice" : args.Contains("--icd-target-measure") ? "TestResults/image-batch-icd-measure" : args.Contains("--icd7") ? "TestResults/image-batch-icd7" : args.Contains("--icd") ? "TestResults/image-batch-icd" : args.Contains("--icc") ? "TestResults/image-batch-icc" : args.Contains("--icb-import-bench") ? "TestResults/image-batch-icb-import" : args.Contains("--icb-pipeline") ? "TestResults/image-batch-icb-pipeline" : args.Contains("--icb") ? "TestResults/image-batch-icb" : args.Contains("--csv-safety") ? "TestResults/image-converter-e1a" : args.Contains("--e1") || args.Contains("--e1-symlinks") ? "TestResults/image-converter-e1" : args.Contains("--d2d") ? "TestResults/image-batch-d2d" : args.Contains("--d2") ? "TestResults/image-batch-d2" : args.Contains("--c4") ? "TestResults/image-batch-c4" : "TestResults/image-batch";
        Directory.CreateDirectory(resultsDirectory);
        string report = Path.GetFullPath(resultsDirectory + "/" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N") + ".json");
        await File.WriteAllTextAsync(report, JsonSerializer.Serialize(new { atUtc = DateTime.UtcNow, runtime = Environment.Version.ToString(),
            os = Environment.OSVersion.ToString(),
            selfContainedRuntime = string.Equals(Path.GetDirectoryName(typeof(object).Assembly.Location), Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory), StringComparison.OrdinalIgnoreCase),
            systemOnlyPath = string.Equals(Environment.GetEnvironmentVariable("PATH"), Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "System32"), StringComparison.OrdinalIgnoreCase),
            results, evidence = Evidence, passed = results.Count - failed - notVerified, failed, notVerified }, new JsonSerializerOptions { WriteIndented = true }));
        Console.WriteLine($"RESULT: {results.Count - failed - notVerified} passed, {failed} failed" + (notVerified > 0 ? $", {notVerified} not verified" : "") + $"\nREPORT: {report}");
        // 2: nothing failed, but some scenarios could not run here; never reported as a full pass.
        return failed > 0 ? 1 : notVerified > 0 ? 2 : 0;
    }
}

internal sealed class TestDirectory : IDisposable
{
    internal string Root { get; } = Directory.CreateTempSubdirectory("RadimHub.ImageBatch.Tests-").FullName;
    internal string PathOf(string name) => Path.Combine(Root, name);
    internal string Image(string name, string color = "#2c7fa1")
    {
        string path = PathOf(name); Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var image = new MagickImage(new MagickColor(color), 32, 24); image.Write(path, MagickFormat.Png); return path;
    }
    internal ImageBatchRequest Request(IEnumerable<ImageBatchInput> inputs, ImageBatchSettings? settings = null) =>
        new(inputs, settings ?? new() { OutputDirectory = PathOf("out"), Conversion = new() { Format = ImageFileFormat.WebP, WebPLossless = true } });
    internal void CleanTemps() => Program.Check(!Directory.EnumerateFiles(Root, ".radimhub-*.tmp",
        new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint }).Any(), "Owned temporary file leaked");
    public void Dispose()
    {
        // Never traverse junctions when removing this test's own temporary tree.
        void Unlink(string path)
        {
            foreach (string directory in Directory.EnumerateDirectories(path))
                if ((File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0) Directory.Delete(directory);
                else Unlink(directory);
        }
        Unlink(Root); Directory.Delete(Root, recursive: true);
    }
}

/// <summary>The scenario cannot run in this environment (a missing privilege, not a defect): reported as NOT VERIFIED.</summary>
internal sealed class NotVerifiedException(string message) : Exception(message);
