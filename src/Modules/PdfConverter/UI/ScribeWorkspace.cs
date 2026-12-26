using System.ComponentModel;
using RadimHub.Contracts;
using RadimHub.Controls;
using RadimHub.Modules.PdfConverter.Data;
using RadimHub.PdfProcessing;
using RadimHub.Profiles;

namespace RadimHub.Modules.PdfConverter.UI;

/// <summary>The window of Scribe: the profile in the sidebar, the PDF files, the output and the progress on the main area.</summary>
internal sealed partial class ScribeWorkspace : UserControl
{
    private const string NextToFirst = "vedle prvního PDF";

    private readonly ScribeServices _services;
    private readonly ITaskService _tasks;
    private readonly List<PdfItem> _items = [];
    private ScribeLook _look = new(true);

    // Sidebar
    private readonly ModuleSidebar _sidebar;
    private readonly ModuleSidebarStack _stack = new();
    private readonly FluentComboBox _profile = new() { Name = "ScribeProfile", AccessibleName = "Profil", DropDownStyle = ComboBoxStyle.DropDownList, Margin = new(0, 0, 0, 14) };
    private readonly FluentTextBox _dpi = Field("ScribeDpi", "Rozlišení (DPI)");
    private readonly FluentTextBox _quality = Field("ScribeQuality", "Kvalita JPEG");
    private readonly Label _dpiError = Note($"Zadejte {PdfLimits.MinDpi} až {PdfLimits.MaxDpi}."), _qualityError = Note("Zadejte 1 až 100.");
    private readonly FluentButton _saveChanges = new() { Name = "ScribeSaveChanges", Text = "Uložit změny profilu", Height = 36, Margin = new(0, 0, 0, 14), Visible = false };
    private readonly FluentButton _saveAs = new() { Name = "ScribeSaveAs", Text = "Uložit jako profil…" };
    private readonly List<Label> _captions = [];
    private Guid? _selected; // null is the built-in profile
    private ScribeProfile _saved = ScribeProfile.BuiltIn;
    private bool _profilesLoaded, _syncing;

    // Main area
    private readonly MainArea _main;
    private readonly WorkspaceBackdrop _backdrop;
    private readonly Label _title = Line("ScribeTitle", "Soubory PDF");
    private readonly FluentButton _add = new() { Name = "ScribeAdd", Text = "Přidat ▾", AccessibleName = "Přidat soubory nebo složku" };
    private readonly FluentButton _convert = new() { Name = "ScribeConvert", Text = "Převést", Primary = true };
    private readonly FluentButton _cancel = new() { Name = "ScribeCancel", Text = "Zrušit" };
    private readonly FluentButton _open = new() { Name = "ScribeOpen", Text = "Otevřít výstup" };
    private readonly FluentButton _clear = new() { Name = "ScribeClear", Text = "Vyprázdnit" };
    private readonly Label _outputCaption = Line("ScribeOutputCaption", "Výstup:"), _output = Line("ScribeOutput", "");
    private readonly FluentButton _change = new() { Name = "ScribeChange", Text = "Změnit…", AccessibleName = "Změnit výstupní složku" };
    private readonly PdfTable _table = new();
    private readonly ScribeProgress _progress = new() { Visible = false };
    private readonly Label _status = Line("ScribeStatus", "");
    private readonly ToolTip _tips = new(); // the own tip of a label does not show for a text on two lines
    private readonly ContextMenuStrip _addMenu = new(), _changeMenu = new();
    private readonly ToolStripMenuItem _nextToFirst, _chosen;
    private string? _outputDirectory; // null: next to the first PDF
    private string? _lastFolder;      // the folder of the last batch
    private bool _showLastFolder, _statusIsError, _inspecting;

    public ScribeWorkspace(ScribeServices services, ITaskService tasks)
    {
        _services = services;
        _tasks = tasks;
        SuspendLayout();
        Name = "ScribeWorkspace";
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = new Font("Segoe UI", 9.5f);
        AllowDrop = true;

        var names = Caption("stitek.jpg, stitek_2.jpg, …");
        names.Name = "ScribeNames";
        _stack.Controls.AddRange([Caption("Profil"), _profile, _saveChanges, Caption("Rozlišení (DPI)"), _dpi, _dpiError,
            Caption("Kvalita JPEG"), _quality, _qualityError, Caption("Názvy"), names]);
        _sidebar = new ModuleSidebar(new ModuleBrandHeader(ScribeModule.Id, "Scribe", "PDF na obrázky"), _stack, _saveAs);

        _title.Font = new Font("Segoe UI", 14f, FontStyle.Bold);
        _convert.Font = new Font(Font, FontStyle.Bold);
        _main = new MainArea(ArrangeMain) { Dock = DockStyle.Fill, Margin = Padding.Empty };
        _main.Controls.AddRange([_title, _add, _convert, _cancel, _open, _clear, _outputCaption, _output, _change, _table, _progress, _status]);
        _backdrop = new WorkspaceBackdrop(_main, ScribeModule.Id);

        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
        root.ColumnStyles.Add(new(SizeType.Absolute, ModuleLayoutTokens.SidebarWidth));
        root.ColumnStyles.Add(new(SizeType.Percent, 100));
        root.RowStyles.Add(new(SizeType.Percent, 100));
        root.Controls.Add(_sidebar, 0, 0);
        root.Controls.Add(_main, 1, 0);
        Controls.Add(root);

        _addMenu.Items.Add("Soubory PDF…", null, (_, _) => PickFiles());
        _addMenu.Items.Add("Složku…", null, (_, _) => PickFolder());
        _chosen = (ToolStripMenuItem)_changeMenu.Items.Add("Vybrat složku…", null, (_, _) => PickOutput());
        _nextToFirst = (ToolStripMenuItem)_changeMenu.Items.Add("Vedle prvního PDF", null, (_, _) => SetOutput(null));
        _add.Click += (_, _) => _addMenu.Show(_add, new Point(0, _add.Height));
        _change.Click += (_, _) => _changeMenu.Show(_change, new Point(_change.Width, _change.Height), ToolStripDropDownDirection.BelowLeft);
        _convert.Click += (_, _) => _ = ConvertAsync();
        _cancel.Click += (_, _) => CancelBatch();
        _open.Click += (_, _) => _ = OpenOutputAsync();
        _clear.Click += (_, _) => Remove([.. _items]);
        _table.List.KeyDown += OnListKeyDown;
        foreach (var label in (Label[])[_output, _status]) label.TextChanged += (_, _) => _tips.SetToolTip(label, label.Text);
        _profile.SelectedIndexChanged += (_, _) => { if (!_syncing) SelectProfile(((ProfileChoice)_profile.SelectedItem!).Id); };
        _dpi.TextChanged += (_, _) => FieldsChanged();
        _quality.TextChanged += (_, _) => FieldsChanged();
        _saveChanges.Click += (_, _) => SaveChanges();
        _saveAs.Click += (_, _) => SaveAs();
        _timer.Tick += (_, _) => ShowProgress();

        ApplyTheme(true);
        LoadSettings();
        LoadProfiles();
        _table.SetItems(_items);
        UpdateState();
        ResumeLayout(true);
    }

    private static FluentTextBox Field(string name, string caption) => new() { Name = name, AccessibleName = caption, MaxLength = 5, Margin = new(0, 0, 0, 14) };
    private static Label Note(string text) => new() { Text = text, Height = 22, Margin = new(0, -10, 0, 8), UseMnemonic = false, Visible = false };
    private static Label Line(string name, string text) => new() { Name = name, Text = text, UseMnemonic = false, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft };
    private Label Caption(string text)
    {
        var label = new Label { Text = text, Height = 22, Margin = Padding.Empty, UseMnemonic = false, AutoEllipsis = true };
        _captions.Add(label);
        return label;
    }

    /// <summary>The surface of the main area; its owner places the controls, so the table can end below its last row.</summary>
    private sealed class MainArea(Action arrange) : Panel
    {
        protected override void OnCreateControl() { DoubleBuffered = true; base.OnCreateControl(); }
        protected override void OnLayout(LayoutEventArgs e) { arrange(); base.OnLayout(e); }
    }

    private void ArrangeMain()
    {
        if (_main is null) return; // the base constructor may lay out before the fields are set
        int Px(int value) => _main.LogicalToDeviceUnits(value);
        int left = Px(26), width = _main.ClientSize.Width - 2 * left, y = Px(18), row = Px(ControlTokens.Height);
        if (width < Px(100)) return;
        _title.SetBounds(left - Px(3), y, width, Px(32));
        y += Px(40);
        int x = left;
        foreach (var button in (FluentButton[])[_add, _convert, _cancel, _open, _clear])
        {
            int size = TextRenderer.MeasureText(button.Text, button.Font).Width + Px(28);
            button.SetBounds(x, y, size, row);
            x += size + Px(8);
        }
        y += row + Px(14);
        int change = TextRenderer.MeasureText(_change.Text, _change.Font).Width + Px(28);
        int caption = TextRenderer.MeasureText(_outputCaption.Text, Font).Width + Px(2);
        _outputCaption.SetBounds(left - Px(3), y, caption, row);
        _output.SetBounds(left - Px(3) + caption, y, width - caption - change - Px(8), row);
        _change.SetBounds(left + width - change, y, change, row);
        y += row + Px(14);
        int below = Px(14 + 7 + 8 + 42 + 10);
        int height = _table.FitHeight(Math.Max(Px(110), _main.ClientSize.Height - y - below));
        _table.SetBounds(left, y, width, height);
        y += height + Px(14);
        _progress.SetBounds(left, y, width, Px(7));
        if (_progress.Visible) y += Px(7 + 8);
        _status.SetBounds(left - Px(3), y, width, Px(42));
    }

    public void ApplyTheme(bool dark)
    {
        var look = _look = new ScribeLook(dark);
        var tokens = look.Tokens;
        BackColor = tokens.Canvas;
        ForeColor = tokens.Text;
        _sidebar.ApplyTheme(dark);
        var side = ControlTokens.For(dark); // the shared sidebar keeps its panel colour in every mode
        _stack.BackColor = side.Panel;
        foreach (var label in _captions) label.ForeColor = side.Muted;
        _dpiError.ForeColor = _qualityError.ForeColor = side.Error;
        foreach (var box in (FluentTextBox[])[_dpi, _quality]) look.Apply(box);
        _profile.Accent = look.Accent;
        _profile.BackColor = tokens.Raised;
        _profile.ForeColor = tokens.Text;
        foreach (var button in (FluentButton[])[_add, _convert, _cancel, _open, _clear, _change, _saveAs, _saveChanges]) look.Apply(button);
        foreach (var menu in (ContextMenuStrip[])[_addMenu, _changeMenu]) look.Apply(menu);
        _main.BackColor = tokens.Canvas;
        _title.ForeColor = _output.ForeColor = tokens.Text;
        _outputCaption.ForeColor = tokens.Muted;
        _status.ForeColor = _statusIsError ? tokens.Error : tokens.Muted;
        _table.ApplyTheme(look);
        _progress.ApplyTheme(look);
        _backdrop.ApplyTheme(dark);
        Invalidate(true);
    }

    // ---- Profiles ----------------------------------------------------------------------------------------------------

    private sealed record ProfileChoice(Guid? Id, string Name) { public override string ToString() => Name; }

    private static bool IsDataError(Exception error) =>
        error is IOException or UnauthorizedAccessException or InvalidDataException or InvalidOperationException or KeyNotFoundException;

    /// <summary>Reads the profiles again; profiles can change in Settings. Values edited here stay.</summary>
    private void LoadProfiles()
    {
        bool dirty = _profilesLoaded && Values() != _saved;
        List<ProfileChoice> choices = [new(null, ScribeProfile.BuiltInName)];
        Guid? selected = null;
        var saved = ScribeProfile.BuiltIn;
        try
        {
            _services.Profiles.Reload();
            var library = _services.Profiles.Inspect();
            choices.AddRange(library.Profiles.Select(p => new ProfileChoice(p.Id, p.Name)));
            Guid? wanted = _profilesLoaded ? _selected : library.PreferredId;
            if (library.Profiles.Any(p => p.Id == wanted))
            {
                selected = wanted;
                saved = _services.Profiles.BeginDraft(wanted!.Value).Value;
            }
            _profilesLoaded = true;
        }
        catch (Exception error) when (IsDataError(error)) { ShowStatus("Vlastní profily nelze načíst. " + error.Message, true); }
        _selected = selected;
        _saved = saved;
        _syncing = true;
        _profile.BeginUpdate();
        _profile.Items.Clear();
        _profile.Items.AddRange([.. choices]);
        _profile.SelectedIndex = choices.FindIndex(c => c.Id == selected);
        _profile.EndUpdate();
        _syncing = false;
        if (!dirty) ShowValues(saved); else UpdateState();
    }

    private void SelectProfile(Guid? id)
    {
        try
        {
            _saved = id is { } own ? _services.Profiles.BeginDraft(own).Value : ScribeProfile.BuiltIn;
            _selected = id;
            ShowValues(_saved);
            _services.Profiles.SetLastActive(id);
        }
        catch (Exception error) when (IsDataError(error)) { ShowStatus("Výběr profilu se nepodařilo uložit. " + error.Message, true); }
    }

    private void ShowValues(ScribeProfile profile)
    {
        _syncing = true;
        _dpi.Text = profile.Dpi.ToString();
        _quality.Text = profile.Quality.ToString();
        _syncing = false;
        UpdateState();
    }

    private void FieldsChanged() { if (!_syncing) UpdateState(); }

    private static int? Number(string text, int min, int max) => int.TryParse(text.Trim(), out int value) && value >= min && value <= max ? value : null;

    /// <summary>The entered values, or null when one of them is not valid.</summary>
    private ScribeProfile? Values() => Number(_dpi.Text, PdfLimits.MinDpi, PdfLimits.MaxDpi) is { } dpi && Number(_quality.Text, 1, 100) is { } quality
        ? new(dpi, quality) : null;

    /// <summary>The name of the used settings for the log; edited values are not the profile any more.</summary>
    private string ProfileText(ScribeProfile values) =>
        $"{(_profile.SelectedItem as ProfileChoice)?.Name}{(values == _saved ? "" : " (upraveno)")} · {values.Dpi} DPI · kvalita {values.Quality}";

    private void SaveChanges()
    {
        if (_selected is not { } id || Values() is not { } values) return;
        try
        {
            var draft = _services.Profiles.BeginDraft(id);
            draft.Value = values;
            draft.Save();
            _saved = values;
            ShowStatus("Profil uložen.");
        }
        catch (Exception error) when (IsDataError(error)) { ShowStatus("Profil se nepodařilo uložit. " + error.Message, true); }
        UpdateState();
    }

    private void SaveAs()
    {
        if (Values() is not { } values) return;
        using var dialog = new ProfileNameDialog(_look, values.Describe(), name => SaveProfile(name, values));
        dialog.ShowDialog(FindForm());
    }

    /// <summary>Creates and selects an own profile; returns the reason when it cannot be saved.</summary>
    internal string? SaveProfile(string name, ScribeProfile values)
    {
        if (name.Trim().Equals(ScribeProfile.BuiltInName, StringComparison.OrdinalIgnoreCase)) return "Tento název má vestavěný profil.";
        try
        {
            _selected = _services.Profiles.Create(name, values).Id;
            _services.Profiles.SetLastActive(_selected);
        }
        catch (Exception error) when (IsDataError(error)) { return error.Message; }
        ShowValues(values);
        LoadProfiles();
        ShowStatus("Profil uložen.");
        return null;
    }

    // ---- Files and output --------------------------------------------------------------------------------------------

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<string, int> CountPages { get; set; } = path => { using var pdf = new PdfDocument(path); return pdf.PageCount; }; // tests let it fail
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<string, string?> OpenFolder { get; set; } = ShellLocations.OpenFolder; // tests do not open Explorer
    internal IReadOnlyList<PdfItem> Items => _items;

    private void PickFiles()
    {
        using var dialog = new OpenFileDialog { Title = "Přidat soubory PDF", Filter = "PDF (*.pdf)|*.pdf", Multiselect = true };
        if (dialog.ShowDialog(FindForm()) == DialogResult.OK) _ = AddAsync(dialog.FileNames);
    }

    private void PickFolder()
    {
        using var dialog = new FolderBrowserDialog { Description = "Přidat všechna PDF ze složky", UseDescriptionForTitle = true, ShowNewFolderButton = false };
        if (dialog.ShowDialog(FindForm()) == DialogResult.OK) _ = AddAsync([dialog.SelectedPath]);
    }

    private void PickOutput()
    {
        using var dialog = new FolderBrowserDialog { Description = "Kam ukládat převedené obrázky", UseDescriptionForTitle = true, SelectedPath = _outputDirectory ?? "" };
        if (dialog.ShowDialog(FindForm()) == DialogResult.OK) SetOutput(dialog.SelectedPath);
    }

    private void LoadSettings()
    {
        try { _outputDirectory = _services.ReadSettings().OutputDirectory; }
        catch (Exception error) when (IsDataError(error)) { ShowStatus("Výstupní složku nelze načíst. " + error.Message, true); }
    }

    internal void SetOutput(string? directory)
    {
        _outputDirectory = directory;
        _showLastFolder = false;
        try { _services.SaveOutputDirectory(directory); }
        catch (Exception error) when (IsDataError(error)) { ShowStatus("Výstupní složku si Scribe nezapamatuje. " + error.Message, true); }
        UpdateState();
    }

    /// <summary>Adds PDF files and the PDF files directly in folders. Files already in the list are not added again.</summary>
    internal async Task AddAsync(IReadOnlyList<string> paths)
    {
        if (IsRunning) return;
        var (files, skipped, problem) = await Task.Run(() => Find(paths)); // a folder can be on a slow network
        if (IsDisposed || IsRunning) return;
        var known = _items.Select(item => item.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        int before = _items.Count;
        foreach (string file in files) if (known.Add(file)) _items.Add(new(file));
        _showLastFolder = false;
        _progress.Visible = false;
        ShowStatus(problem ?? (skipped > 0 ? $"Vynecháno, není PDF: {Czech.Files(skipped)}."
            : files.Count == 0 ? "Ve složce není žádné PDF." : _items.Count == before ? "Soubory už v seznamu jsou." : ""), problem is not null);
        ItemsChanged();
        await InspectAsync();
    }

    private static (List<string> Files, int Skipped, string? Problem) Find(IReadOnlyList<string> paths)
    {
        var files = new List<string>();
        int skipped = 0;
        string? problem = null;
        foreach (string path in paths)
        {
            try
            {
                if (Directory.Exists(path))
                    files.AddRange(Directory.EnumerateFiles(path).Where(IsPdf).Order(StringComparer.CurrentCultureIgnoreCase));
                else if (IsPdf(path)) files.Add(Path.GetFullPath(path));
                else skipped++;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { problem = $"Složku „{path}“ nelze přečíst. {error.Message}"; }
        }
        return (files, skipped, problem);
        static bool IsPdf(string file) => Path.GetExtension(file).Equals(".pdf", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Finds the page counts and unusable files one by one in the background. A batch interrupts it.</summary>
    private async Task InspectAsync()
    {
        if (_inspecting) return;
        _inspecting = true;
        try
        {
            while (!IsDisposed && !IsRunning && _items.Find(item => !item.Inspected) is { } item)
            {
                var (pages, error) = await Task.Run<(int, string?)>(() =>
                {
                    try { return (CountPages(item.Path), null); }
                    catch (PdfException e) { return (0, e.Message); }
                    catch (Exception e) { return (0, "Soubor nelze zkontrolovat. " + e.Message); } // one file must not end the others
                });
                item.Inspected = true;
                if (IsDisposed || IsRunning || item.State is not null) continue; // the batch knows better
                (item.Pages, item.Error) = (pages, error);
                if (_items.IndexOf(item) is >= 0 and var index) _table.Update(index);
            }
        }
        finally { _inspecting = false; }
    }

    private void Remove(IReadOnlyCollection<PdfItem> items)
    {
        if (IsRunning || items.Count == 0) return;
        _items.RemoveAll(items.Contains);
        if (_items.Count == 0) { _progress.Visible = false; ShowStatus(""); }
        ItemsChanged();
    }

    private void OnListKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Delete) Remove([.. _table.List.SelectedItems.Cast<ListViewItem>().Select(row => (PdfItem)row.Tag!)]);
        else if (e.KeyData == (Keys.Control | Keys.A)) foreach (ListViewItem row in _table.List.Items) row.Selected = true;
        else return;
        e.Handled = e.SuppressKeyPress = true;
    }

    protected override void OnDragEnter(DragEventArgs e)
    {
        base.OnDragEnter(e);
        e.Effect = !IsRunning && e.Data?.GetDataPresent(DataFormats.FileDrop) == true ? DragDropEffects.Copy : DragDropEffects.None;
    }

    protected override void OnDragDrop(DragEventArgs e)
    {
        base.OnDragDrop(e);
        if (e.Data?.GetData(DataFormats.FileDrop) is string[] paths) _ = AddAsync(paths);
    }

    private async Task OpenOutputAsync()
    {
        if (_lastFolder is not { } folder) return;
        string? problem = await Task.Run(() => OpenFolder(folder));
        if (problem is not null && !IsDisposed) ShowStatus(problem, true);
    }

    internal string Tip(Control control) => _tips.GetToolTip(control) ?? "";

    // ---- State -------------------------------------------------------------------------------------------------------

    private void ItemsChanged()
    {
        _table.SetItems(_items);
        UpdateState();
        _main.PerformLayout();
    }

    private void ShowStatus(string text, bool error = false)
    {
        _statusIsError = error;
        _status.Text = text;
        _status.ForeColor = error ? _look.Tokens.Error : _look.Tokens.Muted;
        _main?.PerformLayout();
    }

    private void UpdateState()
    {
        bool idle = !IsRunning;
        var values = Values();
        _dpi.InvalidInput = _dpiError.Visible = Number(_dpi.Text, PdfLimits.MinDpi, PdfLimits.MaxDpi) is null;
        _quality.InvalidInput = _qualityError.Visible = Number(_quality.Text, 1, 100) is null;
        _saveChanges.Visible = _selected is not null && values is not null && values != _saved;
        _saveAs.Enabled = _saveChanges.Enabled = idle && values is not null;
        _profile.Enabled = _dpi.Enabled = _quality.Enabled = _add.Enabled = _change.Enabled = idle;
        _convert.Enabled = idle && values is not null && _items.Count > 0;
        _clear.Enabled = idle && _items.Count > 0;
        _cancel.Enabled = !idle && !_canceling;
        _open.Enabled = _lastFolder is not null;
        _nextToFirst.Checked = _outputDirectory is null;
        _chosen.Checked = _outputDirectory is not null;
        string? parent = _outputDirectory ?? (_items.Count > 0 ? Path.GetDirectoryName(_items[0].Path) : null);
        _output.Text = _showLastFolder && _lastFolder is not null ? _lastFolder
            : parent is null ? NextToFirst : Path.Combine(parent, "Scribe_<datum a čas>");
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (Visible && _profilesLoaded && !IsRunning && !Disposing && !IsDisposed) LoadProfiles();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            CancelBatch();
            _timer.Dispose();
            _backdrop.Dispose();
            _tips.Dispose();
            _addMenu.Dispose();
            _changeMenu.Dispose();
        }
        base.Dispose(disposing);
    }
}
