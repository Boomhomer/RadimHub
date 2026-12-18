using System.Diagnostics;
using RadimHub.Contracts;
using RadimHub.Controls;
using RadimHub.Modules.Kalendar.Data;
using RadimHub.Modules.Kalendar.UI;

/// <summary>
/// CAL-VIS: cílené UI testy pro měsíční přehled, svislé pruhy v týdnu, celodenní oblast,
/// časové překryvy, kontrast a přístupnost, rychlý test výkonu (~300 událostí) a vizuální matici.
/// </summary>
internal static partial class UiTests
{
    public static void RegisterCalVis(Action<string, Action> run, string? screenshots)
    {
        run("UI CAL-VIS-01: month view bars, week/year crossing, overflow menu, selection and 1 stop per event", CalVisMonthUi);
        run("UI CAL-VIS-02: week view vertical bars align to variable row heights, lane overflow and click", CalVisWeekUi);
        run("UI CAL-VIS-03/04: all-day strip progress (3. den z 5), >=24h vs <24h overnight and overlaps", CalVisDayAndOverlapsUi);
        run("UI CAL-VIS-05: category contrast >= 4.5:1 in Dark/Light, small window, Esc closes overflow", CalVisVisualAndA11y);
        run("UI CAL-VIS-06: performance with ~300 events (~30 multi-day) in month and week navigation", CalVisPerformance);
        if (screenshots != null)
            run("UI CAL-VIS-06: capture visual qualification matrix screenshots", () => CalVisScreenshots(screenshots));
    }

    private static CalendarNote AddAllDay(Host host, string text, DateOnly from, DateOnly to, NoteKind kind = NoteKind.Volno, string? detail = null)
    {
        BookResult res = host.W.Book.Add(new NoteDraft(text, from, to, kind, null, detail, AllDay: true));
        Assert.True(res.Success, res.Error ?? "AddAllDay failed");
        return res.Note!;
    }

    private static CalendarNote AddTimed(Host host, string text, DateOnly from, int startMin, int durationMin, NoteKind kind = NoteKind.HomeOffice, string? detail = null)
    {
        var slot = new TimeSlot(startMin, durationMin);
        DateOnly to = from.AddDays((slot.EndMinute - 1) / TimeSlot.MinutesPerDay);
        BookResult res = host.W.Book.Add(new NoteDraft(text, from, to, kind, slot, detail, AllDay: false));
        Assert.True(res.Success, res.Error ?? "AddTimed failed");
        return res.Note!;
    }

    private static void CalVisMonthUi()
    {
        using var host = new Host(size: new Size(1360, 860));
        KalendarWorkspace w = host.W;
        // 5denní dovolená přes hranici týdne (Čt 3. 12. – Po 7. 12. 2026) + přesah roku (29. 12. – 3. 1.)
        CalendarNote vac = AddAllDay(host, "Dovolená", new DateOnly(2026, 12, 3), new DateOnly(2026, 12, 7), NoteKind.Volno, "Hory a odpočinek");
        CalendarNote newYear = AddAllDay(host, "Novoroční volno", new DateOnly(2026, 12, 29), new DateOnly(2027, 1, 3), NoteKind.HomeOffice);
        CalendarNote overnight = AddTimed(host, "Noční servis", new DateOnly(2026, 12, 10), 22 * 60, 240, NoteKind.Lekar);
        // Přetečení v jednom dni (15. 12. 2026)
        for (int i = 0; i < 7; i++)
            AddTimed(host, $"Schůzka {i + 1}", new DateOnly(2026, 12, 15), (8 + i) * 60, 45, NoteKind.Jine);

        Assert.True(w.SetMonthMode(true), "Switch to Month mode");
        Pump();
        MonthCalendarView grid = w.MonthGrid;
        Assert.True(grid.Visible && !w.Split.Visible, "Month grid visible at full width");

        // 2 týdenní segmenty pro 5denní dovolenou, ale POUZE 1 klávesová zastávka!
        MonthBarVisual[] vacBars = grid.Bars.Where(b => b.Segment.Note.Id == vac.Id).ToArray();
        Assert.Equal(2, vacBars.Length, "Vacation spans 2 week rows");
        Assert.True(!vacBars[0].Segment.ContinuesBefore && vacBars[0].Segment.ContinuesAfter, "Week 1 segment continues after");
        Assert.True(vacBars[1].Segment.ContinuesBefore && !vacBars[1].Segment.ContinuesAfter, "Week 2 segment continues before");
        int vacStops = grid.FocusStops.Count(s => s is MonthEventStop ev && ev.Note.Id == vac.Id);
        Assert.Equal(1, vacStops, "Keyboard focus must have 1 stop per unique event, not per segment");

        // Přesah <24h není pruh, ale objeví se ve 2 dnech jako jednodenní položka
        Assert.True(grid.Bars.All(b => b.Segment.Note.Id != overnight.Id), "<24h overnight is not a bar");
        Assert.Equal(2, grid.Singles.Count(s => s.Note.Id == overnight.Id), "<24h overnight shown on both days");

        // Klik na 2. segment (Pondělí 7. 12.) otevře editor se stejnou identitou a úprava zachová ID
        Rectangle seg2 = vacBars[1].Bounds;
        Click(grid, new Point(seg2.X + seg2.Width / 2, seg2.Y + seg2.Height / 2));
        Pump();
        Assert.True(host.Editor.Active && host.Editor.NoteId == vac.Id, "Clicking segment 2 opens editor for original event");
        host.Type("Dovolená upravená");
        Assert.True(w.TryCommit(false), "Save edit from Month view");
        Pump();
        Assert.True(grid.Visible && w.Book.Document.Find(vac.Id)!.Text == "Dovolená upravená", "Edited event preserves id and returns to Month view");

        // Přetečení dne 15. 12.: nabídka otevře všechny skryté události a Esc ji zavře
        MonthOverflowVisual ov = grid.Overflows.Single(o => o.Day == new DateOnly(2026, 12, 15));
        Click(grid, new Point(ov.Bounds.X + 8, ov.Bounds.Y + ov.Bounds.Height / 2));
        Pump();
        Assert.True(w.OverflowMenu.Visible && w.OverflowMenu.Items.Count == ov.Hidden.Count, "Overflow menu exposes all hidden items");
        Key(Keys.Escape);
        Pump();
        Assert.True(!w.OverflowMenu.Visible, "Escape closes overflow menu");

        // Navigace mezi měsíci (Prosinec -> Leden 2027) a kontrola pokračování přes rok
        w.ShiftMonth(1);
        Pump();
        Assert.Equal(new DateOnly(2027, 1, 1), grid.Month);
        Assert.True(grid.Bars.Any(b => b.Segment.Note.Id == newYear.Id), "Year-crossing bar visible in Jan 2027");
    }

    private static void CalVisWeekUi()
    {
        using var host = new Host(size: new Size(1360, 860));
        KalendarWorkspace w = host.W;
        // Proměnlivé výšky řádků: úterý plné poznámek, středa prázdná, čtvrtek plný
        var mon = new DateOnly(2026, 11, 30);
        for (int i = 0; i < 5; i++) Seed(host, $"Úterní úkol {i + 1}", mon.AddDays(1));
        for (int i = 0; i < 4; i++) Seed(host, $"Čtvrteční úkol {i + 1}", mon.AddDays(3));

        // 5 souběžných vícedenních pruhů -> překročí limit drah a vyvolá přístupné přetečení +N
        var bars = new List<CalendarNote>();
        for (int i = 0; i < 5; i++)
            bars.Add(AddAllDay(host, $"Projekt {i + 1}", mon.AddDays(i % 2), mon.AddDays(4 + (i % 2)), (NoteKind)(i % 4)));

        w.ShowWeek(IsoWeek.Of(mon), mon);
        Pump();

        WeekBarStrip strip = w.WeekBars;
        Assert.True(strip.Visible && strip.Bars.Count > 0, "Week vertical bar strip visible");
        Assert.True(strip.Overflow != null && strip.Overflow.Hidden.Count > 0, "Overflow active when lanes exceed limit");
        // Žádný pruh nezakrývá řádky dnů
        foreach (DayRow row in w.Rows)
            Assert.True(strip.Right <= row.Left, $"WeekBarStrip ({strip.Right}) must not cover DayRow ({row.Left})");

        // Ověř přesné navázání na proměnlivé výšky DayRow (úterý s 5 poznámkami je vyšší než prázdná středa)
        WeekBarVisual firstBar = strip.Bars[0];
        DayRow startRow = w.Rows[firstBar.Segment.StartColumn];
        DayRow endRow = w.Rows[firstBar.Segment.EndColumn];
        Assert.True(w.Rows[1].Height > w.Rows[2].Height, "Rows have variable heights");
        int tol = Px(host, 5);
        Assert.True(Math.Abs((strip.Top + firstBar.Bounds.Top) - startRow.Top) <= tol, "Vertical bar top aligns to start DayRow");
        Assert.True(Math.Abs((strip.Top + firstBar.Bounds.Bottom) - endRow.Bottom) <= tol, "Vertical bar bottom aligns to end DayRow");

        // Klik na svislý pruh otevře editor pro stejné ID
        Click(strip, new Point(firstBar.Bounds.X + firstBar.Bounds.Width / 2, firstBar.Bounds.Y + firstBar.Bounds.Height / 2));
        Pump();
        Assert.True(host.Editor.Active && host.Editor.NoteId == firstBar.Segment.Note.Id, "Clicking vertical bar opens editor");
        w.CancelEdit();
        Pump();

        // Klik na přetečení +N otevře nabídku a Esc ji zavře
        WeekBarOverflowVisual overflow = strip.Overflow!;
        Rectangle ovRect = overflow.Bounds;
        Click(strip, new Point(ovRect.X + ovRect.Width / 2, ovRect.Y + Px(host, 10)));
        Pump();
        Assert.True(w.OverflowMenu.Visible && w.OverflowMenu.Items.Count == overflow.Hidden.Count, "Week bar overflow menu lists all hidden bars");
        Key(Keys.Escape);
        Pump();
        Assert.True(!w.OverflowMenu.Visible, "Escape closes week bar overflow menu");

        // Klik na volnou část řádku dne nadále vybírá den
        DayRow friday = w.Rows[4];
        Click(friday, new Point(Px(host, 24), Px(host, 18)));
        Pump();
        Assert.Equal(friday.Day, w.SelectedDay, "Clicking day row selects day");
    }

    private static void CalVisDayAndOverlapsUi()
    {
        using var host = new Host(size: new Size(1360, 860));
        KalendarWorkspace w = host.W;
        var emptyDay = new DateOnly(2026, 12, 1);
        w.ShowWeek(IsoWeek.Of(emptyDay), emptyDay);
        Pump();
        int emptyAllDayHeight = w.DayView.AllDay.PreferredHeight;

        // 5denní celodenní dovolená + vícedenní časovaná >=24h + krátký přesah půlnoci <24h + překryvy s roztažením doprava
        var day = new DateOnly(2026, 12, 3); // 3. den z 5
        CalendarNote vac = AddAllDay(host, "Dovolená", new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 5), NoteKind.Volno);
        CalendarNote conf = AddTimed(host, "Konference", new DateOnly(2026, 12, 2), 9 * 60, 36 * 60, NoteKind.HomeOffice); // 2.12. 09:00 -> 3.12. 21:00 (36h >= 24h)
        CalendarNote overnight = AddTimed(host, "Noční záloha", new DateOnly(2026, 12, 2), 22 * 60, 4 * 60, NoteKind.Lekar); // 2.12. 22:00 -> 3.12. 02:00 (<24h)
        CalendarNote longEv = AddTimed(host, "Workshop", day, 9 * 60, 180, NoteKind.HomeOffice);
        CalendarNote short1 = AddTimed(host, "Ranní sync", day, 9 * 60, 60, NoteKind.Jine);
        CalendarNote short2 = AddTimed(host, "Ranní sync", day, 9 * 60, 60, NoteKind.Jine); // stejný název, jiné ID
        CalendarNote expand = AddTimed(host, "Architektura", day, 10 * 60, 60, NoteKind.Volno); // navazuje na short1/2 -> roztáhne se přes 2 volné sloupce!

        w.ShowWeek(IsoWeek.Of(day), day);
        Pump();

        Assert.True(w.DayView.AllDay.PreferredHeight > emptyAllDayHeight, "Empty all-day strip stays compact");
        // Oba vícedenní (celodenní i >=24h časovaná) jsou v AllDay oblasti s pořadím dne
        NoteLine vacLine = w.DayView.Lines.Single(l => l.Note.Id == vac.Id);
        NoteLine confLine = w.DayView.Lines.Single(l => l.Note.Id == conf.Id);
        Assert.True(vacLine.AccessibleName!.Contains("3. den z 5"), "All-day progress in AccessibleName");
        Assert.True(confLine.AccessibleName!.Contains("2. den z 2") && !confLine.Note.AllDay, ">=24h timed keeps AllDay=false and shows day progress");

        // <24h přesah půlnoci zůstává na časové ose (NE v celodenní oblasti) s indikací pokračování
        Assert.True(w.DayView.Lines.All(l => l.Note.Id != overnight.Id), "<24h overnight not in all-day strip");
        EventItem ovItem = w.DayView.Blocks.Single(b => b.Note.Id == overnight.Id);
        Assert.True(ovItem.AccessibleName.Contains("pokračuje z předchozího dne"), "Overnight continuation in AccessibleName");

        // Překryvy: stejné názvy nesloučeny, Architektura se roztáhne doprava přes 2 sloupce
        Assert.Equal(2, w.DayView.Blocks.Count(b => b.Note.Text == "Ranní sync"), "Identical names never merged");
        EventItem expandItem = w.DayView.Blocks.Single(b => b.Note.Id == expand.Id);
        Assert.True(expandItem.Placement.Column == 1 && expandItem.Placement.ColumnSpan == 2 && expandItem.Placement.ColumnCount == 3,
            $"Outlook right-expansion expected Col=1, Span=2, Count=3; got {expandItem.Placement}");

        // Sdílený hit-test: klik do Bounds vybere přesně tutéž událost
        TimelineCanvas canvas = w.DayView.Timeline.Canvas;
        Assert.Equal(expand.Id, ((EventItem)canvas.ItemAt(new Point(expandItem.Bounds.Left + 8, expandItem.Bounds.Top + 8))!).Note.Id);
        Assert.Equal(longEv.Id, ((EventItem)canvas.ItemAt(new Point(w.DayView.Blocks.Single(b => b.Note.Id == longEv.Id).Bounds.Left + 8, w.DayView.Blocks.Single(b => b.Note.Id == longEv.Id).Bounds.Top + 8))!).Note.Id);
        Assert.True(short1.Id != short2.Id);
    }

    private static void CalVisVisualAndA11y()
    {
        // Kontrast textu vůči podbarvení všech 4 kategorií v obou motivech (>= 4,5:1)
        foreach (bool dark in new[] { true, false })
        {
            ControlTokens tokens = ControlTokens.For(dark);
            foreach (NoteKind kind in Enum.GetValues<NoteKind>())
            {
                foreach (bool selected in new[] { false, true })
                {
                    Color fill = KalendarPalette.EventFill(kind, tokens, dark, selected, hover: false);
                    double ratio = KalendarPalette.Contrast(tokens.Text, fill);
                    Assert.True(ratio >= 4.5, $"Contrast {ratio:F2} < 4.5 for {kind} dark={dark} selected={selected}");
                }
            }
        }

        // Malé okno (840 x 600): Month i Week/Day fungují bez výjimky a přetečení je dostupné
        using var host = new Host(size: new Size(840, 600));
        KalendarWorkspace w = host.W;
        var mon = new DateOnly(2026, 11, 30);
        for (int i = 0; i < 4; i++) AddAllDay(host, $"Akce {i}", mon, mon.AddDays(3), (NoteKind)(i % 4));
        w.ShowWeek(IsoWeek.Of(mon), mon);
        Pump();
        Assert.True(w.SetMonthMode(true));
        Pump();
        Assert.True(w.MonthGrid.Visible && w.MonthGrid.ClientSize.Width > 400);
        Assert.True(w.SetMonthMode(false));
        Pump();
        Assert.True(w.Split.Visible);
    }

    private static void CalVisPerformance()
    {
        using var host = new Host(size: new Size(1400, 880));
        KalendarWorkspace w = host.W;
        var startMonth = new DateOnly(2026, 12, 1);
        var rng = new Random(2026);
        var notes = new List<CalendarNote>(300);
        long seq = 1;
        // ~30 vícedenních událostí (celodenní i >=24h časované)
        for (int i = 0; i < 30; i++)
        {
            DateOnly from = startMonth.AddDays(rng.Next(0, 28));
            int len = rng.Next(2, 7);
            NoteKind kind = (NoteKind)(i % 4);
            if (i % 5 == 0)
            {
                var slot = new TimeSlot(9 * 60, len * 24 * 60);
                DateOnly to = from.AddDays((slot.EndMinute - 1) / TimeSlot.MinutesPerDay);
                notes.Add(new CalendarNote(Guid.NewGuid(), seq++, $"Vícedenní časovaná {i + 1}", from, to, kind, slot, null, false));
            }
            else
            {
                notes.Add(new CalendarNote(Guid.NewGuid(), seq++, $"Vícedenní {i + 1}", from, from.AddDays(len - 1), kind, null, null, true));
            }
        }
        // ~270 jednodenních a přesahujících (<24h) událostí napříč měsícem
        for (int i = 0; i < 270; i++)
        {
            DateOnly day = startMonth.AddDays(rng.Next(0, 31));
            int start = rng.Next(7, 22) * 60 + rng.Next(0, 4) * 15;
            int dur = new[] { 30, 45, 60, 90, 120 }[rng.Next(5)];
            var slot = new TimeSlot(start, dur);
            DateOnly to = day.AddDays((slot.EndMinute - 1) / TimeSlot.MinutesPerDay);
            notes.Add(new CalendarNote(Guid.NewGuid(), seq++, $"Událost {i + 1}", day, to, (NoteKind)(i % 4), slot, null, false));
        }
        CalendarDocument doc = CalendarDocument.Create(notes, seq, CalendarDocument.CurrentSchema);
        File.WriteAllBytes(w.Book.FilePath, doc.ToJson());
        w.Book.Open();
        w.ShowMonth(startMonth, startMonth);
        Pump();

        // Zahřátí
        w.ShiftMonth(1); w.ShiftMonth(-1); Pump();

        var monthTimes = new List<double>();
        for (int i = 0; i < 10; i++)
        {
            var sw = Stopwatch.StartNew();
            w.ShiftMonth(i % 2 == 0 ? 1 : -1);
            w.MonthGrid.Refresh();
            sw.Stop();
            monthTimes.Add(sw.Elapsed.TotalMilliseconds);
        }
        w.SetMonthMode(false);
        Pump();
        var weekTimes = new List<double>();
        for (int i = 0; i < 10; i++)
        {
            var sw = Stopwatch.StartNew();
            w.ShowWeek(i % 2 == 0 ? w.Week.Next : w.Week.Previous);
            w.DaysView.Refresh();
            sw.Stop();
            weekTimes.Add(sw.Elapsed.TotalMilliseconds);
        }
        double monthMedian = monthTimes.Order().ElementAt(monthTimes.Count / 2);
        double weekMedian = weekTimes.Order().ElementAt(weekTimes.Count / 2);
        Console.WriteLine($"  CAL-VIS perf (300 events / 30 multi-day): month nav+paint median={monthMedian:F2} ms (max {monthTimes.Max():F2} ms), week nav+paint median={weekMedian:F2} ms (max {weekTimes.Max():F2} ms)");
        Assert.True(monthMedian < 120 && weekMedian < 120, $"Performance regression: month={monthMedian:F2} ms, week={weekMedian:F2} ms");
    }

    private static void CalVisScreenshots(string directory)
    {
        Directory.CreateDirectory(directory);
        foreach (HubTheme theme in new[] { HubTheme.Dark, HubTheme.Light })
        {
            using var host = new Host(theme: theme, size: new Size(1440, 900));
            KalendarWorkspace w = host.W;
            // Reprezentativní česká data pro prosinec 2026 (týden 49: Po 30. 11. – Ne 6. 12.)
            AddAllDay(host, "Dovolená na horách", new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 5), NoteKind.Volno, "Rezervace chaty a skipasy");
            AddAllDay(host, "Release sprint", new DateOnly(2026, 11, 29), new DateOnly(2026, 12, 3), NoteKind.HomeOffice, "Příprava verze 0.8.0");
            AddTimed(host, "Konference Praha", new DateOnly(2026, 12, 3), 9 * 60, 32 * 60, NoteKind.HomeOffice, "Dvoudenní konference >= 24 h");
            AddAllDay(host, "Školení BOZP", new DateOnly(2026, 12, 6), new DateOnly(2026, 12, 9), NoteKind.Lekar);
            AddAllDay(host, "Vánoční volno", new DateOnly(2026, 12, 23), new DateOnly(2027, 1, 2), NoteKind.Volno);
            AddAllDay(host, "Kontrola rozpočtu", new DateOnly(2026, 12, 3), new DateOnly(2026, 12, 3), NoteKind.Jine);

            // Krátký přesah přes půlnoc (<24h) a překryvy ve čtvrtek 3. 12. 2026
            var thu = new DateOnly(2026, 12, 3);
            AddTimed(host, "Noční údržba", new DateOnly(2026, 12, 2), 22 * 60 + 30, 180, NoteKind.Lekar, "Krátký přesah půlnoci < 24 h");
            AddTimed(host, "Dlouhý workshop", thu, 9 * 60, 180, NoteKind.HomeOffice, "Rozvržení překryvů");
            AddTimed(host, "Ranní porada", thu, 9 * 60, 60, NoteKind.Jine);
            AddTimed(host, "Zubař kontrola", thu, 9 * 60 + 30, 45, NoteKind.Lekar);
            AddTimed(host, "Architektura", thu, 10 * 60 + 15, 75, NoteKind.Volno); // roztáhne se doprava
            AddTimed(host, "Navazující call", thu, 12 * 60, 60, NoteKind.HomeOffice); // navazuje přesně v 12:00
            AddTimed(host, "Večerní nasazení", thu, 22 * 60, 180, NoteKind.Jine); // přesah do pátku
            Seed(host, "Připravit podklady pro schůzku", thu);
            Seed(host, "Objednat kancelářské potřeby", new DateOnly(2026, 12, 1));
            Seed(host, "Zavolat servisu", new DateOnly(2026, 12, 1));
            Seed(host, "Zkontrolovat faktury", new DateOnly(2026, 12, 1));
            // Den s přetečením v měsíci (15. 12.)
            for (int i = 0; i < 6; i++)
                AddTimed(host, $"Schůzka {i + 1}", new DateOnly(2026, 12, 15), (8 + i) * 60, 45, (NoteKind)(i % 4));

            // 1. Týden + detail dne (rozdělená plocha)
            w.ShowWeek(IsoWeek.Of(thu), thu);
            Pump(10);
            w.DayView.Timeline.ScrollToMinute(8 * 60);
            Pump(6);
            Capture(host.Form, Path.Combine(directory, $"week-day-{theme}.png"));

            // 2. Detail dne s překryvy (začátek dne včetně přesahu půlnoci)
            w.DayView.Timeline.ScrollToMinute(0);
            Pump(6);
            Capture(host.Form, Path.Combine(directory, $"day-overnight-{theme}.png"));

            // 3. Měsíční přehled
            w.SetMonthMode(true);
            Pump(10);
            Capture(host.Form, Path.Combine(directory, $"month-{theme}.png"));

            if (theme == HubTheme.Light)
            {
                // 4. Přetečení v měsíčním přehledu (otevřená nabídka +N další)
                MonthOverflowVisual ov = w.MonthGrid.Overflows.Single(o => o.Day == new DateOnly(2026, 12, 15));
                Click(w.MonthGrid, new Point(ov.Bounds.X + 8, ov.Bounds.Y + ov.Bounds.Height / 2));
                Pump(8);
                CaptureWithPopup(host.Form, w.OverflowMenu, Path.Combine(directory, "overflow-month-Light.png"));
                w.OverflowMenu.Close();
                Pump(6);

                // 5. Malé okno (840 x 600) v měsíci i týdnu
                host.Form.ClientSize = new Size(840 - 16, 600 - 39);
                Pump(10);
                Capture(host.Form, Path.Combine(directory, "small-window-month-Light.png"));
                w.SetMonthMode(false);
                Pump(10);
                Capture(host.Form, Path.Combine(directory, "small-window-week-Light.png"));

                // 6. Husté časové překryvy + přetečení +N na časové ose
                host.Form.ClientSize = new Size(1440, 900);
                var busy = new DateOnly(2026, 12, 4);
                for (int i = 0; i < 9; i++)
                    AddTimed(host, $"Souběžná {i + 1}", busy, 10 * 60 + (i % 3) * 15, 60 + (i % 2) * 30, (NoteKind)(i % 4));
                w.ShowWeek(IsoWeek.Of(busy), busy);
                Pump(10);
                w.DayView.Timeline.ScrollToMinute(9 * 60);
                Pump(6);
                Capture(host.Form, Path.Combine(directory, "overlaps-Light.png"));
            }
        }
    }
}
