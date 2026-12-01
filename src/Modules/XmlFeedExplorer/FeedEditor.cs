using RadimHub.Controls;
using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;

namespace RadimHub.Modules.XmlFeedExplorer;

internal sealed record FeedEditorData(FeedState? State, UpdatePolicy Policy, FeedGroup[] Groups, IReadOnlyList<MappingRevision> Revisions);
internal sealed record FeedEdit(Feed Feed, UpdatePolicy Policy, long? Revision, Dictionary<Guid, SourceSecret> Secrets, UpdateOperation? RunAfter);

internal static class FeedEditor
{
    public static FeedEdit? Show(Control owner, FeedEditorData data, bool dark, ExplorerOperations operations, SourceDraft? initial = null)
    {
        Feed? old = data.State?.Definition;
        var sources = (old?.Sources ?? []).Select(source => new SourceDraft(source)).ToList();
        if (old is null && initial != null) sources.Add(initial);
        using var dialog = ExplorerUi.Dialog(owner, old is null ? "Registrace XML feedu" : "Úprava XML feedu", new(770, 600));
        dialog.Name = old is null ? "RegisterFeed" : "EditFeedDialog";
        var name = ExplorerUi.TextBox("FeedName", old?.Name ?? (initial == null ? null : FeedText.ShortLocation(initial.Source)), 256);
        var description = ExplorerUi.TextBox("FeedDescription", old?.Description, 4096, 76);
        var enabled = new FluentCheckBox { AutoSize = true, Text = "Povolit automatické zpracování feedu", Checked = old?.Enabled ?? true };
        var fallback = new FluentCheckBox { AutoSize = true, Text = "Při selhání zkusit další zdroj", Checked = old?.Fallback ?? true };
        var groups = new CheckedListBox { Name = "FeedGroups", CheckOnClick = true, Height = 130, IntegralHeight = false, DisplayMember = nameof(FeedGroup.Name) };
        foreach (var group in data.Groups.OrderBy(item => item.Name, StringComparer.CurrentCultureIgnoreCase))
            groups.Items.Add(group, old?.Groups.Contains(group.Id) == true);
        var fields = ExplorerUi.FormFields();
        ExplorerUi.Field(fields, "Název", name);
        ExplorerUi.Field(fields, "Popis", description);
        ExplorerUi.Field(fields, "Skupiny", groups);
        ExplorerUi.Field(fields, "Stav", enabled);
        ExplorerUi.Field(fields, "Fallback", fallback);

        var sourceGrid = new ExplorerGrid<SourceDraft>("EditSources", "Pořadí zdrojů", s => s.Source.Id,
        [
            new("Typ", 120, s => FeedText.SourceType(s.Source)),
            new("Cesta nebo URL", 180, s => FeedText.ShortLocation(s.Source)),
        ]) { MultiSelect = false, ColumnHeadersHeight = 32 };
        foreach (DataGridViewColumn column in sourceGrid.Columns) column.SortMode = DataGridViewColumnSortMode.NotSortable;
        sourceGrid.CellToolTipTextNeeded += (_, e) =>
        {
            if (e.ColumnIndex == 1 && sourceGrid.TryItemAt(e.RowIndex, out var item)) e.ToolTipText = FeedText.Location(item.Source);
        };
        var sourceActions = ExplorerUi.Actions();
        var add = ExplorerUi.Button("Přidat zdroj", "AddSource", 112, primary: true);
        var edit = ExplorerUi.Button("Upravit", "EditSource", 84);
        var remove = ExplorerUi.Button("Odebrat", "RemoveSource", 84);
        var up = ExplorerUi.Button("Výš", "SourceUp", 58);
        var down = ExplorerUi.Button("Níže", "SourceDown", 58);
        var compare = ExplorerUi.Button("Porovnat s primárním…", "CompareDraftSource", 164);
        sourceActions.Controls.AddRange([add, edit, remove, up, down, compare]);
        compare.Click += (_, _) =>
        {
            if (Selected() is int index && index > 0)
                SourceComparisonDialog.Show(dialog, operations, old?.Id ?? Guid.Empty, null, sources[0], sources[index], dark);
        };
        sourceGrid.SelectionUpdated += (_, _) => UpdateActions();
        add.Click += (_, _) => { if (SourceEditor.Show(dialog, null, dark) is { } source) { sources.Add(source); Present(sources.Count - 1); } };
        edit.Click += (_, _) => EditSource();
        sourceGrid.CellDoubleClick += (_, e) => { if (e.RowIndex >= 0) EditSource(); };
        remove.Click += (_, _) =>
        {
            int index = Selected();
            if (index < 0) return;
            sources.RemoveAt(index);
            Present(Math.Min(index, sources.Count - 1));
        };
        up.Click += (_, _) => Move(-1);
        down.Click += (_, _) => Move(1);
        int Selected() => sourceGrid.SelectedItems.SingleOrDefault() is { } source ? sources.IndexOf(source) : -1;
        void Move(int offset)
        {
            int at = Selected(), next = at + offset;
            if (at < 0 || next < 0 || next >= sources.Count) return;
            (sources[at], sources[next]) = (sources[next], sources[at]);
            Present(next);
        }
        void EditSource()
        {
            int index = Selected();
            if (index >= 0 && SourceEditor.Show(dialog, sources[index], dark) is { } edited)
            { sources[index] = edited; Present(index); }
        }
        void Present(int index)
        {
            sourceGrid.SetRows(sources.ToArray());
            if (index >= 0) sourceGrid.CurrentCell = sourceGrid.Rows[index].Cells[0];
            UpdateActions();
        }
        void UpdateActions()
        {
            int index = Selected();
            edit.Enabled = remove.Enabled = index >= 0;
            up.Enabled = index > 0;
            down.Enabled = index >= 0 && index < sources.Count - 1;
            compare.Enabled = index > 0;
        }
        Present(sources.Count > 0 ? 0 : -1);

        var sourceHint = ExplorerUi.Label("Zdroje jsou alternativní umístění stejných dat. Pořadí určuje prioritu. Schválení je dostupné v detailu feedu.");
        var policy = new FeedPolicyEditor(data.Policy, data.Revisions);
        var tabs = new FluentTabControl { Dock = DockStyle.Fill, AccessibleName = "Konfigurace feedu", Name = "FeedEditorTabs" };
        tabs.TabPages.AddRange([
            ExplorerUi.Tab("Obecné", fields, scroll: true),
            ExplorerUi.Tab("Zdroje", ExplorerUi.Rows((sourceActions, false), (sourceHint, false), (sourceGrid, true))),
            policy.Updates(), policy.Indexing(), policy.Storage()
        ]);
        var actions = ExplorerUi.Actions();
        var save = ExplorerUi.Button("Uložit", "SaveFeed", 90, primary: true);
        var check = ExplorerUi.Button("Uložit a zkontrolovat", "SaveAndCheck", 162);
        var update = ExplorerUi.Button("Uložit a aktualizovat", "SaveAndUpdate", 162);
        var cancel = ExplorerUi.Button("Zrušit", "CancelFeed", 90);
        cancel.DialogResult = DialogResult.Cancel;
        actions.Controls.AddRange([save, check, update, cancel]);
        dialog.Controls.Add(ExplorerUi.Rows((tabs, true), (actions, false)));
        dialog.AcceptButton = save;
        dialog.CancelButton = cancel;

        FeedEdit? result = null;
        save.Click += (_, _) => Submit(null);
        check.Click += (_, _) => Submit(UpdateOperation.Check);
        update.Click += (_, _) => Submit(UpdateOperation.IfChanged);
        void Submit(UpdateOperation? operation)
        {
            if (string.IsNullOrWhiteSpace(name.Text) || sources.Count == 0)
            {
                MessageBox.Show(dialog, "Vyplňte název a přidejte alespoň jeden zdroj.", "Registrace feedu", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            UpdatePolicy candidate;
            try { candidate = policy.Read(); }
            catch (InvalidOperationException error)
            {
                MessageBox.Show(dialog, error.Message, "Politika feedu", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            var feed = new Feed(old?.Id ?? Guid.NewGuid(), name.Text.Trim(), sources.Select(s => s.Source).ToArray(),
                groups.CheckedItems.Cast<FeedGroup>().Select(group => group.Id).ToArray(),
                description.Text.Trim(), enabled.Checked, fallback.Checked, old?.UpdateIntervalMinutes);
            result = new(feed, candidate, data.State?.Revision, sources.Where(s => s.Secret is not null)
                .ToDictionary(s => s.Source.Id, s => s.Secret!), operation);
            dialog.DialogResult = DialogResult.OK;
        }
        ExplorerUi.Theme(dialog, dark);
        return dialog.ShowDialog(owner) == DialogResult.OK ? result : null;
    }
}
