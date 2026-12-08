using RadimHub.Contracts;
using RadimHub.Controls;
using RadimHub.ImageProcessing;
using RadimHub.VisualIdentity;

namespace RadimHub.Modules.ImageConverter;

/// <summary>
/// IC-E4 (RH-042): the plan of a batch for the current disk, from the planning of the engine without converting, writing or
/// reserving anything. It shows for every image its planned output, the predicted size, the collision and how the policy
/// resolves it, and what fails already now. "Spustit konverzi" starts the batch, which plans again; the plan authorizes
/// nothing.
/// </summary>
internal sealed class PrismPlanDialog : Form
{
    private readonly ImageBatchPreview _preview;
    private readonly ConverterFileList _list;
    private readonly FluentButton _start = Button("PlanStartBatch", "Spustit konverzi", primary: true);
    private readonly FluentButton _close = Button("PlanClose", "Zavřít");

    internal PrismPlanDialog(ImageBatchPreview preview, ImageBatchSettings settings, bool dark, Font font, Color background)
    {
        _preview = preview;
        var tokens = ControlTokens.For(dark);
        var colors = ThemeColors.For(dark ? HubTheme.Dark : HubTheme.Light);
        var accent = ModuleIdentity.For("ImageConverter").AccentFor(dark);
        Name = "PrismBatchPlan"; Text = "Plán dávky – kontrola bez zápisu";
        ShowInTaskbar = false; StartPosition = FormStartPosition.CenterParent; MinimizeBox = false;
        FormBorderStyle = FormBorderStyle.Sizable; AutoScaleDimensions = new(96, 96); AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new(1040, 600); MinimumSize = new(720, 420); Padding = new(16); Font = font; BackColor = background; ForeColor = colors.Text;

        var header = new Label
        {
            Name = "PlanSettings", AutoSize = true, UseMnemonic = false, MaximumSize = new(1000, 0), Margin = new(0, 0, 0, 6),
            Text = $"Formát {ImageFormats.Label(settings.Conversion.Format)} · {Destination(settings)} · při shodě názvů: {Policy(preview.Policy)}" +
                (settings.Naming is { } naming ? $" · šablona názvu {naming.Template}" : "")
        };
        _list = new ConverterFileList
        {
            Name = "PlanItems", AccessibleName = "Plán dávky", Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true,
            MultiSelect = false, HideSelection = false, VirtualMode = true, VirtualListSize = preview.Items.Length, OwnerDraw = true,
            BorderStyle = BorderStyle.None, HeaderStyle = ColumnHeaderStyle.Nonclickable, Margin = new(0, 4, 0, 8), ShowItemToolTips = true,
            BackColor = tokens.Panel, ForeColor = colors.Text
        };
        foreach (string column in new[] { "Obrázek", "Výsledek", "Rozměry", "Poznámka", "Plánovaný název" }) _list.Columns.Add(column);
        _list.RetrieveVirtualItem += (_, e) => e.Item = Row(_preview.Items[e.ItemIndex]);
        _list.ClientSizeChanged += (_, _) => FitColumns();
        _list.ApplyPalette(tokens, accent, dark);
        var summary = new Label { Name = "PlanSummary", AutoSize = true, UseMnemonic = false, MaximumSize = new(1000, 0), Margin = new(0, 0, 0, 4), Text = Summary(preview) };
        var note = new Label
        {
            Name = "PlanNote", AutoSize = true, UseMnemonic = false, MaximumSize = new(1000, 0), Margin = new(0, 0, 0, 6),
            Text = "Kontrola nic nezapisuje, nevytváří složky ani nerezervuje názvy. Konverze plán znovu ověří podle disku v okamžiku " +
                "spuštění; soubor vzniklý mezitím se bez rozhodnutí nepřepíše."
        };
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, WrapContents = false, Margin = Padding.Empty };
        buttons.Controls.AddRange([_close, _start]);
        _start.ForeColor = SystemInformation.HighContrast ? SystemColors.ControlText : dark ? Color.Black : Color.White;
        _start.Enabled = preview.Error is null && preview.Items.Any(i => i.Outcome is not (BatchPreviewOutcome.Skip or BatchPreviewOutcome.Fail));
        _start.DialogResult = DialogResult.OK; _close.DialogResult = DialogResult.Cancel;
        foreach (IAccentControl control in new IAccentControl[] { _start, _close }) control.Accent = accent;

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5, Margin = Padding.Empty };
        // One column of the dialog width: an auto-sized column would grow to the longest text and push the buttons out.
        layout.ColumnStyles.Add(new(SizeType.Percent, 100));
        layout.RowStyles.Add(new(SizeType.AutoSize)); layout.RowStyles.Add(new(SizeType.Percent, 100));
        layout.RowStyles.Add(new(SizeType.AutoSize)); layout.RowStyles.Add(new(SizeType.AutoSize)); layout.RowStyles.Add(new(SizeType.AutoSize));
        layout.Controls.Add(header, 0, 0); layout.Controls.Add(_list, 0, 1); layout.Controls.Add(summary, 0, 2);
        layout.Controls.Add(note, 0, 3); layout.Controls.Add(buttons, 0, 4);
        Controls.Add(layout);
        AcceptButton = _start; CancelButton = _close;
        foreach (var label in new[] { header, summary, note }) label.ForeColor = colors.Text;
        void Wrap()
        {
            foreach (var label in new[] { header, summary, note }) label.MaximumSize = new(Math.Max(100, layout.ClientSize.Width - 4), 0);
        }
        layout.SizeChanged += (_, _) => { Wrap(); FitColumns(); };
        Shown += (_, _) => { Wrap(); FitColumns(); };
    }

    internal ImageBatchPreview Preview => _preview;

    internal static string Summary(ImageBatchPreview preview)
    {
        if (preview.Error is { } error) return "Dávku nelze naplánovat: " + error.Message + (error.Detail is { Length: > 0 } detail ? " (" + detail + ")" : "");
        int convert = preview.Count(BatchPreviewOutcome.Convert), number = preview.Count(BatchPreviewOutcome.Number),
            overwrite = preview.Count(BatchPreviewOutcome.Overwrite), ask = preview.Count(BatchPreviewOutcome.Ask);
        return $"Převede se {convert + number + overwrite:N0}" + (number > 0 ? $" (pod novým číslem {number:N0})" : "") +
            (overwrite > 0 ? $" · přepíše existující {overwrite:N0}" : "") + (ask > 0 ? $" · dotaz před konverzí {ask:N0}" : "") +
            $" · přeskočí se {preview.Count(BatchPreviewOutcome.Skip):N0} · selže {preview.Count(BatchPreviewOutcome.Fail):N0}" +
            (preview.Duplicates > 0 ? $" · fyzické duplicity {preview.Duplicates:N0}" : "") + ".";
    }

    internal static string Outcome(BatchPreviewOutcome outcome) => outcome switch
    {
        BatchPreviewOutcome.Convert => "Převede se",
        BatchPreviewOutcome.Number => "Převede se pod novým číslem",
        BatchPreviewOutcome.Overwrite => "Přepíše existující soubor",
        BatchPreviewOutcome.Ask => "Zeptá se před konverzí",
        BatchPreviewOutcome.Skip => "Přeskočí se",
        _ => "Selže"
    };

    private static string Conflict(BatchConflictKind? kind) => kind switch
    {
        BatchConflictKind.ExistingTarget => "Soubor s tímto názvem existuje.",
        BatchConflictKind.BatchDuplicate => "Stejný výstup má jiný obrázek dávky.",
        BatchConflictKind.SourceTarget => "Výstup by byl zdrojem nebo chráněným originálem.",
        BatchConflictKind.ReservedByOtherOperation => "Název rezervuje jiná běžící operace.",
        BatchConflictKind.SpecialTarget => "Cíl je složka, odkaz nebo nečitelná položka.",
        _ => ""
    };

    private static string Policy(BatchCollisionPolicy policy) => policy switch
    {
        BatchCollisionPolicy.Skip => "přeskočit", BatchCollisionPolicy.Number => "číslovat",
        BatchCollisionPolicy.Overwrite => "přepsat", _ => "dotázat se"
    };

    private static string Destination(ImageBatchSettings settings) => settings.OutputMode switch
    {
        BatchOutputMode.ConvertedBesideSource => $"do podsložky {settings.SubfolderName} u originálů",
        BatchOutputMode.BesideSource => "vedle originálů",
        BatchOutputMode.PreserveDirectoryTree => "do vybrané složky se strukturou",
        _ => "do vybrané složky"
    };

    private static ListViewItem Row(ImageBatchPreviewItem item)
    {
        string size = item.PredictedWidth is int w && item.PredictedHeight is int h ? $"{w:N0} × {h:N0} px" : item.Source is null ? "" : "neznámé";
        var notes = new List<string>();
        if (item.Problem is { } problem) notes.Add(problem.Message);
        else if (Conflict(item.Conflict) is { Length: > 0 } conflict) notes.Add(conflict);
        if (item.SizeNote is { } sizeNote) notes.Add(sizeNote);
        if (item.Pages is int pages) notes.Add($"Zdroj má {pages:N0} stránek.");
        string note = string.Join(" ", notes);
        // The planned name; the full path (also of a folder beside each source) is in the tooltip.
        return new ListViewItem([Path.GetFileName(item.SourcePath), Outcome(item.Outcome), size, note, Path.GetFileName(item.PlannedOutputPath) ?? ""])
        {
            ToolTipText = item.SourcePath + Environment.NewLine + "→ " + (item.PlannedOutputPath ?? item.RequestedOutputPath) +
                (note.Length > 0 ? Environment.NewLine + note : "")
        };
    }

    private void FitColumns()
    {
        int width = Math.Max(0, _list.ClientSize.Width - _list.LogicalToDeviceUnits(4));
        int name = Math.Clamp(width * 16 / 100, _list.LogicalToDeviceUnits(90), _list.LogicalToDeviceUnits(190));
        int outcome = Math.Clamp(width * 19 / 100, _list.LogicalToDeviceUnits(100), _list.LogicalToDeviceUnits(210));
        int size = _list.LogicalToDeviceUnits(100);
        int note = Math.Max(_list.LogicalToDeviceUnits(90), (width - name - outcome - size) / 2);
        _list.Columns[0].Width = name; _list.Columns[1].Width = outcome; _list.Columns[2].Width = size; _list.Columns[3].Width = note;
        int last = Math.Max(_list.LogicalToDeviceUnits(90), width - name - outcome - size - note);
        // The list updates its horizontal scroll range only when a width message arrives; after a shrink with unchanged
        // widths a stale scroll bar would stay, so the last width is always sent again.
        _list.Columns[4].Width = last + 1; _list.Columns[4].Width = last;
    }

    private static FluentButton Button(string name, string text, bool primary = false) => new()
    {
        Name = name, Text = text, AccessibleName = text, Primary = primary, AutoSize = true, Padding = new(5, 3, 5, 3), Margin = new(8, 0, 0, 0)
    };
}
