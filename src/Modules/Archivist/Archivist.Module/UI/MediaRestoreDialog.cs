using RadimHub.Archivist;
using RadimHub.Controls;

namespace RadimHub.Modules.Archivist.UI;

/// <summary>
/// AR-07B: the history of the backups of the media and the preparation of a restore. One backup, a new empty folder for each
/// of its folders and, for a restore together with the catalogues, the one archive that belongs to it. The dialog writes
/// nothing; the confirmed plan is run by the workspace.
/// </summary>
internal sealed class MediaRestoreDialog : ArchivistDialog
{
    private readonly CatalogStore _store;
    private readonly ModuleWork _work;
    private readonly string _repository;
    private readonly MediaStatus _status;
    private readonly ICatalogBackupBridge? _bridge;
    private readonly Font _bold = new("Segoe UI", 10f, FontStyle.Bold);
    private readonly ListBox _snapshots, _targets;
    private readonly ReportView _report = new("ArchivistMediaRestoreReport", "Popis zálohy a náhled obnovy") { Dock = DockStyle.Fill };
    private readonly FluentButton _folder = new() { Name = "ArchivistMediaRestoreFolder", Text = "Vybrat složku…", Size = new(130, 34), Margin = new(8, 0, 0, 0), Anchor = AnchorStyles.Top };
    private readonly FluentCheckBox _together = new() { Name = "ArchivistMediaRestoreTogether", Text = "Obnovit společně se starší spárovanou zálohou katalogů (R4 v1)", AutoSize = true, Margin = new(0, 2, 8, 0) };
    private readonly FluentTextBox _archive;
    private readonly FluentButton _pick = new() { Name = "ArchivistMediaRestoreArchive", Text = "Vybrat…", AccessibleName = "Vybrat katalogovou zálohu", Size = new(96, 34), Margin = new(8, 1, 0, 0) };
    private readonly Label _state;
    private readonly FluentCheckBox _space = new() { Name = "ArchivistMediaRestoreSpace", Text = "Místa na cílovém disku je dost.", AutoSize = true, Margin = new(0, 2, 0, 0), Visible = false };
    private readonly FluentButton _check = new() { Name = "ArchivistMediaRestoreCheck", Text = "Zkontrolovat", Width = 120 };
    private readonly FluentButton _run = new() { Name = "ArchivistMediaRestoreRun", Text = "Obnovit", Width = 96, Primary = true };
    private readonly FluentButton _cancel = new() { Name = "ArchivistMediaRestoreCancel", Text = "Zavřít" };
    private readonly Dictionary<string, string> _chosen = new(StringComparer.Ordinal);
    private bool _closing, _filling;

    public MediaRestoreDialog(DialogTheme look, CatalogStore store, ModuleWork work, MediaStatus status, Func<IWin32Window, string?> pickFolder, Func<IWin32Window, string?> pickArchive, ICatalogBackupBridge? bridge = null)
        : base("ArchivistMediaRestore", "Obnova galerie (média)", look, new(780, 560), sizable: true)
    {
        (_store, _work, _status, _repository, _bridge) = (store, work, status, status.Look.Folder!, bridge);
        MinimumSize = new(660, 520);
        _snapshots = List("ArchivistMediaRestoreSnapshots", "Zálohy médií", 48);
        _targets = List("ArchivistMediaRestoreTargets", "Cílové složky", 44);
        _snapshots.Dock = _targets.Dock = DockStyle.Fill;
        _snapshots.Items.AddRange([.. status.Snapshots]);
        _snapshots.DrawItem += (_, e) =>
        {
            if (e.Index < 0) return;
            var entry = (SnapshotEntry)_snapshots.Items[e.Index];
            RowPaint.Draw(e, _snapshots, look, entry.Snapshot is { } s ? MediaText.When(s.CreatedUtc) : "Nepoužitelná záloha",
                entry.Snapshot is { } t ? (t.Complete ? "úplná" : "neúplná") + " · " + MediaText.Files(t.Files.Count) : "záznam je poškozený", _bold);
        };
        _targets.DrawItem += (_, e) =>
        {
            if (e.Index < 0) return;
            var tree = (MediaRootEntry)_targets.Items[e.Index];
            RowPaint.Draw(e, _targets, look, "Složka „" + CatalogText.OneLine(tree.Label, 60) + "“", _chosen.TryGetValue(tree.Id, out string? folder) ? "obnoví se do: " + folder : "vyberte novou prázdnou složku", _bold);
        };
        _archive = Box("ArchivistMediaRestoreArchivePath", "Katalogová záloha ke společné obnově", "");
        _archive.ReadOnly = true;
        _archive.PlaceholderText = "Katalogová záloha";
        _archive.Dock = DockStyle.Fill;
        _state = Note(status.Snapshots.Count == 0 ? "V úložišti zatím není žádná záloha médií." : "Vyberte zálohu a novou prázdnou složku pro každou zálohovanou složku.");
        _state.Name = "ArchivistMediaRestoreState";
        _state.Margin = new(0, 6, 0, 0);

        var top = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = new(0, 0, 0, 8) };
        top.ColumnStyles.Add(new(SizeType.Absolute, 220)); top.ColumnStyles.Add(new(SizeType.Percent, 100));
        top.RowStyles.Add(new(SizeType.Percent, 100));
        _snapshots.Margin = new(0, 0, 8, 0);
        top.Controls.Add(_snapshots, 0, 0); top.Controls.Add(_report, 1, 0);
        Row(top, fill: true);
        var targets = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = new(0, 0, 0, 6), Height = 92 };
        targets.ColumnStyles.Add(new(SizeType.Percent, 100)); targets.ColumnStyles.Add(new(SizeType.AutoSize));
        targets.RowStyles.Add(new(SizeType.Percent, 100));
        targets.Controls.Add(_targets, 0, 0); targets.Controls.Add(_folder, 1, 0);
        Rows.RowStyles.Add(new(SizeType.Absolute, 98));
        Rows.Controls.Add(targets, 0, Rows.RowCount++);
        var together = new TableLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, ColumnCount = 3, Margin = Padding.Empty };
        together.ColumnStyles.Add(new(SizeType.AutoSize)); together.ColumnStyles.Add(new(SizeType.Percent, 100)); together.ColumnStyles.Add(new(SizeType.AutoSize));
        together.Controls.Add(_together, 0, 0); together.Controls.Add(_archive, 1, 0); together.Controls.Add(_pick, 2, 0);
        Row(together);
        Row(_state);
        Row(_space);
        Buttons(_run, _check, _cancel);
        CancelButton = _cancel;

        foreach (var button in (FluentButton[])[_folder, _pick]) look.Apply(button, look.Tokens.Canvas);
        foreach (var box in (FluentCheckBox[])[_together, _space]) { box.BackColor = look.Tokens.Canvas; box.ForeColor = look.Tokens.Text; box.Accent = look.Accent; }
        _report.ApplyTheme(look.Tokens with { Canvas = look.Tokens.Panel }, look.Ink, look.Dark);
        _snapshots.SelectedIndexChanged += (_, _) => ShowSnapshot();
        _targets.SelectedIndexChanged += (_, _) => UpdateCommands();
        _targets.DoubleClick += (_, _) => Choose();
        _folder.Click += (_, _) => Choose();
        _together.CheckedChanged += async (_, _) => { if (_filling) return; Forget(); if (_together.Checked && _archive.TextLength == 0) await FindArchive(); };
        _pick.Click += async (_, _) => { if (pickArchive(this) is { } path) await UseArchive(path); };
        _check.Click += async (_, _) => await Check();
        _space.CheckedChanged += (_, _) => UpdateCommands();
        _run.Click += (_, _) => { if (Plan != null && (!Plan.SpaceUnknown || _space.Checked)) DialogResult = DialogResult.OK; };
        _cancel.Click += (_, _) => Close();
        SizeChanged += (_, _) => FitState();
        ActiveControl = _snapshots;
        if (_snapshots.Items.Count > 0) _snapshots.SelectedIndex = 0; else UpdateCommands();
        Ready();
        FitState();

        void Choose() { if (_targets.SelectedItem is MediaRootEntry tree && !_work.Busy && pickFolder(this) is { } folder) SetTarget(tree.Id, folder); }
        ListBox List(string name, string label, int height)
        {
            var list = new ListBox { Name = name, AccessibleName = label, BorderStyle = BorderStyle.None, IntegralHeight = false, DrawMode = DrawMode.OwnerDrawFixed, Margin = Padding.Empty, BackColor = look.Tokens.Panel, ForeColor = look.Tokens.Text };
            list.HandleCreated += (_, _) => { list.ItemHeight = LogicalToDeviceUnits(height); ReportView.Scrollbars(list, look.Dark); };
            return list;
        }
    }

    /// <summary>The checked plan that is on the screen. Null until one was prepared and after every change of the choice.</summary>
    public MediaRestorePlan? Plan { get; private set; }
    public bool AcceptUnknownSpace => _space.Checked;
    internal string StateText => _state.Text;
    internal ReportText Report => _report.Report;
    internal bool Working => _work.Busy;
    private MediaSnapshot? Current => (_snapshots.SelectedItem as SnapshotEntry)?.Snapshot;

    private void FitState() => _state.MaximumSize = new(Math.Max(1, ClientSize.Width - LogicalToDeviceUnits(34)), 0);

    private void ShowSnapshot()
    {
        _filling = true;
        _chosen.Clear();
        _targets.Items.Clear();
        _together.Checked = false;
        _archive.Text = "";
        _filling = false;
        Plan = null;
        if (_snapshots.SelectedItem is SnapshotEntry entry)
        {
            _report.Show(MediaText.Snapshot(entry, _status.Check));
            if (entry.Snapshot is { } s) { _targets.Items.AddRange([.. s.Trees]); if (_targets.Items.Count > 0) _targets.SelectedIndex = 0; }
            Say(entry.Snapshot == null ? "Tuhle zálohu nejde použít. Ostatní tím nejsou dotčené."
                : entry.Snapshot.IsIndependent ? "Vyberte novou prázdnou složku pro každou zálohovanou složku galerie."
                : entry.Snapshot.Complete ? "Vyberte novou prázdnou složku pro každou zálohovanou složku (starší spárovaná R4 v1 záloha)."
                : "Záloha je neúplná: obrázky z ní obnovíte, společně s katalogy ne.", entry.Snapshot == null);
        }
        UpdateCommands();
    }

    /// <summary>A change of the choice makes the shown preview invalid.</summary>
    private void Forget()
    {
        if (Plan != null && _snapshots.SelectedItem is SnapshotEntry entry) _report.Show(MediaText.Snapshot(entry, _status.Check));
        Plan = null;
        _space.Checked = false;
        UpdateCommands();
    }

    internal void SetTarget(string tree, string folder)
    {
        _chosen[tree] = folder;
        Forget();
        _targets.Invalidate();
        int next = _targets.Items.Cast<MediaRootEntry>().ToList().FindIndex(t => !_chosen.ContainsKey(t.Id));
        if (next >= 0) _targets.SelectedIndex = next; else Say("Složky jsou vybrané. Zkontrolujte obnovu, nic se tím ještě nezapíše.");
    }

    private async Task FindArchive()
    {
        if (Current is not { CatalogBackup: { } paired } snapshot) return;
        await Run("Hledání katalogové zálohy", "Hledám katalogovou zálohu", (token, _) => MediaStatus.FindArchive(_store, snapshot, _bridge, token), path =>
        {
            _archive.Text = path ?? "";
            if (path == null) Say($"Chybí odpovídající katalogová záloha „{CatalogText.OneLine(paired.HintName, 80)}“. Vyberte ji, pokud je jinde. Bez ní jde obnovit jen obrázky.", problem: true);
            else Say("Katalogová záloha je na svém místě a k obrázkům patří.");
        });
    }

    internal async Task UseArchive(string path)
    {
        if (Current is not { } snapshot) return;
        _archive.Text = "";
        Forget();
        await Run("Ověření katalogové zálohy", "Ověřuji katalogovou zálohu", (token, _) => { MediaStatus.RememberArchive(_store, snapshot, path, token); return path; }, _ => { _archive.Text = path; Say("Katalogová záloha k obrázkům patří."); });
    }

    internal async Task Check()
    {
        if (Current is not { } snapshot) return;
        Forget();
        string? archive = _together.Checked ? _archive.Text : null;
        var targets = new Dictionary<string, string>(_chosen, StringComparer.Ordinal);
        await Run("Náhled obnovy médií", "Kontroluji zálohu a cílové složky", (token, _) =>
        {
            var plan = MediaRestore.Prepare(_store, _repository, snapshot.Id, targets, archive, token);
            return (plan, MediaText.Plan(plan));
        }, done =>
        {
            Plan = done.plan;
            _report.Show(done.Item2);
            Say(done.plan.SpaceUnknown ? "Volné místo nejde zjistit. Potvrďte, že ho je dost." : "Obnovu jde spustit. Obsah objektů se ověří až při jejich čtení.");
        });
    }

    private async Task Run<T>(string task, string text, Func<CancellationToken, IProgress<MediaProgress>, T> work, Action<T> done)
    {
        if (_work.Busy) return;
        try
        {
            Say(text + "…");
            var running = _work.Run(task, (token, shell) => work(token, new MediaRelay(shell, new Progress<MediaProgress>())));
            UpdateCommands();
            T result = await running;
            if (!IsDisposed) done(result);
        }
        catch (OperationCanceledException) { if (!IsDisposed) Say("Přerušeno, nic se nezapsalo."); }
        catch (Exception error) { if (!IsDisposed) Say(ModuleWork.Describe(error), problem: true); }
        if (IsDisposed) return;
        UpdateCommands();
        if (_closing) Close();
        _closing = false;
    }

    private void Say(string text, bool problem = false)
    {
        _state.Text = text;
        _state.ForeColor = problem ? Look.Tokens.Error : Look.Tokens.Muted;
    }

    private void UpdateCommands()
    {
        bool ready = !_work.Busy && Current != null;
        bool legacyPaired = Current is { IsIndependent: false, Complete: true };
        _snapshots.Enabled = _targets.Enabled = !_work.Busy;
        _folder.Enabled = ready && _targets.SelectedIndex >= 0;
        _together.Visible = legacyPaired;
        _together.Enabled = ready && legacyPaired;
        if (!legacyPaired && _together.Checked) { _filling = true; _together.Checked = false; _archive.Text = ""; _filling = false; }
        _archive.Visible = _pick.Visible = legacyPaired && _together.Checked;
        _pick.Enabled = ready;
        _check.Enabled = ready && _chosen.Count == _targets.Items.Count && (!_together.Checked || _archive.TextLength > 0);
        _space.Visible = Plan is { SpaceUnknown: true };
        _run.Enabled = ready && Plan != null && (!Plan.SpaceUnknown || _space.Checked);
        _cancel.Text = _work.Busy ? "Přerušit" : "Zavřít";
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (_work.Busy) { e.Cancel = true; _closing = true; _work.Cancel(); }
        base.OnFormClosing(e);
    }

    protected override void Dispose(bool disposing) { base.Dispose(disposing); if (disposing) _bold.Dispose(); }
}
