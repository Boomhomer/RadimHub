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
    private readonly Label status = new() { Dock = DockStyle.Bottom, Height = 30, TextAlign = ContentAlignment.MiddleCenter };
    private readonly Label title = new() { Dock = DockStyle.Top, Height = 58, AutoEllipsis = true };
    private readonly Panel left = new() { Dock = DockStyle.Left, Width = ModuleLayoutTokens.SidebarWidth };
    private readonly Panel inspector = new() { Dock = DockStyle.Right, AutoScroll = true, Width = 266 };
    private readonly ModuleSidebar sidebar;
    private readonly Viewport view = new();
    private readonly HashSet<Guid> selected = [];
    private History history = new(Map.New());
    internal Map Document => history.Current;
    private Geometry scene;
    private bool syncing, autoFit = true, darkTheme, showGrid, focusMode;
    private bool searchBarVisible = false;
    private PopupHost? structurePopup = null;
    private PopupHost? themePopup = null;
    private readonly ContextMenuStrip menu = new();
    private float Dpi => DeviceDpi / 96f;
    private Point Middle => new(canvas.Width / 2, canvas.Height / 2);

    private bool IsLibraryShown => left.Visible;
    private bool IsInspectorShown => inspector.Visible;

    private void ToggleLibraryPanel() { left.Visible = !left.Visible; SyncToolbarState(); }
    private void ToggleInspectorPanel() { inspector.Visible = !inspector.Visible; SyncToolbarState(); }
    private void ToggleGrid() { showGrid = !showGrid; SyncToolbarState(); canvas.Invalidate(); }
    private void ToggleFocusMode() { focusMode = !focusMode; SyncToolbarState(); }
    private void OpenSearch() => FindTopic();
    private void RefreshStructurePopup() { }
    private void RefreshThemePopup() { }
    private void RefreshThemeGalleries() { }

    private readonly ManagedMaps managed;
    private readonly Func<IDisposable>? enterWriter;
    private bool frozen, recoveryInitialized;

    internal Workspace(string directory, Func<IDisposable>? enterWriter = null, bool frozen = false)
    {
        recovery = Path.Combine(directory, "recovery.mmind");
        managed = new(directory);
        this.enterWriter = enterWriter;
        this.frozen = frozen;
        Enabled = !frozen;
        Dock = DockStyle.Fill;
        Font = new Font("Segoe UI", 9.5f);
        scene = new(Document);
        selected.Add(Document.RootId);
        var body = new Panel();
        sidebar = new(new ModuleBrandHeader("Mastermind", "Mastermind", "Myšlenkové mapy"), body);
        left.Controls.Add(sidebar);
        BuildLibrary(body);
        var area = new Panel { Dock = DockStyle.Fill };
        area.Controls.AddRange([canvas, inspector, status, toolbar]);
        Controls.AddRange([area, left]);
        BuildToolbar();
        BuildInspector();
        BindInput();
        canvas.Paint += PaintMap;
        canvas.Resize += (_, _) => { if (autoFit) Fit(); else canvas.Invalidate(); };
        Resize += (_, _) =>
        {
            left.Visible = Width >= LogicalToDeviceUnits(1040);
            UpdateToolbarDensity();
            SyncToolbarState();
        };
        if (!frozen) ShownRecovery();
        ActiveControl = canvas;
        RefreshMap(true);
    }

    internal void Theme(bool dark)
    {
        darkTheme = dark;
        var t = ControlTokens.For(dark);
        var accent = ModuleIdentity.For("Mastermind").AccentFor(dark);
        ColorControls(this, t, accent);
        sidebar.ApplyTheme(dark);
        PanelScroll.ApplyTheme(inspector, dark);
        status.ForeColor = t.Muted;
        ApplyToolbarTheme(t, accent);
        SyncInspector();
        SyncToolbarState();
    }

    private static void ColorControls(Control control, ControlTokens tokens, Color accent)
    {
        control.BackColor = control is TextBoxBase or ComboBox or ListBox ? tokens.Raised : tokens.Panel;
        control.ForeColor = tokens.Text;
        if (control is IAccentControl styled) styled.Accent = accent;
        foreach (Control child in control.Controls) ColorControls(child, tokens, accent);
    }

    private void PaintMap(object? sender, PaintEventArgs e)
    {
        if (canvas.Width < 1 || canvas.Height < 1) return;
        using var bitmap = new Bitmap(canvas.Width, canvas.Height, PixelFormat.Format32bppPArgb);
        var data = bitmap.LockBits(canvas.ClientRectangle, ImageLockMode.WriteOnly, bitmap.PixelFormat);
        try
        {
            using var surface = SKSurface.Create(new SKImageInfo(bitmap.Width, bitmap.Height,
                SKColorType.Bgra8888, SKAlphaType.Premul), data.Scan0, data.Stride);
            var c = surface.Canvas;
            c.Translate(view.Origin);
            c.Scale(view.Scale);
            Renderer.Draw(c, preview ?? Document, preview == null ? scene : new Geometry(preview), selected, view.Scale);
        }
        finally { bitmap.UnlockBits(data); }
        e.Graphics.DrawImageUnscaled(bitmap, 0, 0);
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
        Zoom(Middle, targetScale / view.Scale);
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
        if (redo) history.Redo(); else history.Undo();
        RefreshMap(true);
    }

    private void RefreshMap(bool fit = false)
    {
        scene = new(Document);
        selected.RemoveWhere(id => !scene.Boxes.ContainsKey(id));
        if (fit || autoFit) Fit();
        SyncInspector();
        UpdateStatus();
        canvas.Invalidate();
        ScheduleRecovery();
    }

    private void UpdateStatus()
    {
        title.Text = (history.Dirty ? "●  " : "") + (source == null ? "Nová mapa" :
            Path.GetFileName(source.Path) + (managed.Contains(source.Path) ? "\nSpravovaná mapa" : "\nMapa mimo zálohu"));
        status.Text = $"{Document.Name}  •  {Document.Nodes.Length} uzlů  •  Vybráno {selected.Count}  •  {view.Scale / Dpi:P0}  {notice}";
        SyncToolbarState();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            timer.Dispose(); menu.Dispose(); tips.Dispose();
            fileMenu.Dispose(); structureMenu.Dispose(); themeMenu.Dispose(); sheetMenu.Dispose();
            structurePopup?.Dispose(); themePopup?.Dispose();
        }
        base.Dispose(disposing);
    }
}
