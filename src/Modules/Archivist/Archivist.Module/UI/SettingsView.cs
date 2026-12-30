using System.ComponentModel;
using System.Globalization;
using System.Runtime.InteropServices;
using RadimHub.Archivist;
using RadimHub.Controls;

namespace RadimHub.Modules.Archivist.UI;

/// <summary>
/// AR-07A: where Archivist keeps its things on this computer and what of them RadimNexus backs up. The page reads the disk in
/// the background and changes nothing by itself. The backup of the media has a part of its own.
/// </summary>
internal sealed partial class SettingsView : Panel
{
    private const int Widest = 880; // the greatest width of a settings form by the design standard
    private static readonly CultureInfo Czech = CultureInfo.GetCultureInfo("cs-CZ");

    private readonly TableLayoutPanel _form = new() { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 1, Margin = Padding.Empty };
    private readonly List<TableLayoutPanel> _sections = [];
    private readonly List<Label> _heads = [], _captions = [];
    private readonly List<(Label Label, bool Wide)> _texts = [];
    private readonly List<Label> _warnings = []; // what matters for a decision about the data is not muted
    private readonly Font _bold = new("Segoe UI", 10.5f, FontStyle.Bold);
    private readonly FluentTextBox _data, _media, _thumbs, _tiles;
    private readonly TableLayoutPanel _renames;
    private readonly Label _renamesState;
    private readonly Label _dataState, _mediaState, _thumbsState, _tilesState;
    private readonly ToolTip _tips = new();
    private readonly WorkspaceBackdrop _backdrop;
    private DialogTheme _look = new(true);
    private CancellationTokenSource? _reading;
    private int _turn;

    public SettingsView()
    {
        Name = "ArchivistSettings";
        AccessibleName = "Nastavení Heritage";
        Dock = DockStyle.Fill;
        AutoScroll = true;
        Margin = Padding.Empty;
        Padding = new(16, 8, 16, 12);
        _form.Location = new(16, 8);
        _form.ColumnStyles.Add(new(SizeType.Percent, 100));
        Controls.Add(_form);

        var look = Section("Vzhled katalogu");
        Row(look, "Dlaždice", Look);
        Below(look, Line("LookNote", "Karty ukazují hlavně obraz, Lístky vedle něj vypíšou údaje a pomlčkou označí, co chybí. Platí pro katalog, kolekce i Hledám. Mezi dlaždicemi a seznamem se přepíná v liště katalogu."), whole: true);

        var catalogues = Section("Katalogy");
        _data = Box("Data", "Složka katalogů");
        _dataState = State("DataState");
        Row(catalogues, "Složka", _data);
        Below(catalogues, _dataState);
        Below(catalogues, Line("DataBackup", "Katalogy zálohuje, plánuje a obnovuje RadimNexus (Nastavení RadimNexusu › Zálohování). Heritage spravuje níže pouze zálohy originálních mediálních souborů."), whole: true);

        _renames = Section("Nedokončené přejmenování obrázků");
        _renames.Visible = false;
        _renamesState = State("RenamesState");
        Row(_renames, "Stav", _renamesState, Resolve);
        Below(_renames, Line("RenamesNote", "Dokud se nevyřeší, katalogy nejde zálohovat ani obnovit ze zálohy. Heritage ho nejdřív zkusí bezpečně dokončit."), whole: true);

        var media = Section("Složka médií otevřeného katalogu");
        _media = Box("Media", "Složka médií");
        _media.PlaceholderText = "Nenastavena";
        _mediaState = State("MediaState");
        Row(media, "Složka", _media, Choose);
        Below(media, _mediaState);

        BuildPending();
        BuildMedia();

        var cache = Section("Mezipaměť");
        _thumbs = Box("Thumbs", "Složka náhledů");
        _thumbsState = State("ThumbsState");
        Row(cache, "Náhledy", _thumbs);
        Below(cache, _thumbsState);
        _tiles = Box("Tiles", "Složka mapových podkladů");
        _tilesState = State("TilesState");
        Row(cache, "Mapové podklady", _tiles);
        Below(cache, _tilesState);
        Below(cache, Line("CacheNote", "Mezipaměť se nezálohuje. Heritage si ji kdykoli vytvoří znovu."), whole: true);

        _backdrop = new WorkspaceBackdrop(this, ArchivistModule.Id);
        SizeChanged += (_, _) => Fit();
        _form.LocationChanged += (_, _) => { foreach (var box in Boxes) if (box.IsHandleCreated) RedrawWindow(box.Handle, 0, 0, 0x401); }; // a scroll moves the frames without painting them
        DpiChangedAfterParent += (_, _) => Fit();
    }

    /// <summary>HER-18: cards or index cards, in the order of <see cref="CardLook"/>.</summary>
    public SideSwitch Look { get; } = new(["Karty", "Lístky"]) { Name = "ArchivistSettingsLook", AccessibleName = "Vzhled dlaždic v katalogu", Size = new(170, 36), Anchor = AnchorStyles.Left, Margin = new(0, 2, 0, 4) };
    /// <summary>The folder with the originals of the opened catalogue.</summary>
    public FluentButton Choose { get; } = new() { Name = "ArchivistSettingsMedia", Text = "Změnit…", AccessibleName = "Změnit složku médií", Size = new(96, 32), Margin = new(8, 2, 0, 2) };
    /// <summary>Seen only when a rename of images did not finish (AR07A-RV-02).</summary>
    public FluentButton Resolve { get; } = new() { Name = "ArchivistSettingsResolve", Text = "Vyřešit…", AccessibleName = "Vyřešit nedokončené přejmenování", Size = new(96, 32), Margin = new(8, 2, 0, 2) };
    internal bool Reading { get; private set; }
    internal string All => string.Join('\n', new[] { _data.Text, _dataState.Text, _media.Text, _mediaState.Text, _modeNote.Text, _pendingState.Text, _repository.Text, _repositoryState.Text, _complete.Text, _paired.Text, _incomplete.Text, _checked.Text, _running.Text, _thumbs.Text, _thumbsState.Text, _tiles.Text, _tilesState.Text });

    /// <param name="catalog">The opened catalogue, or null.</param>
    /// <param name="check">Asks the disk about the folder with the originals; it may take long or never end.</param>
    public async void Show(CatalogStore store, string? catalog, Func<string?, MediaFolderState> check)
    {
        int turn = ++_turn;
        _reading?.Cancel();
        var reading = _reading = new();
        string? folder = catalog == null ? null : store.MediaFolder(catalog);
        _data.Text = store.Root;
        _media.Text = folder ?? "";
        Choose.Enabled = catalog != null;
        _look.Apply(Choose, _look.Tokens.Panel);
        Say(_dataState, "Zjišťuji stav…");
        Say(_mediaState, catalog == null ? "Složka se nastavuje pro každý katalog zvlášť. Nejprve otevřete katalog."
            : folder == null ? $"Pro katalog „{CatalogText.OneLine(catalog, 60)}“ složka s originály obrázků není nastavená." : "Ověřuji dostupnost…");
        Say(_thumbsState, "Zjišťuji stav…");
        Say(_tilesState, "Zjišťuji stav…");
        (_thumbs.Text, _tiles.Text) = (store.ThumbnailFolder, store.MapTileFolder);
        Fit();
        Reading = true;
        // Two questions of their own: a folder with the originals that does not answer must not hold back the rest.
        var facts = Task.Run(() => (Survey: store.Survey(reading.Token), Renames: PendingRenames.Find(store)));
        var state = folder == null ? null : Task.Run(() => check(folder));
        try
        {
            var (found, renames) = await facts;
            if (IsDisposed || turn != _turn) return;
            _renames.Visible = renames.Count > 0;
            Say(_renamesState, string.Join('\n', renames.Select(r => (r.Catalog is { } name ? $"Katalog „{CatalogText.OneLine(name, 60)}“" : "Neznámý katalog") +
                (r.Files is { } files ? $" · {CatalogText.Count(files, "soubor", "soubory", "souborů")}" : " · záznam je poškozený"))), error: true);
            _look.Apply(Resolve, _look.Tokens.Panel);
            Say(_dataState, found.Problem ?? (found.Catalogs == 0 ? "Zatím tu žádný katalog není."
                : $"Dostupná · {CatalogText.Count(found.Catalogs, "katalog", "katalogy", "katalogů")} · {Amount(found.CatalogBytes)}"), found.Problem != null);
            Say(_thumbsState, Cache(found.ThumbnailBytes));
            Say(_tilesState, Cache(found.MapTileBytes));
            if (state != null)
            {
                var answer = await state;
                if (IsDisposed || turn != _turn) return;
                Say(_mediaState, MediaDialog.Describe(answer), answer != MediaFolderState.Available);
            }
        }
        catch (OperationCanceledException) { return; }
        Reading = false;
        Fit();

        static string Cache(long? bytes) => bytes switch { null => "Složka teď není dostupná.", 0 => "Prázdná", _ => Amount(bytes.Value) };
    }

    private static string Amount(long bytes) => bytes < 1 << 20 ? $"{Math.Max(1, bytes >> 10).ToString("N0", Czech)} kB" : $"{(bytes / (double)(1 << 20)).ToString("N1", Czech)} MB";

    /// <summary>The page is not seen any more; what the disk still answers is thrown away.</summary>
    public void Stop() { ++_turn; _reading?.Cancel(); Reading = false; StopMediaReading(); }

    private void Say(Label label, string text, bool error = false) { label.Text = text; label.Tag = error; label.ForeColor = error ? _look.Tokens.Error : _look.Tokens.Text; }

    public void ApplyTheme(DialogTheme look)
    {
        _look = look;
        BackColor = _form.BackColor = look.Tokens.Canvas;
        foreach (var section in _sections) section.BackColor = look.Tokens.Panel;
        foreach (var head in _heads) head.ForeColor = look.Tokens.Text;
        foreach (var caption in _captions) caption.ForeColor = look.Tokens.Text;
        foreach (var (label, wide) in _texts) label.ForeColor = label.Tag is true ? look.Tokens.Error : wide && !_warnings.Contains(label) ? look.Tokens.Muted : look.Tokens.Text;
        foreach (var box in Boxes) { box.BackColor = look.Tokens.Raised; box.ForeColor = look.Tokens.Text; box.Accent = look.Accent; }
        Look.Theme = look;
        Look.Invalidate();
        look.Apply(Choose, look.Tokens.Panel);
        look.Apply(Resolve, look.Tokens.Panel);
        foreach (var button in MediaButtons) look.Apply(button, look.Tokens.Panel);
        foreach (var flow in _flows) flow.BackColor = look.Tokens.Panel;
        PanelScroll.ApplyTheme(this, look.Dark);
        _backdrop.ApplyTheme(look.Dark);
    }

    // ---- Form -----------------------------------------------------------------------------------------------------------

    private FluentTextBox[] Boxes => [_data, _media, _repository, _thumbs, _tiles];
    [DllImport("user32.dll")] private static extern bool RedrawWindow(nint window, nint rectangle, nint region, uint flags);

    private TableLayoutPanel Section(string title)
    {
        var section = new TableLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Top, ColumnCount = 3, Margin = new(0, 0, 0, 10), Padding = new(14, 8, 14, 10), AccessibleName = title, AccessibleRole = AccessibleRole.Grouping };
        section.ColumnStyles.Add(new(SizeType.Absolute, 140));
        section.ColumnStyles.Add(new(SizeType.Percent, 100));
        section.ColumnStyles.Add(new(SizeType.AutoSize));
        var head = new Label { Text = title, Font = _bold, AutoSize = true, UseMnemonic = false, Margin = new(0, 2, 0, 6) };
        _heads.Add(head);
        section.Controls.Add(head, 0, 0);
        section.SetColumnSpan(head, 3);
        _sections.Add(section);
        _form.Controls.Add(section, 0, _form.RowCount++);
        return section;
    }

    private Label Row(TableLayoutPanel section, string caption, Control value, Control? action = null)
    {
        var label = new Label { Text = caption, AutoSize = true, UseMnemonic = false, Anchor = AnchorStyles.Left, Margin = new(0, 4, 8, 4) };
        _captions.Add(label);
        int row = ++section.RowCount;
        section.Controls.Add(label, 0, row);
        section.Controls.Add(value, 1, row);
        if (action != null) section.Controls.Add(action, 2, row); else section.SetColumnSpan(value, 2);
        return label;
    }

    private static void Below(TableLayoutPanel section, Label text, bool whole = false)
    {
        int row = ++section.RowCount;
        section.Controls.Add(text, whole ? 0 : 1, row);
        section.SetColumnSpan(text, whole ? 3 : 2);
    }

    private static FluentTextBox Box(string name, string label) => new() { Name = "ArchivistSettings" + name + "Path", AccessibleName = label, ReadOnly = true, Dock = DockStyle.Fill, Margin = new(0, 2, 0, 2) };
    private Label State(string name) => Line(name, "", wide: false);
    private Label Line(string name, string text, bool wide = true)
    {
        var label = new Label { Name = "ArchivistSettings" + name, Text = text, AutoSize = true, UseMnemonic = false, Anchor = AnchorStyles.Left, Margin = new(0, 2, 0, 4) };
        _texts.Add((label, wide));
        return label;
    }

    private void Fit()
    {
        Look.Width = Look.PreferredWidth;
        int width = Math.Max(LogicalToDeviceUnits(320), Math.Min(LogicalToDeviceUnits(Widest), Width - SystemInformation.VerticalScrollBarWidth - Padding.Horizontal)); // the same with and without the scroll bar
        _form.MaximumSize = _form.MinimumSize = new(width, 0);
        int inner = width - LogicalToDeviceUnits(28);
        // One fixed width: the layout would otherwise measure a text of more columns in a narrower one and leave an empty line.
        foreach (var (label, wide) in _texts) label.MinimumSize = label.MaximumSize = new(wide ? inner : inner - LogicalToDeviceUnits(140), 0);
        _renamesState.MinimumSize = _renamesState.MaximumSize = new(inner - LogicalToDeviceUnits(140 + 112), 0); // the button stands beside it
        foreach (var label in (Label[])[_pendingState, _running]) label.MinimumSize = label.MaximumSize = new(inner, 0);
        foreach (var flow in _flows) flow.MaximumSize = new(inner, 0);
        foreach (var box in Boxes) _tips.SetToolTip(box, box.Text);
    }

    /// <summary>The form always fits the width, but a bar shown by the first layout stays drawn although WinForms counts it as hidden.</summary>
    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        HideLeftoverBar(this);
    }

    internal static void HideLeftoverBar(ScrollableControl page)
    {
        if (page.IsHandleCreated && !page.HorizontalScroll.Visible && (GetWindowLong(page.Handle, -16) & 0x00100000) != 0) ShowScrollBar(page.Handle, 0, false);
    }
    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] private static extern int GetWindowLong(nint window, int index);
    [DllImport("user32.dll")] private static extern bool ShowScrollBar(nint window, int bar, bool show);

    protected override void Dispose(bool disposing)
    {
        if (disposing) { Stop(); _tips.Dispose(); _backdrop.Dispose(); }
        base.Dispose(disposing);
        if (disposing) _bold.Dispose();
    }
}
