using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ImageMagick;
using ImageMagick.Configuration;

namespace RadimHub.ImageEngine.Probe;

internal static class Program
{
    internal static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    internal const ulong MiB = 1024 * 1024;

    private static async Task<int> Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        if (args.Length == 4 && args[0] == "--child")
            return await Measurements.RunChild(args[1], args[2], args[3]);
        if (args.Length != 0 && !(args.Length == 2 && args[0] == "--report"))
        {
            Console.Error.WriteLine("Usage: RadimHub.ImageEngine.Probe [--report new-report.json]");
            return 2;
        }
        string reportPath = Path.GetFullPath(args.Length == 2 ? args[1] : Path.Combine("TestResults",
            "image-engine-phase-a", DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N") + ".json"));
        if (File.Exists(reportPath))
        {
            Console.Error.WriteLine("Refusing to overwrite an existing report: " + reportPath);
            return 2;
        }
        string root = Path.Combine(Path.GetTempPath(), "RadimHub-ImageEngine-Probe-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        File.WriteAllText(Path.Combine(root, ".probe-root"), "RadimHub Image Engine phase A");
        var tests = new ProbeSuite();
        var metadata = new Dictionary<string, object?>
        {
            ["testedAtUtc"] = DateTime.UtcNow,
            ["os"] = RuntimeInformation.OSDescription,
            ["runtime"] = RuntimeInformation.FrameworkDescription,
            ["architecture"] = RuntimeInformation.ProcessArchitecture.ToString(),
            ["logicalProcessors"] = Environment.ProcessorCount,
            ["assemblyVersion"] = Assembly.GetExecutingAssembly().GetName().Version?.ToString(),
            ["hostExecutable"] = Path.GetFileName(Environment.ProcessPath),
            ["selfContainedRuntime"] = string.Equals(Path.GetDirectoryName(typeof(object).Assembly.Location),
                Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory), StringComparison.OrdinalIgnoreCase),
            ["systemOnlyPath"] = string.Equals(Environment.GetEnvironmentVariable("PATH"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "System32"), StringComparison.OrdinalIgnoreCase),
            ["scope"] = "Phase A only: synthetic fixtures, no production module changes",
        };
        try
        {
            Initialize(root);
            metadata["magick"] = MagickNET.Version;
            metadata["imageMagick"] = MagickNET.ImageMagickVersion;
            metadata["delegates"] = MagickNET.Delegates;
            metadata["features"] = MagickNET.Features;
            metadata["limits"] = Limits();
            Console.WriteLine(MagickNET.Version);
            await CodecTests.Register(tests, root);
            await RobustnessTests.Register(tests, root);
            await Measurements.Register(tests, root);
            await DistributionTests.Register(tests);
            metadata["nativeModules"] = Process.GetCurrentProcess().Modules.Cast<ProcessModule>()
                .Where(m => m.ModuleName.Contains("Magick", StringComparison.OrdinalIgnoreCase))
                .Select(m => new { m.ModuleName, m.ModuleMemorySize,
                    sha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(m.FileName))) }).ToArray();
            await tests.Run("distribution: complete bundled notices are present", () =>
            {
                string notices = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "ThirdPartyNotices", "Magick.NET-15.1.0.txt"));
                Check.That(notices.Contains("libheif") && notices.Contains("LESSER GENERAL PUBLIC LICENSE") &&
                    notices.Contains("libwebp") && notices.Contains("libjpeg-turbo"), "Incomplete bundled notices");
                string apache = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "ThirdPartyNotices", "Magick.NET-LICENSE.txt"));
                Check.That(apache.Contains("Apache License") && apache.Contains("Version 2.0"), "Apache license text is missing");
                string patents = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "ThirdPartyNotices", "AOM-PATENTS.txt"));
                Check.That(patents.Contains("Alliance for Open Media Patent License 1.0"), "AOM patent license text is missing");
                return new { bytes = Encoding.UTF8.GetByteCount(notices),
                    sha256 = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(notices))) };
            });
        }
        catch (Exception exception)
        {
            await tests.Run("runner initialization/execution", () => Task.FromException<object?>(exception));
        }
        finally
        {
            try
            {
                Check.That(Path.GetDirectoryName(root) == Path.TrimEndingDirectorySeparator(Path.GetTempPath()) &&
                    Path.GetFileName(root).StartsWith("RadimHub-ImageEngine-Probe-", StringComparison.Ordinal) &&
                    File.Exists(Path.Combine(root, ".probe-root")), "Unsafe cleanup target");
                Directory.Delete(root, recursive: true);
            }
            catch (Exception exception)
            {
                await tests.Run("private fixture cleanup", () => Task.FromException<object?>(exception));
            }
        }
        Directory.CreateDirectory(Path.GetDirectoryName(reportPath)!);
        await using (var output = new FileStream(reportPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            await JsonSerializer.SerializeAsync(output, new { metadata, tests = tests.Results,
                passed = tests.Results.Count(r => r.Passed), failed = tests.Results.Count(r => !r.Passed) }, Json);
        Console.WriteLine($"RESULT: {tests.Results.Count(r => r.Passed)} passed, {tests.Results.Count(r => !r.Passed)} failed");
        Console.WriteLine("REPORT: " + reportPath);
        return tests.Results.All(r => r.Passed) ? 0 : 1;
    }

    internal static void Initialize(string root)
    {
        string nativeTemp = Path.Combine(root, "native-temp");
        Directory.CreateDirectory(nativeTemp);
        var config = ConfigurationFiles.Default;
        // No external delegates, no memory-mapped pixel cache. Resource-limit
        // changes used in negative tests run only in isolated child processes.
        config.Policy.Data = """
            <policymap>
              <policy domain="delegate" rights="none" pattern="*" />
              <policy domain="resource" name="map" value="0" />
              <policy domain="path" rights="none" pattern="@*" />
            </policymap>
            """;
        string configPath = Path.Combine(root, "config-" + Environment.ProcessId);
        Directory.CreateDirectory(configPath);
        MagickNET.Initialize(config, configPath);
        MagickNET.SetTempDirectory(nativeTemp);
        ResourceLimits.Memory = 192 * MiB;
        ResourceLimits.Disk = 512 * MiB;
        ResourceLimits.Area = 32_000_000;
        ResourceLimits.Width = 16_384;
        ResourceLimits.Height = 16_384;
        ResourceLimits.ListLength = 32;
        ResourceLimits.Thread = 1;
    }

    internal static object Limits() => new { memoryBytes = ResourceLimits.Memory, diskBytes = ResourceLimits.Disk,
        area = ResourceLimits.Area, width = ResourceLimits.Width, height = ResourceLimits.Height,
        listLength = ResourceLimits.ListLength, threads = ResourceLimits.Thread, mapBytesPolicy = 0 };
}

internal sealed class ProbeSuite
{
    internal List<ProbeResult> Results { get; } = [];
    internal async Task Run(string name, Func<Task<object?>> test)
    {
        var watch = Stopwatch.StartNew();
        try
        {
            object? evidence = await test();
            Results.Add(new(name, true, watch.Elapsed.TotalMilliseconds, evidence, null));
            Console.WriteLine("PASS: " + name);
        }
        catch (Exception exception)
        {
            Results.Add(new(name, false, watch.Elapsed.TotalMilliseconds, null, exception.ToString()));
            Console.WriteLine("FAIL: " + name + " | " + exception.Message);
        }
    }
    internal Task Run(string name, Func<object?> test) => Run(name, () => Task.FromResult(test()));
}

internal sealed record ProbeResult(string Name, bool Passed, double ElapsedMs, object? Evidence, string? Error);

internal static class Check
{
    internal static void That(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
    internal static void Dimensions(IMagickImage image, uint width, uint height) =>
        That(image.Width == width && image.Height == height, $"Expected {width}x{height}, got {image.Width}x{image.Height}");
    internal static MagickColor Pixel(IMagickImage<byte> image, int x, int y)
    {
        using var pixels = image.GetPixels();
        return new MagickColor(pixels.GetPixel(x, y).ToColor()!);
    }
    internal static int Delta(IMagickImage<byte> a, IMagickImage<byte> b, int x, int y)
    {
        var p = Pixel(a, x, y); var q = Pixel(b, x, y);
        return new[] { Math.Abs(p.R - q.R), Math.Abs(p.G - q.G), Math.Abs(p.B - q.B) }.Max();
    }
}
