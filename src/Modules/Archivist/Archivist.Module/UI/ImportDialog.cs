using RadimHub.Archivist;
using RadimHub.Controls;

namespace RadimHub.Modules.Archivist.UI;

/// <summary>
/// The import of a 1.7.0 export in one window: choose the file, read the summary of a dry run, name the new catalogue and
/// confirm. The rules are those of the command line (<see cref="ImportPlan"/>, <see cref="CatalogStore.Import"/>); nothing
/// is written before the confirmation and no existing catalogue is touched.
/// </summary>
internal sealed class ImportDialog : ArchivistDialog
{
    private readonly CatalogStore _store;
    private readonly ModuleWork _work;
    private readonly FluentTextBox _file, _name;
    private readonly FluentButton _browse = new() { Name = "ArchivistImportBrowse", Text = "Vybrat…", Size = new(96, 34) };
    private readonly Label _status;
    private readonly ReportView _summary = new("ArchivistImportSummary", "Souhrn importu") { Dock = DockStyle.Fill };
    private readonly FluentCheckBox _confirm = new() { Name = "ArchivistImportConfirm", Text = "Souhrn mám přečtený, chci katalog převést.", AutoSize = true, Margin = new(0, 6, 0, 0) };
    private readonly FluentButton _import = new() { Name = "ArchivistImportRun", Text = "Importovat", Primary = true };
    private readonly FluentButton _cancel = new() { Name = "ArchivistImportCancel", Text = "Zrušit" };
    private readonly Label _problem;
    private string? _source;
    private ImportPlan? _plan;
    private bool _closing;

    public ImportDialog(DialogTheme look, CatalogStore store, ModuleWork work, Func<IWin32Window, string?> pickFile)
        : base("ArchivistImport", "Import z PostcardCollectoru 1.7.0", look, new(760, 600), sizable: true)
    {
        (_store, _work) = (store, work);
        MinimumSize = new(600, 480);
        _file = Box("ArchivistImportFile", "Soubor exportu", "");
        _file.ReadOnly = true;
        _file.PlaceholderText = "Soubor JSON exportovaný z PostcardCollectoru 1.7.0";
        _file.Dock = DockStyle.Fill;
        _name = Box("ArchivistImportName", "Název nového katalogu", store.SuggestName());
        _name.Dock = DockStyle.Fill;
        _status = Note("Vyberte soubor. Nejdřív se jen přečte a vyhodnotí, nic se nezapíše.");
        _status.Margin = new(0, 6, 0, 8);
        _problem = Note("");
        _problem.ForeColor = look.Tokens.Error;
        _problem.Margin = new(0, 2, 0, 0);

        Row(Pair(_file, _browse));
        Row(_status);
        Row(_summary, fill: true);
        var naming = new TableLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, ColumnCount = 2, Margin = new(0, 10, 0, 0) };
        naming.ColumnStyles.Add(new(SizeType.AutoSize)); naming.ColumnStyles.Add(new(SizeType.Percent, 100));
        var label = Note("Nový katalog", muted: false);
        label.Margin = new(0, 0, 10, 0);
        naming.Controls.Add(label, 0, 0); naming.Controls.Add(_name, 1, 0);
        Row(naming);
        Row(_problem);
        Row(_confirm);
        Buttons(_import, _cancel);
        CancelButton = _cancel;

        look.Apply(_browse, look.Tokens.Canvas);
        _confirm.BackColor = look.Tokens.Canvas; _confirm.ForeColor = look.Tokens.Text; _confirm.Accent = look.Accent;
        _summary.ApplyTheme(look.Tokens with { Canvas = look.Tokens.Panel }, look.Ink, look.Dark);
        _browse.Click += async (_, _) => { if (pickFile(this) is { } path) await Analyze(path); };
        _import.Click += async (_, _) => await Import();
        _cancel.Click += (_, _) => Close();
        _confirm.CheckedChanged += (_, _) => UpdateCommands();
        _name.TextChanged += (_, _) => UpdateCommands();
        UpdateCommands();
        ActiveControl = _browse;
        Ready();

        TableLayoutPanel Pair(Control fill, Control side)
        {
            var row = new TableLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, ColumnCount = 2, Margin = Padding.Empty };
            row.ColumnStyles.Add(new(SizeType.Percent, 100)); row.ColumnStyles.Add(new(SizeType.AutoSize));
            side.Margin = new(8, 1, 0, 0);
            row.Controls.Add(fill, 0, 0); row.Controls.Add(side, 1, 0);
            return row;
        }
    }

    /// <summary>The imported catalogue, opened from the disk. Null until the import succeeded.</summary>
    public OpenCatalog? Result { get; private set; }
    public CatalogIndex? ResultIndex { get; private set; }
    internal ImportPlan? Plan => _plan;
    internal string StatusText => _status.Text;
    internal ReportText Summary => _summary.Report;

    internal async Task Analyze(string path)
    {
        _plan = null;
        _source = null;
        _confirm.Checked = false;
        _file.Text = path;
        _file.Select(path.Length, 0); // the end of a long path with the file name stays visible
        _summary.Show(new());
        await Run("Analýza exportu", "Čtu a kontroluji export", (token, progress) =>
        {
            var plan = ImportPlan.Create(CatalogFolder.ReadSource(path), null, token, progress);
            return (plan, CatalogText.Preview(Path.GetFileName(path), plan.Details()));
        }, done =>
        {
            (_plan, _source) = (done.plan, path);
            _summary.Show(done.Item2);
            Say("Export je čitelný. Zkontrolujte souhrn a potvrďte import.");
        });
    }

    internal async Task Import()
    {
        if (_plan is not { } plan || _source is not { } source || !_confirm.Checked) return;
        string name = _name.Text;
        await Run("Import katalogu", "Zapisuji a ověřuji nový katalog", (token, progress) =>
        {
            var open = _store.Import(source, plan, plan.Id, name, token, progress);
            return (open, new CatalogIndex(open.Catalog));
        }, done =>
        {
            (Result, ResultIndex) = done;
            DialogResult = DialogResult.OK;
        });
    }

    private async Task Run<T>(string task, string text, Func<CancellationToken, IProgress<double>, T> work, Action<T> done)
    {
        if (_work.Busy) return;
        try
        {
            Say(text + "…");
            var running = _work.Run(task, work, new(value => { if (_work.Busy && !IsDisposed) Say($"{text}… {value:P0}"); }));
            UpdateCommands();
            T result = await running;
            if (!IsDisposed) done(result);
        }
        // The work obeys a cancellation only before its commit point, so the new catalogue does not exist.
        catch (OperationCanceledException error) { if (!IsDisposed) Say("Zrušeno. Nový katalog nevznikl." + ModuleWork.Remainder(error)); }
        catch (Exception error)
        {
            if (!IsDisposed) Say(ModuleWork.Describe(error), problem: true);
            // The catalogue exists, only its check failed. That must be read, so a requested closing has to wait.
            if (error is MigrationException { Published: true }) _closing = false;
        }
        if (IsDisposed) return;
        UpdateCommands();
        if (_closing && DialogResult != DialogResult.OK) Close();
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
        string? problem = _plan == null ? null : _store.CreationProblem(3) ?? _store.NameProblem(_name.Text);
        _problem.Text = problem ?? "";
        _browse.Enabled = !busy;
        _name.Enabled = _confirm.Enabled = !busy && _plan != null;
        _import.Enabled = !busy && _plan != null && problem == null && _confirm.Checked;
        _cancel.Text = busy ? "Přerušit" : "Zrušit";
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        // Running work first reaches its end: before the commit point it is cancelled, after it the import is complete.
        if (_work.Busy) { e.Cancel = true; _closing = true; _work.Cancel(); }
        base.OnFormClosing(e);
    }
}
