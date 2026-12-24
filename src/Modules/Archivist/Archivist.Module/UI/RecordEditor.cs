using System.ComponentModel;
using RadimHub.Archivist;
using RadimHub.Controls;

namespace RadimHub.Modules.Archivist.UI;

/// <summary>
/// The form over one <see cref="RecordDraft"/>. All fields exist once, the type decides which of them are shown; a hidden
/// field stays in the draft as it is. A value that the form could not show faithfully is only described and cannot be edited.
/// </summary>
internal sealed class RecordEditor : Panel
{
    private sealed record Item(string Text, string Value) { public override string ToString() => Text; }

    private sealed class Field(FieldSpec spec, Label? label, Control control, Control input, Label note)
    {
        public FieldSpec Spec { get; } = spec;
        /// <summary>Null when the control says its name itself.</summary>
        public Label? Label { get; } = label;
        public Control Control { get; } = control;
        public Control Input { get; } = input;
        /// <summary>A problem of the value, or why it cannot be edited.</summary>
        public Label Note { get; } = note;
        public bool Shown, Fixed, Filled;
        public int StandardItems;
    }

    private const int Gap = 12, TwoColumns = 520, WideEditor = 900, CardPad = 18;
    private static readonly (string Group, string Title)[] Groups = [("basic", "Základní údaje"), ("document", "Údaje dokumentu"), ("post", "Pošta"), ("place", "Místo"), ("wishlist", "Hledám")];

    /// <summary>HER-12-REVIEW-FIX (FIX-04): one section of the form, a card with its own surface, so that the rounded fields inside have the right corners.</summary>
    private sealed class EditorCard : Panel
    {
        public EditorCard(string name)
        {
            Name = "ArchivistEditorCard." + name;
            Margin = Padding.Empty;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public Color Border { get; set; }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent?.BackColor ?? BackColor);
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using var shape = GalleryView.Round(new(0, 0, Width - 1, Height - 1), LogicalToDeviceUnits(8));
            using (var fill = new SolidBrush(BackColor)) g.FillPath(fill, shape);
            using var edge = new Pen(Border);
            g.DrawPath(edge, shape);
        }
    }

    private static readonly string[] CardNames = ["media", "basic", "document", "post", "place", "wishlist", "parts"];
    private readonly Dictionary<string, EditorCard> _cards = CardNames.ToDictionary(n => n, n => new EditorCard(n), StringComparer.Ordinal);
    /// <summary>The surface of the cards, for the controls on them.</summary>
    internal static Color Surface(DialogTheme look) => SystemInformation.HighContrast ? SystemColors.Window : look.Tokens.Panel;

    private readonly Label _title = new() { Name = "ArchivistEditorTitle", Font = new Font("Segoe UI", 14f, FontStyle.Bold), AutoSize = false, AutoEllipsis = true, UseMnemonic = false };
    private readonly Label _subtitle = new() { Name = "ArchivistEditorId", AutoSize = false, AutoEllipsis = true, UseMnemonic = false };
    private readonly Panel _scroll = new() { Name = "ArchivistEditorFields", Margin = Padding.Empty };
    private readonly Panel _content = new() { Margin = Padding.Empty };
    private readonly Label _status = new() { Name = "ArchivistEditorStatus", AutoSize = false, UseMnemonic = false, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft };
    private readonly FluentButton _save = new() { Name = "ArchivistSave", Text = "Uložit", Primary = true, Size = new(92, 34) };
    private readonly FluentButton _cancel = new() { Name = "ArchivistCancelEdit", Text = "Zrušit", Size = new(88, 34) };
    private readonly Label _typeLabel = new() { Text = "Typ dokumentu", AutoSize = false, UseMnemonic = false };
    private readonly FluentComboBox _type = new() { Name = "ArchivistEditType", AccessibleName = "Typ dokumentu", DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly List<Field> _fields = [];
    private readonly Dictionary<string, Label> _headings = new(StringComparer.Ordinal);
    private readonly Label _tagsLabel = new() { Text = "Štítky", AutoSize = false, UseMnemonic = false };
    private readonly TagEditor _tags = new();
    private readonly FlowLayoutPanel _hints = new() { Name = "ArchivistPlaceHints", AccessibleName = "Návrhy míst", Margin = Padding.Empty, Visible = false };
    private readonly FluentButton _makeTitle = new() { Name = "ArchivistMakeTitle", Text = "Navrhnout název", AccessibleName = "Navrhnout přirozený název z místa, motivu a období" };
    private readonly Label _partsHeading = new() { Text = "Součásti dokumentu", AutoSize = false, UseMnemonic = false, Font = new Font("Segoe UI", 10f, FontStyle.Bold) };
    private readonly Label _parts = new() { Name = "ArchivistParts", AutoSize = false, UseMnemonic = false };
    private readonly FluentButton _addPart = new() { Name = "ArchivistAddPart", Text = "Přidat součást ▾", AccessibleName = "Přidat součást nebo stranu" };
    private readonly FluentButton _managePages = new() { Name = "ArchivistManagePages", Text = "Strany a panely…", AccessibleName = "Spravovat strany a panely dokumentu", Visible = false };
    private readonly FluentButton _undoParts = new() { Name = "ArchivistUndoParts", Text = "Vrátit přidané" };
    private readonly Label _geoHeading = new() { Text = "Poloha a směr pohledu (GPS)", AutoSize = false, UseMnemonic = false, Font = new Font("Segoe UI", 10f, FontStyle.Bold) };
    private readonly Label _geoSummary = new() { Name = "ArchivistEditorGeo", AutoSize = false, UseMnemonic = false };
    private readonly FluentButton _editLocation = new() { Name = "ArchivistEditLocation", Text = "Vybrat na mapě…" };
    private readonly FluentButton _editHeading = new() { Name = "ArchivistEditHeading", Text = "Směr pohledu…" };
    private readonly FluentButton _clearLocation = new() { Name = "ArchivistClearLocation", Text = "Odebrat GPS" };
    private readonly Label _imagesHeading = new() { Text = "Obrázky", AutoSize = false, UseMnemonic = false, Font = new Font("Segoe UI", 10f, FontStyle.Bold) };
    private readonly ImageDropSlot _front = new("front", "Líc"), _back = new("back", "Rub");
    private ModuleMenu? _partMenu;
    private IReadOnlyList<PlaceEntry> _places = [];
    private IReadOnlyList<Facet> _cities = [];
    private string _hintsFor = "";
    private bool _partsAdded, _picking, _geoCanEdit, _geoHasGps;
    private readonly Label _kept = new() { Name = "ArchivistEditorKept", AutoSize = false, UseMnemonic = false };
    private readonly ToolTip _tips = new();
    private DialogTheme _look = new(true);
    private bool _loading, _arranging, _ready, _layoutDirty = true, _suppressArrange;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal bool SuppressArrange
    {
        get => _suppressArrange;
        set { _suppressArrange = value; if (!value && _layoutDirty) Arrange(); }
    }
    private int _typeStandardCount, _lineHeight, _strongHeight, _lastArrangedWidth;

    public RecordEditor()
    {
        Name = "ArchivistEditor";
        AccessibleName = "Úprava záznamu";
        Margin = Padding.Empty;
        Visible = false;
        foreach (string name in CardNames) _content.Controls.Add(_cards[name]);
        _cards["basic"].Controls.AddRange([_typeLabel, _type]);
        _cards["media"].Controls.AddRange([_imagesHeading, _front, _back]);
        foreach (var slot in Slots)
        {
            slot.FileOffered += Offer;
            slot.PickAsked += s => { if (Refused() == false && PickImage?.Invoke() is { } file) Offer(s, file); };
            slot.Changed += () => { if (Draft != null) ShowStatus(null); };
        }
        foreach (var (group, title) in Groups)
        {
            var heading = new Label { Text = title, AutoSize = false, UseMnemonic = false, Font = new Font("Segoe UI", 10f, FontStyle.Bold) };
            _headings.Add(group, heading);
            _cards[group].Controls.Add(heading);
            foreach (var spec in RecordSchema.All.Where(f => f.Group == group)) _fields.Add(Create(spec));
            if (group == "basic") _cards[group].Controls.AddRange([_tagsLabel, _tags, _hints, _makeTitle]);
        }
        _cards["place"].Controls.AddRange([_geoHeading, _geoSummary, _editLocation, _editHeading, _clearLocation]);
        _cards["parts"].Controls.AddRange([_partsHeading, _parts, _addPart, _managePages, _undoParts]);
        _content.Controls.Add(_kept);
        _scroll.Controls.Add(_content);
        Controls.AddRange([_title, _subtitle, _scroll, _status, _cancel, _save]);
        PanelScroll.Attach(_scroll);
        _type.SelectedIndexChanged += (_, _) => ChangeType();
        _tags.Changed += () => { if (!_loading) Touched("tags"); };
        _tags.Resized += Arrange;
        _save.Click += (_, _) => SaveAsked?.Invoke();
        _cancel.Click += (_, _) => CancelAsked?.Invoke();
        foreach (string path in (string[])["city", "germanName", "country"])
            _fields.First(f => f.Spec.Path == path).Input.KeyDown += (_, e) => { if (e.KeyData == Keys.Down && _hintsFor == path && _hints.Controls.Count > 0) { _hints.Controls[0].Focus(); e.Handled = e.SuppressKeyPress = true; } };
        _makeTitle.Click += (_, _) => SuggestTitle();
        _addPart.Click += (_, _) => { _partMenu?.Dispose(); _partMenu = BuildPartMenu(); _partMenu.Show(_addPart, new Point(0, _addPart.Height)); };
        _managePages.Click += (_, _) => ManagePagesAsked?.Invoke();
        _undoParts.Click += (_, _) => { Draft!.UndoComponents(); _partsAdded = false; ShowParts(); Arrange(); _addPart.Focus(); ShowStatus(null); };
        _editLocation.Click += (_, _) => LocationPickerAsked?.Invoke(false);
        _editHeading.Click += (_, _) => LocationPickerAsked?.Invoke(true);
        _clearLocation.Click += (_, _) => { if (Draft is { CanEditLocation: true }) { Draft.SetLocation(null, null); Draft.SetViewHeading(null, null, null); RefreshGeo(); } };
        _tips.SetToolTip(_makeTitle, "Navrhnout přirozený název z dostupného místa, motivu a období (bez ID)");
        _tips.SetToolTip(_editLocation, "Otevřít mapový editor pro zadání nebo úpravu GPS souřadnic");
        _tips.SetToolTip(_editHeading, "Otevřít vizuální editor směru pohledu a výseče");
        _tips.SetToolTip(_clearLocation, "Odstranit GPS souřadnice a směr pohledu z tohoto konceptu");
        _tips.SetToolTip(_save, "Uložit záznam (Ctrl+S nebo Ctrl+Enter)"); _tips.SetToolTip(_cancel, "Ukončit úpravu bez uložení (Esc)");
        _scroll.SizeChanged += (_, _) => { if (_scroll.Width != _lastArrangedWidth || _layoutDirty) { _layoutDirty = true; Arrange(); } };
        _scroll.HorizontalScroll.Enabled = false;
        _ready = true;
    }

    // ---- Images (RV-11) ---------------------------------------------------------------------------------------------------

    private ImageDropSlot[] Slots => [_front, _back];
    internal ImageDropSlot FrontSlot => _front;
    internal ImageDropSlot BackSlot => _back;
    /// <summary>The sides chosen in this edit. They are stored with the record only after it is saved.</summary>
    public IReadOnlyList<(string Role, string File)> PendingImages => [.. Slots.Where(s => s.Pending != null).Select(s => (s.Role, s.Pending!))];
    /// <summary>HER-13-01B: sides marked for unlinking on save (never deletes files on disk).</summary>
    public IReadOnlyList<string> PendingRemovals => [.. Slots.Where(s => s.PendingRemove).Select(s => s.Role)];
    /// <summary>Why no image can be chosen now (no media folder), or null.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Func<string?>? ImageRefusal { get; set; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Func<string?>? PickImage { get; set; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Func<string, bool, CancellationToken, Task<Bitmap?>>? LoadPreview { get => _front.LoadPreview; set => _front.LoadPreview = _back.LoadPreview = value; }

    private bool? Refused()
    {
        if (Draft == null || _locked) return null;
        if (ImageRefusal?.Invoke() is not { } reason) return false;
        ShowStatus(reason, error: true);
        return true;
    }

    private void Offer(ImageDropSlot slot, string file)
    {
        if (Refused() != false) return;
        string? now = slot.Pending != null ? Path.GetFileName(slot.Pending) : slot.Stored;
        if (now != null && ConfirmOverwrite != null && !ConfirmOverwrite($"Nahradit {slot.Caption.ToLowerInvariant()}?",
            $"Obrázek „{CatalogText.OneLine(now, 60)}“ nahradí „{CatalogText.OneLine(Path.GetFileName(file), 60)}“. Původní soubor zůstane na disku beze změny.", file)) return;
        slot.Accept(file);
    }

    private void BeginImages(CatalogItem? item)
    {
        var declared = item == null ? [] : MediaSlot.Declared(item).Where(s => !s.IsMainDocumentMirror).ToArray();
        foreach (var slot in Slots)
        {
            var stored = declared.FirstOrDefault(d => d.Role == slot.Role);
            string? name = stored == null ? null
                : stored.FileName.Length > 0 ? stored.FileName
                : stored.Path.Length > 0 ? Path.GetFileName(stored.Path.Replace('\\', '/').Split('/')[^1])
                : stored.Embedded ? "obrázek vložený v katalogu"
                : "prázdná vazba bez souboru";
            slot.Begin(name, stored is { Path.Length: > 0 } ? stored.Path : null);
        }
    }

    public event Action? SaveAsked;
    public event Action? CancelAsked;
    public event Action? ManagePagesAsked;
    public event Action<bool>? LocationPickerAsked;
    /// <summary>Asks confirmation before overwriting an existing non-empty value (heading, detail, proposed).</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Func<string, string, string, bool>? ConfirmOverwrite { get; set; }

    private void SuggestTitle()
    {
        if (Draft == null) return;
        string proposed = BulkPlan.TitleOf(Draft);
        if (proposed.Length == 0) { ShowStatus("Pro návrh názvu nejprve vyplňte město, místo nebo období."); return; }
        var input = _fields.First(f => f.Spec.Path == "title").Input;
        string existing = input.Text.Trim();
        if (existing.Length > 0 && !string.Equals(existing, proposed, StringComparison.Ordinal))
        {
            if (ConfirmOverwrite != null && !ConfirmOverwrite("Přepsat existující název?", $"Stávající název „{CatalogText.OneLine(existing, 80)}“ bude nahrazen návrhem „{CatalogText.OneLine(proposed, 80)}“.", proposed))
                return;
        }
        input.Text = proposed;
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public RecordDraft? Draft { get; private set; }
    /// <summary>Also a tag that is typed but not added yet is unfinished work.</summary>
    public bool IsDirty => Draft is { } draft && (draft.IsDirty || _tags.Pending || _front.Pending != null || _back.Pending != null || _front.PendingRemove || _back.PendingRemove);
    public string StatusText => _status.Text;
    public bool ListOpen => _type.DroppedDown || _fields.Any(f => f.Input is ComboBox { DroppedDown: true });

    private Field Create(FieldSpec spec)
    {
        string name = CatalogText.FieldName(spec.Path), id = "ArchivistEdit." + spec.Path;
        var note = new Label { AutoSize = false, UseMnemonic = false, Visible = false, Name = id + ".note" };
        var label = new Label { Text = name, AutoSize = false, UseMnemonic = false };
        Control input, control;
        switch (spec.Kind)
        {
            case FieldKind.Flag:
                // The first click on a value that is not known says yes; the system one would say no.
                var check = new FluentCheckBox { Text = name, AutoSize = true, UseMnemonic = false, AutoCheck = false };
                check.Click += (_, _) => check.CheckState = check.CheckState == CheckState.Checked ? CheckState.Unchecked : CheckState.Checked;
                check.CheckStateChanged += (_, _) => { if (!_loading && check.CheckState != CheckState.Indeterminate) { Draft!.SetFlag(spec.Path, check.Checked); Touched(spec.Path); } };
                input = control = check;
                label = null;
                break;
            case FieldKind.TriState or FieldKind.Choice:
                var combo = new FluentComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
                combo.SelectedIndexChanged += (_, _) =>
                {
                    if (_loading || combo.SelectedItem is not Item item) return;
                    if (spec.Kind == FieldKind.TriState && item.Value is "yes" or "no" or "unknown") Draft!.SetFlag(spec.Path, item.Value switch { "yes" => true, "no" => false, _ => null });
                    else Draft!.SetText(spec.Path, item.Value);
                    Touched(spec.Path);
                };
                input = control = combo;
                break;
            case FieldKind.LongText:
                var area = new TextBox { Multiline = true, AcceptsReturn = true, ScrollBars = ScrollBars.Vertical, BorderStyle = BorderStyle.None, MaxLength = 100_000 };
                area.TextChanged += (_, _) => Typed(area.Text);
                input = area;
                control = new FramedBox(area);
                break;
            default:
                var box = new FluentTextBox { MaxLength = 100_000, PlaceholderText = spec.Kind == FieldKind.Date ? "RRRR-MM-DD nebo volný údaj" : "" };
                box.TextChanged += (_, _) => Typed(box.Text);
                input = control = box;
                break;
        }
        input.Name = id;
        input.AccessibleName = name;
        control.Visible = false;
        var card = _cards[spec.Group];
        if (label != null) { label.Visible = false; card.Controls.Add(label); }
        card.Controls.Add(control);
        card.Controls.Add(note);
        return new(spec, label, control, input, note);

        void Typed(string text) { if (!_loading) { Draft!.SetText(spec.Path, text); Touched(spec.Path); if (spec.Path is "city" or "germanName" or "country" && !_picking) ShowHints(spec.Path, text); } }
    }

    // ---- The draft ------------------------------------------------------------------------------------------------------

    /// <param name="known">Tags of the catalogue, the most used first.</param>
    /// <param name="places">The dictionary of places and the cities of the catalogue, offered while a city is typed.</param>
    public void Begin(RecordDraft draft, CatalogItem? item, IReadOnlyList<string> known, IReadOnlyList<PlaceEntry> places, IReadOnlyList<Facet> cities)
    {
        Draft = draft;
        (_places, _cities, _partsAdded) = (places, cities, false);
        ClearHints();
        _loading = true;
        SuspendLayout();
        _content.SuspendLayout();
        try
        {
            _title.Text = item == null ? "Nový záznam" : "Úprava: " + CatalogText.Title(item);
            _subtitle.Text = item == null ? "ID dostane až při uložení." : "ID " + CatalogText.OneLine(item.Id);
            if (_typeStandardCount == 0)
            {
                foreach (string known170 in RecordSchema.Types) _type.Items.Add(new Item(CatalogText.TypeName(known170), known170));
                _typeStandardCount = _type.Items.Count;
            }
            while (_type.Items.Count > _typeStandardCount) _type.Items.RemoveAt(_type.Items.Count - 1);
            string type = draft.Type;
            int typeIndex = -1;
            for (int i = 0; i < RecordSchema.Types.Count; i++) if (RecordSchema.Types[i] == type) { typeIndex = i; break; }
            if (typeIndex < 0)
            {
                _type.Items.Add(new Item(type.Length == 0 ? "Neuveden" : $"Neznámý typ „{CatalogText.OneLine(type, 60)}“", type));
                typeIndex = _type.Items.Count - 1;
            }
            _type.SelectedIndex = typeIndex;
            _type.Enabled = draft.CanEdit("documentType");
            // RV-06: Only fill fields belonging to the active document type; hidden fields stay unmaterialized until ChangeType().
            var shown = RecordSchema.For(type).Select(f => f.Path).ToHashSet(StringComparer.Ordinal);
            foreach (var field in _fields)
            {
                field.Shown = shown.Contains(field.Spec.Path);
                if (field.Shown) { Fill(field); field.Filled = true; }
                else
                {
                    field.Filled = false;
                    if (field.Control.Visible) field.Control.Visible = false;
                    if (field.Label is { Visible: true } lbl) lbl.Visible = false;
                    if (field.Note.Visible) field.Note.Visible = false;
                }
            }
            _tags.Begin(draft, known);
            _kept.Text = item == null ? "Do kolekce přidáte záznam po uložení v galerii. Líc a rub připojíte v oddílu Obrázky přetažením nebo výběrem souboru." : CatalogText.Kept(item);
            BeginImages(item);
            ShowGeo();
            ShowParts();
        }
        finally { _content.ResumeLayout(false); _loading = false; ResumeLayout(false); }
        _layoutDirty = true;
        Arrange();
        _scroll.AutoScrollPosition = Point.Empty;
        ShowStatus(null);
    }

    public void End() { Draft = null; _tags.End(); ClearHints(); _partMenu?.Close(); foreach (var slot in Slots) slot.End(); }

    // ---- Places and parts -----------------------------------------------------------------------------------------------

    internal IEnumerable<string> Hints => _hints.Controls.Cast<Control>().Select(c => c.Text);
    internal string PartsText => _parts.Text;
    internal string GeoText => _geoSummary.Text;

    public void RefreshGeo()
    {
        if (Draft == null) return;
        ShowGeo();
        Arrange();
        ShowStatus(null);
    }

    private void ShowGeo()
    {
        var draft = Draft!;
        if (!draft.CanEditLocation)
        {
            _geoCanEdit = _geoHasGps = false;
            _geoSummary.Text = "Uložená poloha má neobvyklou podobu a zachová se beze změny.";
            _editLocation.Visible = _editHeading.Visible = _clearLocation.Visible = false;
            return;
        }
        bool hasGps = draft.Latitude is { } lat && draft.Longitude is { } lon && double.IsFinite(lat) && double.IsFinite(lon) && lat is >= -90 and <= 90 && lon is >= -180 and <= 180;
        _geoCanEdit = true;
        _geoHasGps = hasGps;
        if (hasGps)
        {
            var cz = System.Globalization.CultureInfo.GetCultureInfo("cs-CZ");
            string coords = $"{draft.Latitude!.Value.ToString("0.######", cz)}°, {draft.Longitude!.Value.ToString("0.######", cz)}°";
            if (draft.ViewHeading is { } h)
            {
                double fov = draft.ViewFov ?? GeoMath.DefaultFovDegrees;
                double range = draft.ViewRange ?? GeoMath.DefaultRangeMeters;
                coords += $" · Směr {h.ToString("0.#", cz)}° (úhel {fov.ToString("0.#", cz)}°, dosah {range.ToString("0", cz)} m)";
            }
            _geoSummary.Text = coords;
        }
        else
        {
            _geoSummary.Text = "Bez GPS souřadnic.";
        }
        _editLocation.Visible = true;
        _editHeading.Visible = hasGps;
        _clearLocation.Visible = hasGps;
    }

    private void ClearHints()
    {
        foreach (Control old in _hints.Controls.Cast<Control>().ToArray()) { _hints.Controls.Remove(old); old.Dispose(); }
        _hintsFor = "";
    }

    /// <summary>Pairs of the dictionary/cities or offline ISO-2 countries for the typed text. Nothing is filled in by itself.</summary>
    private void ShowHints(string path, string text)
    {
        bool had = _hints.Controls.Count > 0;
        ClearHints();
        _hintsFor = path;
        if (path == "country")
        {
            string trimmed = text.Trim();
            if (trimmed.Length > 0)
            {
                string current = Draft!.Text("country").Trim();
                foreach (var country in CountryCatalog.Search(trimmed).Where(c => !c.CzechName.Equals(current, StringComparison.OrdinalIgnoreCase)).Take(8))
                {
                    string name = $"{country.Code} – {country.CzechName}";
                    var chip = new FluentButton { Text = name, AccessibleName = "Doplnit zemi " + country.CzechName, UseMnemonic = false, Height = Px(30), Margin = new(0, 0, Px(6), Px(6)) };
                    chip.Width = TextRenderer.MeasureText(name, Font).Width + Px(22);
                    _look.Apply(chip, Surface(_look));
                    string targetName = country.CzechName;
                    chip.Click += (_, _) => BeginInvoke(() => FillCountry(targetName));
                    _hints.Controls.Add(chip);
                }
            }
            if (had || _hints.Controls.Count > 0) Arrange();
            return;
        }
        foreach (var place in PlaceDictionary.Suggest(text, _places, _cities).Where(p => p.City != Draft!.Text("city") || p.German != null && p.German != Draft.Text("germanName") || p.CountryCode != null && CountryCatalog.Find(p.CountryCode)?.CzechName != Draft.Text("country")))
        {
            string countryTag = place.CountryCode != null ? $" ({place.CountryCode})" : "";
            string name = CatalogText.OneLine(place.City, 54) + (place.German is { Length: > 0 } german ? " – " + CatalogText.OneLine(german, 54) : "") + countryTag;
            var chip = new FluentButton { Text = name, AccessibleName = "Doplnit " + name, UseMnemonic = false, Height = Px(30), Margin = new(0, 0, Px(6), Px(6)) };
            chip.Width = TextRenderer.MeasureText(name, Font).Width + Px(22);
            _look.Apply(chip, Surface(_look));
            chip.Click += (_, _) => BeginInvoke(() => Fill(place));
            _hints.Controls.Add(chip);
        }
        if (had || _hints.Controls.Count > 0) Arrange();

        void FillCountry(string countryName)
        {
            if (Draft == null) return;
            _picking = true;
            try
            {
                if (_fields.First(f => f.Spec.Path == "country") is { Fixed: false } countryField)
                    countryField.Input.Text = countryName;
            }
            finally { _picking = false; }
            _fields.First(f => f.Spec.Path == "country").Input.Focus();
            ClearHints();
            Arrange();
        }

        void Fill(PlaceSuggestion place)
        {
            if (Draft == null) return;
            string? countryName = CountryCatalog.Find(place.CountryCode)?.CzechName;
            _picking = true;
            try
            {
                if (_fields.First(f => f.Spec.Path == "city") is { Fixed: false } cityField)
                    cityField.Input.Text = place.City;

                foreach (var (target, label, proposed) in new[] { ("germanName", "německý název", place.German), ("country", "zemi", countryName) })
                {
                    if (string.IsNullOrWhiteSpace(proposed)) continue;
                    var field = _fields.First(f => f.Spec.Path == target);
                    if (field.Fixed) continue;
                    string existing = field.Input.Text.Trim();
                    if (existing.Length == 0 || string.Equals(existing, proposed, StringComparison.Ordinal))
                    {
                        field.Input.Text = proposed;
                    }
                    else if (ConfirmOverwrite != null && ConfirmOverwrite($"Přepsat {label}?", $"Pole již obsahuje „{CatalogText.OneLine(existing, 80)}“. Nahradit hodnotou ze slovníku „{CatalogText.OneLine(proposed, 80)}“?", proposed))
                    {
                        field.Input.Text = proposed;
                    }
                }
            }
            finally { _picking = false; }
            _fields.First(f => f.Spec.Path == path).Input.Focus();
            ClearHints();
            Arrange();
        }
    }

    internal ModuleMenu BuildPartMenu()
    {
        var menu = new ModuleMenu(_look);
        foreach (string component in RecordSchema.ExtraComponents(Draft!.Type)) menu.Add("ArchivistAddPart." + component, RecordSchema.ComponentName(component), () => Add(() => Draft.AddComponent(component)));
        if (Draft.CanAddPage) { menu.Items.Add(new ToolStripSeparator()); menu.Add("ArchivistAddPage", "Strana hlavního dokumentu", () => Add(Draft.AddPage)); }
        return menu;

        void Add(Action change) { if (Draft == null) return; change(); _partsAdded = true; ShowParts(); Arrange(); ShowStatus(null); }
    }

    private void ShowParts()
    {
        var draft = Draft!;
        _parts.Text = draft.IsNew ? "Hlavní dokument se stranami podle typu vznikne při uložení. Další součásti přidáte potom."
            : draft.ComponentsUnusual ? "Součásti mají neobvyklou podobu a zůstanou beze změny."
            : draft.Components.Count == 0 ? "Záznam zatím nemá uložené žádné součásti."
            : string.Join("\n", draft.Components.Take(CatalogText.OtherFields).Select(CatalogText.Part).Select(p => $"{p.Type}: {p.Text}")) + (draft.Components.Count > CatalogText.OtherFields ? $"\n… a dalších {draft.Components.Count - CatalogText.OtherFields}" : "");
        _addPart.Visible = draft.CanAddComponents;
        _managePages.Visible = !draft.IsNew && RecordSchema.IsMultiPageType(draft.Type);
        _undoParts.Visible = _partsAdded;
    }

    public void FocusFirst() => _fields[0].Input.Focus();

    private void Fill(Field field)
    {
        var spec = field.Spec;
        var draft = Draft!;
        string text = draft.Text(spec.Path), shown = text;
        field.Fixed = !draft.CanEdit(spec.Path);
        string? note = null;
        switch (field.Input)
        {
            case TextBox box:
                shown = text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace("\n", "\r\n", StringComparison.Ordinal);
                box.Text = field.Fixed ? "" : shown;
                // A control that cannot hold the value exactly would cut it at the first edit.
                if (box.Text != shown || !box.Multiline && shown.Contains('\n')) { field.Fixed = true; box.Text = ""; }
                break;
            case CheckBox check:
                bool? flag = draft.Flag(spec.Path);
                check.CheckState = flag switch { true => CheckState.Checked, false => CheckState.Unchecked, _ => CheckState.Indeterminate };
                if (flag == null && text.Length > 0 && !field.Fixed) note = $"Uloženo jako „{CatalogText.OneLine(text, 60)}“.";
                break;
            case ComboBox combo:
                if (field.StandardItems == 0)
                {
                    if (spec.Kind == FieldKind.TriState) combo.Items.AddRange([new Item("Není známo", "unknown"), new Item("Ano", "yes"), new Item("Ne", "no")]);
                    else combo.Items.AddRange([.. spec.Choices.Select(c => new Item(CatalogText.Choice(spec.Path, c), c))]);
                    field.StandardItems = combo.Items.Count;
                }
                while (combo.Items.Count > field.StandardItems) combo.Items.RemoveAt(combo.Items.Count - 1);
                int at = spec.Kind == FieldKind.TriState ? draft.Flag(spec.Path) switch { true => 1, false => 2, _ => text.Length == 0 ? 0 : -1 } : Array.IndexOf(spec.Choices, text);
                if (at < 0)
                {
                    // The stored value has no place among the known ones, so it stays offered as it is.
                    combo.Items.Add(new Item(text.Length == 0 ? "Neuvedeno" : $"Uloženo: {CatalogText.OneLine(text, 60)}", text));
                    at = combo.Items.Count - 1;
                }
                combo.SelectedIndex = at;
                break;
        }
        if (field.Fixed) note = $"Uložená hodnota je neobvyklá a zde se nedá upravit, zachová se beze změny: {CatalogText.OneLine(text, 200)}";
        SetNote(field, note, error: false);
        field.Control.Enabled = !field.Fixed;
    }

    private void ChangeType()
    {
        if (_loading || _type.SelectedItem is not Item item || Draft == null || Draft.Type == item.Value) return;
        Draft.SetType(item.Value);
        Touched("documentType");
        ShowType();
    }

    private void ShowType()
    {
        var shown = RecordSchema.For(Draft!.Type).Select(f => f.Path).ToHashSet(StringComparer.Ordinal);
        _loading = true;
        try
        {
            foreach (var field in _fields)
            {
                field.Shown = shown.Contains(field.Spec.Path);
                if (field.Shown && !field.Filled) { Fill(field); field.Filled = true; }
            }
        }
        finally { _loading = false; }
        ShowGeo();
        ShowParts();
        _layoutDirty = true;
        Arrange();
    }

    private void Touched(string path)
    {
        if (_fields.FirstOrDefault(f => f.Spec.Path == path) is { Fixed: false, Note.Text.Length: > 0 } field) { SetNote(field, null, error: false); Arrange(); }
        ShowStatus(null);
    }

    /// <summary>Says what is wrong right at the fields and goes to the first of them.</summary>
    public bool Check()
    {
        _tags.Flush();
        var problems = Draft!.Problems();
        foreach (var field in _fields.Where(f => !f.Fixed))
            if (problems.FirstOrDefault(p => p.Path == field.Spec.Path) is { } problem) SetNote(field, problem.Message, error: true);
            else if (field.Note.Tag is true) SetNote(field, null, error: false);
        Arrange();
        if (problems.Count == 0) return true;
        if (_fields.FirstOrDefault(f => f.Spec.Path == problems[0].Path) is { } first)
        {
            // A problem in a field of another type can only be repaired when the field is seen.
            if (!first.Shown) { if (!first.Filled) { _loading = true; try { Fill(first); first.Filled = true; } finally { _loading = false; } } first.Shown = true; _layoutDirty = true; Arrange(); }
            first.Input.Focus();
            _scroll.ScrollControlIntoView(first.Control);
            _scroll.ScrollControlIntoView(first.Note);
        }
        ShowStatus(problems.Count == 1 ? "Neuloženo, opravte označené pole." : $"Neuloženo, polí k opravě: {problems.Count}.", error: true);
        return false;
    }

    private void SetNote(Field field, string? text, bool error)
    {
        field.Note.Text = text ?? "";
        field.Note.Visible = text != null;
        field.Note.Tag = error;
        field.Note.ForeColor = error ? _look.Tokens.Error : _look.Tokens.Muted;
        if (field.Input is FluentTextBox box) box.InvalidInput = error;
        field.Input.AccessibleDescription = text;
    }

    /// <summary>Null shows the plain state of the draft.</summary>
    public void ShowStatus(string? text, bool error = false)
    {
        _status.Text = text ?? (IsDirty ? "Neuložené změny" : Draft?.IsNew == true ? "Zatím prázdný" : "Beze změn");
        _status.ForeColor = error ? _look.Tokens.Error : IsDirty ? _look.Tokens.Text : _look.Tokens.Muted;
        _tips.SetToolTip(_status, _status.Text);
        if (text != null) _status.AccessibilityObject.RaiseAutomationNotification(System.Windows.Forms.Automation.AutomationNotificationKind.Other, System.Windows.Forms.Automation.AutomationNotificationProcessing.ImportantMostRecent, text);
        UpdateButtons();
    }

    /// <summary>While the draft is being saved nothing can change under the save.</summary>
    public void Lock(bool locked) { _content.Enabled = !locked; _cancel.Enabled = !locked; _locked = locked; UpdateButtons(); }
    private bool _locked;

    private void UpdateButtons()
    {
        _save.Enabled = !_locked && IsDirty;
        _look.Apply(_save, _look.Tokens.Canvas); _look.Apply(_cancel, _look.Tokens.Canvas);
    }

    // ---- Layout ---------------------------------------------------------------------------------------------------------

    private int Px(int logical) => LogicalToDeviceUnits(logical);

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        if (!_ready || ClientSize.Width == 0) return;
        int edge = Px(16), mark = Px(16), width = Math.Max(1, ClientSize.Width - edge - mark - Px(8)), foot = Px(34), line = TextRenderer.MeasureText("Ág", Font).Height;
        int titleH = TextRenderer.MeasureText("Ág", _title.Font).Height + Px(2);
        _title.SetBounds(edge + mark, Px(10), width, titleH);
        _subtitle.SetBounds(edge + mark, _title.Bottom, width, line + Px(2));
        int top = _subtitle.Bottom + Px(12), bottom = ClientSize.Height - foot - Px(18);
        _scroll.SetBounds(0, top, ClientSize.Width, Math.Max(1, bottom - top));
        _save.SetBounds(ClientSize.Width - Px(16) - Px(92), bottom + Px(10), Px(92), foot);
        _cancel.SetBounds(_save.Left - Px(8) - Px(88), bottom + Px(10), Px(88), foot);
        _status.SetBounds(edge, bottom + Px(4), Math.Max(1, _cancel.Left - edge - Px(6)), Math.Max(foot, 2 * line + Px(2)));
        Invalidate();
    }

    /// <summary>The accent mark of the header and the rules that close the scrolled form above and below.</summary>
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (!_ready) return;
        bool contrast = SystemInformation.HighContrast;
        using (var bar = new SolidBrush(contrast ? SystemColors.WindowText : _look.Accent)) e.Graphics.FillRectangle(bar, Px(16), _title.Top + Px(2), Px(4), _subtitle.Bottom - _title.Top - Px(4));
        using var rule = new Pen(contrast ? SystemColors.WindowText : _look.Tokens.Border);
        e.Graphics.DrawLine(rule, Px(16), _scroll.Top - 1, ClientSize.Width - Px(16), _scroll.Top - 1);
        e.Graphics.DrawLine(rule, Px(16), _scroll.Bottom, ClientSize.Width - Px(16), _scroll.Bottom);
    }

    protected override void OnFontChanged(EventArgs e) { _lineHeight = _strongHeight = 0; base.OnFontChanged(e); }
    protected override void OnDpiChangedAfterParent(EventArgs e) { _lineHeight = _strongHeight = 0; base.OnDpiChangedAfterParent(e); }

    /// <summary>
    /// HER-12-REVIEW-FIX (FIX-04): the form in cards. In a wide editor the images and the parts have their own column on the
    /// left and the data are on the right; otherwise everything is below each other, the images first. Inside a card the
    /// short fields are in two columns when there is room. The order of Tab is the order of reading.
    /// </summary>
    private void Arrange()
    {
        if (!_ready || _arranging || _loading || _suppressArrange || Draft == null || _scroll.ClientSize.Width == 0) return;
        _arranging = true;
        _lastArrangedWidth = _scroll.Width;
        _layoutDirty = false;
        _content.SuspendLayout();
        try
        {
            // The place of the scroll bar is always left free, so the fields do not move when it appears.
            int room = Math.Max(1, _scroll.Width - SystemInformation.VerticalScrollBarWidth), outer = Px(16), gap = Px(14), pad = Px(CardPad);
            int width = Math.Max(Px(160), room - outer - Px(8));
            bool columns = width >= Px(WideEditor);
            int left = columns ? Math.Clamp(width * 2 / 5, Px(360), Px(560)) : width, right = columns ? width - left - gap : width;
            int line = _lineHeight > 0 ? _lineHeight : _lineHeight = TextRenderer.MeasureText("Ágj", Font).Height;
            int strong = _strongHeight > 0 ? _strongHeight : _strongHeight = TextRenderer.MeasureText("Ágj", _headings["basic"].Font).Height;
            int tab = 0;
            int Text(Label label, int x, int at, int w, int height)
            {
                var r = new Rectangle(x, at, w, height);
                if (label.Bounds != r) label.Bounds = r;
                return at + height;
            }
            int Wrapped(Label label, int w) => TextRenderer.MeasureText(label.Text, label.Font, new(w, int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.TextBoxControl).Height + Px(2);

            // Fields of one group inside a card, from y; returns the bottom.
            int Fields(string group, int y, int full)
            {
                bool two = full >= Px(TwoColumns);
                int half = (full - Px(Gap)) / 2, column = 0, rowBottom = y;
                int Hints(int at)
                {
                    int x = 0, height = Px(36);
                    foreach (Control chip in _hints.Controls)
                    {
                        chip.Width = Math.Min(chip.Width, full);
                        if (x > 0 && x + chip.Width > full) { x = 0; height += Px(36); }
                        x += chip.Width + Px(6);
                    }
                    _hints.Visible = true;
                    _hints.SetBounds(pad, at - Px(4), full + Px(6), height);
                    _hints.TabIndex = tab++;
                    return at - Px(4) + height + Px(2);
                }
                foreach (var field in _fields.Where(f => f.Spec.Group == group))
                {
                    field.Control.Visible = field.Shown;
                    if (field.Label != null) field.Label.Visible = field.Shown;
                    field.Note.Visible = field.Shown && field.Note.Text.Length > 0;
                    if (!field.Shown) continue;
                    bool wide = !two || field.Spec.Kind == FieldKind.LongText || field.Spec.Path == "title";
                    if (wide && column == 1) { column = 0; y = rowBottom; }
                    int x = pad + (column == 1 ? half + Px(Gap) : 0), w = wide ? full : half, at = y;
                    bool make = field.Spec.Path == "title" && !field.Fixed;
                    if (field.Label is { } label) at = Text(label, x, at, w, line) + Px(4);
                    int height = field.Spec.Kind switch { FieldKind.LongText => Px(104), FieldKind.Flag => Px(30), _ => field.Input is ComboBox ? field.Control.Height : Px(ControlTokens.Height) };
                    int makeWidth = Px(146);
                    var bounds = new Rectangle(x, at, field.Spec.Kind == FieldKind.Flag ? Math.Min(w, field.Control.PreferredSize.Width) : make ? Math.Max(Px(80), w - makeWidth - Px(8)) : w, height);
                    if (field.Control.Bounds != bounds) field.Control.Bounds = bounds;
                    field.Control.TabIndex = tab++;
                    if (field.Spec.Path == "title")
                    {
                        if (_makeTitle.Visible != make) _makeTitle.Visible = make;
                        var mk = new Rectangle(x + w - makeWidth, at, makeWidth, height);
                        if (_makeTitle.Bounds != mk) _makeTitle.Bounds = mk;
                        _makeTitle.TabIndex = tab++;
                    }
                    at = field.Control.Bottom;
                    if (field.Note.Text.Length > 0) at = Text(field.Note, x, at + Px(2), w, Wrapped(field.Note, w));
                    at += Px(field.Spec.Kind == FieldKind.Flag ? 4 : 12);
                    rowBottom = column == 1 ? Math.Max(rowBottom, at) : at;
                    if (wide || column == 1) { column = 0; y = rowBottom; } else column = 1;
                    // Below the row with the city/German name or country/year, or right below the typed field in 1-column mode.
                    bool placeHintsHere = _hintsFor is "city" or "germanName" && (two ? field.Spec.Path == "germanName" : field.Spec.Path == _hintsFor);
                    bool countryHintsHere = _hintsFor == "country" && (two ? field.Spec.Path == "year" : field.Spec.Path == "country");
                    if (_hints.Controls.Count > 0 && column == 0 && (placeHintsHere || countryHintsHere)) y = rowBottom = Hints(y);
                }
                return column == 1 ? rowBottom : y;
            }

            // One card: its heading, its body from the given top, its height.
            int Card(string name, Label heading, int x, int y, int w, Func<int, int, int> body)
            {
                var card = _cards[name];
                card.TabIndex = tab++;
                int full = Math.Max(Px(80), w - 2 * pad);
                int at = Text(heading, pad, pad, full, strong) + Px(10);
                int bottom = body(at, full) + pad - Px(10);
                var bounds = new Rectangle(x, y, w, Math.Max(bottom, at + Px(4)));
                if (card.Bounds != bounds) card.Bounds = bounds;
                return bounds.Bottom;
            }

            int Media(int at, int full)
            {
                bool side = !columns && full >= Px(TwoColumns);
                int w = side ? (full - Px(Gap)) / 2 : full, h = _front.HeightFor(w);
                var front = new Rectangle(pad, at, w, h);
                var back = side ? new Rectangle(pad + w + Px(Gap), at, w, h) : new Rectangle(pad, at + h + Px(Gap), w, h);
                if (_front.Bounds != front) _front.Bounds = front;
                if (_back.Bounds != back) _back.Bounds = back;
                _front.TabIndex = tab++; _back.TabIndex = tab++;
                return back.Bottom + Px(12);
            }

            int Basic(int at, int full)
            {
                at = Text(_typeLabel, pad, at, full, line) + Px(4);
                _type.SetBounds(pad, at, full >= Px(TwoColumns) ? (full - Px(Gap)) / 2 : full, _type.Height); _type.TabIndex = tab++;
                at = Fields("basic", _type.Bottom + Px(14), full);
                at = Text(_tagsLabel, pad, at, full, line) + Px(4);
                _tags.TabIndex = tab++;
                _tags.Location = new(pad, at);
                _tags.Fit(full);
                return _tags.Bottom + Px(12);
            }

            int Place(int at, int full)
            {
                at = Fields("place", at, full);
                at = Text(_geoHeading, pad, at + Px(2), full, strong) + Px(4);
                at = Text(_geoSummary, pad, at, full, Wrapped(_geoSummary, full)) + Px(8);
                if (_geoCanEdit)
                {
                    int gx = pad, gy = at, gh = Px(34);
                    void Button(FluentButton button, bool show, int w)
                    {
                        if (!show) return;
                        if (gx > pad && gx + w > pad + full) { gx = pad; gy += gh + Px(6); }
                        button.SetBounds(gx, gy, w, gh);
                        button.TabIndex = tab++;
                        gx += w + Px(8);
                    }
                    Button(_editLocation, true, Px(142));
                    Button(_editHeading, _geoHasGps, Px(124));
                    Button(_clearLocation, _geoHasGps, Px(108));
                    at = gy + gh + Px(12);
                }
                return at;
            }

            int Parts(int at, int full)
            {
                at = Text(_parts, pad, at, full, Wrapped(_parts, full)) + Px(8);
                int x = pad;
                if (_addPart.Visible) { _addPart.SetBounds(x, at, Px(148), Px(34)); _addPart.TabIndex = tab++; x = _addPart.Right + Px(8); }
                if (_managePages.Visible) { _managePages.SetBounds(x, at, Px(152), Px(34)); _managePages.TabIndex = tab++; x = _managePages.Right + Px(8); }
                if (_undoParts.Visible) { _undoParts.SetBounds(x, at, Px(122), Px(34)); _undoParts.TabIndex = tab++; }
                return (_addPart.Visible || _managePages.Visible || _undoParts.Visible) ? at + Px(34) + Px(12) : at;
            }

            foreach (string group in (string[])["document", "post", "wishlist"])
                _cards[group].Visible = _headings[group].Visible = _fields.Any(f => f.Spec.Group == group && f.Shown);
            _headings["basic"].Visible = _headings["place"].Visible = true;
            var data = new List<(string Name, Label Heading, Func<int, int, int> Body)>
            {
                ("basic", _headings["basic"], Basic),
                ("document", _headings["document"], (at, full) => Fields("document", at, full)),
                ("post", _headings["post"], (at, full) => Fields("post", at, full)),
                ("place", _headings["place"], Place),
                ("wishlist", _headings["wishlist"], (at, full) => Fields("wishlist", at, full)),
            };
            // In reading order, which is also the order of Tab. With two columns the images, the place and the parts are on
            // the left, the data of the record on the right, so that both columns end at about the same height.
            int y = Px(4), x = outer, leftBottom = y, rightBottom = y;
            void Put(string name, Label heading, Func<int, int, int> body, bool onLeft)
            {
                if (!columns) leftBottom = Card(name, heading, x, leftBottom, width, body) + gap;
                else if (onLeft) leftBottom = Card(name, heading, x, leftBottom, left, body) + gap;
                else rightBottom = Card(name, heading, x + left + gap, rightBottom, right, body) + gap;
            }
            Put("media", _imagesHeading, Media, true);
            foreach (var (name, heading, body) in data) if (_cards[name].Visible) Put(name, heading, body, name == "place");
            Put("parts", _partsHeading, Parts, true);
            if (_hints.Controls.Count == 0) _hints.Visible = false;
            y = Math.Max(leftBottom, rightBottom);
            y = Text(_kept, x + Px(4), y, width - Px(8), Wrapped(_kept, width - Px(8))) + Px(12);
            _content.Bounds = new(_scroll.AutoScrollPosition.X, _scroll.AutoScrollPosition.Y, room, y);
        }
        finally { _content.ResumeLayout(false); _arranging = false; }
        _hints.PerformLayout();
        _scroll.PerformLayout();
    }

    public void ApplyTheme(DialogTheme look)
    {
        _look = look;
        var tokens = look.Tokens;
        BackColor = _scroll.BackColor = _content.BackColor = tokens.Canvas;
        _title.ForeColor = tokens.Text;
        _subtitle.ForeColor = _kept.ForeColor = tokens.Muted;
        foreach (var heading in _headings.Values) heading.ForeColor = look.Ink;
        _typeLabel.ForeColor = _tagsLabel.ForeColor = tokens.Muted;
        _partsHeading.ForeColor = _geoHeading.ForeColor = _imagesHeading.ForeColor = look.Ink;
        foreach (var slot in Slots) slot.ApplyTheme(look);
        _parts.ForeColor = _geoSummary.ForeColor = tokens.Text;
        var surface = Surface(look);
        foreach (var card in _cards.Values) { card.BackColor = surface; card.Border = SystemInformation.HighContrast ? SystemColors.WindowText : tokens.Border; card.Invalidate(); }
        _hints.BackColor = surface;
        foreach (var button in _hints.Controls.OfType<FluentButton>().Append(_makeTitle).Append(_editLocation).Append(_editHeading).Append(_clearLocation).Append(_addPart).Append(_managePages).Append(_undoParts)) look.Apply(button, surface);
        Paint(_type);
        foreach (var field in _fields)
        {
            if (field.Label != null) field.Label.ForeColor = tokens.Muted;
            field.Note.ForeColor = field.Note.Tag is true ? tokens.Error : tokens.Muted;
            Paint(field.Control);
        }
        _tags.ApplyTheme(look);
        PanelScroll.ApplyTheme(_scroll, look.Dark);
        Invalidate();
        if (Draft != null) ShowStatus(null); else UpdateButtons();

        void Paint(Control control)
        {
            control.BackColor = control is CheckBox ? Surface(look) : tokens.Raised;
            control.ForeColor = tokens.Text;
            if (control is IAccentControl accent) accent.Accent = look.Accent;
            if (control is FramedBox framed) framed.ApplyTheme(look);
            control.Invalidate();
        }
    }

    protected override void Dispose(bool disposing)
    {
        Font[] fonts = [_title.Font, _geoHeading.Font, _partsHeading.Font, _imagesHeading.Font, .. _headings.Values.Select(h => h.Font)];
        if (disposing) { _tips.Dispose(); _partMenu?.Dispose(); }
        base.Dispose(disposing);
        if (disposing) foreach (var font in fonts) font.Dispose();
    }
}

/// <summary>A multi-line text in the same frame as the single-line boxes.</summary>
internal sealed class FramedBox : Panel
{
    private readonly TextBox _box;
    private DialogTheme _look = new(true);

    public FramedBox(TextBox box)
    {
        _box = box;
        SetStyle(ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
        Controls.Add(box);
        box.GotFocus += (_, _) => Invalidate(); box.LostFocus += (_, _) => Invalidate();
        box.HandleCreated += (_, _) => ReportView.Scrollbars(box, _look.Dark);
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        int x = LogicalToDeviceUnits(10), y = LogicalToDeviceUnits(7);
        _box?.SetBounds(x, y, Math.Max(1, ClientSize.Width - x - LogicalToDeviceUnits(5)), Math.Max(1, ClientSize.Height - 2 * y));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(Parent?.BackColor ?? BackColor);
        e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        bool contrast = SystemInformation.HighContrast;
        using var shape = GalleryView.Round(new(1, 1, Width - 3, Height - 3), ControlTokens.CornerDiameter / 2);
        using (var fill = new SolidBrush(BackColor)) e.Graphics.FillPath(fill, shape);
        using var edge = new Pen(contrast ? SystemColors.WindowText : _box.Focused ? _look.Accent : _look.Tokens.Border, _box.Focused ? LogicalToDeviceUnits(2) : 1);
        e.Graphics.DrawPath(edge, shape);
    }

    public void ApplyTheme(DialogTheme look)
    {
        _look = look;
        _box.BackColor = look.Tokens.Raised;
        _box.ForeColor = look.Tokens.Text;
        if (_box.IsHandleCreated) ReportView.Scrollbars(_box, look.Dark);
    }
}

/// <summary>
/// Tags of one draft: each one with its removal, a box for new ones with suggestions from the catalogue, and the whole list
/// as a text where that loses nothing.
/// </summary>
internal sealed class TagEditor : Panel
{
    private const int Suggested = 6;
    private readonly FlowLayoutPanel _chips = new() { Name = "ArchivistTags", AccessibleName = "Štítky záznamu", Margin = Padding.Empty };
    private readonly FluentTextBox _add = new() { Name = "ArchivistTagAdd", AccessibleName = "Přidat štítek", PlaceholderText = "Přidat štítek…" };
    private readonly FluentButton _addButton = new() { Name = "ArchivistTagAddButton", Text = "Přidat" };
    private readonly FlowLayoutPanel _suggestions = new() { Name = "ArchivistTagSuggestions", AccessibleName = "Návrhy štítků", Margin = Padding.Empty };
    private readonly FluentTextBox _text = new() { Name = "ArchivistTagText", AccessibleName = "Štítky oddělené čárkou", Visible = false, MaxLength = 100_000 };
    private readonly FluentButton _mode = new() { Name = "ArchivistTagMode", Text = "Jako text" };
    private readonly Label _note = new() { Name = "ArchivistTagNote", AutoSize = false, UseMnemonic = false, Visible = false };
    private readonly FluentButton _convert = new() { Name = "ArchivistTagConvert", Text = "Převést na seznam", Visible = false };
    private RecordDraft? _draft;
    private IReadOnlyList<string> _known = [];
    private DialogTheme _look = new(true);
    private bool _asText, _loading;
    private int _width = 1;

    public TagEditor()
    {
        Name = "ArchivistTagEditor";
        Margin = Padding.Empty;
        Controls.AddRange([_note, _convert, _chips, _add, _addButton, _suggestions, _text, _mode]);
        for (int i = 0; i < Controls.Count; i++) Controls[i].TabIndex = i;
        _add.TextChanged += (_, _) => { if (!_loading) { BuildSuggestions(); Changed?.Invoke(); } };
        _add.KeyDown += (_, e) => { if (e.KeyData == Keys.Enter) { Flush(); e.Handled = e.SuppressKeyPress = true; } };
        _add.Leave += (_, _) => BeginInvokeFlush();
        _addButton.Click += (_, _) => { Flush(); _add.Focus(); };
        _text.TextChanged += (_, _) => { if (!_loading && _draft != null) { _draft.SetTagsText(_text.Text); Changed?.Invoke(); } };
        _convert.Click += (_, _) => { _draft!.ConvertTags(); Build(); _add.Focus(); Changed?.Invoke(); };
        _mode.Click += (_, _) => { Flush(); _asText = !_asText; Build(); (_asText ? _text : _add).Focus(); };
    }

    public event Action? Changed;
    public event Action? Resized;
    public bool Pending => !_asText && _draft != null && RecordDraft.SplitTags(_add.Text).Count > 0;
    internal IEnumerable<string> Shown => _chips.Controls.OfType<FluentButton>().Select(b => (string)b.Tag!);
    internal IEnumerable<string> Offered => _suggestions.Controls.OfType<FluentButton>().Select(b => (string)b.Tag!);

    public void Begin(RecordDraft draft, IReadOnlyList<string> known)
    {
        (_draft, _known, _asText) = (draft, known, false);
        _loading = true; _add.Clear(); _loading = false;
        Build(notifyResize: false);
    }

    public void End() { _draft = null; _loading = true; _add.Clear(); _loading = false; }

    // The focus may go to a suggestion, which takes the place of the typed beginning.
    private void BeginInvokeFlush() { if (IsHandleCreated) BeginInvoke(() => { if (!IsDisposed && !_suggestions.ContainsFocus && !_add.Focused) Flush(); }); }

    /// <summary>Adds the typed text to the draft.</summary>
    public void Flush()
    {
        if (!Pending) return;
        Add(_add.Text);
    }

    private void Add(string text)
    {
        _draft!.AddTags(text);
        _loading = true; _add.Clear(); _loading = false;
        Build();
        Changed?.Invoke();
    }

    private void Build(bool notifyResize = true)
    {
        if (_draft == null) return;
        _chips.SuspendLayout();
        try
        {
            Clear(_chips);
            var tags = _draft.Tags;
            bool list = _draft.TagsStored == TagsShape.List;
            for (int i = 0; i < tags.Count; i++)
            {
                int index = i;
                string tag = tags[i];
                Chip(_chips, CatalogText.OneLine(tag, 60) + "  ✕", "Odebrat štítek " + CatalogText.OneLine(tag, 60), tag, () =>
                {
                    _draft.RemoveTag(index);
                    Build();
                    if (_chips.Controls.Count > 0) _chips.Controls[Math.Min(index, _chips.Controls.Count - 1)].Focus(); else _add.Focus();
                    Changed?.Invoke();
                });
            }
            if (!list) foreach (Control chip in _chips.Controls) chip.Enabled = false;
            _note.Text = _draft.TagsStored switch
            {
                TagsShape.OldText => "Štítky jsou uložené postaru jako jeden text. Upravit je půjde po převodu na seznam; jednotlivé štítky se přitom nezmění ani nesloučí.",
                TagsShape.Unusual => $"Štítky mají neobvyklou podobu {CatalogText.OneLine(_draft.Text("tags"), 60)}. Zachová se beze změny.",
                _ => _draft.TagsMixed ? "Seznam obsahuje i hodnoty, které nejsou text. Zůstanou, kde jsou." : ""
            };
            _note.Visible = _note.Text.Length > 0;
            _convert.Visible = _draft.TagsStored == TagsShape.OldText;
            bool fits = _draft.TagsFitText;
            if (!fits) _asText = false;
            _mode.Text = _asText ? "Jednotlivě" : "Jako text";
            _mode.AccessibleName = _asText ? "Upravovat štítky jednotlivě" : "Upravovat štítky jako text oddělený čárkami";
            _mode.Enabled = fits;
            _loading = true; _text.Text = string.Join(", ", tags); _loading = false;
            _chips.Visible = !_asText && tags.Count > 0;
            _add.Visible = _addButton.Visible = list && !_asText;
            _mode.Visible = list;
            _text.Visible = _asText;
        }
        finally { _chips.ResumeLayout(false); }
        BuildSuggestions(notifyResize);
    }

    private void BuildSuggestions(bool notifyResize = true)
    {
        _suggestions.SuspendLayout();
        try
        {
            Clear(_suggestions);
            string typed = _add.Text.Split(',', ';')[^1];
            if (!_asText && _draft != null)
                foreach (string tag in _draft.SuggestTags(typed, _known, Suggested))
                    Chip(_suggestions, "+ " + CatalogText.OneLine(tag, 60), "Přidat štítek " + CatalogText.OneLine(tag, 60), tag, () =>
                    {
                        int last = _add.Text.LastIndexOfAny([',', ';']);
                        Add((last < 0 ? "" : _add.Text[..(last + 1)]) + tag);
                        _add.Focus();
                    });
            _suggestions.Visible = _suggestions.Controls.Count > 0;
        }
        finally { _suggestions.ResumeLayout(false); }
        if (notifyResize) { Fit(_width); Resized?.Invoke(); }
    }

    private static void Clear(Control panel) { foreach (Control old in panel.Controls.Cast<Control>().ToArray()) { panel.Controls.Remove(old); old.Dispose(); } }

    private void Chip(FlowLayoutPanel panel, string text, string spoken, string tag, Action click)
    {
        var chip = new FluentButton { Text = text, AccessibleName = spoken, Tag = tag, UseMnemonic = false, Height = LogicalToDeviceUnits(30), Margin = new(0, 0, LogicalToDeviceUnits(6), LogicalToDeviceUnits(6)) };
        chip.Width = TextRenderer.MeasureText(text, Font).Width + LogicalToDeviceUnits(22);
        _look.Apply(chip, RecordEditor.Surface(_look));
        chip.Click += (_, _) => BeginInvoke(click);
        panel.Controls.Add(chip);
    }

    /// <summary>Takes the given width and as much height as the rows need.</summary>
    public void Fit(int width)
    {
        _width = width;
        bool list = _draft is not { TagsStored: not TagsShape.List };
        int y = 0, row = LogicalToDeviceUnits(ControlTokens.Height), gap = LogicalToDeviceUnits(6), side = LogicalToDeviceUnits(76), mode = LogicalToDeviceUnits(96);
        void Flow(FlowLayoutPanel panel)
        {
            if (panel.Controls.Count == 0 || panel == _chips && _asText) return;
            int x = 0, height = 0;
            foreach (Control chip in panel.Controls)
            {
                chip.Width = Math.Min(chip.Width, width);
                if (x > 0 && x + chip.Width > width) { x = 0; height += chip.Height + gap; }
                x += chip.Width + gap;
            }
            panel.SetBounds(0, y, width + gap, height + panel.Controls[0].Height + gap);
            y = panel.Bottom;
        }
        if (_note.Text.Length > 0)
        {
            _note.SetBounds(0, y, width, TextRenderer.MeasureText(_note.Text, _note.Font, new(width, int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height);
            y = _note.Bottom + gap;
        }
        Flow(_chips);
        if (!list)
        {
            if (_draft!.TagsStored == TagsShape.OldText) { _convert.SetBounds(0, y, Math.Min(width, LogicalToDeviceUnits(160)), row); y += row + gap; }
            Size = new(width, y);
            return;
        }
        _mode.SetBounds(width - mode, y, mode, row);
        _text.SetBounds(0, y, width - mode - gap, row);
        _addButton.SetBounds(width - mode - gap - side, y, side, row);
        _add.SetBounds(0, y, Math.Max(1, _addButton.Left - gap), row);
        y += row + gap;
        Flow(_suggestions);
        Size = new(width, y);
    }

    public void ApplyTheme(DialogTheme look) { _look = look; Theme(); }

    private void Theme()
    {
        var tokens = _look.Tokens;
        BackColor = _chips.BackColor = _suggestions.BackColor = _note.BackColor = RecordEditor.Surface(_look);
        _note.ForeColor = tokens.Muted;
        foreach (var box in (FluentTextBox[])[_add, _text]) { box.BackColor = tokens.Raised; box.ForeColor = tokens.Text; box.Accent = _look.Accent; }
        foreach (var button in _chips.Controls.OfType<FluentButton>().Concat(_suggestions.Controls.OfType<FluentButton>()).Append(_addButton).Append(_mode).Append(_convert)) _look.Apply(button, RecordEditor.Surface(_look));
    }
}
