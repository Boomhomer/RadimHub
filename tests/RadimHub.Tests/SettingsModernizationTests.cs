using System.Drawing.Imaging;
using System.Reflection;
using RadimHub.Contracts;
using RadimHub.Controls;
using RadimHub.Core;
using RadimHub.Shell;
using RadimHub.Shell.UI;

// SET-A to SET-F: targeted checks and screenshots of the Settings and Home modernization over small isolated profiles.
internal static partial class RadimNexusTests
{
    internal static void RegisterSettingsModernization(Action<string, Action> run, string? screenshots)
    {
        run("SET-A: flat menu, sections and immediately saved options", SettingsForm);
        run("SET-A: Settings visuals in both themes, normal and narrow window", () => SettingsVisuals(screenshots));
        run("SET-11: changelog parser skips unreleased sections and never invents dates", ChangelogParser);
        run("SET-D: O aplikaci overview, history and visuals in both themes", () => AboutPage(screenshots));
        run("SET-E: the four home layouts in both themes, normal and narrow window", () => HomeLayoutShots(screenshots));
        run("SET-E: dock launches modules, scrolls on its own, stays at the bottom and returns its tiles", DockBehavior);
        run("SET-F: shared panel scroll - wheel under the pointer, value controls untouched, position kept", PanelScrollRules);
        run("SET-F: Dashboard panel, InfoCenter and Settings scroll on their own with fixed headers", () => IndependentPanels(screenshots));
        run("SET-R11–R16: Home typography, Mastermind group, animated toggle, softer tint and Dashboard rows", () => SetRHome(screenshots));
    }

    private static void SetRHome(string? screenshots)
    {
        foreach (bool dark in new[] { true, false })
        {
            using var tinted = new HomeShell(new() { Tinted = true }, dark, new Size(1280, 860));
            tinted.Form.ChangeSettingsLayout(HomeLayoutKind.EditorialWorkspace);
            Settle(tinted.Home);
            Shot(tinted.Form, screenshots, $"set-r15-tinted-{(dark ? "dark" : "light")}");
        }
        // R11/R12: a step larger editorial rows and dock labels; the dock glyph keeps its size.
        var line = new HomeCardMetrics(new(), CardPresentation.Line);
        var dockMetrics = new HomeCardMetrics(new(), CardPresentation.Dock);
        float tier = line.Tier;
        Check(ModuleCard.EditorialIcon(line) == 28 + 4 * tier && ModuleCard.EditorialTitle(line) == 17 + 2 * tier &&
            ModuleCard.EditorialBody(line) == 14 + tier && dockMetrics.DockFont == 12f + tier && dockMetrics.DockIcon == 36 + 8 * tier, "R11/R12 sizes");

        // R13: one source of the groups; in the dock Mastermind sits with Archivist, a separator before it.
        Check(HubHome.Category("Mastermind") == "Katalogy a sbírky" && HubHome.Category("Archivist") == "Katalogy a sbírky" &&
            HubHome.Category("AddressBook") == "Organizace a plánování" &&
            HubHome.Category("Harvester") == "Pracovní nástroje", "R13 category");
        using (var shell = new HomeShell(new() { Tinted = true }, dark: true, new Size(1280, 860)))
        {
            HubHome home = shell.Home;
            // R15: the tint lies between the canvas and the former full hover tone.
            var palette = ShellPalette.For(HubTheme.Dark);
            Color tint = HubHome.Tint(palette);
            bool Between(int a, int t, int b) => t >= Math.Min(a, b) && t <= Math.Max(a, b);
            Check(home.BackColor == tint && tint != palette.Hover && Between(palette.Canvas.R, tint.R, palette.Hover.R) &&
                Between(palette.Canvas.G, tint.G, palette.Hover.G) && Between(palette.Canvas.B, tint.B, palette.Hover.B), "R15 tint " + tint);

            shell.Form.ChangeSettingsLayout(HomeLayoutKind.ApplicationDock);
            Settle(home);
            PlannedModuleCard Planned(string id) => home.PlannedCards.Single(c => c.Module.Id == id);
            var mastermind = home.Cards.Single(c => c.Module.Id == "Mastermind");
            var address = Planned("AddressBook");
            var archivist = home.Cards.Single(c => c.Module.Id == "Archivist");
            var separators = home.DockBar.Separators;
            Check(!home.DockBar.HorizontalScroll.Visible, "R12 the larger labels still fit the dock at 1280 px");
            Check(!separators.Any(x => x > mastermind.Right && x < archivist.Left) && separators.Any(x => x > address.Right && x < mastermind.Left),
                $"R13 dock order: {address.Left}/{mastermind.Left}/{archivist.Left} separators {string.Join(",", separators)}");

            // R16: a Dashboard row has the identity bar on the left and no artwork over the text on the right.
            shell.Form.ChangeSettingsLayout(HomeLayoutKind.DashboardWorkspace);
            Settle(home);
            ModuleCard card = home.Cards.First(c => c.Module.Id != "ShellSettings");
            Check(card.Presentation == CardPresentation.Row && card.Metrics.RowIcon is >= 32 and <= 44, "R16 row metrics");
            using var bitmap = new Bitmap(card.Width, card.Height);
            card.DrawToBitmap(bitmap, new Rectangle(Point.Empty, card.Size));
            float scale = card.DeviceDpi / 96f;
            Color bar = bitmap.GetPixel((int)(3 * scale), card.Height / 2), ink = card.VisualProfile.Ink(palette);
            Check(Math.Abs(bar.R - ink.R) + Math.Abs(bar.G - ink.G) + Math.Abs(bar.B - ink.B) < 40, $"R16 bar {bar} vs {ink}");
            Color surface = card.VisualProfile.Surface(palette, false, false);
            int differing = 0, total = 0;
            for (int x = card.Width * 3 / 4; x < card.Width - (int)(8 * scale); x += 2)
                for (int y = (int)(6 * scale); y < card.Height - (int)(6 * scale); y += 2, total++)
                {
                    Color c = bitmap.GetPixel(x, y);
                    if (Math.Abs(c.R - surface.R) + Math.Abs(c.G - surface.G) + Math.Abs(c.B - surface.B) > 60) differing++;
                }
            Check(differing < total / 20, $"R16 artwork or text in the right quarter: {differing}/{total}");
        }

        // R14: Checked changes at once, the knob follows in about 160 ms and the timer stops afterwards.
        using var form = new Form { Size = new(300, 120), StartPosition = FormStartPosition.Manual, Location = new(40, 40) };
        var toggle = new FluentToggle { Text = "Test", Location = new(10, 10), Size = new(200, 30) };
        form.Controls.Add(toggle);
        form.Show(); UiEvents();
        var type = typeof(FluentToggle);
        bool Animating() => (bool)type.GetProperty("Animating", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(toggle)!;
        float Position() => (float)type.GetProperty("Position", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(toggle)!;
        bool enabled = (bool)type.GetProperty("AnimationsEnabled", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;
        int changes = 0;
        toggle.CheckedChanged += (_, _) => changes++;
        ClickBox(toggle);
        Check(toggle.Checked && changes == 1, "R14 Checked is immediate");
        if (enabled) Check(Animating() && Position() < 1, "R14 animation started at " + Position());
        var wait = System.Diagnostics.Stopwatch.StartNew();
        while ((Animating() || Position() < 1) && wait.ElapsedMilliseconds < 2000) { UiEvents(); Thread.Sleep(5); }
        Check(!Animating() && Position() == 1, "R14 animation settles");
        Check(wait.ElapsedMilliseconds < 1000, "R14 animation takes " + wait.ElapsedMilliseconds + " ms");
        toggle.Checked = false;
        form.Hide();
        for (var hidden = System.Diagnostics.Stopwatch.StartNew(); Animating() && hidden.ElapsedMilliseconds < 100;) { UiEvents(); Thread.Sleep(5); }
        Check(!Animating() && Position() == 0, $"R14 hidden toggle stops: {Animating()} {Position()}");
        Console.WriteLine($"  SET-R14 animations enabled in Windows: {enabled}");
    }

    private static T Named<T>(Control root, string name) where T : Control =>
        (T)root.Controls.Find(name, true).Single();

    private static void Key(Control control, Keys key)
    {
        SendMessage(control.Handle, 0x100, (nint)key, 0);
        SendMessage(control.Handle, 0x101, (nint)key, 0);
        UiEvents();
    }

    private static void ClickBox(CheckBox box)
    {
        typeof(CheckBox).GetMethod("OnClick", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(box, [EventArgs.Empty]);
        UiEvents();
    }

    private static ShellSettings Saved(HomeShell shell) =>
        new ShellSettingsStore(Path.Combine(shell.Temp.Root, "shell")).Load().Settings;

    private static void OpenSettings(MainForm form, string section)
    {
        Named<HubButton>(form, "ShellSettings").PerformClick(); UiEvents();
        Named<HubButton>(form, section).PerformClick(); UiEvents();
    }

    private static void SettingsForm()
    {
        using var shell = new HomeShell(new(), dark: true, new Size(1280, 860));
        var form = shell.Form;
        OpenSettings(form, "SettingsSection1");
        var items = Descendants(form).OfType<SettingsNavItem>().ToArray();
        Check(items.Select(i => i.Text).SequenceEqual(["Vzhled", "Obecné", "Zálohování a údržba", "O aplikaci"]) && items.All(i => i.Icon is not null),
            "Menu order or icons");
        Check(items.Count(i => i.Primary) == 1 && Named<HubButton>(form, "SettingsSection1").Primary, "Active item");
        var menu = Named<Panel>(form, "SettingsMenu");
        int logical = (int)Math.Round(menu.Width * 96f / menu.DeviceDpi);
        Check(logical is >= 190 and <= 250, "Menu width " + logical);

        // Keyboard: arrows move between items, Enter opens the focused one.
        var first = Named<HubButton>(form, "SettingsSection1");
        first.Focus(); UiEvents();
        Key(first, Keys.Down);
        Check(Named<HubButton>(form, "SettingsSection0").Focused, "Down arrow");
        Key(Named<HubButton>(form, "SettingsSection0"), Keys.End);
        Check(items[^1].Focused, "End key");
        Key(items[^1], Keys.Home);
        Check(first.Focused, "Home key");

        // Every option applies at once and is saved; the settings file is what the next start reads.
        var seconds = Named<FluentToggle>(form, "HomeSeconds");
        Check(seconds.Visible && !seconds.Checked, "Seconds default");
        ClickBox(seconds);
        Check(Saved(shell).Appearance?.Seconds == true && shell.Home.Clock is not null, "Seconds not saved");
        var slider = Named<FluentSlider>(form, "HomeTransparency");
        slider.Value = 2; UiEvents();
        Check(shell.Home.Options.Transparency == 50 && Saved(shell).Cards?.Transparency == 50 &&
            Named<Label>(form, "HomeTransparencyValue").Text == "50 %", "Transparency slider");
        var planned = Named<FluentToggle>(form, "HomePlanned");
        Check(planned.Checked, "Planned default");
        ClickBox(planned);
        Check(shell.Home.Options.HidePlanned && Saved(shell).Cards?.HidePlanned == true, "Planned toggle");
        var style = Named<ComboBox>(form, "HomeCardStyle");
        style.Focus(); Key(style, Keys.Down);
        Check(shell.Home.Options.Style == HomeCardStyle.Watermark && shell.Home.Options.Transparency == 50 &&
            shell.Home.Options.HidePlanned, "Card style lost the other card options");
        var theme = Named<ComboBox>(form, "SettingsTheme");
        theme.SelectedIndex = 1; UiEvents();
        Check(Saved(shell).Theme == HubTheme.Light, "Theme not applied and saved");

        // Reopening shows the saved values (the same path as the next start).
        Named<HubButton>(form, "SettingsSection0").PerformClick(); UiEvents();
        Named<HubButton>(form, "SettingsSection1").PerformClick(); UiEvents();
        Check(seconds.Checked && slider.Value == 2 && !planned.Checked && theme.SelectedIndex == 1, "Values not shown again");

        // Obecné: the four independent options keep their defaults and names; the exit info stays visible.
        Named<HubButton>(form, "SettingsSection0").PerformClick(); UiEvents();
        Check(new[] { "TrayMinimize", "TrayClose", "TrayHidden", "TrayStartup" }.All(n => Named<CheckBox>(form, n) is FluentToggle { Checked: false }),
            "Tray defaults");
        Check(Named<Label>(form, "TrayExitInfo").Visible && Named<Label>(form, "TrayExitInfo").Text.Contains("Ukončit RadimNexus"),
            "Exit info");
        ClickBox(Named<CheckBox>(form, "TrayClose"));
        Check(Saved(shell).Tray == new TraySettings(false, true, false), "Tray option not saved independently");
        ClickBox(Named<CheckBox>(form, "TrayClose"));
        Check(Saved(shell).Tray is null or { Minimize: false, Close: false, StartHidden: false }, "Tray option not reset");
    }

    private static void SettingsVisuals(string? screenshots)
    {
        foreach (bool dark in new[] { true, false })
        foreach (var size in new[] { new Size(1280, 860), new Size(900, 640) })
        {
            using var shell = new HomeShell(new(), dark, size);
            var form = shell.Form;
            string suffix = (dark ? "dark" : "light") + "-" + size.Width;
            OpenSettings(form, "SettingsSection1");
            var page = Descendants(form).OfType<SettingsPage>().Single(p => p.Visible);
            var cards = Descendants(page).OfType<SettingsCard>().ToArray();
            Check(cards.Length == 5, "Appearance sections");
            foreach (var card in cards)
            {
                var toggles = Descendants(card).OfType<FluentToggle>().ToArray();
                Check(toggles.Select(t => card.RectangleToClient(t.RectangleToScreen(t.ClientRectangle)).Right).Distinct().Count() <= 1,
                    "Toggles of " + card.Title + " are not aligned");
                Check(Descendants(card).All(c => !c.Visible || card.ClientRectangle.Contains(card.RectangleToClient(c.RectangleToScreen(c.ClientRectangle)))),
                    "A control of " + card.Title + " leaves its section");
            }
            int formWidth = cards[0].Width * 96 / cards[0].DeviceDpi;
            Check(formWidth <= SettingsPage.MaxFormWidth, "Form wider than its maximum: " + formWidth);
            // The focused menu item shows its focus cue.
            SendMessage(form.Handle, 0x128, 0x10002, 0);
            Named<HubButton>(form, "SettingsSection1").Focus(); UiEvents();
            Shot(form, screenshots, "set-a-appearance-" + suffix);
            page.Scroller.AutoScrollPosition = new Point(0, 2000); UiEvents();
            Shot(form, screenshots, "set-a-appearance-end-" + suffix);
            Named<HubButton>(form, "SettingsSection0").PerformClick(); UiEvents();
            Shot(form, screenshots, "set-a-general-" + suffix);
        }
    }

    private static void ChangelogParser()
    {
        const string text = "# X\n\n## Unreleased\n\n- draft\n\n## 2.0.0 – nevydáno\n\n- draft too\n\n" +
            "## 1.2.0 – Nová funkce (2026-12-15)\n\n### Přidáno\n\n- one\n  continued\n- `two`\n\n" +
            "## 1.1.0 — oprava, 2026-11-17\n\n- fix\n\n## 1.0.0\n\n- first\n";
        var entries = ChangelogCatalog.Parse("X", text);
        Check(entries.Select(e => e.Version).SequenceEqual(["1.2.0", "1.1.0", "1.0.0"]), "Versions " + string.Join(",", entries.Select(e => e.Version)));
        Check(entries.All(e => e.Lines.All(l => !l.Contains("draft"))), "Unreleased content shown");
        Check(entries[0].Date == new DateOnly(2026, 12, 15) && entries[0].Title == "Nová funkce", "Title/date: " + entries[0].Title);
        Check(entries[0].Lines.SequenceEqual(["§Přidáno", "•  one continued", "•  two"]), "Lines: " + string.Join("|", entries[0].Lines));
        Check(entries[1].Date == new DateOnly(2026, 11, 17) && entries[1].Title == "oprava", "Second: " + entries[1].Title);
        Check(entries[2].Date is null && entries[2].Title == "", "Undated entry got a date");
        var sorted = ChangelogCatalog.Sort([entries[2], entries[1], entries[0], new("Y", "0.1.0", new(2026, 12, 15), "", [])]);
        Check(sorted.Select(e => e.Component + e.Version).SequenceEqual(["X1.2.0", "Y0.1.0", "X1.1.0", "X1.0.0"]), "Order");
        // One list per component with a CHANGELOG.md of its own.
        string[] bundled = ["Arcade", "ArchiveProcessing", "Backup", "Calendar", "Contracts", "Controls", "Cookbook", "Core", "FileNaming", "Harvester", "Heritage", "ImageProcessing", "Integration", "Mastermind", "Memoir",
            "Pathfinder", "PdfProcessing", "Prism", "Profiles", "Restore", "Scribe", "Shell", "Singularity", "Storage", "Synapse", "XmlFeeds", "XmlProcessing", "XmlWorker"];
        Check(ChangelogCatalog.Available().Order(StringComparer.Ordinal).SequenceEqual(bundled), "Bundled changelogs: " + string.Join(",", ChangelogCatalog.Available()));
        var all = ChangelogCatalog.Load();
        Check(all.Count > 80 && all.All(e => !e.Lines.Any(l => l.Contains("Unreleased", StringComparison.OrdinalIgnoreCase))), "Loaded " + all.Count);
        Check(all.Any(e => e.Component == "Pathfinder" && e.Version == "1.17.0" && e.Date == new DateOnly(2026, 12, 15)), "Pathfinder 1.17.0");
    }

    private static void AboutPage(string? screenshots)
    {
        foreach (bool dark in new[] { true, false })
        foreach (var size in new[] { new Size(1280, 860), new Size(900, 640) })
        {
            using var shell = new HomeShell(new(), dark, size);
            var form = shell.Form;
            string suffix = (dark ? "dark" : "light") + "-" + size.Width;
            OpenSettings(form, "SettingsSection7");
            var about = Named<SettingsAbout>(form, "SettingsAbout");
            Check(about.Visible, "About not shown");
            var versions = Named<Label>(form, "SettingsAboutVersions");
            // SET-R09: the header shows the version only; the module API number is in Technické údaje.
            Check(versions.Visible && versions.Text == "Verze " + ComponentVersion.Of(typeof(MainForm)) &&
                Named<Label>(form, "SettingsAboutApi").Text == "Společné API modulů: " + ModuleApi.Version, "Versions: " + versions.Text);
            var tiles = Descendants(about).OfType<AboutTile>().ToArray();
            var components = tiles.Where(t => t.Name.StartsWith("SettingsComponent", StringComparison.Ordinal)).ToArray();
            Check(components.Length == 17 && components.Single(t => t.DisplayName == "Shell").Version == ComponentVersion.Of(typeof(MainForm)) &&
                components.Single(t => t.DisplayName == "Controls").Version == ComponentVersion.Of(typeof(FluentToggle)), "Component tiles");
            var modules = tiles.Where(t => t.Name.StartsWith("SettingsModule", StringComparison.Ordinal)).ToArray();
            Check(modules.Select(t => t.DisplayName).Order(StringComparer.Ordinal).SequenceEqual(
                    ["Calendar", "Heritage", "Mastermind", "Memoir", "Pathfinder", "Prism", "Synapse"]) && modules.Single(t => t.DisplayName == "Pathfinder").Version ==
                ComponentVersion.Of(typeof(RadimHub.Modules.Rozcestnik.RozcestnikModule)), "Module tiles " + string.Join(",", modules.Select(t => t.DisplayName)));
            Shot(form, screenshots, "set-d-overview-" + suffix);
            int columns = components.Select(t => t.Left).Distinct().Count();
            Check(columns == (size.Width >= 1200 ? 3 : 2), "Columns " + columns + " at " + size.Width + ": " +
                string.Join(",", components.Select(t => t.Bounds)) + " flow " + components[0].Parent!.Bounds + " max " + components[0].Parent!.MaximumSize);
            foreach (var grid in Descendants(about).OfType<TileGrid>().Where(g => g.Visible))
                Check(grid.Parent!.Parent!.Height < grid.Height + 160, "Tile section not fitted: card " + grid.Parent.Parent.Height +
                    " body " + grid.Parent.Height + " grid " + grid.Height + " pref " + grid.PreferredSize + " cardpref " + grid.Parent.Parent.PreferredSize + " bodypref " + grid.Parent.PreferredSize + " rows " + string.Join(",", ((TableLayoutPanel)grid.Parent).GetRowHeights()));
            foreach (var card in Descendants(about).OfType<SettingsCard>().Where(c => c.Visible))
                Check(Descendants(card).All(c => !c.Visible || card.ClientRectangle.Contains(card.RectangleToClient(c.RectangleToScreen(c.ClientRectangle)))),
                    "A control of " + card.Title + " leaves its section");
            if (size.Width >= 1200)
            {
                // Narrowing the open window re-flows the tiles to two columns and the sections shrink with them.
                form.Width = 900; UiEvents(); UiEvents();
                int narrow = components.Select(t => t.Left).Distinct().Count();
                var grid = (TileGrid)components[0].Parent!;
                Check(narrow == 2 && grid.Parent!.Parent!.Height < grid.Height + 160 &&
                    grid.Right <= grid.Parent.ClientSize.Width, "Resize to narrow: " + narrow + " columns, grid " + grid.Bounds);
                form.Width = size.Width; UiEvents(); UiEvents();
                Check(components.Select(t => t.Left).Distinct().Count() == 3, "Resize back to wide");
            }
            var page = Descendants(about).OfType<SettingsPage>().First(p => p.Visible);
            page.Scroller.AutoScrollPosition = new Point(0, 2000); UiEvents();
            Shot(form, screenshots, "set-d-overview-end-" + suffix);

            Named<FluentTabControl>(form, "SettingsAboutTabs").SelectedIndex = 1; UiEvents();
            Check(about.Filter.SelectedIndex == 0 && about.Changes is { Count: > 80 }, "History not loaded");
            var headings = about.Entries.Controls.Cast<Control>().Where(c => c.Name.StartsWith("SettingsChange", StringComparison.Ordinal)).ToArray();
            Check(headings.Length == about.Changes!.Count, "All entries shown");
            Check(about.Changes[0].Date >= about.Changes.Where(e => e.Date.HasValue).Max(e => e.Date), "Newest first");
            Check(about.Entries.Controls.Cast<Control>().All(c => c.Right <= about.Entries.Parent!.ClientSize.Width + 1), "Entry wider than its card");
            Shot(form, screenshots, "set-d-history-" + suffix);
            about.Filter.SelectedItem = "Pathfinder"; UiEvents();
            headings = about.Entries.Controls.Cast<Control>().Where(c => c.Name.StartsWith("SettingsChange", StringComparison.Ordinal)).ToArray();
            Check(headings.Length == about.Changes.Count(e => e.Component == "Pathfinder") && headings[0].Text == "Pathfinder  " + about.Changes.First(e => e.Component == "Pathfinder").Version &&
                Named<Label>(form, "SettingsChangelogCount").Text.Contains("vydaných verzí"), "Filter: " + headings.Length);
            Shot(form, screenshots, "set-d-history-pathfinder-" + suffix);
        }
    }

    private static void HomeLayoutShots(string? screenshots)
    {
        foreach (bool dark in new[] { true, false })
        foreach (var size in new[] { new Size(1280, 860), new Size(900, 640) })
        {
            using var shell = new HomeShell(new() { Notes = true }, dark, size);
            var form = shell.Form;
            shell.Home.SetSources(SyntheticSources(DateOnly.FromDateTime(DateTime.Now), DateTimeOffset.Now));
            foreach (HomeLayoutKind layout in HomeLayoutCatalog.All.Select(e => e.Kind))
            {
                form.ChangeSettingsLayout(layout);
                shell.Home.AutoScrollPosition = Point.Empty; Settle(shell.Home);
                Check(shell.Home.Mode == layout, "Layout not applied");
                Shot(form, screenshots, $"set-e-{layout}-{(dark ? "dark" : "light")}-{size.Width}");
            }
        }
    }

    private static void DockBehavior()
    {
        using var shell = new HomeShell(new() { Notes = true }, dark: true, new Size(900, 640));
        var form = shell.Form;
        HubHome home = shell.Home;
        form.ChangeSettingsLayout(HomeLayoutKind.ApplicationDock);
        home.AutoScrollPosition = Point.Empty; Settle(home);
        HomeDockBar dock = home.DockBar;
        Check(dock.Visible && home.Cards.All(card => card.Parent == dock) && home.PlannedCards.All(card => card.Parent == dock), "Tiles not in the dock");
        Check(dock.HorizontalScroll.Visible && !home.HorizontalScroll.Visible, "Narrow dock does not scroll on its own");
        Check(dock.Separators.Count >= 2 && home.PlannedCards.All(card => !card.CanSelect), "Separators or inactive placeholders");

        // The wheel over the dock scrolls it sideways; the home stays where it is.
        int homeScroll = home.AutoScrollPosition.Y;
        SendMessage(dock.Handle, 0x020A, unchecked((nint)((-120 << 16) & 0xFFFF0000)), 0);
        UiEvents();
        Check(dock.AutoScrollPosition.X < 0 && home.AutoScrollPosition.Y == homeScroll, "Wheel did not scroll the dock: " + dock.AutoScrollPosition);
        dock.AutoScrollPosition = Point.Empty; UiEvents();

        // Focus on the last tile scrolls it into view inside the dock.
        ModuleCard settings = dock.Controls.OfType<ModuleCard>().OrderBy(card => card.Left).Last();
        form.ActiveControl = settings; UiEvents();
        Check(settings.Focused && settings.Left >= 0 && settings.Right <= dock.ClientSize.Width, $"Focused tile not scrolled into view: {settings.Bounds} in {dock.ClientSize}");
        dock.AutoScrollPosition = Point.Empty; UiEvents();

        // The home scrolls under the fixed dock.
        if (home.VerticalScroll.Visible)
        {
            int top = dock.Top;
            SendMessage(home.Handle, 0x0115, 3, 0); UiEvents(); // SB_PAGEDOWN
            Check(home.AutoScrollPosition.Y < 0 && dock.Top == top && dock.Bottom == home.ClientSize.Height, "Dock moved with the home scroll");
            home.AutoScrollPosition = Point.Empty; Settle(home);
        }

        // A tile opens its module like the home card.
        ModuleCard calendar = home.Cards.Single(card => card.Module.Id == "Kalendar");
        calendar.PerformClick(); UiEvents();
        Check(form.ActiveModuleId == "Kalendar", "Dock tile did not open Calendar");
        form.ShowHome(); UiEvents();

        // Another layout takes the tiles back to the home.
        form.ChangeSettingsLayout(HomeLayoutKind.ClassicGrid); Settle(home);
        Check(!dock.Visible && dock.Controls.Count == 0 && home.Cards.All(card => card.Parent == home && card.Visible), "Tiles not returned");
    }

    private static void Wheel(Control control, int delta)
    {
        var screen = control.PointToScreen(new Point(control.Width / 2, control.Height / 2));
        SendMessage(control.Handle, 0x020A, unchecked((nint)((delta << 16) & 0xFFFF0000)), (nint)((screen.Y << 16) | (screen.X & 0xFFFF)));
        UiEvents();
    }

    private static void PanelScrollRules()
    {
        using var form = new Form { ClientSize = new(400, 300), StartPosition = FormStartPosition.Manual, Location = new(20, 20) };
        var panel = new Panel { Dock = DockStyle.Fill };
        var other = new TextBox { Dock = DockStyle.Top };
        var combo = new FluentComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Location = new(10, 10), Width = 200 };
        combo.Items.AddRange(["A", "B", "C"]);
        combo.SelectedIndex = 1;
        var tall = new Label { Location = new(10, 60), Size = new(100, 1200), Text = "obsah" };
        panel.Controls.AddRange([combo, tall]);
        form.Controls.AddRange([panel, other]);
        PanelScroll.Attach(panel);
        Check(PanelScroll.IsAttached(panel) && panel.AutoScroll, "Not attached");
        form.Show(); other.Focus(); UiEvents();
        Check(panel.VerticalScroll.Visible && !panel.HorizontalScroll.Visible, "Scroll bar only when needed");
        Wheel(combo, -120);
        Check(combo.SelectedIndex == 1 && panel.AutoScrollPosition.Y < 0, $"Wheel over an unfocused combo: index {combo.SelectedIndex}, scroll {panel.AutoScrollPosition}");
        Wheel(tall, -120);
        int y = panel.AutoScrollPosition.Y;
        Check(y < 0, "Wheel over a label did not scroll the panel");
        panel.Visible = false; UiEvents();
        panel.AutoScrollPosition = Point.Empty;
        panel.Visible = true; UiEvents(); UiEvents();
        Check(panel.AutoScrollPosition.Y == y, $"Position not kept: {panel.AutoScrollPosition.Y} vs {y}");
        Check(PanelScroll.IsAttached(new ModuleSidebarStack()), "Module sidebars do not use the shared scroll");
        form.Close();
    }

    private static void IndependentPanels(string? screenshots)
    {
        foreach (bool dark in new[] { true, false })
        {
            using var shell = new HomeShell(new() { Notes = true, InfoCenter = true }, dark, new Size(1600, 760));
            var form = shell.Form;
            HubHome home = shell.Home;
            form.ChangeSettingsLayout(HomeLayoutKind.DashboardWorkspace);
            home.AutoScrollPosition = Point.Empty; Settle(home);
            Panel side = home.AppPanel;
            Check(side.Visible && home.Cards.All(card => card.Parent == side) && PanelScroll.IsAttached(side), "Dashboard panel");
            Check(side.VerticalScroll.Visible, "Dashboard panel does not scroll at 760 px");
            // The wheel over a tile scrolls the panel, not the home.
            int homeY = home.AutoScrollPosition.Y;
            Wheel(home.Cards[0], -240);
            Check(side.AutoScrollPosition.Y < 0 && home.AutoScrollPosition.Y == homeY, $"Panel wheel: side {side.AutoScrollPosition}, home {home.AutoScrollPosition}");
            int sideY = side.AutoScrollPosition.Y;
            Shot(form, screenshots, "set-f-dashboard-panel-" + (dark ? "dark" : "light"));
            // The home scrolls without moving the panel.
            if (home.VerticalScroll.Visible)
            {
                SendMessage(home.Handle, 0x0115, 3, 0); UiEvents();
                Check(home.AutoScrollPosition.Y < 0 && side.Top == 0 && side.Height == home.ClientSize.Height && side.AutoScrollPosition.Y == sideY,
                    "Panel moved with the home");
                home.AutoScrollPosition = Point.Empty; Settle(home);
            }
            // A round trip through another layout and a module keeps the panel position.
            form.ChangeSettingsLayout(HomeLayoutKind.ClassicGrid); Settle(home);
            Check(!side.Visible && home.Cards.All(card => card.Parent == home), "Tiles not returned from the panel");
            form.ChangeSettingsLayout(HomeLayoutKind.DashboardWorkspace); Settle(home);
            Check(side.Visible && home.Cards.All(card => card.Parent == side), "Panel not restored");

            // InfoCenter: the title row stays, the content scrolls.
            var info = Named<Panel>(form, "InfoCenterScroll");
            var hide = Named<HubButton>(form, "HideInfoCenter");
            Check(info.Visible && PanelScroll.IsAttached(info), "InfoCenter scroll");
            // Today's InfoCenter content fits even the minimum window (600 px) at 100 %; overflow happens with
            // more cards or larger text scaling, so the test enlarges the scroll extent to exercise it.
            Point hideAt = hide.Location;
            info.AutoScrollMinSize = new Size(0, info.Height + 400); UiEvents();
            Check(info.VerticalScroll.Visible, "InfoCenter cannot scroll");
            Wheel(info, -360);
            Check(info.AutoScrollPosition.Y < 0 && hide.Location == hideAt && hide.Bottom <= info.Top + 2, "InfoCenter header moved");
            Shot(form, screenshots, "set-f-infocenter-" + (dark ? "dark" : "light"));

            // Settings: the page keeps its position when another section is shown and back.
            OpenSettings(form, "SettingsSection1");
            var page = Descendants(form).OfType<SettingsPage>().Single(p => p.Visible);
            Check(PanelScroll.IsAttached(page.Scroller) && PanelScroll.IsAttached(Named<Panel>(form, "SettingsMenu")), "Settings panels");
            page.Scroller.AutoScrollPosition = new Point(0, 300); UiEvents();
            int pageY = page.Scroller.AutoScrollPosition.Y;
            Named<HubButton>(form, "SettingsSection0").PerformClick(); UiEvents();
            Named<HubButton>(form, "SettingsSection1").PerformClick(); UiEvents(); UiEvents();
            Check(pageY < 0 && page.Scroller.AutoScrollPosition.Y == pageY, $"Settings position: {page.Scroller.AutoScrollPosition.Y} vs {pageY}");
        }
    }

    private static void Shot(Form form, string? screenshots, string name)
    {
        if (screenshots is null) return;
        Directory.CreateDirectory(screenshots);
        form.Refresh(); UiEvents();
        ShellUiTests.Capture(form, Path.Combine(screenshots, name + ".png"));
    }
}
