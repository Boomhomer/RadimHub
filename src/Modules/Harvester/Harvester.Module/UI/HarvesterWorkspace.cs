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
        public Pick? Pick; // downloaded pictures waiting for the choice
        public string LoadText = "";
        public ProductState? Loading; // the same states while the pictures for the choice are coming
        public void Set(HarvestProduct value) { Product = value; Check = ProductList.Check(value, Detection); Pick = null; }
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

    private static readonly Filter[] PickFilters =
    [
        new("All", "Vše", _ => true), new("Open", "K prohlédnutí", row => row.Pick is { Seen: false, Pictures.Count: > 0 }), new("Seen", "Prohlédnuto", row => row.Pick is { Seen: true, Pictures.Count: > 0 }),
        new("Broken", "Chyby", row => row.Pick is { } pick && (pick.Result.Repeat || !pick.Files.Any())), new("Loading", "Načítá se", row => row.Loading != null)
    ];

    /// <summary>The second, third and fourth step; the first one is the empty list.</summary>
    private enum View { Check, Pick, Results }

    private readonly HarvesterServices _services;
    private readonly ITaskService _tasks;
    private HarvesterLook _look = new(true);
    private List<Row> _list = [];
    private List<Row>? _undo;
    private Row[] _shown = [];
    private string? _output, _lastFolder;
    private View _view;
    private PickStore? _picks;
    private bool _unsavedPicks;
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
    private readonly StepItem[] _steps = [new() { Name = "HarvesterStep1", Text = "1 Vložit" }, new() { Name = "HarvesterStep2", Text = "2 Zkontrolovat" }, new() { Name = "HarvesterStep3", Text = "3 Vybrat" }, new() { Name = "HarvesterStep4", Text = "4 Hotovo" }];
    private readonly FluentButton _primary = new() { Name = "HarvesterPrimary", Primary = true }, _cancel = new() { Name = "HarvesterCancel", Text = "Zrušit" };
    private readonly QuietButton _quiet = new() { Name = "HarvesterQuiet" }, _clear = new() { Name = "HarvesterClear", Text = "Vyprázdnit" }, _direct = new() { Name = "HarvesterDirect", Text = "Stáhnout bez výběru" };
    private readonly HarvestBar _bar = new();
    private readonly ProductTable _table;
    private readonly DetailStrip _detail = new();
    private readonly PickPanel _pick = new() { Visible = false };
    private readonly PictureView _large;
    private readonly ContextMenuStrip _pictureMenu = new();
    private readonly System.Windows.Forms.Timer _pickTimer = new() { Interval = 600 };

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
        _main.Controls.AddRange([.. _steps, _clear, _direct, _quiet, _primary, _cancel, _bar, _table, _pick, _detail]);
        _large = new PictureView(_pick.Grid);
        _primary.Font = new Font("Segoe UI", 10.5f, FontStyle.Bold);
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
        root.ColumnStyles.Add(new(SizeType.Absolute, ModuleLayoutTokens.SidebarWidth));
        root.ColumnStyles.Add(new(SizeType.Percent, 100));
        root.RowStyles.Add(new(SizeType.Percent, 100));
        root.Controls.Add(_sidebar, 0, 0);
        root.Controls.Add(_main, 1, 0);
        Controls.Add(root);
        Controls.Add(_large);
        _large.BringToFront();

        _menu.Items.AddRange([_where, new ToolStripMenuItem("Změnit výstupní složku…", null, (_, _) => PickOutput()), new ToolStripMenuItem("Použít výchozí složku", null, (_, _) => SetOutput(null)), new ToolStripSeparator(), _check]);
        _check.Click += (_, _) => { using var dialog = SiteCheck(); dialog.ShowDialog(FindForm()); };
        _settings.Click += (_, _) => { _where.Text = "Ukládá se do: " + OutputFolder.Replace("&", "&&"); _check.Enabled = !IsRunning; _menu.Show(_settings, new Point(0, 0), ToolStripDropDownDirection.AboveRight); };
        foreach (var item in _filters) item.Click += (_, _) => SetFilter((string)item.Tag!);
        _steps[0].Click += (_, _) => PasteClipboard();
        _steps[1].Click += (_, _) => ShowStep(View.Check);
        _steps[2].Click += (_, _) => ShowStep(View.Pick);
        _steps[3].Click += (_, _) => ShowStep(View.Results);
        _direct.Click += (_, _) => _ = DownloadAsync(ToDownload);
        _pick.Grid.Toggle += Toggle;
        _pick.Grid.Open += OpenLarge;
        _pick.Grid.Menu += ShowPictureMenu;
        _pick.All.Click += (_, _) => Change(pick => pick.ChooseAll(true));
        _pick.None.Click += (_, _) => Change(pick => pick.ChooseAll(false));
        _pick.Web.Click += (_, _) => { if (Current is { } row) OpenLink(row.Product); };
        _pick.Next.Click += (_, _) => GoNext(1);
        _large.Toggle += Toggle;
        _large.MakeMain += index => Change(pick => pick.AsMain(index));
        _pickTimer.Tick += (_, _) => WritePicks();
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
        // Without enough room beside the steps the minor actions go below them, in a narrow window all of them.
        Control[] major = [.. new Control[] { _primary, _cancel }.Where(button => button.Visible)], minor = [.. new Control[] { _quiet, _direct, _clear }.Where(button => button.Visible)];
        int Wide(Control button) => TextRenderer.MeasureText(button.Text, button.Font).Width + Px(button == _primary ? 40 : 26);
        int Row(IEnumerable<Control> buttons) => buttons.Sum(button => Wide(button) + Px(8));
        int free = right - x;
        Control[] beside = free >= Row(major.Concat(minor)) ? [.. major, .. minor] : free >= Row(major) ? major : [], below = [.. major.Concat(minor).Except(beside)];
        Line(beside);
        y += Px(44);
        if (below.Length > 0)
        {
            y += Px(6);
            Line(below);
            y += Px(below.Contains(_primary) ? 44 : 36);
        }
        y += Px(16);
        if (_bar.Visible) { _bar.SetBounds(left, y, right - left, Px(7)); y += Px(7 + 14); }
        int strip = _detail.HeightFor(right - left), bottom = _main.ClientSize.Height - Px(20);
        _detail.SetBounds(left, bottom - strip, right - left, strip);
        int room = Math.Max(Px(80), bottom - (_detail.Visible ? strip + Px(14) : 0) - y);
        int list = _view == View.Pick ? Math.Clamp((right - left) * 34 / 100, Px(196), Px(340)) : right - left;
        if (_view == View.Pick) SetPickColumns(list >= Px(290));
        _table.SetBounds(left, y, list, room);
        _pick.SetBounds(left + list + Px(14), y, Math.Max(1, right - left - list - Px(14)), room);

        void Line(Control[] buttons)
        {
            int end = right, line = Px(buttons.Contains(_primary) || buttons == beside ? 44 : 36);
            foreach (var button in buttons)
            {
                int width = Wide(button), height = Px(button == _primary ? 44 : 36);
                button.SetBounds(end - width, y + (line - height) / 2, width, height);
                end -= width + Px(8);
            }
        }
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
        foreach (var button in new FluentButton[] { _primary, _cancel, _quiet, _direct, _clear }) look.Apply(button);
        _bar.ApplyTheme(look);
        _table.ApplyTheme(look);
        _detail.ApplyTheme(look);
        _pick.ApplyTheme(look);
        _large.ApplyTheme(look);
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
    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        // The list was filled before it had a window and such a list keeps no selection.
        if (_view == View.Pick && Current == null && _shown.Length > 0) Select(0);
        FocusOpened();
    }
    private void FocusOpened() { if (Visible && IsHandleCreated) BeginInvoke(() => { if (Visible && !ContainsFocus) TakeFocus(); }); }

    private void TakeFocus()
    {
        if (_large.Visible) { _large.Select(); return; }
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
            _view = _list.Any(row => row.State != null) ? View.Results : View.Check;
        }
        catch (Exception error) when (IsDataError(error)) { _unreadable = true; problem = "Uložený seznam nelze načíst a nové změny se neuloží. " + error.Message; }
        if (!_unreadable)
            try
            {
                _picks = _services.Picks();
                var unfinished = _picks.Read().ToLookup(pick => pick.Code, StringComparer.OrdinalIgnoreCase);
                foreach (var row in _list.Where(row => row.Check.Downloads)) row.Pick = unfinished[row.Product.Code].FirstOrDefault(pick => pick.Result.Links.All(link => link.Link.Length == 0 || row.Product.Links.Contains(link.Link)));
                _picks.Clean(AllPicks);
                if (_list.Any(row => row.Pick != null)) _view = View.Pick;
            }
            catch (Exception error) when (IsDataError(error)) { problem = "Rozdělaný výběr fotek nejde načíst, načti fotky znovu. " + error.Message; }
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
        if (_large.Visible) return base.ProcessCmdKey(ref msg, keyData);
        switch (keyData)
        {
            case Keys.Control | Keys.Down when _view == View.Pick: GoNext(1); return true;
            case Keys.Control | Keys.Up when _view == View.Pick: GoNext(-1); return true;
            case Keys.Control | Keys.V or Keys.Shift | Keys.Insert: PasteClipboard(); return true;
            case Keys.Control | Keys.C when _table.List.Focused: CopyRows(Selected); return true;
            case Keys.Delete when _table.List.Focused && _view == View.Check && !IsRunning: Remove(Selected); return true;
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
        (_undo, _view, _filter) = (null, View.Check, "All");
        PicksChanged();
        string note = $"Přidáno: {Czech.Products(added)}." + (without > 0 ? $" Vynechané řádky bez SORT_KOD: {without}." : "");
        ShowList(Save() ?? note);
    }

    private void Clear()
    {
        if (IsRunning || _list.Count == 0) return;
        (_undo, _list, _view, _filter) = (_list, [], View.Check, "All");
        PicksChanged();
        ShowList(Save());
    }

    private void Remove(Row[] rows)
    {
        if (rows.Length == 0) return;
        _list = [.. _list.Except(rows)];
        PicksChanged();
        ShowList(Save() ?? $"Odebráno: {Czech.Products(rows.Length)}.");
    }

    private void Choose(Row row, string choice)
    {
        int at = Array.IndexOf(_shown, row);
        row.Set(row.Product with { Choice = choice });
        PicksChanged();
        string? problem = Save();
        ShowList(problem);
        if (_shown.Length > 0 && problem == null) Select(Math.Min(at, _shown.Length - 1));
    }

    private void Select(int index)
    {
        _selecting = true;
        _table.List.SelectedIndices.Clear();
        _table.List.SelectedIndices.Add(index);
        _table.List.EnsureVisible(index);
        _selecting = false;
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

    private IEnumerable<Row> Scope => _view switch { View.Results => _list.Where(row => row.State != null), View.Pick => _list.Where(row => row.Pick != null || row.Loading != null), _ => _list };
    private Row[] ToDownload => [.. _list.Where(row => row.Check.Downloads)];
    private Row[] ToRepeat => [.. _list.Where(row => row.Result is { Repeat: true } && row.State != null && row.Check.Downloads)];
    /// <summary>Products saved from the choice return to it.</summary>
    private bool RepeatsChoice => ToRepeat.Any(row => row.Result is { Picked: true });

    /// <summary>Products whose pictures are not ready for the choice yet.</summary>
    private Row[] ToLoad => [.. _list.Where(row => row.Check.Downloads && row.Pick == null)];
    private Row[] ToReload => [.. _list.Where(row => row.Check.Downloads && row.Pick is { Result.Repeat: true })];

    private void ShowStep(View view)
    {
        if (IsRunning || view == _view || view == View.Results && _list.All(row => row.State == null) || view == View.Pick && _list.All(row => row.Pick == null)) return;
        LeaveProduct();
        (_view, _filter) = (view, "All");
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
        if (_view == View.Check) return CheckCells(row);
        if (_view == View.Pick) return PickCells(row);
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
        var chosen = _view == View.Pick ? Current : null;
        var filters = Filters;
        var filter = filters.First(item => item.Name == _filter);
        var scope = Scope.ToArray();
        _shown = [.. scope.Where(filter.Match)];
        _nav.SuspendLayout();
        for (int i = filters.Length; i < _filters.Length; i++) (_filters[i].Name, _filters[i].Visible) = ("HarvesterFilter" + i, false);
        for (int i = 0; i < filters.Length; i++)
        {
            var item = _filters[i];
            (item.Name, item.Tag, item.Text) = ("HarvesterFilter" + filters[i].Name, filters[i].Name, filters[i].Text);
            item.Count = scope.Count(filters[i].Match);
            item.IsSelected = filters[i] == filter;
            // These two do not occur in the usual work, so they show only when they have something.
            item.Visible = _list.Count > 0 && (item.Count > 0 || filters[i] == filter || filters[i].Name is not ("Unsupported" or "Canceled" or "Running" or "Loading"));
        }
        _nav.ResumeLayout();
        _pick.Visible = _view == View.Pick;
        if (_view == View.Pick) SetPickColumns(_table.Width >= _main.LogicalToDeviceUnits(290));
        else if (_view == View.Results) _table.SetColumns(("SORT_KOD", 18), ("EPREL", 15), ("Odkazy", 13), ("Stav", 17), ("Výsledek", 37));
        else _table.SetColumns(("SORT_KOD", 17), ("EPREL", 19), ("První odkaz", 24), ("Kontrola", 40));
        _selecting = true;
        _table.Show(_shown.Length, _list.Count == 0 ? "Zkopíruj v Excelu řádky se sloupci SORT_KOD, EPREL a URL\na vlož je sem klávesami Ctrl+V." : "V tomto filtru nic není.");
        UpdateActions();
        if (_view == View.Pick && _shown.Length > 0)
        {
            int at = Math.Max(0, Array.IndexOf(_shown, chosen));
            _table.List.SelectedIndices.Add(at);
            _table.List.EnsureVisible(at);
        }
        _selecting = false;
        ShowDetail(note);
    }

    private Filter[] Filters => _view switch { View.Results => ResultFilters, View.Pick => PickFilters, _ => CheckFilters };

    private void UpdateActions()
    {
        bool running = IsRunning, any = _list.Count > 0;
        for (int i = 0; i < _steps.Length; i++) _steps[i].Current = i == (!any ? 0 : 1 + (int)_view);
        _steps[0].Enabled = !running;
        _steps[1].Enabled = any && !running;
        _steps[2].Enabled = running ? _view == View.Pick : _list.Any(row => row.Pick != null);
        _steps[3].Enabled = running ? _view == View.Results : _list.Any(row => row.State != null);
        var ready = ToDownload;
        var repeat = ToRepeat;
        var load = ToLoad;
        var reload = _view == View.Pick ? ToReload : [];
        int save = _list.Count(row => row.Pick is { HasFiles: true });
        if (!any) Primary("Vložit tabulku", PasteClipboard);
        else if (_view == View.Check && load.Length == 0 && ready.Length > 0) Primary("Pokračovat ve výběru", () => ShowStep(View.Pick));
        else if (_view == View.Check) Primary(ready.Length == 0 ? "Není co stáhnout" : $"Načíst fotky ({load.Length})", () => _ = LoadAsync(ToLoad), ready.Length > 0);
        else if (_view == View.Pick) Primary(save == 0 ? "Není co uložit" : "Uložit " + Czech.Products(save), () => _ = SaveAsync(), save > 0);
        else if (repeat.Length > 0) Primary("Zkusit znovu " + Czech.Products(repeat.Length), Repeat);
        else Primary("Otevřít složku", OpenFolder, _lastFolder != null);
        _primary.Visible = !running;
        _cancel.Visible = running;
        _cancel.Enabled = !_canceling;
        (_quiet.Text, _quiet.Tag) = _view switch
        {
            View.Results => ("Otevřít složku", (Action)OpenFolder), View.Pick => ("Zkusit znovu " + Czech.Products(reload.Length), () => _ = LoadAsync(ToReload)), _ => ("Vložit další", PasteClipboard)
        };
        _quiet.Visible = any && !running && (_view == View.Check || _view == View.Pick && reload.Length > 0 || _view == View.Results && repeat.Length > 0 && _lastFolder != null);
        _clear.Visible = any && !running && _view == View.Check;
        // With a choice in progress everything is saved from there.
        _direct.Visible = _clear.Visible && ready.Length > 0 && load.Length == ready.Length;
        _bar.Visible = running;
        _main.PerformLayout();

        void Primary(string text, Action action, bool enabled = true) => (_primary.Text, _primary.Tag, _primary.Enabled) = (text, action, enabled);
    }

    private bool _selecting; // the selection is being moved and passes through an empty one
    private void ShowDetail() { if (!_selecting) ShowDetail(null); }

    private void ShowDetail(string? note)
    {
        if (_view == View.Pick) { ShowPick(note); return; }
        if (!_detail.Visible) { _detail.Visible = true; _main.PerformLayout(); }
        var selected = Selected;
        if (note != null || selected.Length == 0)
        {
            if (note == null && _undo != null && _list.Count == 0) { _detail.Show("", "Seznam je prázdný.", ("HarvesterUndo", "Vrátit seznam", Undo)); return; }
            string text = note ?? (IsRunning ? RunText : _view == View.Results ? Summary() : _list.Count == 0 ? "" : "Vyber produkt a uvidíš podrobnosti.");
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
        if (_view == View.Results)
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

    private (string, string, Action)[] Removal(Row[] rows) => _view != View.Check || IsRunning ? [] : [("HarvesterRemove", "Odebrat", () => Remove(rows))];

    private void Undo()
    {
        if (_undo == null) return;
        (_list, _undo) = (_undo, null);
        PicksChanged();
        ShowList(Save());
    }

    private string Summary()
    {
        int done = _list.Count(row => row.State == ProductState.Done), all = _list.Count(row => row.State != null), open = ToRepeat.Length;
        return $"Hotovo {done} z {all}." + (open > 0 ? $" Nedokončené produkty ({open}) " + (RepeatsChoice ? "se při opakování načtou znovu do výběru." : "se při opakování stáhnou celé znovu do nové složky.") : "");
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

    // ---- Choice ------------------------------------------------------------------------------------------------------

    private IEnumerable<Pick> AllPicks => _list.Select(row => row.Pick).OfType<Pick>();
    /// <summary>The product whose pictures are shown.</summary>
    private Row? Current => _view == View.Pick && Selected is [var row, ..] ? row : null;
    private Row? _seen; // the product shown last; it counts as seen once the user leaves it

    private void SetPickColumns(bool wide)
    {
        if (wide) _table.SetColumns(("SORT_KOD", 32), ("Vybráno", 25), ("Stav", 43));
        else _table.SetColumns(("SORT_KOD", 55), ("Vybráno", 45));
    }

    private static ProductTable.Cell[] PickCells(Row row)
    {
        if (row.Loading is { } loading) return [new(row.Product.Code), new(loading == ProductState.Waiting ? "čeká" : "…", Tone.Muted), loading == ProductState.Waiting ? new("Čeká", Tone.Muted) : new("Načítá se", Tone.Active)];
        if (row.Pick is not { } pick) return [new(row.Product.Code)];
        var (state, tone) = pick.Pictures.Count == 0 ? pick.Files.Any() ? ("Jen EPREL", Tone.Normal) : (pick.Result.Text, pick.Result.State == ProductState.Canceled ? Tone.Muted : Tone.Bad)
            : pick.Result.Repeat ? ("Neúplné", Tone.Warning) : pick.Seen ? ("Prohlédnuto", Tone.Good) : Detected(pick) ? ("Zkontroluj", Tone.Warning) : ("K prohlédnutí", Tone.Normal);
        return [new(row.Product.Code), new(pick.Pictures.Count == 0 ? "–" : $"{pick.Chosen} z {pick.Pictures.Count}", pick.Seen && !pick.Result.Repeat ? Tone.Normal : tone), new(state, tone)];
    }

    private static bool Detected(Pick pick) => pick.Result.Links.Any(link => link.Detected && link.Saved > 0);

    /// <summary>A product finished loading; a repeated one keeps the choice made before.</summary>
    private void Receive(Row row, ProductResult result)
    {
        var fresh = _picks!.Take(result);
        row.Pick = row.Pick is { } old ? _picks.Renew(old, fresh) : fresh;
        row.Loading = null;
        PicksChanged();
    }

    private void ShowPick(string? note)
    {
        var row = Current;
        if (_seen != row) { LeaveProduct(); _seen = row; }
        string text = note ?? (IsRunning ? RunText : "");
        _detail.Show("", text);
        if (_detail.Visible != text.Length > 0) { _detail.Visible = text.Length > 0; _main.PerformLayout(); }
        if (_picks == null) return;
        if (row == null) { _pick.Show(_picks, "", null, "", "", "V tomto filtru nic není.", false, false); return; }
        var pick = row.Loading == null ? row.Pick : null;
        string info = pick is not { Pictures.Count: > 0 } ? "" : $"{pick.Chosen} z {Czech.Of(pick.Pictures.Count)}" + (Detected(pick) ? " · nalezeno automaticky" : "") +
            (pick.Result.Repeat ? " · " + (pick.Result.Links.FirstOrDefault(link => link.Error != null)?.Error ?? "neúplné") : "");
        string documents = pick == null || row.Product.Eprel is not { } eprel ? "" : $"EPREL {eprel}: " + (pick.Label, pick.Sheet) switch
        {
            (null, null) => "štítek ani infolist se nestáhly", (null, _) => "jen infolist, štítek se nestáhl", (_, null) => "jen štítek, infolist se nestáhl", _ => "štítek a infolist se uloží"
        };
        string empty = pick != null ? pick.Result.Text : row.Loading == ProductState.Waiting ? "Čeká na načtení" : "Načítá se… " + row.LoadText;
        _pick.Show(_picks, row.Product.Code, pick, info, documents, empty, row.Product.Links.Any(link => ProductList.Kind(link) != LinkKind.Invalid), Array.IndexOf(_shown, row) < _shown.Length - 1);
    }

    private void LeaveProduct()
    {
        if (_seen is not { Pick: { Seen: false, Pictures.Count: > 0 } pick, Loading: null } row) { _seen = null; return; }
        row.Pick = pick with { Seen = true };
        _seen = null;
        PicksChanged();
        ShowCounts(row);
    }

    /// <summary>The row stays in its filter until the filter is chosen again, so the list does not jump under the hand.</summary>
    private void ShowCounts(Row row)
    {
        if (_view != View.Pick) return;
        if (Array.IndexOf(_shown, row) is var at and >= 0) _table.Update(at);
        var scope = Scope.ToArray();
        for (int i = 0; i < PickFilters.Length; i++) _filters[i].Count = scope.Count(PickFilters[i].Match);
    }

    private void Change(Func<Pick, Pick> change)
    {
        if (Current is not { Pick: { } pick, Loading: null } row) return;
        row.Pick = change(pick);
        PicksChanged();
        ShowCounts(row);
        UpdateActions();
        ShowPick(null);
        if (_large.Visible) _large.Show(_picks!, row.Pick, _large.Index);
    }

    private void Toggle(int index) => Change(pick => pick.Choose(index, !pick.Pictures[index].Chosen));
    private void OpenLarge(int index) { if (Current?.Pick is { } pick) _large.Show(_picks!, pick, index); }

    private void ShowPictureMenu(int index, Point at)
    {
        if (Current?.Pick is not { } pick) return;
        foreach (var old in _pictureMenu.Items.Cast<ToolStripItem>().ToArray()) old.Dispose();
        _pictureMenu.Items.Add(new ToolStripMenuItem("Nastavit jako hlavní", null, (_, _) => Change(now => now.AsMain(index))) { Enabled = pick.Numbers()[index] != 0 });
        _pictureMenu.Items.Add(new ToolStripMenuItem(pick.Pictures[index].Chosen ? "Nebrat" : "Vybrat", null, (_, _) => Toggle(index)));
        _pictureMenu.Items.Add(new ToolStripMenuItem("Velký náhled", null, (_, _) => OpenLarge(index)));
        _pictureMenu.Show(_pick.Grid, at);
    }

    private void GoNext(int step)
    {
        if (Current is not { } row || Array.IndexOf(_shown, row) + step is var at && (at < 0 || at >= _shown.Length)) return;
        Select(at);
    }

    private void PicksChanged()
    {
        _unsavedPicks = true;
        if (!_pickTimer.Enabled) _pickTimer.Start();
    }

    /// <summary>Stores the choice shortly after a change. Returns the reason when it could not be stored.</summary>
    private string? WritePicks()
    {
        _pickTimer.Stop();
        if (!_unsavedPicks || _picks == null) return null;
        _unsavedPicks = false;
        try { _picks.Write(AllPicks); return null; }
        catch (Exception error) when (IsDataError(error)) { return "Výběr fotek se nepodařilo uložit, po zavření aplikace se ztratí. " + error.Message; }
    }

    // ---- Download ----------------------------------------------------------------------------------------------------

    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 150 };
    private Collector? _run;
    private Row[] _rows = [];
    private string _title = "";
    private Guid _task;
    private Task _work = Task.CompletedTask; // ends with the download, not with the screen
    private bool _canceling;

    internal bool IsRunning => _run is not null;
    internal string DetailText => _detail.Details;
    internal string? LastFolder => _lastFolder;
    private int _finished;
    private string RunText => _canceling ? "Ruší se, dokončuje se rozdělaná část…" : $"{_title switch { "Ukládání" => "Uloženo", "Stahování" => "Staženo", _ => "Načteno" }} {_finished} z {_rows.Length} produktů";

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

    /// <summary>Starts the only work of the module; null when it cannot start. The task ends with the reason of a failure.</summary>
    private Task<string?>? Begin(string title, int count, Func<Collector, CancellationToken, Task<WorkResult>> work)
    {
        var run = new Collector(count);
        var finished = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            _task = _tasks.StartTracked(HarvesterModule.Id, $"{title} ({Czech.Products(count)})", async (token, overall) =>
            {
                run.Overall = overall;
                string? problem = null;
                WorkResult? result = null;
                try { result = await work(run, token).ConfigureAwait(false); }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException) { problem = "Výstupní složku nelze použít. " + error.Message; }
                catch (Exception error) { problem = title + " skončilo neočekávanou chybou. " + error.Message; } // the window must always leave the running state
                finished.SetResult(problem);
                return result ?? new(WorkState.Failed, problem!);
            });
        }
        catch (InvalidOperationException error) { ShowDetail(title + " nelze spustit. " + error.Message); return null; }
        _work = finished.Task;
        (_run, _canceling, _title, _finished, _bar.Value) = (run, false, title, 0, 0);
        return finished.Task;
    }

    private static WorkResult Outcome(IReadOnlyList<ProductResult> results, int count, CancellationToken token)
    {
        int done = results.Count(product => product.State == ProductState.Done);
        return new(token.IsCancellationRequested ? WorkState.Canceled : done == count ? WorkState.Completed : WorkState.Failed, $"Hotovo {done} z {count} {(count == 1 ? "produktu" : "produktů")}");
    }

    private void End()
    {
        _timer.Stop();
        ShowProgress();
        (_run, _canceling) = (null, false);
    }

    /// <summary>Downloads whole products into a new folder, so the names follow the order of the table.</summary>
    private async Task DownloadAsync(Row[] rows)
    {
        if (IsRunning || rows.Length == 0) return;
        string folder = Harvest.Folder(OutputFolder, DateTime.Now);
        HarvestProduct[] products = [.. rows.Select(row => row.Product)];
        if (Begin("Stahování", rows.Length, async (run, token) =>
        {
            Directory.CreateDirectory(folder);
            return Outcome((await _services.Runner(products, folder, run, token).ConfigureAwait(false)).Products, products.Length, token);
        }) is not { } work) return;
        var before = _list.Select(row => (row, row.State, row.Result, row.Text)).ToArray();
        foreach (var row in _list) (row.State, row.Result, row.Text) = (null, null, "");
        foreach (var row in rows) row.State = ProductState.Waiting;
        (_rows, _view, _filter) = (rows, View.Results, "All");
        ShowList();
        _timer.Start();

        string? failure = await work;
        if (IsDisposed) return;
        End();
        // Without any result the previous ones stay valid.
        bool any = rows.Any(row => row.Result != null);
        if (any) _lastFolder = folder;
        _samples = Harvest.Learn(_samples, rows.Where(row => row.Result != null).Select(row => (row.Product, row.Result!)));
        if (failure != null)
        {
            if (!any) foreach (var (row, state, result, text) in before) (row.State, row.Result, row.Text) = (state, result, text);
            else foreach (var row in rows.Where(row => row.Result == null)) Finish(row, new(row.Product.Code, ProductState.Canceled, "Nestaženo", [], false));
            _view = _list.Any(row => row.State != null) ? View.Results : View.Check;
        }
        ShowList(failure ?? Save());
        if (failure != null) Save();
    }

    private void Repeat()
    {
        var rows = ToRepeat;
        if (RepeatsChoice) _ = LoadAsync(rows);
        else _ = DownloadAsync(rows);
    }

    /// <summary>Downloads the pictures into the working folder, where the user chooses among them.</summary>
    private async Task LoadAsync(Row[] rows)
    {
        if (IsRunning || rows.Length == 0) return;
        string folder;
        try
        {
            _picks = _services.Picks();
            _picks.Clean(AllPicks);
            folder = _picks.NewFolder();
        }
        catch (Exception error) when (IsDataError(error)) { ShowDetail("Pracovní složku fotek nelze použít. " + error.Message); return; }
        LeaveProduct();
        HarvestProduct[] products = [.. rows.Select(row => row.Product)];
        if (Begin("Načítání fotek", rows.Length, async (run, token) =>
        {
            Directory.CreateDirectory(folder);
            return Outcome((await _services.Runner(products, folder, run, token).ConfigureAwait(false)).Products, products.Length, token);
        }) is not { } work) return;
        foreach (var row in rows) (row.Loading, row.LoadText) = (ProductState.Waiting, "");
        (_rows, _view, _filter) = (rows, View.Pick, "All");
        ShowList();
        _timer.Start();

        string? failure = await work;
        if (IsDisposed) return;
        End();
        foreach (var row in rows) row.Loading = null;
        _samples = Harvest.Learn(_samples, rows.Where(row => row.Pick != null).Select(row => (row.Product, row.Pick!.Result)));
        PicksChanged();
        if (_list.All(row => row.Pick == null)) _view = View.Check;
        string? problem = Save();
        ShowList(failure ?? WritePicks() ?? problem);
    }

    /// <summary>Moves the chosen pictures to the output folder. A product that could not be saved stays in the choice.</summary>
    private async Task SaveAsync()
    {
        if (IsRunning || _picks is not { } store) return;
        LeaveProduct();
        Row[] rows = [.. _list.Where(row => row.Pick != null)];
        string folder = Harvest.Folder(OutputFolder, DateTime.Now);
        var items = rows.Select(row => (row.Product, row.Pick!)).ToArray();
        if (Begin("Ukládání", rows.Length, async (run, token) =>
        {
            Directory.CreateDirectory(folder);
            return Outcome((await store.SaveAsync(items, folder, run, token).ConfigureAwait(false)).Products, items.Length, token);
        }) is not { } work) return;
        var before = _list.Select(row => (row, row.State, row.Result, row.Text)).ToArray();
        foreach (var row in _list) (row.State, row.Result, row.Text) = (null, null, "");
        foreach (var row in rows) row.State = ProductState.Waiting;
        (_rows, _view, _filter) = (rows, View.Results, "All");
        ShowList();
        _timer.Start();

        string? failure = await work;
        if (IsDisposed) return;
        End();
        foreach (var row in rows.Where(row => row.Result != null)) row.Pick = null;
        var left = rows.Where(row => row.Pick != null).ToArray();
        string? reason = left.Select(row => row.Text).FirstOrDefault(text => text.Length > 0 && text != "ukládá se");
        foreach (var row in left) (row.State, row.Text) = (null, "");
        if (left.Length < rows.Length) _lastFolder = folder;
        else foreach (var (row, state, result, text) in before) (row.State, row.Result, row.Text) = (state, result, text);
        if (left.Length > 0) _view = View.Pick;
        PicksChanged();
        string? problem = WritePicks();
        if (problem == null) store.Clean(AllPicks);
        string? note = failure ?? (left.Length == 0 ? null : $"Neuloženo: {Czech.Products(left.Length)}." + (reason == null ? "" : " " + reason));
        string? list = Save();
        ShowList(note ?? list ?? problem);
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
            if (update.Result != null) _finished++;
            if (_view == View.Pick)
            {
                if (update.Result is { } loaded) { Receive(row, loaded); finished = true; }
                else (row.Loading, row.LoadText) = (update.State, update.Text);
            }
            else if (update.Result is { } result) { Finish(row, result); finished = true; }
            else if (row.Result == null) (row.State, row.Text) = (update.State, update.Text);
            if (_filter == "All") _table.Update(Array.IndexOf(_shown, row));
        }
        _bar.Value = run.Value;
        var scope = Scope.ToArray();
        var filters = Filters;
        for (int i = 0; i < filters.Length; i++)
        {
            int count = scope.Count(filters[i].Match);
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
        WritePicks();
        return _work;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { WritePicks(); _timer.Dispose(); _pickTimer.Dispose(); _menu.Dispose(); _pictureMenu.Dispose(); }
        base.Dispose(disposing);
    }
}
