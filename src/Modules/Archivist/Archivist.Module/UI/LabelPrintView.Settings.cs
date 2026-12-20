using System.Globalization;
using RadimHub.Archivist;
using RadimHub.Controls;

namespace RadimHub.Modules.Archivist.UI;

/// <summary>The form of the settings. What is typed is a draft; a value that cannot be used is named and stops the print.</summary>
internal sealed partial class LabelPrintView
{
    private sealed record Number(FluentTextBox Box, string Field, string Name, Func<LabelSettings, double> Get, Func<LabelSettings, double, LabelSettings> Set, bool Whole);

    private static readonly CultureInfo Czech = CultureInfo.GetCultureInfo("cs-CZ");
    private readonly Panel _form = new() { Name = "ArchivistLabelForm", Dock = DockStyle.Fill, Padding = new(9, 4, 9, 4) };
    private readonly TableLayoutPanel _fields = new() { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 4, Margin = Padding.Empty };
    private readonly List<Number> _numbers = [];
    private readonly List<(FluentComboBox Box, Func<LabelSettings, int> Get, Func<LabelSettings, int, LabelSettings> Set)> _weights = [];
    private readonly List<(Control Control, bool Muted)> _texts = [];
    private readonly FluentToggle _marks = new() { Name = "ArchivistLabelCutMarks", Text = "Ořezové značky", Dock = DockStyle.Fill, Margin = new(3, 8, 3, 0) }, _guide = new() { Name = "ArchivistLabelGuide", Text = "Tečkovaný obrys štítku", Dock = DockStyle.Fill, Margin = new(3, 2, 3, 4) };
    private readonly Label _problem = Info("ArchivistLabelProblem");
    private readonly FluentButton _save = Button("ArchivistLabelSave", "Uložit", 92), _revert = Button("ArchivistLabelRevert", "Vrátit", 84), _defaults = Button("ArchivistLabelDefaults", "Výchozí", 92);

    private LabelSettings _saved = LabelSettings.Default;
    /// <summary>Null while something in the form cannot be read.</summary>
    private LabelSettings? _draft = LabelSettings.Default;
    private IReadOnlyList<LabelProblem> _problems = [];

    /// <summary>Something in the form differs from the catalogue, also when it cannot be read.</summary>
    public bool SettingsDirty => _labels != null && (_draft == null || _draft != _saved);
    /// <summary>The draft when it can be printed and saved.</summary>
    public LabelSettings? Draft => _problems.Count == 0 ? _draft : null;
    internal string ProblemText => _problem.Text;
    public void RevertSettings() { Fill(_saved); Rebuild(); }
    public void ShowSettings() => _tabs.SelectedTab = _settingsPage;

    private void BuildForm()
    {
        foreach (int share in (int[])[25, 25, 21, 29]) _fields.ColumnStyles.Add(new(SizeType.Percent, share)); // the last one holds the words of the weight
        int row = 0;
        void Put(Control control, int column, int span) { _fields.Controls.Add(control, column, row); _fields.SetColumnSpan(control, span); }
        void Next() { _fields.RowStyles.Add(new(SizeType.AutoSize)); _fields.RowCount = ++row; }
        Label Caption(string text, bool heading = false)
        {
            var label = new Label { Text = text, AutoSize = true, UseMnemonic = false, Margin = heading ? new(3, 10, 3, 0) : new(3, 3, 3, 0), Anchor = AnchorStyles.Left | AnchorStyles.Bottom };
            _texts.Add((label, !heading));
            return label;
        }
        FluentTextBox Box(string name, string field, string label, Func<LabelSettings, double> get, Func<LabelSettings, double, LabelSettings> set, bool whole = false)
        {
            var box = new FluentTextBox { Name = "ArchivistLabel" + name, AccessibleName = label, Dock = DockStyle.Fill, Margin = new(3, 1, 3, 2), MaxLength = 12 };
            box.TextChanged += (_, _) => { if (!_filling) Typed(); };
            _numbers.Add(new(box, field, label, get, set, whole));
            return box;
        }
        void Pair(string one, Control first, string? two = null, Control? second = null)
        {
            Put(Caption(one), 0, 2); if (two != null) Put(Caption(two), 2, 2); Next();
            Put(first, 0, 2); if (second != null) Put(second, 2, 2); Next();
        }
        void Heading(string text) { Put(Caption(text, heading: true), 0, 4); Next(); }

        Heading("Štítek");
        Pair("Šířka (mm)", Box("Width", "labels.labelWmm", "Šířka štítku", s => s.Width, (s, v) => s with { Width = v }), "Výška (mm)", Box("Height", "labels.labelHmm", "Výška štítku", s => s.Height, (s, v) => s with { Height = v }));
        Pair("Vnitřní okraj (mm)", Box("Padding", "labels.paddingMm", "Vnitřní okraj štítku", s => s.Padding, (s, v) => s with { Padding = v }));
        Heading("Rozložení na A4");
        Pair("Sloupce", Box("Columns", "labels.cols", "Počet sloupců", s => s.Columns, (s, v) => s with { Columns = (int)v }, whole: true), "Řádky", Box("Rows", "labels.rows", "Počet řádků", s => s.Rows, (s, v) => s with { Rows = (int)v }, whole: true));
        Pair("Mezera vodorovně (mm)", Box("GapX", "labels.gapXmm", "Vodorovná mezera", s => s.GapX, (s, v) => s with { GapX = v }), "Mezera svisle (mm)", Box("GapY", "labels.gapYmm", "Svislá mezera", s => s.GapY, (s, v) => s with { GapY = v }));
        Pair("Posun zleva (mm)", Box("OffsetX", "labels.offsetXmm", "Posun zleva", s => s.OffsetX, (s, v) => s with { OffsetX = v }), "Posun shora (mm)", Box("OffsetY", "labels.offsetYmm", "Posun shora", s => s.OffsetY, (s, v) => s with { OffsetY = v }));
        Put(_marks, 0, 4); Next();
        Put(_guide, 0, 4); Next();
        Heading("Písmo");
        Put(Caption("Velikost (b.)"), 1, 1); Put(Caption("Řádkování"), 2, 1); Put(Caption("Řez"), 3, 1); Next();
        Font("Id", "id", "ID", "ID", s => s.Id, (s, f) => s with { Id = f });
        Font("City", "city", "Místo", "místa", s => s.City, (s, f) => s with { City = f });
        Font("German", "de", "Německy", "německého názvu", s => s.German, (s, f) => s with { German = f });

        void Font(string name, string field, string caption, string of, Func<LabelSettings, LabelFont> get, Func<LabelSettings, LabelFont, LabelSettings> set)
        {
            var label = Caption(caption);
            label.Anchor = AnchorStyles.Left;
            var weight = Combo("ArchivistLabel" + name + "Weight", $"Řez písma {of}");
            weight.Items.AddRange([new Choice("Běžné", "400"), new Choice("Střední", "600"), new Choice("Tučné", "700")]);
            weight.SelectedIndexChanged += (_, _) => { if (!_filling) Typed(); };
            _weights.Add((weight, s => get(s).Weight, (s, v) => set(s, get(s) with { Weight = v })));
            Put(label, 0, 1);
            Put(Box(name + "Size", $"typography.{field}.sizePt", $"Velikost písma {of}", s => get(s).SizePt, (s, v) => set(s, get(s) with { SizePt = v })), 1, 1);
            Put(Box(name + "Line", $"typography.{field}.lineHeight", $"Řádkování {of}", s => get(s).LineHeight, (s, v) => set(s, get(s) with { LineHeight = v })), 2, 1);
            Put(weight, 3, 1);
            Next();
        }

        _form.Controls.Add(_fields);
        PanelScroll.Attach(_form);
        var bottom = new TableLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, ColumnCount = 1, Padding = new(9, 4, 9, 8), Margin = Padding.Empty };
        bottom.Controls.Add(_problem, 0, 0);
        bottom.Controls.Add(Bar(_save, _revert, _defaults), 0, 1);
        _settingsPage.Controls.Add(_form);
        _settingsPage.Controls.Add(bottom);
        _marks.CheckedChanged += (_, _) => { if (!_filling) Typed(); };
        _guide.CheckedChanged += (_, _) => { if (!_filling) Typed(); };
        _save.Click += (_, _) => SaveAsked?.Invoke();
        _revert.Click += (_, _) => RevertSettings();
        _defaults.Click += (_, _) => { Fill(LabelSettings.Default); Rebuild(); };
        _tips.SetToolTip(_save, "Uložit nastavení do katalogu");
        _tips.SetToolTip(_revert, "Vrátit hodnoty uložené v katalogu");
        _tips.SetToolTip(_defaults, "Vyplnit výchozí hodnoty. Uloží se až tlačítkem Uložit.");
    }

    private static string Shown(double value) => value.ToString("0.####", Czech);

    private void Fill(LabelSettings settings)
    {
        _filling = true;
        foreach (var n in _numbers) n.Box.Text = Shown(n.Get(settings));
        foreach (var (box, get, _) in _weights) box.SelectedIndex = box.Items.Cast<Choice>().ToList().FindIndex(c => c.Value == get(settings).ToString(CultureInfo.InvariantCulture));
        _marks.Checked = settings.CutMarks; _guide.Checked = settings.DottedGuide;
        _filling = false;
        _draft = settings;
        Check([]);
    }

    private void Typed()
    {
        var draft = _saved with { CutMarks = _marks.Checked, DottedGuide = _guide.Checked };
        var unreadable = new List<LabelProblem>();
        foreach (var n in _numbers)
        {
            // A stored value with more digits than the form shows stays exact until somebody changes it.
            if (n.Box.Text == Shown(n.Get(_saved))) continue;
            if (Parse(n.Box.Text, n.Whole) is { } value) draft = n.Set(draft, value);
            else unreadable.Add(new(n.Field, $"{n.Name}: zadejte {(n.Whole ? "celé číslo" : "číslo")}."));
        }
        foreach (var (box, _, set) in _weights) if (box.SelectedItem is Choice weight) draft = set(draft, int.Parse(weight.Value, CultureInfo.InvariantCulture));
        _draft = unreadable.Count > 0 ? null : draft;
        Check(unreadable);
        Rebuild();

        static double? Parse(string text, bool whole) =>
            double.TryParse(text.Trim().Replace(',', '.'), NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double value)
                && Math.Abs(value) < 100_000 && (!whole || value == Math.Floor(value)) ? value : null;
    }

    private void Check(IReadOnlyList<LabelProblem> unreadable)
    {
        _problems = _draft?.Problems() ?? unreadable;
        foreach (var n in _numbers) n.Box.InvalidInput = _problems.Any(p => p.Field == n.Field);
        ShowSettingsState();
    }

    private void ShowSettingsState()
    {
        // Settings without room for an ID are usable for other records, so they can be saved; the reason stands where they change.
        string? refusal = _problems.Count == 0 ? _source?.Refusal : null;
        _problem.Text = refusal ?? (_problems.Count > 0 ? string.Join("\n", _problems.Take(3).Select(p => p.Message))
            : $"Mřížka {LabelSettings.Mm(_draft!.GridWidth)} × {LabelSettings.Mm(_draft.GridHeight)} mm, na stranu {CatalogText.Count(_draft.Columns * _draft.Rows, "štítek", "štítky", "štítků")}."
                + (_labels?.ReplacedSettings.Count > 0 ? " Některé uložené hodnoty nejdou použít, místo nich platí výchozí." : "") + (SettingsDirty ? " Změny nejsou uložené." : ""));
        _problem.ForeColor = refusal != null || _problems.Count > 0 ? _look.Tokens.Error : _look.Tokens.Muted;
        _settingsPage.Text = SettingsDirty ? "Nastavení •" : "Nastavení";
        Commands();
    }
}
