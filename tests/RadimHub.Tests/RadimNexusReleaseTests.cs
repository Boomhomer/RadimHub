using System.Diagnostics;
using System.Drawing.Imaging;
using RadimHub.Contracts;
using RadimHub.Modules.Kalendar.Data;
using RadimHub.Shell.UI;

/// <summary>
/// RH-066 / RN-04 Release Qualification: regression tests for the review findings of RN-03.1 (P2-01, P3-01, P3-02).
/// Every read is gated by the test, so the order of reads, deactivation and stop is deterministic.
/// </summary>
internal static partial class RadimNexusTests
{
    private static void RegisterReleaseLogic(Action<string, Action> run)
    {
        run("RN-04 P3-01/P3-02: Calendar headline counts all of today's notes; stale data use absolute dates", ReleaseCalendarTexts);
    }

    private static void RegisterRelease(Action<string, Action> run, string? screenshots)
    {
        run("UI RN-04 P2-01: a deactivated overview starts no further read, keeps no duplicate and resumes on return", ReleaseDeactivation);
        run("UI RN-04 P2-01: closing the home during a read drops the late result", ReleaseShutdown);
        run("UI RN-04 P3-01: today's count covers every note of the day, multi-day included, beyond the five shown", ReleaseTodayCount);
        run("UI RN-04 P3-02: a failed read after midnight keeps stale notes without Dnes or Zítra; recovery restores them", ReleaseMidnight);
        if (screenshots is not null) run("UI RN-04: capture the corrected overview and the released versions", () => ReleaseScreenshots(screenshots));
    }

    /// <summary>A source whose every read waits for <see cref="Release"/>; counts calls and the most parallel reads.</summary>
    private sealed class GatedRead<T>(Func<T> value) : IDisposable
    {
        private readonly SemaphoreSlim _gate = new(0);
        private readonly Lock _lock = new();
        private int _running, _calls, _maxRunning;
        public int Calls { get { lock (_lock) return _calls; } }
        public int MaxRunning { get { lock (_lock) return _maxRunning; } }
        public Func<T> Value { get; set; } = value;

        public T Read()
        {
            lock (_lock) { _calls++; _running++; _maxRunning = Math.Max(_maxRunning, _running); }
            try
            {
                Check(_gate.Wait(TimeSpan.FromSeconds(10)), "A gated read was never released");
                return Value();
            }
            finally { lock (_lock) _running--; }
        }

        public void Release() => _gate.Release();
        public void Dispose() => _gate.Dispose();
    }

    private static void ReleaseCalendarTexts()
    {
        var today = new DateOnly(2026, 12, 6);
        CalendarOverview Ready(int count) => new(DataState.Ready, today, [new(today, today, "Porada", NoteKind.Jine)], 0, null, count);
        Check(HomeDashboard.CalendarHeadline(Ready(0)) == "Nejbližší poznámky", "No note today");
        Check(HomeDashboard.CalendarHeadline(Ready(1)) == "Dnes 1 poznámka", "One note today");
        Check(HomeDashboard.CalendarHeadline(Ready(3)) == "Dnes 3 poznámky", "Three notes today");
        Check(HomeDashboard.CalendarHeadline(Ready(5)) == "Dnes 5 poznámek", "Five notes today");
        Check(HomeDashboard.CalendarHeadline(Ready(7)) == "Dnes 7 poznámek", "Seven notes today, more than shown");
        // Stale data name the day they were read on; their count of "today" is not claimed for the current day.
        Check(HomeDashboard.CalendarHeadline(Ready(2) with { State = DataState.Stale }) == "Poznámky načtené 6. 12.", "Stale headline");

        var single = new CalendarEntry(today, today, "Porada", NoteKind.Jine);
        var next = new CalendarEntry(today.AddDays(1), today.AddDays(1), "Lékař", NoteKind.Lekar);
        var running = new CalendarEntry(today.AddDays(-1), today.AddDays(1), "Volno", NoteKind.Volno);
        var later = new CalendarEntry(today.AddDays(3), today.AddDays(5), "Hory", NoteKind.Volno);
        Check(HomeDashboard.When(single, today) == "Dnes" && HomeDashboard.When(next, today) == "Zítra", "Relative labels");
        Check(HomeDashboard.When(running, today) == "do 7. 12.", "Running note: " + HomeDashboard.When(running, today));
        Check(HomeDashboard.When(later, today) == "st 9. 12. – 11. 12.", "Later range: " + HomeDashboard.When(later, today));
        // Stale: absolute dates only.
        Check(HomeDashboard.When(single, null) == "ne 6. 12." && HomeDashboard.When(next, null) == "po 7. 12.", "Absolute single days");
        Check(HomeDashboard.When(running, null) == "so 5. 12. – 7. 12.", "Absolute running note: " + HomeDashboard.When(running, null));
    }

    private static void ReleaseDeactivation()
    {
        using var context = new UiContext();
        var today = new DateOnly(2026, 12, 6);
        CalendarDocument first = CalendarDocument.Create([new(Guid.NewGuid(), 1, "Porada", today, today, NoteKind.Jine)], 2);
        CalendarDocument second = CalendarDocument.Create([new(Guid.NewGuid(), 1, "Porada", today, today, NoteKind.Jine),
            new(Guid.NewGuid(), 2, "Lékař", today, today, NoteKind.Lekar)], 3);
        using var calendar = new GatedRead<CalendarDocument>(() => first);
        using var backups = new GatedRead<BackupReading>(() => new BackupReading("zapnuté plány: 1", null));
        var sources = new HomeSources(calendar.Read, backups.Read);
        var data = new HomeDashboardData(4, today) { Sources = sources };
        void Release(int calendarReads, int backupReads)
        {
            for (int i = 0; i < calendarReads; i++) calendar.Release();
            for (int i = 0; i < backupReads; i++) backups.Release();
        }

        // A read in progress, another one requested, then the home deactivates (module tab, Classic Grid, minimized):
        // the running read finishes and publishes, the request does not start another read.
        data.Active = true; data.Refresh(today);
        Pump(() => calendar.Calls == 1 && backups.Calls == 1);
        data.Refresh(today); sources.NotifyBackups();
        data.Active = false;
        Release(1, 1);
        Pump(() => data.Reads == 2 && !data.Busy);
        for (int i = 0; i < 5; i++) { UiEvents(); Thread.Sleep(5); }
        Check(calendar.Calls == 1 && backups.Calls == 1, $"A deactivated overview started another read ({calendar.Calls}, {backups.Calls})");
        Check(data.Calendar.State == DataState.Ready && data.Backups.State == DataState.Ready, "The running read did not publish");
        sources.NotifyBackups(); UiEvents();
        Check(backups.Calls == 1 && !data.Busy, "A backup change read while inactive");

        // Return to Home: one fresh read of each source with the data changed meanwhile.
        calendar.Value = () => second;
        data.Active = true; data.Refresh(today);
        Pump(() => calendar.Calls == 2 && backups.Calls == 2);
        Release(1, 1);
        Pump(() => data.Reads == 4 && !data.Busy);
        Check(data.Calendar.TodayCount == 2, "Return to Home did not show the current data");

        // Hidden and shown again during a read: the request is kept, served after the running read, never in parallel.
        data.Refresh(today);
        Pump(() => calendar.Calls == 3 && backups.Calls == 3);
        data.Active = false; data.Active = true; data.Refresh(today);
        UiEvents();
        Check(calendar.Calls == 3 && backups.Calls == 3, "A second read started in parallel");
        Release(1, 1);
        Pump(() => calendar.Calls == 4 && backups.Calls == 4);
        Release(1, 1);
        Pump(() => data.Reads == 8 && !data.Busy);
        Check(calendar.MaxRunning == 1 && backups.MaxRunning == 1, "Reads ran in parallel");

        // Stop (shutdown) during a read: nothing is published or raised afterwards and nothing starts again.
        int raised = 0;
        data.Changed += () => raised++;
        data.Refresh(today);
        Pump(() => calendar.Calls == 5 && backups.Calls == 5);
        data.Stop();
        Release(1, 1);
        Pump(() => !data.Busy);
        Check(raised == 0 && data.Reads == 8, $"A stopped overview published a late result ({raised}, {data.Reads})");
        data.Refresh(today); sources.NotifyBackups(); UiEvents();
        Check(calendar.Calls == 5 && backups.Calls == 5 && !data.Busy, "A stopped overview read again");
    }

    private static void ReleaseShutdown()
    {
        using var context = new UiContext();
        var time = new FakeTime(DateTimeOffset.UnixEpoch, TimeSpan.FromHours(1));
        time.Local(2026, 12, 6, 10, 0);
        var today = new DateOnly(2026, 12, 6);
        using var calendar = new GatedRead<CalendarDocument>(() => CalendarDocument.Create([], 1));
        using var backups = new GatedRead<BackupReading>(() => new BackupReading("zapnuté plány: 1", null));
        var (window, home) = AdaptiveHome(time);
        HomeDashboardData data = home.Data;
        using (window)
        {
            window.ClientSize = new(1600, 900);
            home.Mode = HomeLayoutKind.DashboardWorkspace;
            window.Show(); UiEvents();
            home.SetSources(new HomeSources(calendar.Read, backups.Read));
            Pump(() => calendar.Calls == 1 && backups.Calls == 1);
            int raised = 0;
            data.Changed += () => raised++;
            window.Close();
            Check(home.IsDisposed, "Home not disposed");
            calendar.Release(); backups.Release();
            Pump(() => !data.Busy);
            Check(raised == 0 && data.Reads == 0, "A late result reached a closed home");
            Check(calendar.Calls == 1 && backups.Calls == 1, "Closing the home started a read");
        }
    }

    private static void ReleaseTodayCount()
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
            int sequence = 0;
            CalendarNote Note(string text, int from, int to) =>
                new(Guid.NewGuid(), ++sequence, text, today.AddDays(from), today.AddDays(to), NoteKind.Jine);
            void Expect(CalendarNote[] notes, int count, int shown, int more, string headline, string? moreText)
            {
                home.SetSources(new HomeSources(() => CalendarDocument.Create(notes, sequence + 1), null));
                Settle(home);
                CalendarOverview calendar = home.Data.Calendar;
                Check(calendar.TodayCount == count && calendar.Entries.Count == shown && calendar.More == more,
                    $"{headline}: today {calendar.TodayCount}, shown {calendar.Entries.Count}, more {calendar.More}");
                string description = home.Overview.AccessibleDescription!;
                Check(description.Contains("Calendar · 14 dní: " + headline + ".", StringComparison.Ordinal), "Headline: " + description);
                Check(moreText is null ? !description.Contains("v Calendaru", StringComparison.Ordinal)
                    : description.Contains(moreText, StringComparison.Ordinal), "More notes: " + description);
            }

            // An ended note (yesterday) never counts; notes from tomorrow are upcoming, not today's.
            Expect([Note("Včera", -1, -1), Note("Zítra", 1, 1), Note("Pozítří", 2, 2)], 0, 2, 0, "Nejbližší poznámky", null);
            Expect([Note("Dovolená", -1, 1)], 1, 1, 0, "Dnes 1 poznámka", null);
            Expect([Note("Porada", 0, 0), Note("Dovolená", -2, 3), Note("Zítra", 1, 1), Note("Školení", 0, 0)], 3, 4, 0,
                "Dnes 3 poznámky", null);
            // Seven today (one multi-day) and two later: five shown, four more; the count is not limited to the five shown.
            Expect([.. Enumerable.Range(1, 6).Select(index => Note("Úkol " + index, 0, 0)), Note("Dovolená", -3, 2),
                Note("Zítra", 1, 1), Note("Později", 5, 5)], 7, 5, 4, "Dnes 7 poznámek", "a 4 další poznámky v Calendaru");
        }
    }

    private static void ReleaseMidnight()
    {
        using var context = new UiContext();
        var time = new FakeTime(DateTimeOffset.UnixEpoch, TimeSpan.FromHours(1));
        time.Local(2026, 12, 6, 23, 59);
        var today = new DateOnly(2026, 12, 6);
        var (window, home) = AdaptiveHome(time);
        using (window)
        {
            window.ClientSize = new(1600, 900);
            home.Mode = HomeLayoutKind.DashboardWorkspace;
            window.Show(); UiEvents();
            CalendarDocument document = CalendarDocument.Create(
            [
                new(Guid.NewGuid(), 1, "Porada", today, today, NoteKind.Jine),
                new(Guid.NewGuid(), 2, "Lékař", today.AddDays(1), today.AddDays(1), NoteKind.Lekar),
                new(Guid.NewGuid(), 3, "Volno", today.AddDays(-1), today.AddDays(2), NoteKind.Volno)
            ], 4);
            bool fail = false;
            home.SetSources(new HomeSources(() => fail ? throw new IOException("locked") : document, null));
            Settle(home);
            string CalendarText()
            {
                string description = home.Overview.AccessibleDescription!;
                int start = description.IndexOf("Calendar · 14 dní:", StringComparison.Ordinal);
                int end = description.IndexOf("Zálohování:", start, StringComparison.Ordinal);
                Check(start >= 0 && end > start, "Calendar section not described: " + description);
                return description[start..end];
            }
            string before = CalendarText();
            Check(home.Data.Calendar.State == DataState.Ready && before.Contains("Dnes 2 poznámky.", StringComparison.Ordinal) &&
                before.Contains("Zítra", StringComparison.Ordinal) && before.Contains("do 8. 12.", StringComparison.Ordinal), "Before midnight: " + before);

            // Midnight: the clock's new day rereads, the read fails. The last data stay, stale, with absolute dates only.
            fail = true;
            time.Local(2026, 12, 7, 0, 0); home.Clock.UpdateFace(schedule: false); Settle(home);
            CalendarOverview stale = home.Data.Calendar;
            string after = CalendarText();
            Check(stale.State == DataState.Stale && stale.Today == today && stale.Entries.Count == 3, $"Not stale: {stale.State} {stale.Today}");
            Check(!after.Contains("Dnes", StringComparison.Ordinal) && !after.Contains("Zítra", StringComparison.Ordinal), "Relative labels on stale data: " + after);
            Check(after.Contains("Poznámky načtené 6. 12.", StringComparison.Ordinal) && after.Contains("ne 6. 12.", StringComparison.Ordinal) &&
                after.Contains("po 7. 12.", StringComparison.Ordinal) && after.Contains("so 5. 12. – 8. 12.", StringComparison.Ordinal) &&
                after.Contains("nemusí být aktuální", StringComparison.Ordinal), "Stale presentation: " + after);

            // The source recovers (the next return to Home): current data for the new day, relative labels again.
            fail = false;
            home.Visible = false; UiEvents(); home.Visible = true; Settle(home);
            CalendarOverview fresh = home.Data.Calendar;
            string recovered = CalendarText();
            Check(fresh.State == DataState.Ready && fresh.Today == today.AddDays(1) && fresh.TodayCount == 2 && fresh.Message is null,
                $"Not recovered: {fresh.State} {fresh.Today} {fresh.TodayCount}");
            Check(recovered.Contains("Dnes 2 poznámky.", StringComparison.Ordinal) && recovered.Contains("Dnes", StringComparison.Ordinal) &&
                !recovered.Contains("Porada", StringComparison.Ordinal) && !recovered.Contains("nemusí být aktuální", StringComparison.Ordinal),
                "Recovered presentation: " + recovered);
        }
    }

    /// <summary>
    /// Real Shell windows (PrintWindow of the client area) with the real modules, so the cards show the released versions.
    /// Calendar notes and the backup state are synthetic and the overview says so.
    /// </summary>
    private static void ReleaseScreenshots(string directory)
    {
        Directory.CreateDirectory(directory);
        var report = new List<string> { "Synthetic test data: Calendar notes and the backup state are synthetic (HomeSources.Synthetic)." };
        WithLayoutShell((t, _) =>
        {
            var settle = Stopwatch.StartNew();
            Pump(() => settle.ElapsedMilliseconds > 400);
            DateOnly today = DateOnly.FromDateTime(DateTime.Now);
            int sequence = 0;
            CalendarNote Note(string text, int from, int to, NoteKind kind) =>
                new(Guid.NewGuid(), ++sequence, text, today.AddDays(from), today.AddDays(to), kind);
            CalendarNote[] notes =
            [
                Note("Porada týmu", 0, 0, NoteKind.Jine), Note("Kontrola faktur", 0, 0, NoteKind.Jine),
                Note("Školení bezpečnosti práce", 0, 0, NoteKind.Jine), Note("Telefonát s dodavatelem", 0, 0, NoteKind.Jine),
                Note("Revize smlouvy", 0, 0, NoteKind.HomeOffice), Note("Příprava prezentace", 0, 0, NoteKind.HomeOffice),
                Note("Služební cesta Brno", -1, 1, NoteKind.Jine), Note("Kontrola v 9:30", 1, 1, NoteKind.Lekar),
                Note("Servis auta", 4, 4, NoteKind.Jine)
            ];
            CalendarDocument document = CalendarDocument.Create(notes, sequence + 1);
            bool fail = false;
            t.Home.SetSources(new HomeSources(() => fail ? throw new IOException("locked") : document,
                () => new BackupReading("zapnuté plány: 1", DateTimeOffset.Now.AddHours(-5))) { Synthetic = true });
            foreach (HubTheme theme in new[] { HubTheme.Dark, HubTheme.Light })
            {
                string suffix = theme.ToString().ToLowerInvariant();
                t.Form.SetTheme(theme);
                t.Form.WindowState = FormWindowState.Normal;
                SetWindowPos(t.Form.Handle, 0, 0, 0, 1920, 1080, 0x0004 | 0x0010);
                void Save(string name, string what)
                {
                    t.Form.PerformLayout(); t.Home.AutoScrollPosition = Point.Empty; Settle(t.Home);
                    using (Bitmap bitmap = Capture(t.Form)) bitmap.Save(Path.Combine(directory, name), ImageFormat.Png);
                    report.Add($"{name}: real window {t.Form.Width}×{t.Form.Height} px at {t.Form.DeviceDpi} DPI, {what}");
                }

                // Classic Grid: the cards show the versions of this release.
                t.Form.ChangeSettingsLayout(HomeLayoutKind.ClassicGrid);
                Save($"rn04-classic-grid-versions-{suffix}.png", "Classic Grid with the released module versions");

                // P3-01: seven notes today (one multi-day), five shown, the headline counts all of them.
                fail = false;
                t.Form.ChangeSettingsLayout(HomeLayoutKind.DashboardWorkspace);
                t.Home.Visible = false; UiEvents(); t.Home.Visible = true;
                Save($"rn04-dashboard-today-count-{suffix}.png", "Dashboard Workspace, seven notes today, five shown");
                Check(t.Home.Data.Calendar.State == DataState.Ready && t.Home.Data.Calendar.TodayCount == 7, "Today count screenshot");

                // P3-02: a failed read after a successful one keeps the notes as stale with absolute dates.
                fail = true;
                t.Home.Visible = false; UiEvents(); t.Home.Visible = true;
                Save($"rn04-dashboard-stale-{suffix}.png", "Dashboard Workspace, stale notes after a failed read");
                Check(t.Home.Data.Calendar.State == DataState.Stale, "Stale screenshot");
                fail = false;
            }
        });
        File.WriteAllLines(Path.Combine(directory, "rn04-sizes.txt"), report);
    }
}
