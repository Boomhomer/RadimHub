using System.Diagnostics;
using System.Globalization;
using RadimHub.Integration;

namespace RadimHub.Shell;

/// <summary>
/// The production editors of a restore (SPB-07E.4). The restore freezes the modules it changes; Image Converter and Kalendář
/// are frozen even when they are not changed, because a committed restore restarts RadimHub and would discard their unsaved
/// drafts. A module that cannot freeze without losing work refuses the restore with guidance and nothing changes.
/// Every call runs on the UI thread of the Shell; the restore calls it from its control task.
/// </summary>
internal sealed class ShellRestoreEditors : IRestoreEditors
{
    /// <summary>One module of the Shell: freezing returns the release and the drain of its own work, or null to refuse.</summary>
    internal sealed record Part(string ComponentId, bool GuardsDrafts, string Guidance, Func<(IDisposable Release, Task Drained)?> Freeze);

    private readonly IReadOnlyList<Part> _parts;
    private readonly Func<Task<bool>> _closeWithoutSaving;
    private Control? _ui;

    internal ShellRestoreEditors(IReadOnlyList<Part> parts, Func<Task<bool>> closeWithoutSaving)
    {
        _parts = parts;
        _closeWithoutSaving = closeWithoutSaving;
    }

    /// <summary>Why the last freeze was refused, as guidance for the user; null after a freeze that succeeded.</summary>
    internal string? Refusal { get; private set; }

    internal void Attach(Control ui) => _ui = ui;

    public IRestoreEditorFreeze? TryFreeze(IReadOnlyCollection<string> componentIds) => OnUi(() => FreezeCore(componentIds));

    private Freeze? FreezeCore(IReadOnlyCollection<string> componentIds)
    {
        Refusal = null;
        var held = new List<(IDisposable Release, Task Drained)>();
        foreach (var part in _parts.Where(part => part.GuardsDrafts || componentIds.Contains(part.ComponentId, StringComparer.OrdinalIgnoreCase)))
        {
            (IDisposable, Task)? frozen;
            try { frozen = part.Freeze(); }
            catch (Exception error) when (error is InvalidOperationException or ObjectDisposedException) { frozen = null; }
            if (frozen is { } value) { held.Add(value); continue; }
            Refusal = part.Guidance;
            Release(held);
            return null;
        }
        return new Freeze(this, held);
    }

    private static void Release(List<(IDisposable Release, Task Drained)> held)
    {
        for (int i = held.Count - 1; i >= 0; i--) held[i].Release.Dispose();
        held.Clear();
    }

    private T OnUi<T>(Func<T> action) => _ui is { IsDisposed: false, InvokeRequired: true } ui ? (T)ui.Invoke(action) : action();
    private void OnUi(Action action)
    {
        if (_ui is { IsDisposed: false, InvokeRequired: true } ui) ui.Invoke(action);
        else action();
    }

    private sealed class Freeze(ShellRestoreEditors owner, List<(IDisposable Release, Task Drained)> held) : IRestoreEditorFreeze
    {
        private bool _closed, _released;

        public Task Drained { get; } = Task.WhenAll(held.Select(part => part.Drained));

        public async Task<bool> CloseWithoutSavingAsync()
        {
            bool closed = await owner._closeWithoutSaving();
            _closed |= closed;
            return closed;
        }

        // After a restore that was not applied the modules reopen. After a close without saving they stay closed.
        public void Dispose() => owner.OnUi(() =>
        {
            if (_released) return;
            _released = true;
            if (!_closed) Release(held);
        });
    }
}

/// <summary>
/// The controlled restart after a committed restore (SPB-07E.4). The old process starts its successor only after its
/// message loop has ended; the successor waits until the old process has exited before it claims the single instance,
/// so no old instance can write over the restored data or receive the new start.
/// </summary>
internal static class ShellRestart
{
    internal const string Argument = "--after-restore";

    internal static void StartSuccessor()
    {
        var start = new ProcessStartInfo(Environment.ProcessPath ?? Application.ExecutablePath) { UseShellExecute = false };
        start.ArgumentList.Add(Argument);
        start.ArgumentList.Add(Environment.ProcessId.ToString(CultureInfo.InvariantCulture));
        Process.Start(start)?.Dispose();
    }

    /// <summary>
    /// Removes the restart argument pair and waits for the predecessor it names. False when the predecessor is still
    /// running after the timeout. A process that has exited, or whose ID now belongs to another program, counts as ended.
    /// </summary>
    internal static bool WaitForPredecessor(ref string[] args, TimeSpan timeout)
    {
        int index = Array.IndexOf(args, Argument);
        if (index < 0) return true;
        string? value = index + 1 < args.Length ? args[index + 1] : null;
        args = [.. args.Take(index), .. args.Skip(index + 2)];
        if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int id) || id == Environment.ProcessId) return true;
        try
        {
            using var predecessor = Process.GetProcessById(id);
            using var current = Process.GetCurrentProcess();
            if (!string.Equals(predecessor.ProcessName, current.ProcessName, StringComparison.OrdinalIgnoreCase)) return true;
            return predecessor.WaitForExit(timeout);
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return true;
        }
    }
}
