using RadimHub.Contracts;
using RadimHub.Controls;
using RadimHub.VisualIdentity;

namespace RadimHub.Modules.ImageConverter;

/// <summary>Starts the tracked download of addresses; null when it cannot start now (the reason is returned).</summary>
internal delegate (Task<UrlImportResult> Result, Action Cancel)? UrlDownloadStart(IReadOnlyList<string> urls, IProgress<UrlImportProgress> progress, out string? refusal);

/// <summary>
/// IC-E5 (RH-070): images from web addresses. The addresses are downloaded by the download engine of RadimHub as tracked
/// work that can be cancelled; every address gets its own result, the downloaded images are added to the list. Addresses are
/// shown without credentials, query and fragment.
/// </summary>
internal sealed class PrismUrlDialog : Form
{
    private readonly UrlDownloadStart _start;
    private readonly Func<UrlImportResult, string> _accept;
    private readonly TextBox _input;
    private readonly ConverterFileList _list;
    private readonly Label _summary;
    private readonly FluentButton _download = Button("UrlDownload", "Stáhnout a přidat", primary: true);
    private readonly FluentButton _cancel = Button("UrlCancel", "Zrušit stahování");
    private readonly FluentButton _close = Button("UrlClose", "Zavřít");
    private IReadOnlyList<UrlImportEntry> _entries = [];
    private Action? _cancelRun;
    private bool _closeWhenDone;
    private readonly ToolTip _tips = new();

    internal PrismUrlDialog(UrlDownloadStart start, Func<UrlImportResult, string> accept, string store, bool dark, Font font, Color background)
    {
        _start = start; _accept = accept;
        var tokens = ControlTokens.For(dark);
        var colors = ThemeColors.For(dark ? HubTheme.Dark : HubTheme.Light);
        var accent = ModuleIdentity.For("ImageConverter").AccentFor(dark);
        Name = "PrismUrlImport"; Text = "Stáhnout obrázky z adres URL";
        ShowInTaskbar = false; StartPosition = FormStartPosition.CenterParent; MinimizeBox = false;
        FormBorderStyle = FormBorderStyle.Sizable; AutoScaleDimensions = new(96, 96); AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new(900, 580); MinimumSize = new(640, 500); Padding = new(16); Font = font; BackColor = background; ForeColor = colors.Text;

        var header = Caption("UrlHeader", "Vložte adresy obrázků, každou na samostatný řádek. Stáhne se jen obrázek na zadané adrese (https, " +
            "veřejný server); stránky se neprohledávají a nic staženého se nespouští.");
        _input = new TextBox
        {
            Name = "UrlInput", AccessibleName = "Adresy obrázků", Multiline = true, AcceptsReturn = true, ScrollBars = ScrollBars.Vertical,
            WordWrap = false, Dock = DockStyle.Fill, Height = 120, Margin = new(0, 4, 0, 8), BorderStyle = BorderStyle.FixedSingle,
            BackColor = tokens.Panel, ForeColor = colors.Text, MaxLength = 200_000
        };
        _list = new ConverterFileList
        {
            Name = "UrlResults", AccessibleName = "Výsledky stažení", Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true,
            MultiSelect = false, HideSelection = false, VirtualMode = true, VirtualListSize = 0, OwnerDraw = true,
            BorderStyle = BorderStyle.None, HeaderStyle = ColumnHeaderStyle.Nonclickable, Margin = new(0, 0, 0, 8), ShowItemToolTips = true,
            BackColor = tokens.Panel, ForeColor = colors.Text
        };
        foreach (string column in new[] { "Řádek", "Adresa", "Výsledek", "Soubor" }) _list.Columns.Add(column);
        _list.RetrieveVirtualItem += (_, e) => e.Item = Row(_entries[e.ItemIndex]);
        _list.IsProblem = index => index >= 0 && index < _entries.Count && _entries[index].Outcome == UrlImportOutcome.Failed;
        _list.ClientSizeChanged += (_, _) => FitColumns();
        _list.ApplyPalette(tokens, accent, dark);
        _summary = Caption("UrlSummary", "Zatím nic nestaženo.");
        var note = Caption("UrlNote", "Stažené obrázky se ukládají beze změny do spravované složky „downloads“ v datech Prismu, každé " +
            "stažení do vlastní podsložky. Nejsou součástí běžné zálohy. Výsledky konverze se do této složky neukládají.");
        note.AccessibleDescription = store;
        _tips.SetToolTip(note, store);
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, WrapContents = false, Margin = Padding.Empty };
        buttons.Controls.AddRange([_close, _cancel, _download]);
        _download.ForeColor = SystemInformation.HighContrast ? SystemColors.ControlText : dark ? Color.Black : Color.White;
        _cancel.Enabled = false;
        foreach (IAccentControl control in new IAccentControl[] { _download, _cancel, _close }) control.Accent = accent;
        _download.Click += async (_, _) => await DownloadAsync();
        _cancel.Click += (_, _) => Cancel();
        _close.Click += (_, _) => Close();
        FormClosing += (_, e) =>
        {
            // A running download is cancelled first; the dialog closes when the engine has really finished.
            if (_cancelRun is null) return;
            e.Cancel = true; _closeWhenDone = true; Cancel();
        };

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 6, Margin = Padding.Empty };
        layout.ColumnStyles.Add(new(SizeType.Percent, 100));
        // The addresses and the results share the free height; the results get the larger part.
        layout.RowStyles.Add(new(SizeType.AutoSize)); layout.RowStyles.Add(new(SizeType.Percent, 35));
        layout.RowStyles.Add(new(SizeType.Percent, 65)); layout.RowStyles.Add(new(SizeType.AutoSize));
        layout.RowStyles.Add(new(SizeType.AutoSize)); layout.RowStyles.Add(new(SizeType.AutoSize));
        layout.Controls.Add(header, 0, 0); layout.Controls.Add(_input, 0, 1); layout.Controls.Add(_list, 0, 2);
        layout.Controls.Add(_summary, 0, 3); layout.Controls.Add(note, 0, 4); layout.Controls.Add(buttons, 0, 5);
        Controls.Add(layout);
        CancelButton = _close;
        foreach (var label in new[] { header, _summary, note }) label.ForeColor = colors.Text;
        void Wrap()
        {
            foreach (var label in new[] { header, _summary, note }) label.MaximumSize = new(Math.Max(100, layout.ClientSize.Width - 4), 0);
        }
        layout.SizeChanged += (_, _) => { Wrap(); FitColumns(); };
        Shown += (_, _) => { Wrap(); FitColumns(); _input.Focus(); };
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _tips.Dispose();
        base.Dispose(disposing);
    }

    /// <summary>The last finished download, or null.</summary>
    internal UrlImportResult? Result { get; private set; }
    internal bool Running => _cancelRun is not null;
    /// <summary>Completes when the last started download has finished and its images were handed over.</summary>
    internal Task Completion { get; private set; } = Task.CompletedTask;

    internal async Task DownloadAsync()
    {
        if (_cancelRun is not null) return;
        var urls = PrismUrlImport.Parse(_input.Text, out string? problem);
        if (problem is not null && urls.Count == 0) { _summary.Text = problem; return; }
        if (problem is not null) { _summary.Text = problem + " Zkraťte seznam."; return; }
        var progress = new Progress<UrlImportProgress>(p =>
        {
            if (_cancelRun is not null) _summary.Text = $"Stahuji… dokončeno {p.Finished:N0} z {p.Total:N0} adres · přeneseno {p.Bytes / 1024d:N0} KiB.";
        });
        if (_start(urls, progress, out string? refusal) is not { } run) { _summary.Text = refusal ?? "Stahování nelze spustit."; return; }
        var completion = new TaskCompletionSource();
        Completion = completion.Task;
        _cancelRun = run.Cancel;
        _entries = []; _list.VirtualListSize = 0;
        _input.ReadOnly = true; _download.Enabled = false; _cancel.Enabled = true; _close.Enabled = true;
        _summary.Text = $"Stahuji {urls.Count:N0} adres…";
        try
        {
            UrlImportResult result;
            try { result = await run.Result; }
            catch (OperationCanceledException) { result = new([], null, "Stahování bylo zrušeno."); }
            catch (Exception error) when (error is not OutOfMemoryException) { result = new([], null, "Stahování selhalo: " + error.Message); }
            Result = result;
            _cancelRun = null;
            if (IsDisposed) return;
            _entries = result.Entries;
            _list.VirtualListSize = _entries.Count; _list.Invalidate();
            _summary.Text = result.Error ?? _accept(result);
            _input.ReadOnly = false; _download.Enabled = true; _cancel.Enabled = false;
            if (_closeWhenDone) Close();
        }
        finally { _cancelRun = null; completion.TrySetResult(); }
    }

    private void Cancel()
    {
        if (_cancelRun is not { } cancel) return;
        _cancel.Enabled = false;
        _summary.Text = "Ruším stahování; čekám na skutečné dokončení práce…";
        cancel();
    }

    /// <summary>The summary of a finished download as it is shown.</summary>
    internal static string Summary(UrlImportResult result, int added) =>
        $"Staženo {result.Count(UrlImportOutcome.Downloaded):N0}, přidáno do seznamu {added:N0}" +
        (result.Count(UrlImportOutcome.Duplicate) > 0 ? $" · duplicity {result.Count(UrlImportOutcome.Duplicate):N0}" : "") +
        $" · selhalo {result.Count(UrlImportOutcome.Failed):N0}" +
        (result.Count(UrlImportOutcome.Canceled) > 0 ? $" · zrušeno {result.Count(UrlImportOutcome.Canceled):N0}" : "") + ".";

    private static ListViewItem Row(UrlImportEntry entry) =>
        new([entry.Line.ToString("N0"), entry.DisplayUrl, entry.Message, entry.Path is null ? "" : Path.GetFileName(entry.Path)])
        {
            ToolTipText = entry.DisplayUrl + Environment.NewLine + entry.Message +
                (entry.Path is null ? "" : Environment.NewLine + entry.Path) + (entry.Diagnostic is null ? "" : Environment.NewLine + "Kód: " + entry.Diagnostic)
        };

    private void FitColumns()
    {
        int width = Math.Max(0, _list.ClientSize.Width - _list.LogicalToDeviceUnits(4));
        int line = _list.LogicalToDeviceUnits(56);
        int outcome = Math.Clamp(width * 30 / 100, _list.LogicalToDeviceUnits(140), _list.LogicalToDeviceUnits(320));
        int file = Math.Clamp(width * 20 / 100, _list.LogicalToDeviceUnits(100), _list.LogicalToDeviceUnits(220));
        _list.Columns[0].Width = line; _list.Columns[2].Width = outcome; _list.Columns[3].Width = file;
        int url = Math.Max(_list.LogicalToDeviceUnits(120), width - line - outcome - file);
        // As in the plan dialog: a width message refreshes the horizontal scroll range.
        _list.Columns[1].Width = url + 1; _list.Columns[1].Width = url;
    }

    private static Label Caption(string name, string text) => new()
    {
        Name = name, AutoSize = true, UseMnemonic = false, MaximumSize = new(860, 0), Margin = new(0, 0, 0, 6), Text = text
    };

    private static FluentButton Button(string name, string text, bool primary = false) => new()
    {
        Name = name, Text = text, AccessibleName = text, Primary = primary, AutoSize = true, Padding = new(5, 3, 5, 3), Margin = new(8, 0, 0, 0)
    };
}
