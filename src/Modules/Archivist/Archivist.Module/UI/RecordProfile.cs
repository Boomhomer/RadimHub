using RadimHub.Archivist;
using RadimHub.Controls;

namespace RadimHub.Modules.Archivist.UI;

/// <summary>
/// The presentation of one record (HER-DETAIL, design § 3–5). Wide: the pictures on the left as physical cards, the data on
/// the right as a description with the only vertical scroll bar. Narrow (the small window): the pictures above the data, both
/// in that one scroll bar, nothing scrolls sideways. The stage owns its pictures, independently of the thumbnail LRU.
/// </summary>
internal sealed class RecordProfile : Panel
{
    /// <summary>Below this width of the page the pictures go above the data.</summary>
    internal const int TwoColumns = 860;
    private readonly RecordStage _stage = new();
    private readonly Panel _scroller = new() { Name = "ProfileScroller", AutoScroll = true, Margin = Padding.Empty };
    private readonly RecordSheet _info = new();
    private DialogTheme _theme = new(true);
    private CatalogItem? _item;
    private object? _catalog;
    private string? _folder;
    private bool _soon;
    private bool _arranging;

    internal event Action<string, string>? Enlarge;
    internal event Action? EditAsked, DiagnoseAsked, MapAsked;
    internal event Action<string>? CollectionAsked;
    internal event Action<Uri>? SourceAsked;

    public RecordProfile()
    {
        Name = "RecordProfile";
        Margin = Padding.Empty;
        _scroller.Controls.Add(_info);
        Controls.AddRange([_scroller, _stage]);
        // Tab goes as the eye does: the pictures first, then the panel, in both layouts.
        _stage.TabIndex = 0;
        _scroller.TabIndex = 1;
        _info.TabIndex = 1;
        _stage.Enlarge += (id, role) => Enlarge?.Invoke(id, role);
        _stage.EditAsked += () => EditAsked?.Invoke();
        _stage.DiagnoseAsked += () => DiagnoseAsked?.Invoke();
        _info.MapAsked += () => MapAsked?.Invoke();
        _info.CollectionAsked += id => CollectionAsked?.Invoke(id);
        _info.SourceAsked += link => SourceAsked?.Invoke(link);
        _info.Resized += () => Arrange();
        SizeChanged += (_, _) => ArrangeSoon();
        _scroller.Paint += (_, e) => { if (Wide) { using var edge = new Pen(DetailLook.Border(_theme)); e.Graphics.DrawLine(edge, 0, 0, 0, _scroller.Height); } };
    }

    private int Px(int n) => LogicalToDeviceUnits(n);
    internal bool Wide => ClientSize.Width >= Px(TwoColumns);
    internal RecordStage Stage => _stage;
    internal RecordSheet Info => _info;
    internal Panel Scroller => _scroller;
    /// <summary>The whole text of the record: the screen reader and Ctrl+C.</summary>
    internal ReportText Report => _info.Report;
    internal CatalogItem? Item => _item;
    /// <summary>The pictures that are on the screen now.</summary>
    internal int PictureCount => _stage.PictureCount;

    internal void Attach(ThumbnailManager? thumbs, Func<IMapTileProvider?> maps, Func<string> catalogName, Func<string, CatalogItem?> lookup)
    {
        _stage.Attach(thumbs, catalogName);
        _info.Attach(thumbs, maps, catalogName);
        _info.Lookup = lookup;
    }

    internal void Present(object? catalog, CatalogEntry? entry, CatalogIndex? index, string? folder, ArchivistImageService? service)
    {
        if (ReferenceEquals(catalog, _catalog) && ReferenceEquals(entry?.Item, _item) && folder == _folder) return;
        if (!ReferenceEquals(catalog, _catalog)) _info.ForgetCovers();
        (_catalog, _item, _folder) = (catalog, entry?.Item, folder);
        _stage.Present(catalog, _item, folder, service);
        _scroller.Visible = _stage.Visible = _item != null;
        if (_item == null || index == null) return;
        _info.Present(_item, index, folder);
        _scroller.AutoScrollPosition = Point.Empty;
        Arrange();
    }

    /// <summary>
    /// Opening the detail hides the header and the tools one after another, and the profile changes its size several times
    /// in one step of the UI thread. It is laid out once, before the next paint, at the size it ends with.
    /// </summary>
    private void ArrangeSoon()
    {
        if (!IsHandleCreated) { Arrange(); return; }
        if (_soon) return;
        _soon = true;
        BeginInvoke(() => { _soon = false; Arrange(); });
    }

    internal void Arrange()
    {
        if (_arranging || IsDisposed || ClientSize.Width < 60 || _item == null) return;
        _arranging = true;
        try
        {
            int width = ClientSize.Width, height = ClientSize.Height, bar = SystemInformation.VerticalScrollBarWidth;
            bool wide = Wide;
            _stage.Compact = _info.Compact = !wide;
            if (wide)
            {
                int panel = Math.Clamp(width * 2 / 5, Px(380), Px(560));
                if (_stage.Parent != this) { _scroller.Controls.Remove(_stage); Controls.Add(_stage); _stage.TabIndex = 0; }
                _stage.SetBounds(0, 0, width - panel, height);
                _scroller.SetBounds(width - panel, 0, panel, height);
                int inner = panel - bar - Px(1);
                int h = _info.Arrange(inner);
                _info.SetBounds(Px(1), _scroller.AutoScrollPosition.Y, inner, h);
            }
            else
            {
                // The small window: one column, the pictures first, one scroll bar for all of it.
                if (_stage.Parent != _scroller) { Controls.Remove(_stage); _scroller.Controls.Add(_stage); _stage.TabIndex = 0; }
                _scroller.SetBounds(0, 0, width, height);
                int inner = width - bar;
                int stage = _stage.HeightFor(inner), y = _scroller.AutoScrollPosition.Y;
                _stage.SetBounds(0, y, inner, stage);
                int h = _info.Arrange(inner);
                _info.SetBounds(0, y + stage, inner, h);
            }
            _scroller.Invalidate();
        }
        finally { _arranging = false; }
    }

    internal void Apply(DialogTheme theme)
    {
        _theme = theme;
        BackColor = _scroller.BackColor = DetailLook.Surface(theme);
        ForeColor = DetailLook.Text(theme);
        _stage.Apply(theme);
        _info.Apply(theme);
        PanelScroll.ApplyTheme(_scroller, theme.Dark);
        Invalidate(true);
    }

    protected override void OnDpiChangedAfterParent(EventArgs e) { base.OnDpiChangedAfterParent(e); Arrange(); }
}
