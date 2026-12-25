using RadimHub.Controls;

namespace RadimHub.Mastermind;

internal sealed class TemplateGalleryDialog : Form
{
    private readonly ManagedMaps store;
    private readonly Func<Library> readLibrary;
    private readonly Func<Func<Library, Library>, bool> updateLibrary;
    private readonly bool dark;
    private readonly Color accent;

    private readonly FluentComboBox categoryBox = new() { Dock = DockStyle.Top, DropDownStyle = ComboBoxStyle.DropDownList, Height = 30 };
    private readonly ListBox list = new() { Dock = DockStyle.Fill, BorderStyle = BorderStyle.FixedSingle, IntegralHeight = false };
    private readonly Label descLabel = new() { Dock = DockStyle.Bottom, Height = 42, Padding = new(2, 6, 2, 2) };
    private readonly FluentButton openBtn = new() { Text = "Vytvořit mapu", AutoSize = true, Primary = true, Height = 30 };
    private readonly FluentButton deleteBtn = new() { Text = "Odstranit vlastní", AutoSize = true, Height = 30 };

    public Map? CreatedMap { get; private set; }

    private sealed record TemplateItem(string Name, string Category, string Description, bool IsCustom, Func<Map> Create, LibraryTemplateEntry? CustomEntry = null)
    {
        public override string ToString() => IsCustom ? $"[Vlastní] {Name}  ·  {Category}" : $"{Name}  ·  {Category}";
    }

    public TemplateGalleryDialog(
        ManagedMaps store,
        Func<Library> readLibrary,
        Func<Func<Library, Library>, bool> updateLibrary,
        bool dark,
        Color accent)
    {
        this.store = store;
        this.readLibrary = readLibrary;
        this.updateLibrary = updateLibrary;
        this.dark = dark;
        this.accent = accent;

        Text = "Galerie šablon";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(540, 420);

        var t = ControlTokens.For(dark);
        BackColor = t.Panel;
        ForeColor = t.Text;

        categoryBox.Items.AddRange(["Všechny kategorie", "Vlastní", "Plánování", "Analýza", "Organizace", "Kreativita"]);
        categoryBox.SelectedIndex = 0;

        list.BackColor = t.Raised;
        list.ForeColor = t.Text;
        descLabel.ForeColor = t.Muted;

        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom, Height = 44, FlowDirection = FlowDirection.RightToLeft,
            Padding = new(0, 8, 0, 0), BackColor = t.Panel
        };
        var cancelBtn = new FluentButton { Text = "Zrušit", AutoSize = true, Height = 30, DialogResult = DialogResult.Cancel };
        buttons.Controls.AddRange([cancelBtn, openBtn, deleteBtn]);

        var host = new Panel { Dock = DockStyle.Fill, Padding = new(12), BackColor = t.Panel };
        var spacer = new Panel { Dock = DockStyle.Top, Height = 8, BackColor = t.Panel };
        host.Controls.AddRange([list, spacer, categoryBox, descLabel, buttons]);
        Controls.Add(host);

        AcceptButton = openBtn;
        CancelButton = cancelBtn;

        categoryBox.SelectedIndexChanged += (_, _) => RebuildList();
        list.SelectedIndexChanged += (_, _) => UpdateSelection();
        list.DoubleClick += (_, _) => CommitSelection();
        openBtn.Click += (_, _) => CommitSelection();
        deleteBtn.Click += (_, _) => DeleteSelectedCustom();

        RebuildList();
    }

    private void RebuildList()
    {
        list.Items.Clear();
        string? cat = categoryBox.SelectedIndex switch
        {
            1 => "__custom__",
            2 => "Plánování",
            3 => "Analýza",
            4 => "Organizace",
            5 => "Kreativita",
            _ => null
        };

        var lib = readLibrary();
        if (cat is null or "__custom__")
        {
            foreach (var ct in lib.Templates ?? [])
            {
                var entry = ct;
                list.Items.Add(new TemplateItem(
                    entry.Name,
                    string.IsNullOrWhiteSpace(entry.Category) ? "Vlastní" : entry.Category,
                    $"Vlastní šablona vytvořená {entry.Created.ToLocalTime():d. M. yyyy}.",
                    IsCustom: true,
                    Create: () => MapTemplates.Instantiate(store.ReadCustomTemplate(entry.FileName)),
                    CustomEntry: entry));
            }
        }

        if (cat != "__custom__")
        {
            foreach (var bt in MapTemplates.BuiltIn)
            {
                if (cat != null && !string.Equals(bt.Category, cat, StringComparison.OrdinalIgnoreCase)) continue;
                list.Items.Add(new TemplateItem(bt.Name, bt.Category, bt.Description, IsCustom: false, bt.Create));
            }
        }

        if (list.Items.Count > 0) list.SelectedIndex = 0;
        UpdateSelection();
    }

    private void UpdateSelection()
    {
        var item = list.SelectedItem as TemplateItem;
        descLabel.Text = item?.Description ?? "Vyberte šablonu pro vytvoření nové mapy.";
        openBtn.Enabled = item != null;
        deleteBtn.Enabled = item is { IsCustom: true };
    }

    private void CommitSelection()
    {
        if (list.SelectedItem is not TemplateItem item) return;
        try
        {
            CreatedMap = item.Create();
            DialogResult = DialogResult.OK;
            Close();
        }
        catch (Exception ex) when (MapFile.Expected(ex))
        {
            MessageBox.Show(this, $"Šablonu nelze otevřít.\n{ex.Message}", "Mastermind", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void DeleteSelectedCustom()
    {
        if (list.SelectedItem is not TemplateItem { IsCustom: true, CustomEntry: { } entry }) return;
        if (MessageBox.Show(this, $"Odstranit vlastní šablonu „{entry.Name}“?", "Mastermind",
            MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
            return;
        if (updateLibrary(l => l with
        {
            Templates = (l.Templates ?? []).Where(t => t.Id != entry.Id).ToArray()
        }))
        {
            try { store.DeleteCustomTemplate(entry.FileName); } catch { }
            RebuildList();
        }
    }
}

internal sealed class SaveTemplateDialog : Form
{
    private readonly FluentTextBox nameBox = new() { Dock = DockStyle.Fill, MaxLength = 80, Height = 30 };
    private readonly FluentComboBox categoryBox = new() { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDown, Height = 30 };
    private readonly CheckedListBox sheetsList = new() { Dock = DockStyle.Fill, CheckOnClick = true, Height = 100 };
    private readonly CheckBox keepTextCheck = new() { Text = "Zachovat texty a podtitulky", Checked = true, AutoSize = true };
    private readonly CheckBox keepStylesCheck = new() { Text = "Zachovat motiv, paletu a styly", Checked = true, AutoSize = true };
    private readonly CheckBox includePicturesCheck = new() { Text = "Zahrnout vložené obrázky uzlů", Checked = true, AutoSize = true };
    private readonly CheckBox includeNotesCheck = new() { Text = "Zahrnout poznámky (může obsahovat citlivý text)", Checked = false, AutoSize = true };
    private readonly CheckBox includeAttachmentsCheck = new() { Text = "Zahrnout vložené přílohy", Checked = false, AutoSize = true };
    private readonly Sheet[] sheets;

    public string TemplateName => nameBox.Text.Trim();
    public string TemplateCategory => string.IsNullOrWhiteSpace(categoryBox.Text) ? "Vlastní" : categoryBox.Text.Trim();
    public TemplateExportOptions Options => new(
        SheetIds: sheetsList.CheckedIndices.Cast<int>().Select(i => sheets[i].SheetId).ToArray(),
        KeepText: keepTextCheck.Checked,
        KeepStyles: keepStylesCheck.Checked,
        IncludeNotes: includeNotesCheck.Checked,
        IncludeAttachments: includeAttachmentsCheck.Checked,
        IncludePictures: includePicturesCheck.Checked);

    public SaveTemplateDialog(Map map, bool dark)
    {
        sheets = map.Sheets.ToArray();
        Text = "Uložit jako šablonu";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(460, 420);

        var t = ControlTokens.For(dark);
        BackColor = t.Panel;
        ForeColor = t.Text;

        nameBox.Text = map.Name;
        categoryBox.Items.AddRange(["Vlastní", "Plánování", "Analýza", "Organizace", "Kreativita"]);
        categoryBox.SelectedIndex = 0;

        sheetsList.BackColor = t.Raised;
        sheetsList.ForeColor = t.Text;
        foreach (var s in sheets) sheetsList.Items.Add(s.Name, true);

        var grid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Padding = new(12) };
        grid.ColumnStyles.Add(new(SizeType.Absolute, 100));
        grid.ColumnStyles.Add(new(SizeType.Percent, 100));

        grid.Controls.Add(new Label { Text = "Název:", TextAlign = ContentAlignment.MiddleLeft, Dock = DockStyle.Fill });
        grid.Controls.Add(nameBox);
        grid.Controls.Add(new Label { Text = "Kategorie:", TextAlign = ContentAlignment.MiddleLeft, Dock = DockStyle.Fill });
        grid.Controls.Add(categoryBox);

        var sheetsLbl = new Label { Text = "Zahrnout listy:", AutoSize = true, Margin = new(0, 8, 0, 2) };
        grid.Controls.Add(sheetsLbl);
        grid.SetColumnSpan(sheetsLbl, 2);
        grid.Controls.Add(sheetsList);
        grid.SetColumnSpan(sheetsList, 2);

        var checks = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, Padding = new(0, 6, 0, 0) };
        checks.Controls.AddRange([keepTextCheck, keepStylesCheck, includePicturesCheck, includeNotesCheck, includeAttachmentsCheck]);
        grid.Controls.Add(checks);
        grid.SetColumnSpan(checks, 2);

        var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 44, FlowDirection = FlowDirection.RightToLeft, Padding = new(12, 6, 12, 8) };
        var ok = new FluentButton { Text = "Uložit šablonu", AutoSize = true, Primary = true, Height = 30 };
        var cancel = new FluentButton { Text = "Zrušit", AutoSize = true, Height = 30, DialogResult = DialogResult.Cancel };
        ok.Click += (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(TemplateName))
            {
                MessageBox.Show(this, "Zadejte název šablony.", "Mastermind", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (sheetsList.CheckedIndices.Count == 0)
            {
                MessageBox.Show(this, "Vyberte alespoň jeden list.", "Mastermind", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            DialogResult = DialogResult.OK;
            Close();
        };
        buttons.Controls.AddRange([cancel, ok]);
        AcceptButton = ok;
        CancelButton = cancel;

        Controls.AddRange([grid, buttons]);
    }
}
