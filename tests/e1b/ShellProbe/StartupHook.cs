using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ImageMagick;
using RadimHub.ImageProcessing;

// Test-only .NET startup hook, set on the isolated published Shell process.
public static class StartupHook
{
    public static void Initialize()
    {
        if (Environment.GetEnvironmentVariable("E1B_MODULE_LOG") is { } path)
        {
            AppDomain.CurrentDomain.ProcessExit += (_, _) =>
            {
                using var process = Process.GetCurrentProcess();
                var modules = process.Modules.Cast<ProcessModule>()
                    .Where(m => m.ModuleName.Equals("Magick.Native-Q8-x64.dll", StringComparison.OrdinalIgnoreCase))
                    .Select(m =>
                    {
                        using var file = File.OpenRead(m.FileName);
                        return new { path = m.FileName, sha256 = Convert.ToHexString(SHA256.HashData(file)) };
                    }).ToArray();
                File.WriteAllText(path + "." + process.Id + ".json", JsonSerializer.Serialize(modules));
            };
        }
        else
            Task.Run(ProbeAsync);
    }

    private static async Task ProbeAsync()
    {
        var evidence = Environment.GetEnvironmentVariable("E1B_REPORT")!;
        try
        {
            using var shell = Process.GetCurrentProcess();
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(90));
            while (shell.MainWindowHandle == IntPtr.Zero)
            {
                await Task.Delay(100, deadline.Token);
                shell.Refresh();
            }
            using var source = new MagickImage(MagickColors.Red, 32, 24);
            using var input = new MemoryStream(source.ToByteArray(MagickFormat.Png));
            using var output = new MemoryStream();
            var result = await new ImageProcessor().ConvertAsync(input, output, new() { Format = ImageFileFormat.Avif });
            if (!result.Succeeded) throw new InvalidOperationException(result.Error?.ToString());
            using var decoded = new MagickImage(output.ToArray());
            var module = Process.GetCurrentProcess().Modules.Cast<ProcessModule>()
                .Single(m => m.ModuleName.Equals("Magick.Native-Q8-x64.dll", StringComparison.OrdinalIgnoreCase));
            using var file = File.OpenRead(module.FileName);
            var hash = Convert.ToHexString(SHA256.HashData(file));
            var marker = Encoding.ASCII.GetBytes("RadimHub E1b libheif");
            var marked = output.ToArray().AsSpan().IndexOf(marker) >= 0;
            var valid = Path.GetFullPath(module.FileName).Equals(Path.Combine(AppContext.BaseDirectory, module.ModuleName), StringComparison.OrdinalIgnoreCase)
                && hash == Environment.GetEnvironmentVariable("E1B_SHA256")
                && marked == (Environment.GetEnvironmentVariable("E1B_MARKED") == "1")
                && decoded.Format == MagickFormat.Avif && decoded.Width == 32 && decoded.Height == 24;
            File.WriteAllText(evidence, JsonSerializer.Serialize(new { executable = Environment.ProcessPath, module.FileName, hash, marked, decoded.Width, decoded.Height, valid }));
            Environment.Exit(valid ? 0 : 1);
        }
        catch (Exception error)
        {
            File.WriteAllText(evidence, error.ToString());
            Environment.Exit(1);
        }
    }
}
