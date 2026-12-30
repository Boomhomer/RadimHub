using System.ComponentModel;
using System.Drawing.Drawing2D;
using RadimHub.Archivist;
using RadimHub.Controls;

namespace RadimHub.Modules.Archivist.UI;

/// <summary>One record to be made from files: a type with a front, or a multi-page document with its planned pages.</summary>
internal sealed record NewDocument(string Type, IReadOnlyList<string> Files, IReadOnlyList<PlannedPage>? Plan = null);

/// <summary>
/// The scans that one save copies into the media folder. A repeated attempt uses the same copies; when nothing was saved they are
/// removed again. Files that were in the folder before are never touched.
/// </summary>
internal sealed class ImageCopies(string? folder)
{
    private readonly Dictionary<string, MediaFileAttachment.AttachedFile> _made = new(StringComparer.OrdinalIgnoreCase);
    public int Copied => _made.Values.Count(f => f.CopiedIntoMediaFolder);

    public MediaFileAttachment.AttachedFile Attach(string file, string stableName)
    {
        if (_made.TryGetValue(file, out var known)) return known;
        try { return _made[file] = MediaFileAttachment.ResolveOrCopy(folder ?? "", file, folder == null ? stableName : ArchivistWorkspace.FreeName(folder, stableName)); }
        catch (MigrationException error) { throw new MigrationException(error.Code, $"Obrázek „{CatalogText.OneLine(Path.GetFileName(file), 80)}“ se nepodařilo připojit. {error.Message}"); }
    }

    public void Undo()
    {
        foreach (var file in _made.Values.Where(f => f.CopiedIntoMediaFolder))
            try { File.Delete(Path.Combine(folder!, file.RelativePath)); } catch (Exception error) when (error is IOException or UnauthorizedAccessException) { } // it stays as an image without a record, which Diagnostics lists
        _made.Clear();
    }
}

/// <summary>A large choice: one of several with a sign, a name and a short explanation, or only a name.</summary>
internal sealed class ChoiceCard : RadioButton
{
    private readonly DialogTheme _look;
    private readonly string _note, _glyph;

    public ChoiceCard(DialogTheme look, string name, string text, string note = "", string glyph = "")
    {
        (_look, _note, _glyph) = (look, note, glyph);
        (Name, Text, AccessibleDescription) = (name, text, note);
        UseMnemonic = false;
        AutoSize = false;
        Cursor = Cursors.Hand;
        BackColor = look.Tokens.Canvas;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
    }

    private int Px(int logical) => LogicalToDeviceUnits(logical);
    /// <summary>The width a choice with only a name needs.</summary>
    public int Needed => TextRenderer.MeasureText(Text, Font).Width + Px(28);

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var tokens = _look.Tokens;
        bool contrast = SystemInformation.HighContrast;
        Color text = contrast ? Checked ? SystemColors.HighlightText : SystemColors.WindowText : tokens.Text;
        g.Clear(Parent?.BackColor ?? BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var shape = GalleryView.Round(new(1, 1, Width - 3, Height - 3), Px(7)))
        {
            using (var fill = new SolidBrush(contrast ? Checked ? SystemColors.Highlight : SystemColors.Window : Checked ? GalleryView.Mix(tokens.Panel, _look.Accent, 26) : tokens.Raised)) g.FillPath(fill, shape);
            using var pen = new Pen(Checked ? contrast ? text : _look.Accent : tokens.Border, Checked ? Px(2) : 1);
            g.DrawPath(pen, shape);
        }
        const TextFormatFlags Row = TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter;
        if (_glyph.Length == 0) TextRenderer.DrawText(g, Text, Font, ClientRectangle, text, Row | TextFormatFlags.HorizontalCenter);
        else
        {
            int size = Px(30), x = Px(14), left = x + size + Px(16), line = TextRenderer.MeasureText("Ágj", Font).Height, top = (Height - 2 * line - Px(2)) / 2;
            PageGlyph.Draw(g, new(x, (Height - size) / 2, Px(36), size), _glyph, contrast ? text : _look.Ink, Px(2));
            left += Px(4);
            using var bold = new Font(Font, FontStyle.Bold);
            TextRenderer.DrawText(g, Text, bold, new Rectangle(left, top, Width - left - Px(8), line), text, Row);
            TextRenderer.DrawText(g, _note, Font, new Rectangle(left, top + line + Px(2), Width - left - Px(8), line), contrast ? text : tokens.Muted, Row);
        }
        if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g, Rectangle.Inflate(ClientRectangle, -Px(5), -Px(5)), text, BackColor);
    }
}

/// <summary>The common parts of the two windows: a board of pictures and one line of actions with what will happen.</summary>
internal abstract class BoardDialog : ArchivistDialog
{
    protected PagePictures Pictures { get; } = new();
    protected PageTiles Board { get; }
    private readonly Label _outcome;
    protected FluentButton Ok { get; }
    private readonly Font _bold = new("Segoe UI", 10f, FontStyle.Bold);

    protected BoardDialog(string name, string title, DialogTheme look, Func<string, bool, int, CancellationToken, Task<Bitmap?>> load, string okName) : base(name, title, look, new(1080, 720), sizable: true)
    {
        Pictures.Load = load;
        Board = new(name + "Board", "Obrázky", strip: false) { Dock = DockStyle.Fill, Margin = new(0, 2, 0, 0), Pictures = Pictures };
        Board.ApplyTheme(look, look.Tokens.Panel);
        _outcome = new() { Name = name + "Outcome", AutoSize = false, Dock = DockStyle.Fill, UseMnemonic = false, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft, ForeColor = look.Tokens.Muted };
        Ok = new() { Name = okName, Primary = true, DialogResult = DialogResult.OK };
    }

    internal PageTiles Tiles => Board;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal string OutcomeText { get => _outcome.Text; private protected set => _outcome.Text = value; }

    protected Label Heading(string text) => new() { Text = text, AutoSize = true, UseMnemonic = false, ForeColor = Look.Ink, Font = _bold, Margin = new(0, 6, 0, 6), Anchor = AnchorStyles.Left };

    protected static TableLayoutPanel Line(params (Control Control, float Percent)[] cells)
    {
        var row = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = cells.Length, RowCount = 1, Margin = new(0, 0, 0, 4), Padding = Padding.Empty };
        for (int i = 0; i < cells.Length; i++)
        {
            row.ColumnStyles.Add(cells[i].Percent > 0 ? new(SizeType.Percent, cells[i].Percent) : new(SizeType.AutoSize));
            row.Controls.Add(cells[i].Control, i, 0);
            cells[i].Control.TabIndex = i;
        }
        return row;
    }

    /// <summary>The last row: what will happen on the left, the buttons on the right.</summary>
    protected void Foot(string cancelText = "Zrušit", FluentButton? back = null)
    {
        var cancel = new FluentButton { Name = Name + "Cancel", Text = cancelText, DialogResult = DialogResult.Cancel, Size = new(88, 34), Margin = new(8, 0, 8, 0) };
        Ok.Size = new(210, 34);
        Ok.Margin = Padding.Empty;
        foreach (var button in new[] { back, cancel, Ok }.OfType<FluentButton>()) { Look.Apply(button, Look.Tokens.Canvas); button.EnabledChanged += (_, _) => Look.Apply(button, Look.Tokens.Canvas); }
        _outcome.Height = 34;
        var row = back == null ? Line((_outcome, 100), (cancel, 0), (Ok, 0)) : Line((back, 0), (_outcome, 100), (cancel, 0), (Ok, 0));
        row.Margin = new(0, 10, 0, 0);
        Row(row);
        AcceptButton = Ok;
        CancelButton = cancel;
        Shown += (_, _) => Ok.Focus();
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        var area = Screen.FromControl(this).WorkingArea;
        MinimumSize = new(Math.Min(area.Width, LogicalToDeviceUnits(700)), Math.Min(area.Height, LogicalToDeviceUnits(540)));
        if (Width > area.Width || Height > area.Height) Size = new(Math.Min(Width, area.Width), Math.Min(Height, area.Height));
        Location = new(Math.Clamp(Left, area.Left, Math.Max(area.Left, area.Right - Width)), Math.Clamp(Top, area.Top, Math.Max(area.Top, area.Bottom - Height)));
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing) { Pictures.Dispose(); _bold.Dispose(); }
    }
}

/// <summary>
/// Heritage 1.7.0: the images of one multi-page document. The kind, how the scans follow each other and their order, with the
/// result always visible. With a given kind it only adds pages to a document that is open in the editor.
/// </summary>
internal sealed class NewPagesDialog : BoardDialog
{
    private static readonly (string Kind, string Name, string Note)[] Kinds =
        [("accordionFold", "Leporelo", "skládané panely"), ("booklet", "Brožura", "obálka a strany"), ("book", "Kniha", "desky a strany"), ("multipageDocument", "Jiný", "jen strany za sebou")];
    private readonly PageArrangement _order;
    private readonly FlowLayoutPanel _ways = new() { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true, Margin = Padding.Empty, Dock = DockStyle.Fill };
    private readonly ChoiceCard[] _scans;
    private readonly FluentCheckBox _reverse = new() { Name = "NewPagesReverse", Text = "Ruby jsou od posledního panelu", AutoSize = true, UseMnemonic = false, Margin = new(12, 2, 0, 0) };
    private readonly FluentCheckBox _covers = new() { Name = "NewPagesCovers", AutoSize = true, UseMnemonic = false, Margin = new(0, 2, 0, 0) };
    private readonly Label _follow;
    private readonly bool _adding, _joining;
    private int[] _files = [];

    public NewPagesDialog(DialogTheme look, IReadOnlyList<string> files, Func<string, bool, int, CancellationToken, Task<Bitmap?>> load, string? kind = null, bool more = false, bool back = false, bool joining = false)
        : base("NewPages", kind == null ? "Nový vícestránkový dokument" : "Přidat strany", look, load, "NewPagesOk")
    {
        (_adding, _joining) = (kind != null, joining);
        _order = new(files, kind ?? "accordionFold");
        if (more) _order.Covers = false;
        Row(Note($"{CatalogText.Count(files.Count, "obrázek seřazený", "obrázky seřazené", "obrázků seřazených")} podle názvu souboru. Zatím se nic neuložilo."));
        if (!_adding)
        {
            Row(Heading("1. Druh dokumentu"));
            var cards = Kinds.Select(k => new ChoiceCard(look, "NewPagesKind." + k.Kind, k.Name, k.Note, k.Kind) { Dock = DockStyle.Fill, Height = 56, Margin = new(0, 0, 8, 0), Checked = k.Kind == _order.Kind }).ToArray();
            for (int i = 0; i < cards.Length; i++) { string chosen = Kinds[i].Kind; cards[i].CheckedChanged += (sender, _) => { if (((RadioButton)sender!).Checked) { _order.SetKind(chosen); Follow(); } }; }
            cards[^1].Margin = Padding.Empty;
            Row(Line([.. cards.Select(c => ((Control)c, 25f))]));
        }
        _follow = Heading("");
        Row(_follow);
        _scans = [.. new[] { (PanelScans.Alternating, "Líc a rub střídavě"), (PanelScans.FrontsThenBacks, "Nejdřív všechny líce, pak ruby"), (PanelScans.FrontsOnly, "Jen líce") }.Select(s =>
        {
            var card = new ChoiceCard(look, "NewPagesScans." + s.Item1, s.Item2) { Height = 34, Margin = new(0, 0, 8, 4), Checked = s.Item1 == _order.Scans };
            card.CheckedChanged += (_, _) => { if (card.Checked) { _order.Scans = s.Item1; Follow(); } };
            return card;
        })];
        foreach (var box in new[] { _reverse, _covers }) { box.BackColor = look.Tokens.Canvas; box.ForeColor = look.Tokens.Text; box.Accent = look.Accent; }
        _reverse.CheckedChanged += (_, _) => { _order.ReverseBacks = _reverse.Checked; Fill(); };
        _covers.CheckedChanged += (_, _) => { if (_covers.Checked != _order.Covers) { _order.Covers = _covers.Checked; Fill(); } };
        _ways.Controls.AddRange([.. _scans, _reverse, _covers]);
        Row(_ways);
        var hint = Note("Obrázek přesunete myší nebo Ctrl + šipkami. Klávesa Delete ho z dokumentu vynechá.");
        hint.Margin = new(6, 6, 0, 6);
        Row(Line((Heading(_adding ? "Zkontrolujte pořadí" : "3. Zkontrolujte pořadí"), 0), (hint, 100)));
        Row(Board, fill: true);
        Board.Moved += (from, to) => MoveFile(_files[from], _files[to]);
        Board.StepAsked += by => { if (Board.Selected >= 0 && Board.Selected < _files.Length) MoveFile(_files[Board.Selected], _files[Board.Selected] + by); };
        Board.RemoveAsked += tile => { if (_order.Files.Count > 1) { int at = tile; _order.Leave(_files[tile]); Fill(at); } };
        FluentButton? before = back ? new() { Name = "NewPagesBack", Text = "‹ Zpět", Size = new(88, 34), DialogResult = DialogResult.Retry, Margin = new(0, 0, 8, 0) } : null;
        Foot(back: before);
        HandleCreated += (_, _) => { foreach (var card in _scans) card.Width = card.Needed; };
        DpiChanged += (_, _) => { foreach (var card in _scans) card.Width = card.Needed; };
        Follow();
        Ready();
    }

    public string Kind => _order.Kind;
    public IReadOnlyList<PlannedPage> Plan => _order.Plan();
    public NewDocument Document => new(Kind, _order.Files, Plan);
    internal PageArrangement Order => _order;

    /// <summary>In words, such as "leporelo, 6 panelů".</summary>
    internal static string Describe(string kind, IReadOnlyList<PlannedPage> plan)
    {
        int panels = plan.Select(p => p.Panel).Distinct().Count();
        string name = RecordEditor.KindName(kind);
        return kind == "accordionFold" ? $"{name}, {CatalogText.Count(panels, "panel", "panely", "panelů")}" : $"{(kind == "multipageDocument" ? "Vícestránkový dokument" : name)}, {CatalogText.Count(plan.Count, "strana", "strany", "stran")}";
    }

    private void MoveFile(int from, int to)
    {
        if (to < 0 || to >= _order.Files.Count) return;
        _order.Move(from, to);
        Fill(null, to);
    }

    /// <summary>The questions that belong to the kind.</summary>
    private void Follow()
    {
        bool fold = _order.IsAccordion;
        _follow.Text = (_adding ? "" : "2. ") + (fold ? "Jak jsou obrázky za sebou" : _order.CanHaveCovers ? _order.Kind == "book" ? "Desky knihy" : "Obálka brožury" : "Strany jsou za sebou");
        foreach (var card in _scans) card.Visible = fold;
        _reverse.Visible = fold && _order.Scans == PanelScans.FrontsThenBacks;
        _covers.Visible = _order.CanHaveCovers;
        _covers.Text = _order.Kind == "book" ? "První a poslední obrázek jsou desky" : "První a poslední obrázek jsou obálka";
        _covers.Checked = _order.Covers;
        Fill();
    }

    /// <param name="tile">The tile to select, otherwise the one of the given file, otherwise the present one.</param>
    private void Fill(int? tile = null, int? file = null)
    {
        int keep = file ?? (Board.Selected >= 0 && Board.Selected < _files.Length ? _files[Board.Selected] : 0);
        var plan = _order.Plan();
        _files = [.. plan.Select(p => p.Index)];
        bool backs = _order.IsAccordion && _order.Scans != PanelScans.FrontsOnly;
        int page = 0;
        var groups = plan.GroupBy(p => p.Panel).Select(g =>
        {
            var first = g.First();
            string title = _order.IsAccordion ? $"Panel {g.Key + 1}" : first.Role switch { "cover" => first.Side == "back" ? "Zadní obálka" : "Přední obálka", "board" => first.Side == "back" ? "Zadní desky" : "Přední desky", _ => $"Strana {++page}" };
            return new PageGroup(title, [.. g.Select(p => new PageTile((backs ? p.Side == "B" ? "Rub: " : "Líc: " : "") + Path.GetFileName(p.File), p.File, Spoken: title + (backs ? p.Side == "B" ? ", rub" : ", líc" : "")))]);
        }).ToArray();
        Board.Show(groups, tile ?? Array.IndexOf(_files, keep));
        int files = _order.Files.Count;
        string pictures = CatalogText.Count(files, "obrázek", "obrázky", "obrázků");
        OutcomeText = _adding ? $"Přidá se: {(_order.IsAccordion ? CatalogText.Count(groups.Length, "panel", "panely", "panelů") : CatalogText.Count(files, "strana", "strany", "stran"))}, {pictures}." : $"Vznikne 1 záznam: {Lower(Describe(_order.Kind, plan))}, {pictures}.";
        Ok.Text = _adding ? "Přidat strany" : _joining ? "Spojit do dokumentu" : "Založit a doplnit údaje"; // joined images only go back to the others

        static string Lower(string text) => char.ToLowerInvariant(text[0]) + text[1..];
    }
}

/// <summary>
/// Heritage 1.7.0: what the dropped images are. Separate documents with a type each, one multi-page document, or both: chosen
/// images are joined into a document and the others stay on their own. Nothing is copied or saved before the confirmation.
/// </summary>
internal sealed class AddImagesDialog : BoardDialog
{
    private sealed record Entry(IReadOnlyList<string> Files, string Type, IReadOnlyList<PlannedPage>? Plan = null);

    private static readonly string[] Types = ["postcard", "correspondenceCard", "photograph", "letter", "invoice"];
    private readonly Func<string, bool, int, CancellationToken, Task<Bitmap?>> _load;
    private readonly List<Entry> _entries;
    /// <summary>The types of the images before they were joined, for those that come back on their own.</summary>
    private readonly Dictionary<string, string> _before = new(StringComparer.OrdinalIgnoreCase);
    private readonly ChoiceCard _separate, _one;
    private readonly FluentComboBox _all = new() { Name = "AddImagesAll", AccessibleName = "Všem nastavit druh", DropDownStyle = ComboBoxStyle.DropDownList, Width = 190, Margin = new(0, 0, 0, 6) };
    private readonly FluentButton _join = new() { Name = "AddImagesJoin", Text = "Spojit do vícestránkového dokumentu…", Size = new(290, 34), Margin = new(8, 0, 0, 0) };
    private readonly Label _chosen = new() { Name = "AddImagesChosen", AutoSize = true, Anchor = AnchorStyles.Top | AnchorStyles.Right, Margin = new(8, 8, 8, 0), UseMnemonic = false };
    private ModuleMenu? _menu;

    public AddImagesDialog(DialogTheme look, IReadOnlyList<string> files, int skipped, Func<string, bool, int, CancellationToken, Task<Bitmap?>> load) : base("AddImages", "Co přidáváte?", look, load, "AddImagesOk")
    {
        _load = load;
        _entries = [.. files.OrderBy(f => Path.GetFileName(f), DocumentStructure.NaturalOrder).Select(f => new Entry([f], "postcard"))];
        Row(Note($"{CatalogText.Count(files.Count, "obrázek", "obrázky", "obrázků")}. Zatím se nic neuložilo." + (skipped > 0 ? $" Vynechané soubory, které nejsou podporované obrázky: {skipped}." : "")));
        _separate = new(look, "AddImagesSeparate", "Samostatné dokumenty", "Každý obrázek je jeden záznam. Druh nastavíte u každého zvlášť.", "image") { Dock = DockStyle.Fill, Height = 68, Margin = new(0, 0, 8, 6), Checked = true };
        _one = new(look, "AddImagesOne", "Jeden vícestránkový dokument", "Všechny obrázky jsou strany jednoho leporela, brožury nebo knihy.", "multipageDocument") { Dock = DockStyle.Fill, Height = 68, Margin = new(0, 0, 0, 6) };
        Row(Line((_separate, 50), (_one, 50)));
        _separate.CheckedChanged += (_, _) => Tell();
        foreach (string type in Types) _all.Items.Add(CatalogText.TypeName(type));
        _all.SelectedIndex = 0;
        _all.SelectedIndexChanged += (_, _) => { for (int i = 0; i < _entries.Count; i++) if (_entries[i].Plan == null) _entries[i] = _entries[i] with { Type = Types[_all.SelectedIndex] }; Fill(); };
        foreach (var box in new Control[] { _all }) { box.BackColor = look.Tokens.Raised; box.ForeColor = look.Tokens.Text; }
        _all.Accent = look.Accent;
        look.Apply(_join, look.Tokens.Canvas);
        _join.EnabledChanged += (_, _) => look.Apply(_join, look.Tokens.Canvas);
        _join.Click += (_, _) => Join();
        _chosen.ForeColor = look.Tokens.Muted;
        var label = new Label { Text = "Všem nastavit druh", AutoSize = true, UseMnemonic = false, ForeColor = look.Tokens.Muted, Margin = new(0, 8, 8, 0) };
        Row(Line((label, 0), (_all, 0), (_chosen, 100), (_join, 0)));
        Board.Ticks = true;
        Board.Movable = false;
        Row(Board, fill: true);
        Board.Ticked += Tell;
        Board.ChoiceAsked += (tile, box) => Choose(tile, new(box.Left, box.Bottom));
        Board.MenuAsked += Choose;
        Board.RemoveAsked += tile => { if (_entries.Count > 1) { _entries.RemoveAt(tile); Fill(tile); } };
        Foot();
        Ok.Click += (_, _) => { if (_one.Checked) AskPages(); };
        Fill();
        Ready();
    }

    /// <summary>The records to be made, in the order of the board.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public IReadOnlyList<NewDocument> Result { get => field ?? [.. _entries.Select(e => new NewDocument(e.Type, e.Files, e.Plan))]; private set; }

    private void Fill(int? tile = null)
    {
        Board.Show([.. _entries.Select(e => new PageGroup("", [new PageTile(e.Plan == null ? Path.GetFileName(e.Files[0]) : CatalogText.Count(e.Files.Count, "obrázek", "obrázky", "obrázků") + ": " + PageArrangement.TitleOf(e.Files), e.Plan == null ? e.Files[0] : e.Plan[0].File)],
            e.Plan == null ? CatalogText.TypeName(e.Type) : NewPagesDialog.Describe(e.Type, e.Plan)))], tile ?? Math.Max(0, Board.Selected), keepTicks: tile == null);
        Tell();
    }

    private int[] Joinable => [.. Board.Checked.Where(i => i < _entries.Count && _entries[i].Plan == null).Order()];

    private void Tell()
    {
        bool one = _one.Checked;
        int ticked = Joinable.Length, several = _entries.Count(e => e.Plan != null);
        // Not the whole row: a disabled label is drawn almost black, unreadable in the dark look.
        _all.Enabled = Board.Enabled = !one;
        _join.Enabled = !one && ticked >= 2;
        _chosen.Text = ticked > 0 ? $"Vybráno {ticked}" : "Patří některé k sobě? Označte je.";
        OutcomeText = one ? "V dalším kroku zvolíte druh a zkontrolujete pořadí stran." : $"{(_entries.Count is >= 2 and <= 4 ? "Vzniknou" : "Vznikne")} {CatalogText.Records(_entries.Count)}{(several > 0 ? $", z toho {CatalogText.Count(several, "vícestránkový dokument", "vícestránkové dokumenty", "vícestránkových dokumentů")}" : "")}.";
        Ok.DialogResult = one ? DialogResult.None : DialogResult.OK;
        Ok.Text = one ? "Pokračovat…" : $"Založit {CatalogText.Records(_entries.Count)}";
    }

    /// <summary>One document has its own window; the way back from it leads here again.</summary>
    private void AskPages()
    {
        using var dialog = new NewPagesDialog(Look, [.. _entries.SelectMany(n => n.Files)], _load, back: true);
        var answer = ShowPages(dialog);
        if (answer == DialogResult.OK) Result = [dialog.Document];
        if (answer is DialogResult.OK or DialogResult.Cancel) DialogResult = answer;
    }

    private DialogResult ShowPages(NewPagesDialog dialog) => ShowOverride?.Invoke(dialog) ?? dialog.ShowDialog(this);
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<Form, DialogResult>? ShowOverride { get; set; }

    private void Join()
    {
        int[] ticked = Joinable;
        if (ticked.Length < 2) return;
        using var dialog = new NewPagesDialog(Look, [.. ticked.Select(i => _entries[i].Files[0])], _load, back: true, joining: true);
        if (ShowPages(dialog) != DialogResult.OK) return;
        var document = dialog.Document;
        var left = _entries.Where((_, i) => ticked.Contains(i)).Select(e => e.Files[0]).Except(document.Files).ToArray();
        foreach (int i in ticked) _before[_entries[i].Files[0]] = _entries[i].Type;
        foreach (int i in ticked.Reverse()) _entries.RemoveAt(i);
        int at = Math.Min(ticked[0], _entries.Count);
        _entries.Insert(at, new(document.Files, document.Type, document.Plan));
        // An image left out there still belongs to what was dropped.
        _entries.InsertRange(at + 1, left.Select(Alone));
        Fill(at);
    }

    private Entry Alone(string file) => new([file], _before.GetValueOrDefault(file, "postcard"));

    private void Choose(int tile, Point at)
    {
        _menu?.Dispose();
        _menu = BuildMenu(tile);
        _menu.Show(Board, at);
    }

    internal ModuleMenu BuildMenu(int tile)
    {
        var menu = new ModuleMenu(Look);
        var entry = _entries[tile];
        if (entry.Plan != null)
            menu.Add("AddImagesSplit", "Rozdělit zpět na obrázky", () => { _entries.RemoveAt(tile); _entries.InsertRange(tile, entry.Files.Select(Alone)); Fill(tile); });
        else foreach (string type in Types) menu.Add("AddImagesType." + type, CatalogText.TypeName(type) + (type == entry.Type ? "  ✓" : ""), () => { _entries[tile] = entry with { Type = type }; Fill(); });
        return menu;
    }

    protected override void Dispose(bool disposing) { if (disposing) _menu?.Dispose(); base.Dispose(disposing); }
}
