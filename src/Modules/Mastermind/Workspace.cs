using RadimHub.Controls;
using RadimHub.VisualIdentity;
using SkiaSharp;
using System.Drawing.Imaging;

namespace RadimHub.Mastermind;

internal sealed partial class Workspace : UserControl
{
    private sealed class Surface : Panel
    {
        public Surface() { DoubleBuffered = true; SetStyle(ControlStyles.Selectable, true); TabStop = true; }
        protected override void OnPaintBackground(PaintEventArgs e) { }
    }

    private readonly Surface canvas = new() { Dock = DockStyle.Fill, AccessibleName = "Plátno mapy" };
    private readonly Panel centerHost = new() { Dock = DockStyle.Fill };
    private readonly Label title = new() { Dock = DockStyle.Top, Height = 22, AutoEllipsis = true };
    private Size lastCanvasSize;
    private readonly Panel left = new() { Dock = DockStyle.Fill };
    private readonly Panel inspector = new() { Dock = DockStyle.Fill };
    private readonly RatioSplitContainer outerSplit = new()
    {
        Dock = DockStyle.Fill, FirstMinimum = WorkspaceLayout.MinLibraryWidth, SecondMinimum = 380,
        SplitterSize = 6, SplitterName = "Oddělovač panelu knihovny"
    };
    private readonly RatioSplitContainer innerSplit = new()
    {
        Dock = DockStyle.Fill, FirstMinimum = 380, SecondMinimum = WorkspaceLayout.MinInspectorWidth,
        SplitterSize = 6, SplitterName = "Oddělovač kontextového inspektoru"
    };
    private readonly Viewport view = new();
    private readonly HashSet<Guid> selected = [];
    private Relation? selectedRelation;
    private Guid? selectedIncomingNode;
    private Guid? selectedGraphic;
    private Guid? hoveredNode;
    private Guid? dropTargetNode;
    private Relation? hoveredRelation;
    private Guid? hoveredIncomingNode;
    internal Map Document => active.Document;
    private Geometry scene;
    private bool syncing, autoFit = true, darkTheme, showGrid = true, showMinimap = true, snapToGrid, focusMode;
    private AlignmentBar? alignmentBar;
    private bool searchBarVisible = false;
    private PopupHost? structurePopup = null;
    private PopupHost? themePopup = null;
    private StructureGallery? popupStructureGallery, inspectorStructureGallery;
    private ThemeGallery? popupThemeGallery, inspectorThemeGallery;
    private readonly ContextMenuStrip menu = new();
    private float Dpi => DeviceDpi / 96f;
    private Point Middle => new(canvas.Width / 2, canvas.Height / 2);

    private readonly string directory;
    private readonly ManagedMaps managed;
    private readonly WorkspaceLayoutStore layoutStore;
    private WorkspaceLayout layoutPrefs = WorkspaceLayout.Default;
    private bool narrowLibraryOverride, narrowInspectorOverride, applyingLayout;
    private readonly Func<IDisposable>? enterWriter;
    private bool frozen, recoveryInitialized;
    private readonly LayoutHold layoutHold;
    private Bitmap? canvasBuffer;
    private Size lastVisibleInspectorSize;
    private int lastVisibleInspectorDpi;

    private bool IsLibraryShown => outerSplit.Panels != RatioSplitPanels.Second;
    private bool IsInspectorShown => innerSplit.Panels != RatioSplitPanels.First;

    internal WorkspaceLayout CurrentLayoutPreferences => layoutPrefs;

    internal Workspace(string directory, Func<IDisposable>? enterWriter = null, bool frozen = false)
    {
        this.directory = directory;
        active = NewSession(Map.New(), null, false);
        sessions.Add(active);
        managed = new(directory);
        layoutStore = new(directory, enterWriter);
        this.enterWriter = enterWriter;
        this.frozen = frozen;
        Enabled = !frozen;
        Dock = DockStyle.Fill;
        Font = new Font("Segoe UI", 9.5f);
        scene = new(Document);
        selected.Add(Document.RootId);

        var loadedLayout = layoutStore.Load();
        layoutPrefs = loadedLayout.Layout.Clamp();
        showGrid = layoutPrefs.ShowGrid;
        showMinimap = layoutPrefs.MinimapOpen;
        if (loadedLayout.Error != null) notice = "Rozložení výchozí";

        centerHost.Controls.AddRange([canvas, bottomBar, searchBar]);
        outerSplit.First.Controls.Add(left);
        outerSplit.Second.Controls.Add(innerSplit);
        innerSplit.First.Controls.Add(centerHost);
        innerSplit.Second.Controls.Add(inspector);

        Controls.AddRange([outerSplit, documentTabs, toolbar]);

        // Bez pozastavení by každý přidaný prvek znovu rozmístil celý panel a otevření modulu by trvalo sekundy.
        layoutHold = new(this);
        BuildToolbar();
        BuildDocumentTabs();
        BuildCanvasChrome();
        BuildLargeMapUi();
        BuildAlignmentBar();
        BuildLibrary(left);
        BuildInspector();
        BuildGalleries();
        BindSplitters();
        BindInput();
        layoutHold.Include(this);

        canvas.Paint += PaintMap;
        canvas.Resize += (_, _) =>
        {
            if (autoFit) Fit();
            else if (lastCanvasSize.Width > 0 && lastCanvasSize.Height > 0)
            {
                view.Pan((canvas.Width - lastCanvasSize.Width) / 2f, (canvas.Height - lastCanvasSize.Height) / 2f);
                RepositionInlineEditor();
                canvas.Invalidate();
            }
            lastCanvasSize = canvas.ClientSize;
            UpdateCanvasChromeStatus();
            UpdateAlignmentBar();
        };
        Resize += (_, _) =>
        {
            ApplyPanelLayout();
            UpdateToolbarDensity();
            SyncToolbarState();
            UpdateCanvasChromeStatus();
        };
        // Rozměry ovladačů jsou zapsané pro 100 %; na větší měřítko je přepočítá WinForms jako u ostatních modulů.
        AutoScaleDimensions = new(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        PerformAutoScale();
        SettleSizes(this);
        if (!frozen) ShownRecovery();
        ApplyPanelLayout();
        ActiveControl = canvas;
        RefreshMap(true);
        layoutHold.Release();
    }

    /// <summary>
    /// Tlačítka s velikostí podle textu mají výchozí šířku 112 px a samy se nezúží; po přepočtu měřítka by byla ještě
    /// širší a do řádku inspektoru by se nevešla. Vrátí se na šířku svého textu.
    /// </summary>
    private static void SettleSizes(Control parent)
    {
        foreach (Control child in parent.Controls)
        {
            if (child is Button { AutoSize: true }) child.Width = 0;
            SettleSizes(child);
        }
    }

    private void BindSplitters()
    {
        outerSplit.RatioCommitted += (_, _) =>
        {
            if (applyingLayout || focusMode || !IsLibraryShown) return;
            int logical = (int)Math.Round(outerSplit.First.Width / Dpi);
            SaveLayoutPrefs(layoutPrefs with { LibraryWidth = logical });
        };
        innerSplit.RatioCommitted += (_, _) =>
        {
            if (applyingLayout || focusMode || !IsInspectorShown) return;
            int logical = (int)Math.Round(innerSplit.Second.Width / Dpi);
            SaveLayoutPrefs(layoutPrefs with { InspectorWidth = logical });
        };
    }

    private void SaveLayoutPrefs(WorkspaceLayout next)
    {
        layoutPrefs = next.Clamp();
        showGrid = layoutPrefs.ShowGrid;
        showMinimap = layoutPrefs.MinimapOpen;
        if (!frozen) layoutStore.Save(layoutPrefs, out _);
    }

    private bool IsNarrowWindow => Width > 0 && Width < LogicalToDeviceUnits(1040);

    private void ApplyPanelLayout()
    {
        if (applyingLayout) return;
        applyingLayout = true;
        // Každá změna poměru by jinak rozmístila oba panely zvlášť.
        innerSplit.SuspendLayout();
        outerSplit.SuspendLayout();
        bool outerHeld = true;
        try
        {
            if (focusMode)
            {
                outerSplit.Panels = RatioSplitPanels.Second;
                innerSplit.Panels = RatioSplitPanels.First;
                toolbar.Visible = documentTabs.Visible = false;
                return;
            }

            toolbar.Visible = documentTabs.Visible = true;
            bool showLib = layoutPrefs.LibraryOpen;
            bool showInsp = layoutPrefs.InspectorOpen;

            if (IsNarrowWindow)
            {
                if (showLib && showInsp)
                {
                    if (narrowLibraryOverride) showInsp = false;
                    else if (narrowInspectorOverride) showLib = false;
                    else showLib = false;
                }
            }
            else
            {
                narrowLibraryOverride = narrowInspectorOverride = false;
            }

            outerSplit.Panels = showLib ? RatioSplitPanels.Both : RatioSplitPanels.Second;
            innerSplit.Panels = showInsp ? RatioSplitPanels.Both : RatioSplitPanels.First;

            int totalWidth = Math.Max(1, outerSplit.Available);
            if (showLib)
            {
                double libPx = LogicalToDeviceUnits(layoutPrefs.LibraryWidth);
                outerSplit.MinimumRatio = Math.Clamp(LogicalToDeviceUnits(WorkspaceLayout.MinLibraryWidth) / (double)totalWidth, 0.05, 0.45);
                outerSplit.MaximumRatio = Math.Clamp(LogicalToDeviceUnits(WorkspaceLayout.MaxLibraryWidth) / (double)totalWidth, outerSplit.MinimumRatio, 0.55);
                outerSplit.DefaultRatio = Math.Clamp(LogicalToDeviceUnits(WorkspaceLayout.DefaultLibraryWidth) / (double)totalWidth, outerSplit.MinimumRatio, outerSplit.MaximumRatio);
                outerSplit.Ratio = Math.Clamp(libPx / totalWidth, outerSplit.MinimumRatio, outerSplit.MaximumRatio);
            }

            // Šířka vnitřní části vychází z rozmístění vnější.
            outerSplit.ResumeLayout(true);
            outerHeld = false;
            int innerWidth = Math.Max(1, innerSplit.Available);
            if (showInsp)
            {
                double inspPx = LogicalToDeviceUnits(layoutPrefs.InspectorWidth);
                double minCanvas = LogicalToDeviceUnits(380);
                double maxInspPx = Math.Min(LogicalToDeviceUnits(WorkspaceLayout.MaxInspectorWidth), Math.Max(LogicalToDeviceUnits(WorkspaceLayout.MinInspectorWidth), innerWidth - minCanvas));
                innerSplit.MinimumRatio = Math.Clamp(1.0 - maxInspPx / innerWidth, 0.35, 0.90);
                innerSplit.MaximumRatio = Math.Clamp(1.0 - LogicalToDeviceUnits(WorkspaceLayout.MinInspectorWidth) / (double)innerWidth, innerSplit.MinimumRatio, 0.95);
                innerSplit.DefaultRatio = Math.Clamp(1.0 - LogicalToDeviceUnits(WorkspaceLayout.DefaultInspectorWidth) / (double)innerWidth, innerSplit.MinimumRatio, innerSplit.MaximumRatio);
                innerSplit.Ratio = Math.Clamp(1.0 - inspPx / innerWidth, innerSplit.MinimumRatio, innerSplit.MaximumRatio);
            }
        }
        finally
        {
            if (outerHeld) outerSplit.ResumeLayout(true);
            innerSplit.ResumeLayout(true);
            applyingLayout = false;
        }
    }

    internal void ToggleLibraryPanel()
    {
        CommitInspectorContent();
        if (focusMode) { ToggleFocusMode(); return; }
        if (IsNarrowWindow)
        {
            bool next = !IsLibraryShown;
            narrowLibraryOverride = next;
            narrowInspectorOverride = false;
            SaveLayoutPrefs(layoutPrefs with { LibraryOpen = next });
        }
        else
        {
            SaveLayoutPrefs(layoutPrefs with { LibraryOpen = !layoutPrefs.LibraryOpen });
        }
        ApplyPanelLayout();
        SyncToolbarState();
    }

    internal void ToggleInspectorPanel()
    {
        CommitInspectorContent();
        if (focusMode) { ToggleFocusMode(); return; }
        if (IsNarrowWindow)
        {
            bool next = !IsInspectorShown;
            narrowInspectorOverride = next;
            narrowLibraryOverride = false;
            SaveLayoutPrefs(layoutPrefs with { InspectorOpen = next });
        }
        else
        {
            SaveLayoutPrefs(layoutPrefs with { InspectorOpen = !layoutPrefs.InspectorOpen });
        }
        ApplyPanelLayout();
        SyncToolbarState();
    }

    internal void SetGridVisible(bool visible)
    {
        if (showGrid == visible) return;
        SaveLayoutPrefs(layoutPrefs with { ShowGrid = visible });
        SyncInspector();
        SyncToolbarState();
        canvas.Invalidate();
    }

    private void ToggleGrid() => SetGridVisible(!showGrid);

    internal void SetMinimapVisible(bool visible)
    {
        if (showMinimap == visible) return;
        SaveLayoutPrefs(layoutPrefs with { MinimapOpen = visible });
        SyncInspector();
        UpdateMinimap();
    }

    internal void ToggleMinimap() => SetMinimapVisible(!showMinimap);

    internal void CenterOnWorldPoint(SKPoint worldPoint)
    {
        if (canvas.Width < 1 || canvas.Height < 1) return;
        view.Pan(Middle.X - worldPoint.X * view.Scale - view.Origin.X,
            Middle.Y - worldPoint.Y * view.Scale - view.Origin.Y);
        autoFit = false;
        UpdateStatus();
        canvas.Invalidate();
    }

    internal void ToggleFocusMode()
    {
        CommitInspectorContent();
        var activeEditor = editing;
        suppressFinishOnLostFocus = true;
        try
        {
            focusMode = !focusMode;
            ApplyPanelLayout();
            RefreshSheetBar();
            SyncToolbarState();
            UpdateCanvasChromeStatus();
            canvas.Invalidate();
            if (activeEditor != null && !activeEditor.IsDisposed) activeEditor.Focus();
        }
        finally { suppressFinishOnLostFocus = false; }
    }

    private void BuildGalleries()
    {
        popupStructureGallery = new StructureGallery(compact: false, variant =>
        {
            structurePopup?.Close();
            SwitchStructureVariant(variant);
        });
        structurePopup = new PopupHost(popupStructureGallery);

        popupThemeGallery = new ThemeGallery(compact: false,
            theme => { themePopup?.Close(); ApplyThemeToDocument(theme); canvas.Focus(); },
            () => { themePopup?.Close(); SaveCustomTheme(); },
            name => { themePopup?.Close(); DeleteCustomTheme(name); },
            () => { themePopup?.Close(); OpenThemeEditor(); });
        themePopup = new PopupHost(popupThemeGallery);

        inspectorStructureSlot.Controls.Clear();
        inspectorStructureGallery = new StructureGallery(compact: true, SwitchStructureVariant) { Dock = DockStyle.Top };
        inspectorStructureSlot.Controls.Add(inspectorStructureGallery);

        inspectorThemeSlot.Controls.Clear();
        inspectorThemeGallery = new ThemeGallery(compact: true,
            theme => { ApplyThemeToDocument(theme); canvas.Focus(); },
            SaveCustomTheme,
            DeleteCustomTheme,
            OpenThemeEditor) { Dock = DockStyle.Top };
        inspectorThemeSlot.Controls.Add(inspectorThemeGallery);

        RefreshInspectorGalleries();
    }

    private void OpenSearch()
    {
        if (searchBarVisible) { searchInput.Focus(); searchInput.SelectAll(); }
        else OpenSearchBar();
    }
    private void RefreshStructurePopup() => popupStructureGallery?.UpdateSelection(StructureRules.ActiveVariant(Document));
    private void RefreshThemePopup() => popupThemeGallery?.RefreshItems(library.Themes, Document.Theme);
    private void RefreshThemeGalleries()
    {
        popupThemeGallery?.RefreshItems(library.Themes, Document.Theme);
        inspectorThemeGallery?.RefreshItems(library.Themes, Document.Theme);
    }
    private void RefreshInspectorGalleries()
    {
        inspectorStructureGallery?.UpdateSelection(StructureRules.ActiveVariant(Document));
        inspectorThemeGallery?.RefreshItems(library.Themes, Document.Theme);
    }

    internal void Theme(bool dark)
    {
        darkTheme = dark;
        var t = ControlTokens.For(dark);
        var accent = ModuleIdentity.For("Mastermind").AccentFor(dark);
        ColorControls(this, t, accent);
        outerSplit.ApplyTheme(t, accent);
        innerSplit.ApplyTheme(t, accent);
        centerHost.BackColor = t.Canvas;
        ApplyToolbarTheme(t, accent);
        ApplyLargeMapTheme(t, accent);
        documentTabs.ApplyTheme(t, accent);
        ApplyCanvasChromeTheme(t, accent);
        ApplyLibraryTheme(t);
        ApplyInspectorTheme(t, accent);
        popupStructureGallery?.ApplyTheme(dark, accent);
        inspectorStructureGallery?.ApplyTheme(dark, accent);
        popupThemeGallery?.ApplyTheme(dark, accent);
        inspectorThemeGallery?.ApplyTheme(dark, accent);
        floatingPalette?.ApplyTheme(dark, accent);
        alignmentBar?.ApplyTheme(dark, accent);
        SyncInspector();
        SyncToolbarState();
    }

    private static void ColorControls(Control control, ControlTokens tokens, Color accent)
    {
        if (control is ThemedNumberBox) return;
        control.BackColor = control is TextBoxBase or ComboBox or ListBox ? tokens.Raised : tokens.Panel;
        control.ForeColor = tokens.Text;
        if (control is IAccentControl styled) styled.Accent = accent;
        foreach (Control child in control.Controls) ColorControls(child, tokens, accent);
    }

    private void PaintMap(object? sender, PaintEventArgs e)
    {
        if (canvas.Width < 1 || canvas.Height < 1) return;
        if (canvasBuffer == null || canvasBuffer.Width != canvas.Width || canvasBuffer.Height != canvas.Height)
        {
            canvasBuffer?.Dispose();
            canvasBuffer = new Bitmap(canvas.Width, canvas.Height, PixelFormat.Format32bppPArgb);
        }
        var bitmap = canvasBuffer;
        var data = bitmap.LockBits(canvas.ClientRectangle, ImageLockMode.WriteOnly, bitmap.PixelFormat);
        try
        {
            using var surface = SKSurface.Create(new SKImageInfo(bitmap.Width, bitmap.Height,
                SKColorType.Bgra8888, SKAlphaType.Premul), data.Scan0, data.Stride);
            var c = surface.Canvas;
            c.Translate(view.Origin);
            c.Scale(view.Scale);
            var topLeft = view.World(Point.Empty);
            var bottomRight = view.World(new Point(canvas.Width, canvas.Height));
            var visibleWorld = new SKRect(topLeft.X, topLeft.Y, bottomRight.X, bottomRight.Y);
            bool showEdgeDots = !focusMode
                && Document.Layout is Structure.Process or Structure.Network or Structure.Free
                && selected.Count == 1 && !dragging && !pan && !marquee && !draggingNewConnector;
            var dragPreview = draggingNewConnector
                ? new ConnectorDragPreview(connectorDragStartWorld, connectorDragCurrentWorld)
                : null;
            var overlay = new EditorOverlay(
                selected,
                selected.Count > 0 ? Primary : null,
                hoveredNode,
                dropTargetNode,
                selectedRelation,
                hoveredRelation,
                showGrid,
                visibleWorld,
                selectedIncomingNode,
                hoveredIncomingNode,
                dragPreview,
                showEdgeDots,
                GetDimmedNodesForOverlay(),
                hoveredLinkNode);
            var projected = preview == null ? GetProjectedDocument() : ProjectPreview(preview);
            var paintScene = preview == null ? scene : new Geometry(projected);
            Renderer.Draw(c, projected, paintScene, selected, view.Scale, overlay);
            if (selectedGraphic is Guid graphic && paintScene.GraphicVisuals.TryGetValue(graphic, out var visual))
            {
                using var selectionPaint = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke,
                    Color = new SKColor(57, 119, 242), StrokeWidth = 2 / Math.Max(.005f, view.Scale) };
                c.DrawRect(SKRect.Inflate(visual.Bounds, 3 / view.Scale, 3 / view.Scale), selectionPaint);
            }
        }
        finally { bitmap.UnlockBits(data); }
        e.Graphics.DrawImageUnscaled(bitmap, 0, 0);
        if (marquee)
        {
            using var fill = new SolidBrush(Color.FromArgb(32, 57, 119, 242));
            using var border = new Pen(Color.FromArgb(190, 57, 119, 242));
            e.Graphics.FillRectangle(fill, MarqueeRectangle);
            e.Graphics.DrawRectangle(border, MarqueeRectangle);
        }
    }

    private void Fit()
    {
        autoFit = true;
        view.Fit(canvas.ClientSize, scene.Bounds, Dpi);
        UpdateStatus();
        canvas.Invalidate();
    }

    private void Zoom(Point p, float factor)
    {
        autoFit = false;
        view.Zoom(p, factor);
        UpdateStatus();
        canvas.Invalidate();
    }

    private void SetZoom(float targetScale)
    {
        if (view.Scale <= 0) return;
        if (selected.Count > 0 && scene.Boxes.TryGetValue(Primary, out var b))
        {
            autoFit = false;
            view.Zoom(Middle, targetScale / view.Scale);
            CenterOn(b.Node.Id);
            return;
        }
        Zoom(Middle, targetScale / view.Scale);
    }

    private void CenterOn(Guid id)
    {
        if (!scene.Boxes.TryGetValue(id, out var b)) return;
        view.Pan(Middle.X - b.Center.X * view.Scale - view.Origin.X,
            Middle.Y - b.Center.Y * view.Scale - view.Origin.Y);
        autoFit = false;
        UpdateStatus();
        canvas.Invalidate();
    }

    private void EnsureVisible(Guid id)
    {
        if (!scene.Boxes.TryGetValue(id, out var b) || canvas.Width < 40 || canvas.Height < 40) return;
        float leftPx = b.Bounds.Left * view.Scale + view.Origin.X;
        float rightPx = b.Bounds.Right * view.Scale + view.Origin.X;
        float topPx = b.Bounds.Top * view.Scale + view.Origin.Y;
        float bottomPx = b.Bounds.Bottom * view.Scale + view.Origin.Y;
        float pad = LogicalToDeviceUnits(36);
        float dx = 0, dy = 0;
        if (leftPx < pad) dx = pad - leftPx;
        else if (rightPx > canvas.Width - pad) dx = canvas.Width - pad - rightPx;
        if (topPx < pad) dy = pad - topPx;
        else if (bottomPx > canvas.Height - pad) dy = canvas.Height - pad - bottomPx;
        if (MathF.Abs(dx) > 0.5f || MathF.Abs(dy) > 0.5f)
        {
            autoFit = false;
            view.Pan(dx, dy);
            UpdateStatus();
            canvas.Invalidate();
        }
    }

    private bool Apply(Map next, bool fit = false)
    {
        try { history.Apply(next); }
        catch (InvalidDataException ex) { Warn(ex.Message); return false; }
        RefreshMap(fit);
        return true;
    }

    private void Travel(bool redo)
    {
        CommitInspectorContent();
        if (redo) history.Redo(); else history.Undo();
        RefreshMap(false);
    }

    private void RefreshMap(bool fit = false)
    {
        var projected = GetProjectedDocument();
        scene = new(projected);
        selected.RemoveWhere(id => !scene.Boxes.ContainsKey(id));
        if (selectedRelation != null && !Document.Relations.Contains(selectedRelation))
            selectedRelation = null;
        if (selectedIncomingNode is Guid incId && !scene.ProcessEdges.ContainsKey(incId))
            selectedIncomingNode = null;
        if (selectedGraphic is Guid graphic && !scene.GraphicVisuals.ContainsKey(graphic)) selectedGraphic = null;
        if (hoveredNode != null && !scene.Boxes.ContainsKey(hoveredNode.Value))
            hoveredNode = null;
        if (hoveredLinkNode != null && !scene.Boxes.ContainsKey(hoveredLinkNode.Value))
            hoveredLinkNode = null;
        if (hoveredRelation != null && !Document.Relations.Contains(hoveredRelation))
            hoveredRelation = null;
        if (hoveredIncomingNode is Guid hInc && !scene.ProcessEdges.ContainsKey(hInc))
            hoveredIncomingNode = null;
        if (fit || autoFit) Fit();
        RefreshSheetBar();
        RefreshLargeMapChrome(projected);
        SyncInspector();
        UpdateStatus();
        UpdateMinimap();
        UpdateAlignmentBar();
        canvas.Invalidate();
        ScheduleRecovery();
    }

    private void BuildAlignmentBar()
    {
        alignmentBar = new AlignmentBar(tips);
        alignmentBar.AlignRequested += kind =>
        {
            if (selected.Count < 2) return;
            var next = Document.AlignNodes(selected, kind, scene);
            if (!ReferenceEquals(next, Document)) Apply(next);
        };
        alignmentBar.DistributeRequested += kind =>
        {
            if (selected.Count < 3) return;
            var next = Document.DistributeNodes(selected, kind, scene);
            if (!ReferenceEquals(next, Document)) Apply(next);
        };
        alignmentBar.SnapToggled += () => SetSnapToGrid(!snapToGrid);
        canvas.Controls.Add(alignmentBar);
    }

    internal void SetSnapToGrid(bool enabled)
    {
        if (snapToGrid == enabled) return;
        snapToGrid = enabled;
        UpdateAlignmentBar();
        SyncInspector();
    }

    private void UpdateAlignmentBar()
    {
        if (alignmentBar == null) return;
        bool visible = !focusMode && StructureRules.UsesManualPositions(Document.Layout) && selected.Count >= 2
            && canvas.ClientSize.Width >= alignmentBar.Width + 16;
        alignmentBar.Visible = visible;
        if (!visible) return;
        alignmentBar.UpdateState(selected.Count, snapToGrid);
        alignmentBar.Location = new Point(Math.Max(8, (canvas.ClientSize.Width - alignmentBar.Width) / 2), LogicalToDeviceUnits(10));
        alignmentBar.BringToFront();
    }

    private void UpdateStatus()
    {
        title.Text = (history.Dirty ? "●  " : "") + (EntryOf(active) is { Title.Length: > 0 } entry ? entry.Title : active.FileName);
        docSubtitle.Text = source == null ? "Neuložená mapa" : (managed.Contains(source.Path) ? "Spravovaná mapa" : "Mapa mimo zálohu");
        RefreshDocumentTabs();
        UpdateCanvasChromeStatus();
        SyncToolbarState();
    }

    protected override void SetVisibleCore(bool value)
    {
        // PLAT-F09: returning to an already-open Mastermind tab otherwise cascades ~230 nested
        // TableLayoutPanel/AutoSize layout passes (~600 ms) inside the inspector subtree.
        if (value && IsHandleCreated && inspector.IsHandleCreated)
        {
            SuspendLayoutTree(inspector);
            try { base.SetVisibleCore(value); }
            finally
            {
                ResumeLayoutTree(inspector);
                if (inspector.Size != lastVisibleInspectorSize || DeviceDpi != lastVisibleInspectorDpi)
                {
                    inspector.PerformLayout();
                    lastVisibleInspectorSize = inspector.Size;
                    lastVisibleInspectorDpi = DeviceDpi;
                }
            }
            return;
        }
        base.SetVisibleCore(value);
        if (value && inspector.IsHandleCreated)
        {
            lastVisibleInspectorSize = inspector.Size;
            lastVisibleInspectorDpi = DeviceDpi;
        }
    }

    private static void SuspendLayoutTree(Control root)
    {
        root.SuspendLayout();
        foreach (Control child in root.Controls) SuspendLayoutTree(child);
    }

    private static void ResumeLayoutTree(Control root)
    {
        foreach (Control child in root.Controls) ResumeLayoutTree(child);
        root.ResumeLayout(false);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            CommitInspectorContent();
            timer.Dispose(); menu.Dispose(); tips.Dispose();
            fileMenu.Dispose(); structureMenu.Dispose(); themeMenu.Dispose(); sheetMenu.Dispose(); graphicMenu.Dispose();
            zoomMenu.Dispose(); sheetTabContext.Dispose();
            structurePopup?.Dispose(); themePopup?.Dispose();
            contentPreview.Image?.Dispose();
            canvasBuffer?.Dispose();
            canvasBuffer = null;
        }
        base.Dispose(disposing);
    }
}
