using System.Drawing.Imaging;
using RadimHub.Contracts;
using RadimHub.Core;
using RadimHub.Shell.UI;

/// <summary>
/// MEM-01A/B (RH-079): Classic Grid arrangement (ADX-F04) and Settings as a full tab (ADX-F05). Temporary data only.
/// </summary>
internal static partial class RadimNexusTests
{
    internal static void RegisterMemoirShell(Action<string, Action> run, string? screenshots)
    {
        run("MEM-01A: Classic Grid – categories in rows on one column grid, uniform cards, placeholders hidden, no overlap", ClassicGridOrder);
        run("MEM-01B: Settings tab – one instance from Home and header, switching keeps section, Esc, Ctrl+W, middle click, reopen on Vzhled", SettingsTab);
        if (screenshots is not null)
            run("MEM-01A: capture Classic Grid with the Classic style", () => ClassicGridShots(screenshots));
    }

    private static void ClassicGridOrder() => WithLayoutShell((t, _) =>
    {
        foreach (bool hide in new[] { false, true })
        foreach (var (width, height) in new[] { (1000, 700), (1280, 860), (1920, 1080) })
        {
            t.Form.ChangeSettingsLayout(HomeLayoutKind.DashboardWorkspace); // switching away and back must not change anything
            t.Form.ChangeSettingsLayout(HomeLayoutKind.ClassicGrid);
            t.Home.SetCards(new HomeCards(HomeCardStyle.Classic, HomeCardSize.Standard, HidePlanned: hide));
            t.Form.WindowState = FormWindowState.Normal;
            SetWindowPos(t.Form.Handle, 0, 0, 0, width, height, 0x0004 | 0x0010);
            t.Form.PerformLayout(); t.Home.AutoScrollPosition = Point.Empty; Settle(t.Home);
            string state = $"{width}×{height} {(hide ? "hidden" : "planned")}";
            ModuleCard[] cards = [.. Descendants(t.Home).OfType<ModuleCard>()];
            Check(cards.Select(card => card.Size).Distinct().Count() == 1, "Active cards differ in size at " + state);
            Check(t.Home.PlannedCards.All(card => card.Visible == !hide), "Placeholder visibility ignores the choice at " + state);
            Control[] items = [.. cards, .. t.Home.PlannedCards.Where(card => card.Visible)];
            int[] lefts = [.. cards.Select(card => card.Left).Distinct().Order()];
            int step = lefts.Length > 1 ? lefts[1] - lefts[0] : cards[0].Width;
            Check(items.All(item => (item.Left - lefts[0]) % step == 0 && item.Width == cards[0].Width), "An item is off the card columns at " + state);
            Check(items.All(item => items.All(other => other == item || !item.Bounds.IntersectsWith(other.Bounds))), "Items overlap at " + state);
            Check(items.All(item => item.Right <= t.Home.ClientSize.Width), "An item is clipped at " + state);
            // Headings of the categories placed in one row share their top.
            Label[] headings = [.. t.Home.Controls.OfType<Label>().Where(label => label.Visible)];
            foreach (Label heading in headings)
            {
                Control first = items.Where(item => item.Left == heading.Left && item.Top > heading.Top).MinBy(item => item.Top)!;
                Check(first.Top - heading.Bottom < heading.Height, "A heading is far from its cards at " + state);
            }
            Check(!t.Home.Clock.Bounds.IntersectsWith(Rectangle.Union(items.Select(item => item.Bounds).Aggregate(Rectangle.Union), Rectangle.Empty)) ||
                items.All(item => !item.Bounds.IntersectsWith(t.Home.Clock.Bounds)), "The clock overlaps the cards at " + state);
        }
    });

    private static void SettingsTab() => WithTabs(t =>
    {
        Control Find(string name) => t.Form.Controls.Find(name, true).Single();
        bool Primary(string section) => ((HubButton)Find(section)).Primary;
        t.Card("Kalendar");
        t.Header.SettingsButton.PerformClick(); UiEvents();
        Control settings = Find("SettingsWorkspace");
        Check(t.Form.ActiveView == HubHeader.SettingsId && t.Header.Tab(HubHeader.SettingsId) is { Selected: true }, "Header opened no settings tab");
        Check(Primary("SettingsSection1"), "A new settings instance does not start on Vzhled");
        ((HubButton)Find("SettingsSection4")).PerformClick(); UiEvents();
        Check(Primary("SettingsSection4"), "Section did not change");

        t.Form.ShowHome(); UiEvents();
        Check(t.Header.Tab(HubHeader.SettingsId) is { Selected: false } && !settings.IsDisposed && !settings.Visible, "Home closed the settings");
        Descendants(t.Form).OfType<ModuleCard>().Single(card => card.IsSettings).PerformClick(); UiEvents();
        Check(ReferenceEquals(Find("SettingsWorkspace"), settings) && settings.Visible && Primary("SettingsSection4"), "Home card did not return to the same settings");
        Check(t.Order.Count(id => id == HubHeader.SettingsId) == 1, "Settings tab duplicated");

        t.Tab("Kalendar").PerformClick(); UiEvents();
        Check(t.Form.ActiveView == "Kalendar" && !settings.Visible && !settings.IsDisposed, "Switching to a module closed the settings");
        t.Tab(HubHeader.SettingsId).PerformClick(); UiEvents();
        Check(settings.Visible && Primary("SettingsSection4"), "Settings tab did not return to the kept section");
        t.Header.SettingsButton.PerformClick(); UiEvents();
        Check(settings.Visible && t.Order.Count(id => id == HubHeader.SettingsId) == 1, "A second request toggled or duplicated the settings");

        // Escape returns to the view opened before, the tab stays.
        Check(t.Key(Keys.Escape) && t.Form.ActiveView == "Kalendar" && t.Header.Tab(HubHeader.SettingsId) is not null, "Escape did not return to the module");
        Check(t.Key(Keys.Control | Keys.D3) && t.Form.ActiveView == HubHeader.SettingsId, "Ctrl+3 did not activate the settings tab");

        // Ctrl+W closes the settings like a module tab, the left neighbour becomes active; reopening starts on Vzhled.
        Check(t.Key(Keys.Control | Keys.W), "Ctrl+W not handled in the settings");
        Pump(() => t.Header.Tab(HubHeader.SettingsId) is null);
        Check(settings.IsDisposed && t.Form.ActiveView == "Kalendar", "Ctrl+W did not close the settings tab");
        t.Header.SettingsButton.PerformClick(); UiEvents();
        Check(!ReferenceEquals(Find("SettingsWorkspace"), settings) && Primary("SettingsSection1"), "Reopened settings kept the old instance or section");

        // A middle click on the inactive settings tab closes it and keeps the module active.
        t.Tab("Kalendar").PerformClick(); UiEvents();
        HubTab tab = t.Tab(HubHeader.SettingsId);
        SendMessage(tab.Handle, 0x207, 0x10, 0x000A000A); SendMessage(tab.Handle, 0x208, 0, 0x000A000A);
        Pump(() => t.Header.Tab(HubHeader.SettingsId) is null);
        Check(t.Form.ActiveView == "Kalendar", "Middle click changed the active tab");
        // Home stays without a close action; Ctrl+W on Home is ignored.
        t.Form.ShowHome(); UiEvents();
        Check(!t.Key(Keys.Control | Keys.W) && t.Header.Tab("Kalendar") is not null, "Ctrl+W on Home closed something");
        Check(t.Close("Kalendar"), "Calendar did not close");
    });

    private static void ClassicGridShots(string directory)
    {
        Directory.CreateDirectory(directory);
        WithLayoutShell((t, _) =>
        {
            t.Form.ChangeSettingsLayout(HomeLayoutKind.ClassicGrid);
            foreach (HubTheme theme in new[] { HubTheme.Dark, HubTheme.Light })
            foreach (bool hide in new[] { false, true })
            foreach (var (width, height) in new[] { (1000, 700), (1280, 860), (1920, 1080) })
            {
                t.Form.SetTheme(theme);
                t.Home.SetCards(new HomeCards(HomeCardStyle.Classic, HomeCardSize.Standard, HidePlanned: hide));
                t.Form.WindowState = FormWindowState.Normal;
                SetWindowPos(t.Form.Handle, 0, 0, 0, width, height, 0x0004 | 0x0010);
                t.Form.PerformLayout(); t.Home.AutoScrollPosition = Point.Empty; Settle(t.Home);
                string name = $"mem01a-classic-{width}x{height}-{(hide ? "hidden" : "planned")}-{theme.ToString().ToLowerInvariant()}.png";
                using Bitmap bitmap = Capture(t.Form);
                bitmap.Save(Path.Combine(directory, name), ImageFormat.Png);
            }
            // MEM-01B: the settings tab next to a module tab, in both themes.
            SetWindowPos(t.Form.Handle, 0, 0, 0, 1280, 860, 0x0004 | 0x0010);
            t.Card("Kalendar");
            t.Header.SettingsButton.PerformClick(); UiEvents();
            foreach (HubTheme theme in new[] { HubTheme.Dark, HubTheme.Light })
            {
                t.Form.SetTheme(theme); UiEvents();
                using Bitmap bitmap = Capture(t.Form);
                bitmap.Save(Path.Combine(directory, $"mem01b-settings-tab-{theme.ToString().ToLowerInvariant()}.png"), ImageFormat.Png);
            }
            Check(t.Close("Kalendar", HubHeader.SettingsId), "Tabs did not close");
        });
    }
}
