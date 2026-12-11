using RadimHub.Contracts;
using RadimHub.Controls;
using RadimHub.Modules.Kalendar.Data;
using RadimHub.Modules.Kalendar.UI;

/// <summary>
/// RH-077 CAL-S3: editor událostí ve dvou hostitelích, vytvoření z osy, ochrana konceptu, integrace postupů
/// a oprava CAL-R10. Jen smyšlená data v dočasných složkách.
/// </summary>
internal static partial class UiTests
{
    private static void RegisterEvents(Action<string, Action> run, string? screenshots)
    {
        run("UI CAL-R10: solid bar follows the real interval, late short events keep the mark at 24:00", BarGeometryControl);
        run("UI CAL-R10: bar geometry at synthetic 100/125/150/200 %", BarGeometrySynthetic);
        RegisterEditor(run);
        if (screenshots != null)
        {
            run("UI CAL-S3: event editor screenshots", () => EventScreenshots(screenshots));
            run("UI CAL-S4: one-minute event at midnight in a 2560-pixel window", () => MidnightScreenshots(screenshots));
        }
    }

    private static void MidnightScreenshots(string directory)
    {
        const int width = 2560;
        if (Screen.PrimaryScreen!.WorkingArea.Width < width)
        {
            Console.WriteLine($"  Visual qualification skipped: a {width}-pixel window does not fit on this screen.");
            return;
        }

        Directory.CreateDirectory(directory);
        foreach (HubTheme theme in new[] { HubTheme.Dark, HubTheme.Light })
        {
            using var host = new Host(theme: theme, size: new Size(1400, 860));
            host.Form.Left = Screen.PrimaryScreen.WorkingArea.Left;
            host.Form.Width = width;
            Assert.Equal(width, host.Form.Width, "Visual qualification window width");
            Timed(host, "První minuta", Thursday, 0, 1, NoteKind.Lekar, show: false);
            host.W.ShowWeek(host.W.Week, Thursday);
            Pump();
            host.W.DayView.Timeline.ScrollToMinute(0);
            FocusEntry(host, host.W.DayView.Blocks.Single());
            Capture(host.Form, Path.Combine(directory, $"midnight-start-{width}-{theme}.png"));
        }
    }

    private static void EventScreenshots(string directory)
    {
        directory = Path.Combine(directory, "cal-s3");
        Directory.CreateDirectory(directory);
        foreach (HubTheme theme in new[] { HubTheme.Dark, HubTheme.Light })
        {
            using var host = new Host(theme: theme, size: new Size(1400, 860));
            Timed(host, "Poslední minuta", Thursday, 1439, 1, NoteKind.Lekar, show: false);
            Timed(host, "Deset minut", Thursday, 1430, 10, show: false);
            Timed(host, "Pozdní hovor", Thursday, 22 * 60 + 30, 45, NoteKind.HomeOffice, show: false);
            Timed(host, "Minuta odpoledne", Thursday, 13 * 60, 1, show: false);
            host.W.ShowWeek(host.W.Week, Thursday); Pump(10);
            host.W.DayView.Timeline.ScrollToMinute(20 * 60 + 30); Pump();
            Capture(host.Form, Path.Combine(directory, $"late-events-{theme}.png"));
        }
        foreach (HubTheme theme in new[] { HubTheme.Dark, HubTheme.Light })
        {
            using var host = new Host(theme: theme, size: new Size(1400, 860));
            KalendarWorkspace w = host.W;
            NoteEditor e = host.Editor;
            SeedShowcase(host);
            string Shot(string name) => Path.Combine(directory, $"{name}-{theme}.png");

            // Rychlý zápis bez času zůstává v týdnu vlevo.
            w.OpenNew(Thursday);
            host.Type("Koupit dárek pro smyšleného kolegu");
            Capture(host.Form, Shot("quick-note"));
            w.CancelEdit(); Pump();

            // Nová událost z „+ Událost“ v panelu dne.
            w.ShowWeek(w.Week, Thursday); Pump();
            w.DayView.Header.AddButton.PerformClick(); Pump();
            host.Type("Schůzka s dodavatelem");
            Capture(host.Form, Shot("new-event"));
            w.CancelEdit(); Pump();

            // Klik do volného místa osy (14:20 → 14:15).
            TimelineCanvas canvas = w.DayView.Timeline.Canvas;
            w.DayView.Timeline.ScrollToMinute(12 * 60); Pump();
            ClickCanvas(host, new Point((canvas.AreaLeft + canvas.AreaRight) / 2, canvas.YFor(14 * 60 + 20)));
            host.Type("Konzultace");
            Capture(host.Form, Shot("axis-editor"));
            w.CancelEdit(); Pump();

            // Úprava události s rozbalenými podrobnostmi.
            CalendarNote detailed = w.Book.Add(new NoteDraft("Porada projektu Gama", Thursday, Thursday, NoteKind.Jine, new TimeSlot(10 * 60, 90),
                "Program:\n1. Rozpočet na příští čtvrtletí\n2. Termíny dodávek\n3. Různé – připomínky týmu")).Note!;
            w.OpenEdit(detailed.Id, Thursday); Pump();
            Capture(host.Form, Shot("details-expanded"));
            w.CancelEdit(); Pump();

            // Neplatný interval: konec před začátkem, hodnoty zůstávají, nic se nezapíše.
            w.OpenNewTimed(Thursday, 9 * 60); Pump();
            host.Type("Neplatný interval");
            Field(e.EndField, "08:00");
            e.TextField.Focus();
            Key(Keys.Control | Keys.Enter);
            Assert.True(e.Active && e.TimeProblem != null, "Invalid interval screenshot shows the problem");
            Capture(host.Form, Shot("invalid-interval"));
            w.CancelEdit(); Pump();

            // Široké okno s otevřeným formulářem.
            host.Form.ClientSize = new Size(1900, 1000); Pump();
            w.OpenEdit(detailed.Id, Thursday); Pump();
            Capture(host.Form, Shot("wide-editor"));
            w.CancelEdit(); Pump();

            // Nabídka „+N“ (samostatné okno, vykreslené PrintWindow a složené do snímku formuláře).
            host.Form.ClientSize = new Size(1400, 860); Pump();
            w.ShowWeek(w.Week, Friday); Pump();
            w.DayView.Timeline.ScrollToMinute(9 * 60 + 30); Pump();
            OverflowItem chip = w.DayView.Chips[0];
            FocusEntry(host, chip);
            Key(Keys.Enter); Pump(5);
            CaptureWithPopup(host.Form, w.OverflowMenu, Shot("overflow-menu"));
            w.OverflowMenu.Close(); Pump();

            // Minimální okno: rychlý zápis v týdnu a časovaná událost v automaticky zobrazeném panelu dne.
            host.Form.ClientSize = new Size(840 - 16, 600 - 39); Pump();
            w.OpenNew(Wednesday);
            host.Type("Krátká poznámka");
            Capture(host.Form, Shot("min-quick-note"));
            Key(Keys.Control | Keys.T); Pump();
            Capture(host.Form, Shot("min-event-editor"));
            w.CancelEdit(); Pump();
        }
    }

    /// <summary>Snímek okna a otevřené nabídky: obě okna vykreslí PrintWindow, nabídka se vloží na své místo.</summary>
    private static void CaptureWithPopup(Form form, ToolStripDropDown popup, string path)
    {
        Pump(10);
        if (!popup.Visible) throw new InvalidOperationException("Popup closed before the screenshot");
        Size size = form.ClientSize;
        Point at = form.PointToClient(popup.Location);
        // Nabídka smí přesahovat okno (jako na obrazovce): plátno pokryje okno i nabídku, přesah má neutrální pozadí.
        var canvas = Rectangle.Union(new Rectangle(Point.Empty, size), new Rectangle(at, popup.Size));
        using var bitmap = new Bitmap(canvas.Width, canvas.Height);
        using (Graphics g = Graphics.FromImage(bitmap))
        {
            g.Clear(Color.FromArgb(128, 128, 128));
            using (var window = new Bitmap(size.Width, size.Height))
            {
                using (Graphics w = Graphics.FromImage(window))
                {
                    nint hdc = w.GetHdc();
                    try { PrintWindow(form.Handle, hdc, 3); } finally { w.ReleaseHdc(hdc); }
                }
                g.DrawImage(window, -canvas.X, -canvas.Y);
            }
            using var menu = new Bitmap(popup.Width, popup.Height);
            using (Graphics m = Graphics.FromImage(menu))
            {
                nint mdc = m.GetHdc();
                try { PrintWindow(popup.Handle, mdc, 2); } finally { m.ReleaseHdc(mdc); }
            }
            g.DrawImage(menu, at.X - canvas.X, at.Y - canvas.Y);
        }
        bitmap.Save(path, System.Drawing.Imaging.ImageFormat.Png);
    }

    // ---- CAL-R10 ---------------------------------------------------------------------------------

    /// <summary>Ověří pruh proti skutečnému intervalu: plná část jen uvnitř skutečného času, prodloužení zvlášť.</summary>
    private static void CheckBar(EventBar bar, Rectangle block, int realTop, int realBottom, int inset, int mark, string label)
    {
        int top = block.Top + inset, bottom = block.Bottom - inset;
        Assert.True(bar.Solid.Top >= top && bar.Solid.Bottom <= bottom && bar.Solid.Height >= 1, $"{label}: solid outside the block {bar.Solid} in {block}");
        int clampedTop = Math.Clamp(realTop, top, bottom), clampedBottom = Math.Clamp(realBottom, top, bottom);
        if (!bar.Marker)
            Assert.True(bar.Solid.Top == clampedTop && bar.Solid.Bottom == clampedBottom, $"{label}: solid {bar.Solid.Top}–{bar.Solid.Bottom} != real {clampedTop}–{clampedBottom}");
        else
            Assert.True(clampedBottom - clampedTop < mark && bar.Solid.Height == Math.Min(mark, bottom - top) &&
                bar.Solid.Top <= Math.Max(clampedTop, top) + 0 && bar.Solid.Bottom >= Math.Min(clampedBottom, bottom),
                $"{label}: marker {bar.Solid} must cover the real {clampedTop}–{clampedBottom} with {mark} px");
        // Plná část nikdy nepředstírá delší trvání, než je skutečné (nebo minimální značka).
        Assert.True(bar.Solid.Height <= Math.Max(mark, realBottom - realTop), $"{label}: solid {bar.Solid.Height} px longer than real {realBottom - realTop} px");
        Assert.Equal(bar.Solid.Top - top, bar.Before.Height, $"{label}: extension before");
        Assert.Equal(bottom - bar.Solid.Bottom, bar.After.Height, $"{label}: extension after");
    }

    private static void BarGeometryControl()
    {
        using var host = new Host();
        KalendarWorkspace w = host.W;
        CalendarNote whole = Timed(host, "Celý den", Wednesday, 0, 1440, show: false);
        CalendarNote last = Timed(host, "Poslední minuta", Thursday, 1439, 1, show: false);
        CalendarNote lateTen = Timed(host, "Deset před půlnocí", Friday, 1430, 10, show: false);
        CalendarNote minute = Timed(host, "Minuta", Friday, 13 * 60, 1, show: false);
        CalendarNote hour = Timed(host, "Hodina", Friday, 10 * 60, 60, show: false);
        TimelineCanvas canvas = w.DayView.Timeline.Canvas;
        int inset = Px(host, 2), mark = Px(host, 3);
        EventBar Bar(CalendarNote n, out EventItem item)
        {
            item = w.DayView.Blocks.Single(b => b.Note.Id == n.Id);
            Assert.True(item.RealTop == canvas.YFor(n.Time!.Value.StartMinute) && item.RealBottom == canvas.YFor(n.Time.Value.EndMinute),
                $"{n.Text}: real interval from StartMinute, not from the visual start");
            EventBar bar = canvas.BarFor(item);
            CheckBar(bar, item.Bounds, item.RealTop, item.RealBottom, inset, mark, n.Text);
            return bar;
        }

        w.ShowWeek(w.Week, Wednesday); Pump();
        EventBar full = Bar(whole, out _);
        Assert.True(!full.Marker && full.Before.IsEmpty && full.After.IsEmpty, "00:00–24:00 is solid along the whole block");

        w.ShowWeek(w.Week, Thursday); Pump();
        EventBar lastBar = Bar(last, out EventItem lastItem);
        // Chyba CAL-R10: plný pruh dřív vyplnil celý blok posunutý nahoru. Teď je dole u 24:00 jen minimální značka.
        Assert.True(lastItem.Placement.VisualStart < 1439 && lastBar.Marker && lastBar.Solid.Bottom == lastItem.Bounds.Bottom - inset &&
            lastBar.Solid.Height == mark && lastBar.Before.Height > lastItem.Bounds.Height / 2 && lastBar.After.IsEmpty,
            $"23:59–24:00: marker at the end, extension before it ({lastBar})");

        w.ShowWeek(w.Week, Friday); Pump();
        EventBar ten = Bar(lateTen, out EventItem tenItem);
        Assert.True(!ten.Marker && ten.Solid.Bottom == tenItem.Bounds.Bottom - inset && ten.Before.Height > 0 && ten.After.IsEmpty,
            "23:50–24:00 shows the real 10 minutes at the bottom");
        EventBar one = Bar(minute, out EventItem oneItem);
        Assert.True(one.Marker && one.Solid.Top == oneItem.Bounds.Top + inset && one.Before.IsEmpty && one.After.Height > 0, "13:00 1 min: marker at the start");
        EventBar sixty = Bar(hour, out _);
        Assert.True(!sixty.Marker && sixty.Before.IsEmpty, "1 h: solid from the start");
        Assert.True(lastItem.ToolTipText.Contains("vyšší než skutečná délka"), "Tooltip explains the extension");
    }

    private static void BarGeometrySynthetic()
    {
        foreach (float s in new[] { 1f, 1.25f, 1.5f, 2f })
        {
            var scale = new TimelineScale(48 * s);
            int Device(int logical) => (int)Math.Round(logical * s, MidpointRounding.AwayFromZero);
            int minimum = scale.MinutesFor(Device(22)), inset = Device(2), mark = Device(3), bar = Device(4);
            var inputs = new (int Start, int End)[] { (1439, 1440), (1430, 1440), (1435, 1440), (780, 781), (600, 660), (0, 1440), (1380, 1440), (1438, 1439) };
            TimelineResult result = TimelineLayout.Arrange(inputs.Select((x, i) => new TimelineInput(Guid.NewGuid(), i + 1, x.Start, x.End)), minimum, 8);
            foreach (TimelinePlacement p in result.Items.Where(p => !p.Hidden))
            {
                var block = new Rectangle(100, scale.Pixel(p.VisualStart), 120, Math.Max(1, scale.Pixel(p.VisualEnd) - scale.Pixel(p.VisualStart) - 1));
                int realTop = scale.Pixel(p.StartMinute), realBottom = scale.Pixel(p.EndMinute);
                EventBar geometry = EventBar.Compute(block, realTop, realBottom, bar, inset, mark);
                string label = $"{s * 100:0} % {TimeText.Format(p.StartMinute)}–{TimeText.FormatEnd(p.EndMinute)}";
                CheckBar(geometry, block, realTop, realBottom, inset, mark, label);
                if (p.EndMinute == 1440 && p.Extended) Assert.True(geometry.After.IsEmpty && geometry.Before.Height > 0, $"{label}: late event ends at the block bottom");
            }
        }
    }
}
