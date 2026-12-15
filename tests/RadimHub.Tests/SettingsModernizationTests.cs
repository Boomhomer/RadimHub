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

    private static void Shot(Form form, string? screenshots, string name)
    {
        if (screenshots is null) return;
        Directory.CreateDirectory(screenshots);
        form.Refresh(); UiEvents();
        ShellUiTests.Capture(form, Path.Combine(screenshots, name + ".png"));
    }
}
