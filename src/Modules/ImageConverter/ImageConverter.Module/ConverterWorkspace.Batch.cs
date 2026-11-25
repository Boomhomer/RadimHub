using RadimHub.Controls;
using System.Collections.Immutable;
using System.Diagnostics;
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
    internal bool BatchRunning => _batchWork is not null;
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
        SaveSelection();
        var sources = _items.Where(i => i.Error is null && i.Image is not null && (!retry ||
            _selectedPaths.Contains(i.Path) && _outcomes.TryGetValue(i.Path, out var outcome) && CanRetry(outcome.Result))).ToImmutableArray();
        if (sources.IsEmpty) { SetStatus(retry ? "Vyberte chybné položky k opakování. Neurčitou publikaci je nutné nejprve ručně ověřit." : "Seznam neobsahuje platné připravené obrázky."); return; }
        if (_items.Any(s => _outcomes.TryGetValue(s.Path, out var row) && row.Result.Error?.Code == ImageErrorCode.PublicationUncertain))
        { SetStatus("Dávka obsahuje neurčitou publikaci. Nejprve ručně ověřte soubory; tato položka se automaticky ani tlačítkem retry neopakuje."); return; }
        var settings = Settings with { ValidateBeforeProcessing = true };
        if (_validation.ValidateOptions(settings.Conversion) is { } invalid) { SetStatus(Describe(invalid)); return; }
        if (settings.UsesOutputDirectory && !ValidOutputDirectory(settings.OutputDirectory))
        { SetStatus("Nejprve vyberte výstupní složku s úplnou cestou."); return; }
        try
        {
            ImageBatchRootMap? rootMap = null;
            if (retry)
            {
                rootMap = _outcomes[sources[0].Path].RootMap;
                if (rootMap is null || sources.Any(s => !ReferenceEquals(rootMap, _outcomes[s.Path].RootMap)))
                {
                    if (settings.OutputMode == BatchOutputMode.PreserveDirectoryTree)
                    { SetStatus("Pro retry chybí společná původní mapa importních kořenů. Vyberte chyby jedné dávky nebo spusťte novou úplnou dávku."); return; }
                    rootMap = null;
                }
            }
            var request = new ImageBatchRequest(sources.Select(i => new ImageBatchInput(i.Path) { ImportRoot = i.Root }), settings, _items.Select(i => i.Path)) { RootMap = rootMap };
            bool? applyToRemaining = null;
            Control owner = (Control?)FindForm() ?? this;
            _batchWork = _batches.Start(request, (path, token) =>
                owner.InvokeAsync(() => applyToRemaining ?? ConfirmOverwrite(owner, path, token, ref applyToRemaining), token));
            LastBatchRequest = request; _runningSources = sources; _runningPaths = sources.Select(i => i.Path).ToHashSet(StringComparer.Ordinal);
            _runningSettings = request.Settings; _cancelRequested = false; _lastProgress = null;
            _retryRootMaps = retry ? sources.ToDictionary(s => s.Path, s => _outcomes[s.Path].RootMap, StringComparer.Ordinal) : new(StringComparer.Ordinal);
            foreach (var source in sources) _outcomes.Remove(source.Path);
            SetStatus("Kontroluji aktuální zdroje a cílové úložiště. Složení dávky a nastavení jsou zamčené.");
            Rebuild(); UpdateActions();
        }
        catch (Exception e) when (e is ArgumentException or IOException or NotSupportedException or InvalidOperationException)
        { SetStatus("Dávku nelze spustit: " + e.Message); }
    }

    private bool ConfirmOverwrite(Control owner, string path, CancellationToken token, ref bool? applyToRemaining)
    {
        token.ThrowIfCancellationRequested();
        var colors = ThemeColors.For(_dark ? HubTheme.Dark : HubTheme.Light);
        using var dialog = new Form
        {
            Name = "ConfirmOutputOverwrite", Text = "Výstupní soubor už existuje",
            ShowInTaskbar = false, StartPosition = FormStartPosition.CenterParent, MinimizeBox = false, MaximizeBox = false,
            FormBorderStyle = FormBorderStyle.FixedDialog, AutoScaleDimensions = new(96, 96), AutoScaleMode = AutoScaleMode.Dpi,
            ClientSize = new(540, 208), Padding = new(16), Font = Font, BackColor = BackColor, ForeColor = colors.Text
        };
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4 };
        layout.RowStyles.Add(new(SizeType.AutoSize));
        layout.RowStyles.Add(new(SizeType.Percent, 100));
        layout.RowStyles.Add(new(SizeType.AutoSize));
        layout.RowStyles.Add(new(SizeType.AutoSize));
        var question = new Label { Text = "Chcete přepsat tento soubor?", AutoSize = true, Margin = new(0, 0, 0, 8) };
        var target = new FluentTextBox
        {
            Name = "OverwriteTarget", AccessibleName = "Cesta k existujícímu souboru", Text = path, Dock = DockStyle.Fill,
            Margin = new(0, 0, 0, 8), ReadOnly = true, Multiline = true, ScrollBars = ScrollBars.Vertical,
            BackColor = ControlTokens.For(_dark).Panel, ForeColor = colors.Text
        };
        var remaining = new FluentCheckBox
        {
            Name = "ApplyOverwriteToRemaining", Text = "Použít pro další shody v této dávce", AutoSize = true,
            Margin = new(0, 0, 0, 8)
        };
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, WrapContents = false };
        var replace = MakeButton("ReplaceOutput", "Přepsat");
        replace.DialogResult = DialogResult.Yes;
        var skip = MakeButton("SkipOutput", "Přeskočit", primary: true);
        skip.DialogResult = DialogResult.No;
        skip.ForeColor = SystemInformation.HighContrast ? SystemColors.ControlText : _dark ? Color.Black : Color.White;
        var cancel = MakeButton("CancelOverwriteBatch", "Zrušit dávku");
        cancel.Click += (_, _) => { CancelBatch(); dialog.DialogResult = DialogResult.Cancel; };
        buttons.Controls.AddRange([replace, skip, cancel]);
        layout.Controls.Add(question, 0, 0);
        layout.Controls.Add(target, 0, 1);
        layout.Controls.Add(remaining, 0, 2);
        layout.Controls.Add(buttons, 0, 3);
        dialog.Controls.Add(layout);
        dialog.AcceptButton = skip;
        dialog.CancelButton = skip;
        dialog.ActiveControl = skip;
        var accent = ModuleIdentity.For("ImageConverter").AccentFor(_dark);
        foreach (IAccentControl control in new IAccentControl[] { remaining, target, replace, skip, cancel })
            control.Accent = accent;

        var ui = SynchronizationContext.Current!;
        using var registration = token.Register(() => ui.Post(_ =>
        {
            if (!dialog.IsDisposed) dialog.DialogResult = DialogResult.Cancel;
        }, null));
        token.ThrowIfCancellationRequested();
        var answer = dialog.ShowDialog(owner);
        token.ThrowIfCancellationRequested();
        bool confirmed = answer == DialogResult.Yes;
        if (remaining.Checked && answer is DialogResult.Yes or DialogResult.No)
            applyToRemaining = confirmed;
        return confirmed;
    }
    internal static bool CanRetry(ImageBatchItemResult result) => result.State == BatchItemState.Failed && result.Error?.Code != ImageErrorCode.PublicationUncertain;
    internal void CancelBatch()
    {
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
                ApplyResults(result, _runningSources, _runningSettings!);
                var finalRows = _runningSources.Select(s => _outcomes[s.Path].Result).ToArray();
                _batchWork = null; _runningSources = []; _runningPaths.Clear(); _runningSettings = null; _retryRootMaps.Clear();
                var final = new ImageBatchProgress(finalRows.Length, finalRows.Length, 0, 0)
                {
                    Completed = finalRows.Count(i => i.State == BatchItemState.Completed), Skipped = finalRows.Count(i => i.State == BatchItemState.Skipped),
                    Failed = finalRows.Count(i => i.State == BatchItemState.Failed), Canceled = finalRows.Count(i => i.State == BatchItemState.Canceled),
                };
                _lastProgress = final;
                string completed = ProgressText(final, false) + (result.Canceled ? " · Zrušeno po dokončení práce" : " · Práce i úklid dokončeny");
                _batchStatus.Text = completed; _batchStatus.AccessibleDescription = completed; _tips.SetToolTip(_batchStatus, completed);
                _progressForm?.UpdateProgress(final, completed, running: false, canceled: false);
                SetStatus(result.Error is null ? completed : Describe(result.Error)); Rebuild();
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
        foreach (var source in sources)
        {
            if (!byPath.TryGetValue(source.Path, out var item))
                item = new(0, source.Path, "", result.Error is not null ? BatchItemState.Failed : result.Canceled ? BatchItemState.Canceled : BatchItemState.Skipped,
                    null, result.Error ?? (result.Canceled ? null : new(ImageErrorCode.Collision, "Soubor byl při novém plánování sloučen s fyzickým aliasem.")));
            _outcomes[source.Path] = new(source, item, settings)
            { RootMap = _retryRootMaps.GetValueOrDefault(source.Path) ?? result.RootMap ?? LastBatchRequest?.RootMap };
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
            && _validation.ValidateOptions(Settings.Conversion) is null && _items.Any(i => i.Error is null && i.Image is not null);
        _cancelBatch.Enabled = !_stopping && _batchWork is not null && !_cancelRequested && !_batchWork.Completion.IsCompleted;
        _showProgress.Enabled = !_stopping && (_batchWork is not null || LastBatchResult is not null);
        _retry.Enabled = CanEdit && _items.Any(i => i.Error is null && _selectedPaths.Contains(i.Path) && _outcomes.TryGetValue(i.Path, out var row) && CanRetry(row.Result));
        _exportCsv.Enabled = !_stopping && _batchWork is null && _batches.IsQuiescent && _csvJob is null && _outcomes.Count > 0;
        _openOutput.Enabled = !_stopping && _openJob is null && SelectedOutputDirectory() is not null;
        _showDetails.Enabled = !_stopping;
    }
    private bool HasError(ImageSourceItem item) => item.Error is not null || _outcomes.TryGetValue(item.Path, out var row) && row.Result.State == BatchItemState.Failed;
    private string OutputPath(string path) => _outcomes.TryGetValue(path, out var row) ? row.Result.Image?.OutputPath ?? "" : "";
    private string StateText(ImageSourceItem item)
    {
        if (_outcomes.TryGetValue(item.Path, out var row)) return row.Result.State switch
        {
            BatchItemState.Completed => "Dokončeno", BatchItemState.Skipped => "Přeskočeno · " + row.Result.Error?.Message,
            BatchItemState.Canceled => "Zrušeno", _ => "Chyba · " + row.Result.Error?.Message,
        };
        return item.Error?.Message ?? (_batchWork is not null && _runningPaths.Contains(item.Path) ? "V dávce · výsledky po dokončení" : "Připraveno");
    }
    private string FullDetails(ImageSourceItem item)
    {
        string text = item.Path + "\r\n\r\n" + Details(item);
        if (_outcomes.TryGetValue(item.Path, out var row)) text += "\r\n\r\n" + StateText(item) + "\r\nPožadovaný cíl: " + row.Result.RequestedOutputPath +
            "\r\nSkutečný výstup: " + (row.Result.PageOutputs.Length > 0 ? string.Join("\r\n", row.Result.PageOutputs) : row.Result.Image?.OutputPath ?? "nepublikován / nepotvrzen") +
            (row.Result.SkippedPages == 0 ? "" : $"\r\nPřeskočené stránky: {row.Result.SkippedPages}") +
            (row.Result.Error is null ? "" : "\r\n" + row.Result.Error.Code + "\r\n" + Describe(row.Result.Error)) +
            (row.Result.Image is null ? "" : $"\r\nVýsledek: {row.Result.Image.Width:N0} × {row.Result.Image.Height:N0} px · {row.Result.Image.BytesWritten:N0} B · {row.Result.Image.Elapsed.TotalMilliseconds:N0} ms\r\n" + string.Join("\r\n", row.Result.Image.Warnings));
        return text;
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
    internal void ShowFullDetails()
    {
        if (_detailForm is null || _detailForm.IsDisposed)
        {
            _detailForm = new Form { Text = "Úplný detail obrázku a dávky", Size = new(760, 480), MinimumSize = new(420, 260), AutoScaleMode = AutoScaleMode.Dpi };
            _detailText = new FluentTextBox { Name = "FullImageDetails", AccessibleName = "Úplné cesty a chybové zprávy", Dock = DockStyle.Fill,
                Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both, WordWrap = false, MaxLength = 0 };
            _detailForm.Controls.Add(_detailText); ThemeBatchDialogs(_dark ? HubTheme.Dark : HubTheme.Light);
        }
        var selected = _visible.FirstOrDefault(i => _selectedPaths.Contains(i.Path));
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
        var path = _outcomes.Values.FirstOrDefault(r => _selectedPaths.Contains(r.Source.Path) && r.Result.Image?.OutputPath is not null)?.Result.Image?.OutputPath
            ?? _outcomes.Values.FirstOrDefault(r => r.Result.Image?.OutputPath is not null)?.Result.Image?.OutputPath;
        return path is null ? null : Path.GetDirectoryName(path);
    }
    internal void OpenOutput()
    {
        if (_stopping || _openJob is not null || SelectedOutputDirectory() is not { } directory) return;
        var test = OpenFolderForTest;
        try
        {
            _openJob = _jobs.Start("Otevření výstupní složky", (ct, _) =>
            {
                ct.ThrowIfCancellationRequested();
                if (!Directory.Exists(directory)) throw new IOException("Výstupní složka již neexistuje: " + directory);
                if (test is not null) test(directory);
                else { var start = new ProcessStartInfo("explorer.exe") { UseShellExecute = false }; start.ArgumentList.Add(directory); using var process = Process.Start(start); }
                return Task.FromResult(true);
            });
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
