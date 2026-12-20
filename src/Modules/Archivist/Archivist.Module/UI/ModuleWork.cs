using RadimHub.Archivist;
using RadimHub.Contracts;

namespace RadimHub.Modules.Archivist.UI;

/// <summary>
/// One long operation at a time, run as a task of the Shell so that it shows its progress and can be cancelled there. The end
/// of the work decides the state of the task: work that returned a result is completed even when a cancellation came after
/// its commit point, and only a cancellation that the work obeyed counts as one.
/// </summary>
internal sealed class ModuleWork(ITaskService tasks)
{
    private Guid? _current;

    public bool Busy { get; private set; }

    /// <param name="work">Runs outside the UI thread.</param>
    /// <param name="progress">Created on the UI thread, so it reports there.</param>
    public async Task<T> Run<T>(string name, Func<CancellationToken, IProgress<double>, T> work, Progress<double>? progress = null)
    {
        if (Busy) throw new InvalidOperationException("Předchozí operace ještě běží.");
        Busy = true;
        try
        {
            var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
            _current = tasks.StartTracked(ArchivistModule.Id, name, (token, shell) =>
            {
                WorkResult result;
                try { done.SetResult(work(token, new Both(shell, progress))); result = new(WorkState.Completed, "Dokončeno"); }
                catch (OperationCanceledException) when (token.IsCancellationRequested) { done.SetCanceled(token); result = new(WorkState.Canceled, "Zrušeno"); }
                catch (Exception error) { done.SetException(error); result = new(WorkState.Failed, Describe(error)); }
                return Task.FromResult(result);
            });
            return await done.Task;
        }
        finally { _current = null; Busy = false; }
    }

    public void Cancel() { if (_current is { } id) tasks.Cancel(id); }

    /// <summary>The refusals of the data layer are written for the user and contain no paths or values.</summary>
    public static string Describe(Exception error) => (error is MigrationException or InvalidOperationException ? error.Message
        : "Operaci se nepodařilo dokončit: " + error.Message) + Remainder(error);

    /// <summary>Names an unfinished output that had to stay, so that nobody is told that nothing was left.</summary>
    public static string Remainder(Exception error) => MigrationException.Leftover(error) is { } name ? $" Zůstal nedokončený výstup „{name}“, lze ho smazat." : "";

    private sealed class Both(IProgress<double> first, IProgress<double>? second) : IProgress<double>
    {
        public void Report(double value) { first.Report(value); second?.Report(value); }
    }
}
