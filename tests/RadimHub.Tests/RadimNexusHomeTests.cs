using System.Diagnostics;
using System.Drawing.Imaging;
using RadimHub.Contracts;
using RadimHub.Modules.Kalendar.Data;
using RadimHub.Shell;
using RadimHub.Shell.UI;

/// <summary>
/// RH-066 / RN-03: Command Center home. The clock is driven by a fake <see cref="TimeProvider"/>; the layout runs at
/// several scales through the home's scale hook; Shell scenarios use the real modules with temporary data.
/// </summary>
internal static partial class RadimNexusTests
{
    private static void RegisterHomeLogic(Action<string, Action> run)
    {
        run("RN-03: clock text – Czech date, ISO week at year boundaries, name days incl. days without a name and 29. 2.", ClockText);
    }

    private static void RegisterHome(Action<string, Action> run, string? screenshots)
    {
        run("UI RN-03: clock wakes at the minute and midnight, follows time and zone changes, repaints only on a change", ClockTicks);
        run("UI RN-03: clock runs only on a visible Home in a window that is not minimized and releases timer and events", ClockLifecycle);
        run("UI RN-03: cards show the new descriptions and assembly versions; a card opens or activates one tab", HomeCards);
        run("UI RN-03: categories, clock and the card grid hold at 100–200 % scale, minimum and narrow widths without overlap", HomeLayout);
        if (screenshots is not null) run("UI RN-03: capture the Command Center in both themes, sizes and scales", () => HomeScreenshots(screenshots));
    }

    /// <summary>Settable clock: UTC instant and local zone.</summary>
    private sealed class FakeTime(DateTimeOffset utc, TimeSpan offset) : TimeProvider
    {
        public DateTimeOffset Utc { get; set; } = utc;
        public TimeZoneInfo Zone { get; set; } = ZoneOf(offset);
        public static TimeZoneInfo ZoneOf(TimeSpan offset) =>
            TimeZoneInfo.CreateCustomTimeZone("RN03" + offset.TotalMinutes, offset, "RN-03 test", "RN-03 test");
        public override DateTimeOffset GetUtcNow() => Utc;
        public override TimeZoneInfo LocalTimeZone => Zone;
        /// <summary>Sets the local wall time in the current zone.</summary>
        public void Local(int year, int month, int day, int hour, int minute, double seconds = 0) =>
            Utc = new DateTimeOffset(new DateTime(year, month, day, hour, minute, 0).AddSeconds(seconds), Zone.BaseUtcOffset).ToUniversalTime();
    }

    private static void ClockText()
    {
        void Expect(DateTime local, string time, string date, string detail)
        {
            ClockFace face = ClockFace.For(local);
            Check(face.Time == time && face.Date == date && face.Detail == detail,
                $"{local:yyyy-MM-dd HH:mm}: got '{face.Time}' / '{face.Date}' / '{face.Detail}'");
        }
        var custom = ClockFace.For(new(2026, 12, 24, 21, 53, 59), new(TwelveHour: true, Seconds: true,
            Week: false, NameDays: false, Holidays: false));
        Check(custom is { Time: "09:53:59 PM", Detail: "", Holiday: "" }, "Custom clock options");
        Expect(new(2026, 12, 6, 21, 53, 59), "21:53", "Neděle, 6. prosince 2026", "49. týden · Svátek má Mikuláš");
        Expect(new(2026, 12, 7, 0, 5, 0), "00:05", "Pondělí, 7. prosince 2026", "50. týden · Svátek má Benjamín");
        // ISO 8601 at year boundaries: 2026 has 53 weeks, 1. 1. 2027 still belongs to it; 30. 12. 2024 is week 1 of 2025.
        Expect(new(2026, 12, 31, 23, 59, 0), "23:59", "Čtvrtek, 31. prosince 2026", "53. týden · Svátek má Silvestr");
        Expect(new(2027, 1, 1, 0, 0, 0), "00:00", "Pátek, 1. ledna 2027", "53. týden");
        Expect(new(2027, 1, 4, 8, 0, 0), "08:00", "Pondělí, 4. ledna 2027", "1. týden · Svátek má Diana");
        Expect(new(2024, 12, 30, 12, 0, 0), "12:00", "Pondělí, 30. prosince 2024", "1. týden · Svátek má David");
        // Several names, a day without a name and the leap day, all from the Calendar's single table.
        Expect(new(2026, 12, 24, 18, 0, 0), "18:00", "Čtvrtek, 24. prosince 2026", "52. týden · Svátek mají Adam a Eva");
        Expect(new(2026, 12, 25, 9, 30, 0), "09:30", "Pátek, 25. prosince 2026", "52. týden");
        Expect(new(2028, 2, 29, 7, 0, 0), "07:00", "Úterý, 29. února 2028", "9. týden · Svátek má Horymír");
        Expect(new(2027, 2, 28, 7, 0, 0), "07:00", "Neděle, 28. února 2027", "8. týden · Svátek má Lumír");
        // Every day of a leap and a common year agrees with the Calendar data.
        for (var day = new DateOnly(2027, 12, 1); day <= new DateOnly(2029, 1, 31); day = day.AddDays(1))
        {
            ClockFace face = ClockFace.For(day.ToDateTime(new TimeOnly(12, 0)));
            string week = $"{IsoWeek.Of(day).Week}. týden";
            Check(face.Detail == week || face.Detail == $"{week} · Svátek má {CzechNameDays.Text(day)}" ||
                face.Detail == $"{week} · Svátek mají {CzechNameDays.Text(day)}", "Name day differs from the Calendar on " + day);
            Check(face.Detail == week == (CzechNameDays.Names(day).Count == 0), "Empty name day handled wrongly on " + day);
        }
    }

    private static (Form Window, HubHome Home) StandaloneHome(TimeProvider time, int width = 1280, int height = 860)
    {
        ModuleInfo[] modules =
        [
            new("Rozcestnik", "Pathfinder", "Pracovní odkazy a cesty.", "", "1.14.0", 1),
            new("ImageConverter", "Prism", "Konverze a úpravy obrázků.", "", "0.5.0", 1),
            new("XmlFeedExplorer", "Synapse", "XML feedy a produktová data.", "", "0.6.0", 1),
            new("Kalendar", "Calendar", "Poznámky a plánování.", "", "0.3.0", 1)
        ];
        var window = new Form
        {
            FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, Location = new(40, 40),
            ClientSize = new(width, height)
        };
        var home = new HubHome(modules, _ => { }, PlannedModules.All, time);
        home.ApplyPalette(ShellPalette.For(HubTheme.Dark));
        window.Controls.Add(home);
        return (window, home);
    }

    private static void ClockTicks()
    {
        using var context = new UiContext();
        var time = new FakeTime(DateTimeOffset.UnixEpoch, TimeSpan.FromHours(1));
        time.Local(2026, 12, 6, 21, 53, 30);
        var (window, home) = StandaloneHome(time);
        using (window)
        {
            window.Show(); UiEvents();
            HubClock clock = home.Clock;
            Check(clock.Running && clock.Face.Time == "21:53" && clock.Face.Date == "Neděle, 6. prosince 2026" &&
                clock.Face.Detail == "49. týden · Svátek má Mikuláš", "Clock did not start with the local time");
            Check(clock.Interval is >= 30_040 and <= 30_060, $"Wake-up not at the minute boundary: {clock.Interval} ms");
            Check(clock.AccessibleName == "Aktuální čas 21:53, Neděle, 6. prosince 2026, 49. týden, Svátek má Mikuláš" &&
                !clock.CanSelect && !clock.TabStop, "Clock accessibility");

            // A refresh within the same minute changes and repaints nothing.
            int changes = clock.Changes;
            time.Local(2026, 12, 6, 21, 53, 59.9); clock.UpdateFace(schedule: true);
            Check(clock.Changes == changes && clock.Interval <= 200, "Same-minute refresh repainted or did not reschedule");

            // The real WinForms timer fires at the boundary without blocking the UI thread.
            time.Local(2026, 12, 6, 21, 54, .05);
            Pump(() => clock.Face.Time == "21:54");
            Check(clock.Changes == changes + 1 && clock.Running, "Minute tick missing or repeated");
            Check(clock.Interval is >= 59_990 and <= 60_010, $"Next wake-up not a minute later: {clock.Interval} ms");

            // Midnight changes the date, the week and the name day together.
            time.Local(2026, 12, 6, 23, 59, 59.98); clock.UpdateFace(schedule: true);
            time.Local(2026, 12, 7, 0, 0, .06); Pump(() => clock.Face.Time == "00:00");
            Check(clock.Face.Date == "Pondělí, 7. prosince 2026" && clock.Face.Detail == "50. týden · Svátek má Benjamín",
                "Midnight did not move the date line");

            // A system time change and a time zone change refresh at once (as WM_TIMECHANGE does).
            time.Local(2026, 12, 7, 9, 15, 10); clock.SystemChanged();
            Check(clock.Face.Time == "09:15" && clock.Interval is >= 49_990 and <= 50_060, "System time change ignored");
            time.Zone = FakeTime.ZoneOf(TimeSpan.FromHours(9)); clock.SystemChanged();
            Check(clock.Face.Time == "17:15", "Time zone change ignored: " + clock.Face.Time);
            // Resume from sleep uses the same path; a long sleep moves straight to the current time.
            time.Utc = time.Utc.AddHours(30); clock.SystemChanged();
            Check(clock.Face.Time == "23:15" && clock.Face.Date == "Úterý, 8. prosince 2026", "Resume did not catch up");

            // Hidden home: the timer stops; showing it again refreshes before the next tick.
            home.Visible = false; UiEvents();
            Check(!clock.Running, "Clock kept running on a hidden home");
            time.Utc = time.Utc.AddMinutes(7);
            int hidden = clock.Changes;
            clock.SystemChanged();
            Check(clock.Changes == hidden, "Hidden clock repainted after a system change");
            home.Visible = true; UiEvents();
            Check(clock.Running && clock.Face.Time == "23:22", "Return to Home did not refresh immediately");

            // Minimized window: stopped; restored: refreshed at once.
            window.WindowState = FormWindowState.Minimized; UiEvents();
            Check(!clock.Running, "Clock kept running in a minimized window");
            time.Utc = time.Utc.AddMinutes(3);
            window.WindowState = FormWindowState.Normal; UiEvents();
            Check(clock.Running && clock.Face.Time == "23:25", "Restore did not refresh immediately");
            window.Close();
        }
        Check(!home.Clock.Running && !home.Clock.Subscribed && home.Clock.IsDisposed, "Clock kept its timer or system events");
    }

    private static void ClockLifecycle()
    {
        using var context = new UiContext();
        HubClock? kept = null;
        WithShell((form, tasks) =>
        {
            HubHome home = Descendants(form).OfType<HubHome>().Single();
            HubClock clock = kept = home.Clock;
            UiEvents();
            Check(clock.Running && clock.Subscribed, "Clock not running on Home");
            form.OpenModule("Kalendar"); UiEvents();
            Check(!clock.Running, "Clock runs behind a module");
            form.ShowHome(); UiEvents();
            Check(clock.Running, "Clock did not resume on Home");
            ((HubButton)form.Controls.Find("ShellSettings", true).Single()).PerformClick(); UiEvents();
            Check(!clock.Running, "Clock runs behind the settings");
            form.ShowHome(); UiEvents(); // MEM-01B: the settings button activates the settings tab, Home leaves it.
            Check(clock.Running, "Clock did not resume after the settings");
            form.WindowState = FormWindowState.Minimized; UiEvents();
            Check(!clock.Running, "Clock runs in a minimized window");
            form.WindowState = FormWindowState.Normal; UiEvents();
            Check(clock.Running, "Clock did not resume after restore");

            // Repeated navigation keeps one timer, one subscription and no growing handles.
            var process = Process.GetCurrentProcess();
            void Cycle() { form.OpenModule("Rozcestnik"); form.ShowHome(); form.OpenModule("Kalendar"); form.ShowHome(); }
            for (int i = 0; i < 3; i++) Cycle();
            GC.Collect(); GC.WaitForPendingFinalizers(); UiEvents();
            uint gdi = GetGuiResources(process.Handle, 0), user = GetGuiResources(process.Handle, 1);
            for (int i = 0; i < 20; i++) Cycle();
            GC.Collect(); GC.WaitForPendingFinalizers(); UiEvents();
            uint gdiAfter = GetGuiResources(process.Handle, 0), userAfter = GetGuiResources(process.Handle, 1);
            Check(clock.Running && clock.Subscribed, "Clock state lost after navigation");
            Check(gdiAfter <= gdi + 20 && userAfter <= user + 20, $"Handles grew: GDI {gdi}→{gdiAfter}, USER {user}→{userAfter}");
            Check(tasks.Snapshot.Count == 0, "The clock or home started TaskService work");
        });
        Check(kept is { IsDisposed: true, Running: false, Subscribed: false }, "Closing the Shell left the clock running or subscribed");
    }

    private static void HomeCards() => WithTabs(t =>
    {
        var expected = new Dictionary<string, string>
        {
            ["Rozcestnik"] = "Pracovní odkazy a cesty.", ["ImageConverter"] = "Konverze a úpravy obrázků.",
            ["XmlFeedExplorer"] = "XML feedy a produktová data.", ["Kalendar"] = "Poznámky a plánování."
        };
        foreach (ModuleCard shown in t.Home.Cards)
        {
            IModule module = t.Modules.Single(item => item.Info.Id == shown.Module.Id);
            string version = ComponentVersion.Of(module.GetType());
            Check(shown.Module.Description == expected[shown.Module.Id], "Description of " + shown.Module.Id);
            Check(shown.Module.Version == version && shown.AccessibleDescription == $"{expected[shown.Module.Id]} Verze {version}",
                "Card version is not the assembly version of " + shown.Module.Id);
            Check(shown.TabStop && shown.AccessibilityObject.Role == AccessibleRole.PushButton && shown.AccessibleName == "Otevřít " + shown.Module.Name,
                "Card lost its button semantics");
        }

        // A card opens a tab; the same card on Home activates it again without a duplicate or a new context.
        t.Card("Kalendar");
        UserControl calendar = t.Modules.Single(module => module.Info.Id == "Kalendar").Screen;
        t.Card("Rozcestnik");
        t.Form.ShowHome();
        Check(t.Order.SequenceEqual(["Kalendar", "Rozcestnik"]) && t.Header.HomeButton.Selected, "Home closed or reordered tabs");
        ModuleCard card = t.Home.Cards.Single(item => item.Module.Id == "Kalendar");
        card.Select();
        // The dialog-key path of Enter, without sending keystrokes to another desktop application.
        typeof(Control).GetMethod("ProcessDialogKey", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .Invoke(card, [Keys.Enter]);
        UiEvents();
        Check(t.Form.ActiveModuleId == "Kalendar" && t.Tab("Kalendar").Selected && t.Order.SequenceEqual(["Kalendar", "Rozcestnik"]),
            "Enter on a card did not activate the existing tab");
        Check(ReferenceEquals(t.Modules.Single(module => module.Info.Id == "Kalendar").Screen, calendar) && calendar.Visible,
            "Activation recreated the module context");
        Check(t.Close("Kalendar", "Rozcestnik") && t.Order.Length == 0, "Tabs opened from cards did not close");
        t.Form.ShowHome();
        t.Card("Kalendar");
        Check(t.Order.SequenceEqual(["Kalendar"]), "Card did not reopen a closed module");
        Check(t.Close("Kalendar"), "Reopened tab did not close");
        foreach (PlannedModuleCard planned in t.Home.PlannedCards)
            Check(!planned.CanSelect && !planned.TabStop && t.Header.Tab(planned.Module.Id) is null, "Placeholder became interactive");
    });

    private static void HomeLayout()
    {
        using var context = new UiContext();
        var time = new FakeTime(DateTimeOffset.UnixEpoch, TimeSpan.FromHours(1));
        time.Local(2026, 12, 6, 21, 53);
        var (window, home) = StandaloneHome(time);
        using (window)
        {
            window.Show();
            foreach (HubTheme theme in new[] { HubTheme.Dark, HubTheme.Light })
            {
                home.ApplyPalette(ShellPalette.For(theme));
                foreach (float scale in new[] { 1f, 1.25f, 1.5f, 2f })
                foreach (int width in scale == 1 ? new[] { 1904, 1264, 824, 520 } : [1264, 824, 520])
                {
                    window.ClientSize = new((int)(width * scale), (int)(560 * scale));
                    home.ScaleOverride = scale; home.AutoScrollPosition = Point.Empty;
                    home.PerformLayout(); UiEvents();
                    string state = $"{theme} {scale:P0} {width}";
                    Check(!home.Controls.Cast<Control>().Any(item => item.Name is "HomeEyebrow" or "HomeTitle" or "HomeSubtitle"),
                        "Presentation header at " + state);
                    Label section = home.Controls.OfType<Label>().Single(label => label.Visible && label.Text == "Pracovní nástroje" &&
                        label.Top < home.Cards[0].Top);
                    Check(!home.HorizontalScroll.Visible, "Horizontal scrolling at " + state);
                    foreach (Control control in home.Controls.Cast<Control>().Where(control => control.Visible))
                        Check(control.Left >= 0 && control.Right <= home.ClientSize.Width, $"{control.Name} {control.GetType().Name} clipped at {state}");
                    Check(home.Clock.Width >= home.Clock.ContentWidth && home.Clock.Height >= home.Clock.ContentHeight, "Clock text clipped at " + state);
                    // RN-03.1: the clock closes the home in the bottom right corner, after the module grid.
                    Check(home.Clock.Top > home.Cards.Max(card => card.Bottom) && home.Clock.Right >= home.Cards.Max(card => card.Right) - 1,
                        "Clock not in the bottom right corner at " + state);
                    Control[] cards = [.. home.Cards, .. home.PlannedCards];
                    Check(home.Cards.All(card => card.Top > section.Bottom) &&
                        // AddressBook closes the group of Calendar; the group of MyCookbook follows it below or, when it fits, on the right.
                        home.PlannedCards[0].Top > home.Cards[3].Bottom && home.PlannedCards[0].Left == home.Cards[2].Left &&
                        (home.PlannedCards[1].Top > home.PlannedCards[0].Bottom || home.PlannedCards[1].Left >= home.Cards[3].Right), "Section order at " + state);
                    foreach (Control card in cards)
                        Check(cards.Where(other => other != card).All(other => !other.Bounds.IntersectsWith(card.Bounds)), "Cards overlap at " + state);
                    int columns = home.Cards.Count(card => card.Top == home.Cards[0].Top);
                    Check(columns == (width == 520 ? 1 : width >= 1400 ? 4 : 2) && home.Columns == columns, $"{columns} columns at {state}");
                    // A placeholder follows the active cards of its group, so it may start in any column of the grid.
                    double step = home.Cards[0].Width + home.Adaptive.Gap * scale;
                    Check(home.PlannedCards.All(card => Math.Abs((card.Left - home.Cards[0].Left) / step - Math.Round((card.Left - home.Cards[0].Left) / step)) * step <= columns),
                        "Placeholders left the grid at " + state);
                    Check(Math.Abs(section.Font.Size - 11 * 96 / 72f * scale) < .2f &&
                        (columns == 1 || Math.Abs(home.Cards[1].Left - home.Cards[0].Right - home.Adaptive.Gap * scale) <= 1),
                        "Fonts or gaps not scaled at " + state);
                    home.ScrollControlIntoView(home.PlannedCards[^1]); UiEvents();
                    Check(home.ClientRectangle.Contains(home.PlannedCards[^1].Bounds), "Last placeholder not reachable at " + state);
                }
            }
            home.ScaleOverride = null;
            window.Close();
        }
    }

    private static void HomeScreenshots(string directory)
    {
        Directory.CreateDirectory(directory);
        WithTabs(t =>
        {
            var settle = Stopwatch.StartNew();
            Pump(() => settle.ElapsedMilliseconds > 400);
            foreach (HubTheme theme in new[] { HubTheme.Dark, HubTheme.Light })
            {
                string suffix = theme.ToString().ToLowerInvariant();
                void Save(Control target, string name)
                {
                    using Bitmap bitmap = target is Form form ? Capture(form) : Capture(target);
                    bitmap.Save(Path.Combine(directory, $"rn03-{name}-{suffix}.png"), ImageFormat.Png);
                }
                t.Form.SetTheme(theme);
                t.Close([.. t.Order]);
                t.Form.Size = new Size(1280, 860);
                t.Form.ShowHome(); t.Home.AutoScrollPosition = Point.Empty;
                Save(t.Form, "home");
                t.Form.Size = t.Form.MinimumSize; t.Form.PerformLayout(); t.Home.AutoScrollPosition = Point.Empty;
                Save(t.Form, "home-minimum");
                t.Form.Size = new Size(1280, 860);
                t.Card("Rozcestnik"); t.Card("ImageConverter"); t.Card("Kalendar");
                t.Form.ShowHome(); t.Home.AutoScrollPosition = Point.Empty;
                ModuleCard focused = t.Home.Cards[1];
                focused.Focus();
                Save(t.Form, "home-tabs");
                Save(focused, "card-focus");
                t.Close([.. t.Order]);
            }
        });

        // Scaled renderings of the home alone (the application's own control, no desktop): 150 % and a narrow width.
        using var context = new UiContext();
        var time = new FakeTime(DateTimeOffset.UnixEpoch, TimeSpan.FromHours(1));
        time.Local(2026, 12, 6, 21, 53);
        var (window, home) = StandaloneHome(time);
        using (window)
        {
            window.Show();
            foreach (HubTheme theme in new[] { HubTheme.Dark, HubTheme.Light })
            {
                string suffix = theme.ToString().ToLowerInvariant();
                home.ApplyPalette(ShellPalette.For(theme));
                foreach (var (scale, width, height, name) in new[] { (1.5f, 1264, 720, "home-150"), (2f, 1264, 720, "home-200"), (1f, 520, 760, "home-narrow") })
                {
                    window.ClientSize = new((int)(width * scale), (int)(height * scale));
                    home.ScaleOverride = scale; home.AutoScrollPosition = Point.Empty; home.PerformLayout();
                    using Bitmap bitmap = Capture(window);
                    bitmap.Save(Path.Combine(directory, $"rn03-{name}-{suffix}.png"), ImageFormat.Png);
                }
            }
            window.Close();
        }
    }
}
