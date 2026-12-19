using RadimHub.Archivist;
using RadimHub.Contracts;

namespace RadimHub.Modules.Archivist.UI;

/// <summary>One long operation at a time, run as a task of the Shell so that it shows its progress and can be cancelled there.</summary>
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
            _current = tasks.Start(ArchivistModule.Id, name, (token, shell) =>
            {
                try { done.SetResult(work(token, new Both(shell, progress))); }
                catch (OperationCanceledException) { done.SetCanceled(token); throw; }
                catch (Exception error) { done.SetException(error); throw; }
                return Task.CompletedTask;
            });
            return await done.Task;
        }
        finally { _current = null; Busy = false; }
    }

    public void Cancel() { if (_current is { } id) tasks.Cancel(id); }

    /// <summary>The refusals of the data layer are written for the user and contain no paths or values.</summary>
    public static string Describe(Exception error) => error is MigrationException or InvalidOperationException ? error.Message
        : "Operaci se nepodařilo dokončit: " + error.Message;

    private sealed class Both(IProgress<double> first, IProgress<double>? second) : IProgress<double>
    {
        public void Report(double value) { first.Report(value); second?.Report(value); }
    }
}
