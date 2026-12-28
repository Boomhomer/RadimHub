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
        /// <summary>The height it has over the smallest one, where the form leaves room.</summary>
        public int Extra;
    }

    private const int Gap = 12, CardPad = 18, SmallestForm = 560, LargestForm = 860, SmallestImage = 420;
    private const string Condition = RecordSchema.Details + "specimenCondition", PlaceText = RecordSchema.Place + "description";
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
    private readonly Label _geoHeading = new() { Text = "Poloha a směr pohledu (GPS)", AutoSize = false, UseMnemonic = false };
    private readonly Label _geoSummary = new() { Name = "ArchivistEditorGeo", AutoSize = false, UseMnemonic = false };
    private readonly FluentButton _editLocation = new() { Name = "ArchivistEditLocation", Text = "Vybrat na mapě…" };
    private readonly FluentButton _editHeading = new() { Name = "ArchivistEditHeading", Text = "Směr pohledu…" };
    private readonly FluentButton _clearLocation = new() { Name = "ArchivistClearLocation", Text = "Odebrat GPS" };
    private readonly ImageDropSlot _front = new("front", "Líc"), _back = new("back", "Rub");
    private readonly ImageSideButton _frontSide, _backSide;
    private readonly Field _typeField;
    /// <summary>The note and the source of the Wishlist are shown: the record is on it, or something is written there.</summary>
    private bool _wishOpen;
    private bool _wide;
    private ModuleMenu? _partMenu;
    private IReadOnlyList<PlaceEntry> _places = [];
    private IReadOnlyList<Facet> _cities = [];
    private string _hintsFor = "";
    private bool _partsAdded, _picking, _geoCanEdit, _geoHasGps;
    private readonly Label _kept = new() { Name = "ArchivistEditorKept", AutoSize = false, UseMnemonic = false };
    private readonly ToolTip _tips = new();
    private DialogTheme _look = new(true);
    private bool _loading, _arranging, _ready, _layoutDirty = true, _suppressArrange, _settling;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal bool SuppressArrange
    {
        get => _suppressArrange;
        set { _suppressArrange = value; if (!value && _layoutDirty) Arrange(); }
    }
    private int _typeStandardCount, _lineHeight, _strongHeight;
    private Size _lastArranged;

    public RecordEditor()
    {
        Name = "ArchivistEditor";
        AccessibleName = "Úprava záznamu";
        Margin = Padding.Empty;
        Visible = false;
        foreach (string name in CardNames) _content.Controls.Add(_cards[name]);
        _cards["basic"].Controls.AddRange([_typeLabel, _type]);
        _typeField = new(new("documentType", FieldKind.Choice, "basic"), _typeLabel, _type, _type, new Label()) { Shown = true };
        (_frontSide, _backSide) = (new(_front), new(_back));
        _cards["media"].Controls.AddRange([_front, _back, _frontSide, _backSide]);
        foreach (var side in Sides) side.Chosen += ShowSide;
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
        _scroll.SizeChanged += (_, _) => { if (_scroll.Size != _lastArranged || _layoutDirty) { _layoutDirty = true; Arrange(); } };
        _scroll.HorizontalScroll.Enabled = false;
        // The bars of a resized window come only after its layout.
        _scroll.ClientSizeChanged += (_, _) => { if (!_settling && IsHandleCreated && _scroll.ClientSize.Height < _scroll.Height) BeginInvoke(SettleScrollBars); };
        _ready = true;
    }

    // ---- Images (RV-11) ---------------------------------------------------------------------------------------------------

    private ImageDropSlot[] Slots => [_front, _back];
    private ImageSideButton[] Sides => [_frontSide, _backSide];
    internal ImageSideButton FrontSide => _frontSide;
    internal ImageSideButton BackSide => _backSide;
    internal ImageDropSlot ShownSide => _back.Active ? _back : _front;

    /// <summary>HER 1.6.0: one side is large, both are small below it. Nothing of the draft changes.</summary>
    internal void ShowSide(ImageDropSlot shown)
    {
        foreach (var slot in Slots) slot.Active = slot == shown;
        foreach (var side in Sides) side.Refreshed();
        ArrangeMedia();
        if (!_wide) Arrange();
    }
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
    public Func<string, bool, int, CancellationToken, Task<Bitmap?>>? LoadPreview { get => _front.LoadPreview; set => _front.LoadPreview = _back.LoadPreview = value; }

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
        ShowSide(slot);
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
        ShowSide(_front.Stored == null && _back.Stored != null ? _back : _front);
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
                check.CheckStateChanged += (_, _) => { if (!_loading && check.CheckState != CheckState.Indeterminate) { Draft!.SetFlag(spec.Path, check.Checked); Touched(spec.Path); if (spec.Path == "wishlist") { OpenWish(); Arrange(); } } };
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
                var box = new FluentTextBox { MaxLength = 100_000, PlaceholderText = spec.Kind == FieldKind.Date ? "RRRR-MM-DD nebo volný údaj" : spec.Path == RecordSchema.Place + "label" ? "budova, náměstí, ulice…" : "" };
                box.TextChanged += (_, _) => Typed(box.Text);
                input = control = box;
                break;
        }
        input.Name = id;
        input.AccessibleName = name;
        control.Visible = false;
        // The state of the specimen belongs to every type, so it is in the first row of the form.
        var card = _cards[spec.Path == Condition ? "basic" : spec.Group];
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
            _kept.Text = item == null ? "Do kolekce přidáte záznam po uložení v galerii. Líc a rub připojíte přetažením na náhled nebo výběrem souboru." : CatalogText.Kept(item);
            _wishOpen = false;
            OpenWish();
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

    /// <summary>Opened with something to show, closed when the record is not on the Wishlist and nothing is written there.</summary>
    private void OpenWish() => _wishOpen = Draft is { } draft && (draft.Text("wishlistNote").Length > 0 || draft.Text("wishlistSourceUrl").Length > 0
        || _fields.First(f => f.Spec.Path == "wishlist").Input is CheckBox { CheckState: CheckState.Checked });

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
            if (first.Spec.Group == "wishlist" && !_wishOpen) { _wishOpen = true; Arrange(); }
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
    public void Lock(bool locked) { _content.Enabled = _cards["media"].Enabled = !locked; _cancel.Enabled = !locked; _locked = locked; UpdateButtons(); }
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
        // Wide: the large image keeps its place on the left and only the form beside it scrolls. Otherwise all is in one column.
        int gap = Px(14), outer = Px(16), beside = ClientSize.Width - outer - gap - ScrollRoom;
        int form = Math.Min(Math.Clamp(beside * 47 / 100, Px(SmallestForm), Px(LargestForm)), beside - Px(SmallestImage));
        bool wide = form >= Px(SmallestForm);
        var media = _cards["media"];
        if (wide != _wide || media.Parent != (wide ? this : _content))
        {
            _wide = wide;
            _layoutDirty = true;
            if (wide) { _content.Controls.Remove(media); Controls.Add(media); media.TabIndex = 0; }
            else { Controls.Remove(media); _content.Controls.Add(media); }
        }
        int height = Math.Max(1, bottom - top);
        if (wide)
        {
            media.SetBounds(outer, top + Px(4), beside - form, Math.Max(1, height - Px(12)));
            ArrangeMedia();
            _scroll.SetBounds(media.Right + gap, top, ClientSize.Width - media.Right - gap, height);
        }
        else _scroll.SetBounds(0, top, ClientSize.Width, height);
        _scroll.TabIndex = 1; _cancel.TabIndex = 2; _save.TabIndex = 3;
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

    /// <summary>The place of the scroll bar, which is always left free, so the fields do not move when it appears.</summary>
    private int ScrollRoom => Math.Max(SystemInformation.VerticalScrollBarWidth, Px(16));

    protected override void OnFontChanged(EventArgs e) { _lineHeight = _strongHeight = 0; base.OnFontChanged(e); }
    protected override void OnDpiChangedAfterParent(EventArgs e) { _lineHeight = _strongHeight = 0; base.OnDpiChangedAfterParent(e); }

    /// <summary>The large side with the small ones below it, in the card given by the layout.</summary>
    private void ArrangeMedia()
    {
        if (!_ready) return;
        var card = _cards["media"];
        int pad = Px(CardPad), full = Math.Max(Px(80), card.Width - 2 * pad), at = Px(12), tab = 0;
        // The small pictures give way first when the window is low.
        int small = Px(card.Height >= Px(640) ? 122 : card.Height >= Px(440) ? 87 : 74);
        var sizes = Sides.Select(s => s.SizeFor(small)).ToArray();
        int foot = sizes[0].Height, large = _wide ? Math.Max(Px(80), card.Height - at - foot - Px(24)) : _front.HeightFor(full);
        foreach (var slot in Slots)
        {
            var bounds = new Rectangle(pad, at, full, large);
            if (slot.Bounds != bounds) slot.Bounds = bounds;
            slot.TabIndex = tab++;
        }
        int x = pad, y = at + large + Px(12);
        for (int i = 0; i < sizes.Length; i++)
        {
            var bounds = new Rectangle(x, y, Math.Min(sizes[i].Width, Math.Max(1, pad + full - x)), foot);
            if (Sides[i].Bounds != bounds) Sides[i].Bounds = bounds;
            Sides[i].TabIndex = tab++;
            x = bounds.Right + Px(14);
        }
        if (!_wide) card.Height = y + foot + Px(14);
    }

    /// <summary>
    /// HER 1.6.0: the form in cards, below each other. The fields are as wide as what is written in them, so the short ones
    /// share a row; in a wide editor the notes and the text of the place take the height that is left. The order of Tab is
    /// the order of reading.
    /// </summary>
    private void Arrange()
    {
        if (!_ready || _arranging || _loading || _suppressArrange || Draft == null || _scroll.ClientSize.Width == 0) return;
        _arranging = true;
        _lastArranged = _scroll.Size;
        _layoutDirty = false;
        _content.SuspendLayout();
        try
        {
            foreach (var field in _fields)
            {
                bool shown = field.Shown && (field.Spec.Group != "wishlist" || field.Spec.Path == "wishlist" || _wishOpen);
                field.Control.Visible = shown;
                if (field.Label != null) field.Label.Visible = shown;
                field.Note.Visible = shown && field.Note.Text.Length > 0;
            }
            var stretched = _fields.Where(f => f.Shown && f.Spec.Path is "notes" or PlaceText).ToArray();
            if (!_wide) foreach (var field in stretched) field.Extra = 0;
            int natural = ArrangeForm() - stretched.Sum(f => f.Extra);
            if (_wide && stretched.Length > 0)
            {
                // Down to two lines each where that is enough to show the whole form; otherwise it scrolls and they keep their height.
                int extra = (int)Math.Floor((double)(_scroll.Height - natural) / stretched.Length);
                if (extra < -Px(10)) extra = 0;
                if (stretched.Any(f => f.Extra != extra)) { foreach (var field in stretched) field.Extra = extra; ArrangeForm(); }
            }
        }
        finally { _content.ResumeLayout(false); _arranging = false; }
        _hints.PerformLayout();
        _scroll.PerformLayout();
        SettleScrollBars();
    }

    /// <summary>
    /// The form is never wider than its room, but after another record or size both scroll bars may stay and hold each other:
    /// each one takes the room without which the other is not needed. The panel may not even know of the lower one, so what
    /// counts is the room it really has.
    /// </summary>
    private void SettleScrollBars()
    {
        var room = _scroll.ClientSize;
        if (_settling || IsDisposed || Draft == null || room.Height >= _scroll.Height && (room.Width >= _scroll.Width || _content.Height > _scroll.Height)) return;
        _settling = true;
        try
        {
            var at = _scroll.AutoScrollPosition;
            _scroll.AutoScroll = false;
            _scroll.AutoScroll = true;
            _scroll.AutoScrollPosition = new(0, -at.Y);
        }
        finally { _settling = false; }
    }

    /// <summary>Puts every card and field in its place; returns the height of the form.</summary>
    private int ArrangeForm()
    {
        int outer = _wide ? 0 : Px(16), gap = Px(_wide ? 10 : 14), pad = Px(CardPad), space = Px(Gap), tab = 0;
        int width = Math.Max(Px(160), _scroll.Width - ScrollRoom - outer);
        int full = Math.Max(Px(80), width - 2 * pad);
        int line = _lineHeight > 0 ? _lineHeight : _lineHeight = TextRenderer.MeasureText("Ágj", Font).Height;
        int strong = _strongHeight > 0 ? _strongHeight : _strongHeight = TextRenderer.MeasureText("Ágj", _headings["basic"].Font).Height;

        int Text(Label label, int x, int at, int w, int height)
        {
            var r = new Rectangle(x, at, w, height);
            if (label.Bounds != r) label.Bounds = r;
            return at + height;
        }
        int Wrapped(Label label, int w) => TextRenderer.MeasureText(label.Text, label.Font, new(w, int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.TextBoxControl).Height + Px(2);
        int Long(Label label) => TextRenderer.MeasureText(label.Text, label.Font, Size.Empty, TextFormatFlags.NoPrefix).Width + Px(4);
        void At(Control control, int x, int y, int w, int h)
        {
            var r = new Rectangle(x, y, w, h);
            if (control.Bounds != r) control.Bounds = r;
            control.TabIndex = tab++;
        }
        Field? Shown(string path) => path == "documentType" ? _typeField : _fields.FirstOrDefault(f => f.Spec.Path == path && f.Shown);
        int High(Field field) => field.Spec.Kind switch
        {
            FieldKind.LongText => Px(field.Spec.Path == "wishlistNote" ? 48 : field.Spec.Path is "notes" or PlaceText && _wide ? 60 : 104) + field.Extra,
            _ => field.Input is ComboBox ? field.Control.Height : Px(ControlTokens.Height)
        };

        // One row of fields with the given widths, their names above and their problems below. Returns where the next row begins.
        int Line(int y, params (Field Field, int Width)[] cells)
        {
            if (cells.Length == 0) return y;
            int x = pad, top = y + (cells.Any(c => c.Field.Label != null) ? line + Px(4) : 0), bottom = top;
            foreach (var (field, w) in cells)
            {
                if (field.Label is { } label) Text(label, x, y, w, line);
                if (field.Spec.Kind == FieldKind.Flag) At(field.Control, x, top + Px(3), Math.Min(w, field.Control.PreferredSize.Width), Px(30));
                else At(field.Control, x, top, w, High(field));
                int end = field.Spec.Kind == FieldKind.Flag ? top + Px(ControlTokens.Height) : field.Control.Bottom;
                if (field.Note.Text.Length > 0) end = Text(field.Note, x, end + Px(2), w, Wrapped(field.Note, w));
                bottom = Math.Max(bottom, end);
                x += w + space;
            }
            return bottom + Px(10);
        }
        // The widths of a row in proportion to the weights.
        (Field, int)[] Share(params (Field? Field, double Weight)[] cells)
        {
            var some = cells.Where(c => c.Field != null).ToArray();
            double room = full - (some.Length - 1) * space, all = some.Sum(c => c.Weight);
            return [.. some.Select(c => (c.Field!, (int)(room * c.Weight / all)))];
        }
        // As many equal columns as the width carries; a long text has a row of its own.
        int Grid(IEnumerable<Field> fields, int y)
        {
            int columns = full >= Px(700) ? 3 : full >= Px(400) ? 2 : 1, w = (full - (columns - 1) * space) / columns;
            var row = new List<(Field, int)>();
            foreach (var field in fields)
            {
                bool own = field.Spec.Kind == FieldKind.LongText;
                if (row.Count == columns || own) { y = Line(y, [.. row]); row.Clear(); }
                if (own) y = Line(y, (field, full)); else row.Add((field, w));
            }
            return Line(y, [.. row]);
        }
        // Buttons from x; without enough room in the row they go on below. Returns the bottom.
        int Buttons(int x, int y, params (FluentButton Button, bool Show, int Width)[] buttons)
        {
            foreach (var (button, _, w) in buttons.Where(b => b.Show))
            {
                if (x > pad && x + Px(w) > pad + full) { x = pad; y += Px(34) + Px(6); }
                At(button, x, y, Px(w), Px(34));
                x += Px(w) + Px(8);
            }
            return y + Px(34);
        }

        int Basic(int y)
        {
            Field? category = Shown("category"), year = Shown("year"), state = Shown(Condition);
            int Needed(Field? field, bool all) => field?.Input is ComboBox box
                ? (all ? box.Items.Cast<object>().Select(i => i.ToString() ?? "") : [box.Text]).Select(t => TextRenderer.MeasureText(t, Font).Width).DefaultIfEmpty(0).Max() + Px(44) : 0;
            // The field is as wide as the chosen type, its open list as the longest one with the tick before it.
            _type.DropDownWidth = Needed(_typeField, true) + Px(32);
            // One row when every value fits; the room that is left is divided equally.
            var first = new (Field? Field, int Width)[] { (_typeField, Needed(_typeField, false)), (category, Needed(category, true)), (year, Px(90)), (state, Needed(state, true)) }.Where(c => c.Field != null).ToArray();
            int left = full - (first.Length - 1) * space - first.Sum(c => c.Width);
            if (left >= 0) y = Line(y, [.. first.Select(c => (c.Field!, c.Width + left / first.Length))]);
            else if (full >= Px(320)) { y = Line(y, Share((_typeField, 1), (category, 1))); y = Line(y, Share((year, 1), (state, 1))); }
            else foreach (var field in new[] { _typeField, category, year, state }) if (field != null) y = Line(y, (field, full));

            var title = Shown("title")!;
            bool make = !title.Fixed;
            _makeTitle.Visible = make;
            int next = Line(y, (title, make ? Math.Max(Px(80), full - Px(146) - Px(8)) : full));
            if (make) At(_makeTitle, pad + full - Px(146), title.Control.Top, Px(146), title.Control.Height);
            y = next;

            if (full >= Px(400)) y = Line(y, Share((Shown("city"), 1), (Shown("germanName"), 1), (Shown("country"), .6)));
            else foreach (string path in (string[])["city", "germanName", "country"]) y = Line(y, (Shown(path)!, full));
            if (_hints.Controls.Count > 0)
            {
                int x = 0, height = Px(36);
                foreach (Control chip in _hints.Controls)
                {
                    chip.Width = Math.Min(chip.Width, full);
                    if (x > 0 && x + chip.Width > full) { x = 0; height += Px(36); }
                    x += chip.Width + Px(6);
                }
                _hints.Visible = true;
                At(_hints, pad, y - Px(4), full + Px(6), height);
                y = _hints.Bottom + Px(2);
            }

            y = Text(_tagsLabel, pad, y, full, line) + Px(4);
            _tags.TabIndex = tab++;
            _tags.Location = new(pad, y);
            _tags.Fit(full);
            return Line(_tags.Bottom + Px(4), (Shown("notes")!, full));
        }

        int Post(int y)
        {
            Field? posted = Shown("isPosted"), date = Shown("sentDate");
            var flags = _fields.Where(f => f.Spec.Group == "post" && f.Shown && f.Spec.Kind == FieldKind.Flag).Select(f => (Field: f, Width: f.Control.PreferredSize.Width)).ToArray();
            int left = full - Px(150) - 2 * space - flags.Sum(f => f.Width + space);
            if (left + space >= Px(170)) return Line(y, [(posted!, Px(150)), (date!, left + space), .. flags]);
            return Line(Line(y, Share((posted, 1), (date, 1.3))), flags);
        }

        int Place(int y)
        {
            Field? name = Shown(RecordSchema.Place + "label"), german = Shown(RecordSchema.Place + "germanLabel"), text = Shown(PlaceText);
            if (full >= Px(400)) y = Line(y, Share((name, 1), (german, 1)));
            else foreach (var field in new[] { name, german }) if (field != null) y = Line(y, (field, full));
            if (text != null) y = Line(y, (text, full));
            (FluentButton, bool, int)[] buttons = _geoCanEdit ? [(_editLocation, true, 142), (_editHeading, _geoHasGps, 124), (_clearLocation, _geoHasGps, 108)] : [];
            int all = buttons.Where(b => b.Item2).Sum(b => Px(b.Item3) + Px(8)), head = Long(_geoHeading), value = Long(_geoSummary);
            bool row = head + Px(6) + value <= full, one = row && head + Px(6) + value + Px(10) + all <= full + Px(8);
            int high = one && buttons.Length > 0 ? Px(34) : line;
            _geoHeading.TextAlign = _geoSummary.TextAlign = one ? ContentAlignment.MiddleLeft : ContentAlignment.TopLeft;
            int bottom = Text(_geoHeading, pad, y, row ? head : full, high);
            bottom = row ? Text(_geoSummary, pad + head + Px(6), y, value, high) : Text(_geoSummary, pad, bottom + Px(2), full, Wrapped(_geoSummary, full));
            if (buttons.Length > 0) bottom = one ? Buttons(pad + full - all + Px(8), y, buttons) : Buttons(pad, bottom + Px(6), buttons);
            return bottom + Px(10);
        }

        int Wish(int y)
        {
            y = Line(y, (Shown("wishlist")!, full));
            if (!_wishOpen) return y;
            Field note = Shown("wishlistNote")!, source = Shown("wishlistSourceUrl")!;
            return full >= Px(400) ? Line(y, Share((note, 1.3), (source, 1))) : Line(Line(y, (note, full)), (source, full));
        }

        // The body of one card from its top; the short cards say what they are by their first field.
        int y = Px(4);
        void Card(string name, Label? heading, Func<int, int> body)
        {
            var card = _cards[name];
            card.TabIndex = tab++;
            int at = Px(12);
            if (heading != null) at = Text(heading, pad, at, full, strong) + Px(8);
            var bounds = new Rectangle(outer, y, width, body(at) + Px(4));
            if (card.Bounds != bounds) card.Bounds = bounds;
            y = bounds.Bottom + gap;
        }

        foreach (var (group, heading) in _headings) heading.Visible = group is "document" or "place";
        var document = _fields.Where(f => f.Spec.Group == "document" && f.Shown && f.Spec.Path != Condition).ToArray();
        _cards["document"].Visible = document.Length > 0;
        _cards["post"].Visible = Shown("isPosted") != null;
        _cards["wishlist"].Visible = Shown("wishlist") != null;
        if (!_wide)
        {
            var media = _cards["media"];
            media.TabIndex = tab++;
            media.SetBounds(outer, y, width, media.Height);
            ArrangeMedia();
            y = media.Bottom + gap;
        }
        Card("basic", null, Basic);
        if (document.Length > 0) Card("document", _headings["document"], at => Grid(document, at));
        Card("place", _headings["place"], Place);
        if (_cards["post"].Visible) Card("post", null, Post);
        if (_cards["wishlist"].Visible) Card("wishlist", null, Wish);

        // The parts: one row when their text is short.
        var parts = _cards["parts"];
        parts.TabIndex = tab++;
        (FluentButton, bool, int)[] tools = [(_addPart, _addPart.Visible, 148), (_managePages, _managePages.Visible, 152), (_undoParts, _undoParts.Visible, 122)];
        int wide = tools.Where(b => b.Item2).Sum(b => Px(b.Item3) + Px(8)), title = Long(_partsHeading), says = Long(_parts), end;
        if (!_parts.Text.Contains('\n') && title + Px(10) + says + Px(10) + wide <= full)
        {
            int high = wide > 0 ? Px(34) : strong;
            _partsHeading.TextAlign = _parts.TextAlign = ContentAlignment.MiddleLeft;
            Text(_partsHeading, pad, Px(9), title, high);
            end = Text(_parts, pad + title + Px(10), Px(9), says, high);
            if (wide > 0) Buttons(pad + full - wide + Px(8), Px(9), tools);
        }
        else
        {
            _partsHeading.TextAlign = _parts.TextAlign = ContentAlignment.TopLeft;
            end = Text(_partsHeading, pad, Px(12), full, strong) + Px(6);
            end = Text(_parts, pad, end, full, Wrapped(_parts, full));
            if (wide > 0) end = Buttons(pad, end + Px(8), tools);
        }
        var place = new Rectangle(outer, y, width, end + Px(12));
        if (parts.Bounds != place) parts.Bounds = place;
        y = place.Bottom + Px(8);

        if (_hints.Controls.Count == 0) _hints.Visible = false;
        y = Text(_kept, outer + Px(4), y, width - Px(8), Wrapped(_kept, width - Px(8))) + Px(8);
        var all = new Rectangle(_scroll.AutoScrollPosition.X, _scroll.AutoScrollPosition.Y, _scroll.Width - ScrollRoom, y);
        if (_content.Bounds != all) _content.Bounds = all;
        return y;
    }

    public void ApplyTheme(DialogTheme look)
    {
        _look = look;
        var tokens = look.Tokens;
        BackColor = _scroll.BackColor = _content.BackColor = tokens.Canvas;
        _title.ForeColor = tokens.Text;
        _subtitle.ForeColor = _kept.ForeColor = tokens.Muted;
        foreach (var heading in _headings.Values) heading.ForeColor = look.Ink;
        _typeLabel.ForeColor = _tagsLabel.ForeColor = _geoHeading.ForeColor = tokens.Muted;
        _partsHeading.ForeColor = look.Ink;
        foreach (var slot in Slots) slot.ApplyTheme(look);
        foreach (var side in Sides) side.ApplyTheme(look);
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
        Font[] fonts = [_title.Font, _partsHeading.Font, .. _headings.Values.Select(h => h.Font)];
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
        // A few tags stay in the row of the box, more of them get rows of their own.
        int before = 0, used = _chips.Controls.Cast<Control>().Sum(c => c.Width + gap);
        if (list && !_asText && _chips.Controls.Count > 0 && used <= width - mode - side - 2 * gap - LogicalToDeviceUnits(170))
        {
            _chips.SetBounds(0, y + (row - _chips.Controls[0].Height) / 2, used + gap, _chips.Controls[0].Height + gap);
            before = used + gap;
        }
        else Flow(_chips);
        if (!list)
        {
            if (_draft!.TagsStored == TagsShape.OldText) { _convert.SetBounds(0, y, Math.Min(width, LogicalToDeviceUnits(160)), row); y += row + gap; }
            Size = new(width, y);
            return;
        }
        _mode.SetBounds(width - mode, y, mode, row);
        _text.SetBounds(0, y, width - mode - gap, row);
        _addButton.SetBounds(width - mode - gap - side, y, side, row);
        _add.SetBounds(before, y, Math.Max(1, _addButton.Left - gap - before), row);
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
