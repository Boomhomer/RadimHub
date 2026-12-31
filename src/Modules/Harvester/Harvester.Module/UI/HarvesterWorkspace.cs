using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using RadimHub.Contracts;
using RadimHub.Controls;
using RadimHub.Harvester;
using RadimHub.Modules.Harvester.Data;
using CheckState = RadimHub.Harvester.CheckState;

namespace RadimHub.Modules.Harvester.UI;

/// <summary>The window of Harvester: the steps and the main action on top, filters on the left, the list and the details of the selected product.</summary>
internal sealed class HarvesterWorkspace : UserControl
{
    /// <summary>A web without a rule is tried by the automatic detection and marked for checking.</summary>
    internal const bool Detection = true;

    private sealed class Row(HarvestProduct product)
    {
        public HarvestProduct Product = product;
        public ProductCheck Check = ProductList.Check(product, Detection);
        public ProductResult? Result;
        public ProductState? State; // null when the last download did not include the product
        public string Text = "";
        public void Set(HarvestProduct value) { Product = value; Check = ProductList.Check(value, Detection); }
    }

    private sealed record Filter(string Name, string Text, Func<Row, bool> Match);
    private static readonly Filter[] CheckFilters =
    [
        new("All", "Vše", _ => true), new("Choice", "K opravě", row => row.Check.State == CheckState.NeedsChoice), new("Warning", "Upozornění", row => row.Check.State == CheckState.Warning),
        new("Ready", "V pořádku", row => row.Check.State == CheckState.Ready), new("Unsupported", "Nepodporované", row => row.Check.State == CheckState.Unsupported),
        new("Skipped", "Přeskočí se", row => row.Check.State == CheckState.Skipped)
    ];
    private static readonly Filter[] ResultFilters =
    [
        new("All", "Vše", _ => true), new("Done", "Hotovo", row => row.State == ProductState.Done), new("Partial", "Částečně", row => row.State == ProductState.Partial),
        new("Failed", "Chyby", row => row.State == ProductState.Failed), new("Canceled", "Zrušeno", row => row.State == ProductState.Canceled),
        new("Running", "Stahuje se", row => row.State is ProductState.Waiting or ProductState.Downloading)
    ];

    private readonly HarvesterServices _services;
    private readonly ITaskService _tasks;
    private HarvesterLook _look = new(true);
    private List<Row> _list = [];
    private List<Row>? _undo;
    private Row[] _shown = [];
    private string? _output, _lastFolder;
    private bool _results; // the third step: a download or its results
    private string _filter = "All";
    private bool _unreadable;
    private IReadOnlyDictionary<string, string> _samples = new Dictionary<string, string>();

    private readonly ModuleSidebar _sidebar;
    private readonly ModuleSidebarStack _nav = new();
    private readonly FilterItem[] _filters = [.. Enumerable.Range(0, 6).Select(_ => new FilterItem())];
    private readonly ModuleNavigationItem _settings = new("Nastavení", "\uE713") { Name = "HarvesterSettings" };
    private readonly ContextMenuStrip _menu = new();
    private readonly ToolStripMenuItem _where = new() { Enabled = false }, _check = new("Zkontrolovat podporované weby…") { Name = "HarvesterCheckSites" };
    private readonly MainArea _main;
    private readonly StepItem[] _steps = [new() { Name = "HarvesterStep1", Text = "1 Vložit" }, new() { Name = "HarvesterStep2", Text = "2 Zkontrolovat" }, new() { Name = "HarvesterStep3", Text = "3 Stáhnout" }];
    private readonly FluentButton _primary = new() { Name = "HarvesterPrimary", Primary = true }, _cancel = new() { Name = "HarvesterCancel", Text = "Zrušit" };
    private readonly QuietButton _quiet = new() { Name = "HarvesterQuiet" }, _clear = new() { Name = "HarvesterClear", Text = "Vyprázdnit" };
    private readonly HarvestBar _bar = new();
    private readonly ProductTable _table;
    private readonly DetailStrip _detail = new();

    public HarvesterWorkspace(HarvesterServices services, ITaskService tasks)
    {
        (_services, _tasks) = (services, tasks);
        SuspendLayout();
        Name = "HarvesterWorkspace";
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = new Font("Segoe UI", 9.5f);
        MinimumSize = new(ModuleLayoutTokens.SidebarWidth + 580, 470);

        _nav.Controls.AddRange(_filters);
        _sidebar = new ModuleSidebar(new ModuleBrandHeader(HarvesterModule.Id, "Harvester", "Obrázky a dokumenty"), _nav, _settings);
        _table = new ProductTable(index => index < _shown.Length ? Cells(_shown[index]) : []);
        _main = new MainArea(Arrange) { Dock = DockStyle.Fill, Margin = Padding.Empty };
        _main.Controls.AddRange([.. _steps, _clear, _quiet, _primary, _cancel, _bar, _table, _detail]);
        _primary.Font = new Font("Segoe UI", 10.5f, FontStyle.Bold);
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
        root.ColumnStyles.Add(new(SizeType.Absolute, ModuleLayoutTokens.SidebarWidth));
        root.ColumnStyles.Add(new(SizeType.Percent, 100));
        root.RowStyles.Add(new(SizeType.Percent, 100));
        root.Controls.Add(_sidebar, 0, 0);
        root.Controls.Add(_main, 1, 0);
        Controls.Add(root);

        _menu.Items.AddRange([_where, new ToolStripMenuItem("Změnit výstupní složku…", null, (_, _) => PickOutput()), new ToolStripMenuItem("Použít výchozí složku", null, (_, _) => SetOutput(null)), new ToolStripSeparator(), _check]);
        _check.Click += (_, _) => { using var dialog = SiteCheck(); dialog.ShowDialog(FindForm()); };
        _settings.Click += (_, _) => { _where.Text = "Ukládá se do: " + OutputFolder.Replace("&", "&&"); _check.Enabled = !IsRunning; _menu.Show(_settings, new Point(0, 0), ToolStripDropDownDirection.AboveRight); };
        foreach (var item in _filters) item.Click += (_, _) => SetFilter((string)item.Tag!);
        _steps[0].Click += (_, _) => PasteClipboard();
        _steps[1].Click += (_, _) => ShowStep(false);
        _steps[2].Click += (_, _) => ShowStep(true);
        _primary.Click += (_, _) => { if (_primary.Tag is Action action) action(); };
        _quiet.Click += (_, _) => { if (_quiet.Tag is Action action) action(); };
        _clear.Click += (_, _) => Clear();
        _cancel.Click += (_, _) => Cancel();
        _table.List.SelectedIndexChanged += (_, _) => ShowDetail();
        _table.List.VirtualItemsSelectionRangeChanged += (_, _) => ShowDetail();
        _timer.Tick += (_, _) => ShowProgress();
        foreach (var area in new Control[] { _main, _table, _detail }) area.MouseDown += (_, _) => TakeFocus();
        _table.EmptyClick += TakeFocus;

        ApplyTheme(true);
        LoadList();
        ResumeLayout(true);
    }

    /// <summary>The surface of the main area; its owner places the controls.</summary>
    private sealed class MainArea(Action arrange) : Panel
    {
        protected override void OnCreateControl() { DoubleBuffered = true; base.OnCreateControl(); }
        protected override void OnLayout(LayoutEventArgs e) { arrange(); base.OnLayout(e); }
    }

    private void Arrange()
    {
        if (_main is null) return;
        int Px(int value) => _main.LogicalToDeviceUnits(value);
        int left = Px(24), right = _main.ClientSize.Width - left, y = Px(20), x = left;
        if (right - left < Px(100)) return;
        foreach (var step in _steps)
        {
            int width = TextRenderer.MeasureText(step.Text, step.Font).Width + Px(28);
            step.SetBounds(x, y + Px(4), width, Px(36));
            x += width + Px(10);
        }
        int end = right;
        foreach (var button in new Control[] { _primary, _cancel, _quiet, _clear })
        {
            if (!button.Visible) continue;
            int width = TextRenderer.MeasureText(button.Text, button.Font).Width + Px(button == _primary ? 40 : 26), height = Px(button == _primary ? 44 : 36);
            button.SetBounds(end - width, y + (Px(44) - height) / 2, width, height);
            end -= width + Px(8);
        }
        // Without enough room the minor actions go below the steps.
        y += Px(44);
        if (end < x)
        {
            end = right;
            foreach (var button in new Control[] { _quiet, _clear }.Where(button => button.Visible))
            {
                button.SetBounds(end - button.Width, y + Px(6), button.Width, Px(36));
                end -= button.Width + Px(8);
            }
            y += Px(40);
        }
        y += Px(16);
        if (_bar.Visible) { _bar.SetBounds(left, y, right - left, Px(7)); y += Px(7 + 14); }
        int strip = _detail.HeightFor(right - left), bottom = _main.ClientSize.Height - Px(20);
        _detail.SetBounds(left, bottom - strip, right - left, strip);
        _table.SetBounds(left, y, right - left, Math.Max(Px(80), bottom - strip - Px(14) - y));
    }

    public void ApplyTheme(bool dark)
    {
        var look = _look = new HarvesterLook(dark);
        BackColor = _main.BackColor = look.Tokens.Canvas;
        ForeColor = look.Tokens.Text;
        _sidebar.ApplyTheme(dark);
        _nav.BackColor = ControlTokens.For(dark).Panel;
        PanelScroll.ApplyTheme(_nav, dark);
        _settings.ApplyTheme(HarvesterModule.Id, dark);
        foreach (var item in _filters) item.ApplyTheme(look);
        foreach (var step in _steps) step.ApplyTheme(look);
        foreach (var button in new FluentButton[] { _primary, _cancel, _quiet, _clear }) look.Apply(button);
        _bar.ApplyTheme(look);
        _table.ApplyTheme(look);
        _detail.ApplyTheme(look);
        Invalidate(true);
    }

    /// <summary>High contrast can be switched while the module is open; the Shell announces only its own themes.</summary>
    protected override void OnSystemColorsChanged(EventArgs e)
    {
        base.OnSystemColorsChanged(e);
        if (IsHandleCreated) BeginInvoke(() => { if (!IsDisposed) ApplyTheme(_look.Dark); });
    }

    /// <summary>The shortcuts work only with the focus inside, but opening the module leaves it on the hidden Home.</summary>
    protected override void OnVisibleChanged(EventArgs e) { base.OnVisibleChanged(e); FocusOpened(); }
    protected override void OnLoad(EventArgs e) { base.OnLoad(e); FocusOpened(); }
    private void FocusOpened() { if (Visible && IsHandleCreated) BeginInvoke(() => { if (Visible && !ContainsFocus) TakeFocus(); }); }

    private void TakeFocus()
    {
        foreach (var control in new Control[] { _table.List, _primary, _cancel, _steps[0] })
            if (control is { Visible: true, Enabled: true, CanSelect: true }) { control.Select(); return; }
    }

    // ---- Stored list -------------------------------------------------------------------------------------------------

    private static bool IsDataError(Exception error) => error is IOException or UnauthorizedAccessException or InvalidDataException or InvalidOperationException;

    private void LoadList()
    {
        string? problem = null;
        try
        {
            var document = _services.Read();
            (_output, _lastFolder) = (document.OutputDirectory, document.LastFolder);
            _samples = document.Samples ?? _samples;
            _list = [.. document.Products.Select(item => new Row(item.Product()) { Result = item.Result, State = item.Result?.State, Text = item.Result?.Text ?? "" })];
            _results = _list.Any(row => row.State != null);
        }
        catch (Exception error) when (IsDataError(error)) { _unreadable = true; problem = "Uložený seznam nelze načíst a nové změny se neuloží. " + error.Message; }
        ShowList(problem);
    }

    /// <summary>Returns the reason when the list could not be saved.</summary>
    private string? Save()
    {
        if (_unreadable) return "Změny se neukládají, uložený seznam nelze přečíst.";
        try
        {
            _services.Save(new HarvesterDocument(HarvesterDocument.Version, _output, [.. _list.Select(row => StoredProduct.From(row.Product, row.Result))]) { LastFolder = _lastFolder, Samples = _samples });
            return null;
        }
        catch (Exception error) when (IsDataError(error)) { return "Seznam se nepodařilo uložit. " + error.Message; }
    }

    private string OutputFolder => _output ?? HarvesterServices.DefaultOutput;

    private void PickOutput()
    {
        using var dialog = new FolderBrowserDialog { Description = "Kam ukládat stažené soubory", UseDescriptionForTitle = true, SelectedPath = OutputFolder };
        if (dialog.ShowDialog(FindForm()) == DialogResult.OK) SetOutput(dialog.SelectedPath);
    }

    internal SiteCheckDialog SiteCheck() => new(_services.Checker, _samples, _look.Dark);

    internal void SetOutput(string? path)
    {
        _output = path;
        _detail.Show("", Save() ?? "Další stahování se uloží do " + OutputFolder);
    }

    // ---- List --------------------------------------------------------------------------------------------------------

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        switch (keyData)
        {
            case Keys.Control | Keys.V or Keys.Shift | Keys.Insert: PasteClipboard(); return true;
            case Keys.Control | Keys.C when _table.List.Focused: CopyRows(Selected); return true;
            case Keys.Delete when _table.List.Focused && !_results && !IsRunning: Remove(Selected); return true;
            case Keys.Control | Keys.A when _table.List.Focused:
                for (int i = 0; i < _shown.Length; i++) _table.List.SelectedIndices.Add(i);
                return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    private void PasteClipboard()
    {
        if (IsRunning) return;
        try
        {
            var data = Clipboard.GetDataObject();
            Paste(data?.GetData(DataFormats.Html) as string, data?.GetData(DataFormats.UnicodeText) as string);
        }
        catch (ExternalException) { _detail.Show("", "Schránku teď používá jiný program. Zkus vložení znovu."); }
    }

    /// <summary>Adds the rows of a table; the same code joins the product that is already in the list.</summary>
    internal void Paste(string? html, string? text)
    {
        if (IsRunning) return;
        var rows = PastedTable.Read(html, text);
        int without = rows.Count(row => row.Code.Length == 0);
        if (rows.Count == without) { _detail.Show("", "Ve schránce není tabulka s produkty. Zkopíruj z Excelu sloupce SORT_KOD, EPREL a URL."); return; }
        var known = _list.ToDictionary(row => row.Product.Code, StringComparer.OrdinalIgnoreCase);
        var products = ProductList.Add([.. _list.Select(row => row.Product)], rows);
        if (products.Count > HarvesterDocument.MaxProducts) { _detail.Show("", $"Seznam může mít nejvýš {HarvesterDocument.MaxProducts} produktů."); return; }
        int added = products.Count - _list.Count;
        _list = [.. products.Select(product =>
        {
            if (!known.TryGetValue(product.Code, out var row)) return new Row(product);
            if (!ReferenceEquals(row.Product, product)) row.Set(product);
            return row;
        })];
        (_undo, _results, _filter) = (null, false, "All");
        string note = $"Přidáno: {Czech.Products(added)}." + (without > 0 ? $" Vynechané řádky bez SORT_KOD: {without}." : "");
        ShowList(Save() ?? note);
    }

    private void Clear()
    {
        if (IsRunning || _list.Count == 0) return;
        (_undo, _list, _results, _filter) = (_list, [], false, "All");
        ShowList(Save());
    }

    private void Remove(Row[] rows)
    {
        if (rows.Length == 0) return;
        _list = [.. _list.Except(rows)];
        ShowList(Save() ?? $"Odebráno: {Czech.Products(rows.Length)}.");
    }

    private void Choose(Row row, string choice)
    {
        int at = Array.IndexOf(_shown, row);
        row.Set(row.Product with { Choice = choice });
        string? problem = Save();
        ShowList(problem);
        if (_shown.Length > 0 && problem == null) Select(Math.Min(at, _shown.Length - 1));
    }

    private void Select(int index)
    {
        _table.List.SelectedIndices.Clear();
        _table.List.SelectedIndices.Add(index);
        _table.List.EnsureVisible(index);
        ShowDetail();
    }

    private Row[] Selected => [.. _table.List.SelectedIndices.Cast<int>().Where(index => index < _shown.Length).Select(index => _shown[index])];

    private void CopyRows(Row[] rows)
    {
        if (rows.Length == 0) return;
        try
        {
            var products = rows.Select(row => row.Product).ToArray();
            var data = new DataObject();
            data.SetData(DataFormats.UnicodeText, ProductList.Copy(products));
            data.SetData(DataFormats.Html, ProductList.CopyHtml(products));
            Clipboard.SetDataObject(data, true);
            _detail.Show("", $"Zkopírováno: {Czech.Products(rows.Length)}. Vlož je do INPUT.xlsx.");
        }
        catch (ExternalException) { _detail.Show("", "Schránku teď používá jiný program. Zkus kopírování znovu."); }
    }

    // ---- View --------------------------------------------------------------------------------------------------------

    private IEnumerable<Row> Scope => _results ? _list.Where(row => row.State != null) : _list;
    private Row[] ToDownload => [.. _list.Where(row => row.Check.Downloads)];
    private Row[] ToRepeat => [.. _list.Where(row => row.Result is { Repeat: true } && row.State != null && row.Check.Downloads)];

    private void ShowStep(bool results)
    {
        if (IsRunning || results == _results || results && _list.All(row => row.State == null)) return;
        (_results, _filter) = (results, "All");
        ShowList();
    }

    internal void SetFilter(string name) { _filter = name; ShowList(); }

    private static ProductTable.Cell[] CheckCells(Row row)
    {
        var product = row.Product;
        string eprel = product.Eprels.Count > 0 ? product.Choice == "" ? "bez dokumentů" : product.Eprel ?? string.Join(" / ", product.Eprels.Select(item => item.Number)) : product.WrongEprel ?? "";
        string link = product.Links.Count == 0 ? "–" : Short(product.Links[0]) + (product.Links.Count > 1 ? ", …" : "");
        return [new(product.Code), new(eprel), new(link), new(row.Check.Text, row.Check.State switch
        { CheckState.Ready => Tone.Good, CheckState.Warning => Tone.Warning, CheckState.NeedsChoice => Tone.Bad, _ => Tone.Muted })];
    }

    private static string Short(string link) => !Uri.TryCreate(link, UriKind.Absolute, out var uri) ? link
        : ProductList.Kind(link) == LinkKind.Picture ? Uri.UnescapeDataString(uri.Segments[^1]) : uri.Host.StartsWith("www.", StringComparison.Ordinal) ? uri.Host[4..] : uri.Host;

    private ProductTable.Cell[] Cells(Row row)
    {
        if (!_results) return CheckCells(row);
        var (state, tone) = row.State switch
        {
            ProductState.Done => ("Hotovo", Tone.Good), ProductState.Partial => ("Částečně", Tone.Warning), ProductState.Failed => ("Chyba", Tone.Bad),
            ProductState.Canceled => ("Zrušeno", Tone.Muted), ProductState.Downloading => ("Stahuje se", Tone.Active), _ => ("Čeká", Tone.Muted)
        };
        return [new(row.Product.Code), new(row.Product.Eprel ?? ""), new(row.Product.Links.Count.ToString()), new(state, tone),
            new(row.Text, row.State is ProductState.Partial or ProductState.Failed ? tone : Tone.Normal)];
    }

    /// <summary>Shows the current list; the note replaces the details until a product is selected.</summary>
    private void ShowList(string? note = null)
    {
        var filters = _results ? ResultFilters : CheckFilters;
        var filter = filters.First(item => item.Name == _filter);
        var scope = Scope.ToArray();
        _shown = [.. scope.Where(filter.Match)];
        _nav.SuspendLayout();
        for (int i = 0; i < filters.Length; i++)
        {
            var item = _filters[i];
            (item.Name, item.Tag, item.Text) = ("HarvesterFilter" + filters[i].Name, filters[i].Name, filters[i].Text);
            item.Count = scope.Count(filters[i].Match);
            item.IsSelected = filters[i] == filter;
            // These two do not occur in the usual work, so they show only when they have something.
            item.Visible = _list.Count > 0 && (item.Count > 0 || filters[i] == filter || filters[i].Name is not ("Unsupported" or "Canceled" or "Running"));
        }
        _nav.ResumeLayout();
        if (_results) _table.SetColumns(("SORT_KOD", 18), ("EPREL", 15), ("Odkazy", 13), ("Stav", 17), ("Výsledek", 37));
        else _table.SetColumns(("SORT_KOD", 17), ("EPREL", 19), ("První odkaz", 24), ("Kontrola", 40));
        _table.Show(_shown.Length, _list.Count == 0 ? "Zkopíruj v Excelu řádky se sloupci SORT_KOD, EPREL a URL\na vlož je sem klávesami Ctrl+V." : "V tomto filtru nic není.");
        UpdateActions();
        ShowDetail(note);
    }

    private void UpdateActions()
    {
        bool running = IsRunning, any = _list.Count > 0;
        for (int i = 0; i < 3; i++) _steps[i].Current = i == (!any ? 0 : _results ? 2 : 1);
        _steps[0].Enabled = !running;
        _steps[1].Enabled = any && !running;
        _steps[2].Enabled = running || _list.Any(row => row.State != null);
        var ready = ToDownload;
        var repeat = ToRepeat;
        if (!any) Primary("Vložit tabulku", PasteClipboard);
        else if (!_results) Primary(ready.Length == 0 ? "Není co stáhnout" : "Stáhnout " + Czech.Products(ready.Length), () => _ = DownloadAsync(ToDownload), ready.Length > 0);
        else if (repeat.Length > 0) Primary("Zkusit znovu " + Czech.Products(repeat.Length), () => _ = DownloadAsync(ToRepeat));
        else Primary("Otevřít složku", OpenFolder, _lastFolder != null);
        _primary.Visible = !running;
        _cancel.Visible = running;
        _cancel.Enabled = !_canceling;
        (_quiet.Text, _quiet.Tag) = _results ? ("Otevřít složku", (Action)OpenFolder) : ("Vložit další", PasteClipboard);
        _quiet.Visible = any && !running && (!_results || repeat.Length > 0 && _lastFolder != null);
        _clear.Visible = any && !running && !_results;
        _bar.Visible = running;
        _main.PerformLayout();

        void Primary(string text, Action action, bool enabled = true) => (_primary.Text, _primary.Tag, _primary.Enabled) = (text, action, enabled);
    }

    private void ShowDetail() => ShowDetail(null);

    private void ShowDetail(string? note)
    {
        var selected = Selected;
        if (note != null || selected.Length == 0)
        {
            if (note == null && _undo != null && _list.Count == 0) { _detail.Show("", "Seznam je prázdný.", ("HarvesterUndo", "Vrátit seznam", Undo)); return; }
            string text = note ?? (IsRunning ? RunText : _results ? Summary() : _list.Count == 0 ? "" : "Vyber produkt a uvidíš podrobnosti.");
            bool copy = _shown.Length > 0 && !IsRunning && (_filter is "Unsupported" or "Failed");
            if (copy) _detail.Show("", text, ("HarvesterCopy", "Kopírovat řádky pro INPUT.xlsx", () => CopyRows(_shown)));
            else _detail.Show("", text);
            return;
        }
        if (selected.Length > 1)
        {
            _detail.Show("", "Vybráno: " + Czech.Products(selected.Length), [("HarvesterCopy", "Kopírovat řádky", () => CopyRows(Selected)), .. Removal(selected)]);
            return;
        }
        var row = selected[0];
        var product = row.Product;
        if (_results)
        {
            string text = row.Result == null ? row.Text : row.Result.Links.Count == 0 ? row.Text : string.Join("  ", row.Result.Links.Select((link, index) =>
                $"Odkaz {index + 1}: {(link.Error == null ? Czech.Images(link.Saved) : link.Saved > 0 ? $"{link.Saved} z {link.Found} obrázků, {link.Error}" : link.Error)}."));
            _detail.Show(product.Code, text, ("HarvesterOpenLink", "Otevřít web", () => OpenLink(product)), ("HarvesterCopy", "Kopírovat řádek", () => CopyRows([row])));
        }
        else if (product.Eprels.Count > 1)
            _detail.Show(product.Code, "Které číslo EPREL platí?", [.. product.Eprels.Take(3).Select((item, index) => ("HarvesterEprel" + index, $"{item.Number} (řádek {item.Row})", (Action)(() => Choose(row, item.Number)))),
                ("HarvesterNoEprel", "Bez dokumentů", () => Choose(row, ""))]);
        else _detail.Show(product.Code, product.Links.Count == 0 ? row.Check.Text : string.Join("\n", product.Links), Removal(selected));
    }

    private (string, string, Action)[] Removal(Row[] rows) => _results || IsRunning ? [] : [("HarvesterRemove", "Odebrat", () => Remove(rows))];

    private void Undo()
    {
        if (_undo == null) return;
        (_list, _undo) = (_undo, null);
        ShowList(Save());
    }

    private string Summary()
    {
        int done = _list.Count(row => row.State == ProductState.Done), all = _list.Count(row => row.State != null), open = ToRepeat.Length;
        return $"Hotovo {done} z {all}." + (open > 0 ? $" Nedokončené produkty ({open}) se při opakování stáhnou celé znovu do nové složky." : "");
    }

    private static void Start(string target) => Process.Start(new ProcessStartInfo(target) { UseShellExecute = true })?.Dispose();

    private void OpenFolder()
    {
        if (_lastFolder is not { } folder) return;
        if (!Directory.Exists(folder)) { _detail.Show("", "Složka už neexistuje: " + folder); return; }
        try { Start(folder); }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or IOException) { _detail.Show("", "Složku nelze otevřít. " + error.Message); }
    }

    private void OpenLink(HarvestProduct product)
    {
        if (product.Links.FirstOrDefault(link => ProductList.Kind(link) != LinkKind.Invalid) is not { } link) return;
        try { Start(link); }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception) { _detail.Show("", "Web nelze otevřít. " + error.Message); }
    }

    // ---- Download ----------------------------------------------------------------------------------------------------

    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 150 };
    private Collector? _run;
    private Row[] _rows = [];
    private Guid _task;
    private Task _work = Task.CompletedTask; // ends with the download, not with the screen
    private bool _canceling;

    internal bool IsRunning => _run is not null;
    internal string DetailText => _detail.Details;
    internal string? LastFolder => _lastFolder;
    private string RunText => _canceling ? "Ruší se, dokončuje se rozdělaná část…" : $"Staženo {_rows.Count(row => row.Result != null)} z {_rows.Length} produktů";

    private sealed class Collector(int count) : IProgress<HarvestProgress>
    {
        private readonly ConcurrentQueue<HarvestProgress> _updates = new();
        private int _done;
        public IProgress<double>? Overall;
        public double Value => (double)Volatile.Read(ref _done) / count;
        public void Report(HarvestProgress value)
        {
            _updates.Enqueue(value);
            if (value.Result == null) return;
            Interlocked.Increment(ref _done);
            Overall?.Report(Value);
        }
        public IEnumerable<HarvestProgress> Take() { while (_updates.TryDequeue(out var update)) yield return update; }
    }

    /// <summary>Downloads whole products into a new folder, so the names follow the order of the table.</summary>
    private async Task DownloadAsync(Row[] rows)
    {
        if (IsRunning || rows.Length == 0) return;
        var run = new Collector(rows.Length);
        var finished = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        string folder = Harvest.Folder(OutputFolder, DateTime.Now);
        HarvestProduct[] products = [.. rows.Select(row => row.Product)];
        try
        {
            _task = _tasks.StartTracked(HarvesterModule.Id, $"Stahování ({Czech.Products(rows.Length)})", async (token, overall) =>
            {
                run.Overall = overall;
                string? problem = null;
                HarvestResult? result = null;
                try
                {
                    Directory.CreateDirectory(folder);
                    result = await _services.Runner(products, folder, run, token).ConfigureAwait(false);
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException) { problem = "Výstupní složku nelze použít. " + error.Message; }
                catch (Exception error) { problem = "Stahování skončilo neočekávanou chybou. " + error.Message; } // the window must always leave the running state
                finished.SetResult(problem);
                if (result == null) return new(WorkState.Failed, problem!);
                int done = result.Products.Count(product => product.State == ProductState.Done);
                string text = $"Hotovo {done} z {products.Length} {(products.Length == 1 ? "produktu" : "produktů")}";
                return new(token.IsCancellationRequested ? WorkState.Canceled : done == products.Length ? WorkState.Completed : WorkState.Failed, text);
            });
        }
        catch (InvalidOperationException error) { _detail.Show("", "Stahování nelze spustit. " + error.Message); return; }
        _work = finished.Task;
        var before = _list.Select(row => (row, row.State, row.Result, row.Text)).ToArray();
        foreach (var row in _list) (row.State, row.Result, row.Text) = (null, null, "");
        foreach (var row in rows) row.State = ProductState.Waiting;
        (_run, _rows, _canceling, _results, _filter, _bar.Value) = (run, rows, false, true, "All", 0);
        ShowList();
        _timer.Start();

        string? failure = await finished.Task;
        if (IsDisposed) return;
        _timer.Stop();
        ShowProgress();
        (_run, _canceling) = (null, false);
        // Without any result the previous ones stay valid.
        bool any = rows.Any(row => row.Result != null);
        if (any) _lastFolder = folder;
        _samples = Harvest.Learn(_samples, rows.Where(row => row.Result != null).Select(row => (row.Product, row.Result!)));
        if (failure != null)
        {
            if (!any) foreach (var (row, state, result, text) in before) (row.State, row.Result, row.Text) = (state, result, text);
            else foreach (var row in rows.Where(row => row.Result == null)) Finish(row, new(row.Product.Code, ProductState.Canceled, "Nestaženo", [], false));
            _results = _list.Any(row => row.State != null);
        }
        ShowList(failure ?? Save());
        if (failure != null) Save();
    }

    private static void Finish(Row row, ProductResult result) => (row.Result, row.State, row.Text) = (result, result.State, result.Text);

    /// <summary>Shows what the workers reported since the last tick.</summary>
    private void ShowProgress()
    {
        if (_run is not { } run) return;
        bool finished = false;
        foreach (var update in run.Take())
        {
            var row = _rows[update.Index];
            if (update.Result is { } result) { Finish(row, result); finished = true; }
            else if (row.Result == null) (row.State, row.Text) = (update.State, update.Text);
            if (_filter == "All") _table.Update(Array.IndexOf(_shown, row));
        }
        _bar.Value = run.Value;
        var scope = Scope.ToArray();
        for (int i = 0; i < ResultFilters.Length; i++)
        {
            int count = scope.Count(ResultFilters[i].Match);
            if (_filters[i].Count != count) _filters[i].Count = count;
            _filters[i].Visible |= count > 0;
        }
        // Another filter gains and loses rows, so it is read again; the selection of the whole list stays.
        if (_filter != "All" && finished) ShowList();
        else ShowDetail();
    }

    private void Cancel()
    {
        if (!IsRunning || _canceling) return;
        _canceling = true;
        _tasks.Cancel(_task);
        if (Disposing || IsDisposed) return;
        UpdateActions();
        ShowDetail();
    }

    /// <summary>Cancels a running download and waits until its files are finished.</summary>
    internal Task StopAsync()
    {
        Cancel();
        return _work;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { _timer.Dispose(); _menu.Dispose(); }
        base.Dispose(disposing);
    }
}
