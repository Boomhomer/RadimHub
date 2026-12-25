using RadimHub.Archivist;
using RadimHub.Controls;

namespace RadimHub.Modules.Archivist.UI;

/// <summary>
/// HER-142-01: independent gallery backup preview. Backs up only original media files (no generated thumbnails/cache,
/// no catalog backup creation or manual archive picking). Heritage catalogues are backed up exclusively by Shell Backup V2.
/// </summary>
internal sealed class MediaBackupDialog : ArchivistDialog
{
    private readonly CatalogStore _store;
    private readonly ModuleWork _work;
    private readonly string _repository;
    private readonly ICatalogBackupBridge? _bridge;
    private readonly FluentCheckBox _full = new() { Name = "ArchivistMediaBackupFull", Text = "Ověřit celý obsah: přečíst originály i uložené objekty (pomalejší)", AutoSize = true, Margin = new(0, 2, 0, 2) };
    private readonly Label _status;
    private readonly ReportView _summary = new("ArchivistMediaBackupSummary", "Náhled zálohy galerie") { Dock = DockStyle.Fill };
    private readonly FluentCheckBox _accept = new() { Name = "ArchivistMediaBackupAccept", Text = "Rozumím, že záloha nebude úplná, a přesto ji chci.", AutoSize = true, Margin = new(0, 6, 0, 0), Visible = false };
    private readonly FluentButton _run = new() { Name = "ArchivistMediaBackupRun", Text = "Zálohovat", Width = 104, Primary = true };
    private readonly FluentButton _cancel = new() { Name = "ArchivistMediaBackupCancel", Text = "Zavřít" };
    private bool _closing;

    public MediaBackupDialog(DialogTheme look, CatalogStore store, ModuleWork work, string repository, ICatalogBackupBridge? bridge = null)
        : base("ArchivistMediaBackup", "Záloha galerie (média)", look, new(760, 540), sizable: true)
    {
        (_store, _work, _repository, _bridge) = (store, work, repository, bridge);
        MinimumSize = new(620, 460);
        _status = Note("Připravuji náhled zálohy originálních médií galerie…");
        _status.Name = "ArchivistMediaBackupStatus";
        _status.Margin = new(0, 2, 0, 4);
        Row(_status);
        Row(_full);
        Row(_summary, fill: true);
        Row(_accept);
        Buttons(_run, _cancel);
        CancelButton = _cancel;

        foreach (var box in (FluentCheckBox[])[_full, _accept]) { box.BackColor = look.Tokens.Canvas; box.ForeColor = look.Tokens.Text; box.Accent = look.Accent; }
        _summary.ApplyTheme(look.Tokens with { Canvas = look.Tokens.Panel }, look.Ink, look.Dark);
        var first = new ReportText();
        first.Muted("Heritage zde zálohuje pouze originální obrázky (galerii) bez náhledů a mezipaměti. Katalog Heritage se touto akcí nezálohuje – zálohuje ho výhradně RadimNexus (Backup V2).");
        first.Muted(MediaText.ManualOnly + " " + MediaText.NotEncrypted);
        _summary.Show(first);
        _full.CheckedChanged += async (_, _) => { if (!_work.Busy) await AnalyzeIndependent(); };
        _accept.CheckedChanged += (_, _) => UpdateCommands();
        _run.Click += (_, _) => { if (Plan != null && (Plan.Complete || _accept.Checked)) DialogResult = DialogResult.OK; };
        _cancel.Click += (_, _) => Close();
        SizeChanged += (_, _) => FitStatus();
        ActiveControl = _run;
        UpdateCommands();
        Ready();
        FitStatus();
        Shown += async (_, _) => await AnalyzeIndependent();
    }

    /// <summary>The plan that is on the screen. Null until one was prepared.</summary>
    public MediaPlan? Plan { get; private set; }
    public bool AcceptIncomplete => _accept.Checked;
    internal string StatusText => _status.Text;
    internal ReportText Summary => _summary.Report;
    internal bool Working => _work.Busy;

    private void FitStatus() => _status.MaximumSize = new(Math.Max(1, ClientSize.Width - LogicalToDeviceUnits(34)), 0);

    internal async Task AnalyzeIndependent()
    {
        bool full = _full.Checked;
        await Run("Náhled zálohy galerie", "Připravuji náhled zálohy galerie", (token, progress) =>
        {
            var plan = MediaBackup.PrepareIndependent(_store, _repository, full, progress, token);
            CatalogBackupMatch? latestCatalog = null;
            string? currentFp = null;
            if (_bridge != null)
            {
                try
                {
                    currentFp = MediaBackup.CurrentFingerprint(_store, token);
                    latestCatalog = _bridge.FindLatestArchiveAsync(token).GetAwaiter().GetResult();
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception) { }
            }
            return (plan, MediaText.Plan(plan, latestCatalog, currentFp));
        }, done =>
        {
            Plan = done.plan;
            _summary.Show(done.Item2);
            Say(done.plan.Files == 0 && !done.plan.Complete
                ? "Není dostupný žádný originál, takže není co zálohovat."
                : done.plan.Complete
                    ? "Záloha galerie bude úplná. Katalog se touto akcí nezálohuje (spravuje ho Backup V2 RadimNexusu)."
                    : "Záloha galerie nebude úplná. Odstraňte překážky a náhled obnovte, nebo neúplnou zálohu výslovně potvrďte.",
                problem: !done.plan.Complete);
        });
    }

    private async Task Run<T>(string task, string text, Func<CancellationToken, IProgress<MediaProgress>, T> work, Action<T> done)
    {
        if (_work.Busy) return;
        Plan = null;
        _accept.Checked = false;
        _summary.Show(new());
        try
        {
            Say(text + "…");
            var screen = new Progress<MediaProgress>(p => { if (_work.Busy && !IsDisposed) Say(MediaText.Progress(p) + "…"); });
            var running = _work.Run(task, (token, shell) => work(token, new MediaRelay(shell, screen)));
            UpdateCommands();
            T result = await running;
            if (!IsDisposed) done(result);
        }
        catch (OperationCanceledException) { if (!IsDisposed) Say("Přerušeno. Záloha galerie nevznikla."); }
        catch (Exception error) { if (!IsDisposed) Say(ModuleWork.Describe(error), problem: true); }
        if (IsDisposed) return;
        UpdateCommands();
        if (_closing) Close();
        _closing = false;
    }

    private void Say(string text, bool problem = false)
    {
        _status.Text = text;
        _status.ForeColor = problem ? Look.Tokens.Error : Look.Tokens.Muted;
    }

    private void UpdateCommands()
    {
        bool busy = _work.Busy;
        _full.Enabled = !busy;
        _accept.Visible = Plan is { Complete: false, Files: > 0 };
        _run.Enabled = !busy && Plan != null && (Plan.Complete || Plan.Files > 0 && _accept.Checked);
        _cancel.Text = busy ? "Přerušit" : "Zavřít";
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (_work.Busy) { e.Cancel = true; _closing = true; _work.Cancel(); }
        base.OnFormClosing(e);
    }
}
