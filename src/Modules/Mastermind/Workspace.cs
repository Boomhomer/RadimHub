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
    private readonly ToolStrip tools = new() { GripStyle = ToolStripGripStyle.Hidden, Padding = new(6,4,6,4) };
    private readonly ToolStripComboBox modes = new() { DropDownStyle = ComboBoxStyle.DropDownList, AutoSize = false, Width = 166, AccessibleName = "Struktura mapy" };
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
    private bool syncing, autoFit = true;
    private ToolStripButton back = null!, forward = null!;
    private readonly ContextMenuStrip menu = new();
    private float Dpi => DeviceDpi / 96f;
    private Point Middle => new(canvas.Width / 2, canvas.Height / 2);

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
        area.Controls.AddRange([canvas, inspector, status, tools]);
        Controls.AddRange([area, left]);
        BuildToolbar();
        BuildInspector();
        BindInput();
        canvas.Paint += PaintMap;
        canvas.Resize += (_, _) => { if (autoFit) Fit(); else canvas.Invalidate(); };
        Resize += (_, _) => left.Visible = Width >= LogicalToDeviceUnits(1040);
        if (!frozen) ShownRecovery();
        ActiveControl = canvas;
        RefreshMap(true);
    }

    private void BuildToolbar()
    {
        ToolStripButton Button(string text, string hint, Action click)
        {
            var button = new ToolStripButton(text) { ToolTipText = hint, Padding = new(3,3,3,3) };
            button.Click += (_, _) => { Finish(); click(); if (editing == null) canvas.Focus(); };
            tools.Items.Add(button);
            return button;
        }
        var file = new ToolStripDropDownButton("Soubor");
        tools.Items.Add(file);
        void FileItem(string name, Action run) => file.DropDownItems.Add(name, null, (_, _) => { Finish(); run(); });
        FileItem("Nová mapa    Ctrl+N", () => Replace(false));
        var templates = new ToolStripMenuItem("Nová ze šablony");
        templates.DropDownItems.Add("Plán projektu", null, (_, _) => NewTemplate(MapTemplates.Plan));
        templates.DropDownItems.Add("Porada", null, (_, _) => NewTemplate(MapTemplates.Meeting));
        file.DropDownItems.Add(templates);
        FileItem("Otevřít…    Ctrl+O", () => Replace(true));
        FileItem("Knihovna map…", ShowLibrary);
        FileItem("Uložit    Ctrl+S", () => Save(false));
        FileItem("Uložit jako…    Ctrl+Shift+S", () => Save(true));
        FileItem("Export listu do PNG…", () => ExportSheet(false));
        FileItem("Export listu do PDF…", () => ExportSheet(true));
        Button("Uložit", "Uložit (Ctrl+S)", () => Save(false));
        tools.Items.Add(new ToolStripSeparator());
        back = Button("↶", "Zpět (Ctrl+Z)", () => Travel(false));
        forward = Button("↷", "Znovu (Ctrl+Y)", () => Travel(true));
        tools.Items.Add(new ToolStripSeparator());
        Button("+ Téma", "Hlavní téma", () => Add(Document.RootId));
        Button("+ Podtéma", "Podtéma (Tab)", () => Add(Primary));
        modes.Items.AddRange(["Myšlenková mapa", "Logický strom", "Organizační diagram", "Volné rozmístění"]);
        modes.SelectedIndexChanged += (_, _) =>
        {
            if (syncing || modes.SelectedIndex < 0) return;
            Finish();
            Apply(Geometry.Switch(Document, (Structure)modes.SelectedIndex), true);
            canvas.Focus();
        };
        tools.Items.Add(modes);
        Button("−", "Oddálit", () => Zoom(Middle, .8f));
        Button("+", "Přiblížit", () => Zoom(Middle, 1.25f));
        Button("Přizpůsobit", "Celá mapa (Ctrl+0)", Fit);
        Button("Vlastnosti", "Zobrazit nebo skrýt inspektor", () => inspector.Visible = !inspector.Visible);
        BuildSheetMenu();
        BuildThemeMenu();
        Button("Hledat", "Hledat v mapě (Ctrl+F)", FindTopic);
    }

    internal void Theme(bool dark)
    {
        var t = ControlTokens.For(dark);
        var accent = ModuleIdentity.For("Mastermind").AccentFor(dark);
        ColorControls(this, t, accent);
        sidebar.ApplyTheme(dark);
        status.ForeColor = t.Muted;
        modes.BackColor = t.Raised;
        modes.ForeColor = t.Text;
        tools.RenderMode = ToolStripRenderMode.System;
        foreach (ToolStripItem item in tools.Items)
        {
            item.ForeColor = t.Text;
            if (item is ToolStripDropDownButton drop)
            {
                drop.DropDown.BackColor = t.Panel;
                drop.DropDown.ForeColor = t.Text;
            }
        }
        menu.BackColor = t.Panel;
        menu.ForeColor = t.Text;
        SyncInspector();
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
        back.Enabled = history.CanUndo;
        forward.Enabled = history.CanRedo;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { timer.Dispose(); menu.Dispose(); }
        base.Dispose(disposing);
    }
}
