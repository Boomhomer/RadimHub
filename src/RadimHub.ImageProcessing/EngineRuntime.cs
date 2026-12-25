using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using ImageMagick;
using ImageMagick.Configuration;

namespace RadimHub.ImageProcessing;

/// <summary>
/// Process-wide initialization entry point for the shared native Magick.NET engine.
/// Every direct Magick.NET consumer (Prism, Heritage, Synapse) must call <see cref="EnsureInitialized"/>
/// before its first native call so the security policymap, thread ceiling, and resource limits are
/// configured deterministically once regardless of module activation order.
/// </summary>
public static class ImageRuntime
{
    /// <summary>
    /// Process-wide native width/height ceiling configured once at startup (40 000 px).
    /// Covers Heritage high-resolution scans (up to 40 000 px) while Prism (32 768 px) and Synapse
    /// enforce their own stricter request limits in managed validation and preflight.
    /// </summary>
    public const int NativeMaxDimension = 40_000;

    /// <summary>Indicates whether the shared Magick.NET runtime has been initialized in this process.</summary>
    public static bool IsInitialized => EngineRuntime.IsInitialized;

    /// <summary>Initializes the shared native Magick.NET runtime safely and idempotently (thread-safe).</summary>
    public static void EnsureInitialized() => EngineRuntime.EnsureInitialized();
}

internal static class EngineRuntime
{
    private const string Prefix = "RadimHub.ImageProcessing-";
    private const string LockFileName = ".owner.lock";

    // Process-wide adaptive resource budget shared across every consumer of this library (Prism, Synapse/ImageDownloading, previews).
    internal static readonly ResourceBudget Budget = new(() => _root ?? Path.GetTempPath());

    private static readonly object Gate = new();
    private static string? _root;
    private static string? _cache;
    private static FileStream? _ownerLock;

    internal static bool IsInitialized => Volatile.Read(ref _root) is not null;

    internal static string Root
    {
        get { EnsureInitialized(); return _root!; }
    }

    internal static string CacheDirectory
    {
        get { EnsureInitialized(); return _cache!; }
    }

    internal static void EnsureInitialized()
    {
        if (Volatile.Read(ref _root) is not null) return;
        Validation.Require(OperatingSystem.IsWindows() && RuntimeInformation.ProcessArchitecture == Architecture.X64,
            ImageErrorCode.UnsupportedPlatform, "Obrazový engine vyžaduje Windows a 64bitový x64 proces.");
        lock (Gate)
        {
            if (_root is not null) return;
            SweepOrphanedRoots(Path.GetTempPath());
            string root = Path.Combine(Path.GetTempPath(), $"{Prefix}{Environment.ProcessId}-{Guid.NewGuid():N}");
            Directory.CreateDirectory(root);
            FileStream? ownerLock = null;
            try
            {
                ownerLock = new FileStream(Path.Combine(root, LockFileName), FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None,
                    1, FileOptions.DeleteOnClose);
                string config = Path.Combine(root, "config"), cache = Path.Combine(root, "cache");
                Directory.CreateDirectory(config); Directory.CreateDirectory(cache);

                NativeCeilings ceilings = Budget.ConfigureFromHost();
                ulong memBytes = (ulong)ceilings.MemoryBytes;
                ulong diskBytes = (ulong)ceilings.DiskBytes;
                long memMiB = Math.Max(256, ceilings.MemoryBytes / (1024L * 1024));
                long diskMiB = Math.Max(256, ceilings.DiskBytes / (1024L * 1024));

                int nativeMaxDimension = Math.Max(ImageProcessingLimits.DefaultMaxDimension, ImageRuntime.NativeMaxDimension);
                var files = ConfigurationFiles.Default;
                files.Policy.Data = $$"""
                    <policymap>
                      <policy domain="delegate" rights="none" pattern="*" />
                      <policy domain="filter" rights="none" pattern="*" />
                      <policy domain="coder" rights="none" pattern="*" />
                      <policy domain="coder" rights="read|write" pattern="{JPEG,PNG,WEBP,HEIC,HEIF,AVIF,TIFF,BMP,BMP3,GIF}" />
                      <policy domain="coder" rights="read" pattern="XC" />
                      <policy domain="path" rights="none" pattern="@*" />
                      <policy domain="resource" name="map" value="0" />
                      <policy domain="resource" name="memory" value="{{memMiB.ToString(CultureInfo.InvariantCulture)}}MiB" />
                      <policy domain="resource" name="disk" value="{{diskMiB.ToString(CultureInfo.InvariantCulture)}}MiB" />
                      <policy domain="resource" name="width" value="{{nativeMaxDimension.ToString(CultureInfo.InvariantCulture)}}" />
                      <policy domain="resource" name="height" value="{{nativeMaxDimension.ToString(CultureInfo.InvariantCulture)}}" />
                      <policy domain="resource" name="list-length" value="{{ImageProcessingLimits.DefaultMaxFrames.ToString(CultureInfo.InvariantCulture)}}" />
                    </policymap>
                    """;
                MagickNET.Initialize(files, config);
                MagickNET.SetTempDirectory(cache);
                // Native global limits are configured once at startup and never mutated concurrently during operations.
                ResourceLimits.Memory = memBytes;
                ResourceLimits.Disk = diskBytes;
                ResourceLimits.Area = memBytes;
                ResourceLimits.Width = (ulong)nativeMaxDimension;
                ResourceLimits.Height = (ulong)nativeMaxDimension;
                ResourceLimits.Thread = 1;
                ResourceLimits.ListLength = ImageProcessingLimits.DefaultMaxFrames;
                ResourceLimits.MaxProfileSize = (ulong)ImageProcessingLimits.DefaultMaxProfileBytes;
                ResourceLimits.MaxMemoryRequest = memBytes;
                _ownerLock = ownerLock;
                Volatile.Write(ref _cache, cache);
                Volatile.Write(ref _root, root);
                AppDomain.CurrentDomain.ProcessExit += (_, _) =>
                {
                    try { _ownerLock?.Dispose(); } catch { }
                    // This directory was created here; never sweep arbitrary TEMP contents.
                    try { Directory.Delete(root, recursive: true); }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                };
            }
            catch
            {
                _root = null;
                _cache = null;
                try { ownerLock?.Dispose(); } catch { }
                try { Directory.Delete(root, recursive: true); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                throw;
            }
        }
    }

    /// <summary>
    /// Cleans up orphaned <c>RadimHub.ImageProcessing-*</c> directories left behind by crashed processes.
    /// Live instances hold <c>.owner.lock</c> exclusively and are never touched; unrelated TEMP entries are ignored.
    /// </summary>
    internal static int SweepOrphanedRoots(string tempParent)
    {
        int removed = 0;
        IEnumerable<string> dirs;
        try { dirs = Directory.EnumerateDirectories(tempParent, Prefix + "*", SearchOption.TopDirectoryOnly); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return 0; }

        DateTime legacyCutoffUtc = DateTime.UtcNow.AddMinutes(-15);
        foreach (string dir in dirs)
        {
            string name = Path.GetFileName(dir);
            if (!name.StartsWith(Prefix, StringComparison.Ordinal)) continue;
            string lockFile = Path.Combine(dir, LockFileName);
            if (File.Exists(lockFile))
            {
                // Still held by a live process? Try opening exclusively; if locked, skip immediately.
                try
                {
                    using var probe = new FileStream(lockFile, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { continue; }
            }
            else
            {
                // Older directory without lock file: only delete if its PID (if encoded) is dead or it is clearly stale.
                if (TryExtractPid(name, out int pid) && IsProcessAlive(pid)) continue;
                try
                {
                    if (!TryExtractPid(name, out _) && Directory.GetLastWriteTimeUtc(dir) > legacyCutoffUtc) continue;
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { continue; }
            }
            try { Directory.Delete(dir, recursive: true); removed++; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        return removed;
    }

    private static bool TryExtractPid(string dirName, out int pid)
    {
        pid = 0;
        ReadOnlySpan<char> rest = dirName.AsSpan(Prefix.Length);
        int dash = rest.IndexOf('-');
        return dash > 0 && int.TryParse(rest[..dash], NumberStyles.None, CultureInfo.InvariantCulture, out pid) && pid > 0;
    }

    private static bool IsProcessAlive(int pid)
    {
        if (pid == Environment.ProcessId) return true;
        try { using var p = Process.GetProcessById(pid); return !p.HasExited; }
        catch { return false; }
    }
}
