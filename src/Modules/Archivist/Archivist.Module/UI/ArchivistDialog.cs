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
        button.ForeColor = button.Primary && button.Enabled ? OnAccent : Tokens.Text;
        button.Invalidate();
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
