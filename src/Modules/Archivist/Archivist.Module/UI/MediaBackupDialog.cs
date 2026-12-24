using RadimHub.Archivist;
using RadimHub.Controls;

namespace RadimHub.Modules.Archivist.UI;

/// <summary>
/// AR-07B: the preview of a backup of the media. First the matching backup of the catalogues, made here or chosen, then the
/// exact extent with its obstacles. The dialog writes no originals; the confirmed plan is run by the workspace.
/// </summary>
internal sealed class MediaBackupDialog : ArchivistDialog
{
    private readonly CatalogStore _store;
    private readonly ModuleWork _work;
    private readonly string _repository;
    private readonly ICatalogBackupBridge? _bridge;
    private readonly FluentTextBox _archive;
    private readonly FluentButton _create = new() { Name = "ArchivistMediaBackupCreate", Text = "Vytvořit novou…", Size = new(138, 34), Margin = new(8, 1, 0, 0) };
    private readonly FluentButton _pick = new() { Name = "ArchivistMediaBackupPick", Text = "Vybrat…", Size = new(96, 34), Margin = new(8, 1, 0, 0) };
    private readonly FluentCheckBox _full = new() { Name = "ArchivistMediaBackupFull", Text = "Ověřit celý obsah: přečíst originály i uložené objekty (pomalejší)", AutoSize = true, Margin = new(0, 2, 0, 2) };
    private readonly Label _status;
    private readonly ReportView _summary = new("ArchivistMediaBackupSummary", "Náhled zálohy médií") { Dock = DockStyle.Fill };
    private readonly FluentCheckBox _accept = new() { Name = "ArchivistMediaBackupAccept", Text = "Rozumím, že záloha nebude úplná, a přesto ji chci.", AutoSize = true, Margin = new(0, 6, 0, 0), Visible = false };
    private readonly FluentButton _run = new() { Name = "ArchivistMediaBackupRun", Text = "Zálohovat", Width = 104, Primary = true };
    private readonly FluentButton _cancel = new() { Name = "ArchivistMediaBackupCancel", Text = "Zavřít" };
    private bool _closing;

    /// <param name="create">Makes a fresh archive in a folder; null when the host does not offer it.</param>
    /// <param name="bridge">HER-13-02: automatic Shell Backup V2 bridge. When present, manual catalog archive controls are omitted.</param>
    public MediaBackupDialog(DialogTheme look, CatalogStore store, ModuleWork work, string repository, Func<string, CancellationToken, Task<string>>? create, Func<IWin32Window, string?> pickFolder, Func<IWin32Window, string?> pickArchive, ICatalogBackupBridge? bridge = null)
        : base("ArchivistMediaBackup", "Záloha médií", look, new(760, 560), sizable: true)
    {
        (_store, _work, _repository, _bridge) = (store, work, repository, bridge);
        MinimumSize = new(620, 480);
        _archive = Box("ArchivistMediaBackupArchive", "Katalogová záloha", "");
        _archive.ReadOnly = true;
        _archive.PlaceholderText = "Záloha katalogů, ke které obrázky patří";
        _archive.Dock = DockStyle.Fill;
        _status = Note(bridge != null
            ? "Kontroluji spárování s katalogovou zálohou RadimNexusu…"
            : create == null ? "Vyberte aktuální zálohu RadimNexusu, která obsahuje Heritage." : "Obrázky se ukládají ke konkrétnímu stavu katalogů. Vytvořte novou katalogovou zálohu, nebo vyberte aktuální.");
        _status.Name = "ArchivistMediaBackupStatus";
        _status.Margin = new(0, 6, 0, 2);
        if (bridge == null)
        {
            Row(Note("Katalogová záloha", muted: false));
            var pair = new TableLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, ColumnCount = 3, Margin = Padding.Empty };
            pair.ColumnStyles.Add(new(SizeType.Percent, 100)); pair.ColumnStyles.Add(new(SizeType.AutoSize)); pair.ColumnStyles.Add(new(SizeType.AutoSize));
            pair.Controls.Add(_archive, 0, 0); pair.Controls.Add(_create, 1, 0); pair.Controls.Add(_pick, 2, 0);
            _create.Visible = create != null;
            Row(pair);
        }
        else
        {
            _archive.Visible = _create.Visible = _pick.Visible = false;
        }
        Row(_status);
        Row(_full);
        Row(_summary, fill: true);
        Row(_accept);
        Buttons(_run, _cancel);
        CancelButton = _cancel;

        foreach (var button in (FluentButton[])[_create, _pick]) look.Apply(button, look.Tokens.Canvas);
        foreach (var box in (FluentCheckBox[])[_full, _accept]) { box.BackColor = look.Tokens.Canvas; box.ForeColor = look.Tokens.Text; box.Accent = look.Accent; }
        _summary.ApplyTheme(look.Tokens with { Canvas = look.Tokens.Panel }, look.Ink, look.Dark);
        var first = new ReportText();
        first.Muted(bridge != null
            ? "Katalogy spravuje zálohování RadimNexusu (Backup V2). Heritage zde zálohuje pouze originální mediální soubory a spáruje je s katalogovou zálohou."
            : MediaText.KeepArchive);
        first.Muted(MediaText.ManualOnly + " " + MediaText.NotEncrypted);
        _summary.Show(first);
        _create.Click += async (_, _) => { if (pickFolder(this) is { } folder) await Create(create!, folder); };
        _pick.Click += async (_, _) => { if (pickArchive(this) is { } path) await Analyze(path); };
        _full.CheckedChanged += async (_, _) =>
        {
            if (_work.Busy) return;
            if (_bridge != null) await AnalyzeAutomatic();
            else if (_archive.TextLength > 0) await Analyze(_archive.Text);
        };
        _accept.CheckedChanged += (_, _) => UpdateCommands();
        _run.Click += (_, _) => { if (Plan != null && (Plan.Complete || _accept.Checked)) DialogResult = DialogResult.OK; };
        _cancel.Click += (_, _) => Close();
        SizeChanged += (_, _) => FitStatus();
        ActiveControl = bridge != null ? _run : create != null ? _create : _pick;
        UpdateCommands();
        Ready();
        FitStatus();
        if (bridge != null) Shown += async (_, _) => await AnalyzeAutomatic();
    }

    /// <summary>The plan that is on the screen. Null until one was prepared.</summary>
    public MediaPlan? Plan { get; private set; }
    public bool AcceptIncomplete => _accept.Checked;
    internal string StatusText => _status.Text;
    internal ReportText Summary => _summary.Report;
    internal bool Working => _work.Busy;

    private void FitStatus() => _status.MaximumSize = new(Math.Max(1, ClientSize.Width - LogicalToDeviceUnits(34)), 0);

    internal async Task AnalyzeAutomatic()
    {
        if (_bridge == null) return;
        bool full = _full.Checked;
        await Run("Náhled zálohy médií", "Ověřuji vazbu na katalogovou zálohu RadimNexusu", (token, progress) =>
        {
            string fp = MediaBackup.CurrentFingerprint(_store, token);
            var match = _bridge.FindMatchingArchiveAsync(fp, token).GetAwaiter().GetResult();
            MediaPlan plan = match != null
                ? MediaBackup.Prepare(_store, _repository, match.ArchivePath, full, progress, token)
                : MediaBackup.PreparePending(_store, _repository, full, progress, token);
            return (plan, match, MediaText.Plan(plan));
        }, done =>
        {
            Plan = done.plan;
            _summary.Show(done.Item3);
            string pairText = done.match != null
                ? $"Spárováno s katalogovou zálohou RadimNexusu z {MediaText.When(done.match.CreatedUtc)}" + (done.match.IsManaged ? " (automatická záloha bude chráněna před promazáním)." : ".")
                : "Katalog se od poslední zálohy RadimNexusu změnil — při spuštění se nejprve automaticky vytvoří katalogová záloha přes Backup V2 Shellu.";
            string completeness = done.plan.Files == 0 && !done.plan.Complete
                ? "Není dostupný žádný originál, takže není co zálohovat."
                : done.plan.Complete ? "Záloha médií bude úplná."
                : "Záloha médií nebude úplná. Odstraňte překážky a náhled obnovte, nebo neúplnou zálohu výslovně potvrďte.";
            Say(pairText + " " + completeness, problem: !done.plan.Complete);
        });
    }

    internal async Task Create(Func<string, CancellationToken, Task<string>> create, string folder)
    {
        string? made = null;
        await Run("Záloha katalogů", "Vytvářím a ověřuji katalogovou zálohu", (token, _) => create(folder, token).GetAwaiter().GetResult(), path => made = path);
        if (made != null && !IsDisposed) await Analyze(made);
    }

    internal async Task Analyze(string path)
    {
        _archive.Text = path;
        _archive.Select(path.Length, 0);
        bool full = _full.Checked;
        await Run("Náhled zálohy médií", "Připravuji náhled", (token, progress) =>
        {
            var plan = MediaBackup.Prepare(_store, _repository, path, full, progress, token);
            return (plan, MediaText.Plan(plan));
        }, done =>
        {
            Plan = done.plan;
            _summary.Show(done.Item2);
            Say(done.plan.Files == 0 && !done.plan.Complete ? "Není dostupný žádný originál, takže není co zálohovat." : done.plan.Complete ? "Záloha bude úplná." : "Záloha nebude úplná. Odstraňte překážky a náhled obnovte, nebo neúplnou zálohu výslovně potvrďte.", problem: !done.plan.Complete);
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
        catch (OperationCanceledException) { if (!IsDisposed) Say("Přerušeno. Záloha médií nevznikla."); }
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
        foreach (var control in (Control[])[_create, _pick, _full]) control.Enabled = !busy;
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
