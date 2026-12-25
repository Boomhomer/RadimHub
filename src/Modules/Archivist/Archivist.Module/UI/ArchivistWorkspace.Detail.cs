using RadimHub.Archivist;
using RadimHub.Controls;

namespace RadimHub.Modules.Archivist.UI;

/// <summary>
/// HER-DETAIL: the bar of the record detail (design § 3). On the left the way back with the context of the gallery and where
/// the record is; on the right the listing „N z M“, Na mapě, Tisk, the main action and •••. Below 1000 px Na mapě and Tisk
/// go to •••; in a very narrow bar only ‹, the ID, the listing, the main action and ••• stay.
/// </summary>
internal sealed partial class ArchivistWorkspace
{
    /// <summary>Below this width of the bar Na mapě and Tisk are in the ••• menu.</summary>
    internal const int FullBar = 1000;
    private const int TinyBar = 700;
    private readonly RecordCrumb _crumb = new() { Name = "ProfileCrumb" };
    private readonly Label _position = new() { Name = "ProfilePosition", AutoSize = false, UseMnemonic = false, TextAlign = ContentAlignment.MiddleCenter };
    private readonly FluentButton _onMap = new() { Name = "ProfileOnMap", Text = "Na mapě", AccessibleName = "Ukázat záznam na mapě", Size = new(96, 34) };
    private string _backLabel = "‹ Katalog";
    private int _barRule;

    /// <summary>The bar of the detail: one row 60 px high, laid out by hand.</summary>
    private sealed class RecordBar : Panel
    {
        public RecordBar() { AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink; }

        public override Size GetPreferredSize(Size proposedSize) => new(Math.Max(0, proposedSize.Width), LogicalToDeviceUnits(60));
    }

    internal Control RecordTools => _paneTools;

    private void BuildDetail()
    {
        _paneTools.Controls.AddRange([_back, _crumb, _earlier, _position, _later, _onMap, _printRecord, _edit, _acquired, _more]);
        _paneTools.SizeChanged += (_, _) => ArrangeBar();
        _paneTools.Paint += (_, e) =>
        {
            using var rule = new Pen(DetailLook.Border(_look));
            e.Graphics.DrawLine(rule, 0, _paneTools.Height - 1, _paneTools.Width, _paneTools.Height - 1);
            if (_barRule > 0) e.Graphics.DrawLine(rule, _barRule, LogicalToDeviceUnits(16), _barRule, _paneTools.Height - LogicalToDeviceUnits(16));
        };
        _acquired.Primary = true;
        _acquired.Text = "Získáno";
        _onMap.Click += (_, _) => _ = ShowShownOnMap();
        _more.Click += (_, _) => ShowRecordMenu();
        _tips.SetToolTip(_onMap, "Ukázat záznam na mapě katalogu");
        _tips.SetToolTip(_earlier, "Předchozí záznam");
        _tips.SetToolTip(_later, "Další záznam");
        _profile.Attach(_thumbs, () => _tileProvider, () => _catalog?.Name ?? "", id => _index?.Search.Find(id)?.Item);
        _profile.EditAsked += () => { if (!Blocked && ShownEntry != null) StartEdit(); };
        _profile.DiagnoseAsked += () => _ = OpenMediaDiagnosticsAsync();
        _profile.MapAsked += () => _ = ShowShownOnMap();
        _profile.CollectionAsked += id => _ = OpenCollectionFromDetail(id);
        _profile.SourceAsked += Visit;
    }

    private void ShowRecordMenu()
    {
        if (BuildRecordMenu() is { } menu) OpenMenu(menu, _more, new(0, _more.Height), ToolStripDropDownDirection.BelowLeft);
    }

    /// <summary>The commands of ••• for the shown record; null when there is none or the module is busy.</summary>
    internal ModuleMenu? BuildRecordMenu()
    {
        if (Blocked || ShownEntry is not { } entry) return null;
        bool full = _paneTools.ClientSize.Width >= LogicalToDeviceUnits(FullBar), images = _imageStrip.Slots.Count > 0;
        var menu = new ModuleMenu(_look);
        if (entry.Item.IsWishlist) menu.Add("ProfileEdit", "Upravit", () => { if (!Blocked) StartEdit(); }, "Ctrl+E");
        if (!full)
        {
            menu.Add("ProfileOnMapMenu", "Na mapě", () => _ = ShowShownOnMap(), enabled: entry.HasGps);
            if (images) menu.Add("ProfilePrint", "Tisk…", () => PrintRecord(entry.Id));
        }
        menu.Add("ProfileImages", "Obrázky…", () => BeginInvoke(() => ShowRecordImageMenu(_more)));
        if (RecordSchema.IsMultiPageType(entry.Item.DocumentType) || DocumentStructure.Read(entry.Item).Pages.Count > 2)
        {
            menu.Add("ProfileMultiPageViewer", "Prohlížeč dokumentu…", () => _ = OpenMultiPageViewerAsync(entry.Id));
            menu.Add("ProfileManagePages", "Strany a panely…", () => _ = OpenMultiPageEditorAsync(entry.Id));
        }
        if (SourceOf(entry.Item) is { } link) menu.Add("ProfileSource", "Otevřít zdroj", () => Visit(link));
        menu.Add("ProfileLocation", "Poloha…", () => _ = EditGeoForRecordAsync(entry.Id, false));
        menu.Items.Add(new ToolStripSeparator());
        menu.Add("ProfileDelete", "Smazat…", () => _ = DeleteShown());
        return menu;
    }

    internal async Task OpenMultiPageViewerAsync(string recordId)
    {
        if (await Ready() is not { } open) return;
        var entry = _index?.Search.Find(recordId);
        if (entry == null) return;
        var context = GalleryViewerContext.FromSelection(_selection.Results, entry);
        var overview = DocumentStructure.Read(entry.Item);
        using var dialog = new MultiPageViewerDialog(_look, overview, CatalogText.Title(entry.Item), open.Name, _store.MediaFolder(open.Name), _thumbs, _imageService, context);
        Ask(dialog);
    }

    internal async Task OpenMultiPageEditorAsync(string recordId)
    {
        if (_editing && !await LeaveDraft()) return;
        if (await Ready() is not { } open) return;
        using var dialog = new MultiPageEditorDialog(_look, _store, () => _catalog, recordId, _store.MediaFolder(open.Name), _thumbs, _imageService,
            async (opName, mutate) =>
            {
                if (_catalog == null) return false;
                bool ok = await Change(_catalog, opName, "Ukládám strukturu dokumentu", opName.ToLowerInvariant(), mutate);
                if (ok) { _thumbs?.ClearMemory(); _gallery.Invalidate(); RefreshRecordImages(); }
                return ok;
            });
        Ask(dialog);
    }

    private async Task ShowShownOnMap()
    {
        if (ShownEntry is not { HasGps: true } entry || !await NavigateGuarded(Place.Map)) return;
        _mapView.ShowRecord(entry.Id);
    }

    private async Task OpenCollectionFromDetail(string id)
    {
        if (_index?.Collections.FirstOrDefault(c => c.Id == id) is not { } collection || !await NavigateGuarded(Place.Collections)) return;
        ShowCollection(collection);
    }

    /// <summary>Where the record is: the catalogue or the collection, the filter, the ID.</summary>
    private (string Root, string Filter) Whereabouts()
    {
        if (Collection is { } collection) return ("Kolekce " + CatalogText.CollectionTitle(collection), "");
        string root = _query.Wanted == true ? "Hledám" : "Katalog";
        if (_index == null || _query.Active.Count == 0) return (root, "");
        return (root, "Filtr: " + string.Join(", ", _query.Active.Select(a => FilterStrip.Label(_index.Search, a.Group, a.Value))));
    }

    private int ButtonWidth(FluentButton button) => Math.Max(LogicalToDeviceUnits(40), TextRenderer.MeasureText(button.Text, button.Font).Width + LogicalToDeviceUnits(28));

    private void ArrangeBar()
    {
        int width = _paneTools.ClientSize.Width, height = _paneTools.ClientSize.Height;
        if (width == 0 || height == 0) return;
        int pad = LogicalToDeviceUnits(16), gap = LogicalToDeviceUnits(8), h = LogicalToDeviceUnits(34), top = (height - h) / 2;
        bool full = width >= LogicalToDeviceUnits(FullBar), tiny = width < LogicalToDeviceUnits(TinyBar);
        var entry = ShownEntry;
        bool wanted = entry?.Item.IsWishlist == true, images = _imageStrip.Slots.Count > 0;
        _back.Text = tiny ? "‹" : _backLabel;
        _back.AccessibleName = "Zpět: " + _backLabel.TrimStart('‹', ' ');
        _onMap.Visible = full && entry != null;
        _onMap.Enabled = entry?.HasGps == true && !_work.Busy;
        _printRecord.Visible = full && images && entry != null;
        _edit.Visible = !wanted;
        _acquired.Visible = wanted;
        _more.Visible = entry != null;

        int x = width - pad;
        foreach (var button in new[] { _more, wanted ? _acquired : _edit, _printRecord, _onMap })
        {
            if (!button.Visible) continue;
            button.Width = button == _more ? LogicalToDeviceUnits(44) : ButtonWidth(button);
            x -= button.Width;
            button.SetBounds(x, top, button.Width, h);
            x -= gap;
        }
        int at = _selection.IndexOf(entry?.Id);
        bool listing = at >= 0;
        _earlier.Visible = _later.Visible = _position.Visible = listing;
        _barRule = 0;
        if (listing)
        {
            x -= gap;
            if (_onMap.Visible || _printRecord.Visible) { _barRule = x; x -= gap + LogicalToDeviceUnits(4); }
            int arrow = LogicalToDeviceUnits(36);
            _position.Text = $"{at + 1:N0} z {_selection.Results.Count:N0}";
            _position.AccessibleName = $"Záznam {at + 1:N0} z {_selection.Results.Count:N0}";
            int position = TextRenderer.MeasureText(_position.Text, _position.Font).Width + LogicalToDeviceUnits(12);
            _later.SetBounds(x - arrow, top, arrow, h);
            _position.SetBounds(_later.Left - position, top, position, h);
            _earlier.SetBounds(_position.Left - arrow, top, arrow, h);
            x = _earlier.Left - gap * 2;
        }
        _back.SetBounds(pad, top, ButtonWidth(_back), h);
        int left = _back.Right + LogicalToDeviceUnits(12);
        var (root, filter) = Whereabouts();
        _crumb.Show(tiny ? "" : root, tiny ? "" : filter, entry == null ? "" : CatalogText.OneLine(entry.Id, 60));
        _crumb.SetBounds(left, top, Math.Max(0, x - left), h);
        _crumb.Visible = x - left > LogicalToDeviceUnits(36);
        _paneTools.Invalidate();
    }

    private void ThemeDetail()
    {
        var surface = DetailLook.Surface(_look);
        _paneTools.BackColor = surface;
        _crumb.Theme = _look;
        _crumb.BackColor = surface;
        _position.BackColor = surface;
        _position.ForeColor = DetailLook.Text(_look);
        foreach (var button in (FluentButton[])[_back, _earlier, _later, _more, _onMap, _printRecord, _edit, _acquired]) _look.Apply(button, surface);
        _paneTools.Invalidate(true);
    }
}

/// <summary>„Katalog / Filtr: … / ID“: the place of the record, the ID in bold; a long filter is shortened.</summary>
internal sealed class RecordCrumb : Control
{
    private string _root = "", _filter = "", _id = "";

    public RecordCrumb()
    {
        TabStop = false; // a group without a command of its own: Tab goes to what can be done
        AccessibleRole = AccessibleRole.StaticText;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
    }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal DialogTheme Theme { get; set; } = new(true);
    internal string Root => _root;
    internal string Filter => _filter;
    internal string Id => _id;

    internal void Show(string root, string filter, string id)
    {
        if ((root, filter, id) == (_root, _filter, _id)) return;
        (_root, _filter, _id) = (root, filter, id);
        AccessibleName = Text = string.Join(" / ", new[] { root, filter, id }.Where(p => p.Length > 0));
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        const TextFormatFlags one = TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding;
        using var bold = new Font(Font, FontStyle.Bold);
        Color muted = DetailLook.Muted(Theme), text = DetailLook.Text(Theme);
        string head = string.Join(" / ", new[] { _root, _filter }.Where(p => p.Length > 0));
        int id = TextRenderer.MeasureText(g, _id, bold, Size.Empty, one).Width;
        int room = Math.Max(0, Width - id - (head.Length > 0 ? TextRenderer.MeasureText(g, " / ", Font, Size.Empty, one).Width : 0));
        int x = 0;
        if (head.Length > 0 && room > LogicalToDeviceUnits(24))
        {
            int w = Math.Min(room, TextRenderer.MeasureText(g, head, Font, Size.Empty, one).Width);
            TextRenderer.DrawText(g, head, Font, new Rectangle(0, 0, w, Height), muted, one | TextFormatFlags.EndEllipsis);
            x = w;
            int slash = TextRenderer.MeasureText(g, " / ", Font, Size.Empty, one).Width;
            TextRenderer.DrawText(g, " / ", Font, new Rectangle(x, 0, slash, Height), muted, one);
            x += slash;
        }
        TextRenderer.DrawText(g, _id, bold, new Rectangle(x, 0, Math.Max(0, Width - x), Height), text, one | TextFormatFlags.EndEllipsis);
    }
}
