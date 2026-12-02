using RadimHub.Controls;
using RadimHub.Modules.Kalendar.Data;

namespace RadimHub.Modules.Kalendar.UI;

internal enum EditorMode { New, Edit }

/// <summary>
/// Jediný sdílený editor poznámky vložený přímo do řádku dne. Enter odešle, Esc zruší.
/// Přesun mezi textem, druhem a daty zápis neukončí; ukončení řídí pracovní plocha.
/// </summary>
internal sealed class NoteEditor : UserControl
{
    private static readonly NoteKind[] Kinds = [NoteKind.Volno, NoteKind.HomeOffice, NoteKind.Lekar, NoteKind.Jine];
    private bool _settingKind;

    public NoteEditor()
    {
        Name = "NoteEditor";
        AccessibleName = "Zápis poznámky";
        AccessibleRole = AccessibleRole.Grouping;
        Margin = Padding.Empty;
        TextField = new FluentTextBox
        {
            Name = "NoteText", AccessibleName = "Text poznámky", MaxLength = CalendarNote.MaxTextLength,
            PlaceholderText = "Napište poznámku a stiskněte Enter", TabIndex = 0,
        };
        KindField = new FluentComboBox
        {
            Name = "NoteKind", AccessibleName = "Druh poznámky", DropDownStyle = ComboBoxStyle.DropDownList, TabIndex = 1,
        };
        foreach (NoteKind kind in Kinds) KindField.Items.Add(NoteRules.Label(kind));
        FromField = new FluentTextBox { Name = "NoteFrom", AccessibleName = "Datum od", PlaceholderText = "od", TabIndex = 2 };
        ToField = new FluentTextBox { Name = "NoteTo", AccessibleName = "Datum do, volitelné", PlaceholderText = "do (volitelné)", TabIndex = 3 };
        Controls.AddRange([TextField, KindField, FromField, ToField]);
        TextField.TextChanged += (_, _) => DetectKind();
        KindField.SelectionChangeCommitted += (_, _) => KindManual = true;
        foreach (FluentTextBox box in new[] { TextField, FromField, ToField }) box.TextChanged += (_, _) => box.InvalidInput = false;
        Kind = NoteKind.Jine;
    }

    public FluentTextBox TextField { get; }
    public FluentComboBox KindField { get; }
    public FluentTextBox FromField { get; }
    public FluentTextBox ToField { get; }

    public EditorMode Mode { get; private set; }
    /// <summary>Den, ve kterém je editor zobrazený (u úpravy vícedenní poznámky den, kde byla otevřena).</summary>
    public DateOnly HostDay { get; private set; }
    public Guid? NoteId { get; private set; }
    public bool Active { get; private set; }
    /// <summary>Druh zvolený ručně se už automaticky nemění.</summary>
    public bool KindManual { get; private set; }

    public event EventHandler? Submit;
    public event EventHandler? Cancel;

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public NoteKind Kind
    {
        get => KindField.SelectedIndex >= 0 ? Kinds[KindField.SelectedIndex] : NoteKind.Jine;
        set { _settingKind = true; KindField.SelectedIndex = Array.IndexOf(Kinds, value); _settingKind = false; }
    }

    public string Draft => TextField.Text;

    public void BeginNew(DateOnly day)
    {
        Mode = EditorMode.New; HostDay = day; NoteId = null; KindManual = false; Active = true;
        TextField.Text = ""; Kind = NoteKind.Jine;
        FromField.Text = DateText.Full(day); ToField.Text = "";
        FromField.Visible = false;
        ClearInvalid();
        PerformLayout();
    }

    public void BeginEdit(CalendarNote note, DateOnly hostDay)
    {
        Mode = EditorMode.Edit; HostDay = hostDay; NoteId = note.Id; KindManual = true; Active = true;
        TextField.Text = note.Text; Kind = note.Kind;
        FromField.Text = DateText.Full(note.From);
        ToField.Text = note.IsMultiDay ? DateText.Full(note.To) : "";
        FromField.Visible = true;
        ClearInvalid();
        PerformLayout();
    }

    /// <summary>Připraví další zápis do stejného dne po uložení Enterem.</summary>
    public void Continue() => BeginNew(HostDay);

    public void End() { Active = false; NoteId = null; }

    public void FocusText()
    {
        TextField.Focus();
        TextField.SelectionStart = TextField.TextLength;
    }

    public bool ContainsFocusedControl => ContainsFocus;

    public void ClearInvalid()
    {
        TextField.InvalidInput = false; FromField.InvalidInput = false; ToField.InvalidInput = false;
    }

    private void DetectKind()
    {
        if (_settingKind || !Active || Mode != EditorMode.New || KindManual) return;
        Kind = KindDetector.Detect(TextField.Text) ?? NoteKind.Jine;
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Enter && !KindField.DroppedDown) { Submit?.Invoke(this, EventArgs.Empty); return true; }
        if (keyData == Keys.Escape && !KindField.DroppedDown) { Cancel?.Invoke(this, EventArgs.Empty); return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    /// <summary>Výška editoru pro danou šířku; v úzkém řádku se pole zalomí pod text.</summary>
    public int HeightFor(int width) => LogicalToDeviceUnits(ControlTokens.Height) * (Wraps(width) ? 2 : 1) + (Wraps(width) ? LogicalToDeviceUnits(6) : 0);

    private bool Wraps(int width) => width < LogicalToDeviceUnits(FromField.Visible ? 640 : 520);

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        int h = LogicalToDeviceUnits(ControlTokens.Height), gap = LogicalToDeviceUnits(8);
        int kind = LogicalToDeviceUnits(138), date = LogicalToDeviceUnits(FromField.Visible ? 112 : 132);
        int side = kind + gap + (FromField.Visible ? date + gap : 0) + date;
        if (!Wraps(Width))
        {
            TextField.SetBounds(0, 0, Math.Max(40, Width - side - gap), h);
            int x = TextField.Right + gap;
            Place(x, 0, kind, date, h, gap);
        }
        else
        {
            TextField.SetBounds(0, 0, Width, h);
            int count = FromField.Visible ? 2 : 1;
            if (kind + count * (date + gap) > Width)
            {
                // Velmi úzký řádek: druh a data se rovnoměrně zúží, aby nic nepřesahovalo.
                kind = Math.Max(LogicalToDeviceUnits(96), (Width - count * gap) * 38 / 100);
                date = Math.Max(LogicalToDeviceUnits(72), (Width - kind - count * gap) / count);
            }
            Place(0, h + LogicalToDeviceUnits(6), kind, date, h, gap);
        }
    }

    private void Place(int x, int y, int kind, int date, int h, int gap)
    {
        KindField.SetBounds(x, y + (h - KindField.Height) / 2, kind, KindField.Height);
        x += kind + gap;
        if (FromField.Visible) { FromField.SetBounds(x, y, date, h); x += date + gap; }
        ToField.SetBounds(x, y, date, h);
    }

    public void ApplyTheme(ControlTokens tokens, bool dark)
    {
        BackColor = tokens.Panel;
        foreach (Control field in Controls)
        {
            field.BackColor = tokens.Panel;
            field.ForeColor = tokens.Text;
            if (field is IAccentControl accent) accent.Accent = KalendarPalette.Accent(dark);
            field.Invalidate();
        }
    }
}
