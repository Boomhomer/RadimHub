using RadimHub.Modules.Kalendar.Data;

/// <summary>CAL-VIS: cílené unit testy čisté logiky pruhů, drah, přetečení, determinismu, DST a tooltipů.</summary>
internal static partial class DataTests
{
    private static void RegisterCalVis(Action<string, Action> run)
    {
        run("CAL-VIS: classification of 1-day, 5-day, overnight <24h, >=24h and midnight end", CalVisClassification);
        run("CAL-VIS: week/month/year boundary segmentation keeps one lane per week and exact continuation", CalVisBoundaries);
        run("CAL-VIS: deterministic lane ordering (start, longer duration, identity) regardless of input order", CalVisDeterminism);
        run("CAL-VIS: month week layout handles per-day overflow without losing any event", CalVisMonthOverflow);
        run("CAL-VIS: DST spring (23h) and fall (25h) transitions keep exact day ordinals and slices", CalVisDst);
        run("CAL-VIS: identical titles with distinct ids are never merged and tooltip truncates long details", CalVisIdentityAndTooltip);
    }

    private static CalendarNote AllDayNote(string text, DateOnly from, DateOnly to, NoteKind kind = NoteKind.Volno, Guid? id = null, string? detail = null) =>
        new(id ?? Guid.NewGuid(), 1, text, from, to, kind, null, detail, AllDay: true);

    private static CalendarNote TimedNote(string text, DateOnly from, int startMin, int durationMin, NoteKind kind = NoteKind.HomeOffice, Guid? id = null, string? detail = null)
    {
        var slot = new TimeSlot(startMin, durationMin);
        DateOnly to = from.AddDays((slot.EndMinute - 1) / TimeSlot.MinutesPerDay);
        return new(id ?? Guid.NewGuid(), 1, text, from, to, kind, slot, detail, AllDay: false);
    }

    private static void CalVisClassification()
    {
        var d1 = new DateOnly(2026, 6, 10);
        CalendarNote oneDayAllDay = AllDayNote("Jednodenní volno", d1, d1);
        CalendarNote fiveDayAllDay = AllDayNote("Dovolená", d1, d1.AddDays(4));
        CalendarNote endsAtMidnight = TimedNote("Večerní směna", d1, 22 * 60, 120); // 22:00-24:00 -> To == d1
        CalendarNote overnightShort = TimedNote("Noční zásah", d1, 22 * 60, 4 * 60); // 22:00-02:00 (4h < 24h)
        CalendarNote multiTimed24h = TimedNote("Konference 24h", d1, 9 * 60, 24 * 60); // 09:00 D1 - 09:00 D2 (>= 24h)
        CalendarNote multiTimed50h = TimedNote("Konference 50h", d1, 9 * 60, 50 * 60); // 3 calendar days
        CalendarNote singleWholeDay = TimedNote("Celodenní časovaná", d1, 0, 24 * 60); // 00:00-24:00 single day
        CalendarNote plainNote = new(Guid.NewGuid(), 1, "Poznámka bez času", d1, d1.AddDays(2), NoteKind.Jine);

        Assert.True(!EventSpanLayout.IsMultiDayBar(oneDayAllDay), "1-day all-day is not a multi-day bar");
        Assert.True(EventSpanLayout.IsAllDayStripEvent(oneDayAllDay), "1-day all-day belongs in all-day strip");

        Assert.True(EventSpanLayout.IsMultiDayBar(fiveDayAllDay), "5-day all-day is a multi-day bar");
        Assert.True(EventSpanLayout.IsAllDayStripEvent(fiveDayAllDay), "5-day all-day belongs in all-day strip");
        Assert.Equal("Dovolená · 3. den z 5", EventSpanLayout.FormatAllDayTitle(fiveDayAllDay, d1.AddDays(2)));

        Assert.Equal(d1, endsAtMidnight.To, "22:00-24:00 must not spill into next day");
        Assert.True(!endsAtMidnight.IsMultiDay && !EventSpanLayout.IsMultiDayBar(endsAtMidnight) && !EventSpanLayout.IsTimedOvernight(endsAtMidnight));

        Assert.True(!EventSpanLayout.IsMultiDayBar(overnightShort), "<24h overnight is NOT a bar");
        Assert.True(EventSpanLayout.IsTimedOvernight(overnightShort), "<24h overnight flagged as overnight");
        Assert.True(EventSpanLayout.IsTimelineEvent(overnightShort), "<24h overnight stays on timeline");
        Assert.True(!EventSpanLayout.IsAllDayStripEvent(overnightShort), "<24h overnight is not reclassified as all-day");

        Assert.True(EventSpanLayout.IsMultiDayBar(multiTimed24h), ">=24h multi-day timed IS a bar");
        Assert.True(EventSpanLayout.IsAllDayStripEvent(multiTimed24h), ">=24h multi-day timed goes to all-day strip");
        Assert.True(!EventSpanLayout.IsTimelineEvent(multiTimed24h), ">=24h multi-day timed is not a timeline column");
        Assert.Equal("Konference 24h · 2. den z 2", EventSpanLayout.FormatAllDayTitle(multiTimed24h, d1.AddDays(1)));
        Assert.Equal("Konference 50h · 2. den z 3", EventSpanLayout.FormatAllDayTitle(multiTimed50h, d1.AddDays(1)));

        Assert.True(!EventSpanLayout.IsMultiDayBar(singleWholeDay) && EventSpanLayout.IsTimelineEvent(singleWholeDay),
            "Single-day 00:00-24:00 stays on timeline for CAL-R10 compatibility");
        Assert.True(!EventSpanLayout.IsMultiDayBar(plainNote) && !EventSpanLayout.IsAllDayStripEvent(plainNote),
            "Undated notes are never reclassified as all-day bars");
    }

    private static void CalVisBoundaries()
    {
        // Přesah týdne, měsíce i roku: 28. 12. 2026 (Po) .. 6. 1. 2027 (St) = 10 dní přes konec roku
        var crossYear = AllDayNote("Zimní dovolená", new DateOnly(2026, 12, 28), new DateOnly(2027, 1, 6));
        var mon1 = new DateOnly(2026, 12, 28);
        var mon2 = new DateOnly(2027, 1, 4);

        WeekBarLayout w1 = EventSpanLayout.LayoutWeekBars([crossYear], mon1, 4);
        BarSegment s1 = w1.VisibleBars.Single();
        Assert.True(s1.StartColumn == 0 && s1.EndColumn == 6 && !s1.ContinuesBefore && s1.ContinuesAfter,
            "Week 1: Mon-Sun, real start, continues after");

        WeekBarLayout w2 = EventSpanLayout.LayoutWeekBars([crossYear], mon2, 4);
        BarSegment s2 = w2.VisibleBars.Single();
        Assert.True(s2.StartColumn == 0 && s2.EndColumn == 2 && s2.ContinuesBefore && !s2.ContinuesAfter,
            "Week 2: Mon-Wed, continues before, real end");

        // Přesah hranice týdne uprostřed (Pá–Út)
        var midWeek = AllDayNote("Služební cesta", new DateOnly(2026, 12, 4), new DateOnly(2026, 12, 8));
        WeekBarLayout mw1 = EventSpanLayout.LayoutWeekBars([midWeek], new DateOnly(2026, 11, 30), 4);
        WeekBarLayout mw2 = EventSpanLayout.LayoutWeekBars([midWeek], new DateOnly(2026, 12, 7), 4);
        Assert.True(mw1.VisibleBars.Single() is { StartColumn: 4, EndColumn: 6, ContinuesBefore: false, ContinuesAfter: true });
        Assert.True(mw2.VisibleBars.Single() is { StartColumn: 0, EndColumn: 1, ContinuesBefore: true, ContinuesAfter: false });
    }

    private static void CalVisDeterminism()
    {
        var mon = new DateOnly(2026, 11, 30);
        var idA = Guid.Parse("00000000-0000-0000-0000-000000000001");
        var idB = Guid.Parse("00000000-0000-0000-0000-000000000002");
        var idC = Guid.Parse("00000000-0000-0000-0000-000000000003");
        var idD = Guid.Parse("00000000-0000-0000-0000-000000000004");
        var longBar = AllDayNote("Dlouhá", mon, mon.AddDays(5), id: idB);
        var shortBar = AllDayNote("Krátká", mon, mon.AddDays(2), id: idA);
        var sameLenA = AllDayNote("Stejná A", mon.AddDays(1), mon.AddDays(3), id: idC);
        var sameLenB = AllDayNote("Stejná B", mon.AddDays(1), mon.AddDays(3), id: idD);
        var afterShort = AllDayNote("Navazující", mon.AddDays(3), mon.AddDays(6));

        CalendarNote[] items = [afterShort, sameLenB, shortBar, longBar, sameLenA];
        WeekBarLayout layout = EventSpanLayout.LayoutWeekBars(items, mon, 10);
        // Pořadí drah: longBar (Mon, 6d) -> lane 0; shortBar (Mon, 3d) -> lane 1;
        // sameLenA (Tue, 3d, idA) -> lane 2; sameLenB (Tue, 3d, idB) -> lane 3;
        // afterShort (Thu..Sun, starts after shortBar ends on Wed) -> reuses lane 1!
        Assert.Equal(0, layout.VisibleBars.Single(b => b.Note.Id == longBar.Id).Lane);
        Assert.Equal(1, layout.VisibleBars.Single(b => b.Note.Id == shortBar.Id).Lane);
        Assert.Equal(2, layout.VisibleBars.Single(b => b.Note.Id == sameLenA.Id).Lane);
        Assert.Equal(3, layout.VisibleBars.Single(b => b.Note.Id == sameLenB.Id).Lane);
        Assert.Equal(1, layout.VisibleBars.Single(b => b.Note.Id == afterShort.Id).Lane);

        string Signature(WeekBarLayout w) => string.Join("|", w.VisibleBars.Select(b => $"{b.Note.Id}:{b.Lane}:{b.StartColumn}-{b.EndColumn}"));
        string expected = Signature(layout);
        var rng = new Random(42);
        for (int i = 0; i < 15; i++)
            Assert.Equal(expected, Signature(EventSpanLayout.LayoutWeekBars(items.OrderBy(_ => rng.Next()), mon, 10)));
    }

    private static void CalVisMonthOverflow()
    {
        var mon = new DateOnly(2026, 11, 30);
        var notes = new List<CalendarNote>();
        for (int i = 0; i < 5; i++)
            notes.Add(AllDayNote($"Pruh {i}", mon, mon.AddDays(4)));
        for (int i = 0; i < 4; i++)
            notes.Add(TimedNote($"Schůzka {i}", mon.AddDays(1), (9 + i) * 60, 45));

        MonthWeekLayout week = EventSpanLayout.LayoutMonthWeek(notes, mon, slotsPerDay: 3);
        Assert.True(week.BarLaneCount <= 2, "Overflow reserves bottom slot for +N");
        MonthDayLayout tuesday = week.Days[1];
        int visibleForTue = week.VisibleBars.Count(b => b.StartColumn <= 1 && 1 <= b.EndColumn) + tuesday.VisibleSingleItems.Count;
        Assert.Equal(9, visibleForTue + tuesday.HiddenCount, "No event lost in overflow");
        Assert.True(tuesday.HiddenCount >= 7, "Overflow reports hidden bars and single-day events");
    }

    private static void CalVisDst()
    {
        TimeZoneInfo prague = TimeZoneInfo.FindSystemTimeZoneById("Central Europe Standard Time");
        // Jarní přechod 2026 v ČR: neděle 29. 3. 2026 (23 h, 02:00 -> 03:00)
        var springSat = new DateOnly(2026, 3, 28);
        var springSun = new DateOnly(2026, 3, 29);
        var springMon = new DateOnly(2026, 3, 30);
        Assert.True(TimeText.ClockChangeOn(prague, springSun) is { Forward: true }, "Spring DST detected");
        CalendarNote springVacation = AllDayNote("Velikonoční volno", springSat, springMon);
        Assert.Equal((2, 3), EventSpanLayout.DayOrdinal(springVacation, springSun));
        CalendarNote springOvernight = TimedNote("Noční směna jaro", springSat, 23 * 60, 5 * 60); // 23:00 Sat - 04:00 Sun
        Assert.True(EventSpanLayout.IsTimedOvernight(springOvernight) && springOvernight.Covers(springSun));
        Assert.Equal(new TimeSlot(0, 240), springOvernight.Slice(springSun));

        // Podzimní přechod 2026 v ČR: neděle 25. 10. 2026 (25 h, 03:00 -> 02:00)
        var fallSat = new DateOnly(2026, 10, 24);
        var fallSun = new DateOnly(2026, 10, 25);
        var fallMon = new DateOnly(2026, 10, 26);
        Assert.True(TimeText.ClockChangeOn(prague, fallSun) is { Forward: false }, "Fall DST detected");
        CalendarNote fallMulti = TimedNote("Zásah podzim 36h", fallSat, 18 * 60, 36 * 60);
        Assert.True(EventSpanLayout.IsMultiDayBar(fallMulti) && fallMulti.DayCount == 3);
        Assert.Equal((2, 3), EventSpanLayout.DayOrdinal(fallMulti, fallSun));
        Assert.Equal("Zásah podzim 36h · 2. den z 3", EventSpanLayout.FormatAllDayTitle(fallMulti, fallSun));

        // Překryvy na ose v den 25 h fungují deterministicky
        var e1 = TimedNote("Ranní 1", fallSun, 2 * 60, 60);
        var e2 = TimedNote("Ranní 2", fallSun, 2 * 60 + 30, 60);
        TimelineResult res = TimelineLayout.Arrange([TimelineInput.Of(e1), TimelineInput.Of(e2)], 28, 4);
        Assert.Equal(2, res.Items.Count);
        Assert.True(res.Items.All(i => !i.Hidden && i.ColumnCount == 2));
    }

    private static void CalVisIdentityAndTooltip()
    {
        var mon = new DateOnly(2026, 6, 8);
        CalendarNote first = AllDayNote("Porada", mon, mon.AddDays(2), NoteKind.HomeOffice, detail: new string('A', 300));
        CalendarNote second = AllDayNote("Porada", mon, mon.AddDays(2), NoteKind.HomeOffice);
        WeekBarLayout layout = EventSpanLayout.LayoutWeekBars([first, second], mon, 4);
        Assert.Equal(2, layout.VisibleBars.Count, "Distinct events with identical title must never merge");
        Assert.True(layout.VisibleBars[0].Lane != layout.VisibleBars[1].Lane, "Must get separate lanes");

        string tip = EventSpanLayout.BuildTooltip(first, mon.AddDays(1), TimeZoneInfo.Utc);
        Assert.True(tip.Contains("Porada · 2. den z 3"), "Tooltip includes full title and day progress");
        Assert.True(tip.Contains("Začátek:") && tip.Contains("Konec:") && tip.Contains("Délka: 3 dny"), "Tooltip includes start, end, duration");
        Assert.True(tip.Contains("…") && !tip.Contains(new string('A', 300)), "Long detail is truncated in tooltip");
    }
}
