using RadimHub.Archivist;
using RadimHub.Controls;

namespace RadimHub.Modules.Archivist.UI;

/// <summary>
/// One change for all selected records in two steps: what to write, and the exact preview of it. The plan that the preview
/// shows is the one that is then written, so nothing can differ from what was confirmed. Closing the dialog changes nothing.
/// </summary>
internal sealed class BulkDialog : ArchivistDialog
{
    private sealed record Item(string Text, string? Value) { public override string ToString() => Text; }

    private readonly IReadOnlyList<CatalogItem> _items;
    private readonly CancellationTokenSource _closed = new();
    private readonly Panel _pages = new() { Dock = DockStyle.Fill, Margin = Padding.Empty };
    private readonly Panel _form = new() { Dock = DockStyle.Fill, AutoScroll = true, Margin = Padding.Empty };
    private readonly TableLayoutPanel _fields = new() { ColumnCount = 2, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Top, Margin = Padding.Empty };
    private readonly ReportView _preview = new("ArchivistBulkPreview", "Náhled změn") { Dock = DockStyle.Fill, Visible = false };
    private readonly Label _state;
    private readonly FluentButton _next = new() { Name = "ArchivistBulkNext", Text = "Náhled změn", Width = 136, Primary = true };
    private readonly FluentButton _back = new() { Name = "ArchivistBulkBack", Text = "‹ Zpět", Visible = false };
    private readonly Dictionary<string, FluentTextBox> _texts = new(StringComparer.Ordinal);
    private readonly Dictionary<string, FluentComboBox> _choices = new(StringComparer.Ordinal);
    private readonly FluentCheckBox _onlyEmpty, _titles;

    public BulkDialog(DialogTheme look, string scope, IReadOnlyList<CatalogItem> items) : base("ArchivistBulk", "Upravit vybrané záznamy", look, new(620, 520), sizable: true)
    {
        _items = items;
        MinimumSize = new(540, 440);
        _state = Note(scope, muted: false);
        _state.Name = "ArchivistBulkScope";
        _state.MaximumSize = new(580, 0);
        _fields.ColumnStyles.Add(new(SizeType.Absolute, 150)); _fields.ColumnStyles.Add(new(SizeType.Percent, 100));
        Choose("category", [.. CatalogText.PeriodCodes.Select(c => new Item(CatalogText.Category(c), c))]);
        Choose("documentType", [.. RecordSchema.Types.Select(t => new Item(CatalogText.TypeName(t), t))]);
        foreach (string path in (string[])["city", "germanName", "country", "year", RecordSchema.Place + "label", RecordSchema.Place + "germanLabel"]) Type(path, CatalogText.FieldName(path), "Beze změny");
        _onlyEmpty = Switch("ArchivistBulkOnlyEmpty", "Jen do prázdných polí (netýká se období a typu)");
        Type("+", "Přidat štítky", "Oddělené čárkou");
        Type("-", "Odebrat štítky", "Přesně jak jsou zapsané, oddělené čárkou");
        _titles = Switch("ArchivistBulkTitles", "Vytvořit názvy z ID, města, země, typu a období");
        _form.Controls.Add(_fields);
        _pages.Controls.Add(_form); _pages.Controls.Add(_preview);
        PanelScroll.Attach(_form);
        PanelScroll.ApplyTheme(_form, look.Dark);
        _preview.ApplyTheme(look.Tokens, look.Ink, look.Dark);
        var cancel = new FluentButton { Name = "ArchivistBulkCancel", Text = "Zrušit", DialogResult = DialogResult.Cancel };
        Row(_state);
        Row(_pages, fill: true);
        Buttons(_next, _back, cancel);
        CancelButton = cancel; AcceptButton = _next;
        _next.Click += (_, _) => { if (Plan == null) _ = ShowPlan(); else DialogResult = DialogResult.OK; };
        _back.Click += (_, _) => ShowForm();
        FormClosed += (_, _) => _closed.Cancel();
        Shown += (_, _) => _choices["category"].Focus();
        Touched();
        Ready();
    }

    /// <summary>The confirmed plan.</summary>
    public BulkPlan? Plan { get; private set; }
    internal bool Working { get; private set; }
    internal ReportText Preview => _preview.Report;

    private void Choose(string path, Item[] items)
    {
        var box = new FluentComboBox { Name = "ArchivistBulk." + path, AccessibleName = Name(path), DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Top, Margin = new(0, 0, 8, 8), Accent = Look.Accent, BackColor = Look.Tokens.Raised, ForeColor = Look.Tokens.Text };
        box.Items.Add(new Item("Beze změny", null));
        box.Items.AddRange(items);
        box.SelectedIndex = 0;
        box.SelectedIndexChanged += (_, _) => Touched();
        _choices.Add(path, box);
        Add(Name(path), box);

        static string Name(string path) => path == "documentType" ? "Typ dokumentu" : "Období";
    }

    private void Type(string path, string name, string hint)
    {
        var box = Box("ArchivistBulk." + path, name, "");
        box.PlaceholderText = hint;
        box.MaxLength = 10_000;
        box.Margin = new(0, 0, 8, 8);
        box.TextChanged += (_, _) => Touched();
        _texts.Add(path, box);
        Add(name, box);
    }

    private FluentCheckBox Switch(string name, string text)
    {
        var box = new FluentCheckBox { Name = name, Text = text, Height = 30, Dock = DockStyle.Top, UseMnemonic = false, Margin = new(0, 0, 0, 10), Accent = Look.Accent, BackColor = Look.Tokens.Canvas, ForeColor = Look.Tokens.Text };
        box.CheckedChanged += (_, _) => Touched();
        _fields.RowStyles.Add(new(SizeType.AutoSize));
        _fields.Controls.Add(box, 0, _fields.RowCount++);
        _fields.SetColumnSpan(box, 2); // the sentence needs the whole width
        return box;
    }

    private void Add(string name, Control control)
    {
        var label = Note(name, muted: false);
        label.Margin = new(0, 0, 8, 8);
        _fields.RowStyles.Add(new(SizeType.AutoSize));
        _fields.Controls.Add(label, 0, _fields.RowCount);
        _fields.Controls.Add(control, 1, _fields.RowCount++);
    }

    private BulkEdit Read() => new()
    {
        Category = ((Item)_choices["category"].SelectedItem!).Value, Type = ((Item)_choices["documentType"].SelectedItem!).Value,
        City = _texts["city"].Text, GermanName = _texts["germanName"].Text, Country = _texts["country"].Text, Year = _texts["year"].Text, Label = _texts[RecordSchema.Place + "label"].Text, GermanLabel = _texts[RecordSchema.Place + "germanLabel"].Text,
        OnlyEmpty = _onlyEmpty.Checked, AddTags = RecordDraft.SplitTags(_texts["+"].Text), RemoveTags = RecordDraft.SplitTags(_texts["-"].Text), Titles = _titles.Checked
    };

    private void Touched() { if (_titles != null) _next.Enabled = !Read().IsEmpty; }

    private void ShowForm()
    {
        Plan = null;
        _form.Visible = true; _preview.Visible = _back.Visible = false;
        _next.Text = "Náhled změn";
        Touched();
        _next.Focus();
    }

    private async Task ShowPlan()
    {
        var edit = Read();
        Working = true;
        _form.Enabled = _next.Enabled = false;
        BulkPlan plan;
        try { plan = await Task.Run(() => BulkPlan.Create(_items, edit, _closed.Token)); }
        catch (OperationCanceledException) { return; }
        finally { Working = false; }
        if (IsDisposed || _closed.IsCancellationRequested) return;
        _form.Enabled = true;
        _preview.Show(CatalogText.Bulk(plan, edit));
        _form.Visible = false; _preview.Visible = _back.Visible = true;
        bool possible = plan.Changed > 0 && plan.Problems.Count == 0;
        Plan = possible ? plan : null;
        _next.Text = possible ? "Změnit záznamy" : "Náhled změn";
        _next.Enabled = possible;
        // Enter that asked for the preview must not confirm it as well.
        _back.Focus();
    }

    protected override void Dispose(bool disposing) { if (disposing) _closed.Cancel(); base.Dispose(disposing); }
}
