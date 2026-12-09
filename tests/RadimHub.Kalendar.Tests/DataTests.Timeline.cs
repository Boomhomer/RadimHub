using System.Diagnostics;
using RadimHub.Modules.Kalendar.Data;

/// <summary>RH-077 CAL-S2: geometrie časové osy (TimelineLayout, TimelineScale) a CAL-R08. Jen syntetická data.</summary>
internal static partial class DataTests
{
    private const int MinimumBlock = 28; // 22 logických px při 48 px/h

    private static void RegisterTimeline(Action<string, Action> run)
    {
        run("CAL-R08: every duration 1–1440 min round-trips through FormatDuration and TryParseDuration", DurationRoundTrip);
        run("Timeline: touching edges are neither concurrent nor overlapping", TimelineTouching);
        run("Timeline: short blocks get a visual minimum without being reported as concurrent", TimelineShortBlocks);
        run("Timeline: nested, chained and identical intervals get stable columns and real concurrency", TimelineOverlaps);
        run("Timeline: free columns to the right are used as span", TimelineSpan);
        run("Timeline: 50 simultaneous events keep a reserved +N column and lose nothing", TimelineOverflow);
        run("Timeline: midnight edges, whole day and invalid input", TimelineEdges);
        run("Timeline: result does not depend on input order", TimelineDeterministic);
        run("Timeline: 200 events stay within bounds without visual overlap in under 5 ms", TimelineManyEvents);
        run("Timeline: scale converts minutes and pixels and snaps to 15 minutes", TimelineScaleRules);
    }

    private static TimelineInput Slot(int start, int end, long sequence) => new(Guid.NewGuid(), sequence, start, end);

    private static TimelinePlacement Of(TimelineResult result, TimelineInput input) => result.Items.Single(p => p.Id == input.Id);

    private static void DurationRoundTrip()
    {
        for (int minutes = 1; minutes <= 1440; minutes++)
        {
            string text = TimeText.FormatDuration(minutes);
            Assert.True(TimeText.TryParseDuration(text, out int parsed) && parsed == minutes, $"Round-trip failed for {minutes} ({text})");
        }
        foreach (var (text, minutes) in new[] { ("1 h 30 min", 90), ("1h 30min", 90), ("1h30min", 90), ("23 h 59 min", 1439), ("2 H 5 MIN", 125) })
            Assert.True(TimeText.TryParseDuration(text, out int m) && m == minutes, "Combined duration " + text);
        foreach (string text in new[] { "0 h 30 min", "1 h 0 min", "1 h 60 min", "24 h 1 min", "25 h 1 min", "1 h min", "h 30 min", "1 h 30",
            "1 h 30 min 5", "1 h 2 h min", "1,5 h 30 min", "-1 h 30 min", "100 h 1 min", "1 h 100 min", "１ h 30 min" })
            Assert.True(!TimeText.TryParseDuration(text, out _), "Accepted duration " + text);
    }

    private static void TimelineTouching()
    {
        TimelineInput a = Slot(540, 600, 1), b = Slot(600, 660, 2);
        TimelineResult result = TimelineLayout.Arrange([a, b], MinimumBlock, 4);
        TimelinePlacement pa = Of(result, a), pb = Of(result, b);
        Assert.True(pa.Group != pb.Group && pa.Column == 0 && pb.Column == 0 && pa.ColumnCount == 1, "Touching edges must not share a group");
        Assert.True(pa.ConcurrentCount == 0 && pb.ConcurrentCount == 0, "Touching edges are not concurrent");
    }

    private static void TimelineShortBlocks()
    {
        TimelineInput a = Slot(540, 545, 1), b = Slot(545, 550, 2), c = Slot(550, 564, 3);
        TimelineResult result = TimelineLayout.Arrange([a, b, c], MinimumBlock, 4);
        Assert.True(result.Items.All(p => p.ConcurrentCount == 0), "Short touching blocks are not concurrent");
        Assert.True(result.Items.All(p => p.Extended && p.VisualEnd - p.VisualStart == MinimumBlock), "Visual minimum missing");
        Assert.True(result.Items.Select(p => p.Group).Distinct().Count() == 1 && result.Items.Select(p => p.Column).Distinct().Count() == 3,
            "Enlarged blocks must not overlap visually");
        Assert.True(Of(result, a) is { StartMinute: 540, EndMinute: 545 }, "Real interval changed");
    }

    private static void TimelineOverlaps()
    {
        // Vnořené: dlouhý blok obsahuje dva navazující.
        TimelineInput outer = Slot(480, 720, 1), first = Slot(540, 600, 2), second = Slot(600, 660, 3);
        TimelineResult nested = TimelineLayout.Arrange([second, first, outer], MinimumBlock, 4);
        Assert.True(Of(nested, outer).Column == 0 && Of(nested, first).Column == 1 && Of(nested, second).Column == 1, "Nested columns");
        Assert.True(Of(nested, outer).ConcurrentCount == 2 && Of(nested, first).ConcurrentCount == 1 && Of(nested, second).ConcurrentCount == 1,
            "Nested concurrency");
        // Řetěz: každý překrývá jen sousedy, sloupce se střídají.
        TimelineInput[] chain = [Slot(480, 540, 1), Slot(520, 600, 2), Slot(580, 660, 3), Slot(640, 720, 4)];
        TimelineResult chained = TimelineLayout.Arrange(chain, MinimumBlock, 4);
        Assert.True(chain.Select(i => Of(chained, i).Column).SequenceEqual([0, 1, 0, 1]), "Chain columns");
        Assert.True(chain.Select(i => Of(chained, i).ConcurrentCount).SequenceEqual([1, 2, 2, 1]), "Chain concurrency");
        Assert.True(chained.Items.All(p => p.ColumnCount == 2 && p.Group == 0), "Chain is one group of two columns");
        // Shodný začátek i konec: rozhoduje Sequence.
        TimelineInput[] same = [Slot(600, 660, 7), Slot(600, 660, 3), Slot(600, 660, 5)];
        TimelineResult identical = TimelineLayout.Arrange(same, MinimumBlock, 4);
        Assert.True(identical.Items.Select(p => p.Sequence).SequenceEqual([3L, 5L, 7L]) &&
            identical.Items.Select(p => p.Column).SequenceEqual([0, 1, 2]) && identical.Items.All(p => p.ConcurrentCount == 2), "Identical intervals");
        // Shodný začátek, různé konce: delší vlevo.
        TimelineInput shortOne = Slot(600, 630, 1), longOne = Slot(600, 720, 2);
        TimelineResult starts = TimelineLayout.Arrange([shortOne, longOne], MinimumBlock, 4);
        Assert.True(Of(starts, longOne).Column == 0 && Of(starts, shortOne).Column == 1, "Longer block goes first");
    }

    private static void TimelineSpan()
    {
        TimelineInput x = Slot(480, 720, 1), y = Slot(480, 540, 2), w = Slot(480, 540, 3), z = Slot(600, 660, 4);
        TimelineResult result = TimelineLayout.Arrange([x, y, w, z], MinimumBlock, 6);
        Assert.True(Of(result, z) is { Column: 1, ColumnSpan: 2, ColumnCount: 3 }, "Free column to the right must be used");
        Assert.True(Of(result, x).ColumnSpan == 1 && Of(result, y).ColumnSpan == 1, "Occupied columns must not be spanned");
        Assert.True(result.Items.All(p => p.Column + p.ColumnSpan <= p.ColumnCount), "Span exceeds the width");
    }

    private static void TimelineOverflow()
    {
        TimelineInput[] all = Enumerable.Range(1, 50).Select(i => Slot(600, 660, i)).ToArray();
        TimelineResult result = TimelineLayout.Arrange(all, MinimumBlock, 6);
        Assert.Equal(50, result.Items.Count);
        Assert.True(result.Items.Count(p => !p.Hidden) == 5 && result.Items.Count(p => p.Hidden) == 45, "Five visible columns, the rest hidden");
        Assert.True(result.Items.All(p => p.ColumnCount == 6 && p.ConcurrentCount == 49), "Count and concurrency");
        TimelineOverflow more = result.Overflows.Single();
        Assert.True(more.Column == 5 && more.Ids.Count == 45 && more.VisualStart == 600 && more.VisualEnd == 600 + MinimumBlock, "Overflow indicator");
        Assert.True(result.Items.Where(p => !p.Hidden).All(p => p.Column + p.ColumnSpan <= 5), "Visible blocks must not cover the +N column");
        Assert.True(result.Items.Where(p => !p.Hidden).Select(p => p.Id).Concat(more.Ids).ToHashSet().SetEquals(all.Select(i => i.Id)), "Event lost");
        Assert.True(result.Items.Where(p => !p.Hidden).Select(p => p.Sequence).SequenceEqual([1L, 2, 3, 4, 5]), "Lowest sequences stay visible");
        // Dvě oddělené skupiny skrytých bloků mají dva nepřekrývající se indikátory.
        TimelineInput[] two = Enumerable.Range(1, 4).Select(i => Slot(480, 540, i)).Concat(Enumerable.Range(5, 4).Select(i => Slot(530, 600, i)))
            .Concat([Slot(470, 610, 9)]).ToArray();
        TimelineResult split = TimelineLayout.Arrange(two, MinimumBlock, 3);
        Assert.True(split.Overflows.Count >= 1 && split.Overflows.Sum(o => o.Ids.Count) == split.Items.Count(p => p.Hidden), "Hidden ids differ");
        var ordered = split.Overflows.OrderBy(o => o.VisualStart).ToArray();
        for (int i = 1; i < ordered.Length; i++) Assert.True(ordered[i - 1].VisualEnd <= ordered[i].VisualStart, "Overflow indicators overlap");
    }

    private static void TimelineEdges()
    {
        TimelineInput last = Slot(1439, 1440, 1), whole = Slot(0, 1440, 2), first = Slot(0, 1, 3);
        TimelineResult result = TimelineLayout.Arrange([last, whole, first], MinimumBlock, 4);
        Assert.True(Of(result, last) is { VisualStart: 1440 - MinimumBlock, VisualEnd: 1440, StartMinute: 1439, EndMinute: 1440 }, "Block at midnight");
        Assert.True(Of(result, first) is { VisualStart: 0, VisualEnd: MinimumBlock }, "Block at 00:00");
        Assert.True(Of(result, whole) is { VisualStart: 0, VisualEnd: 1440, Extended: false, ConcurrentCount: 2 }, "Whole day");
        Assert.True(Of(result, last).ConcurrentCount == 1 && Of(result, first).ConcurrentCount == 1, "Edge concurrency");
        foreach (var (start, end) in new[] { (-1, 10), (0, 0), (600, 590), (1440, 1441), (0, 1441), (int.MinValue, int.MaxValue) })
            TransferTests.Throws<ArgumentException>(() => TimelineLayout.Arrange([Slot(start, end, 1)], MinimumBlock, 4));
        Assert.Equal(0, TimelineLayout.Arrange([], MinimumBlock, 4).Items.Count);
        // Nesmyslné parametry se omezí, nevznikne záporná ani nulová plocha.
        TimelineResult odd = TimelineLayout.Arrange([Slot(600, 601, 1), Slot(600, 601, 2), Slot(600, 601, 3)], -5, 0);
        Assert.True(odd.Items.All(p => p.VisualEnd > p.VisualStart && p.ColumnSpan >= 1 && p.ColumnCount == 2), "Clamped parameters");
    }

    private static void TimelineDeterministic()
    {
        var random = new Random(2077);
        TimelineInput[] events = Enumerable.Range(1, 80).Select(i =>
        {
            int start = random.Next(0, 1400), length = new[] { 1, 5, 14, 30, 60, 90, 240 }[random.Next(7)];
            return Slot(start, Math.Min(1440, start + length), i);
        }).ToArray();
        string Signature(TimelineResult r) => string.Join(";", r.Items.Select(p => $"{p.Id}:{p.Column}:{p.ColumnSpan}:{p.ColumnCount}:{p.Group}:{p.Hidden}"))
            + "|" + string.Join(";", r.Overflows.Select(o => o.VisualStart + ":" + string.Join(",", o.Ids)));
        string expected = Signature(TimelineLayout.Arrange(events, MinimumBlock, 5));
        for (int round = 0; round < 20; round++)
            Assert.Equal(expected, Signature(TimelineLayout.Arrange(events.OrderBy(_ => random.Next()).ToArray(), MinimumBlock, 5)));
    }

    private static void TimelineManyEvents()
    {
        var random = new Random(200);
        TimelineInput[] events = Enumerable.Range(1, 200).Select(i =>
        {
            int start = random.Next(0, 1439), length = new[] { 1, 5, 14, 15, 30, 45, 60, 120 }[random.Next(8)];
            return Slot(start, Math.Min(1440, start + length), i);
        }).ToArray();
        TimelineResult result = TimelineLayout.Arrange(events, MinimumBlock, 6);
        var times = new List<double>();
        for (int i = 0; i < 25; i++)
        {
            var watch = Stopwatch.StartNew();
            TimelineLayout.Arrange(events, MinimumBlock, 6);
            times.Add(watch.Elapsed.TotalMilliseconds);
        }
        double median = times.Order().ElementAt(times.Count / 2);
        Console.WriteLine($"  TimelineLayout 200 events: median {median:0.00} ms, max {times.Max():0.00} ms");
        Assert.True(median < 5, $"TimelineLayout took {median:0.00} ms");
        Assert.True(result.Items.Count == 200 && result.Items.Select(p => p.Id).ToHashSet().SetEquals(events.Select(e => e.Id)), "Event lost");
        Assert.True(result.Items.All(p => p.VisualStart >= 0 && p.VisualEnd <= 1440 && p.VisualEnd > p.VisualStart &&
            p.Column >= 0 && p.ColumnSpan >= 1 && p.Column + p.ColumnSpan <= p.ColumnCount && p.ColumnCount <= 6), "Out of bounds");
        var visible = result.Items.Where(p => !p.Hidden).ToArray();
        foreach (TimelinePlacement a in visible)
            foreach (TimelinePlacement b in visible)
                if (!ReferenceEquals(a, b) && a.Group == b.Group && a.VisualStart < b.VisualEnd && b.VisualStart < a.VisualEnd)
                    Assert.True(a.Column + a.ColumnSpan <= b.Column || b.Column + b.ColumnSpan <= a.Column, "Visible blocks overlap");
        foreach (TimelinePlacement hidden in result.Items.Where(p => p.Hidden))
            Assert.True(result.Overflows.Count(o => o.Group == hidden.Group && o.Ids.Contains(hidden.Id)) == 1, "Hidden block without indicator");
        foreach (TimelineOverflow more in result.Overflows)
            Assert.True(!visible.Any(p => p.Group == more.Group && p.Column + p.ColumnSpan > more.Column), "Indicator column is not reserved");
        foreach (TimelinePlacement p in result.Items)
        {
            int real = events.Count(e => e.Id != p.Id && e.StartMinute < p.EndMinute && p.StartMinute < e.EndMinute);
            Assert.Equal(real, p.ConcurrentCount);
        }
    }

    private static void TimelineScaleRules()
    {
        var scale = new TimelineScale(48);
        Assert.True(scale.Pixel(60) == 48 && scale.Pixel(30) == 24 && scale.Pixel(15) == 12 && scale.Height == 1152, "Pixels at 48 px/h");
        Assert.True(scale.MinuteAt(48) == 60 && scale.MinuteAt(-10) == 0 && scale.MinuteAt(1e9) == 1440, "Minute at y");
        Assert.True(scale.MinutesFor(22) == 28 && scale.MinutesFor(0) == 1, "Minutes for height");
        Assert.True(TimelineScale.Snap(7) == 0 && TimelineScale.Snap(8) == 15 && TimelineScale.Snap(1439) == 1440 && TimelineScale.Snap(-20) == 0,
            "Snap to 15 minutes");
        var hi = new TimelineScale(96); // 200 %
        Assert.True(hi.Pixel(1) == 2 && hi.Pixel(1439) - hi.Pixel(1438) >= 1 && hi.Height == 2304, "Exact pixels at 200 %");
        for (int minute = 0; minute < 1440; minute++)
            Assert.True(scale.Pixel(minute + 1) > scale.Pixel(minute) || scale.Pixel(minute + 1) == scale.Pixel(minute), "Monotonic");
        Assert.True(scale.MinuteAt(scale.Pixel(420)) == 420, "Round-trip of 07:00");
    }
}
