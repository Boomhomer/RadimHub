using System.Drawing.Imaging;
using RadimHub.Controls;
using SkiaSharp;

namespace RadimHub.Mastermind;

internal sealed class ThemeEditorDialog : Form
{
    private readonly Func<Library> readLibrary;
    private readonly Func<Func<Library, Library>, bool> updateLibrary;
    private readonly Map currentDocument;
    private readonly bool dark;
    private readonly Color accent;
    private readonly string[] fontFamilies;

    private readonly ListBox themeList = new() { Dock = DockStyle.Fill, BorderStyle = BorderStyle.FixedSingle, IntegralHeight = false };
    private readonly FluentButton newBtn = new() { Text = "Nový", Width = 66, Height = 28, Margin = new(0, 0, 4, 0) };
    private readonly FluentButton copyBtn = new() { Text = "Kopie", Width = 72, Height = 28, Margin = new(0, 0, 4, 0) };
    private readonly FluentButton deleteBtn = new() { Text = "Smazat", Width = 76, Height = 28, Margin = new(0) };

    private readonly FluentTextBox nameBox = new() { Dock = DockStyle.Fill, MaxLength = 80, Height = 30, PlaceholderText = "Název motivu" };
    private readonly FluentComboBox previewModeCombo = new() { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList, Height = 30 };
    private readonly ColorSwatchButton bgSwatch = new() { Dock = DockStyle.Fill, AccessibleName = "Barva pozadí plátna" };
    private readonly PreviewCanvas previewCanvas = new() { Dock = DockStyle.Fill };

    private readonly FluentButton rootTabBtn = new() { Text = "Kořen", AutoSize = true, Height = 28 };
    private readonly FluentButton mainTabBtn = new() { Text = "Hlavní téma", AutoSize = true, Height = 28 };
    private readonly FluentButton topicTabBtn = new() { Text = "Podtéma", AutoSize = true, Height = 28 };

    private readonly FluentComboBox shapeCombo = new() { DropDownStyle = ComboBoxStyle.DropDownList, Height = 30 };
    private readonly ColorSwatchButton fillSwatch = new() { AccessibleName = "Barva výplně" };
    private readonly ColorSwatchButton inkSwatch = new() { AccessibleName = "Barva textu" };
    private readonly ColorSwatchButton borderSwatch = new() { AccessibleName = "Barva obrysu" };
    private readonly ThemedNumberBox weightNum = new(0, 12, "Síla obrysu");
    private readonly FluentComboBox strokeCombo = new() { DropDownStyle = ComboBoxStyle.DropDownList, Height = 30 };

    private readonly FluentComboBox fontCombo = new() { DropDownStyle = ComboBoxStyle.DropDownList, Height = 30 };
    private readonly ThemedNumberBox sizeNum = new(8, 96, "Velikost písma");
    private readonly ToolActionButton boldBtn = new(UiIcon.None, "B", "Tučně") { Width = 34, Height = 28, Font = new Font("Segoe UI", 9.5f, FontStyle.Bold) };
    private readonly ToolActionButton italicBtn = new(UiIcon.None, "I", "Kurzíva") { Width = 34, Height = 28, Font = new Font("Segoe UI", 9.5f, FontStyle.Italic) };
    private readonly ThemedNumberBox paddingNum = new(0, 64, "Odsazení");
    private readonly FluentComboBox linkCombo = new() { DropDownStyle = ComboBoxStyle.DropDownList, Height = 30 };
    private readonly ColorSwatchButton lineSwatch = new() { AccessibleName = "Barva spojnice" };
    private readonly ThemedNumberBox thicknessNum = new(1, 12, "Síla spojnice");

    private readonly Label infoLabel = new() { Dock = DockStyle.Bottom, Height = 22 };
    private readonly FluentButton saveBtn = new() { Text = "Uložit motiv", AutoSize = true, Primary = true, Height = 30 };
    private readonly FluentButton applyBtn = new() { Text = "Použít na list", AutoSize = true, Height = 30 };
    private readonly FluentButton closeBtn = new() { Text = "Zavřít", AutoSize = true, Height = 30, DialogResult = DialogResult.Cancel };

    private readonly Map sampleMap = CreateSampleMap();
    private MapTheme editingTheme;
    private string? originalCustomName;
    private int activeLevel; // 0 = Root, 1 = Main, 2 = Topic
    private bool syncing;

    public MapTheme? AppliedTheme { get; private set; }
    internal MapTheme EditingTheme => editingTheme;
    internal bool PreviewCurrentSheet => previewModeCombo.SelectedIndex == 1;

    private sealed record ThemeEntry(string Name, MapTheme Theme, bool IsBuiltIn)
    {
        public override string ToString() => IsBuiltIn ? $"[Tovární] {Name}" : Name;
    }

    public ThemeEditorDialog(
        Func<Library> readLibrary,
        Func<Func<Library, Library>, bool> updateLibrary,
        Map currentDocument,
        bool dark,
        Color accent)
    {
        this.readLibrary = readLibrary;
        this.updateLibrary = updateLibrary;
        this.currentDocument = currentDocument;
        this.dark = dark;
        this.accent = accent;
        editingTheme = currentDocument.Theme ?? MapTheme.Blue;
        fontFamilies = FontFamily.Families.Select(f => f.Name).Order(StringComparer.CurrentCultureIgnoreCase).ToArray();

        Text = "Editor motivů";
        FormBorderStyle = FormBorderStyle.Sizable;
        MaximizeBox = true;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(960, 640);
        MinimumSize = new Size(820, 560);

        var t = ControlTokens.For(dark);
        BackColor = t.Panel;
        ForeColor = t.Text;

        themeList.BackColor = t.Raised;
        themeList.ForeColor = t.Text;
        infoLabel.ForeColor = t.Muted;

        previewModeCombo.Items.AddRange(["Ukázková mapa", "Aktuální list"]);
        previewModeCombo.SelectedIndex = 0;

        foreach (var sh in NodeShapes.All) shapeCombo.Items.Add(NodeShapes.DisplayName(sh));
        strokeCombo.Items.AddRange(["Plná", "Čárkovaná", "Tečkovaná"]);
        fontCombo.Items.AddRange(fontFamilies);
        linkCombo.Items.AddRange(["Křivka", "Přímá", "Lomená"]);

        var mainSplit = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Padding = new(12, 10, 12, 4) };
        mainSplit.ColumnStyles.Add(new(SizeType.Absolute, 240));
        mainSplit.ColumnStyles.Add(new(SizeType.Percent, 100));
        mainSplit.RowStyles.Add(new(SizeType.Percent, 100));

        // Left column: theme list
        var leftPanel = new Panel { Dock = DockStyle.Fill, Padding = new(0, 0, 10, 0) };
        var listHdr = new Label
        {
            Text = "Motivy v knihovně", Dock = DockStyle.Top, Height = 22,
            Font = new Font("Segoe UI", 9f, FontStyle.Bold)
        };
        var leftBtns = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 36, Padding = new(0, 6, 0, 0), WrapContents = false };
        leftBtns.Controls.AddRange([newBtn, copyBtn, deleteBtn]);
        leftPanel.Controls.AddRange([themeList, listHdr, leftBtns]);

        // Right column: top metadata + live preview + level editor
        var rightPanel = new Panel { Dock = DockStyle.Fill };

        // Top metadata bar
        var topBar = new TableLayoutPanel { Dock = DockStyle.Top, Height = 38, ColumnCount = 6, RowCount = 1, Padding = new(0, 0, 0, 6) };
        topBar.ColumnStyles.Add(new(SizeType.AutoSize));
        topBar.ColumnStyles.Add(new(SizeType.Percent, 100));
        topBar.ColumnStyles.Add(new(SizeType.AutoSize));
        topBar.ColumnStyles.Add(new(SizeType.Absolute, 152));
        topBar.ColumnStyles.Add(new(SizeType.AutoSize));
        topBar.ColumnStyles.Add(new(SizeType.Absolute, 114));
        topBar.RowStyles.Add(new(SizeType.Percent, 100));

        Label MakeLbl(string text) => new() { Text = text, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new(0, 6, 6, 0) };
        topBar.Controls.Add(MakeLbl("Název:"), 0, 0);
        topBar.Controls.Add(nameBox, 1, 0);
        var modeLbl = MakeLbl("Náhled:");
        modeLbl.Margin = new(10, 6, 6, 0);
        topBar.Controls.Add(modeLbl, 2, 0);
        topBar.Controls.Add(previewModeCombo, 3, 0);
        var bgLbl = MakeLbl("Plátno:");
        bgLbl.Margin = new(10, 6, 6, 0);
        topBar.Controls.Add(bgLbl, 4, 0);
        topBar.Controls.Add(bgSwatch, 5, 0);

        // Live preview frame
        var previewFrame = new Panel { Dock = DockStyle.Top, Height = 210, Padding = new(1), BackColor = t.Border };
        previewFrame.Controls.Add(previewCanvas);

        // Level tabs
        var tabBar = new FlowLayoutPanel
        {
            Dock = DockStyle.Top, Height = 38, Padding = new(0, 8, 0, 2), WrapContents = false
        };
        tabBar.Controls.AddRange([rootTabBtn, mainTabBtn, topicTabBtn]);

        // Properties two-column grid inside scrollable host
        var propsHost = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Padding = new(0, 4, 4, 4) };
        PanelScroll.Attach(propsHost);
        PanelScroll.ApplyTheme(propsHost, dark);

        var propsGrid = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 4 };
        propsGrid.ColumnStyles.Add(new(SizeType.Absolute, 96));
        propsGrid.ColumnStyles.Add(new(SizeType.Percent, 50));
        propsGrid.ColumnStyles.Add(new(SizeType.Absolute, 100));
        propsGrid.ColumnStyles.Add(new(SizeType.Percent, 50));

        void AddRow(int row, string l1, Control c1, string l2, Control c2)
        {
            propsGrid.RowCount = Math.Max(propsGrid.RowCount, row + 1);
            propsGrid.RowStyles.Add(new(SizeType.Absolute, 36));
            c1.Height = 30;
            c1.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            c1.Margin = new(0, 3, 12, 3);
            c2.Height = 30;
            c2.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            c2.Margin = new(0, 3, 0, 3);
            var lb1 = new Label { Text = l1, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Margin = new(0, 3, 4, 3) };
            var lb2 = new Label { Text = l2, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Margin = new(4, 3, 4, 3) };
            propsGrid.Controls.Add(lb1, 0, row);
            propsGrid.Controls.Add(c1, 1, row);
            propsGrid.Controls.Add(lb2, 2, row);
            propsGrid.Controls.Add(c2, 3, row);
        }

        var fontStyleRow = new FlowLayoutPanel { Height = 30, WrapContents = false, Margin = new(0) };
        fontStyleRow.Controls.AddRange([boldBtn, italicBtn]);

        AddRow(0, "Tvar", shapeCombo, "Písmo", fontCombo);
        AddRow(1, "Výplň", fillSwatch, "Velikost", sizeNum);
        AddRow(2, "Barva textu", inkSwatch, "Styl písma", fontStyleRow);
        AddRow(3, "Obrys", borderSwatch, "Odsazení", paddingNum);
        AddRow(4, "Síla obrysu", weightNum, "Spojnice", linkCombo);
        AddRow(5, "Čára obrysu", strokeCombo, "Barva linky", lineSwatch);

        propsGrid.RowCount = 7;
        propsGrid.RowStyles.Add(new(SizeType.Absolute, 36));
        thicknessNum.Height = 30;
        thicknessNum.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        thicknessNum.Margin = new(0, 3, 0, 3);
        propsGrid.Controls.Add(new Label { Text = "Síla linky", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Margin = new(4, 3, 4, 3) }, 2, 6);
        propsGrid.Controls.Add(thicknessNum, 3, 6);

        propsHost.Controls.Add(propsGrid);
        rightPanel.Controls.AddRange([propsHost, tabBar, previewFrame, topBar, infoLabel]);

        mainSplit.Controls.Add(leftPanel, 0, 0);
        mainSplit.Controls.Add(rightPanel, 1, 0);

        var footer = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom, Height = 46, FlowDirection = FlowDirection.RightToLeft,
            Padding = new(12, 6, 12, 8)
        };
        footer.Controls.AddRange([closeBtn, applyBtn, saveBtn]);
        CancelButton = closeBtn;

        Controls.AddRange([mainSplit, footer]);

        ApplyDialogTheme();
        WireEvents();
        RebuildThemeList();
    }

    private void ApplyDialogTheme()
    {
        var t = ControlTokens.For(dark);
        void Walk(Control parent)
        {
            foreach (Control c in parent.Controls)
            {
                if (c is FluentButton fb)
                {
                    fb.Accent = accent;
                    fb.BackColor = fb.Primary ? accent : t.Raised;
                    fb.ForeColor = fb.Primary ? Color.White : t.Text;
                }
                else if (c is ThemedNumberBox nb)
                {
                    nb.ApplyTheme(t, accent);
                }
                else if (c is FluentComboBox cb)
                {
                    cb.BackColor = t.Raised;
                    cb.ForeColor = t.Text;
                }
                else if (c is FluentTextBox tb)
                {
                    tb.BackColor = t.Raised;
                    tb.ForeColor = t.Text;
                }
                else if (c is Label lbl && lbl != infoLabel)
                {
                    lbl.ForeColor = t.Text;
                }
                else if (c is not ListBox and not PreviewCanvas)
                {
                    Walk(c);
                }
            }
        }
        Walk(this);
        UpdateLevelTabAppearance();
    }

    private void WireEvents()
    {
        themeList.SelectedIndexChanged += (_, _) => LoadSelectedTheme();
        newBtn.Click += (_, _) => StartNewTheme("Nový motiv", MapTheme.From(currentDocument));
        copyBtn.Click += (_, _) =>
        {
            if (themeList.SelectedItem is ThemeEntry e)
                StartNewTheme(e.Name + " (kopie)", e.Theme);
        };
        deleteBtn.Click += (_, _) => DeleteSelectedTheme();
        saveBtn.Click += (_, _) => SaveCurrentTheme(showConfirmationOnConflict: true);
        applyBtn.Click += (_, _) =>
        {
            AppliedTheme = editingTheme;
            DialogResult = DialogResult.OK;
            Close();
        };

        previewModeCombo.SelectedIndexChanged += (_, _) => RefreshPreview();
        bgSwatch.Click += (_, _) => PickColor(editingTheme.Background, rgb =>
        {
            editingTheme = editingTheme with { Background = rgb };
            bgSwatch.Rgb = rgb;
            RefreshPreview();
        });

        rootTabBtn.Click += (_, _) => SelectLevel(0);
        mainTabBtn.Click += (_, _) => SelectLevel(1);
        topicTabBtn.Click += (_, _) => SelectLevel(2);

        shapeCombo.SelectionChangeCommitted += (_, _) => UpdateActiveStyle(s => s with { Shape = NodeShapes.All[Math.Clamp(shapeCombo.SelectedIndex, 0, NodeShapes.All.Length - 1)] });
        fillSwatch.Click += (_, _) => PickColor(ActiveStyle.Fill, rgb => UpdateActiveStyle(s => s with { Fill = rgb }));
        inkSwatch.Click += (_, _) => PickColor(ActiveStyle.Ink, rgb => UpdateActiveStyle(s => s with { Ink = rgb }));
        borderSwatch.Click += (_, _) => PickColor(ActiveStyle.Border, rgb => UpdateActiveStyle(s => s with { Border = rgb }));
        weightNum.Input.ValueChanged += (_, _) => UpdateActiveStyle(s => s with { Weight = (int)weightNum.Input.Value });
        strokeCombo.SelectionChangeCommitted += (_, _) => UpdateActiveStyle(s => s with { Stroke = (Stroke)Math.Clamp(strokeCombo.SelectedIndex, 0, 2) });

        fontCombo.SelectionChangeCommitted += (_, _) =>
        {
            int i = fontCombo.SelectedIndex;
            if (i >= 0 && i < fontFamilies.Length) UpdateActiveStyle(s => s with { Family = fontFamilies[i] });
        };
        sizeNum.Input.ValueChanged += (_, _) => UpdateActiveStyle(s => s with { Size = (int)sizeNum.Input.Value });
        boldBtn.Click += (_, _) => UpdateActiveStyle(s => s with { Bold = !s.Bold });
        italicBtn.Click += (_, _) => UpdateActiveStyle(s => s with { Italic = !s.Italic });
        paddingNum.Input.ValueChanged += (_, _) => UpdateActiveStyle(s => s with { Padding = (int)paddingNum.Input.Value });
        linkCombo.SelectionChangeCommitted += (_, _) => UpdateActiveStyle(s => s with { Link = (Link)Math.Clamp(linkCombo.SelectedIndex, 0, 2) });
        lineSwatch.Click += (_, _) => PickColor(ActiveStyle.Line, rgb => UpdateActiveStyle(s => s with { Line = rgb }));
        thicknessNum.Input.ValueChanged += (_, _) => UpdateActiveStyle(s => s with { Thickness = (int)thicknessNum.Input.Value });
    }

    private Style ActiveStyle => activeLevel switch
    {
        0 => editingTheme.Root,
        1 => editingTheme.Main,
        _ => editingTheme.Topic
    };

    private void UpdateActiveStyle(Func<Style, Style> change)
    {
        if (syncing) return;
        editingTheme = activeLevel switch
        {
            0 => editingTheme with { Root = change(editingTheme.Root) },
            1 => editingTheme with { Main = change(editingTheme.Main) },
            _ => editingTheme with { Topic = change(editingTheme.Topic) }
        };
        SyncLevelControls();
        RefreshPreview();
    }

    private void PickColor(int currentRgb, Action<int> apply)
    {
        using var cd = new ColorDialog { Color = Color.FromArgb(255, Color.FromArgb(currentRgb)), FullOpen = true };
        if (cd.ShowDialog(this) != DialogResult.OK) return;
        apply(cd.Color.ToArgb() & 0xffffff);
    }

    private void SelectLevel(int level)
    {
        activeLevel = Math.Clamp(level, 0, 2);
        UpdateLevelTabAppearance();
        SyncLevelControls();
    }

    private void UpdateLevelTabAppearance()
    {
        var t = ControlTokens.For(dark);
        FluentButton[] tabs = [rootTabBtn, mainTabBtn, topicTabBtn];
        for (int i = 0; i < tabs.Length; i++)
        {
            bool active = i == activeLevel;
            tabs[i].Primary = active;
            tabs[i].Accent = accent;
            tabs[i].BackColor = active ? accent : t.Raised;
            tabs[i].ForeColor = active ? Color.White : t.Text;
            tabs[i].Invalidate();
        }
    }

    private void RebuildThemeList(string? selectName = null)
    {
        themeList.Items.Clear();
        foreach (var (name, theme) in MapTheme.BuiltIn) themeList.Items.Add(new ThemeEntry(name, theme, true));
        foreach (var item in readLibrary().Themes) themeList.Items.Add(new ThemeEntry(item.Name, item.Theme, false));

        int idx = -1;
        if (selectName != null)
        {
            idx = themeList.Items.Cast<ThemeEntry>().ToList()
                .FindIndex(e => e.Name.Equals(selectName, StringComparison.CurrentCultureIgnoreCase));
        }
        else
        {
            var cur = currentDocument.Theme ?? MapTheme.Blue;
            idx = themeList.Items.Cast<ThemeEntry>().ToList().FindIndex(e => e.Theme == cur);
        }
        if (themeList.Items.Count > 0) themeList.SelectedIndex = Math.Max(0, idx);
    }

    private void LoadSelectedTheme()
    {
        if (themeList.SelectedItem is not ThemeEntry entry) return;
        originalCustomName = entry.IsBuiltIn ? null : entry.Name;
        nameBox.Text = entry.IsBuiltIn ? entry.Name + " (kopie)" : entry.Name;
        editingTheme = entry.Theme;
        deleteBtn.Enabled = !entry.IsBuiltIn;
        infoLabel.Text = entry.IsBuiltIn
            ? "Tovární motiv nelze přepsat — uložení vytvoří vlastní kopii."
            : "Úprava vlastního motivu nezmění dříve uložené mapy.";
        SyncAllControls();
        RefreshPreview();
    }

    private void StartNewTheme(string name, MapTheme baseTheme)
    {
        originalCustomName = null;
        nameBox.Text = name;
        editingTheme = baseTheme;
        deleteBtn.Enabled = false;
        infoLabel.Text = "Nový vlastní motiv — po uložení se objeví v galerii motivů.";
        SyncAllControls();
        RefreshPreview();
        if (IsHandleCreated) { nameBox.Focus(); nameBox.SelectAll(); }
    }

    private void SyncAllControls()
    {
        syncing = true;
        try
        {
            bgSwatch.Rgb = editingTheme.Background;
        }
        finally { syncing = false; }
        SyncLevelControls();
    }

    private void SyncLevelControls()
    {
        syncing = true;
        try
        {
            var s = ActiveStyle;
            int shIdx = Array.IndexOf(NodeShapes.All, s.Shape);
            shapeCombo.SelectedIndex = Math.Max(0, shIdx);
            fillSwatch.Rgb = s.Fill;
            inkSwatch.Rgb = s.Ink;
            borderSwatch.Rgb = s.Border;
            weightNum.Input.Value = Math.Clamp(s.Weight, 0, 12);
            strokeCombo.SelectedIndex = Math.Clamp((int)s.Stroke, 0, 2);

            int fIdx = Array.FindIndex(fontFamilies, f => f.Equals(s.Family, StringComparison.CurrentCultureIgnoreCase));
            if (fIdx < 0) fIdx = Array.FindIndex(fontFamilies, f => f.Equals("Segoe UI", StringComparison.CurrentCultureIgnoreCase));
            fontCombo.SelectedIndex = Math.Max(0, fIdx);
            sizeNum.Input.Value = Math.Clamp(s.Size, 8, 96);
            boldBtn.Active = s.Bold;
            italicBtn.Active = s.Italic;
            paddingNum.Input.Value = Math.Clamp(s.Padding, 0, 64);
            linkCombo.SelectedIndex = Math.Clamp((int)s.Link, 0, 2);
            lineSwatch.Rgb = s.Line;
            thicknessNum.Input.Value = Math.Clamp(s.Thickness, 1, 12);
        }
        finally { syncing = false; }
    }

    private Map BuildPreviewMap()
    {
        var source = previewModeCombo.SelectedIndex == 1 ? currentDocument : sampleMap;
        return editingTheme.ApplyWithPairedPalette(source, preserveLocalOverrides: previewModeCombo.SelectedIndex == 1);
    }

    private void RefreshPreview()
    {
        previewCanvas.SetMap(BuildPreviewMap());
    }

    internal Bitmap RenderPreviewBitmap(int width, int height) =>
        PreviewCanvas.RenderToBitmap(BuildPreviewMap(), width, height);

    private bool SaveCurrentTheme(bool showConfirmationOnConflict)
    {
        string name = nameBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(name) || name.Length > 80 || name.Any(char.IsControl))
        {
            if (showConfirmationOnConflict)
                MessageBox.Show(this, "Zadejte platný název motivu (1–80 znaků).", "Mastermind", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
        }
        if (MapTheme.BuiltIn.Any(t => t.Name.Equals(name, StringComparison.CurrentCultureIgnoreCase)))
        {
            if (showConfirmationOnConflict)
                MessageBox.Show(this, $"Název „{name}“ patří továrnímu motivu a nelze jej přepsat. Zvolte jiný název.", "Mastermind", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
        }
        if (!editingTheme.Valid)
        {
            if (showConfirmationOnConflict)
                MessageBox.Show(this, "Definice motivu obsahuje neplatné hodnoty.", "Mastermind", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
        }

        var lib = readLibrary();
        bool exists = lib.Themes.Any(t => t.Name.Equals(name, StringComparison.CurrentCultureIgnoreCase));
        if (showConfirmationOnConflict && exists && !string.Equals(originalCustomName, name, StringComparison.CurrentCultureIgnoreCase))
        {
            if (MessageBox.Show(this, $"Nahradit existující vlastní motiv „{name}“?", "Mastermind",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                return false;
        }

        var saved = new NamedTheme(name, editingTheme);
        bool ok = updateLibrary(l =>
        {
            var filtered = l.Themes.Where(t =>
                !t.Name.Equals(name, StringComparison.CurrentCultureIgnoreCase) &&
                (originalCustomName == null || !t.Name.Equals(originalCustomName, StringComparison.CurrentCultureIgnoreCase))).ToArray();
            if (filtered.Length >= 64)
                throw new InvalidDataException("Knihovna pojme nejvýše 64 vlastních motivů.");
            return l with { Themes = [.. filtered, saved] };
        });
        if (ok)
        {
            originalCustomName = name;
            RebuildThemeList(name);
            infoLabel.Text = $"Motiv „{name}“ uložen do knihovny.";
        }
        return ok;
    }

    private void DeleteSelectedTheme()
    {
        if (themeList.SelectedItem is not ThemeEntry { IsBuiltIn: false } entry) return;
        if (MessageBox.Show(this,
            $"Odstranit vlastní motiv „{entry.Name}“ z knihovny?\nDříve uložené mapy zůstanou nezměněny.",
            "Mastermind", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
            return;
        if (DeleteCustomByName(entry.Name)) RebuildThemeList();
    }

    private bool DeleteCustomByName(string name) => updateLibrary(l => l with
    {
        Themes = l.Themes.Where(t => !t.Name.Equals(name, StringComparison.CurrentCultureIgnoreCase)).ToArray()
    });

    internal static Map CreateSampleMap()
    {
        var map = Map.New() with { Layout = Structure.Tree };
        map = map.Change([map.RootId], n => n with { Text = "Výlet", InheritStyle = true });
        (string Branch, string[] Leaves)[] groups =
        [
            ("Trasa", ["Vlakem", "Pěšky"]),
            ("Ubytování", ["Chata", "Penzion"]),
            ("Rozpočet", ["Jízdné", "Jídlo"])
        ];
        foreach (var (branch, leaves) in groups)
        {
            map = map.Add(map.RootId, default, out var bid).Change([bid], n => n with { Text = branch, InheritStyle = true });
            foreach (var leaf in leaves)
                map = map.Add(bid, default, out var lid).Change([lid], n => n with { Text = leaf, InheritStyle = true });
        }
        return map;
    }

    // Programmatic helpers for automated verification (without bypassing validation)
    internal void SelectThemeForTest(string name)
    {
        int idx = themeList.Items.Cast<ThemeEntry>().ToList()
            .FindIndex(e => e.Name.Equals(name, StringComparison.CurrentCultureIgnoreCase));
        if (idx >= 0) themeList.SelectedIndex = idx;
    }

    internal void SetPreviewModeForTest(bool currentSheet) => previewModeCombo.SelectedIndex = currentSheet ? 1 : 0;
    internal void SetNameForTest(string name) => nameBox.Text = name;
    internal void SetEditingThemeForTest(MapTheme theme) { editingTheme = theme; SyncAllControls(); RefreshPreview(); }
    internal bool SaveForTest() => SaveCurrentTheme(showConfirmationOnConflict: false);
    internal bool DeleteCustomForTest(string name)
    {
        bool ok = DeleteCustomByName(name);
        if (ok) RebuildThemeList();
        return ok;
    }

    private sealed class PreviewCanvas : Control
    {
        private Map? map;

        public PreviewCanvas()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            TabStop = false;
            AccessibleName = "Živý náhled motivu";
        }

        public void SetMap(Map next)
        {
            map = next;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (map == null || ClientSize.Width < 10 || ClientSize.Height < 10) return;
            using var bmp = RenderToBitmap(map, ClientSize.Width, ClientSize.Height);
            e.Graphics.DrawImageUnscaled(bmp, 0, 0);
        }

        internal static Bitmap RenderToBitmap(Map map, int width, int height)
        {
            int w = Math.Max(16, width);
            int h = Math.Max(16, height);
            var scene = new Geometry(map);
            var bounds = SKRect.Inflate(scene.Bounds, 28f, 22f);
            if (bounds.Width < 40f) bounds = SKRect.Inflate(bounds, 40f, 0f);
            if (bounds.Height < 40f) bounds = SKRect.Inflate(bounds, 0f, 40f);

            float scale = MathF.Min((w - 16f) / bounds.Width, (h - 16f) / bounds.Height);
            scale = Math.Clamp(scale, 0.08f, 1.35f);
            float tx = (w - bounds.Width * scale) / 2f - bounds.Left * scale;
            float ty = (h - bounds.Height * scale) / 2f - bounds.Top * scale;

            var bmp = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
            var data = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
            try
            {
                var info = new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Premul);
                using var surface = SKSurface.Create(info, data.Scan0, data.Stride);
                var canvas = surface.Canvas;
                canvas.Clear(new SKColor((uint)map.Background | 0xff000000u));
                canvas.Save();
                canvas.Translate(tx, ty);
                canvas.Scale(scale);
                Renderer.Draw(canvas, map, scene, [], scale);
                canvas.Restore();
                surface.Flush();
            }
            finally { bmp.UnlockBits(data); }
            return bmp;
        }
    }
}
