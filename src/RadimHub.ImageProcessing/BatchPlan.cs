using System.Collections.Immutable;
using Microsoft.Win32.SafeHandles;
using RadimHub.FileNaming;

namespace RadimHub.ImageProcessing;

internal sealed record PlannedSource(int Index, string Path, string OutputPath, FileStream Stream)
{
    /// <summary>The name derived from the source; <see cref="OutputPath"/> becomes the planned name after output planning.</summary>
    internal string Requested { get; set; } = OutputPath;
    /// <summary>The position for the sequence number of a name template (IC-E3).</summary>
    internal int Ordinal { get; init; }
    internal string OutputPath { get; set; } = OutputPath;
    internal OutputDecision Decision { get; init; } = new();
    internal int? InspectedPageCount { get; set; }
    internal string Root { get; init; } = System.IO.Path.GetDirectoryName(Path)!;
}

internal sealed class BatchPlan : IDisposable
{
    internal readonly DirectoryPins Directories;
    internal readonly List<PlannedSource> Sources = [];
    internal readonly HashSet<StorageIdentity> Identities = [];
    internal readonly HashSet<string> Paths = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<SafeFileHandle> _sourceNodes = [];
    private readonly List<FileStream> _protectedStreams = [];
    private readonly Dictionary<string, StorageIdentity> _seenPaths = new(StringComparer.OrdinalIgnoreCase);
    private int _aliases;
    private BatchPlan(RemoteLabScope? lab, bool rejectReparse = false) => Directories = new(lab, rejectReparse);
    private int _entries;
    internal int Duplicates;
    internal ImageBatchRootMap? RootMap;
    /// <summary>Owner of this batch's output reservations; released with the plan.</summary>
    internal readonly object Owner = new();
    /// <summary>Final planned output names of all inputs, filled by output planning.</summary>
    internal readonly HashSet<string> Planned = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>The name template of the batch (IC-E3) and its fixed date; null keeps the names of the sources.</summary>
    internal FileNameTemplate? Template;
    internal ImageOutputNaming? Naming;
    internal DateOnly NamingDate;
    private static bool Candidate(string path) => ImageFormats.IsImagePath(path);

    internal static BatchPlan Create(ImageBatchRequest request, CancellationToken token, RemoteLabScope? lab = null, ImageProcessingLimits? limits = null)
    {
        Validation.Require(OperatingSystem.IsWindows() && Environment.Is64BitProcess, ImageErrorCode.UnsupportedPlatform, "Dávka vyžaduje Windows x64.");
        var settings = request.Settings;
        var effectiveLimits = limits ?? new ImageProcessingLimits();
        Validation.Options(settings.Conversion, effectiveLimits);
        if (settings.Pipeline is not null) Validation.Pipeline(settings.Conversion, settings.Pipeline, effectiveLimits, conversion: true);
        settings.TargetSize?.Validate(settings.Conversion, effectiveLimits);
        Validation.Require(!request.Inputs.IsDefaultOrEmpty && request.Inputs.Length <= settings.MaxSources && request.ProtectedSources.Length <= settings.MaxSources &&
            Enum.IsDefined(settings.OutputMode) && Enum.IsDefined(settings.CollisionPolicy) && settings.Workers is >= 1 and <= 8 &&
            settings.QueueCapacity is >= 1 and <= 256 && settings.MaxSources is >= 1 and <= 100_000,
            ImageErrorCode.InvalidOptions, "Neplatná konfigurace dávky.");
        Validation.Require(ImageBatchSettings.ValidSubfolder(settings.SubfolderName), ImageErrorCode.InvalidOptions, "Zadejte platný název jedné podsložky.");
        string? output = settings.UsesOutputDirectory ? WindowsFileSafety.ResolveMappedPath(settings.OutputDirectory!) : null;
        if (settings.Naming is { } naming && naming.Problem(settings) is { } namingProblem)
            Validation.Require(false, ImageErrorCode.InvalidOptions, "Šablona názvu: " + namingProblem);
        var plan = new BatchPlan(lab);
        if (settings.Naming is { } names)
        {
            plan.Naming = names; plan.Template = FileNameTemplate.Parse(names.Template);
            plan.NamingDate = names.Date ?? DateOnly.FromDateTime(DateTime.Now);
        }
        try
        {
            var roots = new BatchRootLabels(request.RootMap);
            foreach (var (input, protectionOnly) in request.Inputs.Select(i => (i, false))
                .Concat(request.ProtectedSources.Select(p => (new ImageBatchInput(p), true))))
            {
                token.ThrowIfCancellationRequested();
                string path = WindowsFileSafety.ResolveMappedPath(input.Path);
                bool folder = Directory.Exists(path);
                Validation.Require(!protectionOnly || !folder, ImageErrorCode.InvalidOptions, "Chráněný originál musí být soubor, nikoli složka.");
                Validation.Require(input.ImportRoot is null || !folder && !input.Recursive, ImageErrorCode.InvalidOptions,
                    "Připravená položka musí být soubor; složka ani rekurze nesmí změnit složení dávky.");
                Validation.Require(input.Ordinal is null || !folder && input.Ordinal is >= 0 and <= FileNameTemplate.MaxCounter, ImageErrorCode.InvalidOptions,
                    "Pořadí položky je jen pro soubor a musí být nezáporné.");
                string root = input.ImportRoot is null ? folder ? path : Path.GetDirectoryName(path)! : WindowsFileSafety.ResolveMappedPath(input.ImportRoot);
                if (input.ImportRoot is not null)
                {
                    string relative = Path.GetRelativePath(root, path);
                    Validation.Require(!Path.IsPathRooted(relative) && relative != "." && relative != ".." &&
                        !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal), ImageErrorCode.InvalidOptions,
                        "Soubor neleží uvnitř deklarovaného kořene importu.");
                }
                var pinned = plan.Directories.Pin(root);
                var rootId = pinned.Facts.Identity(pinned.Handle);
                // Protection-only sources reserve identities, never output labels.
                string label = protectionOnly ? "" : roots.Label(root, rootId);
                IEnumerable<string> files = folder ? plan.Enumerate(path, input.Recursive, settings, output, token) : [path];
                foreach (string file in files)
                {
                    token.ThrowIfCancellationRequested();
                    Validation.Require(++plan._aliases <= settings.MaxSources * 8L, ImageErrorCode.ResourceLimit, "Překročen limit aliasů dávky.");
                    string parent = Path.GetDirectoryName(file)!;
                    // A single file input was pinned through its parent a moment ago in this iteration (IC-B F-05).
                    var pinnedParent = !folder && string.Equals(parent, root, StringComparison.Ordinal) ? pinned : plan.Directories.Pin(parent);
                    // Keep the symlink node itself as well as the resolved stream alive.
                    var node = WindowsFileSafety.Open(file, WindowsFileSafety.Read, 1, 3, WindowsFileSafety.Reparse);
                    plan._sourceNodes.Add(node);
                    var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read, 1, FileOptions.Asynchronous);
                    bool retained = false;
                    try
                    {
                        var facts = WindowsFileSafety.Describe(stream.SafeFileHandle);
                        facts.Require(StorageUse.ReadSource, lab);
                        string canonical = facts.Path;
                        if (facts.Normalized) plan.Directories.Pin(Path.GetDirectoryName(canonical)!);
                        var identity = facts.Identity(stream.SafeFileHandle);
                        if (plan._seenPaths.TryGetValue(file, out var seen))
                            Validation.Require(seen == identity, ImageErrorCode.UnsupportedFeature,
                                "Stejně porovnávané cesty označují různé soubory; nelze bezpečně deduplikovat.");
                        else plan._seenPaths.Add(file, identity);
                        Validation.Require(plan.Identities.All(i => i.Domain == identity.Domain ||
                            i.Domain.StartsWith("local:", StringComparison.Ordinal) && identity.Domain.StartsWith("local:", StringComparison.Ordinal)),
                            ImageErrorCode.UnsupportedFeature, "Nelze prokázat vztah domén zdrojů pro fyzickou deduplikaci této smíšené dávky.");
                        plan.Paths.Add(file); plan.Paths.Add(canonical);
                        if (!plan.Identities.Add(identity)) { if (!protectionOnly) plan.Duplicates++; continue; }
                        if (protectionOnly) { plan._protectedStreams.Add(stream); retained = true; continue; }
                        Validation.Require(plan.Sources.Count < settings.MaxSources, ImageErrorCode.ResourceLimit, "Překročen limit zdrojů dávky.");
                        string directory = settings.OutputMode switch
                        {
                            BatchOutputMode.BesideSource => parent,
                            BatchOutputMode.ConvertedBesideSource => IsSubfolder(parent, settings) || IsSubfolder(pinnedParent.Canonical, settings)
                                ? parent : Path.Combine(parent, settings.SubfolderName),
                            BatchOutputMode.PreserveDirectoryTree => Path.Combine(output!, label, Path.GetRelativePath(root, parent)),
                            _ => output!
                        };
                        string extension = ImageFormats.Extension(settings.Conversion.Format);
                        int ordinal = input.Ordinal ?? plan.Sources.Count;
                        // A template with dimensions is completed after the sources are inspected (NameByDimensions).
                        string stem = plan.Template is { UsesDimensions: false } ? plan.Name(file, ordinal, settings, null) : Path.GetFileNameWithoutExtension(file);
                        string target = SafeFiles.FullPath(Path.Combine(directory, stem + extension));
                        plan.Sources.Add(new(plan.Sources.Count, file, target, stream) { Root = root, Ordinal = ordinal }); retained = true;
                    }
                    finally { if (!retained) stream.Dispose(); }
                }
            }
            plan.RootMap = roots.Snapshot();
            return plan;
        }
        catch { plan.Dispose(); throw; }
    }
    /// <summary>The output name of a file by the template, without an extension; a refused name fails the whole plan.</summary>
    internal string Name(string file, int ordinal, ImageBatchSettings settings, (int Width, int Height)? size)
    {
        try
        {
            return Template!.Expand(new()
            {
                Name = Path.GetFileNameWithoutExtension(file), Extension = Path.GetExtension(file).TrimStart('.'),
                Format = ImageFormats.Extension(settings.Conversion.Format).TrimStart('.'),
                Counter = (long)Naming!.CounterStart + ordinal is var counter and <= FileNameTemplate.MaxCounter ? (int)counter : null,
                Date = NamingDate, Width = size?.Width, Height = size?.Height,
            }, Naming.CounterDigits);
        }
        catch (FileNameTemplateException e) { Validation.Require(false, ImageErrorCode.InvalidOptions, $"Šablona názvu pro {Path.GetFileName(file)}: {e.Message}"); throw; }
    }

    /// <summary>
    /// IC-E3: names of a template with {Width}/{Height} from the predicted size of each inspected source. A source that could
    /// not be inspected keeps its own name; it fails before its conversion anyway.
    /// </summary>
    internal void NameByDimensions(IReadOnlyDictionary<int, ImageInformation> inspected, ImageProcessor processor, ImageBatchSettings settings)
    {
        if (Template is not { UsesDimensions: true }) return;
        foreach (var source in Sources)
        {
            if (!inspected.TryGetValue(source.Index, out var info)) continue;
            var size = settings.Pipeline is null ? processor.PredictSize(info, settings.Conversion) : processor.PredictSize(info, settings.Conversion, settings.Pipeline);
            if (size is null) continue;
            string target = Path.Combine(Path.GetDirectoryName(source.OutputPath)!, Name(source.Path, source.Ordinal, settings, size) + Path.GetExtension(source.OutputPath));
            source.OutputPath = source.Requested = SafeFiles.FullPath(target);
        }
    }

    private static bool IsSubfolder(string path, ImageBatchSettings settings) =>
        string.Equals(Path.GetFileName(path), settings.SubfolderName, StringComparison.OrdinalIgnoreCase);

    private IEnumerable<string> Enumerate(string root, bool recursive, ImageBatchSettings settings, string? output, CancellationToken token)
    {
        var pending = new Stack<string>(); pending.Push(root);
        var visited = new HashSet<StorageIdentity>();
        StorageIdentity? excludedOutput = null;
        if (recursive && output is not null && Directory.Exists(output))
        {
            var target = Directories.Pin(output);
            excludedOutput = target.Facts.Identity(target.Handle);
        }
        while (pending.TryPop(out string? directory))
        {
            token.ThrowIfCancellationRequested();
            var pinned = Directories.Pin(directory);
            var identity = pinned.Facts.Identity(pinned.Handle);
            if (directory != root && (identity == excludedOutput ||
                settings.OutputMode == BatchOutputMode.ConvertedBesideSource && IsSubfolder(pinned.Canonical, settings))) continue;
            if (!visited.Add(identity)) continue;
            foreach (string path in Directory.EnumerateFileSystemEntries(directory))
            {
                token.ThrowIfCancellationRequested();
                Validation.Require(++_entries <= settings.MaxSources * 8L, ImageErrorCode.ResourceLimit, "Překročen limit procházených položek.");
                FileAttributes attributes = File.GetAttributes(path);
                if ((attributes & FileAttributes.Directory) != 0)
                {
                    if (recursive && !(settings.OutputMode == BatchOutputMode.ConvertedBesideSource && IsSubfolder(path, settings))) pending.Push(path);
                }
                else if (Candidate(path)) yield return SafeFiles.FullPath(path);
            }
        }
    }
    public void Dispose()
    {
        OutputReservations.Release(Owner);
        foreach (var source in Sources) source.Stream.Dispose();
        foreach (var stream in _protectedStreams) stream.Dispose();
        foreach (var node in _sourceNodes) node.Dispose();
        Directories.Dispose();
    }
    internal void CheckOutputDirectories(CancellationToken token)
    {
        foreach (string directory in Sources.Select(s => Path.GetDirectoryName(s.OutputPath)!).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            token.ThrowIfCancellationRequested();
            string? existing = directory;
            while (existing is not null && !Directory.Exists(existing))
            {
                token.ThrowIfCancellationRequested();
                Validation.Require(!File.Exists(existing), ImageErrorCode.InvalidOptions, "Výstupní adresář nebo jeho předek je soubor: " + existing);
                existing = Path.GetDirectoryName(existing);
            }
            Validation.Require(existing is not null, ImageErrorCode.InvalidOptions, "Výstupní adresář nemá dostupný kořen.");
            Directories.Pin(existing!, use: StorageUse.PublishNew);
        }
    }
    internal static BatchPlan NewReport(IEnumerable<string> protectedPaths, bool rejectReparse = false)
    {
        var plan = new BatchPlan(null, rejectReparse);
        try { foreach (string path in protectedPaths) plan.Paths.Add(SafeFiles.FullPath(path)); return plan; }
        catch { plan.Dispose(); throw; }
    }
}
