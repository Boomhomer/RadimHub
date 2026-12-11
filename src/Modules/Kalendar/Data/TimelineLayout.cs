namespace RadimHub.Modules.Kalendar.Data;

/// <summary>Vstup geometrie: časovaný záznam jednoho dne. Konec je exkluzivní minuta 1–1 440.</summary>
public readonly record struct TimelineInput(Guid Id, long Sequence, int StartMinute, int EndMinute)
{
    public static TimelineInput Of(CalendarNote note) =>
        note.Time is { } time ? new(note.Id, note.Sequence, time.StartMinute, time.EndMinute)
            : throw new ArgumentException("Záznam nemá čas.", nameof(note));
}

/// <summary>
/// Umístění jednoho bloku. <see cref="StartMinute"/>–<see cref="EndMinute"/> je skutečný interval,
/// <see cref="VisualStart"/>–<see cref="VisualEnd"/> zabraná plocha (krátké bloky mají minimální výšku).
/// <see cref="Column"/> a <see cref="ColumnSpan"/> jsou v jednotkách <see cref="ColumnCount"/> skupiny
/// (včetně případného sloupce pro „+N“). <see cref="ConcurrentCount"/> počítá jen skutečné časové překryvy.
/// </summary>
public sealed record TimelinePlacement(Guid Id, long Sequence, int StartMinute, int EndMinute, int VisualStart, int VisualEnd,
    int Column, int ColumnSpan, int ColumnCount, int Group, bool Hidden, int ConcurrentCount)
{
    /// <summary>Plocha je kvůli čitelnosti delší než skutečný interval.</summary>
    public bool Extended => VisualEnd - VisualStart > EndMinute - StartMinute;
}

/// <summary>Indikátor „+N“: skryté bloky skupiny ve vyhrazeném posledním sloupci; plocha se s ničím nepřekrývá.</summary>
public sealed record TimelineOverflow(int Group, int Column, int ColumnCount, int VisualStart, int VisualEnd, IReadOnlyList<Guid> Ids);

public sealed record TimelineResult(IReadOnlyList<TimelinePlacement> Items, IReadOnlyList<TimelineOverflow> Overflows);

/// <summary>
/// RH-077 CAL-S2: geometrie časové osy jednoho dne bez UI. Celočíselné minuty, deterministický výsledek
/// nezávislý na pořadí vstupu (řazení podle vizuálního začátku, delší dřív, pak <c>Sequence</c> a ID).
/// <list type="bullet">
/// <item>Vizuální interval = skutečný, prodloužený na minimální výšku; u konce dne se posune nahoru.</item>
/// <item>Skupina = tranzitivně se překrývající vizuální intervaly. Dotyk hran (konec = začátek) není překryv.</item>
/// <item>Ve skupině hladově první volný sloupec, šířka 1/počet sloupců, rozšíření doprava do volných sloupců.</item>
/// <item>Nad <c>maxColumns</c> zůstane poslední sloupec vyhrazený pro „+N“ a bloky z dalších sloupců se skryjí.</item>
/// <item><see cref="TimelinePlacement.ConcurrentCount"/> vychází ze skutečných intervalů, ne z vizuálních.</item>
/// </list>
/// Složitost O(n log n + n·k) pro umístění, souběžnost O(k²) ve skupině velikosti k.
/// </summary>
public static class TimelineLayout
{
    public const int Day = TimeSlot.MinutesPerDay;

    public static TimelineResult Arrange(IEnumerable<TimelineInput> input, int minimumVisualMinutes, int maxColumns)
    {
        ArgumentNullException.ThrowIfNull(input);
        int minimum = Math.Clamp(minimumVisualMinutes, 1, Day);
        int columnsLimit = Math.Max(2, maxColumns);
        var items = new List<Work>();
        foreach (TimelineInput item in input)
        {
            if (item.StartMinute < 0 || item.StartMinute >= Day || item.EndMinute <= item.StartMinute || item.EndMinute > Day)
                throw new ArgumentException("Neplatný interval časové osy.", nameof(input));
            int visualEnd = Math.Max(item.EndMinute, item.StartMinute + minimum);
            int visualStart = item.StartMinute;
            if (visualEnd > Day) { visualEnd = Day; visualStart = Math.Max(0, Day - minimum); }
            items.Add(new Work(item, visualStart, visualEnd));
        }
        items.Sort(static (a, b) =>
        {
            int c = a.VisualStart.CompareTo(b.VisualStart);
            if (c == 0) c = b.VisualEnd.CompareTo(a.VisualEnd);
            if (c == 0) c = a.Input.Sequence.CompareTo(b.Input.Sequence);
            return c != 0 ? c : a.Input.Id.CompareTo(b.Input.Id);
        });

        var placements = new List<TimelinePlacement>(items.Count);
        var overflows = new List<TimelineOverflow>();
        int index = 0, group = 0;
        while (index < items.Count)
        {
            int end = items[index].VisualEnd, first = index;
            while (index < items.Count && items[index].VisualStart < end) { end = Math.Max(end, items[index].VisualEnd); index++; }
            ArrangeGroup(items.GetRange(first, index - first), group++, minimum, columnsLimit, placements, overflows);
        }
        return new(placements, overflows);
    }

    private static void ArrangeGroup(List<Work> items, int group, int minimum, int limit, List<TimelinePlacement> placements,
        List<TimelineOverflow> overflows)
    {
        var columnEnds = new List<int>();
        foreach (Work item in items)
        {
            int column = columnEnds.FindIndex(end => end <= item.VisualStart);
            if (column < 0) { column = columnEnds.Count; columnEnds.Add(0); }
            columnEnds[column] = item.VisualEnd;
            item.Column = column;
        }
        int used = columnEnds.Count;
        bool overflow = used > limit;
        int visibleColumns = overflow ? limit - 1 : used;
        int count = overflow ? limit : used;
        var byColumn = new List<Work>[visibleColumns];
        for (int c = 0; c < visibleColumns; c++) byColumn[c] = [];
        foreach (Work item in items) if (item.Column < visibleColumns) byColumn[item.Column].Add(item);

        foreach (Work item in items)
        {
            bool hidden = item.Column >= visibleColumns;
            int span = 1;
            if (!hidden)
                while (item.Column + span < visibleColumns &&
                       !byColumn[item.Column + span].Any(other => other.VisualStart < item.VisualEnd && item.VisualStart < other.VisualEnd))
                    span++;
            int concurrent = 0;
            foreach (Work other in items)
                if (!ReferenceEquals(other, item) && other.Input.StartMinute < item.Input.EndMinute && item.Input.StartMinute < other.Input.EndMinute)
                    concurrent++;
            placements.Add(new(item.Input.Id, item.Input.Sequence, item.Input.StartMinute, item.Input.EndMinute, item.VisualStart, item.VisualEnd,
                hidden ? visibleColumns : item.Column, hidden ? 1 : span, count, group, hidden, concurrent));
        }
        if (!overflow) return;
        // Skryté bloky se sdruží podle vizuálního překryvu; každá skupina má jeden indikátor na svém začátku.
        // Každý blok má vizuální délku alespoň „minimum“, proto se indikátory různých skupin nepřekrývají.
        List<Work> hiddenItems = items.Where(item => item.Column >= visibleColumns).ToList();
        int i = 0;
        while (i < hiddenItems.Count)
        {
            int start = hiddenItems[i].VisualStart, end = hiddenItems[i].VisualEnd, from = i;
            while (i < hiddenItems.Count && hiddenItems[i].VisualStart < end) { end = Math.Max(end, hiddenItems[i].VisualEnd); i++; }
            overflows.Add(new(group, visibleColumns, count, start, Math.Min(start + minimum, end),
                hiddenItems.GetRange(from, i - from).Select(item => item.Input.Id).ToArray()));
        }
    }

    private sealed class Work(TimelineInput input, int visualStart, int visualEnd)
    {
        public TimelineInput Input { get; } = input;
        public int VisualStart { get; } = visualStart;
        public int VisualEnd { get; } = visualEnd;
        public int Column { get; set; }
    }
}

/// <summary>Měřítko osy: minuta ↔ svislá souřadnice. Nominální čas, 0–1 440 minut.</summary>
public readonly record struct TimelineScale(double PixelsPerHour)
{
    public const int SnapMinutes = 15;

    public double Y(int minute) => minute * PixelsPerHour / 60d;

    /// <summary>Celý pixel pro minutu; hranice bloků se tak zaokrouhlují shodně a sousední bloky na sebe navazují.</summary>
    public int Pixel(int minute) => (int)Math.Round(Y(minute), MidpointRounding.AwayFromZero);

    public int Height => Pixel(TimelineLayout.Day);

    /// <summary>Minuta pod souřadnicí, omezená na 0–1 440.</summary>
    public int MinuteAt(double y) => PixelsPerHour <= 0 ? 0 : Math.Clamp((int)Math.Floor(y * 60d / PixelsPerHour), 0, TimelineLayout.Day);

    /// <summary>Kolik minut odpovídá dané výšce (zaokrouhleno nahoru, aspoň 1).</summary>
    public int MinutesFor(double pixels) => PixelsPerHour <= 0 ? 1 : Math.Clamp((int)Math.Ceiling(pixels * 60d / PixelsPerHour), 1, TimelineLayout.Day);

    /// <summary>
    /// Začátek nové události pod souřadnicí (CAL-S3, vytvoření z osy): začátek úseku <paramref name="step"/> minut,
    /// do kterého uživatel klikl (09:50 → 09:45). Nikdy 24:00: konec osy dá poslední platný úsek (23:45).
    /// </summary>
    public int StartAt(double y, int step = SnapMinutes)
    {
        step = Math.Clamp(step, 1, TimelineLayout.Day);
        int minute = MinuteAt(y);
        return Math.Min(minute / step * step, (TimelineLayout.Day - 1) / step * step);
    }

    /// <summary>Přichycení na nejbližší násobek kroku.</summary>
    public static int Snap(int minute, int step = SnapMinutes) =>
        Math.Clamp((int)Math.Round(minute / (double)Math.Max(1, step), MidpointRounding.AwayFromZero) * Math.Max(1, step), 0, TimelineLayout.Day);
}
