using RadimHub.Archivist;
using RadimHub.Controls;

namespace RadimHub.Modules.Archivist.UI;

/// <summary>Names what will change before it changes. For something that cannot be taken back the safe answer is the default one.</summary>
internal sealed class ConfirmDialog : ArchivistDialog
{
    private readonly Font _bold = new("Segoe UI", 11f, FontStyle.Bold);

    /// <param name="facts">What exactly happens, one sentence per line; the caller leaves out what does not concern the user.</param>
    /// <param name="muted">What stays as it is.</param>
    public ConfirmDialog(DialogTheme look, string title, string heading, IReadOnlyList<string> facts, string muted, string ok, bool destructive) : base("ArchivistConfirm", title, look, new(520, 316), sizable: false)
    {
        Label Line(string text, bool quiet = false) { var line = Note(text, quiet); line.MaximumSize = new(484, 0); line.Anchor = AnchorStyles.Top | AnchorStyles.Left; return line; }
        var head = Line(heading);
        head.Name = "ArchivistConfirmHeading";
        head.Font = _bold;
        head.Margin = new(0, 0, 0, 10);
        Row(head);
        foreach (string fact in facts) { var line = Line(fact); line.Name = "ArchivistConfirmFact"; Row(line); }
        Row(Line(muted, quiet: true), fill: true);
        var run = new FluentButton { Name = "ArchivistConfirmOk", Text = ok, Width = Math.Max(90, TextRenderer.MeasureText(ok, Font).Width * 96 / DeviceDpi + 34), DialogResult = DialogResult.OK, Primary = !destructive };
        var cancel = new FluentButton { Name = "ArchivistConfirmCancel", Text = "Zrušit", DialogResult = DialogResult.Cancel };
        if (destructive) Buttons(cancel, run); else Buttons(run, cancel);
        AcceptButton = destructive ? cancel : run; CancelButton = cancel;
        Facts = facts;
        Shown += (_, _) => (destructive ? cancel : run).Focus();
        Ready();
    }

    internal IReadOnlyList<string> Facts { get; }

    protected override void Dispose(bool disposing) { base.Dispose(disposing); if (disposing) _bold.Dispose(); }
}

/// <summary>The name and the description of a collection.</summary>
internal sealed class CollectionDialog : ArchivistDialog
{
    private readonly FluentTextBox _name;
    private readonly TextBox _description = new() { Name = "ArchivistCollectionDescription", AccessibleName = "Popis kolekce", Multiline = true, AcceptsReturn = true, ScrollBars = ScrollBars.Vertical, BorderStyle = BorderStyle.None, MaxLength = 10_000 };

    public CollectionDialog(DialogTheme look, CollectionInfo? collection) : base("ArchivistCollection", collection == null ? "Nová kolekce" : "Upravit kolekci", look, new(460, 300), sizable: false)
    {
        _name = Box("ArchivistCollectionName", "Název kolekce", collection?.Name ?? "");
        _name.MaxLength = 1000;
        _description.Text = (collection?.Description ?? "").Replace("\r\n", "\n", StringComparison.Ordinal).Replace("\n", "\r\n", StringComparison.Ordinal);
        var frame = new FramedBox(_description) { Dock = DockStyle.Fill, Margin = Padding.Empty };
        frame.ApplyTheme(look);
        frame.BackColor = look.Tokens.Raised;
        var save = new FluentButton { Name = "ArchivistCollectionOk", Text = collection == null ? "Vytvořit" : "Uložit", DialogResult = DialogResult.OK, Primary = true };
        var cancel = new FluentButton { Text = "Zrušit", DialogResult = DialogResult.Cancel };
        Row(Note("Název", muted: false));
        Row(_name);
        Row(Note("Popis", muted: false));
        Row(frame, fill: true);
        Row(Note(collection == null ? "Kód dostane kolekce při uložení." : $"Kód {CatalogText.OneLine(collection.Code, 30)} se nemění."));
        Buttons(save, cancel);
        CancelButton = cancel;
        _name.KeyDown += (_, e) => { if (e.KeyData == Keys.Enter && save.Enabled) { e.Handled = e.SuppressKeyPress = true; save.PerformClick(); } };
        _name.TextChanged += (_, _) => Check();
        _description.TextChanged += (_, _) => Check();
        Shown += (_, _) => { _name.Focus(); _name.SelectAll(); };
        Check();
        Ready();

        void Check()
        {
            CollectionName = _name.Text.Trim();
            Description = _description.Text.Replace("\r\n", "\n", StringComparison.Ordinal);
            save.Enabled = CollectionName.Length > 0;
        }
    }

    public string CollectionName { get; private set; } = "";
    public string Description { get; private set; } = "";
}

/// <summary>Chooses one collection for the selected records. Each row says what the choice would do.</summary>
internal sealed class PickCollectionDialog : ArchivistDialog
{
    /// <param name="Collection">Null for a new collection.</param>
    internal sealed record Choice(CollectionInfo? Collection, string Effect, bool Useful);

    private readonly ListBox _list = new() { Name = "ArchivistPickList", AccessibleName = "Kolekce", Dock = DockStyle.Fill, BorderStyle = BorderStyle.None, IntegralHeight = false, DrawMode = DrawMode.OwnerDrawFixed, Margin = Padding.Empty };
    private readonly Font _bold = new("Segoe UI", 10f, FontStyle.Bold);

    public PickCollectionDialog(DialogTheme look, string title, string scope, IReadOnlyList<Choice> choices, string ok, string? preferred) : base("ArchivistPick", title, look, new(480, 400), sizable: true)
    {
        MinimumSize = Size;
        _list.BackColor = look.Tokens.Panel;
        _list.ForeColor = look.Tokens.Text;
        _list.Items.AddRange([.. choices]);
        _list.HandleCreated += (_, _) => { _list.ItemHeight = LogicalToDeviceUnits(50); ReportView.Scrollbars(_list, look.Dark); };
        _list.DrawItem += (_, e) =>
        {
            if (e.Index < 0) return;
            var choice = (Choice)_list.Items[e.Index];
            RowPaint.Draw(e, _list, look, choice.Collection is { } c ? CatalogText.CollectionTitle(c) : "Nová kolekce…", choice.Effect, _bold);
        };
        var run = new FluentButton { Name = "ArchivistPickOk", Text = ok, Width = 110, DialogResult = DialogResult.OK, Primary = true };
        var cancel = new FluentButton { Text = "Zrušit", DialogResult = DialogResult.Cancel };
        var about = Note(scope, muted: false);
        about.MaximumSize = new(440, 0);
        Row(about);
        Row(_list, fill: true);
        Buttons(run, cancel);
        AcceptButton = run; CancelButton = cancel;
        _list.SelectedIndexChanged += (_, _) => run.Enabled = _list.SelectedItem is Choice { Useful: true };
        _list.DoubleClick += (_, _) => run.PerformClick();
        int at = choices.ToList().FindIndex(c => c.Collection != null && c.Collection.Id == preferred);
        _list.SelectedIndex = choices.Count == 0 ? -1 : at >= 0 ? at : Math.Max(0, choices.ToList().FindIndex(c => c.Useful));
        run.Enabled = _list.SelectedItem is Choice { Useful: true };
        Shown += (_, _) => _list.Focus();
        Ready();
    }

    public Choice? Chosen => _list.SelectedItem as Choice;

    protected override void Dispose(bool disposing) { base.Dispose(disposing); if (disposing) _bold.Dispose(); }
}

/// <summary>A new name of a tag. While it is typed, the dialog says how many records change and whether two tags become one.</summary>
internal sealed class RenameTagDialog : ArchivistDialog
{
    private readonly FluentTextBox _name;

    public RenameTagDialog(DialogTheme look, string tag, Func<string, TagImpact> preview) : base("ArchivistRenameTag", "Přejmenovat štítek", look, new(480, 262), sizable: false)
    {
        _name = Box("ArchivistRenameTagName", "Nový název štítku", tag);
        _name.MaxLength = 1000;
        var impact = Note("", muted: false);
        impact.Name = "ArchivistRenameTagImpact";
        impact.MaximumSize = new(444, 0);
        impact.Margin = new(0, 8, 0, 6);
        impact.Anchor = AnchorStyles.Top | AnchorStyles.Left;
        var rename = new FluentButton { Name = "ArchivistRenameTagOk", Text = "Přejmenovat", Width = 126, DialogResult = DialogResult.OK, Primary = true };
        var cancel = new FluentButton { Text = "Zrušit", DialogResult = DialogResult.Cancel };
        Row(Note($"Nový název štítku „{CatalogText.OneLine(tag, 60)}“", muted: false));
        Row(_name);
        Row(impact, fill: true);
        Buttons(rename, cancel);
        AcceptButton = rename; CancelButton = cancel;
        _name.TextChanged += (_, _) => Check();
        Shown += (_, _) => { _name.Focus(); _name.SelectAll(); };
        Check();
        Ready();

        void Check()
        {
            NewName = _name.Text.Trim();
            string? problem = NativeCatalog.TagNameProblem(NewName);
            var change = problem == null && NewName != tag ? preview(NewName) : null;
            rename.Enabled = change != null;
            rename.Text = change is { Existing: > 0 } ? "Sloučit" : "Přejmenovat";
            impact.ForeColor = problem != null ? look.Tokens.Error : look.Tokens.Text;
            impact.Text = problem ?? (change == null ? "Zadejte jiný název." : string.Join("\n", new[]
            {
                $"Změní se {CatalogText.Records(change.Records)}.",
                change.Existing > 0 ? $"Štítek „{CatalogText.OneLine(NewName, 60)}“ už {CatalogText.Records(change.Existing)} má, oba štítky se sloučí. Rozdělit je zpět nepůjde." : "",
                change.Both > 0 ? $"Oba štítky najednou: {CatalogText.Records(change.Both)}, zůstane jeden." : "",
                change.Kept > 0 ? $"Beze změny zůstane {CatalogText.Records(change.Kept)} se štítky uloženými postaru." : "",
                change.StyleKept ? "Vzhled jednoho ze štítků má neobvyklou podobu, nelze ho sloučit – původní vzhled zůstane zachován." : ""
            }.Where(t => t.Length > 0)));
        }
    }

    public string NewName { get; private set; } = "";
}

/// <summary>The stored look of a tag: four colours and a sign, as in 1.7.0.</summary>
internal sealed class TagStyleDialog : ArchivistDialog
{
    private readonly FluentTextBox[] _colors;
    private readonly FluentTextBox _icon;

    public TagStyleDialog(DialogTheme look, TagInfo tag, Func<IWin32Window, Color, Color?> pick) : base("ArchivistTagStyle", "Vzhled štítku", look, new(480, 366), sizable: false)
    {
        string[] names = ["Barva", "Text", "Okraj", "Stín textu"];
        string?[] values = [tag.Style.Color, tag.Style.Text, tag.Style.Border, tag.Style.Shadow];
        var table = new TableLayoutPanel { ColumnCount = 3, AutoSize = true, Dock = DockStyle.Top, Margin = Padding.Empty };
        table.ColumnStyles.Add(new(SizeType.Absolute, 100)); table.ColumnStyles.Add(new(SizeType.Percent, 100)); table.ColumnStyles.Add(new(SizeType.Absolute, 104));
        var save = new FluentButton { Name = "ArchivistTagStyleOk", Text = "Uložit", DialogResult = DialogResult.OK, Primary = true };
        var reset = new FluentButton { Name = "ArchivistTagStyleReset", Text = "Výchozí vzhled", Width = 132, DialogResult = DialogResult.No, Enabled = tag.HasStyle };
        var cancel = new FluentButton { Text = "Zrušit", DialogResult = DialogResult.Cancel };
        var preview = new Panel { Name = "ArchivistTagStylePreview", Dock = DockStyle.Fill, Margin = new(0, 8, 0, 0), AccessibleName = "Ukázka štítku" };
        _colors = [.. names.Select((name, i) =>
        {
            var box = Box("ArchivistTagColor" + i, name, values[i] ?? "");
            box.PlaceholderText = "Podle motivu, nebo #rrggbb";
            var choose = new FluentButton { Name = "ArchivistTagPick" + i, Text = "Vybrat…", AccessibleName = name + ", vybrat", Size = new(96, 34), Margin = new(8, 0, 0, 4) };
            look.Apply(choose, look.Tokens.Canvas);
            choose.Click += (_, _) => { if (pick(this, TagStyle.ColorOf(box.Text) is { } now ? ColorTranslator.FromHtml(now) : Color.Gray) is { } color) box.Text = $"#{color.R:x2}{color.G:x2}{color.B:x2}"; };
            Add(name, box, choose);
            return box;
        })];
        _icon = Box("ArchivistTagIcon", "Znak", tag.Style.Icon);
        _icon.PlaceholderText = "Nejvýš dva znaky";
        Add("Znak", _icon, null);
        Row(table);
        Row(preview, fill: true);
        Buttons(save, reset, cancel);
        AcceptButton = save; CancelButton = cancel;
        preview.Paint += (_, e) =>
        {
            e.Graphics.Clear(look.Tokens.Canvas);
            string text = TagPaint.Caption(CatalogText.OneLine(tag.Name, 60), Style);
            int width = Math.Min(preview.Width, TextRenderer.MeasureText(text, Font).Width + LogicalToDeviceUnits(24)), height = Math.Min(preview.Height, LogicalToDeviceUnits(30));
            TagPaint.Draw(e.Graphics, new(0, (preview.Height - height) / 2, width, height), text, Style, look, Font);
        };
        Check();
        Ready();

        void Add(string name, FluentTextBox box, Control? button)
        {
            int row = table.RowCount++;
            table.RowStyles.Add(new(SizeType.AutoSize));
            var label = Note(name, muted: false);
            table.Controls.Add(label, 0, row); table.Controls.Add(box, 1, row);
            if (button != null) table.Controls.Add(button, 2, row);
            box.TextChanged += (_, _) => Check();
        }
        void Check()
        {
            if (_colors == null || _icon == null) return;
            bool valid = true;
            foreach (var box in _colors) { box.InvalidInput = box.Text.Trim().Length > 0 && TagStyle.ColorOf(box.Text) == null; valid &= !box.InvalidInput; }
            save.Enabled = valid;
            Style = new(TagStyle.ColorOf(_colors[0].Text), TagStyle.ColorOf(_colors[1].Text), TagStyle.ColorOf(_colors[2].Text), TagStyle.ColorOf(_colors[3].Text), TagStyle.IconOf(_icon.Text));
            preview.Invalidate();
        }
    }

    public TagStyle Style { get; private set; } = TagStyle.None;
}

/// <summary>One entry of the dictionary of places (RV-07B: optional ISO-2 country).</summary>
internal sealed class PlaceDialog : ArchivistDialog
{
    private sealed record CountryChoice(string? Code, string Label) { public override string ToString() => Label; }

    private readonly FluentTextBox _czech, _german, _aliases, _countrySearch;
    private readonly FluentComboBox _country;

    public PlaceDialog(DialogTheme look, PlaceEntry? place, Func<string, string, string?, string?> problem) : base("ArchivistPlace", place == null ? "Nové místo" : "Upravit místo", look, new(460, 444), sizable: false)
    {
        _czech = Box("ArchivistPlaceCzech", "Český název", place?.Czech ?? "");
        _german = Box("ArchivistPlaceGerman", "Německý název", place?.German ?? "");
        _aliases = Box("ArchivistPlaceAliases", "Další názvy oddělené čárkou", string.Join(", ", place?.Aliases ?? []));
        _countrySearch = Box("ArchivistPlaceCountrySearch", "Hledat zemi podle kódu nebo názvu", "");
        _countrySearch.PlaceholderText = "Filtrovat zemi (ISO-2, česky, anglicky)…";
        _country = new FluentComboBox { Name = "ArchivistPlaceCountry", AccessibleName = "Současná země (ISO-2)", DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill, Margin = new(0, 0, 0, 8), BackColor = look.Tokens.Raised, ForeColor = look.Tokens.Text, Accent = look.Accent };
        foreach (var box in (FluentTextBox[])[_czech, _german, _aliases, _countrySearch]) { box.MaxLength = 10_000; box.Margin = new(0, 0, 0, 6); }
        var wrong = Note("");
        wrong.Name = "ArchivistPlaceProblem";
        wrong.ForeColor = look.Tokens.Error;
        wrong.MaximumSize = new(424, 0);
        var save = new FluentButton { Name = "ArchivistPlaceOk", Text = place == null ? "Přidat" : "Uložit", DialogResult = DialogResult.OK, Primary = true };
        var cancel = new FluentButton { Text = "Zrušit", DialogResult = DialogResult.Cancel };
        Row(Note("Český název", muted: false)); Row(_czech);
        Row(Note("Německý název", muted: false)); Row(_german);
        Row(Note("Současná země (nepovinné, ISO-2)", muted: false)); Row(_countrySearch); Row(_country);
        Row(Note("Další názvy, oddělené čárkou", muted: false)); Row(_aliases);
        Row(wrong, fill: true);
        Buttons(save, cancel);
        AcceptButton = save; CancelButton = cancel;
        Shown += (_, _) => { _czech.Focus(); _czech.SelectAll(); };
        CountryCode = place?.CountryCode;
        var (stored, storedText) = (place?.Aliases ?? [], _aliases.Text);
        bool fillingCountries = false;
        void FillCountries(string? selectedCode)
        {
            fillingCountries = true;
            _country.BeginUpdate();
            try
            {
                _country.Items.Clear();
                _country.Items.Add(new CountryChoice(null, "(neurčeno)"));
                var matches = CountryCatalog.Search(_countrySearch.Text);
                int pick = 0;
                foreach (var c in matches)
                {
                    int idx = _country.Items.Add(new CountryChoice(c.Code, $"{c.Code} – {c.CzechName} ({c.EnglishName})"));
                    if (selectedCode != null && c.Code.Equals(selectedCode, StringComparison.OrdinalIgnoreCase)) pick = idx;
                }
                if (selectedCode != null && pick == 0 && CountryCatalog.Find(selectedCode) is { } current)
                    pick = _country.Items.Add(new CountryChoice(current.Code, $"{current.Code} – {current.CzechName} ({current.EnglishName})"));
                _country.SelectedIndex = pick;
            }
            finally { _country.EndUpdate(); fillingCountries = false; }
        }
        FillCountries(CountryCode);
        _countrySearch.TextChanged += (_, _) => FillCountries(CountryCode);
        _country.SelectedIndexChanged += (_, _) => { if (!fillingCountries && _country.SelectedItem is CountryChoice ch) { CountryCode = ch.Code; Check(); } };
        foreach (var box in (FluentTextBox[])[_czech, _german, _aliases]) box.TextChanged += (_, _) => Check();
        Check();
        Ready();

        void Check()
        {
            // Untouched names stay as they are, also one that contains a comma itself.
            (Czech, German, Aliases) = (_czech.Text, _german.Text, _aliases.Text == storedText ? stored : _aliases.Text.Split(','));
            string? text = problem(Czech, German, CountryCode);
            save.Enabled = text == null;
            wrong.Text = Czech.Trim().Length + German.Trim().Length > 0 ? text ?? "" : "";
        }
    }

    public string Czech { get; private set; } = "";
    public string German { get; private set; } = "";
    public string? CountryCode { get; private set; }
    public IReadOnlyList<string> Aliases { get; private set; } = [];
}
