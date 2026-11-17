using RadimHub.Contracts;

namespace RadimHub.Modules.ImageConverter;

public sealed class ImageConverterModule : IModule
{
    private UserControl? _screen;
    private ModuleContext? _context;
    private HubTheme _theme;
    private bool _disposed;
    private ImageBatchTaskService? _batches;
    public ImageBatchTaskService Batches => _batches ?? throw new InvalidOperationException("Modul není inicializován.");
    public ModuleInfo Info { get; } = new("ImageConverter", "Image Converter", "Budoucí pracovní plocha pro dávkové úpravy obrázků.", "▧",
        ComponentVersion.Of(typeof(ImageConverterModule)), ModuleApi.Version);
    public UserControl Screen => _screen ?? throw new InvalidOperationException("Modul není inicializován.");
    public void Initialize(ModuleContext context)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_screen is not null) return;
        _context = context;
        _batches = new ImageBatchTaskService(context.Tasks, context.Lifetime);
        _screen = new UserControl { Dock = DockStyle.Fill, AutoScaleMode = AutoScaleMode.Dpi };
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Padding = new Padding(28) };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        var work = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown,
            WrapContents = false, AutoScroll = true, Padding = new Padding(24) };
        work.Controls.Add(new Label { Text = "Image Converter", Font = new Font("Segoe UI", 25, FontStyle.Bold), AutoSize = true });
        work.Controls.Add(new Label { Text = "ZÁSTUPNÝ MODUL  ·  " + Info.Version, AutoSize = true, Margin = new Padding(0,16,0,20) });
        work.Controls.Add(new Label { AutoSize = true, MaximumSize = new Size(650,0),
            Text = "Zde vznikne prostředí pro výběr souborů, nastavení výstupu a dávkovou konverzi. Etapa 0 neobsahuje obrazové knihovny ani konverzní engine." });
        work.Controls.Add(new Label { Text = "Pracovní poznámka — při přepnutí zůstane zachována", AutoSize = true, Margin = new Padding(0,28,0,8) });
        work.Controls.Add(new TextBox { Name = "Draft", Multiline = true, Width = 420, Height = 90, AccessibleName = "Pracovní poznámka" });
        work.Controls.Add(_selection);
        var demo = new Button { Text = "Spustit ukázkovou úlohu (8 s)", AutoSize = true, Height = 42, Margin = new Padding(0,24,0,12) };
        demo.Click += (_, _) => _context.Tasks.Start(Info.Id, "Ukázková úloha · Image Converter", async (token, progress) =>
        {
            for (int step = 1; step <= 40; step++)
            { await Task.Delay(200, token); progress.Report(step / 40d); }
        });
        work.Controls.Add(demo);
        layout.Controls.Add(work, 0, 0);
        _screen.Controls.Add(layout);
        ApplyTheme(_theme);
    }
    private readonly Label _selection = new() { AutoSize = true, Text = "Připraveno", Margin = new Padding(0,16,0,0) };
    public void ApplyTheme(HubTheme theme)
    {
        _theme = theme;
        if (_screen is null) return;
        ThemeColors colors = ThemeColors.For(theme);
        void Paint(Control control)
        {
            control.BackColor = control is TextBoxBase || control is Button ? colors.Surface : colors.Background;
            control.ForeColor = colors.Text;
            foreach (Control child in control.Controls) Paint(child);
        }
        Paint(_screen);
    }
    public Task ShutdownAsync(CancellationToken cancellationToken) => _batches?.ShutdownAsync(cancellationToken) ?? Task.CompletedTask;
    public void Dispose()
    {
        if (_disposed) return;
        _batches?.Dispose();
        _disposed = true;
        _screen?.Dispose();
        if (_screen is null) _selection.Dispose();
    }
}
