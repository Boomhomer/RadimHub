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

/// <summary>
/// The saved work list. Format 2 (IC-E6.1) adds the ledger of files Prism created in its managed download store
/// (<see cref="Managed"/>, <see cref="ManagedFolders"/>): only those may ever be removed by a cleanup. Format 3 (IC-E6.2)
/// adds the SHA-256 of each such file. Formats 1 and 2 are still read: format 1 has no ledger, and the records of format 2
/// lack the digest, so the files they name are never removed (<see cref="ManagedFile.Proven"/>).
/// </summary>
internal sealed record WorklistDocument(string Format, int Version, IReadOnlyList<WorklistItem> Items)
{
    public IReadOnlyList<string> Selected { get; init; } = [];
    public int SortColumn { get; init; }
    public bool Descending { get; init; }
    public IReadOnlyList<ManagedFile> Managed { get; init; } = [];
    public IReadOnlyList<string> ManagedFolders { get; init; } = [];

    internal static WorklistDocument Empty { get; } = new(PrismWorklistStore.FormatName, PrismWorklistStore.FormatVersion, []);
}

/// <summary>
/// The outcome of a save: <see cref="Published"/> when the saved file now holds exactly this document (written, or verified
/// unchanged); <see cref="Changed"/> when it was written; otherwise <see cref="Error"/> says why not.
/// </summary>
internal sealed record WorklistSaveResult(bool Published, bool Changed, string? Error)
{
    internal static WorklistSaveResult Ok(bool changed) => new(true, changed, null);
    internal static WorklistSaveResult Failed(string? error) => new(false, false, error ?? "Pracovní seznam se nepodařilo uložit.");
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
    internal const int FormatVersion = 3;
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

    /// <summary>
    /// An unreadable list is copied exactly beside the file, then an empty list starts; nothing is lost silently. Its ledger
    /// is unknown, so the files it may refer to are never removed: the new list does not record them as Prism's own.
    /// </summary>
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
            "; začíná se s prázdným seznamem. Stažené soubory, na které mohl odkazovat, zůstávají ve spravované složce.");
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
        if (document is null || document.Format != FormatName || document.Version is < 1 or > FormatVersion || document.Items is null ||
            document.Items.Count > MaxItems || document.Selected is null || document.SortColumn is < 0 or > 6 ||
            document.Items.Any(i => !Valid(i)) ||
            document.Items.Select(i => i.Path).Distinct(StringComparer.OrdinalIgnoreCase).Count() != document.Items.Count ||
            document.Managed is null || document.ManagedFolders is null ||
            document.Version == 1 && (document.Managed.Count > 0 || document.ManagedFolders.Count > 0) ||
            document.Managed.Count > MaxItems * 4 || document.ManagedFolders.Count > MaxItems ||
            document.Managed.Any(m => m is null || !FullPath(m.Path) || string.IsNullOrEmpty(m.Volume) || string.IsNullOrEmpty(m.FileId) || m.Bytes < 0 ||
                m.Sha256 is not null && (document.Version < 3 || m.Sha256.Length != 64 || !m.Sha256.All(Uri.IsHexDigit))) ||
            document.Managed.Select(m => m.Path).Distinct(StringComparer.OrdinalIgnoreCase).Count() != document.Managed.Count ||
            document.ManagedFolders.Any(f => !FullPath(f)))
            throw new InvalidDataException("Pracovní seznam má neplatný obsah.");
        return document;
    }

    private static bool Valid(WorklistItem? item) => item is not null && FullPath(item.Path) && item.Root is not null && item.Bytes >= 0 &&
        (item.Image is null || Enum.IsDefined(item.Image.Format) && item.Image.Width > 0 && item.Image.Height > 0 && item.Image.ColorSpace is not null) &&
        (item.Result is not { } result || Enum.IsDefined(result.State) && (result.OutputPath is null || FullPath(result.OutputPath)) &&
            (result.PageOutputs?.All(FullPath) ?? true) && (result.RequestedOutputPath is null || FullPath(result.RequestedOutputPath)));

    private static bool FullPath(string? path) => !string.IsNullOrWhiteSpace(path) && path.IndexOfAny(Path.GetInvalidPathChars()) < 0 && Path.IsPathFullyQualified(path);

    internal static byte[] Encode(WorklistDocument document) => JsonSerializer.SerializeToUtf8Bytes(document, Wire);

    private static string Foreign(bool deleted) =>
        (deleted ? "Soubor pracovního seznamu mezitím zmizel." : "Pracovní seznam změnil jiný program nebo jiné okno RadimNexusu.") +
        " Další změny seznamu se v této relaci neukládají, aby se cizí změny nepřepsaly.";

    /// <summary>
    /// Saves the list atomically and says whether the saved file now holds it. Unchanged content is not written again, but
    /// counts as published only while the file is still the revision this session wrote or read (IC-E6.1, E6-R01); a file
    /// changed by another writer blocks the store. An empty list is not written when there is no document yet. Thread safe.
    /// </summary>
    internal WorklistSaveResult Save(WorklistDocument document)
    {
        byte[] bytes = Encode(document);
        lock (_gate)
        {
            if (_blocked is not null) return WorklistSaveResult.Failed(_blocked);
            if (!_revision.Exists && _written is null && document.Items.Count == 0 && document.Managed.Count == 0) return WorklistSaveResult.Ok(changed: false);
        }
        IDisposable? lease;
        try { lease = _enterWriter?.Invoke(); }
        catch (Exception gate) when (gate is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            return WorklistSaveResult.Failed("Pracovní seznam se teď neuložil: " + gate.Message);
        }
        using (lease)
        lock (_gate)
        {
            if (_blocked is not null) return WorklistSaveResult.Failed(_blocked);
            try
            {
                ConverterSettingsStore.RequireLocal(FilePath);
                if (_written is { } last && last.AsSpan().SequenceEqual(bytes))
                {
                    var actual = _file.Read().Revision;
                    if (actual != _revision) throw new DocumentChangedException(deleted: !actual.Exists);
                    return WorklistSaveResult.Ok(changed: false);
                }
                _revision = _file.Write(_revision, bytes);
                _written = bytes;
                return WorklistSaveResult.Ok(changed: true);
            }
            catch (DocumentChangedException changed)
            {
                _blocked = Foreign(changed.Deleted);
                return WorklistSaveResult.Failed(_blocked);
            }
            catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                return WorklistSaveResult.Failed("Pracovní seznam se nepodařilo uložit. " + failure.Message);
            }
        }
    }

    /// <summary>
    /// IC-E6.1 (E6-R01): runs a cleanup of the managed store only while <paramref name="document"/> is exactly the list this
    /// session last published and the saved file is still that revision. The check and the cleanup run under the shared
    /// restore gate, this store's lock and the document's writer lock, so no list can be published or restored in between.
    /// On any doubt nothing is removed: the result is null and <paramref name="refusal"/> says why.
    /// </summary>
    internal PrismDownloadCleanup? CleanIfCurrent(WorklistDocument document, Func<PrismDownloadCleanup> clean, out string? refusal)
    {
        byte[] bytes = Encode(document);
        IDisposable? lease;
        try { lease = _enterWriter?.Invoke(); }
        catch (Exception gate) when (gate is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            refusal = "Úklid stažených souborů se odložil: " + gate.Message;
            return null;
        }
        using (lease)
        lock (_gate)
        {
            if (_blocked is not null) { refusal = _blocked; return null; }
            if (_written is not { } last || !last.AsSpan().SequenceEqual(bytes)) { refusal = "Uložený seznam už není ten, ze kterého úklid vychází."; return null; }
            try
            {
                ConverterSettingsStore.RequireLocal(FilePath);
                using var writer = _file.AcquireWriter();
                var actual = _file.Read().Revision;
                if (actual != _revision) { _blocked = Foreign(!actual.Exists); refusal = _blocked; return null; }
                refusal = null;
                return clean();
            }
            catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                refusal = "Úklid stažených souborů se odložil: " + failure.Message;
                return null;
            }
        }
    }
}

/// <summary>
/// What a save of the work list carries: the document, the paths that must survive a cleanup of the managed store although
/// the document does not hold them (the previewed file), and the version of the cleanup gate the snapshot was taken at.
/// </summary>
internal sealed record WorklistSnapshot(WorklistDocument Document, IReadOnlyCollection<string> Keep, long Version);

/// <summary>
/// Writes the work list in the background, one write at a time, always the latest snapshot (earlier pending ones are
/// replaced and share its outcome). A requested cleanup of the managed download store runs only after this exact snapshot
/// was published, only while it is still the saved revision (<see cref="PrismWorklistStore.CleanIfCurrent"/>) and only while
/// nothing in the workspace holds the <see cref="Gate"/>; otherwise it waits for a later save.
/// </summary>
internal sealed class PrismWorklistSaver(PrismWorklistStore store, string dataDirectory)
{
    private readonly object _lock = new();
    private readonly List<string> _forgotten = [];
    private WorklistSnapshot? _pending;
    private TaskCompletionSource<WorklistSaveResult>? _waiting;
    private bool _running, _cleanup;
    private Task _worker = Task.CompletedTask;
    private string? _error;
    private int _writes;

    internal PrismWorklistStore Store => store;
    internal PrismCleanupGate Gate { get; } = new();
    /// <summary>Changed publications of this session (tests).</summary>
    internal int Writes => Volatile.Read(ref _writes);
    internal PrismDownloadCleanup? LastCleanup { get; private set; }
    internal string? LastCleanupRefusal { get; private set; }
    /// <summary>Test hook: runs on the worker after a publication, right before the cleanup is checked and started.</summary>
    internal Action? BeforeCleanupForTest { get; set; }

    /// <summary>The last failure since the previous call, or null.</summary>
    internal string? TakeError() { lock (_lock) { var error = _error; _error = null; return error; } }

    /// <summary>Ledger entries a cleanup removed or found gone or foreign since the previous call: the list stops recording them.</summary>
    internal IReadOnlyList<string> TakeForgotten() { lock (_lock) { var forgotten = _forgotten.ToArray(); _forgotten.Clear(); return forgotten; } }

    /// <summary>Queues the snapshot; the task completes with the outcome of its publication (or of a later one that replaced it).</summary>
    internal Task<WorklistSaveResult> Submit(WorklistSnapshot snapshot, bool cleanup = false)
    {
        lock (_lock)
        {
            _pending = snapshot; _cleanup |= cleanup;
            _waiting ??= new(TaskCreationOptions.RunContinuationsAsynchronously);
            var outcome = _waiting.Task;
            if (!_running)
            {
                _running = true;
                // The background write must not inherit a writer lease of the submitting flow.
                using (ExecutionContext.SuppressFlow()) _worker = Task.Run(Run);
            }
            return outcome;
        }
    }

    /// <summary>Completes when every submitted snapshot was written (or failed).</summary>
    internal Task FlushAsync() { lock (_lock) return _running ? _worker : Task.CompletedTask; }

    private void Run()
    {
        while (true)
        {
            WorklistSnapshot snapshot;
            TaskCompletionSource<WorklistSaveResult>? waiting;
            bool cleanup;
            lock (_lock)
            {
                if (_pending is null) { _running = false; return; }
                snapshot = _pending; _pending = null;
                waiting = _waiting; _waiting = null;
                cleanup = _cleanup; _cleanup = false;
            }
            WorklistSaveResult result;
            try
            {
                result = store.Save(snapshot.Document);
                if (!result.Published) lock (_lock) { _error = result.Error; _cleanup |= cleanup; }
                else
                {
                    if (result.Changed) Interlocked.Increment(ref _writes);
                    if (cleanup) Clean(snapshot);
                }
            }
            catch (Exception failure) when (failure is not OutOfMemoryException)
            {
                result = WorklistSaveResult.Failed("Pracovní seznam se nepodařilo uložit. " + failure.Message);
                lock (_lock) { _error = result.Error; _cleanup |= cleanup; }
            }
            waiting?.TrySetResult(result);
        }
    }

    private void Clean(WorklistSnapshot snapshot)
    {
        BeforeCleanupForTest?.Invoke();
        var outcome = store.CleanIfCurrent(snapshot.Document,
            () => PrismDownloadStore.Clean(dataDirectory, snapshot.Document, snapshot.Keep, Gate, snapshot.Version), out string? refusal);
        LastCleanupRefusal = refusal;
        if (outcome is not null) LastCleanup = outcome;
        lock (_lock)
        {
            if (outcome is not null) _forgotten.AddRange(outcome.Forgotten);
            // Work that started meanwhile, or a list that changed meanwhile, postpones the rest to a later save.
            if (outcome is null && store.BlockReason is null || outcome is { Aborted: true }) _cleanup = true;
        }
    }
}
