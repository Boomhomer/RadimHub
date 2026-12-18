using System.Runtime.InteropServices;
using ImageMagick;
using ImageMagick.Configuration;

namespace RadimHub.ImageProcessing;

internal static class EngineRuntime
{
    // Admission limits live native images across every consumer of this library.
    // This is not a batch queue or a background service.
    internal static readonly SemaphoreSlim Admission = new(2, 2);
    private static readonly object Gate = new();
    private static string? _root;
    internal static string Root
    {
        get { EnsureInitialized(); return _root!; }
    }
    internal static void EnsureInitialized()
    {
        Validation.Require(OperatingSystem.IsWindows() && RuntimeInformation.ProcessArchitecture == Architecture.X64,
            ImageErrorCode.UnsupportedPlatform, "Obrazový engine vyžaduje Windows a 64bitový x64 proces.");
        lock (Gate)
        {
            if (_root is not null) return;
            string root = Directory.CreateTempSubdirectory("RadimHub.ImageProcessing-").FullName;
            try
            {
                string config = Path.Combine(root, "config"), cache = Path.Combine(root, "cache");
                Directory.CreateDirectory(config); Directory.CreateDirectory(cache);
                var files = ConfigurationFiles.Default;
                files.Policy.Data = """
                    <policymap>
                      <policy domain="delegate" rights="none" pattern="*" />
                      <policy domain="filter" rights="none" pattern="*" />
                      <policy domain="coder" rights="none" pattern="*" />
                      <policy domain="coder" rights="read|write" pattern="{JPEG,PNG,WEBP,HEIC,AVIF,TIFF,BMP,GIF}" />
                      <policy domain="coder" rights="read" pattern="XC" />
                      <policy domain="path" rights="none" pattern="@*" />
                      <policy domain="resource" name="map" value="0" />
                      <policy domain="resource" name="memory" value="1GiB" />
                      <policy domain="resource" name="disk" value="4GiB" />
                      <policy domain="resource" name="width" value="32768" />
                      <policy domain="resource" name="height" value="32768" />
                      <policy domain="resource" name="list-length" value="32" />
                    </policymap>
                    """;
                MagickNET.Initialize(files, config);
                MagickNET.SetTempDirectory(cache);
                ResourceLimits.Memory = 1024UL * 1024 * 1024;
                ResourceLimits.Disk = 4UL * 1024 * 1024 * 1024;
                ResourceLimits.Area = 1024UL * 1024 * 1024;
                ResourceLimits.Width = ImageProcessingLimits.DefaultMaxDimension;
                ResourceLimits.Height = ImageProcessingLimits.DefaultMaxDimension;
                ResourceLimits.Thread = 1; ResourceLimits.ListLength = ImageProcessingLimits.DefaultMaxFrames;
                ResourceLimits.MaxProfileSize = (ulong)ImageProcessingLimits.DefaultMaxProfileBytes;
                ResourceLimits.MaxMemoryRequest = 1024UL * 1024 * 1024;
                _root = root;
                AppDomain.CurrentDomain.ProcessExit += (_, _) =>
                {
                    // This directory was created here; never sweep arbitrary TEMP contents.
                    try { Directory.Delete(root, recursive: true); }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                };
            }
            catch
            {
                try { Directory.Delete(root, recursive: true); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                throw;
            }
        }
    }
}
