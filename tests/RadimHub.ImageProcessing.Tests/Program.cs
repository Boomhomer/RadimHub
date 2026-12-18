using System.Text;
using System.Text.Json;
using ImageMagick;
using RadimHub.ImageProcessing;
using Fixtures = RadimHub.ImageEngine.Probe.Fixtures;

internal static class Program
{
    internal static readonly ImageProcessor Processor = new();
    internal static string Root = "";
    internal static string FilePath(string name) => Path.Combine(Root, name);
    private static async Task<int> Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        if (args.Length == 3 && args[0] == "--replacement") return await DistributionChecks.VerifyReplacement(args[1], args[2]);
        Root = Directory.CreateTempSubdirectory("RadimHub.ImageProcessing.Tests-").FullName;
        var suite = new Suite();
        try
        {
            EngineRuntime.EnsureInitialized();
            foreach (ImageFileFormat format in Enum.GetValues<ImageFileFormat>())
            {
                using var image = Fixtures.Patches();
                image.Settings.SetDefine(MagickFormat.Heic, "speed", "8");
                image.Write(FilePath("input." + format), ImageProcessor.NativeFormat(format));
            }
            if (args.Contains("--prism-pc"))
            {
                await PrismCapacityTests.Run(suite, includeHeavyRealConversions: !args.Contains("--fast"));
            }
            else
            {
                await PreflightTests.Run(suite);
                await RasterFormatTests.Run(suite);
                if (!args.Contains("--b1"))
                {
                    await ConversionTests.Run(suite);
                    await ImageDataTests.Run(suite);
                    await BoundaryTests.Run(suite);
                    await StreamAndFileTests.Run(suite);
                    await XmpWarningTests.Run(suite);
                    await PrismCapacityTests.Run(suite, includeHeavyRealConversions: false);
                }
            }
        }
        catch (Exception e) { await suite.Run("runner setup", () => Task.FromException(e)); }
        finally
        {
            try { Directory.Delete(Root, recursive: true); }
            catch (Exception e) { await suite.Run("fixture cleanup", () => Task.FromException(e)); }
        }
        string reports = Path.GetFullPath("TestResults/image-processing");
        Directory.CreateDirectory(reports);
        string report = Path.Combine(reports, DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N") + ".json");
        await using (var stream = new FileStream(report, FileMode.CreateNew))
            await JsonSerializer.SerializeAsync(stream, new { atUtc = DateTime.UtcNow,
                os = System.Runtime.InteropServices.RuntimeInformation.OSDescription,
                runtime = System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription,
                selfContainedRuntime = string.Equals(Path.GetDirectoryName(typeof(object).Assembly.Location),Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory),StringComparison.OrdinalIgnoreCase),
                systemOnlyPath = string.Equals(Environment.GetEnvironmentVariable("PATH"),Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"System32"),StringComparison.OrdinalIgnoreCase),
                results = suite.Results,
                passed = suite.Results.Count(r => r.Passed), failed = suite.Results.Count(r => !r.Passed) }, new JsonSerializerOptions { WriteIndented = true });
        Console.WriteLine($"RESULT: {suite.Results.Count(r => r.Passed)} passed, {suite.Results.Count(r => !r.Passed)} failed");
        Console.WriteLine("REPORT: " + report);
        return suite.Results.All(r => r.Passed) ? 0 : 1;
    }
    internal static void Require([System.Diagnostics.CodeAnalysis.DoesNotReturnIf(false)] bool condition, string message = "Assertion failed")
    {
        if (!condition) throw new InvalidOperationException(message);
    }
    internal static void Error(ImageInspectionResult result, ImageErrorCode code) =>
        Require(!result.Succeeded && result.Error?.Code == code, $"Expected {code}: {result}");
}

internal sealed class Suite
{
    internal List<TestResult> Results { get; } = [];
    internal async Task Run(string name, Func<Task> test)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        try { await test(); Results.Add(new(name, true, watch.Elapsed.TotalMilliseconds, null)); Console.WriteLine("PASS: " + name); }
        catch (Exception e) { Results.Add(new(name, false, watch.Elapsed.TotalMilliseconds, e.ToString())); Console.WriteLine("FAIL: " + name + " | " + e.Message); }
    }
}
internal sealed record TestResult(string Name, bool Passed, double Milliseconds, string? Error);
