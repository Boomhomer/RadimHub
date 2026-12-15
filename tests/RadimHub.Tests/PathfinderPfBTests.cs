using System.Drawing.Imaging;
using System.Reflection;
using System.Text.Json;
using RadimHub.Backup;
using RadimHub.Backup.V2;
using RadimHub.Contracts;
using RadimHub.Controls;
using RadimHub.Core;
using RadimHub.Integration;
using RadimHub.Modules.Rozcestnik;
using RadimHub.Restore;
using RadimHub.Shell;
using RadimHub.Shell.BackupV2;
using RadimHub.Shell.UI;
using Rozcestnik;

internal static partial class RadimNexusTests
{
    /// <summary>PF-B: ruční pořadí, multivýběr a hromadné akce v Shellu včetně přenosu a malého průchodu V2.</summary>
    internal static void PathfinderPfB(string? screenshots)
    {
        using var context = new UiContext();
        using var temp = new TestDirectory();
        var paths = new HubPaths(Path.Combine(temp.Root, "hub"));
        string links = Path.Combine(temp.Root, "launcher", "links.json");
        RozcestnikIntegrationTests.CreateFile(links);
        var store = new LinkStore(links);
        AppData seed = store.LoadOrCreate().Data!;
        seed.Groups = [LinkGroup.Create("První", GroupIconType.Work), LinkGroup.Create("Druhá", GroupIconType.Home),
            LinkGroup.Create("Třetí", GroupIconType.Folder)];
        string first = seed.Groups[0].Id, second = seed.Groups[1].Id, third = seed.Groups[2].Id;
        string realFile = Path.Combine(temp.Root, "Skutečný soubor & data.txt");
        File.WriteAllText(realFile, "PF-B");
        seed.Links = [
            LinkItem.Create("Alfa", "https://example.invalid/a", first), LinkItem.Create("Beta", "https://example.invalid/b", first),
            LinkItem.Create("Cézar", realFile, first), LinkItem.Create("Delta", "https://example.invalid/d", first),
            LinkItem.Create("Echo", "https://example.invalid/e", second), LinkItem.Create("Foxtrot", "https://example.invalid/f", third)];
        string[] ids = seed.Links.Select(item => item.Id).ToArray();
        Check(store.TrySave(seed, out _), "PF-B seed");

        var composition = ShellComposition.Start(paths, links);
        var module = new RozcestnikModule(composition.Lifecycle.EnterWriter, links);
        var form = composition.CreateShell(module);
        try
        {
            form.Size = new(1280, 820);
            form.SetTheme(HubTheme.Dark);
            form.Show();
            form.OpenModule("Rozcestnik"); UiEvents();
            var view = (Form1)module.Screen;
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            T Field<T>(string name) => (T)typeof(Form1).GetField(name, flags)!.GetValue(view)!;
            object? Call(string method, params object?[] args) => typeof(Form1).GetMethod(method, flags)!.Invoke(view, args);
            bool CanReorder() => (bool)typeof(Form1).GetProperty("CanReorderItems", flags)!.GetValue(view)!;
            void Group(string id) { Field<Control>("_groupsPanel").Controls.OfType<Button>().Single(b => (string)b.Tag! == id).PerformClick(); UiEvents(); }
            string[] Shown() => Field<List<LinkItem>>("_displayedItems").Select(item => item.Id).ToArray();
            HashSet<string> Selected() => Field<HashSet<string>>("_bulkSelectedIds");
            AppData Reload() => new LinkStore(links).LoadOrCreate().Data!;
            var search = Field<TextBox>("_searchBox");
            var cards = Field<List<ItemCard>>("_displayedItemControls");
            void Shot(string name)
            {
                if (screenshots == null) return;
                Directory.CreateDirectory(screenshots);
                UiEvents();
                using var shot = Capture(form);
                shot.Save(Path.Combine(screenshots, name + ".png"), ImageFormat.Png);
            }

            // Aktivace z tray zprávou globální zkratky (PF-A beze změny).
            form.Hide();
            SendMessage(view.Handle, GlobalHotKey.MessageId, GlobalHotKey.Identifier, 0);
            UiEvents();
            Check(form.Visible && form.TrayIcon.Visible && form.ActiveView == "Rozcestnik", "Tray activation");

            // RH-019: ruční pořadí položek a skupin.
            Call("SetSortMode", LinkSortMode.Manual);
            Group(first);
            Check(CanReorder() && Shown().SequenceEqual(ids[..4]), "Manual mode keeps stored order");
            Check(view.ReorderItem(ids[2], ids[0], false), "Item order action");
            Check(Shown().SequenceEqual([ids[2], ids[0], ids[1], ids[3]]), "Manual view order");
            Check(view.ReorderItem(ids[2], ids[3], true) && Shown().SequenceEqual([ids[0], ids[1], ids[3], ids[2]]), "Move to last");
            Check(Reload().Links.Select(item => item.Id).Take(4).SequenceEqual([ids[0], ids[1], ids[3], ids[2]]) &&
                Reload().Links.Select(item => item.Id).Order().SequenceEqual(ids.Order()), "Restart order and IDs");
            Check(view.ReorderGroup(third, first) && view.ReorderGroup(first, second, after: true), "Group order actions");
            string[] groupOrder = [third, second, first];
            Check(Reload().Groups.Select(group => group.Id).SequenceEqual(groupOrder) &&
                Field<Control>("_groupsPanel").Controls.OfType<Button>().Select(b => (string)b.Tag!).Skip(2).SequenceEqual(groupOrder),
                "Group order persisted and shown");
            Check(!view.ReorderItem(ids[0], ids[4], false), "No cross-group drop");

            search.Text = "a";
            UiEvents();
            Check(!CanReorder() && !view.ReorderItem(ids[0], ids[1], true), "Search disables reorder");
            search.Clear(); UiEvents();
            Call("SetSortMode", LinkSortMode.NameDescending);
            Check(!CanReorder() && Shown().SequenceEqual([ids[3], ids[2], ids[1], ids[0]]), "Automatic sort disables reorder");
            Call("SetSortMode", LinkSortMode.Manual);
            Check(Shown().SequenceEqual([ids[0], ids[1], ids[3], ids[2]]), "Manual order restored exactly");
            using (var settings = new SettingsDialog(ItemViewMode.Tiles, LinkSortMode.Manual, links))
            {
                typeof(SettingsDialog).GetMethod("Confirm", flags)!.Invoke(settings, null);
                Check(settings.SelectedSortMode == LinkSortMode.Manual, "Settings keep manual sort");
            }
            Group(LinkGroups.RecentId);
            Check(!CanReorder(), "History not reorderable");
            Group(LinkGroups.AllId);
            Check(!CanReorder(), "Favorites not reorderable");

            // Běžné otevírání beze změny, tah z karty položku nespustí.
            Group(first);
            int launches = 0;
            view.Launch = _ => launches++;
            view.HandleItemClick(Field<List<LinkItem>>("_displayedItems")[0], Keys.None);
            Check(launches == 1 && Reload().Links.Single(item => item.Id == ids[0]).RecentRank == 1, "Plain click opens");
            Call("SetSortMode", LinkSortMode.NameAscending);
            ItemCard card = cards[0];
            var mouse = typeof(Control);
            Point inside = new(card.Width / 3, card.Height / 2);
            mouse.GetMethod("OnMouseDown", flags)!.Invoke(card, [new MouseEventArgs(MouseButtons.Left, 1, inside.X, inside.Y, 0)]);
            mouse.GetMethod("OnMouseMove", flags)!.Invoke(card, [new MouseEventArgs(MouseButtons.Left, 0, inside.X + 30, inside.Y, 0)]);
            mouse.GetMethod("OnClick", flags)!.Invoke(card, [EventArgs.Empty]);
            Check(launches == 1, "Drag start does not open");
            Call("SetSortMode", LinkSortMode.Manual);

            // RH-022: Ctrl/Shift výběr, žádné spouštění, zrušení při změně pohledu.
            LinkItem[] visible = Field<List<LinkItem>>("_displayedItems").ToArray();
            view.HandleItemClick(visible[0], Keys.Control);
            view.HandleItemClick(visible[2], Keys.Shift);
            Check(Selected().SetEquals(visible.Take(3).Select(item => item.Id)) && launches == 1 &&
                Field<RoundedButton>("_bulkButton").Text == "Vybráno: 3", "Ctrl and Shift selection");
            view.HandleItemClick(visible[1], Keys.None);
            Check(Selected().Count == 2 && launches == 1, "Click toggles while selecting");
            view.HandleItemClick(visible[1], Keys.None);
            cards[3].DropEdge = 2;
            Shot("dark-tiles-1280-selection");
            cards[3].DropEdge = 0;
            typeof(Form1).GetMethod("ProcessCmdKey", flags)!.Invoke(view, [new Message(), Keys.Escape]);
            Check(Selected().Count == 0 && form.Visible, "Escape clears selection first");
            view.HandleItemClick(visible[0], Keys.Control);
            search.Text = "e"; UiEvents();
            Check(Selected().Count == 0, "Filter clears selection");
            search.Clear(); UiEvents();
            view.HandleItemClick(visible[0], Keys.Control);
            Group(second);
            Check(Selected().Count == 0, "Group change clears selection");

            // Hromadné akce: jeden zápis, oblíbené, přesun, zablokovaný zápis, odstranění.
            Group(first);
            view.HandleItemClick(visible[0], Keys.Control);
            view.HandleItemClick(visible[1], Keys.Control);
            view.HandleItemClick(visible[3], Keys.Control);
            DateTime before = File.GetLastWriteTimeUtc(links);
            Call("BulkFavorite", true);
            Check(Reload().Links.Where(item => item.Favorite).Select(item => item.Id).Order()
                .SequenceEqual(new[] { ids[0], ids[1], ids[2] }.Order()) && Selected().Count == 0, "Bulk favorite");
            using (var dismiss = new System.Windows.Forms.Timer { Interval = 30 })
            {
                dismiss.Tick += (_, _) =>
                {
                    nint dialog = GetActiveWindow();
                    if (dialog != 0 && dialog != form.Handle) SendMessage(dialog, 0x0010, 0, 0);
                };
                dismiss.Start();
                view.HandleItemClick(visible[0], Keys.Control);
                view.HandleItemClick(visible[1], Keys.Control);
                byte[] original = File.ReadAllBytes(links);
                var data = Field<AppData>("_appData");
                using (File.Open(links, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    Call("BulkMove", second);
                    Check(!view.ReorderItem(ids[3], ids[0], false), "Blocked reorder");
                }
                Check(original.SequenceEqual(File.ReadAllBytes(links)) && data.Links.Count(item => item.GroupId == first) == 4 &&
                    Shown().SequenceEqual([ids[0], ids[1], ids[3], ids[2]]) && Selected().Count == 2, "Blocked bulk save rolls back");
            }
            Call("BulkMove", second);
            var moved = Reload();
            Check(moved.Links.Count(item => item.GroupId == second) == 3 && moved.Links.Single(item => item.Id == ids[0]).Favorite &&
                moved.Links.Single(item => item.Id == ids[0]).RecentRank == 1 && moved.Links.Select(item => item.Id).Order().SequenceEqual(ids.Order()),
                "Bulk move keeps IDs, favorites and history");
            Group(first);
            Check(Shown().SequenceEqual([ids[3], ids[2]]), "Moved items left the group");
            form.Size = new(980, 720);
            form.SetTheme(HubTheme.Light);
            Field<Button>("_listViewButton").PerformClick();
            view.HandleItemClick(Field<List<LinkItem>>("_displayedItems")[1], Keys.Control);
            Shot("light-list-980-selection");

            // Odstranění: odmítnutí, potvrzení s počtem, historie a skutečný soubor.
            view.Launch = _ => launches++;
            Call("OpenItem", Field<List<LinkItem>>("_displayedItems")[1]);
            Check(Reload().Recent.First().Id == ids[2], "History setup");
            string? prompt = null;
            view.BulkDeletePrompt = count => { prompt = $"{count}"; return DialogResult.No; };
            Check(Selected().SetEquals([ids[2]]), "Selection kept for delete");
            Call("BulkDelete");
            Check(prompt == "1" && Reload().Links.Any(item => item.Id == ids[2]), "Delete declined");
            view.BulkDeletePrompt = _ => DialogResult.Yes;
            Call("BulkDelete");
            var deleted = Reload();
            Check(deleted.Links.All(item => item.Id != ids[2]) && deleted.Recent.All(item => item.Id != ids[2]) &&
                deleted.Recent.First().Id == ids[0] && File.Exists(realFile), "Delete keeps disk file and history consistent");
            form.SetTheme(HubTheme.Dark);
            Group(second);
            Field<Button>("_condensedViewButton").PerformClick();
            view.HandleItemClick(Field<List<LinkItem>>("_displayedItems")[0], Keys.Control);
            Shot("dark-condensed-980-selection");
            Call("ClearBulkSelection");

            // Export/import přenosovým modelem do jinak seřazených dat.
            AppData saved = Reload();
            var portable = JsonSerializer.Deserialize<RozcestnikPortable>(
                JsonSerializer.Serialize(RozcestnikTransfer.ToPortable(saved), RozcestnikTransfer.PayloadJson), RozcestnikTransfer.PayloadJson)!;
            RozcestnikTransfer.Validate(portable);
            AppData scrambled = LinkStore.ParseCurrent(LinkStore.Serialize(saved));
            scrambled.Links.Reverse(); scrambled.Groups.Reverse(); scrambled.Settings.SortMode = LinkSortMode.NameAscending;
            var plan = RozcestnikRestorePlanner.Plan("pfb", scrambled, portable, RestoreMode.Replace, [], new PathRemapper([]));
            Check(plan.Conflicts.Count == 0 && plan.Candidate.Settings.SortMode == LinkSortMode.Manual &&
                plan.Candidate.Links.Select(item => (item.Id, item.GroupId, item.Favorite, item.RecentRank))
                    .SequenceEqual(saved.Links.Select(item => (item.Id, item.GroupId, item.Favorite, item.RecentRank))) &&
                plan.Candidate.Groups.Select(group => group.Id).SequenceEqual(groupOrder) && saved.SchemaVersion == 4,
                "Export/import keeps order and state");

            // Malý průchod Backup V2: publikace, změna pořadí, obnova a restart.
            string[] publishedLinks = saved.Links.Select(item => item.Id).ToArray();
            var v2 = composition.V2!;
            var review = v2.InspectSelection([BackupComponentIds.Rozcestnik]);
            Check(Pooled(() => v2.Publish(review, false, null)).State == V2PublicationState.Verified, "Publish");
            Check(view.ReorderItem(ids[4], ids[0], false) && view.ReorderGroup(first, third), "Change after publish");
            form.OpenModule(HubHeader.SettingsId);
            ((HubButton)form.Controls.Find("SettingsSection4", true).Single()).PerformClick();
            Pooled(() => v2.Verify(review.File, CancellationToken.None));
            var restore = Pooled(() => v2.Preview(review.File, [BackupComponentIds.Rozcestnik], RestoreMode.Replace, false, []));
            try
            {
                var result = OnUi(() => v2.ApplyAsync(restore, restore.ConfirmationHash, CancellationToken.None));
                Check(result.Transaction.Outcome == RestoreOutcome.Committed, "Restore");
            }
            finally { Pooled(async () => { await restore.DisposeAsync(); return 0; }); }
            Check(OnUi(() => v2.RestartAsync()), "Controlled restart");
            Pump(() => form.IsDisposed);
            var restored = Reload();
            Check(restored.Links.Select(item => item.Id).SequenceEqual(publishedLinks) &&
                restored.Groups.Select(group => group.Id).SequenceEqual(groupOrder) && restored.Settings.SortMode == LinkSortMode.Manual &&
                restored.Links.Select(item => (item.Id, item.GroupId, item.Favorite, item.RecentRank))
                    .SequenceEqual(saved.Links.Select(item => (item.Id, item.GroupId, item.Favorite, item.RecentRank))) &&
                restored.Links.Count(item => item.Favorite) == 2, "V2 restores order and state");
            var next = ShellComposition.Start(paths, links);
            module = new RozcestnikModule(next.Lifecycle.EnterWriter, links);
            form = next.CreateShell(module);
            form.Size = new(1280, 820);
            form.SetTheme(HubTheme.Light);
            form.Show();
            form.OpenModule("Rozcestnik"); UiEvents();
            view = (Form1)module.Screen;
            Group(second);
            Check(Shown().SequenceEqual(restored.Links.Where(item => item.GroupId == second).Select(item => item.Id)), "Restart shows manual order");
            Field<Button>("_gridViewButton").PerformClick();
            Shot("light-tiles-1280-restored");
        }
        finally
        {
            if (!form.IsDisposed) { form.TrayIcon.ContextMenuStrip!.Items[4].PerformClick(); Pump(() => form.IsDisposed); }
        }
    }
}
