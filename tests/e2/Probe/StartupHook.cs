using System.Diagnostics;
using System.Reflection;
using System.Runtime.Loader;
using System.Security.Cryptography;
using System.Text.Json;
using ImageMagick;
using RadimHub.ImageProcessing;

// External hook for the local RC. All product assemblies resolve from the Shell publish directory.
public static class StartupHook
{
    private const string Vendor = "D0A95D90AED4B7A0012C15363012639DB7F5F3099412027890E2C4305FAF63AA";
    public static void Initialize()
    {
        var thread = new Thread(Run) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
    }

    private static void Run()
    {
        var checks = new List<string>();
        var report = Environment.GetEnvironmentVariable("E2_RESULT")!;
        try
        {
            using var process = Process.GetCurrentProcess();
            var watch = Stopwatch.StartNew();
            while (process.MainWindowHandle == IntPtr.Zero)
            {
                if (watch.Elapsed.TotalSeconds > 60) throw new TimeoutException("Shell window");
                Thread.Sleep(100);
                process.Refresh();
            }
            checks.Add("Shell window: " + process.MainWindowTitle);
            var tests = AssemblyLoadContext.Default.LoadFromAssemblyPath(Environment.GetEnvironmentVariable("E2_TEST_DLL")!);
            void Exercise(string suite, string method)
            {
                tests.GetType(suite, true)!.GetMethod(method, BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, null);
                checks.Add(suite + "." + method);
            }
            if (Environment.GetEnvironmentVariable("E2_FULL") == "1")
            {
                // Original assertions and isolated module data/singleton in Session.
                Exercise("ImageWorkspaceTests", "Navigation");
                foreach (string method in new[] { "Start", "Collisions", "SourceConflict", "Cancel", "Retry", "Csv", "CsvRejection", "Close" })
                    Exercise("ImageBatchUiTests", method);
            }
            using var image = new MagickImage(MagickColors.Blue, 32, 24);
            foreach (var format in Enum.GetValues<ImageFileFormat>())
            {
                using var input = new MemoryStream(image.ToByteArray(MagickFormat.Png));
                using var output = new MemoryStream();
                var result = new ImageProcessor().ConvertAsync(input, output, new() { Format = format }).GetAwaiter().GetResult();
                if (!result.Succeeded) throw new InvalidOperationException(result.Error?.Message);
                using var decoded = new MagickImage(output.ToArray());
                if (decoded.Format != Enum.Parse<MagickFormat>(format.ToString(), true)
                    || decoded.Width != 32 || decoded.Height != 24) throw new InvalidDataException(format.ToString());
                checks.Add("PNG -> " + format);
            }
            string folder = AppContext.BaseDirectory;
            var native = process.Modules.Cast<ProcessModule>().Single(m => m.ModuleName.Equals("Magick.Native-Q8-x64.dll", StringComparison.OrdinalIgnoreCase));
            string hash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(native.FileName)));
            if (hash != Vendor || !string.Equals(Path.GetDirectoryName(native.FileName), Path.TrimEndingDirectorySeparator(folder), StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException(native.FileName);
            var assemblies = AppDomain.CurrentDomain.GetAssemblies().Where(a => !a.IsDynamic && a.Location.Length > 0 &&
                (a.GetName().Name!.StartsWith("Magick.NET") || a.GetName().Name!.StartsWith("RadimHub") || a.GetName().Name!.EndsWith(".Module")))
                .Where(a => a != tests).Select(a => a.Location).ToArray();
            if (assemblies.Any(p => !string.Equals(Path.GetDirectoryName(p), Path.TrimEndingDirectorySeparator(folder), StringComparison.OrdinalIgnoreCase)))
                throw new InvalidDataException("Assembly outside RC");
            File.WriteAllText(report, JsonSerializer.Serialize(new { executable = process.MainModule!.FileName, native.FileName, hash, assemblies, checks, passed = true }, new JsonSerializerOptions { WriteIndented = true }));
            Environment.Exit(0);
        }
        catch (Exception error)
        {
            File.WriteAllText(report, JsonSerializer.Serialize(new { checks, error = error.ToString(), passed = false }));
            Environment.Exit(1);
        }
    }
}
