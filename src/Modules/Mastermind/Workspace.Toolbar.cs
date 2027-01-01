using RadimHub.Controls;

namespace RadimHub.Mastermind;

internal sealed partial class Workspace
{
    private readonly Panel toolbar = new() { Dock = DockStyle.Top, Height = 44, Padding = new(0, 0, 0, 1), AccessibleName = "Nástrojová lišta Mastermindu" };
    private readonly FlowLayoutPanel toolbarLeft = new()
    {
        Dock = DockStyle.Left, AutoSize = true, WrapContents = false, Padding = new(6, 6, 4, 5), Margin = Padding.Empty
    };
    private readonly FlowLayoutPanel toolbarRight = new()
    {
        Dock = DockStyle.Right, AutoSize = true, WrapContents = false, Padding = new(4, 6, 8, 5), Margin = Padding.Empty
    };
    private readonly ToolTip tips = new() { ShowAlways = true };
    private readonly ContextMenuStrip fileMenu = new();
    private readonly ContextMenuStrip structureMenu = new();
    private readonly ContextMenuStrip themeMenu = new();
    private readonly ContextMenuStrip sheetMenu = new();
    private readonly ContextMenuStrip graphicMenu = new();
    private readonly ContextMenuStrip viewModeMenu = new();

    private ToolActionButton libraryToggle = null!;
    private ToolActionButton fileButton = null!;
    private ToolActionButton saveButton = null!;
    private ToolActionButton undoButton = null!;
    private ToolActionButton redoButton = null!;
    private ToolActionButton addTopicButton = null!;
    private ToolActionButton addSubtopicButton = null!;
    private ToolActionButton relationButton = null!;
    private ToolActionButton graphicButton = null!;
    private ToolActionButton structureButton = null!;
    private ToolActionButton themeButton = null!;
    private ToolActionButton searchButton = null!;
    private ToolActionButton viewModeButton = null!;
    private ToolActionButton gridButton = null!;
    private ToolActionButton focusButton = null!;
    private ToolActionButton inspectorToggle = null!;
    private readonly List<Panel> toolbarDividers = [];

    private static string StructureName(Structure s) => StructureRules.DisplayName(s, compact: false);

    private static string ShortStructureName(Structure s) => StructureRules.ShortName(s);

    private void BuildToolbar()
    {
        toolbar.Paint += (_, e) =>
        {
            var t = ControlTokens.For(darkTheme);
            using var pen = new Pen(t.Border);
            e.Graphics.DrawLine(pen, 0, toolbar.Height - 1, toolbar.Width, toolbar.Height - 1);
        };
        toolbar.Controls.Add(toolbarRight);
        toolbar.Controls.Add(toolbarLeft);

        ToolActionButton AddTool(FlowLayoutPanel host, UiIcon icon, string label, string accessible, string hint,
            Action click, bool dropDown = false, bool preserveEditing = false)
        {
            var button = new ToolActionButton(icon, label, accessible, dropDown);
            tips.SetToolTip(button, hint);
            if (preserveEditing)
            {
                button.MouseDown += (_, _) => suppressFinishOnLostFocus = true;
                button.Click += (_, _) =>
                {
                    var activeEditor = editing;
                    try
                    {
                        click();
                        if (activeEditor != null && !activeEditor.IsDisposed) activeEditor.Focus();
                    }
                    finally { suppressFinishOnLostFocus = false; }
                };
            }
            else
            {
                button.Click += (_, _) =>
                {
                    Finish();
                    click();
                    if (editing == null && !searchBarVisible) canvas.Focus();
                };
            }
            host.Controls.Add(button);
            return button;
        }

        void Divider(FlowLayoutPanel host)
        {
            var sep = new Panel { Width = 1, Height = 20, Margin = new(5, 6, 5, 6) };
            toolbarDividers.Add(sep);
            host.Controls.Add(sep);
        }

        // Zone 1: Panel & Document
        libraryToggle = AddTool(toolbarLeft, UiIcon.Sidebar, "", "Knihovna map",
            "Zobrazit nebo skrýt panel knihovny (Ctrl+B)", ToggleLibraryPanel, preserveEditing: true);
        fileButton = AddTool(toolbarLeft, UiIcon.File, "Soubor", "Soubor",
            "Soubor, šablony a export", () => ShowFileMenu(), dropDown: true);
        saveButton = AddTool(toolbarLeft, UiIcon.Save, "Uložit", "Uložit",
            "Uložit mapu (Ctrl+S)", () => Save(false));

        Divider(toolbarLeft);

        // Zone 2: History
        undoButton = AddTool(toolbarLeft, UiIcon.Undo, "", "Zpět", "Zpět (Ctrl+Z)", () => Travel(false));
        redoButton = AddTool(toolbarLeft, UiIcon.Redo, "", "Znovu", "Znovu (Ctrl+Y)", () => Travel(true));

        Divider(toolbarLeft);

        // Zone 3: Authoring, Structure & Theme
        addTopicButton = AddTool(toolbarLeft, UiIcon.AddTopic, "Téma", "Přidat hlavní téma",
            "Přidat hlavní téma", () => Add(Document.RootId));
        addSubtopicButton = AddTool(toolbarLeft, UiIcon.AddSubtopic, "Podtéma", "Přidat podtéma",
            "Přidat podtéma (Tab)", () => Add(Primary));
        relationButton = AddTool(toolbarLeft, UiIcon.Relation, "", "Přidat nebo odebrat vztah",
            "Přidat nebo odebrat vztah mezi dvěma vybranými uzly", ToggleSelectedRelation);
        graphicButton = AddTool(toolbarLeft, UiIcon.Sheet, "Objekty", "Grafické objekty",
            "Ohraničení, souhrn a komentář", ShowGraphicMenu, dropDown: true);

        Divider(toolbarLeft);

        structureButton = AddTool(toolbarLeft, UiIcon.Structure, "Mapa", "Struktura mapy",
            "Změnit strukturu aktivního listu", ShowStructurePicker, dropDown: true);
        themeButton = AddTool(toolbarLeft, UiIcon.Theme, "Motiv", "Motivy listu",
            "Vybrat nebo uložit motiv listu", ShowThemePicker, dropDown: true);

        // Zone 4: View & Panels (right-aligned)
        navBackButton = AddTool(toolbarRight, UiIcon.None, "← Zpět", "Zpět na předchozí místo",
            "Vrátit se zpět po prokliku odkazu (Alt+Backspace)", () => NavigateBack(), preserveEditing: true);
        outlineButton = AddTool(toolbarRight, UiIcon.None, "Osnova", "Přepnout osnovu",
            "Přepnout zobrazení Mapa / Osnova (Ctrl+Shift+O)", () => ToggleOutlineMode(), preserveEditing: true);
        filterButton = AddTool(toolbarRight, UiIcon.None, "Filtr", "Filtrovat témata",
            "Filtrovat témata podle stavu, štítku, priority nebo textu (Ctrl+Shift+L)", () => ToggleFilterBar(), preserveEditing: true);
        viewModeButton = AddTool(toolbarRight, UiIcon.None, "Standardní", "Režim zobrazení",
            "Přepnout režim zobrazení listu (Kompaktní / Standardní / Rozšířený)", ShowViewModeMenu, dropDown: true);
        searchButton = AddTool(toolbarRight, UiIcon.Search, "", "Hledat",
            "Hledat v mapě (Ctrl+F)", OpenSearch, preserveEditing: true);
        gridButton = AddTool(toolbarRight, UiIcon.Grid, "", "Bodová mřížka",
            "Zobrazit nebo skrýt bodovou mřížku (Ctrl+G)", ToggleGrid, preserveEditing: true);
        focusButton = AddTool(toolbarRight, UiIcon.Focus, "", "Soustředěný režim",
            "Soustředěný režim (F11 / Ctrl+Shift+F)", ToggleFocusMode, preserveEditing: true);
        inspectorToggle = AddTool(toolbarRight, UiIcon.Inspector, "", "Vlastnosti",
            "Zobrazit nebo skrýt kontextový inspektor (Ctrl+I)", ToggleInspectorPanel, preserveEditing: true);

        BuildFileMenuItems();
        UpdateToolbarDensity();
    }

    private void BuildFileMenuItems()
    {
        fileMenu.Items.Clear();
        void AddItem(string text, Action run) => fileMenu.Items.Add(UiChrome.MenuItem(text, () => { Finish(); run(); }));
        AddItem("Nová mapa\tCtrl+N", () => Replace(false));
        var templates = new ToolStripMenuItem("Nová ze šablony");
        templates.DropDownItems.Add("Galerie šablon…", null, (_, _) => { Finish(); ShowTemplateGallery(); });
        templates.DropDownItems.Add(new ToolStripSeparator());
        foreach (var bt in MapTemplates.BuiltIn)
        {
            var create = bt.Create;
            templates.DropDownItems.Add(bt.Name, null, (_, _) => { Finish(); NewTemplate(create); });
        }
        fileMenu.Items.Add(templates);
        AddItem("Uložit jako šablonu…", SaveCurrentAsTemplate);
        AddItem("Otevřít…\tCtrl+O", () => Replace(true));
        AddItem("Knihovna map…", ShowLibrary);
        fileMenu.Items.Add(new ToolStripSeparator());
        AddItem("Uložit\tCtrl+S", () => Save(false));
        AddItem("Uložit jako…\tCtrl+Shift+S", () => Save(true));
        fileMenu.Items.Add(new ToolStripSeparator());
        AddItem("Tisk…\tCtrl+P", PrintSheet);
        fileMenu.Items.Add(new ToolStripSeparator());
        AddItem("Zavřít mapu\tCtrl+F4", () => CloseSession(active));
        fileMenu.Items.Add(new ToolStripSeparator());
        AddItem("Exportovat balíček stylů…", ExportStylePackage);
        AddItem("Importovat balíček stylů…", ImportStylePackage);
        fileMenu.Items.Add(new ToolStripSeparator());
        AddItem("Export listu do PNG…", () => ExportSheet(false));
        AddItem("Export listu do PDF…", () => ExportSheet(true));
        AddItem("Export listu do SVG…", ExportSvg);
        var exchange = new ToolStripMenuItem("Export obsahu");
        foreach (var format in new[] { ExchangeFormat.Json, ExchangeFormat.Markdown, ExchangeFormat.Opml })
            exchange.DropDownItems.Add(format == ExchangeFormat.Json ? "JSON (celá mapa)…" : $"{Exchange.Name(format)} (osnova listu)…",
                null, (_, _) => { Finish(); ExportExchange(format); });
        fileMenu.Items.Add(exchange);
        AddItem("Import obsahu…", ImportExchange);
    }

    private void ShowFileMenu() => fileMenu.Show(fileButton, new Point(0, fileButton.Height));

    private void ShowGraphicMenu()
    {
        graphicMenu.ShowItemToolTips = true;
        graphicMenu.Items.Clear();
        void Add(string label, bool enabled, Action action, string disabledReason = "")
        {
            var item = graphicMenu.Items.Add(label, null, (_, _) => action());
            item.Enabled = enabled;
            if (!enabled && disabledReason.Length > 0) item.ToolTipText = disabledReason;
        }
        Add("Ohraničení z výběru", selected.Count > 0, () => CreateGraphic(GraphicKind.Boundary, false),
            "Vyberte alespoň jedno téma.");
        Add("Ohraničení větve", selected.Count == 1, () => CreateGraphic(GraphicKind.Boundary, true),
            "Vyberte právě jedno téma.");
        Add("Souhrn", GraphicMembership.ValidSummary(Document.Active, selected), () => CreateGraphic(GraphicKind.Summary, false),
            "Vyberte alespoň dva souvislé sourozence se stejným rodičem.");
        Add("Komentář", selected.Count == 1, () => CreateGraphic(GraphicKind.Callout, false),
            "Vyberte právě jedno téma.");
        graphicMenu.Show(graphicButton, new Point(0, graphicButton.Height));
    }

    private void ShowStructurePicker()
    {
        if (structurePopup != null)
        {
            RefreshStructurePopup();
            structurePopup.Show(structureButton, new Point(0, structureButton.Height));
            return;
        }
        structureMenu.Items.Clear();
        foreach (Structure mode in Enum.GetValues<Structure>())
        {
            var m = mode;
            var item = new ToolStripMenuItem(StructureName(m)) { Checked = Document.Layout == m };
            item.Click += (_, _) => SwitchStructure(m);
            structureMenu.Items.Add(item);
        }
        structureMenu.Show(structureButton, new Point(0, structureButton.Height));
    }

    private void SwitchStructure(Structure mode)
    {
        Finish();
        Apply(Geometry.Switch(Document, mode), true);
        canvas.Focus();
    }

    internal void SwitchStructureVariant(StructureVariant variant)
    {
        Finish();
        Apply(StructureRules.SwitchToVariant(Document, variant), true);
        canvas.Focus();
    }

    private void ShowThemePicker()
    {
        if (themePopup != null)
        {
            RefreshThemePopup();
            themePopup.Show(themeButton, new Point(0, themeButton.Height));
            return;
        }
        while (themeMenu.Items.Count > 0) themeMenu.Items[0].Dispose();
        void Add(string name, MapTheme theme) => themeMenu.Items.Add(name.Replace("&", "&&"),
            null, (_, _) => ApplyThemeToDocument(theme));
        foreach (var (name, theme) in MapTheme.BuiltIn) Add(name, theme);
        themeMenu.Items.Add(new ToolStripSeparator());
        foreach (var item in library.Themes) Add(item.Name, item.Theme);
        themeMenu.Items.Add("Uložit vlastní motiv…", null, (_, _) => SaveCustomTheme());
        themeMenu.Items.Add("Editor motivů…", null, (_, _) => OpenThemeEditor());
        themeMenu.Show(themeButton, new Point(0, themeButton.Height));
    }

    private void ShowViewModeMenu()
    {
        viewModeMenu.Items.Clear();
        foreach (var mode in new[] { ViewMode.Compact, ViewMode.Standard, ViewMode.Expanded })
        {
            var m = mode;
            var item = new ToolStripMenuItem(ViewModeRules.DisplayName(m)) { Checked = Document.ViewMode == m };
            item.Click += (_, _) => SetViewMode(m);
            viewModeMenu.Items.Add(item);
        }
        viewModeMenu.Show(viewModeButton, new Point(0, viewModeButton.Height));
    }

    internal void SetViewMode(ViewMode mode)
    {
        if (Document.ViewMode == mode) return;
        Apply(Document with { ViewMode = mode });
    }

    private void SaveCustomTheme()
    {
        if (AskName("Vlastní motiv", "Název motivu") is not { } name) return;
        if (MapTheme.BuiltIn.Any(t => t.Name.Equals(name, StringComparison.CurrentCultureIgnoreCase)))
        {
            Warn($"Název „{name}“ patří továrnímu motivu a nelze jej přepsat.");
            return;
        }
        bool Same(NamedTheme t) => t.Name.Equals(name, StringComparison.CurrentCultureIgnoreCase);
        if (library.Themes.Any(Same) && MessageBox.Show(this, $"Nahradit motiv „{name}“?", "Mastermind",
            MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
        ChangeLibrary(l =>
        {
            var remaining = l.Themes.Where(t => !Same(t)).ToArray();
            if (remaining.Length >= 64)
                throw new InvalidDataException("Knihovna pojme nejvýše 64 vlastních motivů.");
            return l with { Themes = [.. remaining, new(name, MapTheme.From(Document))] };
        });
        RefreshThemeGalleries();
    }

    private void DeleteCustomTheme(string name)
    {
        if (MessageBox.Show(this,
            $"Odstranit vlastní motiv „{name}“ z knihovny?\nVzhled existujících ani otevřených dokumentů se tím nezmění.",
            "Mastermind", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
            return;
        ChangeLibrary(l => l with
        {
            Themes = l.Themes.Where(t => !t.Name.Equals(name, StringComparison.CurrentCultureIgnoreCase)).ToArray()
        });
        RefreshThemeGalleries();
    }

    private void AddNewSheet()
    {
        if (AskName("Přidat list", "Název listu", $"List {Document.Sheets.Count() + 1}") is { } name)
            Apply(Document.AddSheet(name), true);
    }

    private void RenameActiveSheet()
    {
        if (AskName("Přejmenovat list", "Název listu", Document.Name) is { } name)
            Apply(Document with { Name = name });
    }

    private void RemoveActiveSheet()
    {
        if (Document.Others.Length == 0) return;
        if (MessageBox.Show(this, $"Odstranit list „{Document.Name}“?", "Mastermind",
            MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes)
            Apply(Document.RemoveSheet(), true);
    }

    private void UpdateToolbarDensity()
    {
        if (saveButton == null) return;
        bool compact = Width < LogicalToDeviceUnits(1200);
        bool veryCompact = Width < LogicalToDeviceUnits(1040);
        saveButton.Compact = compact;
        addTopicButton.Compact = veryCompact;
        addSubtopicButton.Compact = veryCompact;
        graphicButton.Compact = veryCompact;
        structureButton.Compact = veryCompact;
        themeButton.Compact = compact;
        fileButton.Compact = veryCompact;
    }

    private void SyncToolbarState()
    {
        if (undoButton == null) return;
        undoButton.Enabled = history.CanUndo;
        redoButton.Enabled = history.CanRedo;
        relationButton.Enabled = selected.Count == 2;
        addSubtopicButton.Enabled = selected.Count > 0;
        structureButton.SetLabel(StructureRules.ShortNameFor(Document));
        viewModeButton.SetLabel(ViewModeRules.DisplayName(Document.ViewMode));
        libraryToggle.Active = IsLibraryShown;
        inspectorToggle.Active = IsInspectorShown;
        gridButton.Active = showGrid;
        focusButton.Active = focusMode;
        searchButton.Active = searchBarVisible;
        if (navBackButton != null) navBackButton.Enabled = navHistory.CanGoBack;
        if (outlineButton != null) outlineButton.Active = outlineMode;
        if (filterButton != null) filterButton.Active = filterBarVisible || activeFilter.IsActive;
    }

    private void ApplyToolbarTheme(ControlTokens tokens, Color accent)
    {
        toolbar.BackColor = tokens.Panel;
        toolbarLeft.BackColor = tokens.Panel;
        toolbarRight.BackColor = tokens.Panel;
        foreach (var sep in toolbarDividers) sep.BackColor = tokens.Border;
        var renderer = new FluentMenuRenderer(darkTheme, accent);
        foreach (var strip in new[] { fileMenu, structureMenu, themeMenu, sheetMenu, graphicMenu, viewModeMenu, menu })
        {
            strip.Renderer = renderer;
            strip.BackColor = tokens.Panel;
            strip.ForeColor = tokens.Text;
        }
        structurePopup?.ApplyTheme(darkTheme, accent);
        themePopup?.ApplyTheme(darkTheme, accent);
        toolbar.Invalidate();
    }
}
