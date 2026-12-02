using RadimHub.XmlFeeds;

namespace RadimHub.Modules.XmlFeedExplorer;

internal static class GroupEditor
{
    private sealed record Row(FeedGroup Group, int Count);

    public static bool Show(Control owner, ExplorerOperations operations, bool dark, FeedLibrary initial)
    {
        using var dialog = ExplorerUi.Dialog(owner, "Správa skupin feedů", new(600, 405));
        dialog.Name = "FeedGroupManager";
        var grid = new ExplorerGrid<Row>("GroupList", "Skupiny feedů", row => row.Group.Id,
            [new("Skupina", 360, row => row.Group.Name), new("Feedů", 104, row => $"{row.Count:N0}", row => row.Count)])
            { MultiSelect = false };
        var name = ExplorerUi.TextBox("GroupName", maxLength: 256);
        var fields = ExplorerUi.FormFields();
        ExplorerUi.Field(fields, "Název skupiny", name);
        var actions = ExplorerUi.Actions();
        var add = ExplorerUi.Button("Vytvořit", "CreateGroup", 96, primary: true);
        var rename = ExplorerUi.Button("Přejmenovat", "RenameGroup", 112);
        var remove = ExplorerUi.Button("Odstranit", "DeleteGroup", 94);
        var close = ExplorerUi.Button("Zavřít", "CloseGroupManager", 86);
        close.DialogResult = DialogResult.Cancel;
        actions.Controls.AddRange([add, rename, remove, close]);
        var status = ExplorerUi.Label("");
        dialog.Controls.Add(ExplorerUi.Rows((grid, true), (fields, false), (actions, false), (status, false)));
        dialog.CancelButton = close;
        bool changed = false, busy = false;
        Row? Selected() => grid.SelectedItems.FirstOrDefault();
        void Enable()
        {
            add.Enabled = !busy && !string.IsNullOrWhiteSpace(name.Text);
            rename.Enabled = add.Enabled && Selected() is not null;
            remove.Enabled = !busy && Selected() is not null;
        }
        void Present(FeedLibrary library)
        {
            var counts = library.Feeds.SelectMany(feed => feed.Groups).CountBy(id => id).ToDictionary();
            grid.SetRows(library.Groups.OrderBy(group => group.Name, StringComparer.CurrentCultureIgnoreCase)
                .Select(group => new Row(group, counts.GetValueOrDefault(group.Id))).ToArray());
            Enable();
        }
        grid.SelectionUpdated += (_, _) =>
        {
            if (Selected() is { } row) name.Text = row.Group.Name;
            Enable();
        };
        name.TextChanged += (_, _) => Enable();
        add.Click += async (_, _) => await Save(Guid.NewGuid(), "vytvoření skupiny");
        rename.Click += async (_, _) => { if (Selected() is { } row) await Save(row.Group.Id, "přejmenování skupiny"); };
        remove.Click += async (_, _) =>
        {
            if (Selected() is not { } row || MessageBox.Show(dialog,
                $"Odstranit skupinu „{row.Group.Name}“? Z {row.Count:N0} feedů se odebere členství ve skupině.",
                "Odstranit skupinu", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2) != DialogResult.OK) return;
            await Change("odstranění skupiny", catalog => catalog.RemoveGroup(row.Group.Id), null);
        };
        Task Save(Guid id, string action)
        {
            var group = new FeedGroup(id, name.Text.Trim());
            return Change(action, catalog => catalog.SaveGroup(group), id);
        }
        async Task Change(string action, Action<FeedCatalog> change, Guid? selected)
        {
            busy = true;
            Enable();
            try
            {
                var library = await operations.Run(action, (scheduler, token) =>
                {
                    change(scheduler.Catalog);
                    return Task.FromResult(scheduler.Catalog.ReadLibrary(token));
                });
                changed = true;
                if (dialog.IsDisposed) return;
                Present(library);
                if (selected is Guid id) grid.SelectId(id);
                else name.Clear();
                status.Text = "Změny skupin byly uloženy.";
            }
            catch (OperationCanceledException) { }
            catch (InvalidOperationException error) { if (!dialog.IsDisposed) status.Text = error.Message; }
            finally { busy = false; if (!dialog.IsDisposed) Enable(); }
        }
        dialog.FormClosing += (_, e) => { if (busy && e.CloseReason == CloseReason.UserClosing) e.Cancel = true; };
        Present(initial);
        ExplorerUi.Theme(dialog, dark);
        dialog.ShowDialog(owner);
        return changed;
    }
}
