using System.Diagnostics;
using System.Drawing.Imaging;
using RadimHub.Contracts;
using RadimHub.Modules.Kalendar.Data;
using RadimHub.Shell.UI;

/// <summary>
/// RH-077 / CAL-S3 (O10): the Home overview shows the start of timed Calendar events ("09:00", "Zítra 10:00") through the
/// existing asynchronous read and <see cref="CalendarQueries"/>. Synthetic data only; no user file is read or written.
/// </summary>
internal static partial class RadimNexusTests
{
    private static void RegisterCalendarTimeLogic(Action<string, Action> run)
    {
        run("CAL-S3 O10: Home labels a timed event with its start, relative or absolute", CalendarTimeLabels);
        run("CAL-S4: Home headline tells today's notes and events apart", CalendarTimeHeadline);
    }

    private static void RegisterCalendarTime(Action<string, Action> run, string? screenshots)
    {
        run("UI CAL-S3 O10: Home lists timed events in Calendar order with their start in every dashboard layout", CalendarTimeLayouts);
        if (screenshots is not null) run("UI CAL-S3 O10: capture Home with timed events in the dashboard layouts", () => CalendarTimeScreenshots(screenshots));
    }

    private static void CalendarTimeLabels()
    {
        var today = new DateOnly(2026, 12, 6);
        Check(HomeDashboard.When(new(today, today, "Volno", NoteKind.Volno, AllDay:true), today) == "Celý den · Dnes", "All day");
        Check(HomeDashboard.When(new(today.AddDays(-1), today, "Spoj", NoteKind.Jine, new(1439,2)), today).EndsWith("00:01"), "Continuation");
        var nine = new CalendarEntry(today, today, "Porada", NoteKind.Jine, new TimeSlot(9 * 60, 60));
        var tomorrow = new CalendarEntry(today.AddDays(1), today.AddDays(1), "Schůzka", NoteKind.Jine, new TimeSlot(10 * 60, 30));
        var later = new CalendarEntry(today.AddDays(3), today.AddDays(3), "Servis", NoteKind.Jine, new TimeSlot(8 * 60 + 30, 15));
        var late = new CalendarEntry(today, today, "Pozdní", NoteKind.Jine, new TimeSlot(23 * 60 + 59, 1));
        Check(HomeDashboard.When(nine, today) == "09:00", "Today: only the time, got " + HomeDashboard.When(nine, today));
        Check(HomeDashboard.When(tomorrow, today) == "Zítra 10:00", "Tomorrow: " + HomeDashboard.When(tomorrow, today));
        Check(HomeDashboard.When(later, today) == "st 9. 12. 08:30", "Later day: " + HomeDashboard.When(later, today));
        Check(HomeDashboard.When(late, today) == "23:59", "Last minute: " + HomeDashboard.When(late, today));
        // Stale data never claim "Dnes" or "Zítra": the absolute day comes with the time.
        Check(HomeDashboard.When(nine, null) == "ne 6. 12. 09:00" && HomeDashboard.When(tomorrow, null) == "po 7. 12. 10:00", "Stale timed entries");
        // Untimed entries keep their CAL-S2 labels.
        Check(HomeDashboard.When(new CalendarEntry(today, today, "Úklid", NoteKind.Jine), today) == "Dnes", "Untimed today unchanged");
    }

    /// <summary>Očekávaný text s pevnými mezerami: „~“ znamená U+00A0.</summary>
    private static string Fixed(string text) => text.Replace('~', (char)0xA0);

    private static void CalendarTimeHeadline()
    {
        var today = new DateOnly(2026, 12, 6);
        CalendarOverview Ready(int count, int events) => new(DataState.Ready, today, [new(today, today, "Porada", NoteKind.Jine)], 0, null, count, events);
        foreach ((int count, int events, string expected) in new[]
        {
            (1, 0, "Dnes 1 poznámka"), (3, 0, "Dnes 3 poznámky"), (5, 0, "Dnes 5 poznámek"),
            (1, 1, "Dnes 1 událost"), (2, 2, "Dnes 2 události"), (5, 5, "Dnes 5 událostí"),
            (3, 2, Fixed("Dnes 1~poznámka a~2~události")), (7, 1, Fixed("Dnes 6~poznámek a~1~událost")),
            (4, 2, Fixed("Dnes 2~poznámky a~2~události")),
            (0, 0, "Nejbližší poznámky"),
        })
            Check(HomeDashboard.CalendarHeadline(Ready(count, events)) == expected, $"{count}/{events}: {HomeDashboard.CalendarHeadline(Ready(count, events))}");
        // Neaktuální data dnešek nepočítají (RN-04 P3-02) ani s událostmi.
        Check(HomeDashboard.CalendarHeadline(Ready(3, 2) with { State = DataState.Stale }) == "Poznámky načtené 6. 12.", "Stale headline");
    }

    private static CalendarDocument TimedHomeDocument(DateOnly today, out int sequence)
    {
        int next = 0;
        CalendarNote Note(string text, int day, TimeSlot? time, string? detail = null) =>
            new(Guid.NewGuid(), ++next, text, today.AddDays(day), today.AddDays(day), NoteKind.Jine, time, detail);
        CalendarNote[] notes =
        [
            Note("Schůzka s dodavatelem", 1, new TimeSlot(10 * 60, 60)),
            Note("Porada týmu", 0, new TimeSlot(9 * 60, 30), "Podrobnosti se na domovské obrazovce nezobrazují"),
            Note("Úklid kanceláře", 0, null),
            Note("Lékař", 1, null),
            Note("Ranní kontrola", 0, new TimeSlot(7 * 60 + 15, 15)),
        ];
        sequence = next;
        return CalendarDocument.Create(notes, next + 1);
    }

    private static void CalendarTimeLayouts()
    {
        using var context = new UiContext();
        var time = new FakeTime(DateTimeOffset.UnixEpoch, TimeSpan.FromHours(1));
        time.Local(2026, 12, 6, 8, 0);
        var today = new DateOnly(2026, 12, 6);
        var (window, home) = AdaptiveHome(time);
        using (window)
        {
            window.ClientSize = new(1600, 900);
            window.Show(); UiEvents();
            CalendarDocument document = TimedHomeDocument(today, out _);
            home.SetSources(new HomeSources(() => document, null));
            foreach (HomeLayoutKind layout in new[] { HomeLayoutKind.DashboardWorkspace, HomeLayoutKind.ApplicationDock, HomeLayoutKind.EditorialWorkspace })
            {
                home.Mode = layout;
                home.Visible = false; UiEvents(); home.Visible = true;
                Settle(home);
                CalendarOverview calendar = home.Data.Calendar;
                // Calendar order: per day untimed notes first (as written), then events by start.
                string[] order = calendar.Entries.Select(e => e.Text).ToArray();
                Check(order.SequenceEqual(["Úklid kanceláře", "Ranní kontrola", "Porada týmu", "Lékař", "Schůzka s dodavatelem"]),
                    $"{layout}: order " + string.Join(", ", order));
                Check(calendar.Entries[2].Time == new TimeSlot(9 * 60, 30) && calendar.TodayCount == 3 && calendar.TodayEvents == 2,
                    $"{layout}: time and today counts carried");
                string description = home.Overview.AccessibleDescription!;
                Check(description.Contains(Fixed("Calendar · 14 dní: Dnes 1~poznámka a~2~události."), StringComparison.Ordinal), $"{layout}: headline in: {description}");
                foreach (string part in new[] { "Dnes  Jiné · Úklid kanceláře", "07:15  Jiné · Ranní kontrola", "09:00  Jiné · Porada týmu",
                             "Zítra  Jiné · Lékař", "Zítra 10:00  Jiné · Schůzka s dodavatelem" })
                    Check(description.Contains(part, StringComparison.Ordinal), $"{layout}: '{part}' missing in: {description}");
                Check(!description.Contains("Podrobnosti", StringComparison.Ordinal), $"{layout}: details must not be shown on Home");
            }
        }
    }

    private static void CalendarTimeScreenshots(string directory)
    {
        directory = Path.Combine(directory, "cal-s3");
        Directory.CreateDirectory(directory);
        var report = new List<string> { "Synthetic test data: Calendar events and the backup state are synthetic (HomeSources.Synthetic)." };
        WithLayoutShell((t, _shell) =>
        {
            var settle = Stopwatch.StartNew();
            Pump(() => settle.ElapsedMilliseconds > 400);
            CalendarDocument document = TimedHomeDocument(DateOnly.FromDateTime(DateTime.Now), out _);
            t.Home.SetSources(new HomeSources(() => document, () => new BackupReading("zapnuté plány: 1", DateTimeOffset.Now.AddHours(-5))) { Synthetic = true });
            foreach (HubTheme theme in new[] { HubTheme.Dark, HubTheme.Light })
            {
                string suffix = theme.ToString().ToLowerInvariant();
                t.Form.SetTheme(theme);
                t.Form.WindowState = FormWindowState.Normal;
                SetWindowPos(t.Form.Handle, 0, 0, 0, 1920, 1080, 0x0004 | 0x0010);
                foreach ((HomeLayoutKind layout, string name) in new[] { (HomeLayoutKind.DashboardWorkspace, "dashboard"),
                             (HomeLayoutKind.ApplicationDock, "dock"), (HomeLayoutKind.EditorialWorkspace, "editorial") })
                {
                    t.Form.ChangeSettingsLayout(layout);
                    t.Home.Visible = false; UiEvents(); t.Home.Visible = true;
                    t.Form.PerformLayout(); t.Home.AutoScrollPosition = Point.Empty; Settle(t.Home);
                    Check(t.Home.Data.Calendar.Entries.Any(e => e.Time is not null), "Timed events loaded");
                    string file = $"home-timed-{name}-{suffix}.png";
                    using (Bitmap bitmap = Capture(t.Form)) bitmap.Save(Path.Combine(directory, file), ImageFormat.Png);
                    report.Add($"{file}: real window {t.Form.Width}×{t.Form.Height} px at {t.Form.DeviceDpi} DPI (physical), {layout}");
                }
            }
        });
        File.WriteAllLines(Path.Combine(directory, "home-timed-sizes.txt"), report);
    }
}
