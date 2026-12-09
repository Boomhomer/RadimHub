using System.Collections.Immutable;
using RadimHub.ImageProcessing;

namespace RadimHub.Modules.ImageConverter;

/// <summary>Availability of a restored or rechecked source.</summary>
internal enum SourceAvailability { Available, Changed, Missing, Unavailable }

internal readonly record struct SourceCheck(SourceAvailability Source, string? Problem, bool OutputMissing);

// IC-E6 (RH-074): the persistent work list. The list, its order and selection, the technical facts of the sources, the
// origin of downloaded sources and the last results are kept in worklist.json (see PrismWorklistStore) and restored when the
// workspace opens again: after a closed tab or a restart. Restoring never converts, downloads or decodes; the files are
// checked in the background. A result of an earlier session is history: it never starts or skips work, and a batch that was
// running when the list was last saved is shown as interrupted with an unknown outcome. Saving runs in the background at most
// once per interval, at a batch start at once, and finally when the workspace closes.
internal sealed partial class ConverterWorkspace
{
    private PrismWorklistSaver _worklist = null!;
    private readonly Dictionary<string, WorklistResult> _history = new(StringComparer.Ordinal);
    private readonly Dictionary<string, DateTime> _writes = new(StringComparer.Ordinal);
    private readonly Dictionary<string, DateTime> _finished = new(StringComparer.Ordinal);
    private readonly Dictionary<string, SourceCheck> _checks = new(StringComparer.Ordinal);
    // IC-E6.1: the ledger of files Prism created in its managed store (only those may ever be removed), and downloaded files
    // on their way into the list (kept by every cleanup until the import that takes them has finished).
    private readonly Dictionary<string, ManagedFile> _owned = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _ownedFolders = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _arriving = new(StringComparer.OrdinalIgnoreCase);
    private IDisposable? _importHold;
    private SynchronizationContext _ui = null!;
    private readonly System.Windows.Forms.Timer _saveTimer = new() { Interval = 2000 };
    private readonly ToolStripMenuItem _checkFiles = MenuItem("CheckFiles", "Zkontrolovat soubory");
    private WorkspaceJobs.Job<IReadOnlyDictionary<string, SourceCheck>>? _checkJob;
    private DateTime _batchStartedUtc;
    private bool _checkAfterImport, _rescanAfterCheck, _cleanupWanted;
    private string? _restoreNote;

    internal PrismWorklistSaver Worklist => _worklist;
    internal IReadOnlyDictionary<string, WorklistResult> History => _history;
    internal IReadOnlyDictionary<string, SourceCheck> Checks => _checks;
    internal bool CheckingFiles => _checkJob is not null;
    /// <summary>Test hook: the save interval of the work list.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal int WorklistIntervalForTest { get => _saveTimer.Interval; set => _saveTimer.Interval = value; }
    internal IReadOnlyDictionary<string, ManagedFile> OwnedFiles => _owned;
    /// <summary>Test hook: replaces the message box that reports a failed last save when the workspace closes.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Action<string>? WorklistFailureNoticeForTest { get; set; }

    /// <summary>Loads the saved list into the workspace; returns what the user should know, or null.</summary>
    private string? RestoreWorklist(ImageConverterServices services)
    {
        _worklist = new(new PrismWorklistStore(services), services.DataDirectory);
        // Results of background saves come back through this context of the user interface thread (also when the thread has
        // no ambient context at the moment a save completes); it outlives the workspace control.
        _ui = new WindowsFormsSynchronizationContext();
        _saveTimer.Tick += (_, _) => { _saveTimer.Stop(); SaveWorklist(); };
        _checkFiles.ToolTipText = "Znovu načte údaje o zdrojích v seznamu a ověří, zda zdroje a výstupy stále existují. Nic nepřevádí.";
        _checkFiles.Click += (_, _) => CheckFiles();
        var (document, message) = _worklist.Store.Load();
        // IC-E6.1: only the files the saved ledger records as Prism's own may go, once the list no longer refers to them. A list
        // that could not be read leaves no ledger: the files it may refer to are not recorded and therefore never removed,
        // in this session and every later one (a new valid list is no consent to remove them).
        if (document is not null)
        {
            foreach (var file in document.Managed) _owned[file.Path] = file;
            _ownedFolders.UnionWith(document.ManagedFolders);
        }
        _cleanupWanted = _worklist.Store.BlockReason is null && _owned.Count + _ownedFolders.Count > 0;
        if (document is null || document.Items.Count == 0) { if (_cleanupWanted) MarkWorklist(); return message; }
        int interrupted = 0;
        foreach (var item in document.Items)
        {
            ImageProcessingError? error = item.ErrorCode is null && item.Error is null ? null
                : new(Enum.TryParse(item.ErrorCode, out ImageErrorCode code) && Enum.IsDefined(code) ? code : ImageErrorCode.InvalidImage,
                    item.Error ?? "Zdroj se při inspekci nepodařilo přečíst.", item.ErrorDetail);
            _items.Add(new(item.Path, item.Root, item.Bytes, error is null ? item.Image?.ToInformation() : null, error));
            if (item.WriteUtc is { } written) _writes[item.Path] = written;
            if (item.Origin is { } origin) _origins[item.Path] = origin;
            if (item.Result is { } result) { _history[item.Path] = result; if (result.Interrupted) interrupted++; }
        }
        var paths = _items.Select(i => i.Path).ToHashSet(StringComparer.Ordinal);
        foreach (string path in document.Selected) if (paths.Contains(path)) _selectedPaths.Add(path);
        _sortColumn = document.SortColumn; _descending = document.Descending;
        _batchStatus.Text = "Obnovený seznam z dřívější práce. Výsledky označené „Dříve“ jsou jen informace; o nové konverzi rozhodujete vy.";
        StartFileCheck();
        _restoreNote = $"Obnoven pracovní seznam: {_items.Count:N0} položek" +
            (interrupted > 0 ? $" · {interrupted:N0} z nedokončené dávky (výsledek neznámý, nic se samo neopakuje)" : "") + ".";
        return _restoreNote + " Kontroluji dostupnost souborů…";
    }

    /// <summary>The list changed: save it after the interval (never more often). A cleanup computed before stops.</summary>
    private void MarkWorklist()
    {
        if (_worklist is null) return;
        _worklist.Gate.Changed();
        if (_stopping) return;
        if (!_saveTimer.Enabled) _saveTimer.Start();
    }

    /// <summary>Saves the list in the background now; a frozen workspace waits until the restore is over.</summary>
    private void SaveWorklist()
    {
        if (_worklist is null) return;
        if (_worklist.TakeError() is { } failure) SetStatus(failure);
        if (_restoreFrozen) return;
        _saveTimer.Stop();
        var saved = _worklist.Submit(WorklistSnapshotNow(), _cleanupWanted);
        _cleanupWanted = false;
        // IC-E6.1 (E6-R05): a failed save is shown as soon as it is known, not only with the next save.
        OnPublished(saved, result =>
        {
            if (result.Published || IsDisposed || _stopping) return;
            if (_worklist.TakeError() is { } failure) SetStatus(failure);
        });
    }

    /// <summary>Runs <paramref name="then"/> on the user interface thread with the outcome of a publication.</summary>
    private void OnPublished(Task<WorklistSaveResult> saved, Action<WorklistSaveResult> then)
    {
        var ui = _ui;
        saved.ContinueWith(task =>
        {
            var result = task.IsCompletedSuccessfully ? task.Result
                : WorklistSaveResult.Failed("Pracovní seznam se nepodařilo uložit. " + task.Exception?.GetBaseException().Message);
            ui.Post(_ => then(result), null);
        }, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
    }

    /// <summary>The work list as it is now. Sources of a running or starting batch are saved as interrupted until it finishes.</summary>
    internal WorklistSnapshot WorklistSnapshotNow()
    {
        foreach (string path in _worklist.TakeForgotten()) { _owned.Remove(path); _ownedFolders.Remove(path); }
        IReadOnlySet<string> running = _startingBatch ? _startingPaths : _batchWork is null ? new HashSet<string>() : _runningPaths;
        var items = _items.Select(item => new WorklistItem(item.Path, item.Root, item.Bytes)
        {
            WriteUtc = _writes.TryGetValue(item.Path, out var written) ? written : null,
            Image = item.Image is null ? null : WorklistImage.Of(item.Image),
            ErrorCode = item.Error?.Code.ToString(), Error = item.Error?.Message, ErrorDetail = item.Error?.Detail,
            Origin = _origins.GetValueOrDefault(item.Path),
            Result = running.Contains(item.Path) ? WorklistResult.Running(item.Bytes, WriteOf(item.Path), _batchStartedUtc)
                : _outcomes.TryGetValue(item.Path, out var row) ? WorklistResult.Of(row.Result, item.Bytes, WriteOf(item.Path), _finished.GetValueOrDefault(item.Path, DateTime.UtcNow))
                : _history.GetValueOrDefault(item.Path)
        }).ToArray();
        var document = WorklistDocument.Empty with
        {
            Items = items, Selected = _items.Where(i => _selectedPaths.Contains(i.Path)).Select(i => i.Path).ToArray(),
            SortColumn = _sortColumn, Descending = _descending,
            Managed = _owned.Values.OrderBy(f => f.Path, StringComparer.OrdinalIgnoreCase).ToArray(),
            ManagedFolders = _ownedFolders.Order(StringComparer.OrdinalIgnoreCase).ToArray()
        };
        var keep = new List<string>(_arriving);
        if (_previewPath is not null) keep.Add(_previewPath);
        return new(document, keep, _worklist.Gate.Version);
        DateTime? WriteOf(string path) => _writes.TryGetValue(path, out var value) ? value : null;
    }

    /// <summary>
    /// The final save when the workspace closes; a batch still running at exit adds its real results when it ends. IC-E6.1
    /// (E6-R05): the outcome of the last publication is reported to the user; closing itself never fails for it.
    /// </summary>
    private async Task FinalWorklistAsync(WorklistSnapshot snapshot, ImageBatchWork? running, ImmutableArray<ImageSourceItem> sources)
    {
        WorklistSaveResult last;
        try
        {
            last = await _worklist.Submit(snapshot).ConfigureAwait(false);
            if (running is not null)
            {
                ImageBatchResult? result = null;
                try { result = await running.Completion.ConfigureAwait(false); }
                catch (Exception error) when (error is not OutOfMemoryException) { }
                if (result is not null) last = await _worklist.Submit(snapshot with { Document = Finished(snapshot.Document, result, sources) }).ConfigureAwait(false);
            }
            await _worklist.FlushAsync().ConfigureAwait(false);
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            last = WorklistSaveResult.Failed("Pracovní seznam se nepodařilo uložit. " + error.Message);
        }
        if (!last.Published) NoticeFinalFailure(last.Error);
    }

    /// <summary>
    /// Shows the failure of the last save without holding up closing: posted to the user interface thread as a message box of
    /// its own (the window that would own it may already be closing). Closing never fails or waits for it.
    /// </summary>
    private void NoticeFinalFailure(string? error)
    {
        string text = "Pracovní seznam Prismu se při zavírání nepodařilo uložit. Při příštím otevření se obnoví naposledy uložený stav." +
            (error is null ? "" : "\r\n\r\n" + error);
        if (WorklistFailureNoticeForTest is { } test) { test(text); return; }
        static void Show(object? text)
        {
            try { MessageBox.Show((string)text!, "Prism – pracovní seznam neuložen", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            catch (Exception failure) when (failure is InvalidOperationException or System.ComponentModel.Win32Exception) { }
        }
        _ui.Post(Show, text);
    }

    /// <summary>The document with the results of a finished batch for its sources; a source without one stays interrupted.</summary>
    internal static WorklistDocument Finished(WorklistDocument document, ImageBatchResult result, ImmutableArray<ImageSourceItem> sources)
    {
        var byPath = result.Items.GroupBy(i => i.SourcePath, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        var running = sources.Select(s => s.Path).ToHashSet(StringComparer.Ordinal);
        var now = DateTime.UtcNow;
        return document with
        {
            Items = document.Items.Select(item => running.Contains(item.Path) && item.Result is { Interrupted: true } && byPath.TryGetValue(item.Path, out var done)
                ? item with { Result = WorklistResult.Of(done, item.Bytes, item.WriteUtc, now) } : item).ToArray()
        };
    }

    /// <summary>Checks the files of the list again: every source and output, then the available sources are inspected anew.</summary>
    internal void CheckFiles()
    {
        if (!CanEdit || _items.Count == 0 || _checkJob is not null) return;
        _rescanAfterCheck = true;
        StartFileCheck();
        SetStatus("Kontroluji soubory seznamu…");
    }

    /// <summary>Starts the background check of the sources and outputs of the list (no decoding, no network beyond the paths).</summary>
    private void StartFileCheck()
    {
        if (_stopping || _items.Count == 0) return;
        _jobs.Cancel(_checkJob);
        if (_checkJob is { Finished.IsCompleted: false }) { _checkAfterImport = true; return; }
        if (_checkJob is { } old) { _jobs.Release(old); _checkJob = null; }
        var entries = _items.Select(i => (i.Path, i.Bytes, Written: _writes.TryGetValue(i.Path, out var w) ? w : (DateTime?)null,
            Outputs: _outcomes.TryGetValue(i.Path, out var row) ? Outputs(row.Result) : _history.TryGetValue(i.Path, out var h) ? h.Outputs.ToArray() : [])).ToArray();
        try { _checkJob = _jobs.StartInternal<IReadOnlyDictionary<string, SourceCheck>>(token => Task.Run(() => Check(entries, token), token)); }
        catch (InvalidOperationException) { return; }
        UpdateActions();
    }

    private static string[] Outputs(ImageBatchItemResult result) =>
        result.State != BatchItemState.Completed ? [] : !result.PageOutputs.IsDefaultOrEmpty ? result.PageOutputs.ToArray() : result.Image?.OutputPath is { } path ? [path] : [];

    internal static IReadOnlyDictionary<string, SourceCheck> Check(IReadOnlyList<(string Path, long Bytes, DateTime? Written, string[] Outputs)> entries, CancellationToken token)
    {
        var checks = new Dictionary<string, SourceCheck>(StringComparer.Ordinal);
        foreach (var (path, bytes, written, outputs) in entries)
        {
            token.ThrowIfCancellationRequested();
            SourceAvailability state; string? problem = null;
            try
            {
                var info = new FileInfo(path);
                state = !info.Exists ? SourceAvailability.Missing
                    : info.Length != bytes || written is { } stamp && info.LastWriteTimeUtc != stamp ? SourceAvailability.Changed : SourceAvailability.Available;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException or ArgumentException or NotSupportedException)
            { state = SourceAvailability.Unavailable; problem = error.Message; }
            bool outputMissing = false;
            foreach (string output in outputs)
            {
                try { if (!File.Exists(output)) { outputMissing = true; break; } }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException) { outputMissing = true; break; }
            }
            checks[path] = new(state, problem, outputMissing);
        }
        return checks;
    }

    private void PollFileCheck()
    {
        if (_checkJob is not { Finished.IsCompleted: true } job) return;
        _checkJob = null;
        if (job.HasValue && job.Error is null)
        {
            var checks = job.Take();
            var paths = _items.Select(i => i.Path).ToHashSet(StringComparer.Ordinal);
            _checks.Clear();
            foreach (var (path, check) in checks) if (paths.Contains(path) && check != default) _checks[path] = check;
            int missing = _checks.Values.Count(c => c.Source == SourceAvailability.Missing), unavailable = _checks.Values.Count(c => c.Source == SourceAvailability.Unavailable),
                changed = _checks.Values.Count(c => c.Source == SourceAvailability.Changed), outputs = _checks.Values.Count(c => c.OutputMissing);
            string note = _restoreNote is null ? "" : _restoreNote + " ";
            _restoreNote = null;
            SetStatus(note + (missing + unavailable + changed + outputs == 0 ? $"Kontrola souborů: všech {_items.Count:N0} zdrojů je dostupných."
                : "Kontrola souborů:" + (missing > 0 ? $" {missing:N0} zdrojů nenalezeno ·" : "") + (unavailable > 0 ? $" {unavailable:N0} nedostupných ·" : "") +
                  (changed > 0 ? $" {changed:N0} změněných od uložení ·" : "") + (outputs > 0 ? $" {outputs:N0} výsledků bez výstupního souboru ·" : "") +
                  " položky zůstávají v seznamu; odeberte je, nebo je zkontrolujte znovu."));
            Rebuild();
        }
        else if (job.Error is not OperationCanceledException) SetStatus("Kontrola souborů selhala: " + job.Error?.Message);
        _jobs.Release(job);
        if (_checkAfterImport && !Importing) { _checkAfterImport = false; StartFileCheck(); }
        else if (_rescanAfterCheck)
        {
            _rescanAfterCheck = false;
            // The found sources are inspected again (their facts and stamps); the missing ones stay as they are.
            if (CanEdit && _items.Any(i => !Unavailable(i.Path))) Import([]);
        }
        UpdateActions();
    }

    /// <summary>A source the last check did not find or could not reach; it is left out of a batch until checked again.</summary>
    private bool Unavailable(string path) => _checks.TryGetValue(path, out var check) && check.Source is SourceAvailability.Missing or SourceAvailability.Unavailable;

    private string? AvailabilityText(string path) => _checks.TryGetValue(path, out var check) ? check.Source switch
    {
        SourceAvailability.Missing => "Zdroj nebyl nalezen",
        SourceAvailability.Unavailable => "Zdroj není dostupný" + (check.Problem is { } problem ? " · " + problem : ""),
        _ => null
    } : null;

    /// <summary>A result of an earlier session no longer describes the source: the source changed since.</summary>
    private bool HistoryStale(ImageSourceItem item, WorklistResult result) =>
        result.SourceBytes is { } bytes && bytes != item.Bytes ||
        result.SourceWriteUtc is { } stamp && _writes.TryGetValue(item.Path, out var written) && written != stamp ||
        _checks.TryGetValue(item.Path, out var check) && check.Source == SourceAvailability.Changed;

    private string HistoryText(ImageSourceItem item, WorklistResult result)
    {
        if (result.Interrupted) return "Přerušeno · výsledek neznámý";
        string state = result.State switch
        {
            BatchItemState.Completed => result.TargetMet == false ? "Dokončeno · cílová velikost nesplněna" : "Dokončeno",
            BatchItemState.Skipped => "Přeskočeno · " + result.Error,
            BatchItemState.Canceled => "Zrušeno",
            _ => "Chyba · " + result.Error
        };
        return "Dříve · " + state + (HistoryStale(item, result) ? " · zdroj se změnil, výsledek není aktuální"
            : _checks.TryGetValue(item.Path, out var check) && check.OutputMissing ? " · výstup chybí" : "");
    }

    private string HistoryDetails(ImageSourceItem item, WorklistResult result)
    {
        var culture = System.Globalization.CultureInfo.GetCultureInfo("cs-CZ");
        string text = "\r\n\r\nVýsledek z dřívější práce (" + result.FinishedUtc.ToLocalTime().ToString("g", culture) + "): " + HistoryText(item, result);
        if (result.Interrupted)
            return text + "\r\nDávka nebyla dokončena, když se seznam naposledy ukládal (ukončení nebo pád aplikace). Zda vznikl výstup, není známo; " +
                "nic se automaticky neopakuje. Zkontrolujte výstupní složku a o novém zpracování rozhodněte sami.";
        if (result.RequestedOutputPath is { } requested) text += "\r\nPožadovaný cíl: " + requested;
        text += "\r\nSkutečný výstup: " + (result.Outputs.Count > 0 ? string.Join("\r\n", result.Outputs) : "nepublikován / nepotvrzen");
        if (result.ErrorCode is { } code) text += "\r\n" + code + "\r\n" + result.Error;
        if (result.Width is { } width && result.Height is { } height)
            text += $"\r\nVýsledek: {width:N0} × {height:N0} px" + (result.OutputBytes is { } written ? $" · {written:N0} B" : "");
        return text + "\r\nHistorický údaj: nepotvrzuje, že výstup stále existuje, a nespouští ani nepřeskakuje práci.";
    }

    /// <summary>Removed items: their downloaded files leave the managed store after the list without them is saved.</summary>
    private void ForgetRemoved(int removedDownloads)
    {
        _cleanupWanted |= removedDownloads > 0;
        MarkWorklist();
    }

    /// <summary>Files a download created: recorded as Prism's own and kept until the import that takes them has finished.</summary>
    private void AdoptDownload(UrlImportResult result)
    {
        foreach (var file in result.Owned) _owned[file.Path] = file;
        if (result.Folder is { } folder && result.Owned.Count > 0) _ownedFolders.Add(Path.GetFullPath(folder));
        _arriving.UnionWith(result.Downloaded);
        MarkWorklist();
    }

    /// <summary>An import has finished (taken, failed or canceled): the cleanup may run again.</summary>
    private void ReleaseImportHold(bool taken)
    {
        if (taken) _arriving.Clear();
        _importHold?.Dispose(); _importHold = null;
    }

    private void DisposeWorklist() { _saveTimer.Dispose(); _importHold?.Dispose(); _importHold = null; }
}
