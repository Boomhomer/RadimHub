using System.Text;
using RadimHub.Contracts;
using RadimHub.Modules.PdfConverter.Data;
using RadimHub.PdfProcessing;

namespace RadimHub.Modules.PdfConverter.UI;

/// <summary>One batch at a time: runs as a task of the Shell, reports to the list and leaves a log in the output folder.</summary>
internal sealed partial class ScribeWorkspace
{
    internal const string LogName = "Scribe_zaznam.txt";

    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 100 };
    private BatchProgress? _batch;
    private Job? _job; // of the running or the last batch
    private Guid _taskId;
    private Task _work = Task.CompletedTask; // ends with the batch, not with the screen
    private bool _canceling;

    /// <summary>What the batch does, taken from the window at its start.</summary>
    private sealed record Job(ScribeMode Mode, string Profile, bool OnePdf, Func<string, IProgress<PdfBatchProgress>, CancellationToken, Task<PdfBatchResult>> Work)
    {
        public string Name => Mode switch
        {
            ScribeMode.Compose => "Složení do PDF",
            ScribeMode.ExtractImages => "Vytažení obrázků",
            ScribeMode.EditPages => "Úprava stránek PDF",
            ScribeMode.Compress => "Zmenšení PDF",
            ScribeMode.PdfToText => "PDF na text",
            _ => "Převod PDF"
        };
    }

    /// <summary>The end of a batch: its result, or the reason why it did not run, and a problem with the log.</summary>
    private sealed record Outcome(PdfBatchResult? Result, string? Error, string? LogError);

    internal bool IsRunning => _batch is not null;
    internal string StatusText => _status.Text;
    internal string? LastFolder => _state.LastFolder;

    /// <summary>Processes every file of the list by the shown mode to a new folder.</summary>
    internal async Task ConvertAsync()
    {
        if (EditingPages) { await RunPageEditorBatchAsync(); return; }
        if (IsRunning || _items.Count == 0 || Values() is not { } values || !NameIsValid) return;
        string[] sources = [.. _items.Select(item => item.Path)];
        string parent = _outputDirectory ?? Path.GetDirectoryName(sources[0])!;
        var job = new Job(_state.Mode, ProfileText(values), Ordered && values.OnePdf, Work(values, sources));
        var finished = new TaskCompletionSource<Outcome>(TaskCreationOptions.RunContinuationsAsynchronously);
        var batch = new BatchProgress(sources.Length);
        try
        {
            _taskId = _tasks.StartTracked(ScribeModule.Id, $"{job.Name} ({Czech.Files(sources.Length)})", async (token, progress) =>
            {
                batch.Overall = progress;
                var outcome = await RunAsync(job, parent, batch, token).ConfigureAwait(false);
                finished.SetResult(outcome);
                return Classify(job, outcome);
            });
        }
        catch (InvalidOperationException error) { ShowStatus($"{job.Name} nelze spustit. " + error.Message, true); return; }
        _batch = batch;
        _job = job;
        _work = finished.Task;
        _canceling = false;
        foreach (var item in _items) item.Reset();
        for (int i = 0; i < _items.Count; i++) _table.Update(i);
        _progress.Value = 0;
        _progress.Visible = true;
        ShowStatus($"{job.Name} začíná…");
        UpdateState();
        _timer.Start();

        var end = await finished.Task;
        if (IsDisposed) return;
        _timer.Stop();
        ShowProgress();
        _batch = null;
        Finish(job, end);
        UpdateState();
        _ = InspectAsync();
    }

    private Func<string, IProgress<PdfBatchProgress>, CancellationToken, Task<PdfBatchResult>> Work(ScribeProfile values, string[] sources)
    {
        var passwords = SnapshotPasswords();
        switch (values.Mode)
        {
            case ScribeMode.Compose:
                string name = _name.Text.Trim();
                var compose = new PdfCompositionOptions { OnePdf = values.OnePdf, PageSize = values.PageSize, Margin = values.Margin, Name = values.OnePdf && name.Length > 0 ? name : null, Passwords = passwords };
                return (folder, progress, token) => PdfComposition.RunAsync(sources, folder, compose, progress, token);
            case ScribeMode.ExtractImages:
                return (folder, progress, token) => PdfExtraction.RunAsync(sources, folder, new() { MinSize = values.MinSize, Passwords = passwords }, progress, token);
            case ScribeMode.Compress:
                return (folder, progress, token) => PdfCompression.RunAsync(sources, folder, new() { Preset = values.CompressionPreset, Passwords = passwords }, progress, token);
            case ScribeMode.PdfToText:
                PageRange.TryParse(values.Pages, out var textPages);
                return (folder, progress, token) => PdfTextExtraction.RunAsync(sources, folder, new() { Pages = textPages, IncludePageHeaders = values.TextPageHeaders, Passwords = passwords }, progress, token);
            default:
                PageRange.TryParse(values.Pages, out var pages); // empty: all pages
                var options = new PdfConversionOptions { Dpi = values.Dpi, Quality = values.Quality, Format = values.Format, Pages = pages, Passwords = passwords };
                return (folder, progress, token) => PdfBatch.RunAsync(sources, folder, options, progress, token);
        }
    }

    private static async Task<Outcome> RunAsync(Job job, string parent, BatchProgress batch, CancellationToken token)
    {
        try
        {
            if (!Directory.Exists(parent)) return new(null, $"Výstupní složka „{parent}“ neexistuje nebo není dostupná. Zvolte jinou.", null);
            var start = DateTime.Now;
            string folder = PdfBatch.CreateOutputFolder(parent, start);
            if (!job.OnePdf) batch.Folder = folder;
            var result = await job.Work(folder, batch, token).ConfigureAwait(false);
            if (job.OnePdf)
            {
                // Without the common PDF there is nothing to keep.
                if (CommonPdf(job, result) is null)
                {
                    try { Directory.Delete(folder); }
                    catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
                    return new(result, null, null);
                }
                batch.Folder = folder;
            }
            string? logError = null;
            try { await File.WriteAllTextAsync(Path.Combine(folder, LogName), Log(job, result, start), new UTF8Encoding(true), CancellationToken.None).ConfigureAwait(false); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { logError = "Záznam dávky se nepodařilo uložit. " + error.Message; }
            return new(result, null, logError);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return new(null, "Výstupní složku nelze vytvořit. " + error.Message, null); }
        catch (Exception error) { return new(null, $"{job.Name}: neočekávaná chyba. {error.Message}", null); } // the window must always leave the running state
    }

    /// <summary>The created common PDF; null when it was not created or each file has its own result.</summary>
    private static string? CommonPdf(Job job, PdfBatchResult result) => job.OnePdf ? result.Files.SelectMany(file => file.Outputs).FirstOrDefault() : null;

    private static string Log(Job job, PdfBatchResult result, DateTime start)
    {
        var text = new StringBuilder();
        text.AppendLine($"Scribe {ComponentVersion.Of(typeof(ScribeModule))} · záznam dávky");
        text.AppendLine($"Začátek: {start:d. M. yyyy H:mm:ss}");
        text.AppendLine($"Konec: {DateTime.Now:d. M. yyyy H:mm:ss}");
        text.AppendLine($"Režim: {job.Name}");
        text.AppendLine($"Profil: {job.Profile}");
        text.AppendLine($"Výstup: {CommonPdf(job, result) ?? result.Folder}");
        text.AppendLine(Summary(job, result));
        foreach (var file in result.Files)
        {
            text.AppendLine();
            text.AppendLine($"{file.State switch { PdfFileState.Completed => "Hotovo", PdfFileState.Canceled => "Zrušeno", _ => "Chyba" }}: {file.Source}");
            if (file.Error is not null) text.AppendLine("  " + file.Error);
            if (file.Note is not null) text.AppendLine("  " + file.Note);
            if (!job.OnePdf) foreach (string output in file.Outputs) text.AppendLine("  " + Path.GetFileName(output));
        }
        return text.ToString();
    }

    private static string Summary(Job job, PdfBatchResult result)
    {
        int count = result.Files.Count, done = result.Files.Count(f => f.State == PdfFileState.Completed), failed = result.Files.Count(f => f.State == PdfFileState.Failed);
        string start = result.Canceled ? "Zrušeno" : "Hotovo", from = $"{Czech.Of(count)} {(count == 1 ? "souboru" : "souborů")}", errors = failed > 0 ? " · " + Czech.Errors(failed) : "";
        if (job.OnePdf)
            return CommonPdf(job, result) is not null ? $"{start}: PDF {from}, {Czech.Pages(result.Files.Sum(f => f.PageCount))}"
                : result.Canceled ? "Zrušeno: PDF nevzniklo"
                : failed == count && result.Files.Select(f => f.Error).Distinct().Count() == 1 ? "PDF nevzniklo. " + result.Files[0].Error
                : $"PDF nevzniklo: {Czech.Errors(failed)} v souborech. Vadné soubory opravte nebo odeberte ze seznamu.";
        string images = Czech.Images(result.Files.Sum(f => f.Outputs.Count));
        return job.Mode switch
        {
            ScribeMode.Compose => $"{start}: vytvořeno {done} {Czech.Of(count)} PDF{errors}",
            ScribeMode.ExtractImages => $"{start}: {images} {from}{errors}",
            ScribeMode.EditPages => $"{start}: vytvořeno {result.Files.Sum(f => f.Outputs.Count)} PDF{errors}",
            ScribeMode.Compress => $"{start}: zmenšeno {done} {from}{errors}",
            ScribeMode.PdfToText => $"{start}: text z {done} {Czech.Of(count)} PDF{errors}",
            _ => $"{start}: převedeno {done} {from}, {images}{errors}"
        };
    }

    private static WorkResult Classify(Job job, Outcome outcome) => outcome.Result is not { } result ? new(WorkState.Failed, outcome.Error!)
        : new(result.Canceled ? WorkState.Canceled : result.Files.Any(f => f.State == PdfFileState.Failed) ? WorkState.Failed : WorkState.Completed, Summary(job, result));

    /// <summary>Shows what the batch reported since the last tick.</summary>
    private void ShowProgress()
    {
        if (_batch is not { } batch) return;
        if (EditingPages)
        {
            _progress.Value = batch.Value;
            if (_state.LastFolder != batch.Folder && batch.Folder is not null) { _state.LastFolder = _state.LastOutput = batch.Folder; _state.ShowLastOutput = true; UpdateState(); }
            if (!_canceling) ShowStatus(CurrentSplitMode == PdfSplitMode.None ? "Ukládá se PDF…" : "Rozděluje se PDF…");
            return;
        }
        int active = -1;
        foreach (var (index, update) in batch.Take())
        {
            if (index < 0 || index >= _items.Count) continue;
            var item = _items[index];
            if (update.PageCount > 0) item.Total = update.PageCount;
            // A page range tells nothing about the length of the PDF.
            if (update.PageCount > 0 && (item.Mode is not (ScribeMode.PdfToImages or ScribeMode.PdfToText) || _pages.SelectedIndex == 0)) { item.Pages = update.PageCount; item.Inspected = true; }
            (item.State, item.Done, item.Error, item.Note) = (update.State, update.PagesDone, update.Error, update.Note);
            item.Images = item.Mode == ScribeMode.PdfToImages ? update.PagesDone : update.Images;
            _table.Update(index);
            if (item.Active) active = Math.Max(active, index);
        }
        if (active >= 0) _table.List.EnsureVisible(active);
        _progress.Value = batch.Value;
        if (_state.LastFolder != batch.Folder && batch.Folder is not null) { _state.LastFolder = _state.LastOutput = batch.Folder; _state.ShowLastOutput = true; UpdateState(); }
        if (_canceling) return;
        int finished = _items.Count(item => item.Finished || item.Loaded), failed = _items.Count(item => item.State == PdfFileState.Failed);
        if (finished < _items.Count)
            ShowStatus($"{_job!.Mode switch { ScribeMode.Compose => "Skládá", ScribeMode.ExtractImages => "Prohledává", ScribeMode.Compress => "Zmenšuje", ScribeMode.PdfToText => "Čte", _ => "Převádí" }} se {finished + 1}. soubor {Czech.Of(_items.Count)}" + (failed > 0 ? $" · {Czech.Errors(failed)}, ostatní pokračují" : ""));
        else if (_job!.OnePdf) ShowStatus("Ukládá se PDF…");
    }

    private void Finish(Job job, Outcome end)
    {
        _canceling = false;
        if (end.Result is not { } result)
        {
            foreach (var item in _items.Where(item => !item.Finished)) item.Reset();
            for (int i = 0; i < _items.Count; i++) _table.Update(i);
            _progress.Visible = false;
            ShowStatus(end.Error!, true);
            return;
        }
        string? pdf = CommonPdf(job, result);
        if (pdf is not null) _state.LastOutput = pdf;
        bool nothing = job.OnePdf && pdf is null;
        if (nothing) _progress.Visible = false;
        ShowStatus(Summary(job, result) + (end.LogError is null ? "" : " · " + end.LogError), end.LogError is not null || nothing && !result.Canceled);
    }

    private void CancelBatch()
    {
        if (!IsRunning || _canceling) return;
        _canceling = true;
        _tasks.Cancel(_taskId);
        if (Disposing) return;
        ShowStatus($"{_job!.Name}: ruší se, dokončuje se rozpracovaná část…");
        UpdateState();
    }

    /// <summary>Cancels a running batch and waits until its last page is finished.</summary>
    internal Task StopAsync()
    {
        CancelBatch();
        return _work;
    }

    /// <summary>Collects the reports of the worker threads; the window takes them by its timer.</summary>
    private sealed class BatchProgress(int count) : IProgress<PdfBatchProgress>
    {
        private readonly Lock _gate = new();
        private readonly double[] _shares = new double[count];
        private Dictionary<int, PdfBatchProgress> _updates = [];
        private double _value;

        public IProgress<double>? Overall;
        public volatile string? Folder;
        public double Value { get { lock (_gate) return _value; } }

        public void Report(PdfBatchProgress update)
        {
            double value;
            lock (_gate)
            {
                _updates[update.Index] = update;
                double share = update.State != PdfFileState.Running ? 1 : update.PageCount > 0 ? (double)update.PagesDone / update.PageCount : 0;
                _shares[update.Index] = share;
                _value = value = _shares.Average(); // not a running sum: rounding would keep the end below 100 %
            }
            Overall?.Report(value);
        }

        public IEnumerable<KeyValuePair<int, PdfBatchProgress>> Take()
        {
            lock (_gate) { var taken = _updates; _updates = []; return taken; }
        }
    }
}
