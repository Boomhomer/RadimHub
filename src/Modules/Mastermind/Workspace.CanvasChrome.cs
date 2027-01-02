using RadimHub.Controls;

namespace RadimHub.Mastermind;

internal sealed partial class Workspace
{
    // Bottom bar: sheet tabs (left) + subtle status (center) + zoom controls (right)
    private readonly Panel bottomBar = new() { Dock = DockStyle.Bottom, Height = 34 };
    private readonly FlowLayoutPanel sheetTabsFlow = new()
    {
        Dock = DockStyle.Left, AutoSize = true, WrapContents = false, Padding = new(6, 3, 4, 3), Margin = Padding.Empty
    };
    private readonly FlowLayoutPanel zoomFlow = new()
    {
        Dock = DockStyle.Right, AutoSize = true, WrapContents = false, Padding = new(4, 3, 8, 3), Margin = Padding.Empty
    };
    private readonly Label canvasNoticeLabel = new()
    {
        Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter, AutoEllipsis = true,
        Font = new Font("Segoe UI", 8.5f)
    };
    private readonly ContextMenuStrip zoomMenu = new();
    private readonly ContextMenuStrip sheetTabContext = new();
    private ToolActionButton zoomPercentButton = null!;
    private ToolActionButton minimapButton = null!;
    private MinimapControl minimap = null!;
    private ToolActionButton minimapPill = null!;
    private bool minimapNarrowExpanded;
    private Guid contextSheetId;

    // Inline non-blocking search bar (UX-E01)
    private readonly Panel searchBar = new() { Dock = DockStyle.Top, Height = 40, Visible = false, Padding = new(10, 5, 10, 5) };
    private readonly FluentTextBox searchInput = new()
    {
        Dock = DockStyle.Fill, PlaceholderText = "Hledat text, podtitulek, štítky, stav, pole…", AccessibleName = "Hledaný text", Height = 28
    };
    private readonly Label searchCountLabel = new()
    {
        Dock = DockStyle.Right, Width = 72, TextAlign = ContentAlignment.MiddleCenter, Font = new Font("Segoe UI", 8.5f)
    };
    private SearchHit[] searchHits = [];
    private int searchIndex = -1;

    // Floating unobtrusive Focus Mode exit pill (top-right inside canvas)
    private readonly ToolActionButton focusExitPill = new(UiIcon.Focus, "Ukončit soustředění (Esc)", "Ukončit soustředěný režim")
    {
        Visible = false, Height = 30
    };

    private void BuildCanvasChrome()
    {
        // Bottom bar
        bottomBar.Paint += (_, e) =>
        {
            var t = ControlTokens.For(darkTheme);
            using var pen = new Pen(t.Border);
            e.Graphics.DrawLine(pen, 0, 0, bottomBar.Width, 0);
        };

        var zoomOut = new ToolActionButton(UiIcon.ZoomOut, "", "Oddálit") { Height = 26 };
        tips.SetToolTip(zoomOut, "Oddálit (Ctrl+-)");
        zoomOut.Click += (_, _) => { Zoom(Middle, .8f); if (editing == null) canvas.Focus(); };

        zoomPercentButton = new ToolActionButton(UiIcon.None, "100 %", "Úroveň přiblížení", dropDown: true) { Height = 26 };
        tips.SetToolTip(zoomPercentButton, "Zvolit přiblížení (Ctrl+1 = 100 %)");
        zoomPercentButton.Click += (_, _) => ShowZoomMenu();

        var zoomIn = new ToolActionButton(UiIcon.ZoomIn, "", "Přiblížit") { Height = 26 };
        tips.SetToolTip(zoomIn, "Přiblížit (Ctrl++)");
        zoomIn.Click += (_, _) => { Zoom(Middle, 1.25f); if (editing == null) canvas.Focus(); };

        var fitBtn = new ToolActionButton(UiIcon.Fit, "", "Přizpůsobit mapě") { Height = 26 };
        tips.SetToolTip(fitBtn, "Přizpůsobit celou mapu (Ctrl+0)");
        fitBtn.Click += (_, _) => { Fit(); if (editing == null) canvas.Focus(); };

        minimapButton = new ToolActionButton(UiIcon.Minimap, "", "Minimapa") { Height = 26 };
        tips.SetToolTip(minimapButton, "Zobrazit nebo skrýt minimapu (Ctrl+M)");
        minimapButton.Click += (_, _) =>
        {
            if (IsSmallCanvasForMinimap)
            {
                if (!showMinimap) { minimapNarrowExpanded = true; SetMinimapVisible(true); }
                else if (minimapNarrowExpanded) { minimapNarrowExpanded = false; SetMinimapVisible(false); }
                else { minimapNarrowExpanded = true; UpdateMinimap(); }
            }
            else ToggleMinimap();
            if (editing == null) canvas.Focus();
        };

        zoomFlow.Controls.AddRange([minimapButton, zoomOut, zoomPercentButton, zoomIn, fitBtn]);
        bottomBar.Controls.AddRange([canvasNoticeLabel, sheetTabsFlow, zoomFlow]);

        minimap = new MinimapControl();
        minimap.CenterRequested += CenterOnWorldPoint;
        minimap.CollapseRequested += () =>
        {
            minimapNarrowExpanded = false;
            SetMinimapVisible(false);
            if (editing == null) canvas.Focus();
        };
        minimapPill = new ToolActionButton(UiIcon.Minimap, "Mapa", "Rozbalit minimapu") { Height = 28, Visible = false };
        tips.SetToolTip(minimapPill, "Rozbalit minimapu");
        minimapPill.Click += (_, _) =>
        {
            minimapNarrowExpanded = true;
            if (!showMinimap) SetMinimapVisible(true);
            else UpdateMinimap();
            if (editing == null) canvas.Focus();
        };
        canvas.Controls.Add(minimap);
        canvas.Controls.Add(minimapPill);

        BuildZoomMenuItems();

        // Inline search bar
        searchBar.Paint += (_, e) =>
        {
            var t = ControlTokens.For(darkTheme);
            using var pen = new Pen(t.Border);
            e.Graphics.DrawLine(pen, 0, searchBar.Height - 1, searchBar.Width, searchBar.Height - 1);
        };
        var searchActions = new FlowLayoutPanel { Dock = DockStyle.Right, AutoSize = true, WrapContents = false, Padding = new(4, 0, 0, 0) };
        var prevBtn = new ToolActionButton(UiIcon.ChevronUp, "", "Předchozí výsledek") { Height = 28 };
        tips.SetToolTip(prevBtn, "Předchozí výsledek (Shift+Enter)");
        prevBtn.Click += (_, _) => StepSearch(-1);
        var nextBtn = new ToolActionButton(UiIcon.ChevronDown, "", "Další výsledek") { Height = 28 };
        tips.SetToolTip(nextBtn, "Další výsledek (Enter)");
        nextBtn.Click += (_, _) => StepSearch(1);
        var closeSearch = new ToolActionButton(UiIcon.Close, "", "Zavřít hledání") { Height = 28 };
        tips.SetToolTip(closeSearch, "Zavřít hledání (Esc)");
        closeSearch.Click += (_, _) => CloseSearchBar();
        searchActions.Controls.AddRange([prevBtn, nextBtn, closeSearch]);

        searchInput.TextChanged += (_, _) => RunInlineSearch(jumpToFirst: true);
        searchInput.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                StepSearch(e.Shift ? -1 : 1);
            }
            else if (e.KeyCode == Keys.Escape)
            {
                e.SuppressKeyPress = true;
                CloseSearchBar();
            }
        };
        searchBar.Controls.AddRange([searchInput, searchCountLabel, searchActions]);

        // Focus mode floating exit pill
        tips.SetToolTip(focusExitPill, "Návrat k původnímu rozložení (F11 / Esc)");
        focusExitPill.MouseDown += (_, _) => suppressFinishOnLostFocus = true;
        focusExitPill.Click += (_, _) =>
        {
            var activeEditor = editing;
            try
            {
                ToggleFocusMode();
                if (activeEditor != null && !activeEditor.IsDisposed) activeEditor.Focus();
            }
            finally { suppressFinishOnLostFocus = false; }
        };
        canvas.Controls.Add(focusExitPill);
        BuildFloatingPalette();
        canvas.Resize += (_, _) => { PositionFocusPill(); UpdateMinimap(); UpdateFloatingPalette(); };
        PositionFocusPill();
        UpdateMinimap();

        // Sheet context menu
        sheetTabContext.Items.Add("Přejmenovat list…", null, (_, _) =>
        {
            NavigateSheet(contextSheetId);
            RenameActiveSheet();
        });
        sheetTabContext.Items.Add("Odstranit list…", null, (_, _) =>
        {
            NavigateSheet(contextSheetId);
            RemoveActiveSheet();
        });
    }

    private void PositionFocusPill()
    {
        if (focusExitPill == null) return;
        focusExitPill.UpdateWidth();
        int pad = LogicalToDeviceUnits(12);
        focusExitPill.Location = new Point(Math.Max(pad, canvas.ClientSize.Width - focusExitPill.Width - pad), pad);
    }

    private void BuildZoomMenuItems()
    {
        zoomMenu.Items.Clear();
        int[] levels = [50, 75, 100, 125, 150, 200];
        foreach (int pct in levels)
        {
            int p = pct;
            zoomMenu.Items.Add(UiChrome.MenuItem($"{p} %" + (p == 100 ? "\tCtrl+1" : ""), () => SetZoom(Dpi * (p / 100f))));
        }
        zoomMenu.Items.Add(new ToolStripSeparator());
        zoomMenu.Items.Add(UiChrome.MenuItem("Přizpůsobit mapě\tCtrl+0", () => Fit()));
    }

    private void ShowZoomMenu() => zoomMenu.Show(zoomPercentButton, new Point(0, -zoomMenu.PreferredSize.Height));

    private void RefreshSheetBar()
    {
        if (sheetTabsFlow == null) return;
        sheetTabsFlow.SuspendLayout();
        try
        {
            while (sheetTabsFlow.Controls.Count > 0)
            {
                var c = sheetTabsFlow.Controls[0];
                sheetTabsFlow.Controls.RemoveAt(0);
                c.Dispose();
            }

            var t = ControlTokens.For(darkTheme);
            var accent = ModuleIdentityForMastermind();
            var sheets = Document.Sheets.ToArray();
            foreach (var sheet in sheets)
            {
                var id = sheet.SheetId;
                bool active = id == Document.SheetId;
                var tab = new ToolActionButton(UiIcon.None, sheet.Name, $"List {sheet.Name}")
                {
                    Height = LogicalToDeviceUnits(26),
                    Active = active,
                    BackColor = t.Panel,
                    ForeColor = t.Text,
                    Accent = accent
                };
                tab.Click += (_, _) => NavigateSheet(id);
                tab.DoubleClick += (_, _) => { NavigateSheet(id); RenameActiveSheet(); };
                tab.MouseUp += (_, e) =>
                {
                    if (e.Button != MouseButtons.Right) return;
                    contextSheetId = id;
                    sheetTabContext.Items[1].Enabled = sheets.Length > 1;
                    sheetTabContext.Show(tab, e.Location);
                };
                sheetTabsFlow.Controls.Add(tab);
            }

            if (!focusMode)
            {
                var addBtn = new ToolActionButton(UiIcon.Plus, "", "Přidat list")
                {
                    Height = LogicalToDeviceUnits(26), BackColor = t.Panel, ForeColor = t.Text, Accent = accent
                };
                tips.SetToolTip(addBtn, "Přidat nový list");
                addBtn.Click += (_, _) => { Finish(); AddNewSheet(); };
                sheetTabsFlow.Controls.Add(addBtn);
            }
        }
        finally { sheetTabsFlow.ResumeLayout(); }
    }

    private void OpenSearchBar()
    {
        searchBarVisible = true;
        searchBar.Visible = true;
        searchInput.Focus();
        searchInput.SelectAll();
        RunInlineSearch(jumpToFirst: false);
        SyncToolbarState();
    }

    private void CloseSearchBar()
    {
        if (!searchBarVisible) return;
        searchBarVisible = false;
        searchBar.Visible = false;
        searchHits = [];
        searchIndex = -1;
        searchCountLabel.Text = "";
        SyncToolbarState();
        canvas.Focus();
    }

    private void RunInlineSearch(bool jumpToFirst)
    {
        string q = searchInput.Text.Trim();
        if (q.Length == 0)
        {
            searchHits = [];
            searchIndex = -1;
            searchCountLabel.Text = "";
            return;
        }
        var names = Document.Sheets.ToDictionary(s => s.SheetId, s => s.Name);
        searchHits = Document.Find(q).Select(hit => new SearchHit(hit.Sheet, hit.Node.Id,
            $"{names[hit.Sheet]} · {SingleLine(hit.Node.Text)}")).ToArray();
        if (searchHits.Length == 0)
        {
            searchIndex = -1;
            searchCountLabel.Text = "0 výsledků";
            return;
        }
        searchIndex = jumpToFirst ? 0 : Math.Clamp(searchIndex, 0, searchHits.Length - 1);
        searchCountLabel.Text = $"{searchIndex + 1} / {searchHits.Length}";
        if (jumpToFirst) JumpToSearchHit(searchHits[searchIndex], focusCanvas: false);
    }

    private void StepSearch(int delta)
    {
        if (searchHits.Length == 0) { RunInlineSearch(jumpToFirst: true); return; }
        searchIndex = (searchIndex + delta + searchHits.Length) % searchHits.Length;
        searchCountLabel.Text = $"{searchIndex + 1} / {searchHits.Length}";
        JumpToSearchHit(searchHits[searchIndex], focusCanvas: false);
    }

    private void JumpToSearchHit(SearchHit hit, bool focusCanvas)
    {
        NavigateSheet(hit.Sheet, focusCanvas);
        if (!scene.Boxes.ContainsKey(hit.Node))
        {
            var byId = Document.Nodes.ToDictionary(n => n.Id);
            var ancestors = new List<Guid>();
            for (var node = byId[hit.Node]; node.ParentId is Guid parent; node = byId[parent])
                if (byId[parent].Folded) ancestors.Add(parent);
            Apply(Document.Change(ancestors, n => n with { Folded = false }), false);
        }
        SelectNodes(hit.Node);
        if (scene.Boxes.TryGetValue(hit.Node, out var b))
        {
            view.Pan(Middle.X - b.Center.X * view.Scale - view.Origin.X,
                Middle.Y - b.Center.Y * view.Scale - view.Origin.Y);
            autoFit = false;
            UpdateCanvasChromeStatus();
            canvas.Invalidate();
        }
    }

    private bool IsSmallCanvasForMinimap =>
        canvas.ClientSize.Width < LogicalToDeviceUnits(520) || canvas.ClientSize.Height < LogicalToDeviceUnits(320);

    internal void UpdateMinimap()
    {
        if (minimap == null || minimapPill == null) return;
        if (minimapButton != null) minimapButton.Active = showMinimap && !focusMode;
        if (focusMode || !showMinimap || canvas.ClientSize.Width < LogicalToDeviceUnits(140) || canvas.ClientSize.Height < LogicalToDeviceUnits(100))
        {
            minimap.Visible = false;
            minimapPill.Visible = false;
            return;
        }
        int pad = LogicalToDeviceUnits(12);
        bool small = IsSmallCanvasForMinimap;
        if (!small) minimapNarrowExpanded = false;

        if (small && !minimapNarrowExpanded)
        {
            minimap.Visible = false;
            minimapPill.UpdateWidth();
            minimapPill.Location = new Point(
                Math.Max(pad, canvas.ClientSize.Width - minimapPill.Width - pad),
                Math.Max(pad, canvas.ClientSize.Height - minimapPill.Height - pad));
            minimapPill.Visible = true;
            minimapPill.BringToFront();
            return;
        }

        minimapPill.Visible = false;
        int w = Math.Min(LogicalToDeviceUnits(184), Math.Max(LogicalToDeviceUnits(120), canvas.ClientSize.Width - 2 * pad));
        int h = Math.Min(LogicalToDeviceUnits(124), Math.Max(LogicalToDeviceUnits(84), canvas.ClientSize.Height - 2 * pad));
        minimap.Size = new Size(w, h);
        minimap.Location = new Point(
            Math.Max(pad, canvas.ClientSize.Width - w - pad),
            Math.Max(pad, canvas.ClientSize.Height - h - pad));
        var tl = view.World(Point.Empty);
        var br = view.World(new Point(canvas.Width, canvas.Height));
        var visibleWorld = new SkiaSharp.SKRect(tl.X, tl.Y, br.X, br.Y);
        var activeScene = preview == null ? scene : new Geometry(ProjectPreview(preview));
        minimap.UpdateState(activeScene, visibleWorld, (preview ?? Document).Background);
        minimap.Visible = true;
        minimap.BringToFront();
    }

    private void UpdateCanvasChromeStatus()
    {
        if (zoomPercentButton != null)
            zoomPercentButton.SetLabel($"{Math.Round(view.Scale / Dpi * 100)} %");
        if (canvasNoticeLabel != null)
        {
            bool showDetails = bottomBar.Width >= LogicalToDeviceUnits(480);
            string summary = showDetails
                ? $"{Document.Nodes.Length} uzlů" + (selected.Count > 0 ? $" · vybráno {selected.Count}" : "")
                : "";
            canvasNoticeLabel.Text = notice.Length > 0
                ? (summary.Length > 0 ? $"{summary}  ·  {notice}" : notice)
                : summary;
        }
        focusExitPill.Visible = focusMode;
        if (focusMode) PositionFocusPill();
        UpdateMinimap();
    }

    private void ApplyCanvasChromeTheme(ControlTokens tokens, Color accent)
    {
        bottomBar.BackColor = tokens.Panel;
        sheetTabsFlow.BackColor = tokens.Panel;
        zoomFlow.BackColor = tokens.Panel;
        canvasNoticeLabel.BackColor = tokens.Panel;
        canvasNoticeLabel.ForeColor = tokens.Muted;
        searchBar.BackColor = tokens.Panel;
        searchCountLabel.BackColor = tokens.Panel;
        searchCountLabel.ForeColor = tokens.Muted;
        focusExitPill.BackColor = tokens.Panel;
        focusExitPill.ForeColor = tokens.Text;
        focusExitPill.Accent = accent;
        minimap?.ApplyTheme(darkTheme, accent);
        if (minimapPill != null)
        {
            minimapPill.BackColor = tokens.Panel;
            minimapPill.ForeColor = tokens.Text;
            minimapPill.Accent = accent;
        }
        var renderer = new FluentMenuRenderer(darkTheme, accent);
        foreach (var strip in new[] { zoomMenu, sheetTabContext })
        {
            strip.Renderer = renderer;
            strip.BackColor = tokens.Panel;
            strip.ForeColor = tokens.Text;
        }
        RefreshSheetBar();
        bottomBar.Invalidate();
        searchBar.Invalidate();
    }
}
