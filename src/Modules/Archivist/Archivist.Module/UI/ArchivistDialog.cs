using RadimHub.Archivist;
using RadimHub.Controls;
using RadimHub.VisualIdentity;

namespace RadimHub.Modules.Archivist.UI;

/// <summary>Theme of the screen that a dialog opens over.</summary>
internal readonly record struct DialogTheme(bool Dark)
{
    public ControlTokens Tokens => ControlTokens.For(Dark);
    public Color Accent => ModuleIdentity.For(ArchivistModule.Id).AccentFor(Dark);
    public Color Ink => ModuleIdentity.For(ArchivistModule.Id).Ink(Dark);
    /// <summary>Text on the accent of a primary button.</summary>
    public Color OnAccent => Dark ? Color.FromArgb(24, 12, 10) : Color.White;

    public void Apply(FluentButton button, Color surface)
    {
        button.BackColor = surface;
        button.Accent = Accent;
        button.ForeColor = button.Primary && button.Enabled && !SystemInformation.HighContrast ? OnAccent : Tokens.Text;
        button.Invalidate();
    }

    /// <summary>A table in the colours of the dialog. The system draws the header light in both themes, so the module draws it; rows stay with the system.</summary>
    public void Apply(ListView list)
    {
        var look = this;
        var t = Tokens;
        list.BackColor = t.Raised;
        list.ForeColor = t.Text;
        list.OwnerDraw = true;
        list.DrawItem += (_, e) => e.DrawDefault = true;
        list.DrawSubItem += (_, e) => e.DrawDefault = true;
        list.DrawColumnHeader += (_, e) =>
        {
            if (SystemInformation.HighContrast) { e.DrawDefault = true; return; }
            using var surface = new SolidBrush(t.Panel);
            using var rule = new Pen(t.Border);
            e.Graphics.FillRectangle(surface, e.Bounds);
            e.Graphics.DrawLine(rule, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
            e.Graphics.DrawLine(rule, e.Bounds.Right - 1, e.Bounds.Top, e.Bounds.Right - 1, e.Bounds.Bottom);
            var text = Rectangle.Inflate(e.Bounds, -list.LogicalToDeviceUnits(6), 0);
            TextRenderer.DrawText(e.Graphics, e.Header?.Text, list.Font, text, t.Text, TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        };
        list.HandleCreated += (_, _) => ReportView.Scrollbars(list, look.Dark);
    }

    public void Apply(ListBox list)
    {
        var look = this;
        list.BackColor = Tokens.Raised;
        list.ForeColor = Tokens.Text;
        list.HandleCreated += (_, _) => ReportView.Scrollbars(list, look.Dark);
    }
}

/// <summary>The common frame of the module's dialogs: one column of rows and the buttons at the bottom right.</summary>
internal class ArchivistDialog : Form
{
    protected DialogTheme Look { get; }
    protected TableLayoutPanel Rows { get; } = new() { Dock = DockStyle.Fill, ColumnCount = 1, Margin = Padding.Empty, Padding = new(16, 14, 16, 12) };
    private readonly FlowLayoutPanel _buttons = new() { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, FlowDirection = FlowDirection.RightToLeft, Anchor = AnchorStyles.Right, Margin = new(0, 10, 0, 0), WrapContents = false };

    protected ArchivistDialog(string name, string title, DialogTheme look, Size client, bool sizable)
    {
        Look = look;
        SuspendLayout(); // until Ready: a layout before the controls are in place would use up the automatic scaling
        Name = name;
        Text = title;
        AutoScaleDimensions = new(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = new Font("Segoe UI", 10f);
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = sizable ? FormBorderStyle.Sizable : FormBorderStyle.FixedDialog;
        MaximizeBox = sizable;
        MinimizeBox = ShowInTaskbar = ShowIcon = false;
        ClientSize = client;
        BackColor = look.Tokens.Canvas;
        ForeColor = look.Tokens.Text;
        Rows.ColumnStyles.Add(new(SizeType.Percent, 100));
        Controls.Add(Rows);
    }

    /// <summary>The last step of every dialog's constructor.</summary>
    protected void Ready() => ResumeLayout(true);

    protected void Row(Control control, bool fill = false)
    {
        Rows.RowStyles.Add(fill ? new(SizeType.Percent, 100) : new(SizeType.AutoSize));
        Rows.Controls.Add(control, 0, Rows.RowCount++);
    }

    /// <param name="buttons">From the right: the default action first.</param>
    protected void Buttons(params FluentButton[] buttons)
    {
        foreach (var button in buttons)
        {
            button.Margin = new(8, 0, 0, 0);
            button.Height = 34;
            Look.Apply(button, Look.Tokens.Canvas);
            button.EnabledChanged += (_, _) => Look.Apply(button, Look.Tokens.Canvas);
            _buttons.Controls.Add(button);
        }
        // Tab goes from left to right, the flow is laid out from the right.
        for (int i = 0; i < buttons.Length; i++) buttons[i].TabIndex = buttons.Length - i;
        Row(_buttons);
    }

    protected Label Note(string text, bool muted = true) => new()
    {
        Text = text, AutoSize = true, UseMnemonic = false, ForeColor = muted ? Look.Tokens.Muted : Look.Tokens.Text, Margin = new(0, 0, 0, 6), Anchor = AnchorStyles.Left
    };

    protected FluentTextBox Box(string name, string accessibleName, string text) => new()
    {
        Name = name, AccessibleName = accessibleName, Text = text, Dock = DockStyle.Top, Margin = new(0, 0, 0, 2), Accent = Look.Accent, BackColor = Look.Tokens.Raised, ForeColor = Look.Tokens.Text
    };

    protected override void Dispose(bool disposing)
    {
        Font font = Font;
        base.Dispose(disposing);
        if (disposing) font.Dispose();
    }
}

/// <summary>Asks for the name of a new catalogue and says at once why a name cannot be used.</summary>
internal sealed class NameDialog : ArchivistDialog
{
    private readonly FluentTextBox _name;
    private readonly Label _problem;

    public NameDialog(DialogTheme look, string suggestion, Func<string, string?> problem) : base("ArchivistName", "Nový katalog", look, new(440, 168), sizable: false)
    {
        _name = Box("ArchivistNameBox", "Název katalogu", suggestion);
        _problem = Note("");
        _problem.ForeColor = look.Tokens.Error;
        _problem.MaximumSize = new(400, 0);
        var create = new FluentButton { Name = "ArchivistNameOk", Text = "Vytvořit", DialogResult = DialogResult.OK, Primary = true };
        var cancel = new FluentButton { Text = "Zrušit", DialogResult = DialogResult.Cancel };
        Row(Note("Název katalogu", muted: false));
        Row(_name);
        Row(_problem, fill: true);
        Buttons(create, cancel);
        AcceptButton = create; CancelButton = cancel;
        _name.TextChanged += (_, _) => Check();
        Shown += (_, _) => { _name.Focus(); _name.SelectAll(); };
        Check();
        Ready();

        void Check()
        {
            CatalogName = _name.Text;
            _problem.Text = problem(CatalogName) ?? "";
            create.Enabled = _problem.Text.Length == 0;
        }
    }

    public string CatalogName { get; private set; } = "";
}

/// <summary>The catalogues of this profile. Nothing else on the computer is searched.</summary>
internal sealed class OpenDialog : ArchivistDialog
{
    private readonly ListBox _names = new() { Name = "ArchivistCatalogs", AccessibleName = "Katalogy", Dock = DockStyle.Fill, BorderStyle = BorderStyle.None, IntegralHeight = false, DrawMode = DrawMode.OwnerDrawFixed, Margin = Padding.Empty };

    public OpenDialog(DialogTheme look, IReadOnlyList<string> names, string? current) : base("ArchivistOpen", "Otevřít katalog", look, new(440, 340), sizable: false)
    {
        _names.BackColor = look.Tokens.Panel;
        _names.ForeColor = look.Tokens.Text;
        _names.Items.AddRange([.. names]);
        _names.SelectedIndex = names.Count == 0 ? -1 : Math.Max(0, current == null ? 0 : names.ToList().IndexOf(current));
        _names.HandleCreated += (_, _) => { _names.ItemHeight = LogicalToDeviceUnits(34); ReportView.Scrollbars(_names, look.Dark); };
        _names.DrawItem += (_, e) =>
        {
            if (e.Index < 0) return;
            RowPaint.Draw(e, _names, look, (string)_names.Items[e.Index], e.Index >= 0 && (string)_names.Items[e.Index] == current ? "otevřený" : null);
        };
        var open = new FluentButton { Name = "ArchivistOpenOk", Text = "Otevřít", DialogResult = DialogResult.OK, Primary = true, Enabled = names.Count > 0 };
        var cancel = new FluentButton { Text = "Zrušit", DialogResult = DialogResult.Cancel };
        Row(Note("Katalogy v tomto profilu RadimNexusu"));
        Row(_names, fill: true);
        Buttons(open, cancel);
        AcceptButton = open; CancelButton = cancel;
        CatalogName = _names.SelectedItem as string;
        _names.SelectedIndexChanged += (_, _) => CatalogName = _names.SelectedItem as string;
        _names.DoubleClick += (_, _) => { if (_names.SelectedIndex >= 0) DialogResult = DialogResult.OK; };
        Shown += (_, _) => _names.Focus();
        Ready();
    }

    public string? CatalogName { get; private set; }
}

/// <summary>An unfinished draft is in the way of something else: Yes saves it, No throws it away, Cancel stays with it.</summary>
internal sealed class UnsavedDialog : ArchivistDialog
{
    public UnsavedDialog(DialogTheme look, string record) : base("ArchivistUnsaved", "Neuložené změny", look, new(470, 168), sizable: false)
    {
        var text = Note($"{record} má neuložené změny. Co s nimi?", muted: false);
        text.MaximumSize = new(430, 0);
        text.Name = "ArchivistUnsavedText";
        var save = new FluentButton { Name = "ArchivistUnsavedSave", Text = "Uložit", DialogResult = DialogResult.Yes, Primary = true };
        var discard = new FluentButton { Name = "ArchivistUnsavedDiscard", Text = "Zahodit", DialogResult = DialogResult.No };
        var stay = new FluentButton { Name = "ArchivistUnsavedStay", Text = "Zůstat", DialogResult = DialogResult.Cancel };
        Row(text, fill: true);
        Buttons(save, discard, stay);
        AcceptButton = save; CancelButton = stay;
        Shown += (_, _) => save.Focus();
        Ready();
    }
}

/// <summary>Names the one record and everything that its deletion changes. The safe answer is the default one.</summary>
internal sealed class DeleteDialog : ArchivistDialog
{
    public DeleteDialog(DialogTheme look, string title, string id, DeletionImpact impact) : base("ArchivistDelete", "Smazat záznam", look, new(520, 330), sizable: false)
    {
        Label Line(string name, string text, bool muted = false) { var line = Note(text, muted); line.Name = name; line.MaximumSize = new(480, 0); return line; }
        static string Names(IReadOnlyList<string> names) => string.Join(", ", names.Take(5).Select(n => $"„{CatalogText.OneLine(n, 60)}“")) + (names.Count > 5 ? $" a dalších {names.Count - 5}" : "");
        var heading = Line("ArchivistDeleteRecord", $"{CatalogText.OneLine(title, 120)}\nID {CatalogText.OneLine(id, 60)}");
        heading.Font = _bold;
        heading.Margin = new(0, 0, 0, 10);
        Row(heading);
        Row(Line("ArchivistDeleteCollections", impact.Collections.Count == 0 ? "V žádné sbírce není potvrzeným členem." : $"Zmizí z {CatalogText.Count(impact.Collections.Count, "kolekce", "kolekcí", "kolekcí")}: {Names(impact.Collections)}."));
        if (impact.Covers.Count > 0) Row(Line("ArchivistDeleteCovers", $"Bez titulního záznamu zůstane: {Names(impact.Covers)}."));
        if (impact.Undecided > 0) Row(Line("ArchivistDeleteConflicts", $"Týká se ho {CatalogText.Count(impact.Undecided, "nerozhodnutý konflikt", "nerozhodnuté konflikty", "nerozhodnutých konfliktů")} z importu. Nejisté vazby se nezmění, konflikt si jen poznamená, že tento záznam už není."));
        Row(Line("ArchivistDeleteFiles", "Soubory obrázků ani uložený zdroj importu se nemažou. Smazání záznamu nejde vzít zpět.", muted: true), fill: true);
        var delete = new FluentButton { Name = "ArchivistDeleteOk", Text = "Smazat záznam", Width = 130, DialogResult = DialogResult.OK };
        var cancel = new FluentButton { Name = "ArchivistDeleteCancel", Text = "Zrušit", DialogResult = DialogResult.Cancel };
        Buttons(cancel, delete);
        AcceptButton = CancelButton = cancel;
        Shown += (_, _) => cancel.Focus();
        Ready();
    }

    private readonly Font _bold = new("Segoe UI", 11f, FontStyle.Bold);
    protected override void Dispose(bool disposing) { base.Dispose(disposing); if (disposing) _bold.Dispose(); }
}

/// <summary>Rows of the module's lists: the selection is a raised surface with a mark, never a colour alone.</summary>
internal static class RowPaint
{
    /// <param name="second">A second line when the row is high enough, otherwise a note at the right end.</param>
    public static void Draw(DrawItemEventArgs e, ListBox list, DialogTheme look, string first, string? second, Font? bold = null)
    {
        int Px(int logical) => list.LogicalToDeviceUnits(logical);
        var tokens = look.Tokens;
        bool selected = (e.State & DrawItemState.Selected) != 0, contrast = SystemInformation.HighContrast;
        Color back = contrast ? selected ? SystemColors.Highlight : SystemColors.Window : selected ? tokens.Raised : list.BackColor;
        Color text = contrast ? selected ? SystemColors.HighlightText : SystemColors.WindowText : tokens.Text, muted = contrast ? text : tokens.Muted;
        using (var fill = new SolidBrush(back)) e.Graphics.FillRectangle(fill, e.Bounds);
        if (selected && !contrast)
            using (var mark = new SolidBrush(look.Accent)) e.Graphics.FillRectangle(mark, e.Bounds.X, e.Bounds.Y + Px(7), Px(3), e.Bounds.Height - Px(14));
        const TextFormatFlags flags = TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter;
        var box = new Rectangle(e.Bounds.X + Px(12), e.Bounds.Y, Math.Max(1, e.Bounds.Width - Px(18)), e.Bounds.Height);
        if (bold != null)
        {
            int top = Px(5), half = (box.Height - 2 * top) / 2;
            TextRenderer.DrawText(e.Graphics, first, bold, new Rectangle(box.X, box.Y + top, box.Width, half), text, flags);
            TextRenderer.DrawText(e.Graphics, second, list.Font, new Rectangle(box.X, box.Y + top + half, box.Width, half), muted, flags);
        }
        else
        {
            if (second != null)
            {
                int width = TextRenderer.MeasureText(second, list.Font).Width;
                TextRenderer.DrawText(e.Graphics, second, list.Font, new Rectangle(box.Right - width, box.Y, width, box.Height), muted, flags | TextFormatFlags.Right);
                box.Width = Math.Max(1, box.Width - width - Px(8));
            }
            TextRenderer.DrawText(e.Graphics, first, list.Font, box, text, flags);
        }
        if ((e.State & DrawItemState.Focus) != 0 && (e.State & DrawItemState.NoFocusRect) == 0) ControlPaint.DrawFocusRectangle(e.Graphics, e.Bounds, text, back);
    }
}
