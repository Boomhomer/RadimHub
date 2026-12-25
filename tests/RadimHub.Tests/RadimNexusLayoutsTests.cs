using System.Diagnostics;
using System.Drawing.Imaging;
using RadimHub.Contracts;
using RadimHub.Core;
using RadimHub.Modules.ImageConverter;
using RadimHub.Modules.Kalendar;
using RadimHub.Modules.Kalendar.Data;
using RadimHub.Modules.Rozcestnik;
using RadimHub.Modules.XmlFeedExplorer;
using RadimHub.Shell;
using RadimHub.Shell.UI;

/// <summary>
/// RH-066 / RN-03.1 Adaptive Workspace &amp; Dashboard: the four home layouts over one set of controls, the overview's one
/// data layer with its states, the Settings choice and its persistence. Data come from temporary or synthetic sources only.
/// </summary>
internal static partial class RadimNexusTests
{
    private static readonly HomeLayoutKind[] AllLayouts =
        [HomeLayoutKind.ClassicGrid, HomeLayoutKind.DashboardWorkspace, HomeLayoutKind.ApplicationDock, HomeLayoutKind.EditorialWorkspace];

    private static void RegisterLayoutsLogic(Action<string, Action> run)
    {
        run("RN-03.1: layout catalog – four stable IDs, names, Czech descriptions; missing or unknown IDs give Classic Grid", LayoutCatalog);
        run("RN-03.1: homeLayout in settings.json – default omitted, layouts and unknown IDs kept, malformed refused, old files read", LayoutSettingsFile);
        run("RN-03.1: clock shows the holiday on its own line; 17. 11. and other holidays, days without one", ClockHolidayText);
    }

    private static void RegisterLayouts(Action<string, Action> run, string? screenshots)
    {
        run("UI RN-03.1: four layouts at 100–200 % and all sizes – no overlap, clipping or horizontal scrolling, clock bottom right", LayoutsGeometry);
        run("UI RN-03.1: switching layouts reuses the same controls, keeps one clock timer and grows no handles", LayoutsSwitching);
        run("UI RN-03.1: overview states – loading, ready, empty, unavailable, error, stale; reads only while shown", OverviewStates);
        run("UI RN-03.1: overview takes the Shell status snapshot, opens the task overview and Calendar, initializes no module", OverviewShell);
        run("UI RN-03.1: Settings choice – four options as a keyboard radio group, applied without restart, tabs kept, saved", LayoutSettingsUi);
        run("UI RN-03.1: clock holds 80–110 / 18–24 / 14–18 px and a long holiday name in every layout", ClockHolidayLayouts);
        if (screenshots is not null) run("UI RN-03.1: capture the four layouts, scales, tabs, Settings and a holiday", () => LayoutScreenshots(screenshots));
    }

    // ---- Logic ------------------------------------------------------------------------------------------------------

    private static void LayoutCatalog()
    {
        Check(HomeLayouts.All.SequenceEqual(["classic-grid", "dashboard-workspace", "application-dock", "editorial-workspace"]), "Stable IDs changed");
        Check(HomeLayoutCatalog.All.Select(entry => entry.Kind).SequenceEqual(AllLayouts) &&
            HomeLayoutCatalog.All.Select(entry => entry.Id).SequenceEqual(HomeLayouts.All), "Catalog differs from the stable IDs");
        Check(HomeLayoutCatalog.All.Select(entry => entry.Name).SequenceEqual(["Classic Grid", "Dashboard Workspace", "Application Dock", "Editorial Workspace"]),
            "Layout names");
        Check(HomeLayoutCatalog.All.All(entry => entry.Description.Length > 10 && entry.Description.EndsWith('.')), "Czech descriptions missing");
        Check(HomeLayoutCatalog.FromId(null) == HomeLayoutKind.ClassicGrid && HomeLayoutCatalog.FromId("focus-mode") == HomeLayoutKind.ClassicGrid &&
            HomeLayoutCatalog.FromId("application-dock") == HomeLayoutKind.ApplicationDock, "Fallback to Classic Grid");
        Check(HomeLayouts.Stored(HomeLayouts.ClassicGrid) is null && HomeLayouts.Stored(null) is null &&
            HomeLayouts.Stored("editorial-workspace") == "editorial-workspace", "Only a non-default layout is stored");
    }

    private static void LayoutSettingsFile()
    {
        static string Text(ShellSettings settings) => System.Text.Encoding.UTF8.GetString(ShellSettingsStore.Serialize(settings));
        Check(!Text(new ShellSettings()).Contains("homeLayout", StringComparison.Ordinal), "Default must not write homeLayout");
        foreach (string id in HomeLayouts.All.Skip(1))
        {
            var settings = new ShellSettings { HomeLayout = id };
            Check(Text(settings).Contains($"\"homeLayout\": \"{id}\"", StringComparison.Ordinal) || Text(settings).Contains($"\"homeLayout\":\"{id}\"", StringComparison.Ordinal),
                "Layout not written: " + id);
            Check(ShellSettingsStore.Parse(ShellSettingsStore.Serialize(settings)) == settings, "Layout did not round-trip: " + id);
        }
        // A file of an older build (no homeLayout) reads as Classic Grid; a file of a newer build keeps its unknown layout.
        byte[] old = ShellSettingsStore.Serialize(new ShellSettings { Theme = HubTheme.Light, X = 10, Y = 20, Width = 1200, Height = 800 });
        ShellSettings parsed = ShellSettingsStore.Parse(old);
        Check(parsed.HomeLayout is null && HomeLayoutCatalog.FromId(parsed.HomeLayout) == HomeLayoutKind.ClassicGrid, "Old file");
        byte[] newer = System.Text.Encoding.UTF8.GetBytes("{\"schemaVersion\":1,\"homeLayout\":\"focus-mode\"}");
        Check(ShellSettingsStore.Parse(newer).HomeLayout == "focus-mode", "Unknown layout of a newer build was not kept");
        foreach (string bad in new[] { "\"\"", "\"Dock\"", "\"a b\"", "42", "null" })
        {
            byte[] json = System.Text.Encoding.UTF8.GetBytes("{\"schemaVersion\":1,\"homeLayout\":" + bad + "}");
            bool refused = false;
            try { ShellSettings result = ShellSettingsStore.Parse(json); refused = bad == "null" && result.HomeLayout is null; }
            catch (Exception error) when (error is InvalidDataException or System.Text.Json.JsonException) { refused = true; }
            Check(refused, "Malformed layout accepted: " + bad);
        }
        // The store keeps the unknown ID through a save of other values.
        using var temp = new TestDirectory();
        var store = new ShellSettingsStore(temp.Root);
        Check(store.Load().CanSave && store.Save(new ShellSettings { HomeLayout = "focus-mode" }, out _), "Seed");
        var again = new ShellSettingsStore(temp.Root);
        Check(again.Load().Settings.HomeLayout == "focus-mode" && again.Save(again.Load().Settings with { Theme = HubTheme.Light }, out _) &&
            new ShellSettingsStore(temp.Root).Load().Settings.HomeLayout == "focus-mode", "Unknown layout lost by a save");
    }

    private static void ClockHolidayText()
    {
        ClockFace face = ClockFace.For(new DateTime(2026, 11, 17, 9, 0, 0));
        Check(face.Holiday.Length > 30 && face.Holiday == CzechCalendar.HolidayName(new DateOnly(2026, 11, 17)), "17. 11. holiday line: " + face.Holiday);
        Check(face.Spoken.EndsWith(", " + face.Holiday, StringComparison.Ordinal), "Holiday not spoken");
        Check(ClockFace.For(new DateTime(2026, 12, 6, 9, 0, 0)).Holiday.Length == 0, "A working day has a holiday");
        Check(ClockFace.For(new DateTime(2026, 12, 24, 9, 0, 0)).Holiday.Length > 0 && ClockFace.For(new DateTime(2027, 1, 1, 0, 0, 0)).Holiday.Length > 0,
            "Christmas Eve or New Year without a holiday");
        for (var day = new DateOnly(2027, 1, 1); day.Year == 2027; day = day.AddDays(1))
            Check((ClockFace.For(day.ToDateTime(new TimeOnly(12, 0))).Holiday.Length > 0) == (CzechCalendar.HolidayName(day) is not null),
                "Holiday differs from the Calendar on " + day);
    }

    // ---- Helpers ----------------------------------------------------------------------------------------------------

    /// <summary>Synthetic test sources, marked as such: notes relative to today and a verified automatic copy.</summary>
    private static HomeSources SyntheticSources(DateOnly today, DateTimeOffset now) => new(
        () => CalendarDocument.Create(
        [
            new(Guid.NewGuid(), 1, "Příprava podkladů pro poradu", today, today, NoteKind.HomeOffice),
            new(Guid.NewGuid(), 2, "Kontrola v 9:30", today.AddDays(1), today.AddDays(1), NoteKind.Lekar),
            new(Guid.NewGuid(), 3, "Hory s rodinou", today.AddDays(3), today.AddDays(5), NoteKind.Volno),
            new(Guid.NewGuid(), 4, "Porada týmu a plán na další týden", today.AddDays(7), today.AddDays(7), NoteKind.Jine),
            new(Guid.NewGuid(), 5, "Servis auta", today.AddDays(9), today.AddDays(9), NoteKind.Jine),
            new(Guid.NewGuid(), 6, "Narozeniny", today.AddDays(12), today.AddDays(12), NoteKind.Jine)
        ], 7),
        () => new BackupReading("zapnuté plány: 1", now.AddHours(-5)),
        () => null) { Synthetic = true };

    private static void Settle(HubHome home)
    {
        // Classic Grid and a hidden home read nothing, so their sources stay in the loading state.
        UiEvents();
        // Busy is set synchronously when a read starts, so a read started from a ready state is awaited too (RN-04).
        if (home.Data.Active) Pump(() => home.Data.Calendar.State != DataState.Loading && home.Data.Backups.State != DataState.Loading && !home.Data.Busy);
        home.PerformLayout(); UiEvents();
    }

    private static void CheckGeometry(HubHome home, string state)
    {
        Check(!home.HorizontalScroll.Visible, "Horizontal scrolling at " + state);
        // SET-03: the launcher bar of Application Dock is fixed at the bottom and the main area scrolls under it; it has its
        // own checks below and is left out of the overlap and clock rules of the scrolling content.
        HomeDockBar? dock = home.Mode == HomeLayoutKind.ApplicationDock ? home.DockBar : null;
        Check(home.DockBar.Visible == (dock is not null), "Dock bar visibility at " + state);
        Control[] visible = [.. home.Controls.Cast<Control>().Where(control => control.Visible && control.Width > 0 && control.Height > 0 && control != dock)];
        foreach (Control control in visible)
            Check(control.Left >= 0 && control.Right <= home.ClientSize.Width, $"{control.Name} {control.GetType().Name} clipped at {state}");
        foreach (Control control in visible)
        foreach (Control other in visible)
            if (control != other && control.Bounds.IntersectsWith(other.Bounds))
                throw new InvalidOperationException($"{control.Name} and {other.Name} overlap at {state}: {control.Bounds} {other.Bounds}");
        HubClock clock = home.Clock;
        Check(clock.Visible && clock.Width >= clock.ContentWidth && clock.Height >= clock.ContentHeight, "Clock clipped at " + state);
        // Bottom right: nothing to the right of the clock, nothing below it in its column.
        Check(visible.All(control => control == clock || control.Right <= clock.Right + 1), "Content right of the clock at " + state);
        Check(visible.All(control => control == clock || control.Right <= clock.Left || control.Bottom <= clock.Top),
            "Content below the clock at " + state);
        int floor = dock?.Top ?? home.ClientSize.Height;
        if (home.AutoScrollMinSize.Height <= home.ClientSize.Height)
            Check(floor - clock.Bottom is >= 0 and <= 80, $"Clock not at the bottom at {state}: {clock.Bounds} in {home.ClientSize}");
        Check(clock.TimeSize is >= HubClock.MinTimeSize and <= HubClock.MaxTimeSize && clock.DateSize is >= 18 and <= 24 &&
            clock.DetailSize is >= 14 and <= 18, $"Clock sizes {clock.TimeSize}/{clock.DateSize}/{clock.DetailSize} at {state}");
        foreach (Label label in visible.OfType<Label>())
            Check(TextRenderer.MeasureText(label.Text, label.Font).Width - 12 <= label.Width, $"{label.Name} text clipped at {state}");
        foreach (ModuleCard card in home.Cards)
            Check(card.Height >= card.HeightForWidth(card.Width) - 1, "Card text clipped at " + state);
        foreach (PlannedModuleCard card in home.PlannedCards)
            Check(card.Size == home.Cards[0].Size, "Placeholder size differs at " + state);
        if (home.Overview.Visible) Check(home.Overview.Height >= home.Overview.HeightForWidth(home.Overview.Width) - 1, "Overview clipped at " + state);
        Check(home.Overview.Visible == (home.Mode != HomeLayoutKind.ClassicGrid), "Overview visibility at " + state);
        Check(home.PlannedCards.All(card => !card.TabStop && !card.CanSelect), "Placeholder became focusable at " + state);
        if (dock is not null) CheckDock(home, dock, state);
    }

    /// <summary>SET-03: the launcher bar is a centered bottom band; its tiles stay inside, the main area is reachable above it.</summary>
    private static void CheckDock(HubHome home, HomeDockBar dock, string state)
    {
        Check(dock.Bottom == home.ClientSize.Height && dock.Left >= 0 && dock.Right <= home.ClientSize.Width, $"Dock band at {state}: {dock.Bounds}");
        Rectangle plate = dock.Plate;
        Check(plate.Left >= 0 && plate.Right <= dock.ClientSize.Width && plate.Bottom <= dock.ClientSize.Height, $"Dock plate at {state}: {plate}");
        bool overflow = dock.HorizontalScroll.Visible;
        if (!overflow) Check(Math.Abs(plate.Left - (dock.ClientSize.Width - plate.Right)) <= 1, $"Dock plate not centered at {state}: {plate} in {dock.ClientSize}");
        Check(!dock.VerticalScroll.Visible, "Dock scrolls vertically at " + state);
        Control[] tiles = [.. dock.Controls.Cast<Control>().Where(control => control.Visible)];
        Check(home.Cards.All(tiles.Contains) && home.PlannedCards.Where(card => card.Visible).All(tiles.Contains) &&
            !home.Controls.OfType<ModuleCard>().Any(), "Dock tiles at " + state);
        foreach (Control tile in tiles)
        {
            Check(tile.Top >= plate.Top && tile.Bottom <= plate.Bottom, $"Tile {tile.Name} leaves the plate at {state}");
            if (!overflow) Check(tile.Left >= plate.Left && tile.Right <= plate.Right, $"Tile {tile.Name} leaves the plate at {state}");
        }
        foreach (Control tile in tiles)
        foreach (Control other in tiles)
            if (tile != other && tile.Bounds.IntersectsWith(other.Bounds)) throw new InvalidOperationException($"{tile.Name} and {other.Name} overlap at {state}");
        foreach (ModuleCard card in home.Cards)
        {
            float scale = home.ScaleOverride ?? home.DeviceDpi / 96f;
            Check(card.Metrics.DockIcon is >= 32 and <= 48 && card.TabStop, $"Dock tile {card.Name} at {state}");
            Check(card.Width >= card.DockWidth() - 1 && card.Height >= card.HeightForWidth(card.Width) - 1 && scale > 0, $"Dock tile size at {state}");
        }
        // Scrolled to the end, all of the main area sits above the band.
        if (home.VerticalScroll.Visible)
        {
            home.AutoScrollPosition = new Point(0, home.AutoScrollMinSize.Height); home.PerformLayout(); UiEvents();
            Check(dock.Bottom == home.ClientSize.Height, "Dock band moved with the scroll at " + state);
            foreach (Control control in home.Controls.Cast<Control>().Where(c => c.Visible && c != dock && c.Height > 0))
                Check(control.Bottom <= dock.Top, $"{control.Name} hidden under the dock at the end of {state}: {control.Bounds} {dock.Bounds}");
            home.AutoScrollPosition = Point.Empty; home.PerformLayout(); UiEvents();
        }
    }

    /// <summary>The clock uses one size step: the tier's sizes, or smaller ones down to 80 / 18 / 14 px when it would not fit.</summary>
    private static void CheckClockTier(HubHome home, string state)
    {
        HubClock clock = home.Clock;
        float step = (clock.TimeSize - 80) / 30;
        Check(step >= -.001f && step <= home.Adaptive.Tier + .001f && Math.Abs(clock.DateSize - (18 + 6 * step)) < .01f &&
            Math.Abs(clock.DetailSize - (14 + 4 * step)) < .01f, $"Clock sizes {clock.TimeSize}/{clock.DateSize}/{clock.DetailSize} at {state}");
        // Smaller than the tier only when the full clock would not fit below the content.
        float scale = home.ScaleOverride ?? home.DeviceDpi / 96f;
        int floor = home.Mode == HomeLayoutKind.ApplicationDock ? home.DockBar.Top - (int)Math.Round((12 + 4 * home.Adaptive.Tier) * scale)
            : home.ClientSize.Height - (int)Math.Round((24 + 12 * home.Adaptive.Tier) * scale);
        if (step < home.Adaptive.Tier - .001f)
            Check(clock.Bottom >= floor - 2, "Clock shrank without need at " + state);
    }

    // ---- UI ---------------------------------------------------------------------------------------------------------

    private static void LayoutsGeometry()
    {
        using var context = new UiContext();
        var time = new FakeTime(DateTimeOffset.UnixEpoch, TimeSpan.FromHours(1));
        time.Local(2026, 12, 6, 21, 53);
        Rectangle screen = Screen.PrimaryScreen!.WorkingArea;
        foreach (int count in new[] { 4, 9 })
        {
            var (window, home) = AdaptiveHome(time, count);
            using (window)
            {
                home.SetSources(SyntheticSources(new(2026, 12, 6), time.GetUtcNow()));
                window.Show();
                foreach (HomeLayoutKind layout in AllLayouts)
                {
                    home.Mode = layout;
                    foreach (HubTheme theme in count == 4 ? new[] { HubTheme.Dark, HubTheme.Light } : [HubTheme.Dark])
                    {
                        home.ApplyPalette(ShellPalette.For(theme));
                        foreach (float scale in new[] { 1f, 1.25f, 1.5f, 2f })
                        foreach (var (width, height) in new[] { (824, 506), (1264, 551), (1904, 911), (2544, 1271), (3424, 1271), (520, 640) })
                        {
                            if (width * scale > screen.Width || height * scale > screen.Height) continue;
                            window.ClientSize = new((int)(width * scale), (int)(height * scale));
                            home.ScaleOverride = scale; home.AutoScrollPosition = Point.Empty;
                            Settle(home);
                            string state = $"{layout} {theme} {count} {scale:P0} {width}×{height}";
                            CheckGeometry(home, state);
                            CheckClockTier(home, state);
                            if (layout == HomeLayoutKind.DashboardWorkspace)
                                Check((home.PanelBand.Width > 0) == (width >= 1000) &&
                                    (home.PanelBand.Width == 0 || home.Cards.All(card => card.Right <= home.PanelBand.Right)), "Application panel at " + state);
                            home.ScrollControlIntoView(home.Clock); UiEvents();
                            Check(home.ClientRectangle.Contains(home.Clock.Bounds), "Clock not reachable at " + state);
                        }
                    }
                }
                home.ScaleOverride = null;
                window.Close();
            }
        }
    }

    private static void LayoutsSwitching()
    {
        using var context = new UiContext();
        var time = new FakeTime(DateTimeOffset.UnixEpoch, TimeSpan.FromHours(1));
        time.Local(2026, 12, 6, 21, 53);
        var (window, home) = AdaptiveHome(time);
        using (window)
        {
            window.ClientSize = new(1600, 900);
            home.SetSources(SyntheticSources(new(2026, 12, 6), time.GetUtcNow()));
            window.Show(); UiEvents();
            Check(home.Data.Reads == 0, "Classic Grid read the overview sources");
            Control[] controls = [.. home.Controls.Cast<Control>()];
            Font[] fonts = [.. home.Controls.OfType<Label>().Select(label => label.Font)];
            var process = Process.GetCurrentProcess();
            void Cycle() { foreach (HomeLayoutKind layout in AllLayouts) { home.Mode = layout; Settle(home); } }
            Cycle();
            int reads = home.Data.Reads;
            Check(reads == 2, $"Leaving Classic Grid must read each source once, read {reads}");
            GC.Collect(); GC.WaitForPendingFinalizers(); UiEvents();
            uint gdi = GetGuiResources(process.Handle, 0), user = GetGuiResources(process.Handle, 1);
            for (int i = 0; i < 25; i++) Cycle();
            GC.Collect(); GC.WaitForPendingFinalizers(); UiEvents();
            uint gdiAfter = GetGuiResources(process.Handle, 0), userAfter = GetGuiResources(process.Handle, 1);
            // SET-03: Application Dock lends the tiles to its launcher bar and returns them; WinForms may then re-sync the child
            // order from the native z-order, so the check is that no control was created or removed.
            Check(home.Controls.Count == controls.Length && controls.All(home.Controls.Contains), "A switch created or removed controls");
            Check(gdiAfter <= gdi + 20 && userAfter <= user + 20, $"Handles grew: GDI {gdi}→{gdiAfter}, USER {user}→{userAfter}");
            // Each return from Classic Grid reads once; switching between overview layouts reads nothing.
            Check(home.Data.Reads == reads + 25 * 2, $"Unexpected reads: {home.Data.Reads - reads} in 25 cycles");
            Check(home.Clock.Running && home.Clock.Subscribed, "Clock stopped or lost its events");
            // No layout owns a timer of its own: the clock has the only one, the overview none.
            foreach (Type type in new[] { typeof(HubHome), typeof(HomeDashboard), typeof(HomeDashboardData) })
                Check(type.GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public)
                    .All(field => !typeof(System.Windows.Forms.Timer).IsAssignableFrom(field.FieldType) &&
                        !typeof(System.Threading.Timer).IsAssignableFrom(field.FieldType) && field.FieldType != typeof(System.Timers.Timer)),
                    type.Name + " owns a timer");
            Check(home.Controls.OfType<Label>().All(label => label.Font.Name is "Segoe UI" or "Segoe UI Light"), "Fonts");
            window.Close();
            Check(fonts.Length > 0 && home.IsDisposed && !home.Clock.Running && !home.Clock.Subscribed, "Home kept its clock after closing");
        }
    }

    private static void OverviewStates()
    {
        using var context = new UiContext();
        var time = new FakeTime(DateTimeOffset.UnixEpoch, TimeSpan.FromHours(1));
        time.Local(2026, 12, 6, 10, 0);
        var today = new DateOnly(2026, 12, 6);
        var (window, home) = AdaptiveHome(time);
        using (window)
        {
            window.ClientSize = new(1600, 900);
            home.Mode = HomeLayoutKind.DashboardWorkspace;
            window.Show(); UiEvents();
            HomeDashboardData data = home.Data;
            // No sources: both sections are unavailable, the Shell state is still shown.
            Check(data.Calendar.State == DataState.Unavailable && data.Backups.State == DataState.Unavailable && data.Reads == 0, "Unavailable");
            Check(home.Overview.SectionNames.SequenceEqual(["state", "tasks", "calendar", "backups"]), "Sections: " + string.Join(",", home.Overview.SectionNames));

            // Loading while a read waits, then ready.
            using var gate = new ManualResetEventSlim(false);
            CalendarDocument document = CalendarDocument.Create(Enumerable.Range(0, 8).Select(index =>
                new CalendarNote(Guid.NewGuid(), index + 1, "Poznámka " + index, today.AddDays(index), today.AddDays(index), NoteKind.Jine)), 9);
            Exception? calendarFailure = null, backupFailure = null;
            var sources = new HomeSources(() =>
            {
                gate.Wait(TimeSpan.FromSeconds(10));
                return calendarFailure is { } error ? throw error : document;
            }, () => backupFailure is { } error ? throw error : new BackupReading("zapnuté plány: 2", time.GetUtcNow().AddDays(-1)));
            home.SetSources(sources);
            Check(data.Calendar.State == DataState.Loading, "Loading state missing");
            UiEvents();
            Check(home.Overview.AccessibleDescription!.Contains("Načítám", StringComparison.Ordinal), "Loading not described: " + home.Overview.AccessibleDescription);
            gate.Set(); Settle(home);
            Check(data.Calendar.State == DataState.Ready && data.Calendar.Entries.Count == HomeDashboardData.MaxEntries && data.Calendar.More == 3,
                $"Ready: {data.Calendar.State} {data.Calendar.Entries.Count} +{data.Calendar.More}");
            Check(data.Backups.State == DataState.Ready && data.Backups.Reading!.Status == "zapnuté plány: 2", "Backups ready");

            // Error after data: the last data stay, marked stale; error without data: an error state.
            calendarFailure = new IOException("locked"); backupFailure = new IOException("locked");
            home.Visible = false; UiEvents(); home.Visible = true; Settle(home);
            Check(data.Calendar.State == DataState.Stale && data.Calendar.Entries.Count == 5 && data.Calendar.Message is not null, "Stale calendar");
            Check(data.Backups.State == DataState.Stale && data.Backups.Reading is not null, "Stale backups");
            Check(home.Overview.AccessibleDescription!.Contains(data.Calendar.Message!, StringComparison.Ordinal), "Stale not described");
            home.SetSources(new HomeSources(() => throw new InvalidDataException("bad"), () => throw new UnauthorizedAccessException()));
            Settle(home);
            Check(data.Calendar.State == DataState.Error && data.Backups.State == DataState.Error, "Error state");
            home.SetSources(new HomeSources(() => throw new UnknownSchemaException(9), null));
            Settle(home);
            Check(data.Calendar.State == DataState.Error && data.Calendar.Message!.Contains("novější", StringComparison.Ordinal) &&
                data.Backups.State == DataState.Unavailable, "Newer Calendar schema or missing backup source");

            // Empty: nothing in the next 14 days (an old and a far note do not count).
            home.SetSources(new HomeSources(() => CalendarDocument.Create(
            [
                new(Guid.NewGuid(), 1, "Dávno", today.AddDays(-30), today.AddDays(-29), NoteKind.Jine),
                new(Guid.NewGuid(), 2, "Daleko", today.AddDays(60), today.AddDays(60), NoteKind.Jine)
            ], 3), () => new BackupReading("vypnuté")));
            Settle(home);
            Check(data.Calendar.State == DataState.Empty && data.Backups.State == DataState.Ready && data.Backups.Reading!.Status == "vypnuté", "Empty state");

            // Reads only while shown: hidden, minimized and Classic Grid read nothing, not even on a backup change.
            sources = new HomeSources(() => document, () => new BackupReading("zapnuté plány: 1", null));
            home.SetSources(sources); Settle(home);
            int reads = data.Reads;
            home.Visible = false; UiEvents();
            sources.NotifyBackups(); UiEvents(); Thread.Sleep(30); UiEvents();
            Check(data.Reads == reads, "Hidden home read");
            home.Visible = true; Settle(home);
            Check(data.Reads == reads + 2, "Showing the home did not read once");
            window.WindowState = FormWindowState.Minimized; UiEvents();
            sources.NotifyBackups(); UiEvents(); Thread.Sleep(30); UiEvents();
            Check(data.Reads == reads + 2, "Minimized window read");
            window.WindowState = FormWindowState.Normal; Settle(home);
            Check(data.Reads == reads + 4, "Restoring the window did not read");
            sources.NotifyBackups(); Settle(home);
            Check(data.Reads == reads + 5, "A backup change did not reread the backup state only");
            home.Mode = HomeLayoutKind.ClassicGrid; UiEvents();
            sources.NotifyBackups(); UiEvents(); Thread.Sleep(30); UiEvents();
            Check(data.Reads == reads + 5, "Classic Grid read");

            // A new day rereads (the clock's day change), a minute does not.
            home.Mode = HomeLayoutKind.EditorialWorkspace; Settle(home);
            reads = data.Reads;
            time.Local(2026, 12, 6, 10, 1); home.Clock.UpdateFace(schedule: false); UiEvents(); Thread.Sleep(30); UiEvents();
            Check(data.Reads == reads, "A minute reread the overview");
            time.Local(2026, 12, 7, 0, 0); home.Clock.UpdateFace(schedule: false); Settle(home);
            Check(data.Reads == reads + 2 && data.Calendar.Today == today.AddDays(1), "A new day did not reread with the new date");

            // After the home closes late results are dropped.
            window.Close();
            Check(home.IsDisposed, "Home not disposed");
        }
    }

    private static void OverviewShell() => WithTabs(t =>
    {
        HubHome home = t.Home;
        var today = DateOnly.FromDateTime(DateTime.Now);
        home.SetSources(SyntheticSources(today, DateTimeOffset.Now));
        t.Form.ChangeSettingsLayout(HomeLayoutKind.DashboardWorkspace);
        Settle(home);
        Check(home.Mode == HomeLayoutKind.DashboardWorkspace && home.Overview.Visible, "Dashboard Workspace not shown");
        Check(home.Data.Shell.Modules == 4 && home.Data.Shell.OpenModules == 0 && home.Data.Shell.State == "Připraveno", "Initial Shell state");
        Check(!t.Host.IsOpen("Kalendar") && t.Order.Length == 0, "The overview initialized Calendar or opened a tab");

        // The task snapshot of the Shell's existing status timer reaches the overview.
        using var release = new ManualResetEventSlim(false);
        Guid job = t.Tasks.Start("Rozcestnik", "Testovací úloha", async (token, progress) =>
        {
            progress.Report(.4);
            await Task.Run(() => release.Wait(TimeSpan.FromSeconds(10)), token);
        });
        Pump(() => home.Data.Shell.Running == 1);
        Check(home.Data.Shell.RunningTask == "Testovací úloha" && home.Data.Shell.State == "Pracuji", "Running task not shown");
        release.Set();
        Pump(() => home.Data.Shell.Running == 0);
        Check(home.Data.Shell.HasDetails, "Finished task left no details");

        // The tasks link opens the Shell's existing task overview (a modal dialog), the Calendar link opens Calendar.
        bool closed = CloseDialog("Stav a úlohy", () => home.Overview.TasksLink.PerformClick());
        Check(closed, "The task overview did not open");
        home.Overview.CalendarLink.PerformClick(); UiEvents();
        Check(t.Order.SequenceEqual(["Kalendar"]) && t.Form.ActiveModuleId == "Kalendar", "Calendar link did not open Calendar");
        t.Card("Rozcestnik");
        t.Form.ShowHome(); UiEvents();
        Pump(() => home.Data.Shell.OpenModules == 2);
        Check(t.Close("Kalendar", "Rozcestnik"), "Tabs did not close");
        Check(t.Tasks.Snapshot.All(item => item.Id == job), "The overview started work");
    });

    /// <summary>Runs an action that shows a modal window whose title starts with the text and closes that window.</summary>
    private static bool CloseDialog(string titleStart, Action body)
    {
        bool seen = false;
        using var timer = new System.Windows.Forms.Timer { Interval = 40 };
        timer.Tick += (_, _) =>
        {
            foreach (Form form in Application.OpenForms.Cast<Form>().ToArray())
                if (form.Text.StartsWith(titleStart, StringComparison.Ordinal) && form.Modal) { seen = true; form.Close(); }
        };
        timer.Start();
        try { body(); }
        finally { timer.Stop(); }
        return seen;
    }

    /// <summary>The real Shell over temporary data, with the Shell settings directory exposed.</summary>
    private static void WithLayoutShell(Action<Tabs, string> test)
    {
        using var context = new UiContext();
        using var temp = new TestDirectory();
        string links = Path.Combine(temp.Root, "links.json");
        RozcestnikIntegrationTests.CreateFile(links);
        string shell = Path.Combine(temp.Root, "shell");
        using var tasks = new TaskService();
        using var rozcestnik = new RozcestnikModule(links); using var image = new ImageConverterModule(); using var calendar = new KalendarModule();
        using var xml = new XmlFeedExplorerModule();
        IModule[] modules = [rozcestnik, image, xml, calendar];
        using var host = new ModuleHost(modules, new(temp.Root), tasks);
        using var form = new MainForm(host, tasks, new(shell));
        try
        {
            form.WindowState = FormWindowState.Normal; form.Size = new Size(1280, 860); form.Location = new Point(60, 40);
            form.Show(); UiEvents();
            test(new Tabs(form, host, tasks, modules), shell);
        }
        finally { form.Close(); Pump(() => form.IsDisposed); }
    }

    private static void LayoutSettingsUi()
    {
        string? kept = null;
        WithLayoutShell((t, shell) =>
        {
            kept = shell;
            Check(t.Home.Mode == HomeLayoutKind.ClassicGrid, "Default layout is not Classic Grid");
            t.Card("Rozcestnik"); t.Card("Kalendar");
            UserControl calendar = t.Modules.Single(module => module.Info.Id == "Kalendar").Screen;
            ((HubButton)t.Form.Controls.Find("ShellSettings", true).Single()).PerformClick(); UiEvents();
            ((HubButton)t.Form.Controls.Find("SettingsSection1", true).Single()).PerformClick(); UiEvents();
            HomeLayoutPicker picker = Descendants(t.Form).OfType<HomeLayoutPicker>().Single();
            Check(picker.Visible && picker.Options.Count == 4 && picker.Selected == HomeLayoutKind.ClassicGrid, "Picker not shown with the current layout");
            Check(picker.Options.Select(option => option.AccessibleName).SequenceEqual(HomeLayoutCatalog.All.Select(entry => entry.Name)) &&
                picker.Options.All(option => option.AccessibleDescription == option.Entry.Description &&
                    option.AccessibilityObject.Role == AccessibleRole.RadioButton), "Option names, descriptions or roles");
            Check(picker.Options.Count(option => option.TabStop) == 1 && picker.Options[0].TabStop &&
                picker.Options[0].AccessibilityObject.State.HasFlag(AccessibleStates.Checked), "Roving Tab stop or checked state");
            Check(t.Form.Controls.Find("SettingsApplyHomeLayout", true).Length == 0, "Unexpected layout confirmation");
            Check(t.Form.Controls.Find("ApplyHomeCards", true).Length == 0, "Unexpected card confirmation");
            var style = (ComboBox)t.Form.Controls.Find("HomeCardStyle", true).Single();
            style.Focus();
            SendMessage(style.Handle, 0x100, (nint)Keys.Down, 0); SendMessage(style.Handle, 0x101, (nint)Keys.Down, 0); UiEvents();
            Check(t.Home.Options.Style == HomeCardStyle.Watermark, "Card style was not applied immediately");
            var dashboard = picker.Options[1];
            SendMessage(dashboard.Handle, 0x201, 1, MakeLParam(20, 20));
            SendMessage(dashboard.Handle, 0x202, 0, MakeLParam(20, 20)); UiEvents();
            Check(t.Home.Mode == HomeLayoutKind.DashboardWorkspace && t.Home.PanelBand.Width > 0,
                "Mouse selection did not rearrange Home immediately");
            picker.Options[0].AccessibilityObject.DoDefaultAction();
            Check(t.Home.Mode == HomeLayoutKind.ClassicGrid, "Returning to Classic Grid failed");
            Check(picker.Options.All(option => option.Height > 0 && option.Width > 0) &&
                picker.Options.All(option => picker.Options.Where(other => other != option).All(other => !other.Bounds.IntersectsWith(option.Bounds))),
                "Options overlap");

            // Keyboard: arrows move, End and Home jump; the focused option is the selected one.
            picker.Options[0].Focus(); UiEvents();
            void Key(Keys key)
            {
                Control focused = picker.Options.Single(option => option.Focused);
                SendMessage(focused.Handle, 0x100, (nint)key, 0); SendMessage(focused.Handle, 0x101, (nint)key, 0); UiEvents();
            }
            Key(Keys.Right);
            Check(picker.Selected == HomeLayoutKind.DashboardWorkspace && picker.Options[1].Focused && picker.Options[1].TabStop && !picker.Options[0].TabStop,
                "Right arrow");
            Key(Keys.End);
            Check(picker.Selected == HomeLayoutKind.EditorialWorkspace && picker.Options[3].Focused, "End");
            Key(Keys.Down);
            Check(picker.Selected == HomeLayoutKind.ClassicGrid, "Down wraps to the first option");
            Key(Keys.Left); Key(Keys.Left);
            Check(picker.Selected == HomeLayoutKind.ApplicationDock && t.Home.Mode == HomeLayoutKind.ApplicationDock,
                "Keyboard selection did not apply the dock");
            Check(t.Order.SequenceEqual(["Rozcestnik", "Kalendar", HubHeader.SettingsId]) &&
                ReferenceEquals(t.Modules.Single(module => module.Info.Id == "Kalendar").Screen, calendar), "Tabs or module context lost");
            string saved = File.ReadAllText(Path.Combine(shell, ShellSettingsStore.FileName));
            Check(saved.Contains("application-dock", StringComparison.Ordinal), "Layout not saved: " + saved);
            // MEM-01B: Settings are a tab; Escape returns to the module opened before them.
            Check(t.Key(Keys.Escape) && t.Form.ActiveModuleId == "Kalendar", "Leaving Settings lost the active module");
            t.Form.ShowHome(); UiEvents();
            Check(t.Home.Visible && t.Home.Overview.Visible && t.Home.Cards.All(card => card.Presentation == CardPresentation.Dock), "Dock not shown on Home");
            Check(t.Close("Rozcestnik", "Kalendar", HubHeader.SettingsId), "Tabs did not close");

            // A theme change keeps the layout; switching back to Classic Grid removes the key again.
            t.Form.SetTheme(HubTheme.Light); UiEvents();
            Check(t.Home.Mode == HomeLayoutKind.ApplicationDock, "Theme change reset the layout");
            t.Form.ChangeSettingsLayout(HomeLayoutKind.ClassicGrid);
            Check(!File.ReadAllText(Path.Combine(shell, ShellSettingsStore.FileName)).Contains("homeLayout", StringComparison.Ordinal),
                "Classic Grid must not be written");
            t.Form.ChangeSettingsLayout(HomeLayoutKind.EditorialWorkspace);

            // A new Shell over the same settings starts in the saved layout.
            using var tasks = new TaskService();
            using var fake = new FakeModule("Test1", "Testovací modul 1");
            using var host = new ModuleHost([fake], new(Path.Combine(shell, "..", "second")), tasks);
            using var second = new MainForm(host, tasks, new(shell));
            second.Show(); UiEvents();
            HubHome restored = Descendants(second).OfType<HubHome>().Single();
            Check(restored.Mode == HomeLayoutKind.EditorialWorkspace && restored.Visible, "Saved layout not used after a restart");
            second.Close(); Pump(() => second.IsDisposed);
        });
        Check(kept is not null, "Settings directory");
    }

    private static void ClockHolidayLayouts()
    {
        using var context = new UiContext();
        var time = new FakeTime(DateTimeOffset.UnixEpoch, TimeSpan.FromHours(1));
        time.Local(2026, 11, 16, 23, 59);
        var (window, home) = AdaptiveHome(time);
        using (window)
        {
            window.Show();
            foreach (HomeLayoutKind layout in AllLayouts)
            {
                home.Mode = layout;
                foreach (var (width, height) in new[] { (824, 506), (1904, 911) })
                {
                    window.ClientSize = new(width, height);
                    time.Local(2026, 11, 16, 23, 59); home.Clock.UpdateFace(schedule: false); home.PerformLayout(); UiEvents();
                    int plain = home.Clock.Height;
                    time.Local(2026, 11, 17, 0, 0); home.Clock.UpdateFace(schedule: false); UiEvents();
                    string state = $"{layout} {width}×{height} 17. 11.";
                    Check(home.Clock.Face.Holiday.Length > 30 && home.Clock.Height > plain, $"Holiday line missing at {state}: {plain}→{home.Clock.Height}");
                    Check(home.Clock.AccessibleName!.Contains(home.Clock.Face.Holiday, StringComparison.Ordinal), "Holiday not in the accessible name");
                    CheckGeometry(home, state);
                    CheckClockTier(home, state);
                }
            }
            // A tall window gives the full sizes of the tier.
            home.Mode = HomeLayoutKind.ApplicationDock;
            window.ClientSize = new(1904, 1200); home.PerformLayout(); UiEvents();
            Check(home.Clock.TimeSize == 110 && home.Clock.DateSize == 24 && home.Clock.DetailSize == 18, "Largest clock sizes");
            window.Close();
        }
    }

    // ---- Screenshots ------------------------------------------------------------------------------------------------

    private static string LayoutFile(HomeLayoutKind layout) => HomeLayoutCatalog.Of(layout).Id;

    private static void LayoutScreenshots(string directory)
    {
        Directory.CreateDirectory(directory);
        Rectangle screen = Screen.PrimaryScreen!.WorkingArea;
        var sizes = new[] { (840, 600), (1280, 720), (1920, 1080), (2560, 1440) }
            .Where(size => size.Item1 <= screen.Width && size.Item2 <= screen.Height).ToArray();
        var report = new List<string> { "Synthetic test data: Calendar notes and the backup state are synthetic (HomeSources.Synthetic)." };
        WithLayoutShell((t, _) =>
        {
            var settle = Stopwatch.StartNew();
            Pump(() => settle.ElapsedMilliseconds > 400);
            t.Home.SetSources(SyntheticSources(DateOnly.FromDateTime(DateTime.Now), DateTimeOffset.Now));
            foreach (HubTheme theme in new[] { HubTheme.Dark, HubTheme.Light })
            {
                string suffix = theme.ToString().ToLowerInvariant();
                t.Form.SetTheme(theme);
                foreach (HomeLayoutKind layout in AllLayouts)
                {
                    t.Form.ChangeSettingsLayout(layout);
                    foreach (var (width, height) in sizes)
                    {
                        t.Form.WindowState = FormWindowState.Normal;
                        SetWindowPos(t.Form.Handle, 0, 0, 0, width, height, 0x0004 | 0x0010);
                        t.Form.PerformLayout(); t.Home.AutoScrollPosition = Point.Empty; Settle(t.Home);
                        string name = $"rn031-{LayoutFile(layout)}-{width}x{height}-{suffix}.png";
                        using Bitmap bitmap = Capture(t.Form);
                        bitmap.Save(Path.Combine(directory, name), ImageFormat.Png);
                        report.Add($"{name}: real window {t.Form.Width}×{t.Form.Height} px, home {t.Home.ClientSize.Width}×{t.Home.ClientSize.Height} px at {t.Form.DeviceDpi} DPI");
                    }
                    // Home with open tabs.
                    t.Form.WindowState = FormWindowState.Normal;
                    SetWindowPos(t.Form.Handle, 0, 0, 0, 1920, 1080, 0x0004 | 0x0010);
                    t.Card("Rozcestnik"); t.Card("ImageConverter"); t.Card("Kalendar"); t.Form.ShowHome(); t.Home.AutoScrollPosition = Point.Empty; Settle(t.Home);
                    string tabs = $"rn031-{LayoutFile(layout)}-tabs-{suffix}.png";
                    using (Bitmap bitmap = Capture(t.Form)) bitmap.Save(Path.Combine(directory, tabs), ImageFormat.Png);
                    report.Add($"{tabs}: real window {t.Form.Width}×{t.Form.Height} px with three open tabs");
                    Check(t.Close([.. t.Order]), "Screenshot tabs did not close");
                }
                // Settings → Vzhled with the layout choice.
                SetWindowPos(t.Form.Handle, 0, 0, 0, 1280, 860, 0x0004 | 0x0010);
                t.Form.ChangeSettingsLayout(HomeLayoutKind.DashboardWorkspace);
                ((HubButton)t.Form.Controls.Find("ShellSettings", true).Single()).PerformClick(); UiEvents();
                ((HubButton)t.Form.Controls.Find("SettingsSection1", true).Single()).PerformClick(); UiEvents();
                HomeLayoutPicker picker = Descendants(t.Form).OfType<HomeLayoutPicker>().Single();
                picker.Options[1].Focus(); UiEvents();
                SendMessage(picker.Options[1].Handle, 0x100, (nint)Keys.Right, 0); SendMessage(picker.Options[1].Handle, 0x101, (nint)Keys.Right, 0); UiEvents();
                Check(picker.Selected == HomeLayoutKind.ApplicationDock, "Screenshot selection");
                string settings = $"rn031-settings-home-layout-{suffix}.png";
                using (Bitmap bitmap = Capture(t.Form)) bitmap.Save(Path.Combine(directory, settings), ImageFormat.Png);
                report.Add($"{settings}: real window {t.Form.Width}×{t.Form.Height} px, Settings → Vzhled → Domovská obrazovka");
                t.Form.ShowHome(); UiEvents(); // MEM-01B: Settings stay a tab; Home leaves them.
            }
        });

        // Larger windows and higher scales: the application's own controls on a stage of the physical size, drawn by
        // themselves (DrawToBitmap); the desktop is never captured. Above 100 % only the home is drawn.
        using var context = new UiContext();
        var time = new FakeTime(DateTimeOffset.UnixEpoch, TimeSpan.FromHours(1));
        time.Local(2026, 12, 6, 21, 53);
        // The home area of a maximized window: the screen minus the taskbar (48), the caption (31), the Shell header and
        // its status bar, all scaled. Only the home is drawn; the header and status bar have their own tests.
        void Compose(HomeLayoutKind layout, HubTheme theme, int physicalWidth, int physicalHeight, float scale, string name)
        {
            ShellPalette palette = ShellPalette.For(theme);
            using var window = new Form { FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, Location = new(0, 0), Size = new(400, 300) };
            int width = physicalWidth, height = physicalHeight - (int)Math.Round((48 + 31 + HubHeader.BarHeight + 34) * scale);
            var (unused, home) = AdaptiveHome(time);
            unused.Controls.Remove(home); unused.Dispose();
            home.Mode = layout;
            home.ApplyPalette(palette);
            home.Dock = DockStyle.None;
            home.Bounds = new(0, 0, width, height);
            window.Controls.Add(home);
            home.SetSources(SyntheticSources(DateOnly.FromDateTime(time.GetLocalNow().DateTime), time.GetUtcNow()));
            window.Show();
            home.ScaleOverride = scale == 1 ? null : scale; Settle(home);
            Check(home.Width == width && home.Height == height, "Home was resized");
            CheckGeometry(home, name);
            using var bitmap = new Bitmap(width, height);
            home.DrawToBitmap(bitmap, new Rectangle(0, 0, width, height));
            bitmap.Save(Path.Combine(directory, name), ImageFormat.Png);
            report.Add($"{name}: composed home area {width}×{height} px of a maximized {physicalWidth}×{physicalHeight} window = " +
                $"{home.ClientSize.Width / scale:0}×{home.ClientSize.Height / scale:0} logical at {scale:P0}");
            window.Close();
            home.Dispose();
        }
        foreach (HubTheme theme in new[] { HubTheme.Dark, HubTheme.Light })
        {
            string suffix = theme.ToString().ToLowerInvariant();
            foreach (HomeLayoutKind layout in AllLayouts)
            {
                foreach (var (w, h) in new[] { (3440, 1440), (3840, 2160) })
                    Compose(layout, theme, w, h, 1, $"rn031-{LayoutFile(layout)}-home-{w}x{h}-{suffix}.png");
                Compose(layout, theme, 2560, 1440, 1.5f, $"rn031-{LayoutFile(layout)}-home-2560x1440-150-{suffix}.png");
                Compose(layout, theme, 3840, 2160, 2f, $"rn031-{LayoutFile(layout)}-home-3840x2160-200-{suffix}.png");
            }
        }
        // The clock with the longest holiday name (17 November) in every layout.
        time.Local(2026, 11, 17, 9, 41);
        foreach (HomeLayoutKind layout in AllLayouts)
            Compose(layout, HubTheme.Dark, 1920, 1080, 1, $"rn031-{LayoutFile(layout)}-home-holiday-17-11-dark.png");
        File.WriteAllLines(Path.Combine(directory, "rn031-sizes.txt"), report);
        foreach (string line in report) Console.WriteLine(line);
    }
}
