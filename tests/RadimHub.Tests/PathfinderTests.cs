using System.Drawing.Imaging;
using System.Reflection;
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
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern nint GetActiveWindow();

    internal static void Pathfinder(string? screenshots)
    {
        using var context = new UiContext();
        using var temp = new TestDirectory();
        var paths = new HubPaths(Path.Combine(temp.Root, "hub"));
        string links = Path.Combine(temp.Root, "launcher", "links.json");
        RozcestnikIntegrationTests.CreateFile(links);
        var store = new LinkStore(links);
        var seed = store.LoadOrCreate().Data!;
        Check(!File.ReadAllText(links).Contains("favorite") && !seed.Links.Single().Favorite &&
            !seed.Recent.Any() && !seed.Links.Single().HasLocation, "Legacy schema and command");
        string file = Path.Combine(temp.Root, "Příloha & návrh.txt");
        File.WriteAllText(file, "PF-A");
        foreach (var path in new[] { file, temp.Root, @"\\server\sdílené dokumenty\Čísla & plán.txt" })
        {
            Check(new LinkItem { Path = path }.HasLocation, "Location");
            foreach (bool folder in new[] { false, true })
            {
                var state = folder ? ShellLocationState.NotAFile : ShellLocationState.Ready;
                Check(LinkTarget.OpenLocation(path, new(state, null, null), p => "file " + p, p => "dir " + p)
                    == (folder ? "dir " : "file ") + path, "Explorer path");
            }
        }
        Check(LinkTarget.OpenLocation(file + ".missing") != null, "Missing file");
        seed.Links = Enumerable.Range(0, 22).Select(i => LinkItem.Create($"Projekt {i:00}",
            i == 0 ? file : $"https://example.invalid/{i}", seed.Groups[i % 2].Id,
            ItemIconType.File, i % 2 == 0 ? "blue" : "green")).ToList();
        Check(store.TrySave(seed, out _), "Seed");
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
            var data = Field<AppData>("_appData");
            var items = data.Links;
            var search = Field<TextBox>("_searchBox");
            var cards = Field<List<ItemCard>>("_displayedItemControls");
            void Group(string id)
            {
                Field<Control>("_groupsPanel").Controls.OfType<Button>().Single(b => (string)b.Tag! == id).PerformClick();
                UiEvents();
            }
            void Shot(string name)
            {
                if (screenshots == null) return;
                Directory.CreateDirectory(screenshots);
                UiEvents();
                using var shot = Capture(form);
                shot.Save(Path.Combine(screenshots, name + ".png"), ImageFormat.Png);
            }
            form.Hide();
            SendMessage(view.Handle, GlobalHotKey.MessageId, GlobalHotKey.Identifier, 0);
            UiEvents();
            Check(form.Visible && form.TrayIcon.Visible && form.ActiveView == "Rozcestnik" && cards.Count == 0, "Activation");
            Shot("empty");
            search.Text = "Projekt 0";
            Pump(() => cards.Count == 10);
            Check(!items[1].HasLocation, "Web location");
            foreach (var card in cards.Take(3)) card.Activate(ItemCardPart.Favorite);
            search.Clear();
            Pump(() => cards.Count == 3);
            Check(cards.Select(c => c.Item.GroupId).Distinct().Count() == 2, "Across groups");
            Field<Button>("_gridViewButton").PerformClick();
            Shot("tiles");
            cards[0].Activate(ItemCardPart.Favorite);
            Check(cards.Count == 2 && items.Count == 22, "Remove favorite");
            Group(items[0].GroupId);
            Check(cards.All(c => c.Item.GroupId == items[0].GroupId), "Group");
            form.Size = new(980, 720);
            form.SetTheme(HubTheme.Light);
            Field<Button>("_condensedViewButton").PerformClick();
            Shot("compact");
            if (screenshots != null)
            {
                view.BeginInvoke(() =>
                {
                    var dialog = Application.OpenForms.OfType<GroupManagerDialog>().Single();
                    using var shot = Capture(dialog);
                    shot.Save(Path.Combine(screenshots, "groups.png"), ImageFormat.Png);
                    dialog.Close();
                });
                typeof(Form1).GetMethod("OpenGroupManager", flags)!.Invoke(view, null);
            }
            Group(LinkGroups.AllId);
            int launches = 0;
            view.Launch = _ => launches++;
            view.IncompletePrompt = _ => DialogResult.No;
            void Open(LinkItem item) => typeof(Form1).GetMethod("OpenItem", flags)!.Invoke(view, [item]);
            items[1].IncompleteTarget = true;
            Open(items[1]);
            items[1].IncompleteTarget = false;
            Check(launches == 0 && !data.Recent.Any(), "Rejected open");
            using (var dismiss = new System.Windows.Forms.Timer { Interval = 30 })
            {
                bool failed = false;
                view.Launch = _ => { failed = true; throw new IOException("PF-A"); };
                dismiss.Tick += (_, _) =>
                {
                    // GetActiveWindow only sees this test UI thread.
                    nint dialog = GetActiveWindow();
                    if (dialog != 0 && dialog != form.Handle)
                        SendMessage(dialog, 0x0010, 0, 0);
                };
                dismiss.Start();
                Open(items[1]);
                Check(failed && !data.Recent.Any(), "Failed launch");

                byte[] before = File.ReadAllBytes(links);
                view.Launch = _ => launches++;
                using (File.Open(links, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    Open(items[1]);
                    cards.First().Activate(ItemCardPart.Favorite);
                }
                Check(launches == 1 && !data.Recent.Any() && cards.First().Item.Favorite &&
                    before.SequenceEqual(File.ReadAllBytes(links)), "Blocked save must roll back both actions");
            }
            launches = 0;
            foreach (var item in items)
            {
                Open(item);
                Check(item.RecentRank == 1, $"History save {item.Name}");
                UiEvents();
            }
            Open(items[5]);
            Check(launches == 23 && data.Recent.SequenceEqual(items.Skip(2).Reverse().Prepend(items[5]).Distinct()), "MRU");
            items[5] = items[5].CreateEditedCopy("Přejmenováno", items[5].Path, items[5].GroupId, items[5].IconType, items[5].ColorId);
            items.RemoveAt(2);
            Check(Field<LinkStore>("_linkStore").TrySave(data, out _), "Edit and delete");
            Group(LinkGroups.RecentId);
            Field<Button>("_listViewButton").PerformClick();
            Shot("recent");
            AppData Reload() => new LinkStore(links).LoadOrCreate().Data!;
            void Persisted()
            {
                var saved = Reload();
                Check(saved.Links.Count(i => i.Favorite) == 1 && saved.Recent.Count() == 19 &&
                    saved.Recent.First().Name == "Přejmenováno", "Persistent favorite and history");
            }
            Persisted();
            var v2 = composition.V2!;
            var review = v2.InspectSelection([BackupComponentIds.Rozcestnik]);
            Check(Pooled(() => v2.Publish(review, false, null)).State == V2PublicationState.Verified, "Publish");
            Field<Button>("_sortButton").PerformClick();
            Group(LinkGroups.AllId);
            cards.Single().Activate(ItemCardPart.Favorite);
            var cleared = Reload();
            Check(!cleared.Recent.Any() && !cleared.Links.Any(i => i.Favorite) && cleared.Links.Count == 21 &&
                cleared.Groups.Count == seed.Groups.Count, "Clear");
            form.OpenModule(HubHeader.SettingsId);
            ((HubButton)form.Controls.Find("SettingsSection4", true).Single()).PerformClick();
            Pooled(() => v2.Verify(review.File, CancellationToken.None));
            var plan = Pooled(() => v2.Preview(review.File, [BackupComponentIds.Rozcestnik], RestoreMode.Replace, false, []));
            try
            {
                var result = OnUi(() => v2.ApplyAsync(plan, plan.ConfirmationHash, CancellationToken.None));
                Check(result.Transaction.Outcome == RestoreOutcome.Committed, "Restore");
            }
            finally { Pooled(async () => { await plan.DisposeAsync(); return 0; }); }
            Check(OnUi(() => v2.RestartAsync()), "Controlled restart");
            Pump(() => form.IsDisposed);
            Persisted();
            var next = ShellComposition.Start(paths, links);
            module = new RozcestnikModule(next.Lifecycle.EnterWriter, links);
            form = next.CreateShell(module);
            form.Show();
            form.OpenModule("Rozcestnik"); UiEvents();
            view = (Form1)module.Screen;
            cards = Field<List<ItemCard>>("_displayedItemControls");
            Check(cards.Single().Item.Favorite, "Restart favorites");
            Group(LinkGroups.RecentId);
            Check(cards[0].Item.Name == "Přejmenováno" && Field<List<LinkItem>>("_displayedItems").Count == 19,
                "Restart history");
        }
        finally
        {
            if (!form.IsDisposed) { form.TrayIcon.ContextMenuStrip!.Items[4].PerformClick(); Pump(() => form.IsDisposed); }
        }
    }
}
