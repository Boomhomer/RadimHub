using RadimHub.Controls;
using RadimHub.Restore;

namespace RadimHub.Mastermind;

internal sealed partial class Workspace
{
    private readonly Panel inspectorHeader = new() { Dock = DockStyle.Top, Height = 40 };
    private readonly Label inspectorHeading = new()
    {
        Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Padding = new(12, 0, 4, 0),
        Font = new Font("Segoe UI", 10f, FontStyle.Bold)
    };
    private readonly Panel inspectorScroll = new() { Dock = DockStyle.Fill, AutoScroll = true };
    private readonly Panel inspectorStack = new() { Dock = DockStyle.Top, AutoSize = true, Padding = new(10, 8, 10, 14) };

    // Four context roots inside inspectorStack
    private readonly Panel ctxCanvas = new() { Dock = DockStyle.Top, AutoSize = true };
    private readonly Panel ctxNodes = new() { Dock = DockStyle.Top, AutoSize = true };
    private readonly Panel ctxRelation = new() { Dock = DockStyle.Top, AutoSize = true };
    private readonly Panel ctxGraphic = new() { Dock = DockStyle.Top, AutoSize = true };
    private FluentTextBox graphicText = null!;
    private ColorSwatchButton graphicFill = null!, graphicBorder = null!, graphicInk = null!;
    private ThemedNumberBox graphicOpacity = null!, graphicWeight = null!, graphicSize = null!;
    private FluentComboBox graphicStroke = null!, graphicShape = null!;
    private FluentButton graphicMembers = null!;
    private ColorSwatchButton graphicLine = null!;
    private ThemedNumberBox graphicThickness = null!;
    private FluentComboBox graphicFont = null!;
    private FluentToggle graphicBold = null!, graphicItalic = null!;

    // Canvas context slots & controls
    private readonly Panel inspectorStructureSlot = new() { Dock = DockStyle.Top, AutoSize = true };
    private readonly Panel inspectorThemeSlot = new() { Dock = DockStyle.Top, AutoSize = true };
    private ColorSwatchButton canvasBgSwatch = null!;
    private FluentComboBox canvasViewMode = null!;
    private FluentToggle canvasGridToggle = null!;
    private FluentToggle canvasMinimapToggle = null!;
    private Label canvasStatsLabel = null!;

    // Node / multi-node context controls
    private readonly List<Action<Style>> styleBindings = [];
    private readonly List<ThemedNumberBox> themedNumbers = [];
    private readonly List<Label> sectionHeaders = [];
    private readonly List<Panel> sectionSeparators = [];
    private Panel multiNodeBar = null!;
    private FluentButton multiRelationButton = null!;
    private FluentButton multiSummaryButton = null!;
    private Panel contentSection = null!;
    private FluentComboBox branchLayoutCombo = null!;
    private FluentButton branchLayoutReset = null!;
    private Label branchLayoutNote = null!;
    private ToolActionButton boldButton = null!;
    private ToolActionButton italicButton = null!;

    // Direct node content editing controls (Context: 1 node)
    private FluentComboBox contentIcon = null!;
    private FluentComboBox contentPriority = null!;
    private FluentComboBox contentDone = null!;
    private RichNoteEditor contentNote = null!;
    private FluentTextBox contentLink = null!;
    private ToolActionButton contentOpenLink = null!;
    private PictureBox contentPreview = null!;
    private FluentButton contentImageAdd = null!;
    private FluentButton contentImageRemove = null!;
    private Guid? contentBoundNodeId;
    private bool contentTextDirty;

    // Relation context controls
    private Label relationFromLabel = null!;
    private Label relationToLabel = null!;
    private FluentTextBox relationLabel = null!;
    private ColorSwatchButton relationColor = null!;
    private ThemedNumberBox relationWidth = null!;
    private FluentComboBox relationStroke = null!;
    private FluentComboBox relationArrows = null!;

    private void BuildInspector()
    {
        inspector.Controls.Clear();
        inspectorHeader.Paint += (_, e) =>
        {
            var t = ControlTokens.For(darkTheme);
            using var pen = new Pen(t.Border);
            e.Graphics.DrawLine(pen, 0, inspectorHeader.Height - 1, inspectorHeader.Width, inspectorHeader.Height - 1);
        };
        var closeBtn = new ToolActionButton(UiIcon.Close, "", "Skrýt inspektor")
        {
            Dock = DockStyle.Right, Width = 34, Margin = new(0, 4, 6, 4)
        };
        tips.SetToolTip(closeBtn, "Skrýt inspektor (Ctrl+I)");
        closeBtn.MouseDown += (_, _) => suppressFinishOnLostFocus = true;
        closeBtn.Click += (_, _) =>
        {
            var activeEditor = editing;
            try
            {
                ToggleInspectorPanel();
                if (activeEditor != null && !activeEditor.IsDisposed) activeEditor.Focus();
            }
            finally { suppressFinishOnLostFocus = false; }
        };
        inspectorHeader.Controls.Add(inspectorHeading);
        inspectorHeader.Controls.Add(closeBtn);

        BuildCanvasContext();
        BuildNodesContext();
        BuildRelationContext();
        BuildGraphicContext();

        inspectorStack.Controls.AddRange([ctxGraphic, ctxRelation, ctxNodes, ctxCanvas]);
        inspectorScroll.Controls.Add(inspectorStack);
        PanelScroll.Attach(inspectorScroll);
        UiChrome.PassWheel(inspectorScroll, inspectorStack);

        inspector.Controls.Add(inspectorScroll);
        inspector.Controls.Add(inspectorHeader);
        inspector.Paint += (_, e) =>
        {
            var t = ControlTokens.For(darkTheme);
            using var pen = new Pen(t.Border);
            e.Graphics.DrawLine(pen, 0, 0, 0, inspector.Height);
        };
    }

    private TableLayoutPanel CreateSection(Panel parent, string titleText, out Panel container, bool topDivider = true)
    {
        container = new Panel { Dock = DockStyle.Top, AutoSize = true, Padding = new(0, 0, 0, 8) };
        if (topDivider)
        {
            var sep = new Panel { Dock = DockStyle.Top, Height = 1, Margin = new(0, 4, 0, 6) };
            sectionSeparators.Add(sep);
            container.Controls.Add(sep);
        }
        var header = new Label
        {
            Text = titleText, Dock = DockStyle.Top, Height = 24, TextAlign = ContentAlignment.BottomLeft,
            Font = new Font("Segoe UI", 8.5f, FontStyle.Bold), Padding = new(0, 4, 0, 2)
        };
        sectionHeaders.Add(header);

        var grid = new TableLayoutPanel
        {
            Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, Padding = new(0, 4, 0, 2)
        };
        grid.ColumnStyles.Add(new(SizeType.Absolute, 88));
        grid.ColumnStyles.Add(new(SizeType.Percent, 100));

        layoutHold.Include(container);
        layoutHold.Include(grid);
        grid.Layout += (_, _) => QueueInspectorLayout();
        container.Controls.Add(grid);
        container.Controls.Add(header);
        if (topDivider) container.Controls.SetChildIndex(grid, 0);
        parent.Controls.Add(container);
        parent.Controls.SetChildIndex(container, 0);
        return grid;
    }

    private bool inspectorLayoutQueued;

    /// <summary>
    /// Výška výběrových polí a zalomení tlačítek se ustálí až uprostřed rozvržení a do vnějších panelů se už
    /// nepromítne; konec inspektoru by pak nešel odrolovat. Po každé změně se proto zkontroluje a panely, které
    /// svému obsahu neodpovídají, se přepočítají zevnitř ven.
    /// </summary>
    private void QueueInspectorLayout()
    {
        if (inspectorLayoutQueued || !IsHandleCreated || Disposing || IsDisposed) return;
        inspectorLayoutQueued = true;
        BeginInvoke(() =>
        {
            try
            {
                // Podruhé kvůli posuvníku, který se může objevit až teď a zúžit obsah.
                for (int i = 0; i < 3 && !IsDisposed && Settle(inspectorStack); i++) inspectorScroll.PerformLayout();
            }
            finally { inspectorLayoutQueued = false; }
        });

        static bool Settle(Control panel)
        {
            bool stale = false;
            int bottom = 0;
            foreach (Control child in panel.Controls)
            {
                if (!child.Visible) continue;
                if (child is Panel { AutoSize: true }) stale |= Settle(child);
                stale |= child.Right > panel.ClientSize.Width || child is FieldLabel { Fits: false };
                bottom = Math.Max(bottom, child.Bottom);
            }
            int spare = panel.ClientSize.Height - panel.Padding.Bottom - bottom;
            if (!stale && spare >= 0 && spare <= panel.LogicalToDeviceUnits(12)) return false;
            panel.PerformLayout();
            return true;
        }
    }

    private void AddLabeledRow(TableLayoutPanel grid, string label, Control field)
    {
        field.Dock = DockStyle.Fill;
        if (string.IsNullOrEmpty(field.AccessibleName)) field.AccessibleName = label;
        field.Margin = new(0, 2, 0, 3);
        // Při změně výběru z kódu nakreslí Windows zavřené pole samy jako řádek seznamu.
        if (field is FluentComboBox combo) combo.SelectedIndexChanged += (_, _) => combo.Invalidate();
        var name = new FieldLabel(field as ComboBox) { Text = label, TextAlign = ContentAlignment.MiddleLeft, Dock = DockStyle.Fill, Margin = new(0, 2, 4, 3) };
        grid.Controls.Add(name);
        grid.Controls.Add(field);
    }

    private void BuildCanvasContext()
    {
        // Structure section
        var structGrid = CreateSection(ctxCanvas, "Struktura listu", out _, topDivider: false);
        structGrid.Controls.Add(inspectorStructureSlot);
        structGrid.SetColumnSpan(inspectorStructureSlot, 2);

        // Theme section
        var themeGrid = CreateSection(ctxCanvas, "Motiv", out _);
        themeGrid.Controls.Add(inspectorThemeSlot);
        themeGrid.SetColumnSpan(inspectorThemeSlot, 2);
        var saveThemeBtn = new FluentButton { Text = "Uložit současný styl jako motiv…", Dock = DockStyle.Fill, Height = 30, Margin = new(0, 6, 0, 2) };
        saveThemeBtn.Click += (_, _) => { Finish(); SaveCustomTheme(); };
        themeGrid.Controls.Add(saveThemeBtn);
        themeGrid.SetColumnSpan(saveThemeBtn, 2);

        canvasPaletteCombo = new FluentComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList, DropDownWidth = 210, Height = 30,
            AccessibleName = "Paleta větví"
        };
        canvasPaletteCombo.SelectionChangeCommitted += (_, _) =>
        {
            if (syncing) return;
            var all = AllPalettes().ToArray();
            var chosen = canvasPaletteCombo.SelectedIndex <= 0 ? null : all[canvasPaletteCombo.SelectedIndex - 1];
            ApplyBranchPalette(chosen);
        };
        AddLabeledRow(themeGrid, "Paleta větví", canvasPaletteCombo);

        var stylePkgRow = new WrapRow { Dock = DockStyle.Fill, Margin = new(0, 4, 0, 2) };
        var managePalBtn = new FluentButton { Text = "Palety…", AutoSize = true, Height = 28 };
        var clearLocalBtn = new FluentButton { Text = "Obnovit styly listu…", AutoSize = true, Height = 28 };
        var expStyleBtn = new FluentButton { Text = "Export stylů…", AutoSize = true, Height = 28 };
        var impStyleBtn = new FluentButton { Text = "Import stylů…", AutoSize = true, Height = 28 };
        managePalBtn.Click += (_, _) => ManageCustomPalettes();
        clearLocalBtn.Click += (_, _) => ClearAllLocalOverridesWithConfirm();
        expStyleBtn.Click += (_, _) => ExportStylePackage();
        impStyleBtn.Click += (_, _) => ImportStylePackage();
        stylePkgRow.Controls.AddRange([managePalBtn, clearLocalBtn, expStyleBtn, impStyleBtn]);
        themeGrid.Controls.Add(stylePkgRow);
        themeGrid.SetColumnSpan(stylePkgRow, 2);

        // Background & grid section
        var bgGrid = CreateSection(ctxCanvas, "Pozadí a plocha", out _);
        canvasBgSwatch = new ColorSwatchButton { AccessibleName = "Plátno" };
        canvasBgSwatch.Click += (_, _) =>
        {
            using var picker = new ColorDialog { Color = canvasBgSwatch.SwatchColor, FullOpen = true };
            if (picker.ShowDialog(this) != DialogResult.OK) return;
            Apply(Document with { Background = picker.Color.ToArgb() & 0xffffff });
        };
        AddLabeledRow(bgGrid, "Plátno", canvasBgSwatch);

        canvasViewMode = new FluentComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList, DropDownWidth = 180, Height = 30,
            AccessibleName = "Režim zobrazení listu"
        };
        canvasViewMode.Items.AddRange(["Kompaktní", "Standardní", "Rozšířený"]);
        canvasViewMode.SelectionChangeCommitted += (_, _) =>
        {
            if (syncing) return;
            var mode = canvasViewMode.SelectedIndex switch
            {
                0 => ViewMode.Compact,
                2 => ViewMode.Expanded,
                _ => ViewMode.Standard
            };
            SetViewMode(mode);
        };
        AddLabeledRow(bgGrid, "Zobrazení", canvasViewMode);

        canvasGridToggle = new FluentToggle { Text = "", AccessibleName = "Bodová mřížka", AutoSize = false, Height = 26 };
        canvasGridToggle.CheckedChanged += (_, _) =>
        {
            if (syncing) return;
            SetGridVisible(canvasGridToggle.Checked);
        };
        AddLabeledRow(bgGrid, "Mřížka", canvasGridToggle);

        canvasMinimapToggle = new FluentToggle { Text = "", AccessibleName = "Minimapa", AutoSize = false, Height = 26 };
        canvasMinimapToggle.CheckedChanged += (_, _) =>
        {
            if (syncing) return;
            SetMinimapVisible(canvasMinimapToggle.Checked);
        };
        AddLabeledRow(bgGrid, "Minimapa", canvasMinimapToggle);

        // Sheet info section
        var infoGrid = CreateSection(ctxCanvas, "Informace o listu", out _);
        canvasStatsLabel = new WrapLabel { Dock = DockStyle.Fill, Padding = new(0, 2, 0, 4) };
        infoGrid.Controls.Add(canvasStatsLabel);
        infoGrid.SetColumnSpan(canvasStatsLabel, 2);

        BuildFallbackInspectorGalleries();
    }

    private void BuildFallbackInspectorGalleries()
    {
        // Replaced by visual galleries in MM-UX-04 when BuildGalleries() runs.
        if (inspectorStructureSlot.Controls.Count > 0) return;
        var table = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2 };
        table.ColumnStyles.Add(new(SizeType.Percent, 50));
        table.ColumnStyles.Add(new(SizeType.Percent, 50));
        foreach (Structure mode in Enum.GetValues<Structure>())
        {
            var m = mode;
            var btn = new FluentButton { Text = ShortStructureName(m), Dock = DockStyle.Fill, Height = 30, Margin = new(2) };
            btn.Click += (_, _) => SwitchStructure(m);
            table.Controls.Add(btn);
        }
        inspectorStructureSlot.Controls.Add(table);
    }

    private void BuildNodesContext()
    {
        // Multi-node quick action bar (only shown for 2+ nodes)
        multiNodeBar = new Panel { Dock = DockStyle.Top, AutoSize = true, Padding = new(0, 0, 0, 8) };
        var multiFlow = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1 };
        multiRelationButton = new FluentButton { Text = "Přidat / odebrat vztah", Dock = DockStyle.Fill, Height = 30, Margin = new(0, 0, 0, 4) };
        multiRelationButton.Click += (_, _) => ToggleSelectedRelation();
        var foldBtn = new FluentButton { Text = "Sbalit / rozbalit větve", Dock = DockStyle.Fill, Height = 30, Margin = new(0, 0, 0, 2) };
        foldBtn.Click += (_, _) => Fold();
        multiFlow.Controls.Add(multiRelationButton);
        var multiBoundaryButton = new FluentButton { Text = "Přidat ohraničení", Dock = DockStyle.Fill, Height = 30 };
        multiBoundaryButton.Click += (_, _) => CreateGraphic(GraphicKind.Boundary, false);
        multiFlow.Controls.Add(multiBoundaryButton);
        multiSummaryButton = new FluentButton { Text = "Přidat souhrn", Dock = DockStyle.Fill, Height = 30 };
        tips.SetToolTip(multiSummaryButton, "Vyberte alespoň dva souvislé sourozence se stejným rodičem.");
        multiSummaryButton.Click += (_, _) => CreateGraphic(GraphicKind.Summary, false);
        multiFlow.Controls.Add(multiSummaryButton);
        multiFlow.Controls.Add(foldBtn);
        multiNodeBar.Controls.Add(multiFlow);
        ctxNodes.Controls.Add(multiNodeBar);

        void SetOverride(StyleOverride ov)
        {
            if (syncing || selected.Count == 0 || ov.IsEmpty) return;
            ApplyStyleOverrideToSelection(ov);
        }

        void AddChoice(TableLayoutPanel grid, string label, string[] items, Func<Style, int> read, Func<int, StyleOverride> makeOverride)
        {
            var c = new FluentComboBox { DropDownStyle = ComboBoxStyle.DropDownList, DropDownWidth = 210, Height = 30 };
            c.Items.AddRange(items);
            c.SelectionChangeCommitted += (_, _) => SetOverride(makeOverride(c.SelectedIndex));
            styleBindings.Add(s => Fill(c, items, Math.Clamp(read(s), 0, items.Length - 1)));
            AddLabeledRow(grid, label, c);
        }

        void AddNumber(TableLayoutPanel grid, string label, int min, int max, Func<Style, int> read, Func<int, StyleOverride> makeOverride)
        {
            var box = new ThemedNumberBox(min, max, label);
            themedNumbers.Add(box);
            box.Input.ValueChanged += (_, _) => SetOverride(makeOverride((int)box.Input.Value));
            styleBindings.Add(s => box.Input.Value = Math.Clamp(read(s), min, max));
            AddLabeledRow(grid, label, box);
        }

        void AddSwatch(TableLayoutPanel grid, string label, Func<Style, int> read, Func<int, StyleOverride> makeOverride)
        {
            var sw = new ColorSwatchButton { AccessibleName = label };
            styleBindings.Add(s => sw.Rgb = read(s));
            sw.Click += (_, _) =>
            {
                using var picker = new ColorDialog { Color = sw.SwatchColor, FullOpen = true };
                if (picker.ShowDialog(this) != DialogResult.OK) return;
                SetOverride(makeOverride(picker.Color.ToArgb() & 0xffffff));
            };
            AddLabeledRow(grid, label, sw);
        }

        // Section 0: Icon, Preset & Style Inheritance (MM-GS)
        var gsGrid = CreateSection(ctxNodes, "Ikona, preset a dědění", out _, topDivider: false);

        nodeIconButton = new FluentButton { Text = "Vybrat ikonu…", Dock = DockStyle.Fill, Height = 30, AccessibleName = "Knihovna ikon" };
        nodeIconButton.Click += (_, _) => OpenIconGallery();
        AddLabeledRow(gsGrid, "Graf. ikona", nodeIconButton);

        nodePresetCombo = new FluentComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList, DropDownWidth = 210, Height = 30,
            AccessibleName = "Preset uzlu"
        };
        nodePresetCombo.SelectionChangeCommitted += (_, _) =>
        {
            if (syncing || nodePresetCombo.SelectedIndex <= 0) return;
            var all = AllNodePresets().ToArray();
            int idx = nodePresetCombo.SelectedIndex - 1;
            if (idx >= 0 && idx < all.Length) ApplyNodePreset(all[idx]);
        };
        AddLabeledRow(gsGrid, "Preset", nodePresetCombo);

        styleScopeCombo = new FluentComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList, DropDownWidth = 210, Height = 30,
            AccessibleName = "Rozsah úprav stylu"
        };
        styleScopeCombo.Items.AddRange(["Vybraný uzel", "Celá větev", "Celá úroveň", "Celá mapa"]);
        styleScopeCombo.SelectedIndex = 0;
        styleScopeCombo.SelectionChangeCommitted += (_, _) =>
        {
            styleScope = styleScopeCombo.SelectedIndex switch
            {
                1 => StyleEditScope.Branch,
                2 => StyleEditScope.Level,
                3 => StyleEditScope.Map,
                _ => StyleEditScope.Node
            };
        };
        AddLabeledRow(gsGrid, "Rozsah stylu", styleScopeCombo);

        var gsActions = new WrapRow { Dock = DockStyle.Fill, Margin = new(0, 2, 0, 2) };
        resetInheritedBtn = new FluentButton { Text = "Obnovit dědění", AutoSize = true, Height = 28 };
        resetInheritedBtn.Click += (_, _) => ResetInheritedStyle();
        var savePresetBtn = new FluentButton { Text = "Uložit preset…", AutoSize = true, Height = 28 };
        savePresetBtn.Click += (_, _) => SaveSelectionAsPreset();
        var managePresetsBtn = new FluentButton { Text = "Presety…", AutoSize = true, Height = 28 };
        managePresetsBtn.Click += (_, _) => ManageCustomPresets();
        copyFormatBtn = new FluentButton { Text = "Kopírovat styl", AutoSize = true, Height = 28 };
        copyFormatBtn.Click += (_, _) => CopyNodeFormatting();
        pasteFormatBtn = new FluentButton { Text = "Vložit styl", AutoSize = true, Height = 28, Enabled = false };
        pasteFormatBtn.Click += (_, _) => PasteNodeFormatting();
        gsActions.Controls.AddRange([resetInheritedBtn, savePresetBtn, managePresetsBtn, copyFormatBtn, pasteFormatBtn]);
        gsGrid.Controls.Add(gsActions);
        gsGrid.SetColumnSpan(gsActions, 2);

        mixedStyleHint = new WrapLabel
        {
            Dock = DockStyle.Fill, Padding = new(0, 2, 0, 2),
            Font = new Font("Segoe UI", 8.2f, FontStyle.Italic), Visible = false
        };
        gsGrid.Controls.Add(mixedStyleHint);
        gsGrid.SetColumnSpan(mixedStyleHint, 2);

        // Section 1: Node Appearance
        var lookGrid = CreateSection(ctxNodes, "Vzhled uzlu", out _);
        AddChoice(lookGrid, "Tvar", ["Zaoblený", "Obdélník", "Kapsle", "Elipsa"], s => (int)s.Shape, i => new StyleOverride { Shape = (Shape)i });
        AddSwatch(lookGrid, "Výplň", s => s.Fill, v => new StyleOverride { Fill = v });
        AddNumber(lookGrid, "Krytí (%)", 0, 100, s => s.Opacity, v => new StyleOverride { Opacity = v });
        AddSwatch(lookGrid, "Obrys", s => s.Border, v => new StyleOverride { Border = v });
        AddNumber(lookGrid, "Síla obrysu", 0, 12, s => s.Weight, v => new StyleOverride { Weight = v });
        AddChoice(lookGrid, "Čára", ["Plná", "Čárkovaná", "Tečkovaná"], s => (int)s.Stroke, i => new StyleOverride { Stroke = (Stroke)i });

        // Section 2: Typography & Text
        var textGrid = CreateSection(ctxNodes, "Písmo a text", out _);
        var fonts = FontFamily.Families.Select(f => f.Name).Order().ToArray();
        AddChoice(textGrid, "Písmo", fonts, s => Math.Max(0, Array.IndexOf(fonts, s.Family)), i => new StyleOverride { Family = fonts[i] });
        AddNumber(textGrid, "Velikost", 8, 96, s => s.Size, v => new StyleOverride { Size = v });
        AddSwatch(textGrid, "Text", s => s.Ink, v => new StyleOverride { Ink = v });

        var formatRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new(0, 2, 0, 3) };
        boldButton = new ToolActionButton(UiIcon.None, "B", "Tučně")
        {
            Width = 34, Height = 30, Font = new Font("Segoe UI", 9.5f, FontStyle.Bold)
        };
        tips.SetToolTip(boldButton, "Tučně");
        boldButton.Click += (_, _) =>
        {
            if (selected.Count > 0 && scene.Boxes.TryGetValue(Primary, out var b))
                SetOverride(new StyleOverride { Bold = !b.ResolvedStyle.Bold });
        };
        italicButton = new ToolActionButton(UiIcon.None, "I", "Kurzíva")
        {
            Width = 34, Height = 30, Font = new Font("Segoe UI", 9.5f, FontStyle.Italic)
        };
        tips.SetToolTip(italicButton, "Kurzíva");
        italicButton.Click += (_, _) =>
        {
            if (selected.Count > 0 && scene.Boxes.TryGetValue(Primary, out var b))
                SetOverride(new StyleOverride { Italic = !b.ResolvedStyle.Italic });
        };
        styleBindings.Add(s => { boldButton.Active = s.Bold; italicButton.Active = s.Italic; });
        formatRow.Controls.AddRange([boldButton, italicButton]);
        AddLabeledRow(textGrid, "Styl písma", formatRow);

        AddChoice(textGrid, "Zarovnání", ["Vlevo", "Na střed", "Vpravo"], s => (int)s.Align, i => new StyleOverride { Align = (Alignment)i });

        var wrapToggle = new FluentToggle { Text = "", AccessibleName = "Zalamovat", AutoSize = false, Height = 26 };
        wrapToggle.CheckedChanged += (_, _) => SetOverride(new StyleOverride { Wrap = wrapToggle.Checked });
        styleBindings.Add(s => wrapToggle.Checked = s.Wrap);
        AddLabeledRow(textGrid, "Zalamovat", wrapToggle);
        AddNumber(textGrid, "Odsazení", 0, 64, s => s.Padding, v => new StyleOverride { Padding = v });

        // Section 3: Connectors
        var linkGrid = CreateSection(ctxNodes, "Spojnice", out _);
        AddChoice(linkGrid, "Spojnice", ["Křivka", "Přímá", "Lomená"], s => (int)s.Link, i => new StyleOverride { Link = (Link)i });
        AddSwatch(linkGrid, "Barva linky", s => s.Line, v => new StyleOverride { Line = v });
        AddNumber(linkGrid, "Síla linky", 1, 12, s => s.Thickness, v => new StyleOverride { Thickness = v });

        // Section 3b: Branch layout override (MM-DS-03)
        var branchGrid = CreateSection(ctxNodes, "Rozložení větve", out _);
        branchLayoutCombo = new FluentComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList, DropDownWidth = 210, Height = 30,
            AccessibleName = "Rozložení vybrané větve"
        };
        branchLayoutCombo.Items.AddRange([
            "Dědit (výchozí)",
            StructureRules.DisplayName(Structure.Mind),
            StructureRules.DisplayName(Structure.Tree),
            StructureRules.DisplayName(Structure.Organization)
        ]);
        branchLayoutCombo.SelectionChangeCommitted += (_, _) =>
        {
            if (syncing || selected.Count == 0 || !StructureRules.SupportsBranchLayout(Document.Layout)) return;
            Structure? chosen = branchLayoutCombo.SelectedIndex switch
            {
                1 => Structure.Mind,
                2 => Structure.Tree,
                3 => Structure.Organization,
                _ => null
            };
            Apply(Document.Change(selected, n => n with { BranchLayout = chosen }));
        };
        AddLabeledRow(branchGrid, "Větev", branchLayoutCombo);

        branchLayoutReset = new FluentButton
        {
            Text = "Obnovit dědění", Dock = DockStyle.Fill, Height = 28, Margin = new(0, 2, 0, 2),
            AccessibleName = "Obnovit zděděné rozložení větve"
        };
        branchLayoutReset.Click += (_, _) =>
        {
            if (selected.Count == 0) return;
            Apply(Document.Change(selected, n => n with { BranchLayout = null }));
        };
        branchGrid.Controls.Add(branchLayoutReset);
        branchGrid.SetColumnSpan(branchLayoutReset, 2);

        branchLayoutNote = new WrapLabel
        {
            Dock = DockStyle.Fill, Padding = new(0, 2, 0, 4),
            Font = new Font("Segoe UI", 8.5f), Visible = false
        };
        branchGrid.Controls.Add(branchLayoutNote);
        branchGrid.SetColumnSpan(branchLayoutNote, 2);

        // Section 4: Direct Node Content (shown only when selected.Count == 1)
        var contentGrid = CreateSection(ctxNodes, "Obsah tématu", out contentSection);

        contentIcon = new FluentComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Height = 30 };
        contentIcon.Items.AddRange(["Žádná", "Hvězda", "Vlajka", "Nápad", "Srdce", "Otázka", "Varování"]);
        contentIcon.SelectionChangeCommitted += (_, _) => ApplyNodeContent(n => n with { Icon = (Symbol)contentIcon.SelectedIndex });
        AddLabeledRow(contentGrid, "Ikona", contentIcon);

        contentPriority = new FluentComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Height = 30 };
        contentPriority.Items.AddRange(["Žádná", "1", "2", "3", "4", "5"]);
        contentPriority.SelectionChangeCommitted += (_, _) => ApplyNodeContent(n => n with { Priority = contentPriority.SelectedIndex });
        AddLabeledRow(contentGrid, "Priorita", contentPriority);

        contentDone = new FluentComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Height = 30 };
        contentDone.Items.AddRange(["Žádné", "Nesplněno", "Splněno"]);
        contentDone.SelectionChangeCommitted += (_, _) => ApplyNodeContent(n => n with
        {
            Done = contentDone.SelectedIndex == 0 ? null : contentDone.SelectedIndex == 2
        });
        AddLabeledRow(contentGrid, "Zaškrtávátko", contentDone);

        contentNote = new RichNoteEditor { Height = 124, Margin = new(0, 2, 0, 3) };
        contentNote.ContentModified += (_, _) => { if (!syncing) { contentTextDirty = true; timer.Start(); } };
        contentNote.CommitRequested += (_, _) => CommitInspectorContent();
        AddLabeledRow(contentGrid, "Poznámka", contentNote);

        var linkPanel = new Panel { Height = 32, Margin = new(0, 2, 0, 3) };
        contentOpenLink = new ToolActionButton(UiIcon.OpenLink, "", "Otevřít odkaz") { Dock = DockStyle.Right, Width = 32, Height = 30 };
        tips.SetToolTip(contentOpenLink, "Otevřít odkaz");
        contentOpenLink.Click += (_, _) => { CommitInspectorContent(); OpenLink(); };
        contentLink = new FluentTextBox
        {
            Dock = DockStyle.Fill, MaxLength = 4096, PlaceholderText = "https://… nebo soubor",
            AccessibleName = "Odkaz", Height = 30
        };
        contentLink.TextChanged += (_, _) =>
        {
            if (!syncing) contentTextDirty = true;
            contentOpenLink.Enabled = !string.IsNullOrWhiteSpace(contentLink.Text);
        };
        contentLink.Leave += (_, _) => CommitInspectorContent();
        contentLink.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; CommitInspectorContent(); }
        };
        linkPanel.Controls.Add(contentLink);
        linkPanel.Controls.Add(contentOpenLink);
        AddLabeledRow(contentGrid, "Odkaz", linkPanel);

        // Image row with live thumbnail preview + insert/replace/remove
        var imgContainer = new Panel { Dock = DockStyle.Fill, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Margin = new(0, 2, 0, 2) };
        contentPreview = new PictureBox
        {
            Dock = DockStyle.Top, Height = 72, SizeMode = PictureBoxSizeMode.Zoom, Visible = false,
            Margin = new(0, 0, 0, 4), AccessibleName = "Náhled obrázku"
        };
        var imgButtons = new WrapRow { Dock = DockStyle.Top };
        contentImageAdd = new FluentButton { Text = "Vložit…", AutoSize = true, Height = 28 };
        contentImageRemove = new FluentButton { Text = "Odebrat", AutoSize = true, Height = 28 };
        contentImageAdd.Click += (_, _) => PickNodeImage();
        contentImageRemove.Click += (_, _) => RemoveNodeImage();
        imgButtons.Controls.AddRange([contentImageAdd, contentImageRemove]);
        imgContainer.Controls.Add(imgButtons);
        imgContainer.Controls.Add(contentPreview);
        AddLabeledRow(contentGrid, "Obrázek", imgContainer);

        // MM-NC-01: Subtitle, status, progress, tags & custom fields
        BuildNodeContentSections();

        // Keep multiNodeBar at top visually
        ctxNodes.Controls.SetChildIndex(multiNodeBar, ctxNodes.Controls.Count - 1);
    }

    private void BuildRelationContext()
    {
        var grid = CreateSection(ctxRelation, "Vlastnosti vztahu", out _, topDivider: false);
        relationFromLabel = new Label { Dock = DockStyle.Fill, AutoEllipsis = true, Height = 24, TextAlign = ContentAlignment.MiddleLeft };
        relationToLabel = new Label { Dock = DockStyle.Fill, AutoEllipsis = true, Height = 24, TextAlign = ContentAlignment.MiddleLeft };
        AddLabeledRow(grid, "Od tématu", relationFromLabel);
        AddLabeledRow(grid, "K tématu", relationToLabel);

        relationLabel = new FluentTextBox { MaxLength = 4096, Height = 30 };
        relationLabel.TextChanged += (_, _) => { if (!syncing) timer.Start(); };
        relationLabel.Leave += (_, _) => EditRelation(r => r with { Label = relationLabel.Text });
        relationLabel.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; EditRelation(r => r with { Label = relationLabel.Text }); } };
        AddLabeledRow(grid, "Popisek", relationLabel);
        relationColor = new ColorSwatchButton();
        relationColor.Click += (_, _) =>
        {
            using var picker = new ColorDialog { Color = relationColor.SwatchColor, FullOpen = true };
            if (picker.ShowDialog(this) == DialogResult.OK) EditRelation(r => r with { Color = picker.Color.ToArgb() & 0xffffff });
        };
        AddLabeledRow(grid, "Barva", relationColor);
        relationWidth = new ThemedNumberBox(1, 12, "Síla linky");
        themedNumbers.Add(relationWidth);
        relationWidth.Input.ValueChanged += (_, _) => { if (!syncing) timer.Start(); };
        relationWidth.Input.Validated += (_, _) => EditRelation(r => r with { Thickness = (int)relationWidth.Input.Value });
        AddLabeledRow(grid, "Síla linky", relationWidth);
        relationStroke = new FluentComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Height = 30 };
        relationStroke.Items.AddRange(["Plná", "Čárkovaná", "Tečkovaná"]);
        relationStroke.SelectionChangeCommitted += (_, _) => EditRelation(r => r with { Stroke = (Stroke)relationStroke.SelectedIndex });
        AddLabeledRow(grid, "Čára", relationStroke);
        relationArrows = new FluentComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Height = 30 };
        relationArrows.Items.AddRange(["Bez šipky", "Na začátku", "Na konci", "Na obou koncích"]);
        relationArrows.SelectionChangeCommitted += (_, _) => EditRelation(r => r with { Arrows = (ArrowEnds)relationArrows.SelectedIndex });
        AddLabeledRow(grid, "Šipky", relationArrows);

        relationPresetCombo = new FluentComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList, DropDownWidth = 210, Height = 30,
            AccessibleName = "Preset vztahu"
        };
        relationPresetCombo.SelectionChangeCommitted += (_, _) =>
        {
            if (syncing || relationPresetCombo.SelectedIndex <= 0) return;
            var all = AllRelationPresets().ToArray();
            int idx = relationPresetCombo.SelectedIndex - 1;
            if (idx >= 0 && idx < all.Length) EditRelation(all[idx].ApplyToRelation);
        };
        AddLabeledRow(grid, "Preset vztahu", relationPresetCombo);

        var relPresetRow = new WrapRow { Dock = DockStyle.Fill, Margin = new(0, 2, 0, 4) };
        var saveRelPresetBtn = new FluentButton { Text = "Uložit preset…", AutoSize = true, Height = 28 };
        var manageRelPresetsBtn = new FluentButton { Text = "Presety…", AutoSize = true, Height = 28 };
        saveRelPresetBtn.Click += (_, _) => SaveRelationAsPreset();
        manageRelPresetsBtn.Click += (_, _) => ManageCustomPresets();
        relPresetRow.Controls.AddRange([saveRelPresetBtn, manageRelPresetsBtn]);
        grid.Controls.Add(relPresetRow);
        grid.SetColumnSpan(relPresetRow, 2);

        var swapBtn = new FluentButton { Text = "Prohodit směr", Dock = DockStyle.Fill, Height = 30, Margin = new(0, 8, 0, 4) };
        swapBtn.Click += (_, _) => ReverseSelectedRelation();
        grid.Controls.Add(swapBtn);
        grid.SetColumnSpan(swapBtn, 2);

        var deleteBtn = new FluentButton { Text = "Odstranit vztah (Del)", Dock = DockStyle.Fill, Height = 30, Margin = new(0, 0, 0, 2) };
        deleteBtn.Click += (_, _) => DeleteSelectedRelation();
        grid.Controls.Add(deleteBtn);
        grid.SetColumnSpan(deleteBtn, 2);
    }

    private void EditRelation(Func<Relation, Relation> edit)
    {
        if (syncing || selectedRelation is not { } old || !Document.Relations.Contains(old)) return;
        var updated = edit(old);
        if (updated == old) return;
        selectedRelation = updated;
        if (!Apply(Document with { Relations = Document.Relations.Select(r => r == old ? updated : r).ToArray() }))
            selectedRelation = old;
    }

    private Color ModuleIdentityForMastermind() => RadimHub.VisualIdentity.ModuleIdentity.For("Mastermind").AccentFor(darkTheme);

    private void BuildGraphicContext()
    {
        var grid = CreateSection(ctxGraphic, "Vlastnosti objektu", out _, topDivider: false);
        graphicText = new FluentTextBox { MaxLength = 4096, Height = 30 };
        graphicText.TextChanged += (_, _) => { if (!syncing) timer.Start(); };
        graphicText.Leave += (_, _) => EditGraphic(g => g with { Text = graphicText.Text });
        graphicText.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; EditGraphic(g => g with { Text = graphicText.Text }); } };
        AddLabeledRow(grid, "Text", graphicText);
        ColorSwatchButton Swatch(string label, Func<Style, int, Style> set)
        {
            var sw = new ColorSwatchButton();
            sw.Click += (_, _) =>
            {
                using var picker = new ColorDialog { Color = sw.SwatchColor, FullOpen = true };
                if (picker.ShowDialog(this) == DialogResult.OK) EditGraphic(g => g with { Style = set(g.Style, picker.Color.ToArgb() & 0xffffff) });
            };
            AddLabeledRow(grid, label, sw);
            return sw;
        }
        ThemedNumberBox Number(string label, int min, int max, Func<Style, int, Style> set)
        {
            var box = new ThemedNumberBox(min, max, label + " objektu");
            themedNumbers.Add(box);
            box.Input.ValueChanged += (_, _) => { if (!syncing) timer.Start(); };
            box.Input.Validated += (_, _) => EditGraphic(g => g with { Style = set(g.Style, (int)box.Input.Value) });
            AddLabeledRow(grid, label, box);
            return box;
        }
        graphicFill = Swatch("Výplň", (s, v) => s with { Fill = v });
        graphicOpacity = Number("Krytí (%)", 0, 100, (s, v) => s with { Opacity = v });
        graphicBorder = Swatch("Obrys", (s, v) => s with { Border = v });
        graphicWeight = Number("Síla obrysu", 0, 12, (s, v) => s with { Weight = v });
        graphicInk = Swatch("Barva textu", (s, v) => s with { Ink = v });
        graphicSize = Number("Velikost", 8, 96, (s, v) => s with { Size = v });
        graphicFont = new FluentComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Height = 30 };
        graphicFont.Items.AddRange(FontFamily.Families.Select(f => f.Name).Order().Cast<object>().ToArray());
        graphicFont.SelectionChangeCommitted += (_, _) => EditGraphic(g => g with { Style = g.Style with { Family = graphicFont.SelectedItem?.ToString() ?? g.Style.Family } });
        AddLabeledRow(grid, "Písmo", graphicFont);
        graphicBold = new FluentToggle { Height = 26, AutoSize = false };
        graphicBold.CheckedChanged += (_, _) => EditGraphic(g => g with { Style = g.Style with { Bold = graphicBold.Checked } });
        AddLabeledRow(grid, "Tučně", graphicBold);
        graphicItalic = new FluentToggle { Height = 26, AutoSize = false };
        graphicItalic.CheckedChanged += (_, _) => EditGraphic(g => g with { Style = g.Style with { Italic = graphicItalic.Checked } });
        AddLabeledRow(grid, "Kurzíva", graphicItalic);
        graphicLine = Swatch("Spojnice", (s, v) => s with { Line = v });
        graphicThickness = Number("Síla spojnice", 1, 12, (s, v) => s with { Thickness = v });
        graphicStroke = new FluentComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Height = 30 };
        graphicStroke.Items.AddRange(["Plná", "Čárkovaná", "Tečkovaná"]);
        graphicStroke.SelectionChangeCommitted += (_, _) => EditGraphic(g => g with { Style = g.Style with { Stroke = (Stroke)graphicStroke.SelectedIndex } });
        AddLabeledRow(grid, "Čára", graphicStroke);
        graphicShape = new FluentComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Height = 30 };
        graphicShape.Items.AddRange(["Zaoblený", "Obdélník"]);
        graphicShape.SelectionChangeCommitted += (_, _) => EditGraphic(g => g with { Style = g.Style with { Shape = (Shape)graphicShape.SelectedIndex } });
        AddLabeledRow(grid, "Tvar", graphicShape);
        graphicMembers = new FluentButton { Text = "Upravit členství…", Dock = DockStyle.Fill, Height = 30 };
        graphicMembers.Click += (_, _) => EditGraphicMembers();
        grid.Controls.Add(graphicMembers);
        grid.SetColumnSpan(graphicMembers, 2);
        var remove = new FluentButton { Text = "Odstranit objekt (Del)", Dock = DockStyle.Fill, Height = 30 };
        remove.Click += (_, _) => DeleteGraphic();
        grid.Controls.Add(remove);
        grid.SetColumnSpan(remove, 2);
    }

    private void ApplyNodeContent(Func<Node, Node> edit)
    {
        if (syncing || selected.Count != 1) return;
        CommitInspectorContent();
        var id = Primary;
        if (!scene.Boxes.ContainsKey(id)) return;
        var next = Document.Change([id], edit);
        try
        {
            MapFile.CheckContentSize(next, source);
            Apply(next);
        }
        catch (Exception e) when (MapFile.Expected(e)) { Warn(e.Message); SyncInspector(); }
    }

    private void PickNodeImage()
    {
        if (selected.Count != 1) return;
        CommitInspectorContent();
        using var picker = new OpenFileDialog { Filter = "Obrázky PNG a JPEG|*.png;*.jpg;*.jpeg" };
        if (picker.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            LocalStoragePath.Require(picker.FileName);
            using var input = File.OpenRead(picker.FileName);
            if (input.Length is <= 0 or > MapFile.Limit) throw new InvalidDataException("Obrázek překračuje limit 16 MiB.");
            var bytes = new byte[input.Length];
            input.ReadExactly(bytes);
            var pic = Picture.Load(bytes);
            ApplyNodeContent(n => n with { Picture = pic, HasPicture = true });
        }
        catch (Exception e) when (MapFile.Expected(e)) { Warn(e.Message); }
    }

    private void RemoveNodeImage()
    {
        if (selected.Count != 1) return;
        ApplyNodeContent(n => n with { Picture = null, HasPicture = false });
    }

    private Map PendingGraphicInspector(Map map)
    {
        if (selectedGraphic is Guid id && map.Graphics.FirstOrDefault(g => g.Id == id) is { } graphic && graphicText != null)
        {
            var updated = graphic;
            if (graphicText.ContainsFocus) updated = updated with { Text = graphicText.Text };
            if (graphicOpacity.ContainsFocus) updated = updated with { Style = updated.Style with { Opacity = (int)graphicOpacity.Input.Value } };
            if (graphicWeight.ContainsFocus) updated = updated with { Style = updated.Style with { Weight = (int)graphicWeight.Input.Value } };
            if (graphicSize.ContainsFocus) updated = updated with { Style = updated.Style with { Size = (int)graphicSize.Input.Value } };
            if (graphicThickness.ContainsFocus) updated = updated with { Style = updated.Style with { Thickness = (int)graphicThickness.Input.Value } };
            if (updated != graphic) return map with { Graphics = map.Graphics.Select(g => g.Id == id ? updated : g).ToArray() };
        }
        if (selectedRelation is { } relation && map.Relations.Contains(relation) && relationLabel != null)
        {
            var updated = relation;
            if (relationLabel.ContainsFocus) updated = updated with { Label = relationLabel.Text };
            if (relationWidth.ContainsFocus) updated = updated with { Thickness = (int)relationWidth.Input.Value };
            if (updated != relation) return map with { Relations = map.Relations.Select(r => r == relation ? updated : r).ToArray() };
        }
        return PendingMetaInspector(map);
    }

    internal void CommitInspectorContent(bool includeGraphic = true)
    {
        if (syncing) return;
        if (includeGraphic)
        {
            CommitMetaContent(true, true);
            var pending = PendingGraphicInspector(Document);
            if (!ReferenceEquals(pending, Document))
            {
                var previousRelation = selectedRelation;
                if (selectedRelation is { } selected && pending.Relations.FirstOrDefault(r => r.From == selected.From && r.To == selected.To) is { } updated)
                    selectedRelation = updated;
                if (!Apply(pending)) selectedRelation = previousRelation;
            }
        }
        if (!contentTextDirty || contentBoundNodeId is not Guid nodeId) return;
        contentTextDirty = false;
        var current = Document.Nodes.FirstOrDefault(n => n.Id == nodeId);
        if (current == null) return;
        contentNote.ExtractNote(out string noteText, out RichNote? richNote);
        string linkText = contentLink.Text.Trim();
        if (current.Note == noteText && Equals(current.RichNote, richNote) && current.Link == linkText) return;
        var next = Document.Change([nodeId], n => n with { Note = noteText, RichNote = richNote, Link = linkText });
        try
        {
            MapFile.CheckContentSize(next, source);
            Apply(next);
        }
        catch (Exception e) when (MapFile.Expected(e)) { Warn(e.Message); }
    }

    /// <summary>
    /// Položky mění, jen když se liší; zavřené pole se po jejich výměně musí celé překreslit.
    /// </summary>
    private static void Fill(FluentComboBox combo, string[] items, int index)
    {
        if (!combo.Items.Cast<string>().SequenceEqual(items))
        {
            combo.Items.Clear();
            combo.Items.AddRange(items);
        }
        if (combo.SelectedIndex != index) combo.SelectedIndex = index;
        combo.Invalidate();
    }

    private void SyncInspector()
    {
        if (inspectorHeading == null || canvasBgSwatch == null) return;
        syncing = true;
        try
        {
            if (selectedGraphic is Guid graphicId && Document.Graphics.FirstOrDefault(g => g.Id == graphicId) is { } graphic)
            {
                inspectorHeading.Text = graphic.Kind switch { GraphicKind.Boundary => "Ohraničení", GraphicKind.Summary => "Souhrn", _ => "Komentář" };
                ctxGraphic.Visible = true;
                ctxCanvas.Visible = ctxNodes.Visible = ctxRelation.Visible = false;
                graphicText.Text = graphic.Text;
                graphicFill.Rgb = graphic.Style.Fill;
                graphicBorder.Rgb = graphic.Style.Border;
                graphicInk.Rgb = graphic.Style.Ink;
                graphicOpacity.Input.Value = graphic.Style.Opacity;
                graphicWeight.Input.Value = graphic.Style.Weight;
                graphicSize.Input.Value = graphic.Style.Size;
                graphicFont.SelectedItem = graphic.Style.Family;
                if (graphicFont.SelectedIndex < 0 && graphicFont.Items.Count > 0) graphicFont.SelectedIndex = 0;
                graphicBold.Checked = graphic.Style.Bold;
                graphicItalic.Checked = graphic.Style.Italic;
                graphicLine.Rgb = graphic.Style.Line;
                graphicThickness.Input.Value = graphic.Style.Thickness;
                graphicLine.Enabled = graphicThickness.Enabled = graphic.Kind != GraphicKind.Boundary;
                graphicStroke.SelectedIndex = (int)graphic.Style.Stroke;
                graphicShape.SelectedIndex = graphic.Style.Shape == Shape.Rectangle ? 1 : 0;
                graphicMembers.Visible = graphic.Kind != GraphicKind.Callout;
                contentBoundNodeId = null;
                contentTextDirty = false;
            }
            else if (selectedRelation is { } rel && Document.Relations.Contains(rel))
            {
                ctxGraphic.Visible = false;
                inspectorHeading.Text = "Vztah";
                ctxCanvas.Visible = false;
                ctxNodes.Visible = false;
                ctxRelation.Visible = true;
                var fromNode = Document.Nodes.FirstOrDefault(n => n.Id == rel.From);
                var toNode = Document.Nodes.FirstOrDefault(n => n.Id == rel.To);
                relationFromLabel.Text = SingleLine(fromNode?.Text ?? "—");
                relationToLabel.Text = SingleLine(toNode?.Text ?? "—");
                relationLabel.Text = rel.Label;
                relationColor.Rgb = rel.Color;
                relationWidth.Input.Value = rel.Thickness;
                relationStroke.SelectedIndex = (int)rel.Stroke;
                relationArrows.SelectedIndex = (int)rel.Arrows;
                Fill(relationPresetCombo, ["Použít preset…", .. AllRelationPresets().Select(p => p.Name)], 0);
                contentBoundNodeId = null;
                contentTextDirty = false;
            }
            else if (selected.Count == 0)
            {
                ctxGraphic.Visible = false;
                inspectorHeading.Text = "Plátno a list";
                ctxCanvas.Visible = true;
                ctxNodes.Visible = false;
                ctxRelation.Visible = false;
                canvasBgSwatch.Rgb = Document.Background;
                canvasViewMode.SelectedIndex = Document.ViewMode switch
                {
                    ViewMode.Compact => 0,
                    ViewMode.Expanded => 2,
                    _ => 1
                };
                canvasGridToggle.Checked = showGrid;
                canvasMinimapToggle.Checked = showMinimap;
                canvasStatsLabel.Text = $"{Document.Name}  ·  {Document.Nodes.Length} uzlů  ·  {Document.Relations.Length} vztahů" +
                    (Document.Graphics.Length > 0 ? $"  ·  {Document.Graphics.Length} objektů" : "");
                var allPalettes = AllPalettes().ToArray();
                int palIdx = Document.StyleRules?.Palette == null
                    ? 0
                    : Array.FindIndex(allPalettes, p => p.Name.Equals(Document.StyleRules.Palette.Name, StringComparison.CurrentCultureIgnoreCase)) + 1;
                Fill(canvasPaletteCombo, ["Bez palety větví", .. allPalettes.Select(p => p.Name)], Math.Max(0, palIdx));
                RefreshInspectorGalleries();
                contentBoundNodeId = null;
                contentTextDirty = false;
            }
            else
            {
                ctxGraphic.Visible = false;
                bool multi = selected.Count > 1;
                inspectorHeading.Text = multi ? $"Výběr  ·  {selected.Count} uzlů" : "Téma";
                ctxCanvas.Visible = false;
                ctxNodes.Visible = true;
                ctxRelation.Visible = false;
                multiNodeBar.Visible = multi;
                multiRelationButton.Visible = selected.Count == 2;
                multiSummaryButton.Enabled = GraphicMembership.ValidSummary(Document.Active, selected);
                contentSection.Visible = !multi;

                var primaryBox = scene.Boxes[Primary];
                var style = primaryBox.ResolvedStyle;
                foreach (var bind in styleBindings) bind(style);

                nodeIconButton.Text = primaryBox.Node.GraphicIcon != null
                    ? $"Ikona: {primaryBox.Node.GraphicIcon.AccessibleLabel}…"
                    : "Vybrat ikonu…";
                Fill(nodePresetCombo, ["Použít preset…", .. AllNodePresets().Select(p => p.Name)], 0);
                styleScopeCombo.SelectedIndex = styleScope switch
                {
                    StyleEditScope.Branch => 1,
                    StyleEditScope.Level => 2,
                    StyleEditScope.Map => 3,
                    _ => 0
                };
                pasteFormatBtn.Enabled = copiedNodeStyle != null;
                if (multi)
                {
                    var styles = selected.Select(id => scene.Boxes.TryGetValue(id, out var bx) ? bx.ResolvedStyle : style).ToArray();
                    var diffs = new List<string>(6);
                    if (styles.Select(s => s.Fill).Distinct().Count() > 1) diffs.Add("Výplň");
                    if (styles.Select(s => s.Shape).Distinct().Count() > 1) diffs.Add("Tvar");
                    if (styles.Select(s => s.Border).Distinct().Count() > 1) diffs.Add("Obrys");
                    if (styles.Select(s => s.Ink).Distinct().Count() > 1) diffs.Add("Text");
                    if (styles.Select(s => s.Family).Distinct().Count() > 1 || styles.Select(s => s.Size).Distinct().Count() > 1) diffs.Add("Písmo");
                    if (styles.Select(s => s.Bold).Distinct().Count() > 1 || styles.Select(s => s.Italic).Distinct().Count() > 1) diffs.Add("Řez");
                    if (styles.Select(s => s.Line).Distinct().Count() > 1) diffs.Add("Spojnice");
                    mixedStyleHint.Visible = diffs.Count > 0;
                    if (diffs.Count > 0)
                        mixedStyleHint.Text = $"Smíšené hodnoty ({string.Join(", ", diffs)}) — úprava změní jen zvolenou vlastnost.";
                }
                else
                {
                    mixedStyleHint.Visible = false;
                }

                bool branchSupported = StructureRules.SupportsBranchLayout(Document.Layout);
                var primaryBranch = primaryBox.Node.BranchLayout;
                branchLayoutCombo.Enabled = branchSupported;
                branchLayoutCombo.SelectedIndex = primaryBranch switch
                {
                    Structure.Mind => 1,
                    Structure.Tree => 2,
                    Structure.Organization => 3,
                    _ => 0
                };
                bool anyExplicit = selected.Any(id => scene.Boxes.TryGetValue(id, out var b) && b.Node.BranchLayout.HasValue);
                branchLayoutReset.Visible = branchSupported && anyExplicit;
                if (!branchSupported)
                {
                    branchLayoutNote.Text = StructureRules.UnsupportedBranchReason(Document.Layout)
                        + (anyExplicit ? " Uložené nastavení větve zůstává zachováno pro návrat." : "");
                    branchLayoutNote.Visible = true;
                }
                else if (primaryBranch is { } b && !StructureRules.IsValidBranchLayout(b))
                {
                    branchLayoutNote.Text = "Uložené rozložení větve není pro podstrom podporováno; uplatňuje se dědění.";
                    branchLayoutNote.Visible = true;
                }
                else
                {
                    branchLayoutNote.Visible = false;
                }

                if (!multi)
                {
                    var node = primaryBox.Node;
                    bool same = contentBoundNodeId == node.Id;
                    contentBoundNodeId = node.Id;
                    contentTextDirty = false;
                    contentIcon.SelectedIndex = Math.Clamp((int)node.Icon, 0, contentIcon.Items.Count - 1);
                    contentPriority.SelectedIndex = Math.Clamp(node.Priority, 0, contentPriority.Items.Count - 1);
                    contentDone.SelectedIndex = node.Done switch { true => 2, false => 1, null => 0 };
                    contentNote.LoadNote(node.Note, node.RichNote, same);
                    // Mapa má odkaz bez krajních mezer; právě psaná mezera by jinak zmizela a kurzor skočil na začátek.
                    if (contentLink.Text != node.Link && !(same && contentLink.Text.Trim() == node.Link)) contentLink.Text = node.Link;
                    contentOpenLink.Enabled = !string.IsNullOrWhiteSpace(node.Link);
                    UpdateImagePreview(node.Picture);
                }
                else
                {
                    contentBoundNodeId = null;
                    contentTextDirty = false;
                }
                SyncNodeContentSections(multi);
            }
        }
        finally
        {
            syncing = false;
            UpdateFloatingPalette();
        }
    }

    private void UpdateImagePreview(Picture? pic)
    {
        var old = contentPreview.Image;
        contentPreview.Image = null;
        old?.Dispose();
        if (pic != null)
        {
            using var ms = new MemoryStream(pic.Preview);
            using var loaded = Image.FromStream(ms);
            contentPreview.Image = new Bitmap(loaded);
            contentPreview.Visible = true;
            contentImageAdd.Text = "Nahradit…";
            contentImageRemove.Enabled = true;
        }
        else
        {
            contentPreview.Visible = false;
            contentImageAdd.Text = "Vložit…";
            contentImageRemove.Enabled = false;
        }
    }

    private static string SingleLine(string text) => text.Replace('\r', ' ').Replace('\n', ' ').Trim();

    private void ApplyInspectorTheme(ControlTokens tokens, Color accent)
    {
        inspector.BackColor = tokens.Panel;
        inspectorHeader.BackColor = tokens.Panel;
        inspectorHeading.ForeColor = tokens.Text;
        inspectorScroll.BackColor = tokens.Panel;
        inspectorStack.BackColor = tokens.Panel;
        canvasStatsLabel.ForeColor = tokens.Muted;
        contentNote.ApplyTheme(tokens, accent, darkTheme);
        foreach (var h in sectionHeaders) h.ForeColor = tokens.Muted;
        foreach (var s in sectionSeparators) s.BackColor = tokens.Border;
        foreach (var n in themedNumbers) n.ApplyTheme(tokens, accent);
        ApplyNodeContentTheme(tokens, accent);
        PanelScroll.ApplyTheme(inspectorScroll, darkTheme);
        inspectorHeader.Invalidate();
        inspector.Invalidate();
    }
}
