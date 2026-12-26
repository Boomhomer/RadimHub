using System.Text;
using RadimHub.Contracts;
using RadimHub.PdfProcessing;

namespace RadimHub.Modules.PdfConverter.UI;

/// <summary>One batch at a time: runs as a task of the Shell, reports to the list and leaves a log in the output folder.</summary>
internal sealed partial class ScribeWorkspace
{
    internal const string LogName = "Scribe_zaznam.txt";

    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 100 };
    private BatchProgress? _batch;
    private Guid _taskId;
    private Task _work = Task.CompletedTask; // ends with the batch, not with the screen
    private bool _canceling;

    /// <summary>The end of a batch: its result, or the reason why it did not run, and a problem with the log.</summary>
    private sealed record Outcome(PdfBatchResult? Result, string? Error, string? LogError);

    internal bool IsRunning => _batch is not null;
    internal string StatusText => _status.Text;
    internal string? LastFolder => _lastFolder;

    /// <summary>Converts every file of the list to a new folder.</summary>
    internal async Task ConvertAsync()
    {
        if (IsRunning || _items.Count == 0 || Values() is not { } values) return;
        string[] sources = [.. _items.Select(item => item.Path)];
        string parent = _outputDirectory ?? Path.GetDirectoryName(sources[0])!, profile = ProfileText(values);
        var finished = new TaskCompletionSource<Outcome>(TaskCreationOptions.RunContinuationsAsynchronously);
        var batch = new BatchProgress(sources.Length);
        try
        {
            _taskId = _tasks.StartTracked(ScribeModule.Id, $"Převod PDF ({Czech.Files(sources.Length)})", async (token, progress) =>
            {
                batch.Overall = progress;
                var outcome = await RunAsync(sources, parent, profile, new() { Dpi = values.Dpi, Quality = values.Quality }, batch, token).ConfigureAwait(false);
                finished.SetResult(outcome);
                return Classify(outcome);
            });
        }
        catch (InvalidOperationException error) { ShowStatus("Převod nelze spustit. " + error.Message, true); return; }
        _batch = batch;
        _work = finished.Task;
        _canceling = false;
        foreach (var item in _items) item.Reset();
        for (int i = 0; i < _items.Count; i++) _table.Update(i);
        _progress.Value = 0;
        _progress.Visible = true;
        ShowStatus("Převod začíná…");
        UpdateState();
        _timer.Start();

        var end = await finished.Task;
        if (IsDisposed) return;
        _timer.Stop();
        ShowProgress();
        _batch = null;
        Finish(end);
        UpdateState();
        _ = InspectAsync();
    }

    private static async Task<Outcome> RunAsync(string[] sources, string parent, string profile, PdfConversionOptions options, BatchProgress batch, CancellationToken token)
    {
        try
        {
            if (!Directory.Exists(parent)) return new(null, $"Výstupní složka „{parent}“ neexistuje nebo není dostupná. Zvolte jinou.", null);
            var start = DateTime.Now;
            string folder = batch.Folder = PdfBatch.CreateOutputFolder(parent, start);
            var result = await PdfBatch.RunAsync(sources, folder, options, batch, token).ConfigureAwait(false);
            string? logError = null;
            try { await File.WriteAllTextAsync(Path.Combine(folder, LogName), Log(result, profile, start), new UTF8Encoding(true), CancellationToken.None).ConfigureAwait(false); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { logError = "Záznam dávky se nepodařilo uložit. " + error.Message; }
            return new(result, null, logError);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return new(null, "Výstupní složku nelze vytvořit. " + error.Message, null); }
        catch (Exception error) { return new(null, "Převod selhal. " + error.Message, null); } // the window must always leave the running state
    }

    private static string Log(PdfBatchResult result, string profile, DateTime start)
    {
        var text = new StringBuilder();
        text.AppendLine($"Scribe {ComponentVersion.Of(typeof(ScribeModule))} · záznam dávky");
        text.AppendLine($"Začátek: {start:d. M. yyyy H:mm:ss}");
        text.AppendLine($"Konec: {DateTime.Now:d. M. yyyy H:mm:ss}");
        text.AppendLine($"Profil: {profile}");
        text.AppendLine($"Výstup: {result.Folder}");
        text.AppendLine(Summary(result));
        foreach (var file in result.Files)
        {
            text.AppendLine();
            text.AppendLine($"{file.State switch { PdfFileState.Completed => "Hotovo", PdfFileState.Canceled => "Zrušeno", _ => "Chyba" }}: {file.Source}");
            if (file.Error is not null) text.AppendLine("  " + file.Error);
            foreach (string output in file.Outputs) text.AppendLine("  " + Path.GetFileName(output));
        }
        return text.ToString();
    }

    private static string Summary(PdfBatchResult result)
    {
        int done = result.Files.Count(f => f.State == PdfFileState.Completed), failed = result.Files.Count(f => f.State == PdfFileState.Failed);
        return $"{(result.Canceled ? "Zrušeno" : "Hotovo")}: převedeno {done} {Czech.Of(result.Files.Count)} {(result.Files.Count == 1 ? "souboru" : "souborů")}, " +
            Czech.Images(result.Files.Sum(f => f.Outputs.Count)) + (failed > 0 ? " · " + Czech.Errors(failed) : "");
    }

    private static WorkResult Classify(Outcome outcome) => outcome.Result is not { } result ? new(WorkState.Failed, outcome.Error!)
        : new(result.Canceled ? WorkState.Canceled : result.Files.Any(f => f.State == PdfFileState.Failed) ? WorkState.Failed : WorkState.Completed, Summary(result));

    /// <summary>Shows what the batch reported since the last tick.</summary>
    private void ShowProgress()
    {
        if (_batch is not { } batch) return;
        int active = -1;
        foreach (var (index, update) in batch.Take())
        {
            var item = _items[index];
            if (update.PageCount > 0) { item.Pages = update.PageCount; item.Inspected = true; }
            (item.State, item.Done, item.Error) = (update.State, update.PagesDone, update.Error);
            _table.Update(index);
            if (item.State == PdfFileState.Running) active = Math.Max(active, index);
        }
        if (active >= 0) _table.List.EnsureVisible(active);
        _progress.Value = batch.Value;
        if (_lastFolder != batch.Folder && batch.Folder is not null) { _lastFolder = batch.Folder; _showLastFolder = true; UpdateState(); }
        if (_canceling) return;
        int finished = _items.Count(item => item.Finished), failed = _items.Count(item => item.State == PdfFileState.Failed);
        if (finished < _items.Count)
            ShowStatus($"Převádí se {finished + 1}. soubor {Czech.Of(_items.Count)}" + (failed > 0 ? $" · {Czech.Errors(failed)}, ostatní pokračují" : ""));
    }

    private void Finish(Outcome end)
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
        ShowStatus(Summary(result) + (end.LogError is null ? "" : " · " + end.LogError), end.LogError is not null);
    }

    private void CancelBatch()
    {
        if (!IsRunning || _canceling) return;
        _canceling = true;
        _tasks.Cancel(_taskId);
        if (Disposing) return;
        ShowStatus("Převod se ruší, dokončují se rozpracované stránky…");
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
