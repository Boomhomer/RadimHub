using RadimHub.Contracts;
using RadimHub.Core;
using RadimHub.Shell;
using RadimHub.XmlFeeds;

public static partial class StartupHook
{
    private static async void BeginUpdateSplit(object? sender, EventArgs e)
    {
        if (Application.OpenForms.OfType<MainForm>().FirstOrDefault() is not {} app) return;
        Application.Idle -= BeginUpdateSplit;
        var output = Path.GetFullPath(Environment.GetEnvironmentVariable("RADIMHUB_UX005")!);
        bool restart = Environment.GetEnvironmentVariable("RADIMHUB_UX005_RESTART") == "1";
        try
        {
            var journey = new MappingJourney(app, output);
            if (restart) await journey.RestoreUpdateSplit(app);
            else await journey.VerifyUpdateSplit(app);
            File.WriteAllLines(Path.Combine(output, restart ? "restart.txt" : "result.txt"), journey.Passed);
        }
        catch (Exception error)
        {
            File.WriteAllText(Path.Combine(output, restart ? "restart-failed.txt" : "failed.txt"), error.ToString());
            Environment.ExitCode = 1;
        }
        finally { if (!app.IsDisposed) app.Close(); }
    }

    private sealed partial class MappingJourney
    {
        internal async Task VerifyUpdateSplit(MainForm app)
        {
            await OpenShell();
            var catalog = _scheduler.Catalog;
            Guid outside = Guid.NewGuid(), disabled = Guid.NewGuid();
            await Task.Run(() =>
            {
                catalog.SaveFeed(new(outside, "Mimo skupinu", [new(Guid.NewGuid(), SourceKind.File, _fixture)], []));
                catalog.SaveFeed(new(disabled, "Vypnutý feed", [new(Guid.NewGuid(), SourceKind.File, _fixture)], [], Enabled: false));
            });
            Click(_screen, "NavigateLibrary");
            var grid = Grid(_screen, "FeedLibraryGrid");
            var main = Find<Button>(_screen, "FeedOperations");
            var arrow = Find<Button>(_screen, "FeedUpdateMenu");
            var menu = arrow.ContextMenuStrip!;
            var message = Find<Label>(_screen, "LibraryMessage");
            var group = Find<ComboBox>(_screen, "FilterGroup");
            var filter = Find<TextBox>(_screen, "SearchFeeds");
            await Until(() => grid.RowCount == 4 && main.Enabled, "isolated library ready");
            AssertScope(menu, "All");
            Check(main.AccessibleDescription!.Contains("bez ohledu na filtr", StringComparison.Ordinal), "all tooltip describes scope");
            Check(Field<ToolTip>(Field<Control>(_screen, "_library"), "_updateTip").GetToolTip(main) == main.AccessibleDescription,
                "main tooltip is set");
            Click(_screen, "FeedUpdateMenu");
            Check(menu.Visible && menu.BackColor.GetBrightness() > .5f && arrow.BackColor.GetBrightness() > .5f, "light menu and split");
            menu.Close();
            await CapturePolish(app, "ux005-light");

            int history = catalog.RecentUpdates().Count;
            Pick("Selected");
            grid.ClearSelection();
            Check(!main.Enabled && arrow.Enabled, "empty selection disables only main");
            main.PerformClick();
            Check(catalog.RecentUpdates().Count == history, "scope choice and invalid click enqueue nothing");
            Select(grid, 1, "Dílna Atlas · doplňky");
            Check(catalog.ReadLibrary().Feeds.Single(f => f.Id == _otherFeed).Snapshot == null, "new feed has no snapshot");
            var advanced = (ToolStripMenuItem)menu.Items["AdvancedFeedOperations"]!;
            OpenAdvanced("Selected");
            var selected = (ToolStripMenuItem)advanced.DropDownItems["OperationsSelected"]!;
            Check(selected.DropDownItems["RunCheck"]!.Enabled && !selected.DropDownItems["RunReindex"]!.Enabled &&
                !selected.DropDownItems["RunFull"]!.Enabled, "snapshot guard retained");
            menu.Close();
            await Run(UpdateOperation.IfChanged, [_otherFeed], main.PerformClick);
            Check(catalog.ActiveGeneration(_otherFeed) != null, "standard action acquired and indexed the new feed");

            Pick("Group");
            Check(!main.Enabled && arrow.Enabled, "all-groups filter is not a named group");
            group.SelectedIndex = Enumerable.Range(0, group.Items.Count).Single(index =>
                group.GetItemText(group.Items[index])!.StartsWith("Ukázkové zdroje", StringComparison.Ordinal));
            filter.Text = "Dílna Atlas";
            Check(grid.RowCount == 1 && main.Enabled, "named group with active text filter");
            await Run(UpdateOperation.IfChanged, [_feed, _otherFeed], main.PerformClick);

            Pick("All");
            await Run(UpdateOperation.IfChanged, [_feed, _otherFeed, outside], main.PerformClick);
            Check(catalog.UpdateHistory(disabled).Count == 0, "standard all excludes disabled and ignores both filters");

            Select(grid, 1, "Dílna Atlas · doplňky");
            foreach (var op in new[]{UpdateOperation.Check, UpdateOperation.Fetch, UpdateOperation.Reindex, UpdateOperation.Full})
                await Run(op, [_otherFeed], () =>
                {
                    OpenAdvanced("Selected");
                    var item = selected.DropDownItems[$"Run{op}"]!;
                    Check(item.Enabled, $"eligible advanced operation {op}");
                    item.PerformClick();
                    menu.Close();
                });
            await Run(UpdateOperation.Check, [_feed, _otherFeed], () => AdvancedCheck("Group"));
            await Run(UpdateOperation.Check, [_feed, _otherFeed, outside, disabled], () => AdvancedCheck("All"));

            Pick("Group");
            app.SetTheme(HubTheme.Dark);
            Click(_screen, "FeedUpdateMenu");
            Check(menu.Visible && menu.BackColor.GetBrightness() < .5f && arrow.BackColor.GetBrightness() < .5f, "dark menu and split");
            AssertScope(menu, "Group");
            menu.Close();
            await CapturePolish(app, "ux005-dark");
            File.WriteAllText(Path.Combine(output, "workspace.txt"), _root);
            await _module.ShutdownAsync(CancellationToken.None);
            Passed.Add("Standard selected/group/all, invalid scopes, filtered targets, new feed, queue feedback, menus, four advanced modes and themes");

            void Pick(string scope)
            {
                int count = catalog.RecentUpdates().Count;
                Click(_screen, "FeedUpdateMenu");
                Check(menu.Visible, "arrow opens menu");
                ((ToolStripMenuItem)menu.Items[$"UpdateScope{scope}"]!).PerformClick();
                AssertScope(menu, scope);
                menu.Close();
                Check(catalog.RecentUpdates().Count == count, "choosing a scope never enqueues");
            }

            void OpenAdvanced(string scope)
            {
                Click(_screen, "FeedUpdateMenu");
                advanced.ShowDropDown();
                var scopeMenu = (ToolStripMenuItem)advanced.DropDownItems[$"Operations{scope}"]!;
                Check(scopeMenu.Enabled, "advanced scope available");
                scopeMenu.ShowDropDown();
            }

            void AdvancedCheck(string scope)
            {
                OpenAdvanced(scope);
                ((ToolStripMenuItem)advanced.DropDownItems[$"Operations{scope}"]!).DropDownItems["RunCheck"]!.PerformClick();
                menu.Close();
            }

            async Task Run(UpdateOperation operation, Guid[] expected, Action click)
            {
                await Until(() => _scheduler.Queue().Length == 0, "previous scheduler tickets released");
                var before = catalog.RecentUpdates().Select(x => x.Attempt.Id).ToHashSet();
                message.Text = "";
                click();
                Check(!menu.Visible, "update dispatch does not open a menu");
                await Until(() => message.Text.StartsWith($"Přijato nebo již ve frontě: {expected.Length}", StringComparison.Ordinal),
                    "immediate queue feedback");
                await Until(() =>
                {
                    var jobs = catalog.RecentUpdates().Select(x => x.Attempt).Where(x => !before.Contains(x.Id)).ToArray();
                    return jobs.Length == expected.Length && jobs.All(x => x.Operation == operation && x.Ended != null) &&
                        jobs.Select(x => x.Feed).ToHashSet().SetEquals(expected);
                }, $"exact scheduled {operation} scope");
            }
        }

        internal async Task RestoreUpdateSplit(MainForm app)
        {
            var paths = new HubPaths(File.ReadAllText(Path.Combine(output, "workspace.txt")));
            var host = Field<ModuleHost>(app, "_host");
            SetField(host, "_paths", paths);
            var store = new ShellSettingsStore(paths.ShellDirectory);
            store.Load();
            SetField(app, "_settingsStore", store);
            app.OpenModule("XmlFeedExplorer");
            _module = Field<Dictionary<string, IModule>>(host, "_modules")["XmlFeedExplorer"];
            _screen = _module.Screen;
            var arrow = Find<Button>(_screen, "FeedUpdateMenu");
            var main = Find<Button>(_screen, "FeedOperations");
            await Until(() => arrow.Visible && arrow.Enabled && main.Enabled && main.AccessibleDescription?.Contains("Ukázkové zdroje", StringComparison.Ordinal) == true,
                "saved update scope and group ready after process restart");
            Click(_screen, "FeedUpdateMenu");
            AssertScope(arrow.ContextMenuStrip!, "Group");
            arrow.ContextMenuStrip!.Close();
            await _module.ShutdownAsync(CancellationToken.None);
            Passed.Add("Group and its update scope persisted across published Shell process restart");
        }

        private static void AssertScope(ContextMenuStrip menu, string name)
        {
            var checkedItems = menu.Items.OfType<ToolStripMenuItem>().Where(item => item.Checked).ToArray();
            Check(checkedItems is [var item] && item.Name == "UpdateScope" + name, "exactly one update scope is selected");
        }
    }
}
