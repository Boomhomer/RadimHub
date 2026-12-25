using RadimHub.Backup;
using RadimHub.Contracts;
using RadimHub.Integration;

namespace RadimHub.Shell;

/// <summary>User choice when closing RadimNexus while background work or blocking dialogs are active (PLAT-F01).</summary>
internal enum ShutdownWorkChoice
{
    KeepWorking,
    WaitForCompletion,
    CancelAndExit
}

/// <summary>User choice when closing RadimNexus with one or more unsaved interactive editors (PLAT-F01).</summary>
internal enum ShutdownDraftChoice
{
    KeepWorking,
    SaveAllAndExit,
    DiscardAllAndExit
}

/// <summary>Snapshot of active work and blocking dialogs inspected non-destructively in Phase A of shutdown.</summary>
internal sealed record ShutdownWorkPrompt(
    IReadOnlyList<WorkInfo> RunningTasks,
    IReadOnlyList<string> BlockingDialogs,
    bool HasCriticalWork);

/// <summary>Snapshot of interactive editors with unsaved changes inspected non-destructively in Phase A.</summary>
internal sealed record ShutdownDraftPrompt(IReadOnlyList<string> DirtyModules);

/// <summary>
/// Non-destructive two-phase shutdown coordinator for RadimNexus (PLAT-F01).
/// Phase A inspects all 8 modules, Memoir Home notes, Settings and TaskService without mutating or discarding
/// any draft until every precondition and user decision succeeds.
/// </summary>
internal sealed class ShellShutdownPlan
{
    internal required Func<IReadOnlyList<string>> CheckBlockers { get; init; }
    internal required Func<Task<string?>> FlushAutoSavedAsync { get; init; }
    internal required Func<IReadOnlyList<string>> InspectDirtyEditors { get; init; }
    internal required Func<Task<string?>> SaveDirtyEditorsAsync { get; init; }
    internal required Action DiscardDirtyEditors { get; init; }
    internal required Func<ShutdownWorkPrompt, ShutdownWorkChoice> ChooseWorkAction { get; init; }
    internal required Func<ShutdownDraftPrompt, ShutdownDraftChoice> ChooseDraftAction { get; init; }
    internal required Action<string> NotifyRefusal { get; init; }

    /// <summary>
    /// Backup V2 and Restore transactions are critical writes: they must never be force-canceled on app close.
    /// </summary>
    internal static bool IsCriticalTask(WorkInfo work) =>
        string.Equals(work.ModuleId, RecoveryLifecycle.ControlOwnerId, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(work.ModuleId, BackupComponentIds.Shell, StringComparison.OrdinalIgnoreCase);

    internal static ShutdownWorkChoice DefaultWorkDialog(IWin32Window owner, ShutdownWorkPrompt prompt)
    {
        var lines = new List<string>();
        if (prompt.RunningTasks.Count > 0)
        {
            lines.Add("Probíhající úlohy:");
            foreach (var task in prompt.RunningTasks)
                lines.Add("  • " + task.Name + (IsCriticalTask(task) ? " (kritický zápis – nelze přerušit)" : ""));
        }
        if (prompt.BlockingDialogs.Count > 0)
        {
            if (lines.Count > 0) lines.Add("");
            lines.Add("Otevřené operace / okna modulů:");
            foreach (string blocker in prompt.BlockingDialogs)
                lines.Add("  • " + blocker);
        }

        if (prompt.BlockingDialogs.Count > 0 && prompt.RunningTasks.Count == 0)
        {
            MessageBox.Show(owner,
                string.Join(Environment.NewLine, lines) + Environment.NewLine + Environment.NewLine +
                "Dokončete nebo zavřete uvedená okna a zkuste RadimNexus ukončit znovu.",
                "Ukončení RadimNexusu", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return ShutdownWorkChoice.KeepWorking;
        }

        if (prompt.HasCriticalWork || prompt.BlockingDialogs.Count > 0)
        {
            lines.Add("");
            lines.Add("Probíhá kritický zápis nebo blokující operace. Chcete počkat na jejich dokončení a poté RadimNexus bezpečně ukončit?");
            lines.Add("• Ano – počkat na dokončení a ukončit");
            lines.Add("• Ne – pokračovat v práci");
            return MessageBox.Show(owner, string.Join(Environment.NewLine, lines),
                "Ukončení RadimNexusu", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes
                ? ShutdownWorkChoice.WaitForCompletion
                : ShutdownWorkChoice.KeepWorking;
        }

        lines.Add("");
        lines.Add("Jak chcete postupovat?");
        lines.Add("• Ano – počkat na dokončení úloh a pak ukončit");
        lines.Add("• Ne – bezpečně přerušit běžící úlohy a ukončit");
        lines.Add("• Storno – pokračovat v práci");
        return MessageBox.Show(owner, string.Join(Environment.NewLine, lines),
            "Ukončení RadimNexusu", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question, MessageBoxDefaultButton.Button3) switch
        {
            DialogResult.Yes => ShutdownWorkChoice.WaitForCompletion,
            DialogResult.No => ShutdownWorkChoice.CancelAndExit,
            _ => ShutdownWorkChoice.KeepWorking
        };
    }

    internal static ShutdownDraftChoice DefaultDraftDialog(IWin32Window owner, ShutdownDraftPrompt prompt)
    {
        string list = string.Join(", ", prompt.DirtyModules);
        string text = $"Následující moduly mají neuložené změny: {list}.{Environment.NewLine}{Environment.NewLine}" +
            "• Ano – uložit všechny změny a ukončit" + Environment.NewLine +
            "• Ne – zahodit neuložené změny a ukončit" + Environment.NewLine +
            "• Storno – pokračovat v práci (nic se nezahodí)";
        return MessageBox.Show(owner, text, "Neuložené změny – ukončení RadimNexusu",
            MessageBoxButtons.YesNoCancel, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button3) switch
        {
            DialogResult.Yes => ShutdownDraftChoice.SaveAllAndExit,
            DialogResult.No => ShutdownDraftChoice.DiscardAllAndExit,
            _ => ShutdownDraftChoice.KeepWorking
        };
    }
}
