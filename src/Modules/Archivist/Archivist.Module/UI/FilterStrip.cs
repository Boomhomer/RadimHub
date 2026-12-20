using System.ComponentModel;
using RadimHub.Archivist;
using RadimHub.Controls;

namespace RadimHub.Modules.Archivist.UI;

/// <summary>
/// The choices of the filters, each with the number of records that it has in the whole catalogue. The strip holds no state:
/// it shows a question and offers a changed one. Cities and collections can be added one after another.
/// </summary>
internal sealed class FilterStrip : FlowLayoutPanel
{
    private sealed record Option(string Text, Func<CatalogQuery, CatalogQuery> Apply, Func<CatalogQuery, bool> Active) { public override string ToString() => Text; }
    private sealed record Choice(FluentComboBox Box, bool Adds);

    private readonly List<Choice> _choices = [];
    private CatalogQuery _query = new();
    private bool _filling;

    public FilterStrip()
    {
        Name = "ArchivistFilters";
        AccessibleName = "Filtry";
        AutoSize = true;
        Dock = DockStyle.Fill;
        Margin = Padding.Empty;
        Padding = new(13, 0, 13, 4);
        Visible = false;
        Add("Type", "Typ dokumentu"); Add("Category", "Období"); Add("Collection", "Kolekce", adds: true); Add("City", "Město", adds: true); Add("Gps", "Poloha GPS");
        Add("Heading", "Směr pohledu"); Add("Back", "Zadní strana"); Add("Wanted", "Wishlist"); Add("Images", "Obrázky"); Add("Incomplete", "Úplnost údajů");
    }

    /// <summary>The user changed one of the choices.</summary>
    public event Action<CatalogQuery>? Asked;

    private void Add(string name, string label, bool adds = false)
    {
        var box = new FluentComboBox { Name = "ArchivistFilter" + name, AccessibleName = label, DropDownStyle = ComboBoxStyle.DropDownList, Width = 172, Margin = new(3, 0, 5, 6), MaxDropDownItems = 14 };
        var choice = new Choice(box, adds);
        _choices.Add(choice);
        box.SelectionChangeCommitted += (_, _) => { if (!_filling && box.SelectedItem is Option option) BeginInvoke(() => Asked?.Invoke(option.Apply(_query))); };
        // A closed list would take every arrow, letter or turn of the wheel as another city.
        box.MouseWheel += (_, e) => { if (!box.DroppedDown && e is HandledMouseEventArgs handled) handled.Handled = true; };
        if (adds) box.KeyDown += (_, e) =>
        {
            if (box.DroppedDown || e.Alt || e.Control || e.KeyCode is not (Keys.Up or Keys.Down or Keys.PageUp or Keys.PageDown or Keys.Home or Keys.End or (>= Keys.A and <= Keys.Z))) return;
            box.DroppedDown = true;
            e.Handled = e.KeyCode is < Keys.A;
        };
        Controls.Add(box);
    }

    /// <summary>The choices of another version of the catalogue.</summary>
    public void Fill(CatalogSearch search)
    {
        static string With(string text, int count) => $"{text} ({count:N0})";
        Option None(string text, Func<CatalogQuery, CatalogQuery> apply) => new(text, apply, _ => false);
        Option[] YesNo(string label, string yes, string no, Func<CatalogEntry, bool> has, Func<CatalogQuery, bool?, CatalogQuery> set, Func<CatalogQuery, bool?> get)
        {
            int count = search.Entries.Count(has);
            return [None(label + ": vše", q => set(q, null)), new(With(yes, count), q => set(q, true), q => get(q) == true), new(With(no, search.Entries.Count - count), q => set(q, false), q => get(q) == false)];
        }
        Option[][] options =
        [
            [None("Typ: všechny", q => q with { Type = null }), .. search.Types.Select(t => new Option(With(CatalogText.TypeName(t.Key), t.Count), q => q with { Type = t.Key }, q => q.Type == t.Key))],
            [None("Období: všechna", q => q with { Category = null }), .. search.Categories.Select(c => new Option(With(CatalogText.Category(c.Key), c.Count), q => q with { Category = c.Key }, q => q.Category == c.Key))],
            [None("Kolekce: všechny", q => q with { Collections = CollectionMode.All, InCollections = [] }),
                new(With("V některé kolekci", search.Entries.Count(e => e.Collections.Count > 0)), q => q with { Collections = CollectionMode.Any, InCollections = [] }, q => q.Collections == CollectionMode.Any),
                new(With("V žádné kolekci", search.Entries.Count(e => e.Collections.Count == 0 && e.UncertainCollections.Count == 0)), q => q with { Collections = CollectionMode.None, InCollections = [] }, q => q.Collections == CollectionMode.None),
                .. search.Uncertain == 0 ? Array.Empty<Option>() : [new(With("Nejisté členství", search.Uncertain), q => q with { Collections = CollectionMode.Uncertain, InCollections = [] }, q => q.Collections == CollectionMode.Uncertain)],
                .. search.Collections.Select(c => new Option(With(CatalogText.OneLine(c.Label, 60), c.Count), q => q with { Collections = CollectionMode.All, InCollections = [.. q.InCollections.Where(i => i != c.Key), c.Key] }, q => q.InCollections is [var only] && only == c.Key))],
            [None("Město: všechna", q => q with { Cities = [] }), .. search.Cities.Select(c => new Option(With(c.Key.Length == 0 ? "Bez města" : CatalogText.OneLine(c.Label, 60), c.Count), q => q with { Cities = [.. q.Cities.Where(i => i != c.Key), c.Key] }, q => q.Cities is [var only] && only == c.Key))],
            YesNo("GPS", "S GPS", "Bez GPS", e => e.HasGps, (q, v) => q with { Gps = v }, q => q.Gps),
            YesNo("Směr", "Se směrem", "Bez směru", e => e.HasHeading, (q, v) => q with { Heading = v }, q => q.Heading),
            YesNo("Rub", "S rubem", "Bez rubu", e => e.HasBack, (q, v) => q with { Back = v }, q => q.Back),
            YesNo("Wishlist", "Jen wishlist", "Bez wishlistu", e => e.Item.IsWishlist, (q, v) => q with { Wanted = v }, q => q.Wanted),
            [None("Obrázky: vše", q => q with { Images = null }), .. new[] { (ImageEvidence.Undeclared, "Bez obrázku"), (ImageEvidence.MissingAtImport, "Nenalezené při importu"), (ImageEvidence.Unknown, "Neověřené") }
                .Select(i => new Option(With(i.Item2, search.Entries.Count(e => e.Images == i.Item1)), q => q with { Images = i.Item1 }, q => q.Images == i.Item1))],
            [None("Údaje: vše", q => q with { Incomplete = false }), new(With("Bez města nebo země", search.Incomplete), q => q with { Incomplete = true }, q => q.Incomplete)]
        ];
        _filling = true;
        try
        {
            for (int i = 0; i < _choices.Count; i++)
            {
                var box = _choices[i].Box;
                box.BeginUpdate();
                box.Items.Clear();
                box.Items.AddRange(options[i]);
                box.Tag = options[i][0];
                box.EndUpdate();
            }
        }
        finally { _filling = false; }
        Measure();
        Show(_query);
    }

    public void Show(CatalogQuery query)
    {
        _query = query;
        _filling = true;
        try
        {
            foreach (var (box, _) in _choices)
            {
                if (box.Items.Count == 0) continue;
                // Several cities or collections cannot be shown as one item, so the first one says how many there are.
                int several = box.Name.EndsWith("City", StringComparison.Ordinal) ? query.Cities.Count : box.Name.EndsWith("Collection", StringComparison.Ordinal) ? query.InCollections.Count : 0;
                var all = (Option)box.Tag!;
                var first = several > 1 ? new Option($"{box.AccessibleName}: vybráno {several}", q => q, _ => false) : all;
                if (((Option)box.Items[0]!).Text != first.Text) box.Items[0] = first;
                box.SelectedIndex = Math.Max(0, box.Items.Cast<Option>().ToList().FindIndex(o => o.Active(query)));
            }
        }
        finally { _filling = false; }
    }

    /// <summary>One active condition in words.</summary>
    public static string Label(CatalogSearch? search, string group, string value)
    {
        string Of(IReadOnlyList<Facet>? facets) => facets?.FirstOrDefault(f => f.Key == value)?.Label ?? value;
        return CatalogText.OneLine((group, value) switch
        {
            ("search", _) => $"Hledat: {value}",
            ("type", _) => "Typ: " + CatalogText.TypeName(value),
            ("category", _) => "Období: " + CatalogText.Category(value),
            ("collections", nameof(CollectionMode.Any)) => "V některé kolekci",
            ("collections", nameof(CollectionMode.None)) => "V žádné kolekci",
            ("collections", _) => "Nejisté členství v kolekci",
            ("collection", _) => "Kolekce: " + Of(search?.Collections),
            ("city", "") => "Bez města",
            ("city", _) => "Město: " + Of(search?.Cities),
            ("singleCity", _) => "Města s 1 záznamem",
            ("gps", "yes") => "S polohou GPS", ("gps", _) => "Bez polohy GPS",
            ("heading", "yes") => "Se směrem pohledu", ("heading", _) => "Bez směru pohledu",
            ("back", "yes") => "Se zadní stranou", ("back", _) => "Bez zadní strany",
            ("wanted", "yes") => "Jen wishlist", ("wanted", _) => "Bez wishlistu",
            ("germanName", "yes") => "S německým názvem", ("germanName", _) => "Bez německého názvu",
            ("locationLabel", "yes") => "S popisem místa", ("locationLabel", _) => "Bez popisu místa",
            ("hasTags", "yes") => "Se štítky", ("hasTags", _) => "Bez štítků",
            ("tag", _) => "Štítek: " + (search?.TagLabels.TryGetValue(value, out var tagLabel) == true ? tagLabel : value),
            ("year", _) => YearLabel(value),
            ("images", nameof(ImageEvidence.Undeclared)) => "Bez obrázku", ("images", nameof(ImageEvidence.MissingAtImport)) => "Obrázek při importu nenalezen", ("images", _) => "Obrázek neověřen",
            ("incomplete", _) => "Bez města nebo země",
            _ => value
        }, 60);
    }

    private static string YearLabel(string range)
    {
        var parts = range.Split("..", 2);
        if (parts.Length != 2) return "Rok: " + range;
        return (parts[0], parts[1]) switch
        {
            (var min, var max) when min.Length > 0 && min == max => $"Rok: {min}",
            ("", "1917") => "Rok: před 1918",
            ("", var max) when max.Length > 0 => $"Rok: do {max}",
            ("1946", "") => "Rok: po 1945",
            (var min, "") when min.Length > 0 => $"Rok: od {min}",
            (var min, var max) => $"Rok: {min}–{max}"
        };
    }

    /// <summary>Long names of cities and collections need a list wider than the box.</summary>
    private void Measure()
    {
        foreach (var (box, _) in _choices)
            box.DropDownWidth = Math.Clamp(box.Items.Cast<Option>().Take(300).Select(o => TextRenderer.MeasureText(o.Text, box.Font).Width).DefaultIfEmpty(0).Max() + LogicalToDeviceUnits(40), box.Width, LogicalToDeviceUnits(380));
    }

    public void ApplyTheme(DialogTheme look)
    {
        BackColor = look.Tokens.Canvas;
        foreach (var (box, _) in _choices) { box.Accent = look.Accent; box.BackColor = look.Tokens.Raised; box.ForeColor = look.Tokens.Text; box.Invalidate(); }
    }
}

/// <summary>The active conditions, each with its own removal, and one button for all of them. Hidden when nothing is filtered.</summary>
internal sealed class ChipBar : FlowLayoutPanel
{
    private const int Most = 12;
    private DialogTheme _look = new(true);
    private CatalogQuery _query = new();
    private CatalogSearch? _search;
    private bool _allowed, _built;

    public ChipBar()
    {
        Name = "ArchivistChips";
        AccessibleName = "Aktivní filtry";
        AutoSize = true;
        Dock = DockStyle.Fill;
        Margin = Padding.Empty;
        Padding = new(13, 0, 13, 4);
        Visible = false;
    }

    public event Action<CatalogQuery>? Asked;
    /// <summary>The bar lost the focused chip and the last one; somebody else should take the focus.</summary>
    public event Action? Emptied;

    public void Show(CatalogSearch? search, CatalogQuery query, bool allowed)
    {
        bool same = _query == query && ReferenceEquals(_search, search) && _built;
        (_search, _query, _allowed) = (search, query, allowed);
        if (same) Visible = allowed && Controls.Count > 0; else Build();
    }

    public void ApplyTheme(DialogTheme look) { _look = look; BackColor = look.Tokens.Canvas; Build(); }

    private void Build()
    {
        bool focused = ContainsFocus;
        int at = focused ? Controls.Cast<Control>().ToList().FindIndex(c => c.Focused) : -1;
        var active = _query.Active;
        SuspendLayout();
        foreach (Control old in Controls.Cast<Control>().ToArray()) { Controls.Remove(old); old.Dispose(); }
        foreach (var (group, value) in active.Take(Most))
        {
            string label = FilterStrip.Label(_search, group, value);
            Chip("ArchivistChip", label + "  ✕", "Zrušit podmínku " + label, () => _query.Without(group, value));
        }
        if (active.Count > Most) Controls.Add(new Label { Text = $"a další: {active.Count - Most}", AutoSize = true, ForeColor = _look.Tokens.Muted, Margin = new(4, 7, 4, 0) });
        if (active.Count > 0) Chip("ArchivistResetFilters", "Zrušit vše", "Zrušit hledání a všechny filtry", () => _query.Reset());
        Visible = _allowed && active.Count > 0;
        _built = true;
        ResumeLayout(true);
        if (!focused) return;
        if (active.Count == 0) Emptied?.Invoke(); else Controls[Math.Clamp(at, 0, Controls.Count - 1)].Focus();
    }

    private void Chip(string name, string text, string spoken, Func<CatalogQuery> without)
    {
        var chip = new FluentButton { Name = name, Text = text, AccessibleName = spoken, UseMnemonic = false, AutoSize = false, Height = LogicalToDeviceUnits(30), Margin = new(LogicalToDeviceUnits(3), 0, LogicalToDeviceUnits(4), LogicalToDeviceUnits(6)) };
        chip.Width = TextRenderer.MeasureText(text, Font).Width + LogicalToDeviceUnits(22);
        _look.Apply(chip, _look.Tokens.Canvas);
        // Later, because the click removes the button that raises it.
        chip.Click += (_, _) => BeginInvoke(() => Asked?.Invoke(without()));
        Controls.Add(chip);
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal IEnumerable<string> Texts => Controls.OfType<FluentButton>().Where(b => b.Name == "ArchivistChip").Select(b => b.Text[..^3]);
}

/// <summary>The menu of the module in its own colours.</summary>
internal sealed class ModuleMenu : ContextMenuStrip
{
    public ModuleMenu(DialogTheme look)
    {
        ShowImageMargin = false;
        Font = new Font("Segoe UI", 10f);
        BackColor = look.Tokens.Raised;
        ForeColor = look.Tokens.Text;
        if (!SystemInformation.HighContrast) Renderer = new ToolStripProfessionalRenderer(new Colors(look.Tokens, look.Accent));
    }

    public ToolStripMenuItem Add(string name, string text, Action run, string? keys = null, bool enabled = true)
    {
        var item = new ToolStripMenuItem(text) { Name = name, ForeColor = ForeColor, ShortcutKeyDisplayString = keys, Enabled = enabled, Padding = new(0, 3, 0, 3) };
        item.Click += (_, _) => run();
        Items.Add(item);
        return item;
    }

    protected override void Dispose(bool disposing) { var font = Font; base.Dispose(disposing); if (disposing) font.Dispose(); }

    private sealed class Colors(ControlTokens tokens, Color accent) : ProfessionalColorTable
    {
        private Color Hover => GalleryView.Mix(tokens.Raised, accent, 18);
        public override Color ToolStripDropDownBackground => tokens.Raised;
        public override Color ImageMarginGradientBegin => tokens.Raised;
        public override Color ImageMarginGradientMiddle => tokens.Raised;
        public override Color ImageMarginGradientEnd => tokens.Raised;
        public override Color MenuBorder => tokens.Border;
        public override Color MenuItemBorder => accent;
        public override Color MenuItemSelected => Hover;
        public override Color MenuItemSelectedGradientBegin => Hover;
        public override Color MenuItemSelectedGradientEnd => Hover;
        public override Color SeparatorDark => tokens.Border;
    }
}
