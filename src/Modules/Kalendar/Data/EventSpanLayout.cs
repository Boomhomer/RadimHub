using RadimHub.Modules.Kalendar.UI;

namespace RadimHub.Modules.Kalendar.Data;

/// <summary>
/// Jeden týdenní úsek vícedenní pruhové události (CAL-VIS).
/// Týden začíná pondělím (<c>StartColumn..EndColumn ∈ 0..6</c>); událost drží v rámci týdne jednu <see cref="Lane"/>.
/// </summary>
public sealed record BarSegment(
    CalendarNote Note,
    DateOnly StartDay,
    DateOnly EndDay,
    int StartColumn,
    int EndColumn,
    int Lane,
    bool ContinuesBefore,
    bool ContinuesAfter)
{
    public int SpanColumns => EndColumn - StartColumn + 1;
}

/// <summary>Výsledek rozložení vícedenních pruhů pro jeden týden (Po–Ne).</summary>
public sealed record WeekBarLayout(
    DateOnly WeekStart,
    IReadOnlyList<BarSegment> VisibleBars,
    IReadOnlyList<BarSegment> HiddenBars,
    int TotalLanes,
    int VisibleLaneCount)
{
    public bool HasOverflow => HiddenBars.Count > 0;
}

/// <summary>Rozložení jednoho dne uvnitř týdenního řádku měsíčního přehledu.</summary>
public sealed record MonthDayLayout(
    DateOnly Day,
    int Column,
    int FirstSingleRow,
    IReadOnlyList<CalendarNote> VisibleSingleItems,
    IReadOnlyList<CalendarNote> HiddenItems)
{
    public int HiddenCount => HiddenItems.Count;
}

/// <summary>Kompletní rozložení jednoho 7denního řádku v měsíčním přehledu (pruhy + jednodenní položky + přetečení).</summary>
public sealed record MonthWeekLayout(
    DateOnly WeekStart,
    IReadOnlyList<BarSegment> VisibleBars,
    int BarLaneCount,
    IReadOnlyList<MonthDayLayout> Days);

/// <summary>
/// CAL-VIS: společná čistá výpočetní logika klasifikace vícedenních událostí, deterministického řazení,
/// týdenní segmentace pruhů, drah, přetečení a formátování informací události bez závislosti na WinForms.
/// </summary>
public static class EventSpanLayout
{
    /// <summary>
    /// Vícedenní pruhová událost (CAL-VIS definice):
    /// celodenní událost přes více než jeden den, nebo vícedenní časovaná událost trvající 24 h a déle.
    /// Jednodenní časovaná událost 00:00–24:00 (DayCount == 1) zůstává na hodinové ose (kompatibilita CAL-R10).
    /// </summary>
    public static bool IsMultiDayBar(CalendarNote note) =>
        (note.AllDay && note.DayCount > 1) ||
        (note.Time is { DurationMinutes: >= TimeSlot.MinutesPerDay } && note.IsMultiDay);

    /// <summary>
    /// Časovaná událost kratší než 24 h přesahující půlnoc: není pruh, zobrazuje se v každém dotčeném dni
    /// jako běžná časovaná položka s indikací pokračování.
    /// </summary>
    public static bool IsTimedOvernight(CalendarNote note) =>
        note.Time is { DurationMinutes: < TimeSlot.MinutesPerDay } && note.IsMultiDay;

    /// <summary>Událost patřící do celodenní / vícedenní oblasti nad časovou osou dne (CAL-VIS-03).</summary>
    public static bool IsAllDayStripEvent(CalendarNote note) =>
        note.AllDay || IsMultiDayBar(note);

    /// <summary>Časovaná událost vykreslovaná na hodinové ose dne (včetně přesahu půlnoci &lt; 24 h).</summary>
    public static bool IsTimelineEvent(CalendarNote note) =>
        note.IsTimed && !IsMultiDayBar(note);

    /// <summary>Pořadí dne (1-based) a celkový počet kalendářních dní události (odolné vůči DST 23 h / 25 h).</summary>
    public static (int DayIndex, int TotalDays) DayOrdinal(CalendarNote note, DateOnly day)
    {
        if (!note.Covers(day)) throw new ArgumentOutOfRangeException(nameof(day));
        return (day.DayNumber - note.From.DayNumber + 1, note.DayCount);
    }

    /// <summary>Popisek pro celodenní / vícedenní oblast vybraného dne (např. „Dovolená · 3. den z 5“).</summary>
    public static string FormatAllDayTitle(CalendarNote note, DateOnly day)
    {
        if (note.DayCount > 1 && note.Covers(day))
        {
            var (index, total) = DayOrdinal(note, day);
            return $"{note.Text} · {index}. den z {total}";
        }
        return note.Text;
    }

    /// <summary>Určí maximální počet svislých drah v týdenním panelu podle jeho logické šířky (CAL-VIS-02).</summary>
    public static int WeekVerticalLaneLimit(int logicalPanelWidth) => logicalPanelWidth switch
    {
        < 360 => 2,
        < 520 => 3,
        _ => 4,
    };

    /// <summary>
    /// Deterministické srovnání pro přiřazení drah a pořadí v buňce:
    /// 1) začátek vzestupně, 2) delší trvání dříve, 3) identita události (<see cref="CalendarNote.Id"/>).
    /// </summary>
    public static int CompareForLanes(CalendarNote a, CalendarNote b)
    {
        int c = a.From.CompareTo(b.From);
        if (c != 0) return c;
        int startA = a.Time?.StartMinute ?? -1;
        int startB = b.Time?.StartMinute ?? -1;
        c = startA.CompareTo(startB);
        if (c != 0) return c;
        c = TotalDurationMinutes(b).CompareTo(TotalDurationMinutes(a));
        if (c != 0) return c;
        c = b.DayCount.CompareTo(a.DayCount);
        if (c != 0) return c;
        return a.Id.CompareTo(b.Id);
    }

    /// <summary>Deterministické pořadí jednodenních položek v buňce dne (celodenní, pak časované, pak poznámky).</summary>
    public static int CompareSingleDayItems(CalendarNote a, CalendarNote b, DateOnly day)
    {
        static int Bucket(CalendarNote n) => n.AllDay ? 0 : n.IsTimed ? 1 : 2;
        int c = Bucket(a).CompareTo(Bucket(b));
        if (c != 0) return c;
        if (a.IsTimed && b.IsTimed)
        {
            TimeSlot sa = a.Covers(day) ? a.Slice(day) : a.Time!.Value;
            TimeSlot sb = b.Covers(day) ? b.Slice(day) : b.Time!.Value;
            c = sa.StartMinute.CompareTo(sb.StartMinute);
            if (c != 0) return c;
            c = sb.DurationMinutes.CompareTo(sa.DurationMinutes);
            if (c != 0) return c;
        }
        return a.Id.CompareTo(b.Id);
    }

    private static long TotalDurationMinutes(CalendarNote note) =>
        note.Time is { } slot ? slot.DurationMinutes : (long)note.DayCount * TimeSlot.MinutesPerDay;

    /// <summary>
    /// Rozloží vícedenní pruhové události do drah pro jeden týden začínající pondělím <paramref name="monday"/>.
    /// Každá událost má v týdnu nejvýše jeden souvislý segment a drží jednu pevnou dráhu.
    /// </summary>
    public static WeekBarLayout LayoutWeekBars(IEnumerable<CalendarNote> notes, DateOnly monday, int maxLanes)
    {
        ArgumentNullException.ThrowIfNull(notes);
        if (monday.DayOfWeek != DayOfWeek.Monday)
            throw new ArgumentException("Týden musí začínat pondělím.", nameof(monday));
        DateOnly sunday = monday.AddDays(6);
        List<CalendarNote> bars = notes.Where(n => IsMultiDayBar(n) && n.Overlaps(monday, sunday)).ToList();
        bars.Sort(CompareForLanes);

        var laneLastColumn = new List<int>();
        var segments = new List<BarSegment>(bars.Count);
        foreach (CalendarNote note in bars)
        {
            DateOnly startDay = note.From < monday ? monday : note.From;
            DateOnly endDay = note.To > sunday ? sunday : note.To;
            int startCol = startDay.DayNumber - monday.DayNumber;
            int endCol = endDay.DayNumber - monday.DayNumber;
            int lane = laneLastColumn.FindIndex(lastCol => lastCol < startCol);
            if (lane < 0)
            {
                lane = laneLastColumn.Count;
                laneLastColumn.Add(endCol);
            }
            else
            {
                laneLastColumn[lane] = endCol;
            }
            segments.Add(new BarSegment(
                note,
                startDay,
                endDay,
                startCol,
                endCol,
                lane,
                ContinuesBefore: note.From < startDay,
                ContinuesAfter: note.To > endDay));
        }

        int totalLanes = laneLastColumn.Count;
        int limit = Math.Max(0, maxLanes);
        bool overflow = totalLanes > limit;
        // Při přetečení zůstává poslední dráha / slot vyhrazený pro indikátor přetečení, pokud je limit >= 1.
        int visibleLimit = overflow ? Math.Max(0, limit - 1) : totalLanes;
        var visible = new List<BarSegment>();
        var hidden = new List<BarSegment>();
        foreach (BarSegment seg in segments)
        {
            if (seg.Lane < visibleLimit) visible.Add(seg);
            else hidden.Add(seg);
        }
        return new WeekBarLayout(monday, visible, hidden, totalLanes, visibleLimit);
    }

    /// <summary>
    /// Rozloží jeden týdenní řádek (Po–Ne) měsíčního přehledu: horní dráhy patří souvislým pruhům,
    /// pod nimi se umisťují jednodenní události a při nedostatku slotů se zobrazí přetečení „+N další“ pro konkrétní den.
    /// </summary>
    public static MonthWeekLayout LayoutMonthWeek(IEnumerable<CalendarNote> weekNotes, DateOnly monday, int slotsPerDay)
    {
        ArgumentNullException.ThrowIfNull(weekNotes);
        if (monday.DayOfWeek != DayOfWeek.Monday)
            throw new ArgumentException("Týden musí začínat pondělím.", nameof(monday));
        DateOnly sunday = monday.AddDays(6);
        int capacity = Math.Max(1, slotsPerDay);

        CalendarNote[] relevant = weekNotes.Where(n => n.Overlaps(monday, sunday)).ToArray();
        List<CalendarNote> barNotes = relevant.Where(IsMultiDayBar).ToList();
        barNotes.Sort(CompareForLanes);

        // Plné přiřazení drah bez omezení; omezení na kapacitu vyhodnotíme s ohledem na přetečení jednotlivých dní.
        var laneLastCol = new List<int>();
        var allBars = new List<BarSegment>(barNotes.Count);
        foreach (CalendarNote note in barNotes)
        {
            DateOnly startDay = note.From < monday ? monday : note.From;
            DateOnly endDay = note.To > sunday ? sunday : note.To;
            int startCol = startDay.DayNumber - monday.DayNumber;
            int endCol = endDay.DayNumber - monday.DayNumber;
            int lane = laneLastCol.FindIndex(lastCol => lastCol < startCol);
            if (lane < 0) { lane = laneLastCol.Count; laneLastCol.Add(endCol); }
            else laneLastCol[lane] = endCol;
            allBars.Add(new BarSegment(note, startDay, endDay, startCol, endCol, lane, note.From < startDay, note.To > endDay));
        }

        var singlesByDay = new List<CalendarNote>[7];
        for (int col = 0; col < 7; col++)
        {
            DateOnly day = monday.AddDays(col);
            var list = relevant.Where(n => !IsMultiDayBar(n) && n.Covers(day)).ToList();
            list.Sort((a, b) => CompareSingleDayItems(a, b, day));
            singlesByDay[col] = list;
        }

        // Pokud má některý den celkový počet položek (pruhové + jednodenní) větší než kapacita,
        // v tomto dni musí zůstat spodní slot volný pro „+N další“; proto pruhy v tom týdnu mohou zabrat nejvýše capacity - 1 drah,
        // pokud by jinak některý pruh na spodní dráze kolidoval s „+N další“.
        int maxBarLanes = Math.Min(laneLastCol.Count, capacity);
        for (int col = 0; col < 7; col++)
        {
            int barsInDay = allBars.Count(b => b.StartColumn <= col && col <= b.EndColumn);
            int maxBarLaneInDay = allBars.Where(b => b.StartColumn <= col && col <= b.EndColumn).Select(b => b.Lane).DefaultIfEmpty(-1).Max();
            bool dayNeedsOverflow = barsInDay + singlesByDay[col].Count > capacity || maxBarLaneInDay >= capacity;
            if (dayNeedsOverflow && maxBarLaneInDay >= capacity - 1)
                maxBarLanes = Math.Min(maxBarLanes, Math.Max(0, capacity - 1));
        }

        BarSegment[] visibleBars = allBars.Where(b => b.Lane < maxBarLanes).ToArray();
        BarSegment[] hiddenBars = allBars.Where(b => b.Lane >= maxBarLanes).ToArray();

        var days = new MonthDayLayout[7];
        for (int col = 0; col < 7; col++)
        {
            DateOnly day = monday.AddDays(col);
            int occupiedAbove = visibleBars
                .Where(b => b.StartColumn <= col && col <= b.EndColumn)
                .Select(b => b.Lane + 1)
                .DefaultIfEmpty(0)
                .Max();
            List<CalendarNote> hiddenForDay = hiddenBars
                .Where(b => b.StartColumn <= col && col <= b.EndColumn)
                .Select(b => b.Note)
                .ToList();
            List<CalendarNote> singles = singlesByDay[col];
            int freeSlots = Math.Max(0, capacity - occupiedAbove);
            List<CalendarNote> visibleSingles;
            if (hiddenForDay.Count == 0 && singles.Count <= freeSlots)
            {
                visibleSingles = singles;
            }
            else
            {
                int singleLimit = Math.Max(0, freeSlots - 1);
                visibleSingles = singles.Take(singleLimit).ToList();
                hiddenForDay.AddRange(singles.Skip(singleLimit));
            }
            days[col] = new MonthDayLayout(day, col, occupiedAbove, visibleSingles, hiddenForDay);
        }

        return new MonthWeekLayout(monday, visibleBars, maxBarLanes, days);
    }

    /// <summary>Sjednocený tooltip události (CAL-VIS-05): název, začátek, konec, délka, kategorie a zkrácená poznámka.</summary>
    public static string BuildTooltip(CalendarNote note, DateOnly? day, TimeZoneInfo? zone = null, int concurrentCount = 0, bool extended = false)
    {
        var lines = new List<string>();
        string title = note.Text;
        if (note.DayCount > 1 && day is { } d && note.Covers(d))
        {
            var (idx, total) = DayOrdinal(note, d);
            title += $" · {idx}. den z {total}";
        }
        lines.Add(title);

        if (note.Time is { } slot)
        {
            string duration = FormatTotalDuration(slot.DurationMinutes);
            if (!note.IsMultiDay)
            {
                lines.Add($"{DateText.Full(note.From)} · {TimeText.Format(slot.StartMinute)}–{TimeText.FormatEnd(slot.EndMinute)} ({duration})");
            }
            else
            {
                string start = $"{DateText.Full(note.From)} {TimeText.Format(slot.StartMinute)}";
                string end = $"{DateText.Full(note.To)} {TimeText.FormatEnd(slot.EndMinute)}";
                lines.Add($"Začátek: {start}");
                lines.Add($"Konec: {end} · Délka: {duration}");
            }
            if (zone != null && TimeText.Warning(note.From, slot, zone) is { } warning)
                lines.Add($"Upozornění: {warning}");
        }
        else if (note.AllDay)
        {
            string daysText = FormatDayCount(note.DayCount);
            if (note.DayCount == 1)
                lines.Add($"Celý den: {DateText.Full(note.From)} · Délka: {daysText}");
            else
                lines.Add($"Začátek: {DateText.Full(note.From)} · Konec: {DateText.Full(note.To)} · Délka: {daysText} (celý den)");
        }
        else
        {
            string range = note.IsMultiDay
                ? $"Začátek: {DateText.Full(note.From)} · Konec: {DateText.Full(note.To)} · Délka: {FormatDayCount(note.DayCount)}"
                : $"Datum: {DateText.Full(note.From)}";
            lines.Add(range + " · Poznámka");
        }

        lines.Add($"Kategorie: {NoteRules.Label(note.Kind)} ({KalendarPalette.Shape(note.Kind)})");
        if (concurrentCount > 0) lines.Add($"Souběžně s dalšími událostmi: {concurrentCount}");
        if (extended) lines.Add("Blok je kvůli čitelnosti vyšší než skutečná délka.");
        if (note.Detail is { Length: > 0 } detail)
        {
            lines.Add("");
            lines.Add(TruncateNote(detail, 240));
        }
        return string.Join(Environment.NewLine, lines);
    }

    public static string TruncateNote(string detail, int maxLength = 240) =>
        detail.Length > maxLength ? detail[..maxLength].TrimEnd() + "…" : detail;

    public static string FormatDayCount(int days) => days switch
    {
        1 => "1 den",
        >= 2 and <= 4 => $"{days} dny",
        _ => $"{days} dní",
    };

    public static string FormatTotalDuration(int minutes)
    {
        if (minutes < TimeSlot.MinutesPerDay) return TimeText.FormatDuration(minutes);
        int days = minutes / TimeSlot.MinutesPerDay;
        int rem = minutes % TimeSlot.MinutesPerDay;
        return rem == 0 ? FormatDayCount(days) : $"{FormatDayCount(days)} {TimeText.FormatDuration(rem)}";
    }
}
