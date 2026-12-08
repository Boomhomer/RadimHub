using RadimHub.Contracts;
using RadimHub.Controls;
using RadimHub.FileNaming;
using RadimHub.VisualIdentity;

namespace RadimHub.Modules.ImageConverter;

/// <summary>
/// Rename without conversion (IC-E3, RH-025, RH-042 for the rename): the rule on the left, the complete plan of every file
/// on the right, recomputed after each change of the rule. Renaming plans again from the disk and refuses a plan that is no
/// longer the shown one; only then it asks for confirmation. After the run the dialog shows the actual result of every file
/// and the rule is locked (applying it again would rename the new names).
/// </summary>
internal sealed class PrismRenameDialog : Form
{
    private static readonly string[] RenameVariables = ["{Name}", "{Extension}", "{Counter}", "{Date}"];
    private readonly IReadOnlyList<string> _all, _selected;
    private readonly DateOnly _date = DateOnly.FromDateTime(DateTime.Now);
    private readonly Action<IReadOnlyList<RenameEntry>> _applied;
    private readonly ComboBox _scope = Choice("RenameScope");
    private readonly FluentTextBox _template = new() { Name = "RenameTemplate", Text = FileNameTemplate.Default, PlaceholderText = FileNameTemplate.Default };
    private readonly ComboBox _variable = Choice("RenameVariable", ["Vložit proměnnou…", .. FileNameTemplate.Variables.Where(v => RenameVariables.Contains(v.Token))
        .Select(v => $"{v.Token} – {v.Description}")]);
    private readonly FluentTextBox _prefix = new() { Name = "RenamePrefix" };
    private readonly FluentTextBox _suffix = new() { Name = "RenameSuffix" };
    private readonly FluentTextBox _find = new() { Name = "RenameFind" };
    private readonly FluentTextBox _replace = new() { Name = "RenameReplace" };
    private readonly FluentCheckBox _matchCase = new() { Name = "RenameMatchCase", Text = "Rozlišovat velikost písmen při hledání", AutoSize = true };
    private readonly ComboBox _case = Choice("RenameCase", ["Zachovat", "malá písmena", "VELKÁ PÍSMENA"]);
    private readonly NumericUpDown _counterStart = Number("RenameCounterStart", 0, 1_000_000, 1);
    private readonly NumericUpDown _counterDigits = Number("RenameCounterDigits", 1, FileNameTemplate.MaxDigits, 3);
    private readonly Label _problem = new() { Name = "RenameProblem", AutoSize = true, UseMnemonic = false, Visible = false };
    private readonly ConverterFileList _list;
    private readonly Label _summary = new() { Name = "RenameSummary", AutoSize = true, UseMnemonic = false, Margin = new(0, 8, 0, 4) };
    private readonly FluentButton _execute = Button("RenameExecute", "Přejmenovat", primary: true);
    private readonly FluentButton _close = Button("RenameClose", "Zavřít");
    private readonly System.Windows.Forms.Timer _debounce = new() { Interval = 250 };
    private readonly Dictionary<Control, Label> _captions = [];
    private readonly FlowLayoutPanel _rule;
    private RenamePlan? _plan;
    private IReadOnlyList<RenameEntry>? _results;
    private CancellationTokenSource? _running;

    /// <summary>The confirmation before renaming; tests replace it.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Func<IWin32Window, string, bool> Confirm { get; set; } = (owner, text) =>
        MessageBox.Show(owner, text, "Přejmenovat soubory", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes;

    internal PrismRenameDialog(IReadOnlyList<string> all, IReadOnlyList<string> selected, bool dark, Font font, Color background,
        Action<IReadOnlyList<RenameEntry>> applied)
    {
        _all = all; _selected = selected; _applied = applied;
        var tokens = ControlTokens.For(dark);
        var colors = ThemeColors.For(dark ? HubTheme.Dark : HubTheme.Light);
        var accent = ModuleIdentity.For("ImageConverter").AccentFor(dark);
        Name = "PrismRename"; Text = "Přejmenovat soubory bez konverze";
        ShowInTaskbar = false; StartPosition = FormStartPosition.CenterParent; MinimizeBox = false;
        FormBorderStyle = FormBorderStyle.Sizable; AutoScaleDimensions = new(96, 96); AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new(1000, 620); MinimumSize = new(760, 480); Padding = new(16); Font = font; BackColor = background; ForeColor = colors.Text;

        _list = new ConverterFileList
        {
            Name = "RenamePlan", AccessibleName = "Plán přejmenování", Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true,
            MultiSelect = false, HideSelection = false, VirtualMode = true, OwnerDraw = true, BorderStyle = BorderStyle.None,
            HeaderStyle = ColumnHeaderStyle.Nonclickable, Margin = new(12, 0, 0, 0), BackColor = tokens.Panel, ForeColor = colors.Text
        };
        foreach (string column in new[] { "Původní název", "Nový název", "Stav", "Poznámka" }) _list.Columns.Add(column);
        _list.RetrieveVirtualItem += (_, e) => e.Item = Row(e.ItemIndex);
        _list.ClientSizeChanged += (_, _) => FitColumns();
        _list.ApplyPalette(tokens, accent, dark);

        _rule = new FlowLayoutPanel
        {
            Name = "RenameRule", Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true,
            Padding = new(0, 0, 8, 0), Margin = Padding.Empty
        };
        var intro = new Label
        {
            AutoSize = true, UseMnemonic = false, MaximumSize = new(300, 0), Margin = new(0, 0, 0, 6),
            Text = "Mění jen názvy originálů na disku. Obsah, formát ani přípona se nemění a nic se nekonvertuje. Existující soubor se nikdy nepřepíše."
        };
        _rule.Controls.Add(intro);
        Field("Soubory", _scope); Field("Šablona názvu (bez přípony)", _template); Field("Proměnné", _variable);
        Field("Předpona", _prefix); Field("Přípona názvu (před příponou souboru)", _suffix);
        Field("Nahradit text", _find); Field("Nahradit čím", _replace); _rule.Controls.Add(_matchCase);
        Field("Velikost písmen", _case);
        Field("Počáteční pořadové číslo", _counterStart); Field("Počet číslic pořadového čísla", _counterDigits);
        _problem.MaximumSize = new(300, 0); _rule.Controls.Add(_problem);

        var note = new Label
        {
            Name = "RenameNote", AutoSize = true, UseMnemonic = false, MaximumSize = new(940, 0), Margin = new(0, 0, 0, 6),
            Text = "Přejmenování více souborů není atomické: když některý soubor selže, ostatní zůstanou přejmenované a u každého " +
                "uvidíte skutečný stav. Výměny názvů (A↔B) proběhnou přes dočasný název ve stejné složce."
        };
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, WrapContents = false, Margin = Padding.Empty };
        buttons.Controls.AddRange([_close, _execute]);
        _execute.ForeColor = SystemInformation.HighContrast ? SystemColors.ControlText : dark ? Color.Black : Color.White;

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 4, Margin = Padding.Empty };
        layout.ColumnStyles.Add(new(SizeType.Absolute, 320)); layout.ColumnStyles.Add(new(SizeType.Percent, 100));
        layout.RowStyles.Add(new(SizeType.Percent, 100)); layout.RowStyles.Add(new(SizeType.AutoSize));
        layout.RowStyles.Add(new(SizeType.AutoSize)); layout.RowStyles.Add(new(SizeType.AutoSize));
        layout.Controls.Add(_rule, 0, 0); layout.Controls.Add(_list, 1, 0);
        layout.Controls.Add(_summary, 0, 1); layout.SetColumnSpan(_summary, 2);
        layout.Controls.Add(note, 0, 2); layout.SetColumnSpan(note, 2);
        layout.Controls.Add(buttons, 0, 3); layout.SetColumnSpan(buttons, 2);
        Controls.Add(layout);
        CancelButton = _close;
        foreach (IAccentControl control in new IAccentControl[] { (FluentComboBox)_scope, _template, (FluentComboBox)_variable, _prefix, _suffix, _find, _replace, _matchCase, (FluentComboBox)_case, _execute, _close })
            control.Accent = accent;
        foreach (Control control in _rule.Controls) { control.ForeColor = colors.Text; if (control is TextBoxBase or ComboBox or NumericUpDown) control.BackColor = tokens.Panel; }

        if (selected.Count > 0 && selected.Count < all.Count) _scope.Items.Add($"Vybrané obrázky ({selected.Count:N0})");
        _scope.Items.Add($"Všechny obrázky v seznamu ({all.Count:N0})");
        _scope.SelectedIndex = 0;

        foreach (var text in new[] { _template, _prefix, _suffix, _find, _replace }) text.TextChanged += (_, _) => Changed();
        foreach (var combo in new[] { _scope, _case }) combo.SelectedIndexChanged += (_, _) => Changed();
        foreach (var number in new[] { _counterStart, _counterDigits }) number.ValueChanged += (_, _) => Changed();
        _matchCase.CheckedChanged += (_, _) => Changed();
        _variable.SelectedIndexChanged += (_, _) => InsertVariable();
        _debounce.Tick += (_, _) => { _debounce.Stop(); Replan(); };
        _execute.Click += async (_, _) => await ExecuteAsync();
        _close.Click += (_, _) => { if (_running is { } running) running.Cancel(); else Close(); };
        FormClosing += (_, e) => { if (_running is not null) { e.Cancel = true; _running.Cancel(); } };
        Shown += (_, _) => { FitColumns(); _template.Focus(); _template.SelectAll(); };
        Replan();
    }

    /// <summary>The files of the chosen scope in the order of the list.</summary>
    internal IReadOnlyList<string> Scope => _scope.Items.Count > 1 && _scope.SelectedIndex == 0 ? _selected : _all;
    internal RenamePlan? Plan => _plan;
    internal IReadOnlyList<RenameEntry>? Results => _results;
    internal Task? Running { get; private set; }

    internal FileRenameRule Rule => new()
    {
        Template = _template.Text.Length == 0 ? FileNameTemplate.Default : _template.Text, Prefix = _prefix.Text, Suffix = _suffix.Text,
        Find = _find.Text, Replace = _replace.Text, MatchCase = _matchCase.Checked, Case = (FileNameCase)Math.Max(0, _case.SelectedIndex),
        CounterStart = (int)_counterStart.Value, CounterDigits = (int)_counterDigits.Value
    };

    /// <summary>Recomputes the plan now (the dialog does so 250 ms after the last change).</summary>
    internal void Replan()
    {
        if (_results is not null || _running is not null) return;
        var rule = Rule;
        _plan = PrismRenamer.Plan(Scope, rule, _date);
        FileNameTemplate.TryParse(rule.Template, out var template, out _);
        bool counter = template is { UsesCounter: true };
        foreach (var field in new Control[] { _counterStart, _counterDigits }) { field.Visible = counter; _captions[field].Visible = counter; }
        string? problem = rule.Problem();
        _problem.Text = problem is null ? "" : "Pravidlo nelze použít: " + problem;
        _problem.Visible = problem is not null;
        _template.InvalidInput = problem is not null;
        ShowRows(_plan.Entries);
        _summary.Text = $"Přejmenuje se {_plan.Ready:N0} · beze změny {_plan.Unchanged:N0} · nelze {_plan.Blocked:N0}" +
            (_plan.Blocked > 0 ? " – důvod je u každého souboru." : ".");
        _execute.Text = _plan.Ready > 0 ? $"Přejmenovat ({_plan.Ready:N0})" : "Přejmenovat";
        _execute.Enabled = _plan.Ready > 0;
    }

    private void Changed()
    {
        if (_results is not null || _running is not null) return;
        _execute.Enabled = false;
        _debounce.Stop(); _debounce.Start();
    }

    private void InsertVariable()
    {
        if (_variable.SelectedIndex <= 0) return;
        string token = _variable.Text.Split(' ')[0];
        _variable.SelectedIndex = 0;
        int at = Math.Clamp(_template.SelectionStart, 0, _template.TextLength);
        _template.SelectedText = "";
        _template.Text = _template.Text.Insert(at, token);
        _template.SelectionStart = at + token.Length;
        _template.Focus();
    }

    /// <summary>Plans again from the disk, refuses a plan that changed since it was shown, confirms and renames.</summary>
    internal async Task ExecuteAsync()
    {
        if (_running is not null || _results is not null || _plan is null) return;
        _debounce.Stop();
        var shown = _plan;
        Replan();
        if (!_plan.SameAs(shown) || _plan.Ready == 0)
        {
            _summary.Text = "Plán se mezitím změnil (soubory na disku nebo pravidlo). Zkontrolujte nový plán a potvrďte znovu.";
            return;
        }
        var plan = _plan;
        if (!Confirm(this, $"Přejmenovat {plan.Ready:N0} souborů na disku? Obsah se nemění. Akce se nevrací jedním krokem a není atomická."))
            return;
        _running = new();
        SetLocked(true);
        _close.Text = "Zastavit";
        _summary.Text = $"Přejmenovávám… 0 z {plan.Ready:N0}";
        var progress = new Progress<int>(done => { if (_running is not null) _summary.Text = $"Přejmenovávám… {done:N0} z {plan.Ready:N0}"; });
        var token = _running.Token;
        IReadOnlyList<RenameEntry> results;
        try
        {
            var work = Task.Run(() => PrismRenamer.Execute(plan, token, done => ((IProgress<int>)progress).Report(done)));
            Running = work;
            results = await work;
        }
        finally { _running.Dispose(); _running = null; Running = null; }
        _results = results;
        _close.Text = "Zavřít";
        ShowRows(results);
        int renamed = results.Count(r => r.State == RenameState.Renamed), failed = results.Count(r => r.State == RenameState.Failed),
            skipped = results.Count(r => r.State == RenameState.Skipped);
        _summary.Text = $"Přejmenováno {renamed:N0} · přeskočeno {skipped:N0} · chyby {failed:N0}" +
            (failed + skipped > 0 ? ". Stav každého souboru odpovídá disku; pravidlo se znovu nepoužije." : ".");
        _execute.Enabled = false;
        _applied(results);
    }

    private void SetLocked(bool locked)
    {
        foreach (Control control in _rule.Controls) if (control is not Label) control.Enabled = !locked;
        _execute.Enabled = !locked;
    }

    private IReadOnlyList<RenameEntry> _rows = [];
    private void ShowRows(IReadOnlyList<RenameEntry> rows)
    {
        _rows = rows;
        _list.VirtualListSize = 0;
        _list.VirtualListSize = rows.Count;
        _list.Invalidate();
        if (_results is not null) SetLocked(true);
    }

    private ListViewItem Row(int index)
    {
        if (index < 0 || index >= _rows.Count) return new ListViewItem("");
        var entry = _rows[index];
        string state = entry.State switch
        {
            RenameState.Unchanged => "Beze změny", RenameState.Ready => "Přejmenuje se", RenameState.Blocked => "Nelze",
            RenameState.Renamed => "Přejmenováno", RenameState.Skipped => "Přeskočeno", _ => "Chyba"
        };
        string target = entry.State is RenameState.Blocked && entry.Target == entry.Source ? "" : Path.GetFileName(entry.Target);
        if (entry.Actual is { } actual && actual != entry.Target) target = Path.GetFileName(actual) + " (skutečný)";
        // The folder is in the tooltip: every file stays in its folder.
        return new ListViewItem([Path.GetFileName(entry.Source), target, state, entry.Message])
        {
            ToolTipText = entry.Source + Environment.NewLine + "→ " + entry.Target + (entry.Message.Length > 0 ? Environment.NewLine + entry.Message : "")
        };
    }

    private void FitColumns()
    {
        if (_list.Columns.Count < 4) return;
        // Every column stays visible in the smallest window; the names give way first, the reason takes the rest.
        int state = _list.LogicalToDeviceUnits(96), available = Math.Max(0, _list.ClientSize.Width - state - 1);
        int name = Math.Clamp((int)(available * 0.28), _list.LogicalToDeviceUnits(80), _list.LogicalToDeviceUnits(170));
        _list.Columns[0].Width = name; _list.Columns[1].Width = name; _list.Columns[2].Width = state;
        // Sent again even when unchanged: the list updates a stale horizontal scroll range only on a width message.
        int last = Math.Max(_list.LogicalToDeviceUnits(80), available - 2 * name);
        _list.Columns[3].Width = last + 1; _list.Columns[3].Width = last;
    }

    private void Field(string caption, Control control)
    {
        var label = new Label { Text = caption, AutoSize = true, UseMnemonic = false, Margin = new(0, 8, 0, 4) };
        control.AccessibleName = caption; control.Width = 292; control.Margin = new(0, 0, 0, 4);
        _captions[control] = label;
        _rule.Controls.Add(label); _rule.Controls.Add(control);
    }

    private static ComboBox Choice(string name, params string[] entries)
    {
        var result = new FluentComboBox { Name = name, DropDownStyle = ComboBoxStyle.DropDownList, IntegralHeight = true };
        result.Items.AddRange(entries); if (entries.Length > 0) result.SelectedIndex = 0; return result;
    }

    private static NumericUpDown Number(string name, int min, int max, int value) => new()
    { Name = name, Minimum = min, Maximum = max, Value = value, BorderStyle = BorderStyle.FixedSingle, ThousandsSeparator = true };

    private static FluentButton Button(string name, string text, bool primary = false) => new()
    {
        Name = name, Text = text, AccessibleName = text, Primary = primary, AutoSize = true, Padding = new(5, 3, 5, 3), Margin = new(8, 0, 0, 0)
    };

    protected override void Dispose(bool disposing)
    {
        if (disposing) { _debounce.Dispose(); _running?.Dispose(); }
        base.Dispose(disposing);
    }
}
