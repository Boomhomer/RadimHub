using System.Collections.Immutable;
using Microsoft.Win32.SafeHandles;

namespace RadimHub.ImageProcessing;

internal sealed record PlannedSource(int Index, string Path, string OutputPath, FileStream Stream);

internal sealed class BatchPlan : IDisposable
{
    internal readonly DirectoryPins Directories = new();
    internal readonly List<PlannedSource> Sources = [];
    internal readonly HashSet<WindowsFileSafety.Identity> Identities = [];
    internal readonly HashSet<string> Paths = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<SafeFileHandle> _sourceNodes = [];
    private readonly HashSet<string> _seenPaths = new(StringComparer.OrdinalIgnoreCase);
    private int _entries;
    internal int Duplicates;
    private static bool Candidate(string path) => Path.GetExtension(path).ToLowerInvariant() is ".jpg" or ".jpeg" or ".png" or ".webp" or ".avif";

    internal static BatchPlan Create(ImageBatchRequest request, CancellationToken token)
    {
        Validation.Require(OperatingSystem.IsWindows() && Environment.Is64BitProcess, ImageErrorCode.UnsupportedPlatform, "Dávka vyžaduje Windows x64.");
        var settings = request.Settings;
        Validation.Options(settings.Conversion, new ImageProcessingLimits());
        Validation.Require(!request.Inputs.IsDefaultOrEmpty && request.Inputs.Length <= settings.MaxSources &&
            Enum.IsDefined(settings.OutputMode) && Enum.IsDefined(settings.CollisionPolicy) && settings.Workers is >= 1 and <= 8 &&
            settings.QueueCapacity is >= 1 and <= 256 && settings.MaxSources is >= 1 and <= 100_000,
            ImageErrorCode.InvalidOptions, "Neplatná konfigurace dávky.");
        string? output = settings.OutputMode == BatchOutputMode.ConvertedBesideSource ? null : SafeFiles.FullPath(settings.OutputDirectory!);
        var plan = new BatchPlan();
        try
        {
            var roots = new Dictionary<WindowsFileSafety.Identity, string>();
            var labels = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var input in request.Inputs)
            {
                token.ThrowIfCancellationRequested();
                string path = SafeFiles.FullPath(input.Path);
                bool folder = Directory.Exists(path);
                string root = folder ? path : Path.GetDirectoryName(path)!;
                var pinned = plan.Directories.Pin(root);
                var rootId = WindowsFileSafety.Id(pinned.Handle);
                if (!roots.TryGetValue(rootId, out string? label))
                {
                    string stem = Path.GetFileName(root.TrimEnd('\\'));
                    if (string.IsNullOrEmpty(stem) || stem.Contains(':')) stem = "Root";
                    label = stem;
                    for (int i = 2; !labels.Add(label); i++) label = stem + " (" + i + ")";
                    roots.Add(rootId, label);
                }
                IEnumerable<string> files = folder ? plan.Enumerate(path, input.Recursive, settings.MaxSources, token) : [path];
                foreach (string file in files)
                {
                    token.ThrowIfCancellationRequested();
                    if (!plan._seenPaths.Add(file)) { plan.Duplicates++; continue; }
                    Validation.Require(plan._seenPaths.Count <= settings.MaxSources * 8L, ImageErrorCode.ResourceLimit, "Překročen limit aliasů dávky.");
                    string parent = Path.GetDirectoryName(file)!;
                    plan.Directories.Pin(parent);
                    // Keep the symlink node itself as well as the resolved stream alive.
                    var node = WindowsFileSafety.Open(file, WindowsFileSafety.Read, 1, 3, WindowsFileSafety.Reparse);
                    plan._sourceNodes.Add(node);
                    var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read, 1, FileOptions.Asynchronous);
                    bool retained = false;
                    try
                    {
                        string canonical = WindowsFileSafety.FinalPath(stream.SafeFileHandle);
                        plan.Directories.Pin(Path.GetDirectoryName(canonical)!);
                        plan.Paths.Add(file); plan.Paths.Add(canonical);
                        if (!plan.Identities.Add(WindowsFileSafety.Id(stream.SafeFileHandle))) { plan.Duplicates++; continue; }
                        Validation.Require(plan.Sources.Count < settings.MaxSources, ImageErrorCode.ResourceLimit, "Překročen limit zdrojů dávky.");
                        string directory = settings.OutputMode switch
                        {
                            BatchOutputMode.ConvertedBesideSource => Path.Combine(parent, "Converted"),
                            BatchOutputMode.PreserveDirectoryTree => Path.Combine(output!, label, Path.GetRelativePath(root, parent)),
                            _ => output!
                        };
                        string extension = settings.Conversion.Format switch { ImageFileFormat.Jpeg => ".jpg", ImageFileFormat.Png => ".png", ImageFileFormat.WebP => ".webp", _ => ".avif" };
                        string target = SafeFiles.FullPath(Path.Combine(directory, Path.GetFileNameWithoutExtension(file) + extension));
                        plan.Sources.Add(new(plan.Sources.Count, file, target, stream)); retained = true;
                    }
                    finally { if (!retained) stream.Dispose(); }
                }
            }
            return plan;
        }
        catch { plan.Dispose(); throw; }
    }
    private IEnumerable<string> Enumerate(string root, bool recursive, int limit, CancellationToken token)
    {
        var pending = new Stack<string>(); pending.Push(root);
        var visited = new HashSet<WindowsFileSafety.Identity>();
        while (pending.TryPop(out string? directory))
        {
            token.ThrowIfCancellationRequested();
            var pinned = Directories.Pin(directory);
            if (!visited.Add(WindowsFileSafety.Id(pinned.Handle))) continue;
            foreach (string path in Directory.EnumerateFileSystemEntries(directory))
            {
                token.ThrowIfCancellationRequested();
                Validation.Require(++_entries <= limit * 8L, ImageErrorCode.ResourceLimit, "Překročen limit procházených položek.");
                FileAttributes attributes = File.GetAttributes(path);
                if ((attributes & FileAttributes.Directory) != 0) { if (recursive) pending.Push(path); }
                else if (Candidate(path)) yield return SafeFiles.FullPath(path);
            }
        }
    }
    public void Dispose()
    {
        foreach (var source in Sources) source.Stream.Dispose();
        foreach (var node in _sourceNodes) node.Dispose();
        Directories.Dispose();
    }
}
