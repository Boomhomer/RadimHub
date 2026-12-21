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

    private const int Gap = 12, TwoColumns = 600;
    private static readonly (string Group, string Title)[] Groups = [("basic", "Základní údaje"), ("document", "Údaje dokumentu"), ("post", "Pošta"), ("place", "Místo"), ("wishlist", "Hledám")];

    private readonly Label _title = new() { Name = "ArchivistEditorTitle", Font = new Font("Segoe UI", 12f, FontStyle.Bold), AutoSize = false, AutoEllipsis = true, UseMnemonic = false };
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
        _content.Controls.Add(_typeLabel); _content.Controls.Add(_type);
        _content.Controls.AddRange([_imagesHeading, _front, _back]);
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
            _content.Controls.Add(heading);
            foreach (var spec in RecordSchema.All.Where(f => f.Group == group)) _fields.Add(Create(spec));
            if (group == "basic") { _content.Controls.Add(_tagsLabel); _content.Controls.Add(_tags); }
        }
        _content.Controls.AddRange([_hints, _makeTitle, _geoHeading, _geoSummary, _editLocation, _editHeading, _clearLocation, _partsHeading, _parts, _addPart, _undoParts, _kept]);
        _scroll.Controls.Add(_content);
        Controls.AddRange([_title, _subtitle, _scroll, _status, _cancel, _save]);
        PanelScroll.Attach(_scroll);
        _type.SelectedIndexChanged += (_, _) => ChangeType();
        _tags.Changed += () => { if (!_loading) Touched("tags"); };
        _tags.Resized += Arrange;
        _save.Click += (_, _) => SaveAsked?.Invoke();
        _cancel.Click += (_, _) => CancelAsked?.Invoke();
        foreach (string path in (string[])["city", "germanName"])
            _fields.First(f => f.Spec.Path == path).Input.KeyDown += (_, e) => { if (e.KeyData == Keys.Down && _hintsFor == path && _hints.Controls.Count > 0) { _hints.Controls[0].Focus(); e.Handled = e.SuppressKeyPress = true; } };
        _makeTitle.Click += (_, _) => SuggestTitle();
        _addPart.Click += (_, _) => { _partMenu?.Dispose(); _partMenu = BuildPartMenu(); _partMenu.Show(_addPart, new Point(0, _addPart.Height)); };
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
            string? name = stored == null ? null : stored.FileName.Length > 0 ? stored.FileName : stored.Path.Length > 0 ? Path.GetFileName(stored.Path.Replace('\\', '/').Split('/')[^1]) : "obrázek vložený v katalogu";
            slot.Begin(name, stored is { Path.Length: > 0 } ? stored.Path : null);
        }
    }

    public event Action? SaveAsked;
    public event Action? CancelAsked;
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
    public bool IsDirty => Draft is { } draft && (draft.IsDirty || _tags.Pending || _front.Pending != null || _back.Pending != null);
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
        if (label != null) { label.Visible = false; _content.Controls.Add(label); }
        _content.Controls.Add(control);
        _content.Controls.Add(note);
        return new(spec, label, control, input, note);

        void Typed(string text) { if (!_loading) { Draft!.SetText(spec.Path, text); Touched(spec.Path); if (spec.Path is "city" or "germanName" && !_picking) ShowHints(spec.Path, text); } }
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
            _kept.Text = item == null ? "Do kolekce přidáte záznam po uložení v galerii. Líc a rub připojíte nahoře přetažením nebo výběrem souboru." : CatalogText.Kept(item);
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

    /// <summary>Pairs of the dictionary and cities of the catalogue for the typed text. Nothing is filled in by itself.</summary>
    private void ShowHints(string path, string text)
    {
        bool had = _hints.Controls.Count > 0;
        ClearHints();
        _hintsFor = path;
        foreach (var place in PlaceDictionary.Suggest(text, _places, _cities).Where(p => p.City != Draft!.Text("city") || p.German != null && p.German != Draft.Text("germanName") || p.CountryCode != null && CountryCatalog.Find(p.CountryCode)?.CzechName != Draft.Text("country")))
        {
            string countryTag = place.CountryCode != null ? $" ({place.CountryCode})" : "";
            string name = CatalogText.OneLine(place.City, 54) + (place.German is { Length: > 0 } german ? " – " + CatalogText.OneLine(german, 54) : "") + countryTag;
            var chip = new FluentButton { Text = name, AccessibleName = "Doplnit " + name, UseMnemonic = false, Height = Px(30), Margin = new(0, 0, Px(6), Px(6)) };
            chip.Width = TextRenderer.MeasureText(name, Font).Width + Px(22);
            _look.Apply(chip, _look.Tokens.Canvas);
            chip.Click += (_, _) => BeginInvoke(() => Fill(place));
            _hints.Controls.Add(chip);
        }
        if (had || _hints.Controls.Count > 0) Arrange();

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
        int edge = Px(16), width = Math.Max(1, ClientSize.Width - edge - Px(8)), foot = Px(34), line = TextRenderer.MeasureText("Ág", Font).Height;
        _title.SetBounds(edge, Px(8), width, Px(28));
        _subtitle.SetBounds(edge, Px(36), width, line + Px(2));
        int top = Px(36) + line + Px(8), bottom = ClientSize.Height - foot - Px(16);
        _scroll.SetBounds(0, top, ClientSize.Width, Math.Max(1, bottom - top));
        _save.SetBounds(ClientSize.Width - Px(12) - Px(92), bottom + Px(8), Px(92), foot);
        _cancel.SetBounds(_save.Left - Px(8) - Px(88), bottom + Px(8), Px(88), foot);
        _status.SetBounds(edge, bottom + Px(2), Math.Max(1, _cancel.Left - edge - Px(6)), Math.Max(foot, 2 * line + Px(2)));
    }

    protected override void OnFontChanged(EventArgs e) { _lineHeight = _strongHeight = 0; base.OnFontChanged(e); }
    protected override void OnDpiChangedAfterParent(EventArgs e) { _lineHeight = _strongHeight = 0; base.OnDpiChangedAfterParent(e); }

    /// <summary>Places the fields below each other, short ones in two columns when there is room. The order of Tab is the order of reading.</summary>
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
            int edge = Px(16), room = Math.Max(1, _scroll.Width - SystemInformation.VerticalScrollBarWidth), full = Math.Max(Px(120), room - edge - Px(6)), y = Px(2), tab = 0;
            int line = _lineHeight > 0 ? _lineHeight : _lineHeight = TextRenderer.MeasureText("Ágj", Font).Height;
            int strong = _strongHeight > 0 ? _strongHeight : _strongHeight = TextRenderer.MeasureText("Ágj", _headings["basic"].Font).Height;
            int Text(Label label, int x, int at, int width, int height)
            {
                var r = new Rectangle(x, at, width, height);
                if (label.Bounds != r) label.Bounds = r;
                return at + height;
            }
            int Wrapped(Label label, int width) => TextRenderer.MeasureText(label.Text, label.Font, new(width, int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.TextBoxControl).Height + Px(2);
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
                _hints.SetBounds(edge, at - Px(4), full + Px(6), height);
                _hints.TabIndex = tab++;
                return at - Px(4) + height + Px(2);
            }
            bool two = full >= Px(TwoColumns);
            int half = (full - Px(Gap)) / 2;
            y = Text(_typeLabel, edge, y, full, line) + Px(2);
            _type.SetBounds(edge, y, two ? half : full, _type.Height); _type.TabIndex = tab++; y = _type.Bottom + Px(Gap);
            // RV-11: one place per side, next to each other when there is room.
            y = Text(_imagesHeading, edge, y + Px(4), full, strong) + Px(6);
            int slotHeight = _front.PreferredHeight;
            var frontBounds = new Rectangle(edge, y, two ? half : full, slotHeight);
            var backBounds = two ? new Rectangle(edge + half + Px(Gap), y, half, slotHeight) : new Rectangle(edge, y + slotHeight + Px(Gap), full, slotHeight);
            if (_front.Bounds != frontBounds) _front.Bounds = frontBounds;
            if (_back.Bounds != backBounds) _back.Bounds = backBounds;
            _front.TabIndex = tab++; _back.TabIndex = tab++;
            y = _back.Bottom + Px(Gap);
            foreach (var (group, _) in Groups)
            {
                var fields = _fields.Where(f => f.Spec.Group == group).ToArray();
                var heading = _headings[group];
                // The form is arranged also before it is seen, when no control says that it is visible.
                bool any = heading.Visible = fields.Any(f => f.Shown);
                if (any) y = Text(heading, edge, y + Px(4), full, strong) + Px(6);
                int column = 0, rowBottom = y;
                foreach (var field in fields)
                {
                    field.Control.Visible = field.Shown;
                    if (field.Label != null) field.Label.Visible = field.Shown;
                    field.Note.Visible = field.Shown && field.Note.Text.Length > 0;
                    if (!field.Shown) continue;
                    bool wide = !two || field.Spec.Kind == FieldKind.LongText || field.Spec.Path == "title";
                    if (wide && column == 1) { column = 0; y = rowBottom; }
                    int x = edge + (column == 1 ? half + Px(Gap) : 0), width = wide ? full : half, at = y;
                    bool make = field.Spec.Path == "title" && !field.Fixed;
                    if (field.Label is { } label) at = Text(label, x, at, width, line) + Px(2);
                    int height = field.Spec.Kind switch { FieldKind.LongText => Px(96), FieldKind.Flag => Px(30), _ => field.Input is ComboBox ? field.Control.Height : Px(ControlTokens.Height) };
                    int makeWidth = Px(136);
                    var ctrlBounds = new Rectangle(x, at, field.Spec.Kind == FieldKind.Flag ? Math.Min(width, field.Control.PreferredSize.Width) : make ? Math.Max(Px(80), width - makeWidth - Px(8)) : width, height);
                    if (field.Control.Bounds != ctrlBounds) field.Control.Bounds = ctrlBounds;
                    field.Control.TabIndex = tab++;
                    if (field.Spec.Path == "title")
                    {
                        if (_makeTitle.Visible != make) _makeTitle.Visible = make;
                        var mkBounds = new Rectangle(x + width - makeWidth, at, makeWidth, height);
                        if (_makeTitle.Bounds != mkBounds) _makeTitle.Bounds = mkBounds;
                        _makeTitle.TabIndex = tab++;
                    }
                    at = field.Control.Bottom;
                    if (field.Note.Text.Length > 0) at = Text(field.Note, x, at + Px(2), width, Wrapped(field.Note, width));
                    at += Px(field.Spec.Kind == FieldKind.Flag ? 4 : 10);
                    rowBottom = column == 1 ? Math.Max(rowBottom, at) : at;
                    if (wide || column == 1) { column = 0; y = rowBottom; } else column = 1;
                    // Below the row with the city and its German name, or right below the typed one of them.
                    if (_hints.Controls.Count > 0 && column == 0 && (two ? field.Spec.Path == "germanName" : field.Spec.Path == _hintsFor)) y = rowBottom = Hints(y);
                }
                if (column == 1) y = rowBottom;
                if (group != "basic") continue;
                y = Text(_tagsLabel, edge, y, full, line) + Px(2);
                _tags.TabIndex = tab++;
                _tags.Location = new(edge, y);
                _tags.Fit(full);
                y = _tags.Bottom + Px(10);
            }
            if (_hints.Controls.Count == 0) _hints.Visible = false;
            y = Text(_geoHeading, edge, y + Px(4), full, strong) + Px(4);
            y = Text(_geoSummary, edge, y, full, Wrapped(_geoSummary, full)) + Px(6);
            if (_geoCanEdit)
            {
                int gx = edge, gy = y, gh = Px(34);
                void PlaceGeoBtn(FluentButton btn, bool show, int w)
                {
                    if (!show) return;
                    if (gx > edge && gx + w > edge + full) { gx = edge; gy += gh + Px(6); }
                    btn.SetBounds(gx, gy, w, gh);
                    btn.TabIndex = tab++;
                    gx += w + Px(8);
                }
                PlaceGeoBtn(_editLocation, true, Px(142));
                PlaceGeoBtn(_editHeading, _geoHasGps, Px(124));
                PlaceGeoBtn(_clearLocation, _geoHasGps, Px(108));
                y = gy + gh + Px(8);
            }
            y = Text(_partsHeading, edge, y + Px(4), full, strong) + Px(6);
            y = Text(_parts, edge, y, full, Wrapped(_parts, full)) + Px(6);
            _addPart.SetBounds(edge, y, Px(148), Px(34)); _addPart.TabIndex = tab++;
            _undoParts.SetBounds(_addPart.Right + Px(8), y, Px(122), Px(34)); _undoParts.TabIndex = tab++;
            if (Draft.CanAddComponents) y = _addPart.Bottom + Px(6);
            y = Text(_kept, edge, y + Px(8), full, Wrapped(_kept, full)) + Px(12);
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
        _hints.BackColor = tokens.Canvas;
        foreach (var button in _hints.Controls.OfType<FluentButton>().Append(_makeTitle).Append(_editLocation).Append(_editHeading).Append(_clearLocation).Append(_addPart).Append(_undoParts)) look.Apply(button, tokens.Canvas);
        Paint(_type);
        foreach (var field in _fields)
        {
            if (field.Label != null) field.Label.ForeColor = tokens.Muted;
            field.Note.ForeColor = field.Note.Tag is true ? tokens.Error : tokens.Muted;
            Paint(field.Control);
        }
        _tags.ApplyTheme(look);
        PanelScroll.ApplyTheme(_scroll, look.Dark);
        if (Draft != null) ShowStatus(null); else UpdateButtons();

        void Paint(Control control)
        {
            control.BackColor = control is CheckBox ? tokens.Canvas : tokens.Raised;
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
        _look.Apply(chip, _look.Tokens.Canvas);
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
        BackColor = _chips.BackColor = _suggestions.BackColor = _note.BackColor = tokens.Canvas;
        _note.ForeColor = tokens.Muted;
        foreach (var box in (FluentTextBox[])[_add, _text]) { box.BackColor = tokens.Raised; box.ForeColor = tokens.Text; box.Accent = _look.Accent; }
        foreach (var button in _chips.Controls.OfType<FluentButton>().Concat(_suggestions.Controls.OfType<FluentButton>()).Append(_addButton).Append(_mode).Append(_convert)) _look.Apply(button, tokens.Canvas);
    }
}
