using RadimHub.Controls;
using System.Collections.Immutable;
using RadimHub.Contracts;
using RadimHub.ImageProcessing;
using RadimHub.VisualIdentity;

namespace RadimHub.Modules.ImageConverter;

internal sealed partial class ConverterWorkspace
{
    private readonly Button _startBatch = MakeButton("StartBatch", "Spustit", primary: true);
    private readonly Button _cancelBatch = MakeButton("CancelBatch", "Zrušit dávku");
    private readonly ToolStripMenuItem _showProgress = MenuItem("ShowBatchProgress", "Podrobný průběh…");
    private readonly ToolStripMenuItem _retry = MenuItem("RetryErrors", "Opakovat výběr chyb");
    private readonly ToolStripMenuItem _exportCsv = MenuItem("ExportCsv", "Exportovat CSV…");
    private readonly ToolStripMenuItem _openOutput = MenuItem("OpenOutput", "Otevřít výstup");
    private readonly ToolStripMenuItem _showDetails = MenuItem("ShowFullDetails", "Úplný detail…");
    private readonly Label _batchStatus = new() { Name = "BatchProgressSummary", Dock = DockStyle.Fill, AutoEllipsis = true, UseMnemonic = false,
        Text = "Přidejte obrázky a spusťte konverzi." };
    private readonly Dictionary<string, ImageBatchCsvRow> _outcomes = new(StringComparer.Ordinal);
    private ImageBatchWork? _batchWork;
    private ImmutableArray<ImageSourceItem> _runningSources = [];
    private HashSet<string> _runningPaths = new(StringComparer.Ordinal);
    private ImageBatchSettings? _runningSettings;
    private Dictionary<string, int> _runningOrdinals = new(StringComparer.Ordinal);
    private Dictionary<string, ImageBatchRootMap?> _retryRootMaps = new(StringComparer.Ordinal);
    private WorkspaceJobs.Job<ImageBatchCsvResult>? _csvJob;
    private WorkspaceJobs.Job<bool>? _openJob;
    private ImageBatchProgress? _lastProgress;
    private BatchProgressForm? _progressForm;
    private Form? _detailForm;
    private TextBox? _detailText;
    private string _lastStatus = "";
    private bool _cancelRequested;
    internal ImageBatchResult? LastBatchResult { get; private set; }
    internal ImageBatchRequest? LastBatchRequest { get; private set; }
    /// <summary>A batch runs, or waits for its start record to be published (IC-E6.1, E6-R06).</summary>
    internal bool BatchRunning => _batchWork is not null || _startingBatch;
    private bool _startingBatch;
    private IReadOnlySet<string> _startingPaths = new HashSet<string>();
    /// <summary>Test hook: runs right before the conversion session starts, after the start record was published.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Action? BeforeBatchSessionForTest { get; set; }
    /// <summary>Test hook: answers the question whether to start a batch the work list cannot record.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Func<string, bool>? ConfirmUnrecordedBatchForTest { get; set; }

    /// <summary>
    /// IC-E6.2 (E6-R06): the work list is not saved for the rest of the session (changed by another writer, newer format,
    /// unreadable). A batch may still run, but only after the user agreed, knowing it is not recorded.
    /// </summary>
    private bool ConfirmUnrecorded(string reason)
    {
        string text = "Pracovní seznam se v této relaci neukládá. " + reason +
            "\r\n\r\nDávku lze spustit, ale její začátek ani výsledky se do pracovního seznamu nezapíší. Kdyby se aplikace během " +
            "dávky ukončila nebo spadla, Prism po dalším otevření nepozná, které soubory se zpracovávaly." +
            "\r\n\r\nSpustit dávku bez trvalého záznamu?";
        if (ConfirmUnrecordedBatchForTest is { } test) return test(text);
        return MessageBox.Show((IWin32Window?)FindForm() ?? this, text, "Prism – dávka bez záznamu v pracovním seznamu",
            MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
    }

    private const string UnrecordedNote = " Dávka běží bez záznamu v pracovním seznamu (spuštěna s vaším souhlasem).";
    private const string UnrecordedRefused = "Dávka nebyla spuštěna: pracovní seznam se v této relaci neukládá a spuštění bez trvalého záznamu jste nepotvrdili.";
    internal IReadOnlyDictionary<string, ImageBatchCsvRow> Outcomes => _outcomes;
    internal ImageBatchProgress? CurrentProgress => _batchWork is null ? null : _batches.GetProgress(_batchWork.Id);
    internal BatchProgressForm? ProgressForm => _progressForm;
    internal IReadOnlySet<string> SelectedPaths => _selectedPaths;
    internal Task? ExportCompletion => _csvJob?.Finished;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Action<string>? OpenFolderForTest { get; set; }

    private void InitializeBatchActions()
    {
        _startBatch.Click += (_, _) => StartBatch();
        _cancelBatch.Click += (_, _) => CancelBatch();
        _showProgress.Click += (_, _) => ShowBatchProgress();
        _retry.Click += (_, _) => StartBatch(retry: true);
        _rename.Click += (_, _) => OpenRename();
        _checkPlan.Click += (_, _) => CheckPlan();
        _exportCsv.Click += (_, _) =>
        {
            using var dialog = new SaveFileDialog { Title = "Export výsledků CSV – nový soubor", Filter = "CSV UTF-8|*.csv", DefaultExt = "csv", AddExtension = true, OverwritePrompt = false };
            if (dialog.ShowDialog(FindForm()) == DialogResult.OK) ExportCsv(dialog.FileName);
        };
        _openOutput.Click += (_, _) => OpenOutput();
        _showDetails.Click += (_, _) => ShowFullDetails();
        _list.DoubleClick += (_, _) => ShowFullDetails();
        _retry.ToolTipText = "Nově naplánuje pouze vybrané chyby s aktuálním nastavením. Neurčitá publikace se neopakuje.";
        _exportCsv.ToolTipText = "Všechny aktuální výsledky. UTF-8, středník. Pouze nový soubor.";
    }
    internal void StartBatch(bool retry = false)
    {
        if (!CanEdit) return;
        if (PrepareBatch(retry) is not { } prepared) return;
        var (settings, sources) = prepared;
        // IC-D: graphic steps need their decoded assets; they are read and checked once before the batch starts (a snapshot
        // that later library changes do not affect). Settings without graphics start synchronously exactly as before.
        if (settings.Pipeline is { } pipeline && pipeline.RequiredAssets().Any(id => !pipeline.Assets.ContainsKey(id)))
        {
            _ = StartWithAssetsAsync(settings, sources, retry);
            return;
        }
        StartResolved(settings, sources, retry);
    }

    /// <summary>The settings and sources of a batch (or of its preview, IC-E4); null with the reason in the status.</summary>
    private (ImageBatchSettings Settings, ImmutableArray<ImageSourceItem> Sources)? PrepareBatch(bool retry)
    {
        // E7-R01: a pending search is applied first; a scope over the shown rows (selected, shown, retry of the shown
        // selection) stops when that changed them. The whole list does not depend on the view.
        if (CommitPendingSearch() && (retry || Scope != BatchScope.All))
        {
            SetStatus("Hledání se právě uplatnilo a změnilo zobrazené položky, " + (retry ? "chyby se neopakují" : "dávka se nespustila ani plán nezkontroloval") +
                ". Zkontrolujte seznam a akci zopakujte.");
            return null;
        }
        SaveSelection();
        if (_checkJob is not null) { SetStatus("Probíhá kontrola souborů obnoveného seznamu. Dávku spusťte po jejím dokončení."); return null; }
        var sources = ScopeSources(retry);
        // IC-E7: an empty scope refuses the batch; it never falls back to the whole list.
        if (sources.IsEmpty) { SetStatus(retry ? "Vyberte zobrazené chybné položky k opakování. Neurčitou publikaci je nutné nejprve ručně ověřit." : ScopeEmptyText); return null; }
        if (_items.Any(s => _outcomes.TryGetValue(s.Path, out var row) ? row.Result.Error?.Code == ImageErrorCode.PublicationUncertain
                : _history.TryGetValue(s.Path, out var earlier) && earlier.Uncertain))
        { SetStatus("Dávka obsahuje neurčitou publikaci. Nejprve ručně ověřte soubory; tato položka se automaticky ani tlačítkem retry neopakuje."); return null; }
        var settings = Settings with { ValidateBeforeProcessing = true };
        if (Validate(settings) is { } invalid) { SetStatus(Describe(invalid)); return null; }
        if (settings.UsesOutputDirectory && !ValidOutputDirectory(settings.OutputDirectory))
        { SetStatus("Nejprve vyberte výstupní složku s úplnou cestou."); return null; }
        if (ManagedOutput(settings, sources) is { } managed) { SetStatus(managed); return null; }
        return (settings, sources);
    }

    /// <summary>
    /// The sources of a batch or of its plan (IC-E7): the eligible items of the chosen scope, or for a retry the shown selected
    /// items whose current result can be retried. A source the last check did not find is left out (IC-E6). The array is
    /// the immutable snapshot the batch runs with; a later change of the filter or the selection does not touch it.
    /// </summary>
    private ImmutableArray<ImageSourceItem> ScopeSources(bool retry) => retry
        ? _items.Where(i => Eligible(i, Unavailable) && _selectedPaths.Contains(i.Path) && _shownPaths.Contains(i.Path)
            && _outcomes.TryGetValue(i.Path, out var outcome) && CanRetry(outcome.Result)).ToImmutableArray()
        : ScopeItems(Scope).Where(i => Eligible(i, Unavailable)).ToImmutableArray();

    /// <summary>The settings without the decoded assets of their graphic steps; the steps themselves stay.</summary>
    internal static ImageBatchSettings WithoutAssets(ImageBatchSettings settings) =>
        settings.Pipeline is { Assets.Count: > 0 } pipeline
            ? settings with { Pipeline = pipeline.WithAssets(ImmutableDictionary<Guid, ImageAsset>.Empty) } : settings;

    private bool _resolvingAssets;
    internal bool ResolvingAssets => _resolvingAssets;

    private async Task StartWithAssetsAsync(ImageBatchSettings settings, ImmutableArray<ImageSourceItem> sources, bool retry)
    {
        _resolvingAssets = true; UpdateActions();
        SetStatus("Načítám a ověřuji grafiku z knihovny…");
        ImageBatchSettings? resolved = null;
        string? failure = null;
        // Nothing may escape this detached task; every failure is reported and the batch is not started.
        try { resolved = await _conversions.ResolveAssetsAsync(settings).ConfigureAwait(false); }
        catch (Exception error) when (error is not OutOfMemoryException) { failure = error.Message; }
        void Finish()
        {
            _resolvingAssets = false;
            if (IsDisposed) return;
            UpdateActions();
            if (failure is not null) SetStatus("Dávku nelze spustit: " + failure);
            else if (_stopping || !CanEdit) SetStatus("Dávka nebyla spuštěna: Prism mezitím začal jinou práci.");
            else StartResolved(resolved!, sources, retry);
        }
        // The continuation runs on the user interface thread whatever context the awaited work completed on.
        try { if (IsHandleCreated && !IsDisposed) BeginInvoke(Finish); else _resolvingAssets = false; }
        catch (Exception error) when (error is InvalidOperationException or ObjectDisposedException) { _resolvingAssets = false; }
    }

    /// <summary>
    /// IC-E6.1 (E6-R06): a batch starts only after the work list that marks its sources as interrupted was published. Until
    /// then no output can arise; the save runs in the background and the user interface stays responsive (the batch counts
    /// as running and can be canceled). A save that fails refuses the start; a list not saved in this session at all (changed
    /// by another writer, newer format) does not block the work, the status says the batch is not recorded.
    /// </summary>
    private void StartResolved(ImageBatchSettings settings, ImmutableArray<ImageSourceItem> sources, bool retry)
    {
        (PrismConversionRequest Request, ImmutableArray<int> Ordinals)? composed;
        try { composed = ComposeBatch(settings, sources, retry); }
        catch (Exception e) when (e is ArgumentException or IOException or NotSupportedException or InvalidOperationException)
        { SetStatus("Dávku nelze spustit: " + e.Message); return; }
        if (composed is null) return;
        if (_worklist.Store.BlockReason is { } blocked)
        {
            // Nothing can be recorded in this session: the batch starts only with the user's explicit consent.
            if (!ConfirmUnrecorded(blocked)) { SetStatus(UnrecordedRefused); UpdateActions(); return; }
            if (!CanEdit) { SetStatus("Dávka nebyla spuštěna: Prism mezitím začal jinou práci."); return; }
            _cancelRequested = false; _batchStartedUtc = DateTime.UtcNow;
            StartSession(composed.Value, sources, retry, UnrecordedNote);
            return;
        }
        _startingBatch = true; _cancelRequested = false;
        _startingPaths = sources.Select(i => i.Path).ToHashSet(StringComparer.Ordinal);
        _batchStartedUtc = DateTime.UtcNow;
        SetStatus("Zaznamenávám začátek dávky do pracovního seznamu…");
        UpdateActions();
        _saveTimer.Stop();
        var request = composed.Value;
        // The outcome comes back to the user interface thread explicitly: an ambient context may be missing there.
        OnPublished(_worklist.Submit(WorklistSnapshotNow()), recorded => StartWhenRecorded(recorded, request, sources, retry));
    }

    private void StartWhenRecorded(WorklistSaveResult recorded, (PrismConversionRequest Request, ImmutableArray<int> Ordinals) composed, ImmutableArray<ImageSourceItem> sources, bool retry)
    {
        bool wasStarting = _startingBatch;
        _startingBatch = false; _startingPaths = new HashSet<string>();
        if (!wasStarting || _stopping || IsDisposed) return;
        string? note = null;
        if (_cancelRequested)
        {
            _cancelRequested = false;
            SetStatus("Dávka nebyla spuštěna: zrušeno před začátkem. Nic se nepřevedlo.");
        }
        else if (!recorded.Published && _worklist.Store.BlockReason is null)
        {
            // Nothing was published, so there is no start mark to take back: the saved list is still the one before.
            _worklist.TakeError();
            SetStatus("Dávka nebyla spuštěna: začátek dávky se nepodařilo zaznamenat do pracovního seznamu, takže by případné přerušení " +
                "nebylo možné poznat. " + recorded.Error + " Zkuste dávku spustit znovu.");
            UpdateActions();
            return;
        }
        else
        {
            _worklist.TakeError();
            // The store was blocked by this very save (another writer changed the list): nothing is recorded, so the batch
            // starts only with the user's explicit consent.
            if (!recorded.Published)
            {
                if (!ConfirmUnrecorded(_worklist.Store.BlockReason ?? recorded.Error ?? "")) { SetStatus(UnrecordedRefused); UpdateActions(); return; }
                if (_stopping || IsDisposed || !CanEdit) { UpdateActions(); return; }
                note = UnrecordedNote;
            }
            StartSession(composed, sources, retry, note);
            return;
        }
        _worklist.TakeError();
        SaveWorklist(); UpdateActions();
    }

    private void StartSession((PrismConversionRequest Request, ImmutableArray<int> Ordinals) composed, ImmutableArray<ImageSourceItem> sources, bool retry, string? note)
    {
        try
        {
            var (conversion, ordinals) = composed;
            BeforeBatchSessionForTest?.Invoke();
            Control owner = (Control?)FindForm() ?? this;
            var session = _conversions.Start(conversion, new ConflictResolver(this, owner));
            var request = session.BatchRequest;
            _batchWork = new(session.Id, session.Completion);
            LastBatchRequest = request; _runningSources = sources; _runningPaths = sources.Select(i => i.Path).ToHashSet(StringComparer.Ordinal);
            _runningSettings = request.Settings; _cancelRequested = false; _lastProgress = null;
            _retryRootMaps = retry ? sources.ToDictionary(s => s.Path, s => _outcomes[s.Path].RootMap, StringComparer.Ordinal) : new(StringComparer.Ordinal);
            _runningOrdinals = sources.Select((s, index) => (s.Path, ordinals[index])).ToDictionary(p => p.Path, p => p.Item2, StringComparer.Ordinal);
            foreach (var source in sources) { _outcomes.Remove(source.Path); _history.Remove(source.Path); }
            SetStatus("Kontroluji aktuální zdroje a cílové úložiště. Složení dávky a nastavení jsou zamčené." + ScopeNote(sources.Length, retry) + note);
            Rebuild(); UpdateActions();
        }
        catch (Exception e) when (e is ArgumentException or IOException or NotSupportedException or InvalidOperationException)
        {
            // The recorded start mark goes again: nothing ran.
            SetStatus("Dávku nelze spustit: " + e.Message);
            SaveWorklist(); UpdateActions();
        }
    }

    /// <summary>
    /// The interactive conversion request of a batch, the same for its preview (IC-E4): the root map of a retry, the
    /// sequence numbers and the date of a name template. Null with the reason in the status.
    /// </summary>
    private (PrismConversionRequest Request, ImmutableArray<int> Ordinals)? ComposeBatch(ImageBatchSettings settings, ImmutableArray<ImageSourceItem> sources, bool retry)
    {
        ImageBatchRootMap? rootMap = null;
        if (retry)
        {
            rootMap = _outcomes[sources[0].Path].RootMap;
            if (rootMap is null || sources.Any(s => !ReferenceEquals(rootMap, _outcomes[s.Path].RootMap)))
            {
                if (settings.OutputMode == BatchOutputMode.PreserveDirectoryTree)
                { SetStatus("Pro retry chybí společná původní mapa importních kořenů. Vyberte chyby jedné dávky nebo spusťte novou úplnou dávku."); return null; }
                rootMap = null;
            }
        }
        // IC-E3: a template names the outputs by the position in the batch and by its date. A retry keeps both from the
        // original batch, so a retried file gets the name it would have got the first time.
        // The number follows the list as the user sees it (its current sorting), not the order of import or completion.
        var shown = DisplayOrder(sources.Select(s => s.Path));
        var ordinals = sources.Select(s => retry ? _outcomes[s.Path].Ordinal ?? shown[s.Path] : shown[s.Path]).ToImmutableArray();
        if (settings.Naming is { } naming)
        {
            var dates = retry ? sources.Select(s => _outcomes[s.Path].Settings.Naming?.Date).Distinct().ToArray() : [];
            if (dates.Length > 1 && FileNaming.FileNameTemplate.Parse(naming.Template).UsesDate)
            { SetStatus("Vybrané chyby pocházejí z dávek s různým datem pro {Date}. Opakujte chyby každé dávky zvlášť."); return null; }
            settings = settings with { Naming = naming with { Date = dates.FirstOrDefault() ?? DateOnly.FromDateTime(DateTime.Now) } };
        }
        // IC-B B2: the manual batch is an interactive conversion of the shared orchestration. Profile v1 stores "ask before
        // replacing" as Overwrite; the service turns it into Ask, so a profile never authorizes an unattended replacement.
        var request = new PrismConversionRequest(sources.Select((i, index) => new ImageBatchInput(i.Path) { ImportRoot = i.Root, Ordinal = ordinals[index] }).ToImmutableArray(), settings)
        {
            Interaction = PrismConversionInteraction.Interactive, ProtectedSources = _items.Where(i => !Unavailable(i.Path)).Select(i => i.Path).ToImmutableArray(), RootMap = rootMap
        };
        return (request, ordinals);
    }

    private string ScopeNote(int count, bool retry) => retry ? $" Opakuje se {count:N0} vybraných chyb." : Scope switch
    {
        BatchScope.Selected => $" Rozsah: vybrané ({count:N0}).",
        BatchScope.Shown => $" Rozsah: zobrazené ({count:N0}).",
        _ => $" Rozsah: celý seznam ({count:N0}).",
    };

    /// <summary>
    /// The position of each of <paramref name="paths"/> among them in the sorted order of the whole list (from 0). IC-E7:
    /// a filter does not change the numbering, the sources keep their order relative to each other.
    /// </summary>
    private Dictionary<string, int> DisplayOrder(IEnumerable<string> paths)
    {
        var wanted = paths.ToHashSet(StringComparer.Ordinal);
        var order = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var item in _sorted) if (wanted.Contains(item.Path)) order.TryAdd(item.Path, order.Count);
        foreach (string path in wanted) order.TryAdd(path, order.Count);
        return order;
    }

    internal static bool CanRetry(ImageBatchItemResult result) => result.State == BatchItemState.Failed && result.Error?.Code != ImageErrorCode.PublicationUncertain;
    internal void CancelBatch()
    {
        if (_startingBatch && !_cancelRequested)
        {
            _cancelRequested = true;
            SetStatus("Zrušení vyžádáno; dávka se nespustí.");
            UpdateActions();
            return;
        }
        if (_batchWork is null || _batchWork.Completion.IsCompleted) return;
        _cancelRequested = true; _batches.Cancel(_batchWork.Id);
        SetStatus("Zrušení vyžádáno. Čekám na skutečný konec pracovníků a úklidu; hotové výsledky zůstanou zachované.");
        UpdateActions();
    }
    private void PollBatch()
    {
        if (_batchWork is { } work)
        {
            var progress = _batches.GetProgress(work.Id) ?? new(0, 0, 0, 0) { Checking = true };
            _lastProgress = progress;
            string text = ProgressText(progress, _cancelRequested);
            _batchStatus.Text = text; _batchStatus.AccessibleDescription = text; _tips.SetToolTip(_batchStatus, text);
            _progressForm?.UpdateProgress(progress, text, running: true, _cancelRequested);
            if (work.Completion.IsCompleted)
            {
                var result = work.Completion.GetAwaiter().GetResult(); LastBatchResult = result;
                // IC-D7 (review P2-02): the decoded assets of the snapshot are released with the batch; results, CSV and
                // retry keep the steps only (a retry resolves the assets again from the library).
                if (LastBatchRequest is { Settings.Pipeline.Assets.Count: > 0 } finished)
                    LastBatchRequest = new(finished.Inputs, WithoutAssets(finished.Settings), finished.ProtectedSources) { RootMap = finished.RootMap };
                ApplyResults(result, _runningSources, WithoutAssets(_runningSettings!));
                var finalRows = _runningSources.Select(s => _outcomes[s.Path].Result).ToArray();
                _batchWork = null; _runningSources = []; _runningPaths.Clear(); _runningSettings = null; _retryRootMaps.Clear(); _runningOrdinals.Clear();
                var final = new ImageBatchProgress(finalRows.Length, finalRows.Length, 0, 0)
                {
                    Completed = finalRows.Count(i => i.State == BatchItemState.Completed), Skipped = finalRows.Count(i => i.State == BatchItemState.Skipped),
                    Failed = finalRows.Count(i => i.State == BatchItemState.Failed), Canceled = finalRows.Count(i => i.State == BatchItemState.Canceled),
                };
                _lastProgress = final;
                string completed = ProgressText(final, false) + (result.Canceled ? " · Zrušeno po dokončení práce" : " · Práce i úklid dokončeny");
                _batchStatus.Text = completed; _batchStatus.AccessibleDescription = completed; _tips.SetToolTip(_batchStatus, completed);
                _progressForm?.UpdateProgress(final, completed, running: false, canceled: false);
                SetStatus(result.Error is null ? completed : Describe(result.Error)); Rebuild(); SaveWorklist();
            }
        }
        if (_csvJob is { Finished.IsCompleted: true } csv)
        {
            if (csv.HasValue)
            { var result = csv.Take(); SetStatus(result.Error is null ? "CSV uloženo: " + result.OutputPath : Describe(result.Error)); }
            else SetStatus(csv.Error is OperationCanceledException ? "Export CSV zrušen; nedokončený report nebyl publikován." : "Export CSV selhal: " + csv.Error?.Message);
            _jobs.Release(csv); _csvJob = null;
        }
        if (_openJob is { Finished.IsCompleted: true } opened)
        {
            if (opened.Error is not null) SetStatus("Výstupní složku nelze otevřít: " + opened.Error.Message);
            _jobs.Release(opened); _openJob = null;
        }
    }
    private void ApplyResults(ImageBatchResult result, ImmutableArray<ImageSourceItem> sources, ImageBatchSettings settings)
    {
        var byPath = result.Items.ToDictionary(i => i.SourcePath, StringComparer.OrdinalIgnoreCase);
        var finished = DateTime.UtcNow;
        foreach (var source in sources)
        {
            _finished[source.Path] = finished; _history.Remove(source.Path);
            if (!byPath.TryGetValue(source.Path, out var item))
                item = new(0, source.Path, "", result.Error is not null ? BatchItemState.Failed : result.Canceled ? BatchItemState.Canceled : BatchItemState.Skipped,
                    null, result.Error ?? (result.Canceled ? null : new(ImageErrorCode.Collision, "Soubor byl při novém plánování sloučen s fyzickým aliasem.")));
            _outcomes[source.Path] = new(source, item, settings)
            {
                RootMap = _retryRootMaps.GetValueOrDefault(source.Path) ?? result.RootMap ?? LastBatchRequest?.RootMap,
                Ordinal = _runningOrdinals.TryGetValue(source.Path, out int ordinal) ? ordinal : null
            };
        }
    }
    private static string ProgressText(ImageBatchProgress p, bool cancel) =>
        $"Celkem {p.Total:N0} · dokončeno {p.Completed:N0} · přeskočeno {p.Skipped:N0} · chyby {p.Failed:N0} · zrušeno {p.Canceled:N0} · aktivní {p.Active:N0} · " +
        (cancel ? "ruší se…" : p.Checking ? "kontrola…" : p.Total > 0 ? $"{p.Finished * 100d / p.Total:N0} %" : "plánování…");
    internal void ShowBatchProgress()
    {
        if (_progressForm is null || _progressForm.IsDisposed)
        {
            _progressForm = new(CancelBatch); ThemeBatchDialogs(_dark ? HubTheme.Dark : HubTheme.Light);
        }
        _progressForm.UpdateProgress(_lastProgress ?? new(0, 0, 0, 0) { Checking = true }, _batchStatus.Text, _batchWork is not null, _cancelRequested);
        Kick();
        if (!_progressForm.Visible) _progressForm.Show(FindForm());
        _progressForm.Activate();
    }
    private static bool ValidOutputDirectory(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path) || path.IndexOfAny(Path.GetInvalidPathChars()) >= 0) return false;
        return !File.Exists(path);
    }

    private void UpdateBatchActions()
    {
        _startBatch.Enabled = CanEdit && (!Settings.UsesOutputDirectory || ValidOutputDirectory(Settings.OutputDirectory))
            && Validate(Settings) is null && _checkJob is null && ScopeEligible() > 0;
        _cancelBatch.Enabled = !_stopping && !_cancelRequested && (_startingBatch || _batchWork is not null && !_batchWork.Completion.IsCompleted);
        _showProgress.Enabled = !_stopping && (_batchWork is not null || LastBatchResult is not null);
        _rename.Enabled = CanRename;
        _checkPlan.Enabled = CanEdit && _planJob is null && _checkJob is null && ScopeEligible() > 0;
        _retry.Enabled = CanEdit && !ScopeSources(retry: true).IsEmpty;
        _exportCsv.Enabled = !_stopping && _batchWork is null && _batches.IsQuiescent && _csvJob is null && _outcomes.Count > 0;
        _openOutput.Enabled = !_stopping && _openJob is null && SelectedOutputDirectory() is not null;
        _showDetails.Enabled = !_stopping;
    }
    private bool HasError(ImageSourceItem item) => item.Error is not null || Unavailable(item.Path) || (_outcomes.TryGetValue(item.Path, out var row)
        ? row.Result.State == BatchItemState.Failed : _history.TryGetValue(item.Path, out var earlier) && !earlier.Interrupted && earlier.State == BatchItemState.Failed);
    private string OutputPath(string path) => _outcomes.TryGetValue(path, out var row) ? row.Result.Image?.OutputPath ?? ""
        : _history.TryGetValue(path, out var earlier) && earlier.Outputs.Count > 0 ? earlier.Outputs[0] : "";
    private string StateText(ImageSourceItem item)
    {
        if (_outcomes.TryGetValue(item.Path, out var row)) return row.Result.State switch
        {
            BatchItemState.Completed => row.Result.Image?.TargetSize is { Met: false } ? "Dokončeno · cílová velikost nesplněna" : "Dokončeno",
            BatchItemState.Skipped => "Přeskočeno · " + row.Result.Error?.Message,
            BatchItemState.Canceled => "Zrušeno", _ => "Chyba · " + row.Result.Error?.Message,
        };
        if (_batchWork is not null && _runningPaths.Contains(item.Path)) return "V dávce · výsledky po dokončení";
        if (AvailabilityText(item.Path) is { } unavailable) return unavailable;
        if (item.Error is not null) return item.Error.Message;
        if (_history.TryGetValue(item.Path, out var earlier)) return HistoryText(item, earlier);
        return _checks.TryGetValue(item.Path, out var check) && check.Source == SourceAvailability.Changed ? "Připraveno · zdroj se od uložení změnil" : "Připraveno";
    }
    private string FullDetails(ImageSourceItem item)
    {
        string text = item.Path + (Origin(item.Path) is { } origin ? "\r\nStaženo z: " + origin : "") + "\r\n\r\n" + Details(item);
        if (_outcomes.TryGetValue(item.Path, out var row)) text += "\r\n\r\n" + StateText(item) + "\r\nPožadovaný cíl: " + row.Result.RequestedOutputPath +
            "\r\nSkutečný výstup: " + (row.Result.PageOutputs.Length > 0 ? string.Join("\r\n", row.Result.PageOutputs) : row.Result.Image?.OutputPath ?? "nepublikován / nepotvrzen") +
            (row.Result.SkippedPages == 0 ? "" : $"\r\nPřeskočené stránky: {row.Result.SkippedPages}") +
            (row.Result.Error is null ? "" : "\r\n" + row.Result.Error.Code + "\r\n" + Describe(row.Result.Error)) +
            (row.Result.Image is null ? "" : $"\r\nVýsledek: {row.Result.Image.Width:N0} × {row.Result.Image.Height:N0} px · {row.Result.Image.BytesWritten:N0} B · {row.Result.Image.Elapsed.TotalMilliseconds:N0} ms\r\n" +
                TargetText(row.Result.Image.TargetSize) + string.Join("\r\n", row.Result.Image.Warnings));
        else if (_history.TryGetValue(item.Path, out var earlier)) text += HistoryDetails(item, earlier);
        if (AvailabilityText(item.Path) is { } unavailable) text += "\r\n\r\n" + unavailable + ". Položka zůstává v seznamu a do dávky se nezařadí; odeberte ji, nebo soubory zkontrolujte znovu.";
        return text;
    }

    /// <summary>The compression to a target size of a result (IC-D) as one line, or nothing without it.</summary>
    internal static string TargetText(ImageTargetSizeReport? report)
    {
        if (report is null) return "";
        var culture = System.Globalization.CultureInfo.GetCultureInfo("cs-CZ");
        return $"Cílová velikost nejvýše {ImageConverterServices.SizeText(report.MaxBytes, culture)}: " +
            (report.Met ? "splněna" : "nesplněna") + $" · {report.Bytes.ToString("N0", culture)} B · kvalita {report.Quality}" +
            (report.Downscaled ? $" · zmenšeno na {report.Width} × {report.Height} px" : "") + $" · pokusů {report.Attempts}\r\n";
    }
    private void UpdateSelectedDetails(ImageSourceItem? item)
    {
        if (item is null)
        {
            _details.AccessibleDescription = _details.Text; _tips.SetToolTip(_details, _details.Text);
            if (_detailText is not null && !_detailText.IsDisposed && _detailForm?.Visible == true)
            { _detailText.Text = "Stav pracovní plochy:\r\n" + _lastStatus; _detailText.AccessibleDescription = _detailText.Text; }
            return;
        }
        string full = FullDetails(item); _details.AccessibleDescription = full; _tips.SetToolTip(_details, full);
        if (_outcomes.TryGetValue(item.Path, out var result)) _details.Text = Path.GetFileName(item.Path) + "\r\n\r\n" + StateText(item) +
            (result.Result.Image is { } image ? $" · {image.Width:N0} × {image.Height:N0} px" : "") + "\r\n" + OutputPath(item.Path);
        if (_detailText is not null && !_detailText.IsDisposed && _detailForm?.Visible == true)
        { _detailText.Text = full + "\r\n\r\nStav pracovní plochy:\r\n" + _lastStatus; _detailText.AccessibleDescription = _detailText.Text; }
    }
    internal void ShowFullDetails() => ShowFullDetails(null);
    /// <summary>The details of <paramref name="item"/> (the item of the context menu), else of the first selected shown row.</summary>
    private void ShowFullDetails(ImageSourceItem? item)
    {
        CommitPendingSearch();
        if (_detailForm is null || _detailForm.IsDisposed)
        {
            _detailForm = new Form { Text = "Úplný detail obrázku a dávky", Size = new(760, 480), MinimumSize = new(420, 260), AutoScaleMode = AutoScaleMode.Dpi };
            _detailText = new FluentTextBox { Name = "FullImageDetails", AccessibleName = "Úplné cesty a chybové zprávy", Dock = DockStyle.Fill,
                Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both, WordWrap = false, MaxLength = 0 };
            _detailForm.Controls.Add(_detailText); ThemeBatchDialogs(_dark ? HubTheme.Dark : HubTheme.Light);
        }
        var selected = item ?? _visible.FirstOrDefault(i => _selectedPaths.Contains(i.Path));
        _detailText!.Text = (selected is null ? "" : FullDetails(selected) + "\r\n\r\n") + "Stav pracovní plochy:\r\n" + _lastStatus;
        _detailText.AccessibleDescription = _detailText.Text;
        if (!_detailForm.Visible) _detailForm.Show(FindForm());
        _detailForm.Activate(); _detailText.Focus(); _detailText.Select(0, 0);
    }
    internal void ExportCsv(string path)
    {
        if (_stopping || _batchWork is not null || !_batches.IsQuiescent || _csvJob is not null || _outcomes.Count == 0) return;
        var rows = _outcomes.Values.OrderBy(r => r.Source.Path, StringComparer.Ordinal).ToImmutableArray();
        var protectedPaths = _items.Select(i => i.Path).ToImmutableArray();
        try
        {
            _csvJob = _jobs.Start("Export výsledků CSV", (ct, _) => new ImageBatchCsvExporter().SaveAsync(path, rows, protectedPaths, ct), failure: r => r.Error?.Message);
            SetStatus("Ukládám kompletní CSV do nového souboru…");
        }
        catch (InvalidOperationException e) { SetStatus(e.Message); }
        UpdateActions();
    }
    private string? SelectedOutputDirectory()
    {
        var path = _outcomes.Values.FirstOrDefault(r => _selectedPaths.Contains(r.Source.Path) && _shownPaths.Contains(r.Source.Path) && r.Result.Image?.OutputPath is not null)?.Result.Image?.OutputPath
            ?? _outcomes.Values.FirstOrDefault(r => r.Result.Image?.OutputPath is not null)?.Result.Image?.OutputPath;
        return path is null ? null : Path.GetDirectoryName(path);
    }
    internal void OpenOutput()
    {
        if (PendingViewChanged("výstupní složka se neotevřela")) return;
        if (_stopping || _openJob is not null || SelectedOutputDirectory() is not { } directory) return;
        var test = OpenFolderForTest;
        try
        {
            _openJob = _jobs.Start("Otevření výstupní složky", (ct, _) =>
            {
                ct.ThrowIfCancellationRequested();
                if (!Directory.Exists(directory)) throw new IOException("Výstupní složka již neexistuje: " + directory);
                // IC-E7: the shared controlled shell action (no command line built from the path).
                if (test is not null) test(directory);
                else if (ShellLocations.OpenFolder(directory) is { } problem) throw new IOException(problem);
                return Task.FromResult(true);
            });
            Kick();
        }
        catch (InvalidOperationException e) { SetStatus(e.Message); }
    }
    private void ThemeBatchDialogs(HubTheme theme)
    {
        var colors = ThemeColors.For(theme);
        void Paint(Control control)
        {
            control.BackColor = control is TextBoxBase ? (RadimHub.Controls.ControlTokens.For(_dark).Panel) : BackColor;
            control.ForeColor = colors.Text;
            foreach (Control child in control.Controls) Paint(child);
        }
        if (_progressForm is not null) Paint(_progressForm);
        _progressForm?.ApplyColors(colors);
        if (_detailForm is not null) Paint(_detailForm);
    }
    private void DisposeBatchDialogs() { _progressForm?.Dispose(); _detailForm?.Dispose(); }
    private void PruneOutcomes()
    {
        var paths = _items.Select(i => i.Path).ToHashSet(StringComparer.Ordinal);
        foreach (string path in _outcomes.Keys.Where(p => !paths.Contains(p)).ToArray()) _outcomes.Remove(path);
        // IC-E6: what is kept for a removed item goes with it (downloads on their way into the list keep their origin).
        foreach (var kept in new System.Collections.IDictionary[] { _history, _writes, _finished, _checks, _origins })
            foreach (string path in kept.Keys.Cast<string>().Where(p => !paths.Contains(p) && !_arriving.Contains(p)).ToArray()) kept.Remove(path);
    }
}

internal sealed class BatchProgressForm : Form
{
    private ThemeColors _colors = ThemeColors.For(HubTheme.Dark);
    private readonly Label _summary = new() { Dock = DockStyle.Fill, Padding = new(16), UseMnemonic = false };
    private readonly ProgressBar _progress = new() { Dock = DockStyle.Top, Height = 24, AccessibleName = "Postup dávky" };
    private readonly Button _cancel = new FluentButton { Text = "Zrušit dávku", AutoSize = true, AccessibleName = "Zrušit dávku" };
    internal BatchProgressForm(Action cancel)
    {
        Text = "Průběh konverze"; Size = new(640, 300); MinimumSize = new(440, 240); AutoScaleMode = AutoScaleMode.Dpi;
        var actions = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 48, Padding = new(12) };
        var hide = new FluentButton { Text = "Skrýt", AutoSize = true, AccessibleName = "Skrýt průběh bez zrušení" };
        _cancel.Click += (_, _) => cancel(); hide.Click += (_, _) => Hide(); actions.Controls.AddRange([_cancel, hide]);
        _cancel.EnabledChanged += (_, _) => _cancel.ForeColor = _cancel.Enabled ? _colors.Text : _colors.Muted;
        Controls.Add(_summary); Controls.Add(_progress); Controls.Add(actions);
        FormClosing += (_, e) => { if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); } };
    }
    internal void SetSummary(string summary) { _summary.Text = summary; _summary.AccessibleDescription = summary; }
    internal void ApplyColors(ThemeColors colors) { _colors = colors; _cancel.ForeColor = _cancel.Enabled ? colors.Text : colors.Muted; }
    internal void UpdateProgress(ImageBatchProgress value, string summary, bool running, bool canceled)
    {
        SetSummary(summary.Replace(" · ", "\r\n", StringComparison.Ordinal));
        _progress.Style = running && (value.Checking || value.Total == 0) ? ProgressBarStyle.Marquee : ProgressBarStyle.Continuous;
        _progress.Value = value.Total == 0 ? 0 : Math.Clamp((int)(value.Finished * 100d / value.Total), 0, 100);
        _cancel.Enabled = running && !canceled;
    }
}
