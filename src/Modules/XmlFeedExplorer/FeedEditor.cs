using RadimHub.Controls;
using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;

namespace RadimHub.Modules.XmlFeedExplorer;

internal sealed record FeedEditorData(FeedState? State, UpdatePolicy Policy, FeedGroup[] Groups, IReadOnlyList<MappingRevision> Revisions);
internal sealed record FeedEdit(Feed Feed, UpdatePolicy Policy, long? Revision, Dictionary<Guid, SourceSecret> Secrets, UpdateOperation? RunAfter);
internal sealed record FeedEditorView(TabPage General, TabPage Sources, TabPage Updates, TabPage Indexing, TabPage Storage,
    ExplorerGrid<SourceDraft> SourceGrid, FlowLayoutPanel SourceActions, Func<UpdateOperation?,FeedEdit> Read, Func<bool> Dirty);

internal static class FeedEditor
{
    public static FeedEdit? Show(Control owner, FeedEditorData data, bool dark, ExplorerOperations operations, SourceDraft? initial = null)
    {
        using var dialog = ExplorerUi.Dialog(owner, "Registrace XML feedu", new(770, 600));
        dialog.Name = "RegisterFeed";
        var editor = Create(dialog,data,dark,operations,initial);
        var tabs = new FluentTabControl { Dock = DockStyle.Fill, AccessibleName = "Konfigurace feedu", Name = "FeedEditorTabs" };
        tabs.TabPages.AddRange([editor.General,editor.Sources,editor.Updates,editor.Indexing,editor.Storage]);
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
            try { result=editor.Read(operation); dialog.DialogResult=DialogResult.OK; }
            catch (InvalidOperationException error)
            {
                MessageBox.Show(dialog,error.Message,"Registrace feedu",MessageBoxButtons.OK,MessageBoxIcon.Warning);
            }
        }
        ExplorerUi.Theme(dialog, dark);
        return dialog.ShowDialog(owner) == DialogResult.OK ? result : null;
    }

    public static FeedEditorView Create(Form dialog,FeedEditorData data,bool dark,ExplorerOperations operations,
        SourceDraft? initial=null,IReadOnlyList<UpdateAttempt>? history=null)
    {
        Feed? old = data.State?.Definition;
        var sources = (old?.Sources ?? []).Select(source => new SourceDraft(source)).ToList();
        if (old is null && initial != null) sources.Add(initial);
        var initialSources=sources.ToArray();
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

        var sourceGrid = new ExplorerGrid<SourceDraft>(old==null?"EditSources":"FeedDetailSources", "Pořadí zdrojů", s => s.Source.Id,
        [
            new("Priorita", 68, s => (sources.IndexOf(s)+1).ToString()),
            new("Typ", 120, s => FeedText.SourceType(s.Source)),
            new("Cesta nebo URL", 180, s => FeedText.ShortLocation(s.Source)),
            new("Přístup", 147, s => s.Source.ApprovalRequired?"Čeká na schválení":
                s.Source.Auth == Authentication.None && !s.Source.PrivateQuery?"Připraven":
                s.Source.SecretId==null && s.Secret==null?"Chybí přístupové údaje":"Uložené ověření"),
            new("Poslední výsledek", 137, s => history?.FirstOrDefault(a=>a.Source==s.Source.Id && a.Ended!=null) is { } a
                ? FeedText.State(a.State) : FeedText.Never),
            new("Čas", 145, s => FeedText.Date(history?.FirstOrDefault(a=>a.Source==s.Source.Id && a.Ended!=null)?.Ended)),
        ]) { MultiSelect = false, ColumnHeadersHeight = 32 };
        foreach (DataGridViewColumn column in sourceGrid.Columns) column.SortMode = DataGridViewColumnSortMode.NotSortable;
        sourceGrid.CellToolTipTextNeeded += (_, e) =>
        {
            if (e.ColumnIndex == 2 && sourceGrid.TryItemAt(e.RowIndex, out var item)) e.ToolTipText = FeedText.Location(item.Source);
        };
        var sourceActions = ExplorerUi.Actions();
        var add = ExplorerUi.Button("Přidat zdroj", "AddSource", 112, primary: true);
        var edit = ExplorerUi.Button("Upravit", "EditSource", 84);
        var remove = ExplorerUi.Button("Odebrat", "RemoveSource", 84);
        var up = ExplorerUi.Button("Výš", old==null?"SourceUp":"DetailSourceUp", 58);
        var down = ExplorerUi.Button("Níže", old==null?"SourceDown":"DetailSourceDown", 58);
        var compare = ExplorerUi.Button("Porovnat s primárním…", old==null?"CompareDraftSource":"CompareSavedSource", 164);
        sourceActions.Controls.AddRange([add, edit, remove, up, down, compare]);
        compare.Click += (_, _) =>
        {
            if (Selected() is int index && index > 0)
                SourceComparisonDialog.Show(dialog, operations, old?.Id ?? Guid.Empty,
                    SourceChanges()?null:data.State?.Revision, sources[0], sources[index], dark);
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

        var sourceHint = ExplorerUi.Label("Zdroje jsou alternativní umístění stejných dat. Pořadí určuje prioritu.");
        var policy = new FeedPolicyEditor(data.Policy, data.Revisions);
        bool SourceChanges()=>!initialSources.SequenceEqual(sources);
        string FormState()=>System.Text.Json.JsonSerializer.Serialize(new
        {
            name.Text, Description=description.Text, enabled.Checked,Fallback=fallback.Checked,
            Groups=groups.CheckedItems.Cast<FeedGroup>().Select(group=>group.Id).ToArray(),
            Policy=policy.Inputs()
        });
        string original=FormState();
        return new(ExplorerUi.Tab("Obecné", fields, scroll: true),
            ExplorerUi.Tab("Zdroje", ExplorerUi.Rows((sourceActions,false),(sourceHint,false),(sourceGrid,true))),
            policy.Updates(),policy.Indexing(),policy.Storage(),sourceGrid,sourceActions,Read,()=>SourceChanges() || FormState()!=original);

        FeedEdit Read(UpdateOperation? operation)
        {
            if (string.IsNullOrWhiteSpace(name.Text) || sources.Count == 0)
                throw new InvalidOperationException("Vyplňte název a přidejte alespoň jeden zdroj.");
            var candidate=policy.Read();
            var feed = new Feed(old?.Id ?? Guid.NewGuid(), name.Text.Trim(), sources.Select(s => s.Source).ToArray(),
                groups.CheckedItems.Cast<FeedGroup>().Select(group => group.Id).ToArray(),
                description.Text.Trim(), enabled.Checked, fallback.Checked, old?.UpdateIntervalMinutes);
            return new(feed, candidate, data.State?.Revision, sources.Where(s => s.Secret is not null)
                .ToDictionary(s => s.Source.Id, s => s.Secret!), operation);
        }
    }
}
