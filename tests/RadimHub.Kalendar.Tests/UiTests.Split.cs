using System.Diagnostics;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using RadimHub.Contracts;
using RadimHub.Controls;
using RadimHub.Modules.Kalendar.Data;
using RadimHub.Modules.Kalendar.UI;

/// <summary>
/// RH-077 CAL-S2: rozdělená plocha Týden/Den, vybraný den, kompaktní levý panel, časová osa, úzký režim,
/// paměť poměru, F6, výkon a snímky. Jen smyšlená data v dočasných složkách.
/// </summary>
internal static partial class UiTests
{
    private static readonly DateOnly Thursday = Wednesday.AddDays(1), Friday = Wednesday.AddDays(2), Saturday = Wednesday.AddDays(3);

    private static void RegisterSplit(Action<string, Action> run, string? screenshots)
    {
        run("UI CAL-S2: wide window splits 35:65 with minima and shows the selected day", SplitDefault);
        run("UI CAL-S2: selected day follows focus, keys, weeks, Dnes, month, search, overview and midnight without writing", SelectionPaths);
        run("UI CAL-S2: compact week shows 5 items and '+N dalších' opens the day, nothing becomes unreachable", CompactWeek);
        run("UI CAL-S2: timeline blocks: overlaps in columns, short events, day edges, +N list, edit and delete paths", TimelineBlocks);
        run("UI CAL-S2: current-time line only today, follows the clock, pauses when hidden; DST info", NowLine);
        run("UI CAL-S2: narrow window switches Week | Day with hysteresis, keeps selection, draft and scroll", NarrowMode);
        run("UI CAL-S2: ratio saved only after user change, never by fitting; restore adapts; corrupt file kept", RatioPersistence);
        run("UI CAL-S2: F6 and Shift+F6 cycle sidebar, week and day; hidden panel skipped", RegionCycle);
        run("UI CAL-S2: 5 000 notes with 1 500 timed, 200 events in a day and fast day switching", SplitPerformance);
        run("UI CAL-S4: month change with 5 000 notes and 1 500 timed entries", MonthPerformance);
        run("UI CAL-S2: repeated hide/show and open/close keep window handles bounded", OpenCloseCycles);
        if (screenshots != null) run("UI CAL-S2: split workspace screenshots", () => SplitScreenshots(screenshots));
    }

    private static CalendarNote Timed(Host host, string text, DateOnly day, int start, int duration, NoteKind kind = NoteKind.Jine, bool show = true)
    {
        BookResult result = host.W.Book.Add(new NoteDraft(text, day, day, kind, new TimeSlot(start, duration)));
        Assert.True(result.Success, result.Error ?? "timed seed failed");
        if (show) { host.W.ShowWeek(host.W.Week, host.W.SelectedDay); Pump(); }
        return result.Note!;
    }

    private static int Px(Host host, int logical) => host.W.LogicalToDeviceUnits(logical);

    /// <summary>Záznam s fokusem klávesnice: řádek poznámky, nebo aktuální událost časové osy.</summary>
    private static Guid? FocusedNote() => Focused() switch
    {
        INoteView view => view.Note.Id,
        TimelineCanvas { Current: EventItem item } => item.Note.Id,
        _ => null,
    };

    /// <summary>Fokus na položku osy (jako klik nebo šipky).</summary>
    private static void FocusEntry(Host host, TimelineItem item)
    {
        host.W.DayView.Timeline.Canvas.Select(item);
        host.W.DayView.FocusItem(host.W.DayView.Timeline.Canvas);
        Pump();
    }

    private static void SplitDefault()
    {
        using var host = new Host();
        KalendarWorkspace w = host.W;
        Assert.True(!w.Narrow && w.Split.Panels == RatioSplitPanels.Both && w.Split.Splitter.Visible, "1180 px window must split");
        Assert.True(Math.Abs(w.Split.Ratio - .35) < 1e-9, $"Default ratio {w.Split.Ratio}");
        Assert.Equal(Px(host, 7), w.Split.Splitter.Width, "Splitter width");
        int available = w.Split.Width - w.Split.Splitter.Width;
        Assert.True(w.Split.First.Width >= Px(host, 300) && w.Split.Second.Width >= Px(host, 420), $"Minima: {w.Split.First.Width}/{w.Split.Second.Width}");
        Assert.True(Math.Abs(w.Split.First.Width - available * .35) <= 2 || w.Split.First.Width == Px(host, 300), $"35 % of {available}: {w.Split.First.Width}");
        Assert.True(w.SelectedDay == Wednesday && w.DayView.Day == Wednesday && w.DayView.IsToday, "Today selected at open");
        Assert.True(host.Row(Wednesday).IsSelected && w.Rows.Count(r => r.IsSelected) == 1, "One selected row");
        Assert.True((host.Row(Wednesday).AccessibilityObject.State & AccessibleStates.Selected) != 0, "Selected state for screen readers");
        Assert.True(w.DayView.Header.NowButton.Visible && w.DayView.Header.AccessibleName!.Contains("dnes"), "Today header");
        int top = w.DayView.Timeline.TopMinute;
        Assert.True(Math.Abs(top - 8 * 60) <= 2, $"Today scrolls one hour before now: {top}");
        Assert.True(w.DayView.Timeline.Canvas.NowMinute == 9 * 60, "Now line at 09:00");
        Assert.True(w.DayView.Right <= w.Split.Second.ClientSize.Width && w.DayView.Timeline.Height > Px(host, 200), "Timeline has room");
        Console.WriteLine($"  split: device DPI {w.DeviceDpi}, week {w.Split.First.Width} px, day {w.Split.Second.Width} px, splitter {w.Split.Splitter.Width} px");
    }

    private static void SelectionPaths()
    {
        using var host = new Host();
        KalendarWorkspace w = host.W;
        Seed(host, "Páteční smyšlená poznámka", Friday);
        CalendarNote later = Seed(host, "Kontrola smyšlená", new DateOnly(2026, 12, 16));
        Seed(host, "Porada smyšlená", new DateOnly(2026, 12, 9));
        byte[] saved = File.ReadAllBytes(w.Book.FilePath);
        string layout = CalendarLayoutStore.PathOf(host.Temp.Root);

        host.Row(Friday).Focus(); Pump();
        Assert.True(w.SelectedDay == Friday && w.DayView.Day == Friday && host.Row(Friday).IsSelected && !host.Row(Wednesday).IsSelected, "Focus selects the day");
        Assert.True(host.Row(Wednesday).IsToday && !w.DayView.IsToday, "Today stays marked separately");
        Key(Keys.Down); // na poznámku pátku
        Assert.Equal(Friday, w.SelectedDay, "Note of the same day keeps selection");
        Key(Keys.Down);
        Assert.True(w.SelectedDay == Saturday && w.DayView.Day == Saturday, "Arrow to the next day selects it");

        w.OpenNew(Thursday); Pump(); // klik do volného místa dne
        Assert.True(w.SelectedDay == Thursday && host.Editor.Active, "Click into a day selects it");
        Key(Keys.Escape);

        Key(Keys.PageDown);
        Assert.True(w.Week == new IsoWeek(2026, 50) && w.SelectedDay == new DateOnly(2026, 12, 7) && w.DayView.Day == w.SelectedDay, "Next week selects Monday");
        Key(Keys.Control | Keys.Home);
        Assert.True(w.SelectedDay == Wednesday && w.DayView.IsToday && host.Row(Wednesday).Focused, "Ctrl+Home selects today");

        MiniMonth month = w.MonthView;
        int index = new DateOnly(2026, 12, 17).DayNumber - month.GridStart.DayNumber;
        Rectangle cell = month.CellBounds(index);
        Click(month, new Point(cell.X + cell.Width / 2, cell.Y + cell.Height / 2));
        Assert.True(w.SelectedDay == new DateOnly(2026, 12, 17) && w.DayView.Day == w.SelectedDay, "Mini month selects the day");

        w.SearchBox.Text = "kontrola";
        w.RunSearch();
        Assert.True(w.OpenResult(w.Results.Single().Note), "Open result");
        Pump();
        Assert.True(w.SelectedDay == later.From && w.Week == new IsoWeek(2026, 51), "Search result selects its day");

        NoteItem upcoming = w.Upcoming.Single(i => i.Note.Text == "Porada smyšlená");
        upcoming.Focus(); Pump();
        Key(Keys.Enter);
        Assert.True(w.SelectedDay == new DateOnly(2026, 12, 9) && w.DayView.Day == w.SelectedDay, "Overview item selects its day");

        w.ShowToday(); Pump();
        host.Time.Now = new DateTimeOffset(2026, 12, 3, 0, 0, 30, TimeSpan.Zero);
        w.CheckClock();
        Assert.True(w.SelectedDay == Thursday && w.DayView.IsToday && w.DayView.Timeline.Canvas.NowMinute == 0, "Midnight moves selection of the old today");
        w.SelectDay(Saturday);
        host.Time.Now = new DateTimeOffset(2026, 12, 4, 0, 0, 30, TimeSpan.Zero);
        w.CheckClock();
        Assert.True(w.SelectedDay == Saturday && !w.DayView.IsToday && w.DayView.Timeline.Canvas.NowMinute == null, "Other selection stays at midnight");

        Assert.True(saved.AsSpan().SequenceEqual(File.ReadAllBytes(w.Book.FilePath)), "Selection must not write calendar.json");
        Assert.True(!File.Exists(layout), "Selection must not write workspace.json");
    }

    private static void CompactWeek()
    {
        using var host = new Host();
        KalendarWorkspace w = host.W;
        var ids = new List<Guid>();
        for (int i = 1; i <= 6; i++) ids.Add(w.Book.Add($"Smyšlená poznámka {i}", Wednesday, null, (NoteKind)(i % 4)).Note!.Id);
        CalendarNote a = Timed(host, "Porada Alfa", Wednesday, 9 * 60, 90, show: false);
        CalendarNote b = Timed(host, "Hovor Beta", Wednesday, 9 * 60 + 30, 30, NoteKind.HomeOffice, show: false);
        CalendarNote c = Timed(host, "Oběd", Wednesday, 12 * 60, 45, NoteKind.Volno, show: false);
        CalendarNote d = Timed(host, "Lékař", Wednesday, 15 * 60, 14, NoteKind.Lekar, show: false);
        ids.AddRange([a.Id, b.Id, c.Id, d.Id]);
        for (int i = 1; i <= 4; i++) w.Book.Add($"Víkend {i}", Saturday, null, NoteKind.Volno);
        w.ShowWeek(w.Week); Pump();

        DayRow row = host.Row(Wednesday), weekend = host.Row(Saturday);
        Assert.True(row.Lines.Count == 5 && row.MoreCount == 5 && row.More.Visible && row.More.Text == "+5 dalších", $"Weekday compact {row.Lines.Count}/{row.MoreCount}");
        Assert.True(weekend.Lines.Count == 3 && weekend.More.Text == "+1 další", $"Weekend compact {weekend.Lines.Count}");
        Assert.True(row.AccessibleName!.Contains("10 poznámek") && row.More.AccessibleName!.Contains("5"), "Counts spoken");

        // Časované položky mají v levém panelu čas v přístupném názvu i tooltipu.
        host.Form.ClientSize = new Size(900, 760); Pump();
        NoteLine timedLine = row.Lines.Single(l => l.Note.Id == a.Id);
        Assert.True(timedLine.AccessibleName!.Contains("09:00–10:30") && timedLine.ToolTipText.Contains("09:00–10:30 (1 h 30 min)"), "Time on timed line");
        host.Form.ClientSize = new Size(1180, 760); Pump();

        w.SelectDay(Friday);
        row.More.Focus(); Pump();
        Assert.Equal(Wednesday, w.SelectedDay, "Focus on '+N' selects its day");
        w.SelectDay(Friday);
        row.More.Focus(); Pump();
        Key(Keys.Enter);
        Assert.True(w.SelectedDay == Wednesday && w.DayView.Header.Focused, "'+N dalších' opens the day panel");
        Assert.True(w.DayView.Lines.Count == 6 && w.DayView.Blocks.Count == 4, $"Day panel shows all: {w.DayView.Lines.Count} + {w.DayView.Blocks.Count}");
        var shown = w.DayView.Lines.Select(l => l.Note.Id).Concat(w.DayView.Blocks.Select(bl => bl.Note.Id)).ToHashSet();
        Assert.True(ids.All(shown.Contains), "Every record reachable in the day panel");

        // Šipky v panelu dne: záhlaví, celodenní řádky, pak bloky chronologicky.
        var visited = new List<Guid>();
        for (int i = 0; i < 10; i++)
        {
            Key(Keys.Down);
            if (FocusedNote() is Guid id) visited.Add(id);
        }
        Assert.True(visited.Take(6).SequenceEqual(ids.Take(6)) && visited.Skip(6).SequenceEqual([a.Id, b.Id, c.Id, d.Id]), "Chronological order");
        Key(Keys.Home);
        Assert.True(w.DayView.Header.Focused, "Home returns to the day header");
    }

    private static void TimelineBlocks()
    {
        using var host = new Host();
        KalendarWorkspace w = host.W;
        CalendarNote a = Timed(host, "Porada Alfa", Wednesday, 9 * 60, 90, show: false);
        CalendarNote b = Timed(host, "Hovor Beta", Wednesday, 9 * 60 + 30, 30, show: false);
        CalendarNote touch = Timed(host, "Navazuje", Wednesday, 10 * 60 + 30, 30, show: false);
        CalendarNote one = Timed(host, "Minuta", Wednesday, 13 * 60, 1, NoteKind.Lekar, show: false);
        CalendarNote five = Timed(host, "Pět minut", Wednesday, 13 * 60 + 40, 5, show: false);
        CalendarNote fourteen = Timed(host, "Čtrnáct minut", Wednesday, 14 * 60 + 30, 14, show: false);
        w.ShowWeek(w.Week, Wednesday); Pump();
        TimelineCanvas canvas = w.DayView.Timeline.Canvas;
        Rectangle Block(CalendarNote n) => w.DayView.Blocks.Single(x => x.Note.Id == n.Id).Bounds;
        EventItem Item(CalendarNote n) => w.DayView.Blocks.Single(x => x.Note.Id == n.Id);
        void NoOverlap(string label)
        {
            IReadOnlyList<TimelineItem> items = canvas.Items;
            foreach (TimelineItem item in items)
                Assert.True(item.Bounds.Left >= canvas.AreaLeft && item.Bounds.Right <= canvas.AreaRight && item.Bounds.Width > 0 && item.Bounds.Height > 0, $"{label}: {item.AccessibleName} outside the axis");
            for (int i = 0; i < items.Count; i++)
                for (int j = i + 1; j < items.Count; j++)
                    Assert.True(!items[i].Bounds.IntersectsWith(items[j].Bounds), $"{label}: {items[i].AccessibleName} overlaps {items[j].AccessibleName}");
            Assert.Equal(items.Count, canvas.AccessibilityObject.GetChildCount(), $"{label}: accessible children");
        }
        NoOverlap("Wednesday");
        Assert.True(Block(a).Top == canvas.YFor(540) && Block(b).Left > Block(a).Left && Block(touch).Top >= Block(a).Bottom, "Columns and touching edges");
        Assert.True(Item(a).AccessibleName.Contains("souběžně s dalšími událostmi: 1") && !Item(touch).AccessibleName.Contains("souběžně"), "Real concurrency spoken");
        Assert.True(Item(a).AccessibleName.StartsWith("09:00–10:30, Porada Alfa, Jiné"), "Block name: " + Item(a).AccessibleName);
        foreach (CalendarNote shortOne in new[] { one, five, fourteen })
        {
            EventItem block = Item(shortOne);
            Assert.True(block.Bounds.Height >= Px(host, 22) - 2 && block.Placement.Extended && block.RealHeight < block.Bounds.Height &&
                block.ToolTipText.Contains("vyšší než skutečná délka"), $"Short block {shortOne.Text}: {block.Bounds.Height}");
        }
        Assert.True(Block(one).Bottom <= Block(five).Top && Block(five).Bottom <= Block(fourteen).Top, "Short blocks do not cover each other");

        // Hrany dne: 00:00–24:00 a 23:59–24:00.
        CalendarNote whole = Timed(host, "Celý den s časem", Thursday, 0, 1440, show: false);
        CalendarNote last = Timed(host, "Poslední minuta", Thursday, 1439, 1, show: false);
        w.ShowWeek(w.Week, Thursday); Pump();
        Assert.True(Block(whole).Top == canvas.YFor(0) && Block(whole).Bottom <= canvas.YFor(1440) && Block(last).Bottom <= canvas.YFor(1440) && Block(last).Height > 0, "Day edges");
        NoOverlap("Thursday");

        // 50 skutečně současných událostí: viditelné sloupce a „+N“ se seznamem, nic se neztratí.
        var many = new List<CalendarNote>();
        for (int i = 0; i < 50; i++) many.Add(Timed(host, $"Souběh {i + 1}", Friday, 14 * 60, 60, (NoteKind)(i % 4), show: false));
        w.ShowWeek(w.Week, Friday); Pump();
        NoOverlap("Friday");
        int hidden = w.DayView.Chips.Sum(chip => chip.Notes.Count);
        Assert.True(w.DayView.Chips.Count == 1 && hidden + w.DayView.Blocks.Count == 50, $"+N keeps all: {w.DayView.Blocks.Count} + {hidden}");
        OverflowItem overflow = w.DayView.Chips[0];
        Assert.True(overflow.Text == "+" + hidden && overflow.AccessibleName.Contains(hidden.ToString()), "+N label");
        Guid hiddenId = overflow.Notes[0].Id;
        FocusEntry(host, overflow);
        int opened = 0;
        w.OverflowMenu.Opened += (_, _) => opened++;
        Key(Keys.Enter); Pump();
        // Nabídka se mimo popředí okna testu může hned zavřít; ověřuje se otevření a obsah.
        Assert.True(opened == 1 && w.OverflowMenu.Items.Count == hidden &&
            w.OverflowMenu.Items.Cast<ToolStripItem>().Select(i => i.Name).SequenceEqual(overflow.Notes.Select(n => "Hidden_" + n.Id.ToString("N"))), "+N list shows hidden events");
        w.OverflowMenu.Close(); Pump();
        w.ShowWeek(w.Week, Friday); Pump();
        Assert.True(w.DayView.FocusNote(hiddenId) && Focused() is TimelineCanvas { Current: OverflowItem }, "Hidden event reachable through +N");
        AccessibleObject? focusedChild = canvas.AccessibilityObject.GetFocused();
        Assert.True(focusedChild?.Name == canvas.Current!.AccessibleName && (focusedChild.State & AccessibleStates.Focused) != 0, "Screen reader sees the focused item");

        // Úprava a smazání stávajícími cestami: editor v panelu dne, čas se neztratí.
        w.ShowWeek(w.Week, Wednesday); Pump();
        FocusEntry(host, Item(a));
        Key(Keys.Enter); Pump();
        Assert.True(host.Editor.Active && host.Editor.NoteId == a.Id && host.Editor.HostDay == Wednesday, "Enter edits in the existing editor");
        host.Type("Porada Alfa – upraveno");
        Key(Keys.Enter);
        Assert.True(w.Book.Document.Find(a.Id) is { Time: { StartMinute: 540, DurationMinutes: 90 } } edited && edited.Text == "Porada Alfa – upraveno", "Time kept on edit");
        w.DayView.FocusNote(touch.Id); Pump();
        Key(Keys.Delete); Pump();
        Assert.True(w.Book.Document.Find(touch.Id) == null && w.UndoVisible && w.DayView.Header.Focused, "Delete from the axis, focus stays in the day panel");
        Key(Keys.Control | Keys.Z);
        Assert.True(w.Book.Document.Find(touch.Id) is { Time.StartMinute: 630 }, "Undo restores the timed event");
    }

    private static void NowLine()
    {
        using var host = new Host();
        KalendarWorkspace w = host.W;
        TimelineCanvas canvas = w.DayView.Timeline.Canvas;
        Assert.True(canvas.NowMinute == 540 && w.ClockRunning, "Now line today");
        w.SelectDay(Thursday);
        Assert.True(canvas.NowMinute == null && !w.DayView.Header.NowButton.Visible, "No now line on another day");
        w.SelectDay(Wednesday);
        host.Time.Advance(TimeSpan.FromMinutes(7));
        w.CheckClock();
        Assert.Equal(547, canvas.NowMinute ?? -1, "Now line follows the clock");
        w.DayView.Timeline.ScrollToMinute(0); Pump();
        w.DayView.Header.NowButton.PerformClick(); Pump();
        Assert.True(Math.Abs(w.DayView.Timeline.TopMinute - 487) <= 2, $"Nyní scrolls to now: {w.DayView.Timeline.TopMinute}");

        w.Visible = false; Pump();
        Assert.True(!w.ClockRunning, "Hidden module pauses the clock");
        host.Time.Advance(TimeSpan.FromMinutes(5));
        w.Visible = true; Pump();
        Assert.True(w.ClockRunning && canvas.NowMinute == 552, "Shown module catches up");

        host.Time.Zone = TimeZoneInfo.FindSystemTimeZoneById("Central Europe Standard Time");
        foreach (DateOnly day in new[] { new DateOnly(2026, 3, 29), new DateOnly(2026, 10, 25) })
        {
            w.ShowWeek(IsoWeek.Of(day), day); Pump();
            Assert.True(w.DayView.Header.ClockChange != null && w.DayView.Header.AccessibleName!.Contains("Změna času") &&
                w.DayView.Header.AccessibleName.Contains(day.Month == 3 ? "23 h" : "25 h"), $"DST info {day}");
            Assert.Equal(canvas.YFor(1440) - canvas.YFor(0), canvas.AxisScale.Height, "Nominal axis");
        }
        w.ShowWeek(IsoWeek.Of(new DateOnly(2026, 3, 30)), new DateOnly(2026, 3, 30)); Pump();
        Assert.True(w.DayView.Header.ClockChange == null, "Ordinary day has no DST info");
    }

    private static void NarrowMode()
    {
        using var host = new Host();
        KalendarWorkspace w = host.W;
        for (int i = 0; i < 12; i++) w.Book.Add($"Smyšlená poznámka {i}", Wednesday, null, NoteKind.Jine);
        Timed(host, "Odpolední porada", Friday, 15 * 60, 60);
        host.Form.ClientSize = new Size(840 - 16, 600 - 39); Pump();
        Assert.True(w.Narrow && w.Split.Panels == RatioSplitPanels.First && host.Form.Controls.Find("ViewSwitch", true).Single().Visible, "840×600 is narrow");
        Assert.True(host.Row(Wednesday).Lines.Count == 12 && !host.Row(Wednesday).More.Visible, "Narrow week shows all");
        Assert.True(w.WeekViewButton.Primary && !w.DayViewButton.Primary && w.WeekViewButton.AccessibleName!.Contains("zobrazeno"), "Week toggle state");

        host.Row(Friday).Focus(); Pump();
        w.DaysView.AutoScrollPosition = new Point(0, 10_000); Pump();
        int weekScroll = -w.DaysView.AutoScrollPosition.Y;
        Assert.True(weekScroll > 0, "Week scrolls in the narrow window");
        w.DayViewButton.PerformClick(); Pump();
        Assert.True(w.NarrowShowsDay && w.Split.Panels == RatioSplitPanels.Second && w.DayView.Day == Friday && w.DayView.Header.Focused, $"Day view keeps selection: {w.NarrowShowsDay} {w.Split.Panels} {w.DayView.Day} header {w.DayView.Header.Focused} focused {Focused()?.Name}");
        Assert.True(w.DayView.Blocks.Count == 1 && w.DayView.Right <= host.Form.ClientSize.Width, "Day fits the minimal window");
        w.DayView.Timeline.ScrollToMinute(12 * 60); Pump();
        w.WeekViewButton.PerformClick(); Pump();
        Assert.Equal(weekScroll, -w.DaysView.AutoScrollPosition.Y, "Week scroll kept");
        w.DayViewButton.PerformClick(); Pump();
        Assert.True(Math.Abs(w.DayView.Timeline.TopMinute - 720) <= 2, $"Day scroll kept: {w.DayView.Timeline.TopMinute}");

        // Koncept: přechod mezi režimy ho zachová; přepnutí na Den ho uloží jako jiný odchod z editoru.
        host.Form.ClientSize = new Size(1180, 760); Pump();
        Assert.True(!w.Narrow && w.Split.Panels == RatioSplitPanels.Both && w.SelectedDay == Friday, "Wide again keeps selection");
        w.OpenNew(Friday); Pump();
        host.Type("Rozepsaný smyšlený zápis");
        host.Form.ClientSize = new Size(840 - 16, 600 - 39); Pump();
        Assert.True(w.Narrow && !w.NarrowShowsDay && host.Editor.Active && host.Editor.Draft == "Rozepsaný smyšlený zápis" && host.Editor.Visible, "Draft stays visible in narrow week");
        host.Form.ClientSize = new Size(1180, 760); Pump();
        Assert.True(host.Editor.Active && host.Editor.Draft == "Rozepsaný smyšlený zápis", "Draft survives both transitions");
        host.Form.ClientSize = new Size(840 - 16, 600 - 39); Pump();
        w.DayViewButton.PerformClick(); Pump();
        Assert.True(!host.Editor.Active && w.Book.Document.On(Friday).Any(n => n.Text == "Rozepsaný smyšlený zápis") && w.NarrowShowsDay, "Switching to Day saves the draft");

        // Hystereze: mezi prahy se režim nemění.
        host.Form.ClientSize = new Size(1180, 760); Pump();
        int offset = host.Form.ClientSize.Width - w.Split.Width;
        void Width(int logical) { host.Form.ClientSize = new Size(offset + Px(host, logical), 760); Pump(); }
        Width(KalendarWorkspace.SplitLeave);
        Assert.True(!w.Narrow, "At the leave threshold split stays");
        Width(KalendarWorkspace.SplitLeave - 1);
        Assert.True(w.Narrow, "Below leave threshold narrow");
        Width(KalendarWorkspace.SplitEnter - 1);
        Assert.True(w.Narrow, "Below enter threshold narrow stays");
        Width(KalendarWorkspace.SplitEnter);
        Assert.True(!w.Narrow && w.Split.First.Width >= Px(host, 300) && w.Split.Second.Width >= Px(host, 420), "Enter threshold splits within minima");
    }

    private static void RatioPersistence()
    {
        var temp = new TempFolder();
        string file = CalendarLayoutStore.PathOf(temp.Root);
        using (var host = new Host(temp))
        {
            KalendarWorkspace w = host.W;
            host.Form.ClientSize = new Size(1500, 760); Pump();
            Assert.True(!File.Exists(file) && Math.Abs(w.Split.Ratio - .35) < 1e-9, "No file until the user changes the ratio");
            w.Split.Splitter.Focus(); Pump();
            Key(Keys.Right);
            double ratio = w.Split.Ratio; // krok 1 % od skutečné (pixelové) šířky panelu
            Assert.True(Math.Abs(ratio - .36) < .002 && new CalendarLayoutStore(temp.Root).Load().Layout.WeekPercent == 36, $"Keyboard change saved: ratio {w.Split.Ratio}");
            byte[] saved = File.ReadAllBytes(file);
            foreach (int width in new[] { 1000, 1180, 900, 1600 })
            {
                host.Form.ClientSize = new Size(width, 760); Pump();
                Assert.True(w.Split.Ratio == ratio, $"Fitting changed the ratio at {width}");
            }
            Assert.True(saved.AsSpan().SequenceEqual(File.ReadAllBytes(file)), "Fitting must not write workspace.json");
            Assert.True(w.TryFreezeForRestore(), "Freeze");
            w.Split.Splitter.Focus(); Pump();
            Key(Keys.Right);
            Assert.True(saved.AsSpan().SequenceEqual(File.ReadAllBytes(file)), "Frozen workspace must not write preferences");
            w.UnfreezeAfterRestore();
            Assert.True(Math.Abs(w.Split.Ratio - .36) < 1e-9, "Unfreeze reloads the saved ratio");
        }

        var restored = new TempFolder();
        var seedStore = new CalendarLayoutStore(restored.Root);
        Assert.True(seedStore.Load().CanSave && seedStore.Save(new CalendarLayout(70), out _), "Seed layout");
        using (var host = new Host(restored))
        {
            KalendarWorkspace w = host.W;
            Assert.True(Math.Abs(w.Split.Ratio - .70) < 1e-9, "Saved ratio restored");
            Assert.True(w.Split.Second.Width >= Px(host, 420) && w.Split.First.Width >= Px(host, 300), "Restored ratio adapts to the minima");
            Assert.True(Math.Abs(w.Split.Ratio - .70) < 1e-9 && new CalendarLayoutStore(restored.Root).Load().Layout.WeekPercent == 70, "Adapting keeps the preference");
        }

        var corrupt = new TempFolder();
        File.WriteAllText(CalendarLayoutStore.PathOf(corrupt.Root), "{ poškozeno");
        byte[] bad = File.ReadAllBytes(CalendarLayoutStore.PathOf(corrupt.Root));
        using (var host = new Host(corrupt))
        {
            KalendarWorkspace w = host.W;
            Assert.True(Math.Abs(w.Split.Ratio - .35) < 1e-9 && w.NoticeText!.Contains("workspace.json") && !w.MessageIsError, "Corrupt preferences: default, muted notice");
            w.Split.Splitter.Focus(); Pump();
            Key(Keys.Right);
            Assert.True(bad.AsSpan().SequenceEqual(File.ReadAllBytes(CalendarLayoutStore.PathOf(corrupt.Root))), "Corrupt file must not be overwritten");
            Seed(host, "Poznámky dál fungují", Wednesday);
            Assert.Equal(1, host.Notes.Count);
        }
    }

    private static void RegionCycle()
    {
        using var host = new Host();
        KalendarWorkspace w = host.W;
        w.SelectDay(Friday);
        host.Row(Friday).Focus(); Pump();
        Key(Keys.F6);
        Assert.True(w.DayView.Header.Focused && w.SelectedDay == Friday, "F6 to the day panel");
        Key(Keys.F6);
        Assert.True(w.MonthView.Focused, "F6 to the sidebar");
        Key(Keys.F6);
        Assert.True(host.Row(Friday).Focused, "F6 back to the selected day");
        Key(Keys.Shift | Keys.F6);
        Assert.True(w.MonthView.Focused, "Shift+F6 backwards");
        Key(Keys.Shift | Keys.F6);
        Assert.True(w.DayView.Header.Focused, "Shift+F6 wraps");
        host.Form.ClientSize = new Size(840 - 16, 600 - 39); Pump();
        host.Row(Friday).Focus(); Pump();
        Key(Keys.F6);
        Assert.True(w.MonthView.Focused, "Narrow week skips the hidden day panel");
        Key(Keys.F6);
        Assert.True(host.Row(Friday).Focused, "Narrow: back to the week");
    }

    /// <summary>5 000 záznamů (1 500 časovaných), z toho 200 událostí ve středu 2. 12. a 50 současných ve 14:00.</summary>
    private static TempFolder LargeCalendar()
    {
        var temp = new TempFolder();
        var random = new Random(77);
        var notes = new List<CalendarNote>(5000);
        DateOnly first = new(2026, 1, 1);
        long sequence = 1;
        // 200 událostí ve středu 2. 12., z toho 50 současných ve 14:00; zbytek roku náhodně (1 300 časovaných).
        for (int i = 0; i < 200; i++)
        {
            TimeSlot slot = i < 50 ? new TimeSlot(14 * 60, 60) : new TimeSlot(random.Next(0, 1380), random.Next(1, 60));
            notes.Add(new CalendarNote(Guid.NewGuid(), sequence++, $"Smyšlená událost {i}", Wednesday, Wednesday, (NoteKind)(i % 4), slot));
        }
        for (int i = 0; i < 4800; i++)
        {
            DateOnly from = first.AddDays(random.Next(0, 730));
            if (from <= Wednesday && from.AddDays(10) >= Wednesday) from = from.AddDays(-12); // středa má právě 200 událostí
            bool timed = i < 1300;
            int length = !timed && random.Next(10) == 0 ? random.Next(1, 10) : 0;
            TimeSlot? slot = timed ? new TimeSlot(random.Next(0, 1380), random.Next(5, 60)) : null;
            notes.Add(new CalendarNote(Guid.NewGuid(), sequence++, $"Smyšlená poznámka {i}", from, from.AddDays(length), (NoteKind)random.Next(4), slot));
        }
        TransferTests.Save(temp.Root, CalendarDocument.Create(notes, sequence));
        return temp;
    }

    private static void SplitPerformance()
    {
        TempFolder temp = LargeCalendar();
        var open = Stopwatch.StartNew();
        using var host = new Host(temp);
        double opened = open.Elapsed.TotalMilliseconds;
        KalendarWorkspace w = host.W;
        Assert.True(host.Notes.Count == 5000 && host.Notes.Count(n => n.IsTimed) == 1500, "Seeded 5 000 / 1 500");
        Assert.True(w.DayView.Blocks.Count + w.DayView.Chips.Sum(c => c.Notes.Count) == 200, "200 events of the day placed");

        var days = new List<double>();
        for (int round = 0; round < 6; round++)
            for (int d = 0; d < 7; d++)
            {
                DateOnly day = w.Week.Monday.AddDays(d);
                days.Add(MeasureUi(() => w.SelectDay(day)));
            }
        var weeks = new List<double>();
        for (int i = 0; i < 8; i++) weeks.Add(MeasureUi(() => w.ShowWeek(w.Week.Next)));
        for (int i = 0; i < 8; i++) weeks.Add(MeasureUi(() => w.ShowWeek(w.Week.Previous)));
        w.ShowWeek(IsoWeek.Of(Wednesday), Thursday); Pump();
        double busy = MeasureUi(() => w.SelectDay(Wednesday));
        var sw = Stopwatch.StartNew();
        TimelineLayout.Arrange(w.Book.Document.On(Wednesday).Where(n => n.IsTimed).Select(TimelineInput.Of), 28, 8);
        double layout = sw.Elapsed.TotalMilliseconds;
        // Rychlé přepínání dní klávesnicí bez čekání.
        var fast = Stopwatch.StartNew();
        host.Row(w.Week.Monday).Focus();
        for (int i = 0; i < 40; i++) w.SelectDay(w.Week.Monday.AddDays(i % 7));
        Pump();
        double burst = fast.Elapsed.TotalMilliseconds;
        days.Sort(); weeks.Sort();
        Console.WriteLine($"  CAL-S2 5 000/1 500: open {opened:0} ms, day median {days[days.Count / 2]:0.0} ms / max {days[^1]:0.0} ms, " +
            $"week median {weeks[weeks.Count / 2]:0} ms / max {weeks[^1]:0} ms, 200-event day {busy:0} ms, layout {layout:0.00} ms, 40 switches {burst:0} ms");
        Assert.True(opened < 1000, $"Open too slow: {opened:0} ms");
        Assert.True(days[days.Count / 2] < 50 && days[^1] < 150, $"Day switch too slow: {days[days.Count / 2]:0}/{days[^1]:0} ms");
        Assert.True(weeks[weeks.Count / 2] < 150 && weeks[^1] < 400, $"Week change too slow: {weeks[weeks.Count / 2]:0}/{weeks[^1]:0} ms");
        Assert.True(busy < 150, $"200-event day too slow: {busy:0} ms");
        Assert.True(layout < 5, $"Layout too slow: {layout:0.00} ms");
    }

    private static void MonthPerformance()
    {
        using var host = new Host(LargeCalendar());
        MiniMonth month = host.W.MonthView;
        month.Focus();
        double elapsed = MeasureUi(() => Key(Keys.PageDown));
        Assert.Equal(new DateOnly(2027, 1, 1), month.Month, "Mini month moved to January");
        Console.WriteLine($"  CAL-S4 5 000/1 500: month {elapsed:0} ms");
        Assert.True(elapsed < 300, $"Month change too slow: {elapsed:0} ms");
    }

    /// <summary>Měří akci a zpracování zpráv včetně překreslení, bez uspání v Pump (to by přidalo ~16 ms časovače).</summary>
    private static double MeasureUi(Action action)
    {
        var watch = Stopwatch.StartNew();
        action();
        Application.DoEvents();
        return watch.Elapsed.TotalMilliseconds;
    }

    [DllImport("user32.dll")] private static extern int GetGuiResources(nint process, int flags);

    private static void OpenCloseCycles()
    {
        using var process = Process.GetCurrentProcess();
        (int Gdi, int User) Handles() => (GetGuiResources(process.Handle, 0), GetGuiResources(process.Handle, 1));
        using (var warm = new Host()) { Timed(warm, "Zahřátí", Wednesday, 600, 30); }
        Pump();
        var before = Handles();
        for (int i = 0; i < 5; i++)
        {
            using var host = new Host();
            Timed(host, "Smyšlená porada", Wednesday, 600, 30);
            for (int j = 0; j < 10; j++)
            {
                host.W.Visible = false; Pump(1);
                host.W.Visible = true; Pump(1);
                host.W.SelectDay(Wednesday.AddDays(j % 7));
            }
            Assert.True(host.W.ClockRunning && host.W.DayView.Blocks.Count == (host.W.SelectedDay == Wednesday ? 1 : 0), "State after cycles");
        }
        Pump();
        var after = Handles();
        Console.WriteLine($"  open/close: GDI handles {before.Gdi} -> {after.Gdi}, USER handles {before.User} -> {after.User}");
        Assert.True(after.Gdi + after.User - before.Gdi - before.User < 60, $"Handles grow: {before} -> {after}");
    }

    // ---- snímky ------------------------------------------------------------------------------

    private static void SeedShowcase(Host host)
    {
        KalendarWorkspace w = host.W;
        w.Book.Add("Volno – hory", new DateOnly(2026, 11, 30), new DateOnly(2026, 12, 1), NoteKind.Volno);
        w.Book.Add("Home office", Wednesday, null, NoteKind.HomeOffice);
        w.Book.Add("Odevzdat smyšlený report týmu Alfa", Wednesday, null, NoteKind.Jine);
        Timed(host, "Ranní stand-up", Wednesday, 8 * 60 + 30, 15, show: false);
        Timed(host, "Porada Alfa", Wednesday, 9 * 60 + 30, 90, show: false);
        Timed(host, "Hovor Beta", Wednesday, 10 * 60, 30, NoteKind.HomeOffice, show: false);
        Timed(host, "Kontrola", Wednesday, 10 * 60 + 15, 5, NoteKind.Lekar, show: false);
        Timed(host, "Krátký hovor", Wednesday, 11 * 60 + 30, 1, show: false);
        Timed(host, "Oběd", Wednesday, 12 * 60, 45, NoteKind.Volno, show: false);
        Timed(host, "Zubní lékař", Thursday, 14 * 60 + 30, 30, NoteKind.Lekar, show: false);
        for (int i = 1; i <= 7; i++) w.Book.Add($"Smyšlená poznámka {i} s delším textem", Friday, null, (NoteKind)(i % 4));
        for (int i = 0; i < 9; i++) Timed(host, $"Souběh {i + 1}", Friday, 10 * 60 + i * 5, 60, (NoteKind)(i % 4), show: false);
        Timed(host, "Workshop", Friday, 13 * 60, 120, show: false);
        w.Book.Add("Výlet", Saturday, null, NoteKind.Volno);
        w.ShowWeek(w.Week, Wednesday);
        Pump(10);
    }

    private static void SplitScreenshots(string directory)
    {
        directory = Path.Combine(directory, "cal-s2");
        Directory.CreateDirectory(directory);
        foreach (HubTheme theme in new[] { HubTheme.Dark, HubTheme.Light })
        {
            using (var host = new Host(theme: theme, size: new Size(1400, 860)))
            {
                SeedShowcase(host);
                host.W.DayView.Timeline.ScrollToMinute(7 * 60 + 30);
                Capture(host.Form, Path.Combine(directory, $"wide-today-{theme}.png"));
                host.W.ShowWeek(host.W.Week, Friday); Pump();
                host.W.DayView.Timeline.ScrollToMinute(9 * 60 + 30);
                FocusEntry(host, host.W.DayView.Blocks.OrderBy(b => b.Bounds.Top).First());
                Capture(host.Form, Path.Combine(directory, $"wide-selected-overlaps-{theme}.png"));
                host.Form.ClientSize = new Size(1180, 760); Pump();
                host.Row(Friday).More.Focus(); Pump();
                Capture(host.Form, Path.Combine(directory, $"default-compact-{theme}.png"));
                host.Form.ClientSize = new Size(840 - 16, 600 - 39); Pump();
                host.Row(Wednesday).Focus(); Pump();
                Capture(host.Form, Path.Combine(directory, $"min-week-{theme}.png"));
                host.W.DayViewButton.PerformClick(); Pump();
                host.W.DayView.Timeline.ScrollToMinute(8 * 60);
                Capture(host.Form, Path.Combine(directory, $"min-day-{theme}.png"));
            }
        }
        TimelineGeometrySheet(Path.Combine(directory, "timeline-geometry-synthetic-dpi.png"));
    }

    /// <summary>
    /// Syntetické vykreslení geometrie osy při 100/125/150/200 % (ne fyzické DPI): stejné výpočty
    /// <see cref="TimelineLayout"/> a <see cref="TimelineScale"/> v pixelech daného měřítka. Ověří, že bloky
    /// zůstávají v šířce, nepřekrývají se a minimální výška odpovídá 22 logickým px.
    /// </summary>
    private static void TimelineGeometrySheet(string path)
    {
        float[] scales = [1f, 1.25f, 1.5f, 2f];
        var inputs = new List<TimelineInput>
        {
            new(Guid.NewGuid(), 1, 540, 630), new(Guid.NewGuid(), 2, 570, 600), new(Guid.NewGuid(), 3, 630, 660),
            new(Guid.NewGuid(), 4, 615, 620), new(Guid.NewGuid(), 5, 690, 691), new(Guid.NewGuid(), 6, 700, 714),
        };
        for (int i = 0; i < 8; i++) inputs.Add(new(Guid.NewGuid(), 10 + i, 600 + i * 3, 660));
        int column = 360, height = 0;
        foreach (float s in scales) height = Math.Max(height, (int)(4 * 48 * s) + 60);
        using var bitmap = new Bitmap(column * scales.Length * 2 / 2 + 20, height * 2);
        using Graphics g = Graphics.FromImage(bitmap);
        using var font = new Font("Segoe UI", 9f);
        for (int row = 0; row < 2; row++)
        {
            bool dark = row == 0;
            ControlTokens t = ControlTokens.For(dark);
            using (var back = new SolidBrush(t.Panel)) g.FillRectangle(back, 0, row * height, bitmap.Width, height);
            for (int c = 0; c < scales.Length; c++)
            {
                float s = scales[c];
                var scale = new TimelineScale(48 * s);
                int left = 10 + c * column, top = row * height + 30, width = column - 30;
                int minimum = scale.MinutesFor(22 * s);
                int maxColumns = Math.Max(2, width / (int)(90 * s));
                TimelineResult result = TimelineLayout.Arrange(inputs, minimum, maxColumns);
                using var text = new SolidBrush(t.Muted);
                g.DrawString($"syntetické {s * 100:0} %", font, text, left, row * height + 6);
                using var hour = new Pen(t.Border);
                for (int h = 0; h <= 4; h++) { int y = top + scale.Pixel(h * 60); g.DrawLine(hour, left, y, left + width, y); }
                var rects = new List<Rectangle>();
                int Y(int minute) => top + scale.Pixel(minute - 540);
                foreach (TimelinePlacement p in result.Items.Where(p => !p.Hidden))
                {
                    int x0 = left + width * p.Column / p.ColumnCount, x1 = left + width * (p.Column + p.ColumnSpan) / p.ColumnCount;
                    var r = new Rectangle(x0, Y(p.VisualStart), x1 - x0 - (int)(3 * s), Y(p.VisualEnd) - Y(p.VisualStart) - 1);
                    rects.Add(r);
                    using (var fill = new SolidBrush(t.Raised)) g.FillRectangle(fill, r);
                    using (var border = new Pen(t.Border)) g.DrawRectangle(border, r);
                    using var bar = new SolidBrush(KalendarPalette.Accent(dark));
                    g.FillRectangle(bar, r.X, r.Y, Math.Max(2, (int)(4 * s)), Math.Max(1, Y(p.EndMinute) - Y(p.StartMinute)));
                    Assert.True(r.Height >= (int)(22 * s) - 2 && r.Right <= left + width, $"{s}: block size {r}");
                }
                foreach (TimelineOverflow o in result.Overflows)
                {
                    int x0 = left + width * o.Column / o.ColumnCount, x1 = left + width * (o.Column + 1) / o.ColumnCount;
                    var r = new Rectangle(x0, Y(o.VisualStart), x1 - x0 - (int)(3 * s), Y(o.VisualEnd) - Y(o.VisualStart) - 1);
                    rects.Add(r);
                    using var pen = new Pen(KalendarPalette.Accent(dark)) { DashStyle = System.Drawing.Drawing2D.DashStyle.Dash };
                    g.DrawRectangle(pen, r);
                    g.DrawString("+" + o.Ids.Count, font, text, r.X + 2, r.Y + 2);
                }
                for (int i = 0; i < rects.Count; i++)
                    for (int j = i + 1; j < rects.Count; j++)
                        Assert.True(!rects[i].IntersectsWith(rects[j]), $"{s}: blocks overlap");
            }
        }
        bitmap.Save(path, ImageFormat.Png);
    }
}
