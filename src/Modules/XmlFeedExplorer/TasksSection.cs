using RadimHub.Controls;
using RadimHub.XmlFeeds;

namespace RadimHub.Modules.XmlFeedExplorer;

internal sealed class TasksSection : ExplorerSectionView
{
    private sealed record Job(Guid Ticket, Guid Feed, UpdateOperation Operation, UpdateState State,
        DateTimeOffset Eligible, string Name, string Stage, long? Bytes, bool CancelRequested);
    private sealed record Result(Guid Id, string Name, UpdateOperation Operation, UpdateState State, DateTimeOffset? Ended, string? Reason);
    private readonly ExplorerOperations _operations;
    private readonly ExplorerGrid<Job> _pending;
    private readonly ExplorerGrid<Result> _recent;
    private readonly FluentButton _cancel, _detail;
    private readonly Label _activity = ExplorerUi.Label("Načítání fronty…");
    private readonly ProgressBar _progress = new() { Width = 109, Height = 13, Style = ProgressBarStyle.Marquee, Margin = new(12, 7, 0, 0), Visible = false };
    private IReadOnlyDictionary<Guid, NamedUpdateAttempt> _attempts = new Dictionary<Guid, NamedUpdateAttempt>();
    private long _detailRequest;
    private bool _dark, _canceling;
    private readonly HashSet<Guid> _cancelRequested = [];

    public event EventHandler? RefreshRequested;

    public TasksSection(ExplorerOperations operations) : base("Úlohy", "Fronta a výsledky aktualizací XML feedů.", fill: true)
    {
        _operations = operations;
        _pending = new("UpdateQueue", "Fronta aktualizací", row => row.Ticket,
        [
            new("Stav", 105, row => row.CancelRequested ? "Ruší se" : FeedText.State(row.State)),
            new("Feed", 175, row => row.Name),
            new("Operace", 178, row => FeedText.Operation(row.Operation)),
            new("Etapa nebo čekání", 190, row => row.Stage),
            new("Zpracováno", 107, row => row.Bytes is long bytes ? FeedText.Bytes(bytes) : FeedText.Unknown, row => row.Bytes)
        ], (row, dark) => FeedText.StateInk(row.State, dark)) { MultiSelect = false };
        ExplorerUi.ColumnKeys(_pending,"status","feed","operation","stage","processed");
        _recent = new("RecentUpdateResults", "Dokončené aktualizace", row => row.Id,
        [
            new("Výsledek", 125, row => FeedText.State(row.State)),
            new("Feed", 175, row => row.Name),
            new("Operace", 177, row => FeedText.Operation(row.Operation)),
            new("Dokončeno", 146, row => FeedText.Date(row.Ended), row => row.Ended),
            new("Diagnostika", 262, row => row.Reason ?? "")
        ], (row, dark) => FeedText.StateInk(row.State, dark)) { MultiSelect = false };
        ExplorerUi.ColumnKeys(_recent,"status","feed","operation","finished","diagnostic");
        var queueActions = ExplorerUi.Actions();
        _cancel = ExplorerUi.Button("Zrušit vybranou úlohu", "CancelUpdate", 166);
        queueActions.Controls.AddRange([_cancel, _activity, _progress]);
        _pending.SelectionUpdated += (_, _) => EnableCancel();
        _cancel.Click += async (_, _) => await Cancel();
        var recentActions = ExplorerUi.Actions();
        _detail = ExplorerUi.Button("Podrobnosti výsledku", "OpenUpdateResult", 162);
        recentActions.Controls.Add(_detail);
        _detail.Click += async (_, _) => await Open();
        VisibleChanged += (_, _) => { if (!Visible) _detailRequest++; };
        _recent.SelectionUpdated += (_, _) => _detail.Enabled = _recent.SelectedRows.Count == 1;
        _recent.CellDoubleClick += async (_, e) => { if (e.RowIndex >= 0) await Open(); };
        _cancel.Enabled = _detail.Enabled = false;
        var recentHeading = Heading("Nedávné výsledky");
        recentHeading.Margin = new(0, 7, 0, 6);
        var tasks = new ExplorerSplit("TasksSplit", Orientation.Horizontal, 120, 115, 48);
        tasks.Panel1.Controls.Add(ExplorerUi.Rows((Heading("Čekající a probíhající"), false), (_pending, true), (queueActions, false)));
        tasks.Panel2.Controls.Add(ExplorerUi.Rows((recentHeading, false), (_recent, true), (recentActions, false)));
        Append(tasks, fill: true);
    }

    public void ShowSnapshot(IReadOnlyDictionary<Guid, string> names, UpdateQueueItem[] queue,
        IReadOnlyList<NamedUpdateAttempt> recent, UpdateProgress? progress)
    {
        _attempts = recent.ToDictionary(item => item.Attempt.Id);
        if (_cancelRequested.Count != 0)
        {
            var tickets = queue.Select(item => item.Ticket).ToHashSet();
            _cancelRequested.IntersectWith(tickets);
        }
        _recent.SetRows(recent.Select(item => new Result(item.Attempt.Id, item.FeedName, item.Attempt.Operation,
            item.Attempt.State, item.Attempt.Ended, FeedText.Diagnostic(item.Attempt.Diagnostic))).ToArray());
        _pending.SetRows(queue.OrderByDescending(item => item.State == UpdateState.Running).ThenBy(item => item.Eligible).Select(item =>
        {
            bool running = item.State == UpdateState.Running;
            var stage = running && progress?.Attempt == item.Attempt ? progress : null;
            return new Job(item.Ticket, item.Feed, item.Operation, item.State, item.Eligible, names.GetValueOrDefault(item.Feed) ?? item.Feed.ToString(),
                running ? FeedText.Stage(stage?.Stage) : item.Eligible > DateTimeOffset.UtcNow ? "Od " + FeedText.Date(item.Eligible) : "Čeká na zpracování",
                stage is { Stage: "Acquisition", Bytes: > 0 } ? stage.Bytes : null, _cancelRequested.Contains(item.Ticket));
        }).ToArray());
        int runningCount = queue.Count(item => item.State == UpdateState.Running);
        _progress.Visible = runningCount > 0;
        if (!_canceling) _activity.Text = queue.Length == 0 ? "Fronta je prázdná." :
            $"Čeká {queue.Length - runningCount:N0} · Probíhá {runningCount:N0}" +
            (_cancelRequested.Count == 0 ? "" : $" · Ruší se {_cancelRequested.Count:N0}");
        EnableCancel();
    }

    private async Task Cancel()
    {
        if (_pending.SelectedItems.FirstOrDefault() is not { } job || _canceling) return;
        _canceling = true;
        EnableCancel();
        try
        {
            bool canceled = await _operations.Run("zrušení aktualizace", (scheduler, _) => Task.FromResult(scheduler.Cancel(job.Ticket)));
            if (IsDisposed) return;
            if (canceled) _cancelRequested.Add(job.Ticket);
            _activity.Text = canceled ? "Požadavek na zrušení byl předán." : "Úloha už skončila.";
            RefreshRequested?.Invoke(this, EventArgs.Empty);
        }
        catch (OperationCanceledException) { }
        catch (InvalidOperationException error) { if (!IsDisposed) _activity.Text = error.Message; }
        finally { _canceling = false; if (!IsDisposed) EnableCancel(); }
    }

    private async Task Open()
    {
        if (_recent.SelectedItems.FirstOrDefault() is not { } row || !_attempts.TryGetValue(row.Id, out var attempt)) return;
        long request = ++_detailRequest;
        try
        {
            var sources = await _operations.Read(catalog => catalog.Load(attempt.Attempt.Feed).Definition.Sources);
            if (!Current()) return;
            AuditDialog.Attempt(this, _dark, attempt.FeedName, attempt.Attempt, sources);
        }
        catch (OperationCanceledException) { }
        catch (InvalidOperationException error) { if (Current()) _activity.Text = error.Message; }

        bool Current() => !_operations.IsStopping && !IsDisposed && Visible && request == _detailRequest &&
            _recent.SelectedItems.FirstOrDefault()?.Id == row.Id;
    }

    private void EnableCancel() => _cancel.Enabled = !_canceling && _pending.SelectedItems.FirstOrDefault() is { } job &&
        !_cancelRequested.Contains(job.Ticket);

    public override void ApplyTheme(ControlTokens colors, bool dark)
    {
        _dark = dark;
        ExplorerUi.Theme(Content, dark);
        base.ApplyTheme(colors, dark);
        _activity.ForeColor = colors.Muted;
        _pending.UseTheme(dark);
        _recent.UseTheme(dark);
    }
}
