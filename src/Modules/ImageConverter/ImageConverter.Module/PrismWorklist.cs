using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using RadimHub.ImageProcessing;
using RadimHub.Storage;

namespace RadimHub.Modules.ImageConverter;

/// <summary>Technical facts of a source from its last inspection; restored without decoding the image.</summary>
internal sealed record WorklistImage(ImageFileFormat Format, int Width, int Height, int BitDepth, bool HasAlpha, int Orientation,
    string ColorSpace, bool HasColorProfile, int FrameCount)
{
    internal static WorklistImage Of(ImageInformation image) => new(image.Format, image.Width, image.Height, image.BitDepth,
        image.HasAlpha, image.Orientation, image.ColorSpace, image.HasColorProfile, image.FrameCount);
    internal ImageInformation ToInformation() => new(Format, Width, Height, BitDepth, HasAlpha, Orientation, ColorSpace, HasColorProfile)
    { FrameCount = FrameCount };
}

/// <summary>
/// The last result of a source as it was known. It is history: it never counts as a result of the current session, never
/// starts or skips work and is no proof that its output still exists. <see cref="Interrupted"/> marks a source of a batch
/// that was running when the list was last saved; its outcome is unknown and <see cref="State"/> means nothing then.
/// </summary>
internal sealed record WorklistResult(BatchItemState State, string? OutputPath, IReadOnlyList<string>? PageOutputs,
    string? ErrorCode, string? Error, DateTime FinishedUtc)
{
    public bool Interrupted { get; init; }
    /// <summary>The source length and last write when the result was saved; a different source makes the result out of date.</summary>
    public long? SourceBytes { get; init; }
    public DateTime? SourceWriteUtc { get; init; }
    public string? RequestedOutputPath { get; init; }
    public int? Width { get; init; }
    public int? Height { get; init; }
    public long? OutputBytes { get; init; }
    /// <summary>Whether a requested target size was met; null without one.</summary>
    public bool? TargetMet { get; init; }
    [JsonIgnore] internal bool Uncertain => !Interrupted && ErrorCode == nameof(ImageErrorCode.PublicationUncertain);
    [JsonIgnore] internal IReadOnlyList<string> Outputs => Interrupted ? [] : PageOutputs is { Count: > 0 } pages ? pages : OutputPath is { } path ? [path] : [];

    /// <summary>The result of a finished batch item as it is kept.</summary>
    internal static WorklistResult Of(ImageBatchItemResult result, long sourceBytes, DateTime? sourceWriteUtc, DateTime finishedUtc) =>
        new(result.State, result.Image?.OutputPath, result.PageOutputs.IsDefaultOrEmpty ? null : result.PageOutputs.ToArray(),
            result.Error?.Code.ToString(), result.Error is null ? null : result.Error.Message + (result.Error.Detail is null ? "" : " " + result.Error.Detail),
            finishedUtc)
        {
            SourceBytes = sourceBytes, SourceWriteUtc = sourceWriteUtc,
            RequestedOutputPath = string.IsNullOrEmpty(result.RequestedOutputPath) ? null : result.RequestedOutputPath,
            Width = result.Image?.Width, Height = result.Image?.Height, OutputBytes = result.Image?.BytesWritten,
            TargetMet = result.Image?.TargetSize?.Met
        };

    /// <summary>A source of a running batch: if the list is restored from this, the outcome is unknown.</summary>
    internal static WorklistResult Running(long sourceBytes, DateTime? sourceWriteUtc, DateTime startedUtc) =>
        new(BatchItemState.Canceled, null, null, null, null, startedUtc) { Interrupted = true, SourceBytes = sourceBytes, SourceWriteUtc = sourceWriteUtc };
}

internal sealed record WorklistItem(string Path, string Root, long Bytes)
{
    /// <summary>The last write of the source when it was inspected; with <see cref="Bytes"/> it shows a source changed since.</summary>
    public DateTime? WriteUtc { get; init; }
    public WorklistImage? Image { get; init; }
    public string? ErrorCode { get; init; }
    public string? Error { get; init; }
    public string? ErrorDetail { get; init; }
    /// <summary>The shown address of a downloaded source (without credentials, query and fragment).</summary>
    public string? Origin { get; init; }
    public WorklistResult? Result { get; init; }
}

internal sealed record WorklistDocument(string Format, int Version, IReadOnlyList<WorklistItem> Items)
{
    public IReadOnlyList<string> Selected { get; init; } = [];
    public int SortColumn { get; init; }
    public bool Descending { get; init; }

    internal static WorklistDocument Empty { get; } = new(PrismWorklistStore.FormatName, PrismWorklistStore.FormatVersion, []);
}

/// <summary>
/// IC-E6 (RH-074): the persistent work list <c>worklist.json</c> of the Prism data folder, separate from the settings
/// (<c>workspace.json</c>), profiles, previews, caches and running work. Only metadata: no decoded images, no assets. Writes
/// are atomic and check the loaded revision (Storage <see cref="DocumentFile"/>), under the host's shared restore gate. A
/// document changed by another writer blocks writing for the session instead of being replaced; an unreadable one is kept as
/// an exact copy beside it before an empty list starts; a newer format is never written. The list is operational data: it is
/// not part of the standard backup.
/// </summary>
internal sealed class PrismWorklistStore
{
    internal const string FileName = "worklist.json";
    internal const string FormatName = "radimhub-imageconverter-worklist";
    internal const int FormatVersion = 1;
    internal const int MaxItems = 20_000;

    private static readonly JsonSerializerOptions Wire = new(JsonSerializerDefaults.General)
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false) },
        // A member this version does not know is refused, never silently dropped by the next save.
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false
    };

    private readonly DocumentFile _file;
    private readonly Func<IDisposable>? _enterWriter;
    private readonly object _gate = new();
    private DocumentRevision _revision;
    private string? _blocked = "Pracovní seznam ještě nebyl načten.";
    private byte[]? _written;

    internal PrismWorklistStore(ImageConverterServices services) : this(services.DataDirectory, services.SharedWriter) { }

    internal PrismWorklistStore(string dataDirectory, Func<IDisposable>? enterWriter)
    {
        _file = new(Path.Combine(dataDirectory, FileName));
        _enterWriter = enterWriter;
    }

    internal string FilePath => _file.FilePath;
    /// <summary>Why the list is not saved in this session, or null.</summary>
    internal string? BlockReason { get { lock (_gate) return _blocked; } }

    /// <summary>The saved list, or null without one; <c>Message</c> explains anything the user should know.</summary>
    internal (WorklistDocument? Document, string? Message) Load()
    {
        lock (_gate)
        {
            DocumentSnapshot snapshot;
            try
            {
                ConverterSettingsStore.RequireLocal(FilePath);
                snapshot = _file.Read();
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                _blocked = "Pracovní seznam nelze přečíst, a proto se ani neukládá. " + error.Message;
                return (null, _blocked);
            }
            _revision = snapshot.Revision;
            if (snapshot.Bytes is not { } bytes) { _blocked = null; return (null, null); }
            int version;
            try { version = VersionOf(bytes); }
            catch (InvalidDataException) { return Unreadable(bytes); }
            if (version > FormatVersion)
            {
                _blocked = "Pracovní seznam uložila novější verze Prismu; tato verze ho nečte ani nepřepíše.";
                return (null, _blocked);
            }
            WorklistDocument document;
            try { document = Decode(bytes); }
            catch (InvalidDataException) { return Unreadable(bytes); }
            _blocked = null; _written = bytes;
            return (document, null);
        }
    }

    /// <summary>An unreadable list is copied exactly beside the file, then an empty list starts; nothing is lost silently.</summary>
    private (WorklistDocument?, string?) Unreadable(byte[] bytes)
    {
        string copy = Path.Combine(Path.GetDirectoryName(FilePath)!,
            $"worklist.unreadable-{DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)}-{Guid.NewGuid().ToString("N")[..6]}.json");
        try
        {
            using (var file = new FileStream(copy, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                file.Write(bytes); file.Flush(flushToDisk: true);
            }
            if (!File.ReadAllBytes(copy).AsSpan().SequenceEqual(bytes)) throw new IOException("Kopie neodpovídá originálu.");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            _blocked = "Pracovní seznam není čitelný a jeho kopii nelze vytvořit, proto se nepřepíše. " + error.Message;
            return (null, _blocked);
        }
        _blocked = null;
        return (null, "Uložený pracovní seznam nebyl čitelný. Jeho přesná kopie zůstala v souboru " + Path.GetFileName(copy) +
            "; začíná se s prázdným seznamem.");
    }

    private static int VersionOf(byte[] bytes)
    {
        try
        {
            using var document = JsonDocument.Parse(bytes);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("format", out var format) || format.ValueKind != JsonValueKind.String ||
                format.GetString() != FormatName || !root.TryGetProperty("version", out var version) || !version.TryGetInt32(out int value) || value < 1)
                throw new InvalidDataException("Neznámý dokument.");
            return value;
        }
        catch (Exception error) when (error is JsonException or InvalidOperationException) { throw new InvalidDataException(error.Message, error); }
    }

    internal static WorklistDocument Decode(byte[] bytes)
    {
        WorklistDocument? document;
        try { document = JsonSerializer.Deserialize<WorklistDocument>(bytes, Wire); }
        catch (Exception error) when (error is JsonException or NotSupportedException or ArgumentException or InvalidOperationException)
        { throw new InvalidDataException(error.Message, error); }
        if (document is null || document.Format != FormatName || document.Version != FormatVersion || document.Items is null ||
            document.Items.Count > MaxItems || document.Selected is null || document.SortColumn is < 0 or > 6 ||
            document.Items.Any(i => !Valid(i)) ||
            document.Items.Select(i => i.Path).Distinct(StringComparer.OrdinalIgnoreCase).Count() != document.Items.Count)
            throw new InvalidDataException("Pracovní seznam má neplatný obsah.");
        return document;
    }

    private static bool Valid(WorklistItem? item) => item is not null && FullPath(item.Path) && item.Root is not null && item.Bytes >= 0 &&
        (item.Image is null || Enum.IsDefined(item.Image.Format) && item.Image.Width > 0 && item.Image.Height > 0 && item.Image.ColorSpace is not null) &&
        (item.Result is not { } result || Enum.IsDefined(result.State) && (result.OutputPath is null || FullPath(result.OutputPath)) &&
            (result.PageOutputs?.All(FullPath) ?? true) && (result.RequestedOutputPath is null || FullPath(result.RequestedOutputPath)));

    private static bool FullPath(string? path) => !string.IsNullOrWhiteSpace(path) && path.IndexOfAny(Path.GetInvalidPathChars()) < 0 && Path.IsPathFullyQualified(path);

    internal static byte[] Encode(WorklistDocument document) => JsonSerializer.SerializeToUtf8Bytes(document, Wire);

    /// <summary>
    /// Saves the list atomically. Unchanged content is not written again, and an empty list is not written when there is no
    /// document yet. Thread safe.
    /// </summary>
    internal bool Save(WorklistDocument document, out string? error)
    {
        error = null;
        byte[] bytes = Encode(document);
        lock (_gate)
        {
            if (_blocked is not null) { error = _blocked; return false; }
            if (_written is { } last && last.AsSpan().SequenceEqual(bytes)) return true;
            if (!_revision.Exists && document.Items.Count == 0) return true;
        }
        IDisposable? lease;
        try { lease = _enterWriter?.Invoke(); }
        catch (Exception gate) when (gate is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            error = "Pracovní seznam se teď neuložil: " + gate.Message;
            return false;
        }
        using (lease)
        lock (_gate)
        {
            if (_blocked is not null) { error = _blocked; return false; }
            try
            {
                ConverterSettingsStore.RequireLocal(FilePath);
                _revision = _file.Write(_revision, bytes);
                _written = bytes;
                return true;
            }
            catch (DocumentChangedException changed)
            {
                _blocked = (changed.Deleted ? "Soubor pracovního seznamu mezitím zmizel." : "Pracovní seznam změnil jiný program nebo jiné okno RadimNexusu.") +
                    " Další změny seznamu se v této relaci neukládají, aby se cizí změny nepřepsaly.";
                error = _blocked;
                return false;
            }
            catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                error = "Pracovní seznam se nepodařilo uložit. " + failure.Message;
                return false;
            }
        }
    }
}

/// <summary>
/// What a save of the work list carries: the document, the paths that must survive a cleanup of the managed store although
/// the document does not hold them (downloaded files on their way into the list, the previewed file), and whether nothing
/// that can add such a file (a download or an import) was running when the snapshot was taken.
/// </summary>
internal sealed record WorklistSnapshot(WorklistDocument Document, IReadOnlyCollection<string> Keep, bool CanClean);

/// <summary>
/// Writes the work list in the background, one write at a time, always the latest snapshot (earlier pending ones are
/// replaced). A requested cleanup of the managed download store runs only after a successful write of a snapshot that
/// allows it, so a downloaded file disappears only once the saved list no longer refers to it.
/// </summary>
internal sealed class PrismWorklistSaver(PrismWorklistStore store, string dataDirectory)
{
    private readonly object _lock = new();
    private WorklistSnapshot? _pending;
    private bool _running, _cleanup;
    private Task _worker = Task.CompletedTask;
    private string? _error;
    private int _writes;

    /// <summary>Minimal age of an unreferenced managed file before it is removed (a download of another window may be fresh).</summary>
    internal TimeSpan CleanupGrace { get; set; } = TimeSpan.FromMinutes(10);
    internal PrismWorklistStore Store => store;
    /// <summary>Completed writes of this session (tests).</summary>
    internal int Writes => Volatile.Read(ref _writes);
    internal PrismDownloadCleanup? LastCleanup { get; private set; }

    /// <summary>The last failure since the previous call, or null.</summary>
    internal string? TakeError() { lock (_lock) { var error = _error; _error = null; return error; } }

    internal void Submit(WorklistSnapshot snapshot, bool cleanup = false)
    {
        lock (_lock)
        {
            _pending = snapshot; _cleanup |= cleanup;
            if (_running) return;
            _running = true;
            // The background write must not inherit a writer lease of the submitting flow.
            using (ExecutionContext.SuppressFlow()) _worker = Task.Run(Run);
        }
    }

    /// <summary>Completes when every submitted snapshot was written (or failed).</summary>
    internal Task FlushAsync() { lock (_lock) return _running ? _worker : Task.CompletedTask; }

    private void Run()
    {
        while (true)
        {
            WorklistSnapshot snapshot;
            bool cleanup;
            lock (_lock)
            {
                if (_pending is null) { _running = false; return; }
                snapshot = _pending; _pending = null;
                cleanup = _cleanup && snapshot.CanClean;
                if (cleanup) _cleanup = false;
            }
            try
            {
                if (!store.Save(snapshot.Document, out string? error)) { lock (_lock) { _error = error; _cleanup |= cleanup; } continue; }
                Interlocked.Increment(ref _writes);
                if (cleanup)
                {
                    var referenced = snapshot.Document.Items.SelectMany(i => (i.Result?.Outputs ?? []).Append(i.Path)).Concat(snapshot.Keep);
                    LastCleanup = PrismDownloadStore.Clean(dataDirectory, referenced, CleanupGrace, DateTime.UtcNow);
                }
            }
            catch (Exception failure) when (failure is not OutOfMemoryException)
            {
                lock (_lock) _error = "Pracovní seznam se nepodařilo uložit. " + failure.Message;
            }
        }
    }
}

internal sealed record PrismDownloadCleanup(int Removed, int Kept, IReadOnlyList<string> Problems);

/// <summary>
/// IC-E6: the life cycle of the managed store <c>downloads\</c> of downloaded sources (IC-E5). A downloaded file exists as
/// long as the saved work list refers to it; afterwards a cleanup removes it. Only regular files inside the store are ever
/// removed: links and junctions are neither followed nor removed, nothing outside the store is touched (external originals
/// and published results never lie there; a batch refuses writing into it), and a file younger than the grace period stays.
/// </summary>
internal static class PrismDownloadStore
{
    internal static PrismDownloadCleanup Clean(string dataDirectory, IEnumerable<string> referenced, TimeSpan grace, DateTime nowUtc)
    {
        string root = PrismUrlImport.Root(dataDirectory);
        var keep = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string path in referenced)
        {
            try { keep.Add(Path.GetFullPath(path)); }
            catch (Exception error) when (error is ArgumentException or NotSupportedException or PathTooLongException) { }
        }
        var problems = new List<string>();
        int removed = 0, kept = 0;
        try
        {
            var store = new DirectoryInfo(root);
            if (!store.Exists) return new(0, 0, []);
            if (store.Attributes.HasFlag(FileAttributes.ReparsePoint))
                return new(0, 0, ["Spravovaná složka stažených obrázků je odkaz; úklid se neprovádí."]);
            Walk(store);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            problems.Add(error.Message);
        }
        return new(removed, kept, problems);

        bool Old(FileSystemInfo entry) => nowUtc - Max(entry.CreationTimeUtc, entry.LastWriteTimeUtc) >= grace;

        void Walk(DirectoryInfo directory)
        {
            foreach (var entry in directory.EnumerateFileSystemInfos())
            {
                try
                {
                    // A link is neither followed nor removed: its target may be anything of the user.
                    if (entry.Attributes.HasFlag(FileAttributes.ReparsePoint)) { kept++; continue; }
                    string full = Path.GetFullPath(entry.FullName);
                    if (!PrismUrlImport.IsManaged(dataDirectory, full)) { kept++; continue; }
                    if (entry is DirectoryInfo folder)
                    {
                        Walk(folder);
                        // A folder of one import: its creation time, as removing files inside changes its last write.
                        if (!folder.EnumerateFileSystemInfos().Any() && nowUtc - folder.CreationTimeUtc >= grace) folder.Delete(recursive: false);
                        continue;
                    }
                    if (keep.Contains(full) || !Old(entry)) { kept++; continue; }
                    entry.Delete();
                    removed++;
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException)
                {
                    kept++;
                    problems.Add(Path.GetFileName(entry.FullName) + ": " + error.Message);
                }
            }
        }
    }

    private static DateTime Max(DateTime a, DateTime b) => a > b ? a : b;
}
