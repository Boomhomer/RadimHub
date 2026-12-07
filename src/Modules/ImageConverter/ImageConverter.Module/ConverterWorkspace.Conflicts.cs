using RadimHub.Controls;
using RadimHub.Contracts;
using RadimHub.ImageProcessing;
using RadimHub.VisualIdentity;

namespace RadimHub.Modules.ImageConverter;

/// <summary>
/// Interactive collision decisions of Prism (IC-B F-01, F-02). The engine plans all outputs first and asks once for every
/// conflict found before conversion; a conflict that appears during publication is asked separately and never while a
/// publication lock is held. Closing the dialog cancels the batch; nothing is replaced without an explicit choice.
/// </summary>
internal sealed partial class ConverterWorkspace
{
    private sealed class ConflictResolver(ConverterWorkspace view, Control owner) : IBatchConflictResolver
    {
        private readonly object _gate = new();
        private readonly Dictionary<BatchConflictKind, BatchConflictChoice> _later = [];

        public async Task<IReadOnlyList<BatchConflictChoice>> ResolveAsync(IReadOnlyList<BatchConflict> conflicts, CancellationToken token)
        {
            lock (_gate)
            {
                // "Decide the same for later conflicts" applies only to conflicts found during publication.
                if (conflicts.All(c => c.Late && _later.TryGetValue(c.Kind, out var made) && c.Allowed.Contains(made)))
                    return conflicts.Select(c => _later[c.Kind]).ToArray();
            }
            var answer = await owner.InvokeAsync(() => view.ResolveConflicts(owner, conflicts, token), token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            if (answer is null) throw new OperationCanceledException("Dávka byla zrušena v dotazu na kolize.", token);
            if (answer.Value.Remember)
                lock (_gate)
                    for (int i = 0; i < conflicts.Count; i++) _later[conflicts[i].Kind] = answer.Value.Choices[i];
            return answer.Value.Choices;
        }
    }

    internal static string ConflictReason(BatchConflict conflict) => conflict.Kind switch
    {
        BatchConflictKind.ExistingTarget => "Soubor už existuje",
        BatchConflictKind.BatchDuplicate => $"Stejný název jako položka č. {conflict.OtherIndex + 1}",
        BatchConflictKind.SourceTarget => "Cíl je vstupem nebo chráněným originálem",
        BatchConflictKind.SpecialTarget => "Cíl je složka, odkaz nebo nečitelná položka",
        BatchConflictKind.ReservedByOtherOperation => "Název rezervuje jiná běžící operace",
        _ => "Kolize výstupu"
    };

    internal static string ChoiceText(BatchConflict conflict, BatchConflictChoice choice) => choice switch
    {
        BatchConflictChoice.Overwrite => "Přepsat",
        BatchConflictChoice.Number => "Přečíslovat",
        _ when conflict.Kind == BatchConflictKind.BatchDuplicate => "Přeskočit (ponechat první)",
        _ => "Přeskočit"
    };

    /// <summary>Safe preselection: an existing file is kept, every other conflict gets a new numbered name.</summary>
    internal static BatchConflictChoice DefaultChoice(BatchConflict conflict) =>
        conflict.Kind == BatchConflictKind.ExistingTarget ? BatchConflictChoice.Skip : BatchConflictChoice.Number;

    private (BatchConflictChoice[] Choices, bool Remember)? ResolveConflicts(Control owner, IReadOnlyList<BatchConflict> conflicts, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var choices = conflicts.Select(DefaultChoice).ToArray();
        bool late = conflicts.Any(c => c.Late);
        var tokens = ControlTokens.For(_dark);
        var colors = ThemeColors.For(_dark ? HubTheme.Dark : HubTheme.Light);
        var accent = ModuleIdentity.For("ImageConverter").AccentFor(_dark);
        using var dialog = new Form
        {
            Name = "ResolveOutputConflicts", Text = late ? "Nová kolize výstupu" : "Kolize výstupů dávky",
            ShowInTaskbar = false, StartPosition = FormStartPosition.CenterParent, MinimizeBox = false, MaximizeBox = false,
            FormBorderStyle = FormBorderStyle.Sizable, AutoScaleDimensions = new(96, 96), AutoScaleMode = AutoScaleMode.Dpi,
            ClientSize = new(760, 460), MinimumSize = new(560, 380), Padding = new(16), Font = Font, BackColor = BackColor, ForeColor = colors.Text
        };
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 6 };
        layout.RowStyles.Add(new(SizeType.AutoSize));
        layout.RowStyles.Add(new(SizeType.Percent, 100));
        layout.RowStyles.Add(new(SizeType.AutoSize));
        layout.RowStyles.Add(new(SizeType.AutoSize));
        layout.RowStyles.Add(new(SizeType.AutoSize));
        layout.RowStyles.Add(new(SizeType.AutoSize));
        string intro = late
            ? "Během konverze se objevil soubor se stejným názvem. Ostatní publikace nečekají; po rozhodnutí se cíl znovu ověří."
            : conflicts.Count == 1
                ? "Jeden výstup dávky koliduje. Rozhodněte před zahájením konverze."
                : $"Výstupy {conflicts.Count} položek kolidují. Rozhodněte před zahájením konverze.";
        var question = new Label
        {
            Name = "ConflictSummary", AutoSize = true, MaximumSize = new(720, 0), UseMnemonic = false, Margin = new(0, 0, 0, 4),
            Text = intro + " Vstupy a chráněné originály se nikdy nepřepisují."
        };
        var list = new ConverterFileList
        {
            Name = "OutputConflicts", AccessibleName = "Kolize výstupů", Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true,
            MultiSelect = true, HideSelection = false, VirtualMode = true, VirtualListSize = conflicts.Count, OwnerDraw = true,
            BorderStyle = BorderStyle.None, HeaderStyle = ColumnHeaderStyle.Nonclickable, Margin = new(0, 8, 0, 8),
            BackColor = tokens.Panel, ForeColor = colors.Text
        };
        list.Columns.Add("Rozhodnutí");
        list.Columns.Add("Cíl");
        list.Columns.Add("Důvod");
        list.Columns.Add("Položka");
        void FitColumns()
        {
            // The target path takes the remaining width, so every column stays visible without horizontal scrolling.
            int decision = list.LogicalToDeviceUnits(176), reason = list.LogicalToDeviceUnits(236), item = list.LogicalToDeviceUnits(72);
            int width = list.ClientSize.Width;
            list.Columns[0].Width = decision; list.Columns[2].Width = reason; list.Columns[3].Width = item;
            list.Columns[1].Width = Math.Max(list.LogicalToDeviceUnits(140), width - decision - reason - item - 1);
        }
        list.ClientSizeChanged += (_, _) => FitColumns();
        list.RetrieveVirtualItem += (_, e) =>
        {
            var conflict = conflicts[e.ItemIndex];
            e.Item = new ListViewItem([ChoiceText(conflict, choices[e.ItemIndex]), conflict.TargetPath, ConflictReason(conflict), (conflict.Index + 1).ToString()]);
        };
        list.ApplyPalette(tokens, accent, _dark);
        var detail = new FluentTextBox
        {
            Name = "ConflictDetail", AccessibleName = "Podrobnosti vybrané kolize", Dock = DockStyle.Fill, ReadOnly = true, Multiline = true,
            Height = LogicalToDeviceUnits(64), ScrollBars = ScrollBars.Vertical, Margin = new(0, 0, 0, 8), BackColor = tokens.Panel, ForeColor = colors.Text
        };
        var bulk = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true, Margin = Padding.Empty };
        var bulkLabel = new Label { Text = "Vybrané položky (Ctrl+A vybere vše):", AutoSize = true, UseMnemonic = false, Margin = new(0, 8, 8, 6) };
        var overwrite = MakeButton("OverwriteSelected", "&Přepsat");
        var number = MakeButton("NumberSelected", "Č&íslovat");
        var skip = MakeButton("SkipSelected", "Př&eskočit");
        overwrite.AccessibleName = "Přepsat vybrané"; number.AccessibleName = "Přečíslovat vybrané"; skip.AccessibleName = "Přeskočit vybrané";
        bulk.Controls.AddRange([bulkLabel, overwrite, number, skip]);
        var remember = new FluentCheckBox
        {
            Name = "ApplyToLaterConflicts", Text = "Stejně rozhodnout o dalších nových kolizích této dávky", AutoSize = true,
            Margin = new(0, 0, 0, 8), Visible = late
        };
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, WrapContents = false };
        var proceed = MakeButton("ContinueBatch", late ? "Pokračovat" : "Spustit konverzi", primary: true);
        proceed.DialogResult = DialogResult.OK;
        proceed.ForeColor = SystemInformation.HighContrast ? SystemColors.ControlText : _dark ? Color.Black : Color.White;
        var cancel = MakeButton("CancelConflictBatch", "Zrušit dávku");
        cancel.DialogResult = DialogResult.Cancel;
        buttons.Controls.AddRange([proceed, cancel]);
        layout.Controls.Add(question, 0, 0);
        layout.Controls.Add(list, 0, 1);
        layout.Controls.Add(detail, 0, 2);
        layout.Controls.Add(bulk, 0, 3);
        layout.Controls.Add(remember, 0, 4);
        layout.Controls.Add(buttons, 0, 5);
        dialog.Controls.Add(layout);
        dialog.AcceptButton = proceed;
        dialog.CancelButton = cancel;
        foreach (IAccentControl control in new IAccentControl[] { detail, overwrite, number, skip, remember, proceed, cancel })
            control.Accent = accent;

        bool selectingAll = false;
        int[] Selected() => list.SelectedIndices.Cast<int>().ToArray();
        void SelectAll()
        {
            selectingAll = true;
            try { for (int i = 0; i < conflicts.Count; i++) list.SelectedIndices.Add(i); }
            finally { selectingAll = false; }
            Refresh();
        }
        void Refresh()
        {
            if (selectingAll) return;
            var selected = Selected();
            overwrite.Enabled = selected.Any(i => conflicts[i].Allowed.Contains(BatchConflictChoice.Overwrite));
            number.Enabled = selected.Any(i => conflicts[i].Allowed.Contains(BatchConflictChoice.Number));
            skip.Enabled = selected.Any(i => conflicts[i].Allowed.Contains(BatchConflictChoice.Skip));
            int focus = list.FocusedItem?.Index ?? (selected.Length > 0 ? selected[0] : -1);
            detail.Text = focus < 0 ? "Vyberte kolizi." : string.Join(Environment.NewLine,
                "Vstup: " + conflicts[focus].SourcePath, "Cíl: " + conflicts[focus].TargetPath,
                "Důvod: " + ConflictReason(conflicts[focus]) + " · Rozhodnutí: " + ChoiceText(conflicts[focus], choices[focus]));
            int overwrites = choices.Count(c => c == BatchConflictChoice.Overwrite);
            proceed.AccessibleDescription = overwrites == 0 ? "Žádný existující soubor nebude přepsán." : $"Přepíše se {overwrites} existujících souborů.";
        }
        void Apply(BatchConflictChoice choice)
        {
            foreach (int i in Selected())
                if (conflicts[i].Allowed.Contains(choice)) choices[i] = choice;
            list.Invalidate(); Refresh(); list.Focus();
        }
        overwrite.Click += (_, _) => Apply(BatchConflictChoice.Overwrite);
        number.Click += (_, _) => Apply(BatchConflictChoice.Number);
        skip.Click += (_, _) => Apply(BatchConflictChoice.Skip);
        list.SelectedIndexChanged += (_, _) => Refresh();
        list.VirtualItemsSelectionRangeChanged += (_, _) => Refresh();
        list.KeyDown += (_, e) =>
        {
            if (e.Control && e.KeyCode == Keys.A)
            {
                SelectAll();
                e.Handled = e.SuppressKeyPress = true;
            }
        };
        dialog.Shown += (_, _) =>
        {
            // The whole list starts selected, so one button decides for all conflicts at once.
            FitColumns();
            if (conflicts.Count > 0) list.Items[0].Focused = true;
            SelectAll(); list.Focus();
        };

        var ui = SynchronizationContext.Current!;
        using var registration = token.Register(() => ui.Post(_ =>
        {
            if (!dialog.IsDisposed) dialog.DialogResult = DialogResult.Cancel;
        }, null));
        token.ThrowIfCancellationRequested();
        var answer = dialog.ShowDialog(owner);
        token.ThrowIfCancellationRequested();
        if (answer != DialogResult.OK) { CancelBatch(); return null; }
        return (choices, late && remember.Checked);
    }
}
