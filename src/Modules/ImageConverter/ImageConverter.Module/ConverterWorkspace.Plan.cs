using RadimHub.ImageProcessing;

namespace RadimHub.Modules.ImageConverter;

// IC-E4 (RH-042): the plan of the batch without converting. It is composed exactly as the batch (sources, settings, order,
// date of a template, collision policy) and planned by the engine as tracked work; the result opens in a dialog, from which
// the batch can start. The batch plans again and decides by the disk at that time.
internal sealed partial class ConverterWorkspace
{
    private readonly ToolStripMenuItem _checkPlan = MenuItem("CheckBatchPlan", "Zkontrolovat plán dávky…");
    private WorkspaceJobs.Job<ImageBatchPreview>? _planJob;
    private (ImageBatchSettings Settings, string[] Paths)? _planBasis;

    /// <summary>Test hook: called with the plan dialog when it is shown.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Action<PrismPlanDialog>? PlanDialogShownForTest { get; set; }
    internal bool CheckingPlan => _planJob is not null;
    internal ImageBatchPreview? LastPlan { get; private set; }

    internal void CheckPlan()
    {
        if (!CanEdit || _planJob is not null) return;
        if (PrepareBatch(retry: false) is not { } prepared) return;
        if (ComposeBatch(prepared.Settings, prepared.Sources, retry: false) is not { } composed) return;
        var request = composed.Request;
        try { _planJob = _jobs.Start("Kontrola plánu dávky", (token, _) => _conversions.PreviewAsync(request, token)); }
        catch (InvalidOperationException e) { SetStatus(e.Message); return; }
        _planBasis = (Settings, prepared.Sources.Select(s => s.Path).ToArray());
        SetStatus("Kontroluji plán dávky: zdroje, názvy a kolize. Nic se nezapisuje.");
        UpdateActions(); Kick();
    }

    private void PollPlan()
    {
        if (_planJob is not { Finished.IsCompleted: true } job) return;
        _planJob = null;
        ImageBatchPreview? preview = job.HasValue ? job.Take() : null;
        var error = job.Error;
        _jobs.Release(job);
        UpdateActions();
        if (preview is null)
        {
            SetStatus(error is OperationCanceledException ? "Kontrola plánu byla zrušena." : "Kontrola plánu selhala: " + error?.Message);
            return;
        }
        LastPlan = preview;
        SetStatus(PrismPlanDialog.Summary(preview));
        // Outside the poll: a modal dialog must not run inside the timer tick.
        BeginInvoke(() => ShowPlan(preview));
    }

    private void ShowPlan(ImageBatchPreview preview)
    {
        if (_stopping || IsDisposed) return;
        var basis = _planBasis;
        using var dialog = new PrismPlanDialog(preview, basis?.Settings ?? Settings, _dark, Font, BackColor);
        if (PlanDialogShownForTest is { } test) dialog.Shown += (_, _) => test(dialog);
        if (dialog.ShowDialog((Control?)FindForm() ?? this) != DialogResult.OK) return;
        // The batch composes its request again; a plan of other settings or another list is not the plan it would follow.
        // IC-E7: the same scope too; a changed filter or selection under a scope gives other sources.
        bool same = basis is { } b && b.Settings == Settings && b.Paths.SequenceEqual(ScopeSources(retry: false).Select(i => i.Path));
        if (!same) { SetStatus("Nastavení, seznam nebo rozsah dávky se od kontroly změnily. Zkontrolujte plán znovu."); return; }
        StartBatch();
    }
}
