using System.Drawing.Imaging;
using RadimHub.Contracts;
using RadimHub.Controls;
using RadimHub.Modules.Kalendar.Data;
using RadimHub.Modules.Kalendar.UI;
using RadimHub.VisualIdentity;

/// <summary>Blok 3: malý měsíc, přehled na 14 dní, hledání a motiv modulu.</summary>
internal static partial class UiTests
{
    private static void RegisterOverview(Action<string, Action> run)
    {
        run("UI: mini month marks note days, click and keys open the week", MiniMonthNavigation);
        run("UI: 14-day overview lists ongoing notes once and opens their week", UpcomingList);
        run("UI: search without diacritics, Enter opens the starting week, Esc clears", SearchResults);
        run("UI: opening a search result saves the open entry first", SearchCommitsDraft);
        run("UI: legend names every kind and shape", Legend);
        run("Artwork: calendar motif in all modes and DPI stays inside bounds", Artwork);
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern nint PostMessage(nint hwnd, int msg, nint wParam, nint lParam);

    private static void Click(Control control, Point point)
    {
        nint position = (point.Y << 16) | (point.X & 0xFFFF);
        SendMessage(control.Handle, 0x0201, 1, position);
        SendMessage(control.Handle, 0x0202, 0, position);
        Pump(10);
    }

    private static void MiniMonthNavigation()
    {
        using var host = new Host();
        MiniMonth month = host.W.MonthView;
        Assert.Equal(new DateOnly(2026, 12, 1), month.Month);
        Assert.Equal(Wednesday, month.SelectedDay);
        Seed(host, "Smyšlená porada", new DateOnly(2026, 12, 17));
        Seed(host, "Volno přes konec měsíce", new DateOnly(2026, 12, 30), new DateOnly(2027, 1, 2), NoteKind.Volno);
        Assert.True(month.Marked.Contains(new DateOnly(2026, 12, 17)), "17. 12. not marked");
        Assert.True(month.Marked.Contains(new DateOnly(2027, 1, 2)), "Overflow day in grid not marked");
        Assert.True(!month.Marked.Contains(Wednesday), "Empty day marked");
        Assert.True(month.AccessibleName!.Contains("prosinec 2026"), "Month name missing in accessible name");

        // Klik na 17. 12. otevře týden 51 a vybere den.
        int index = new DateOnly(2026, 12, 17).DayNumber - month.GridStart.DayNumber;
        Rectangle cell = month.CellBounds(index);
        Click(month, new Point(cell.X + cell.Width / 2, cell.Y + cell.Height / 2));
        Assert.Equal(new IsoWeek(2026, 51), host.W.Week);
        Assert.Equal(new DateOnly(2026, 12, 17), month.SelectedDay);

        // Klávesy: šipka dolů o týden, Enter otevře týden; Page Down přepne měsíc a dodá tečky.
        month.Focus();
        Pump();
        Key(Keys.Down);
        Assert.Equal(new DateOnly(2026, 12, 24), month.SelectedDay);
        Assert.Equal(new IsoWeek(2026, 51), host.W.Week);
        Key(Keys.Enter);
        Assert.Equal(new IsoWeek(2026, 52), host.W.Week);
        Assert.True(month.Focused, "Mini month lost focus after Enter");
        Key(Keys.PageDown);
        Assert.Equal(new DateOnly(2027, 1, 1), month.Month);
        Assert.True(month.Marked.Contains(new DateOnly(2026, 12, 30)), "Marks not refreshed for January grid");
        Assert.Equal(new IsoWeek(2026, 52), host.W.Week);

        // Změna týdne v hlavičce posune malý měsíc na měsíc čtvrtka týdne.
        host.W.ShowWeek(new IsoWeek(2026, 53));
        Pump();
        Assert.Equal(new DateOnly(2026, 12, 1), month.Month);
        Assert.Equal(new IsoWeek(2026, 53), month.ShownWeek);
        host.W.ShowWeek(new IsoWeek(2027, 1));
        Pump();
        Assert.Equal(new DateOnly(2027, 1, 1), month.Month);
    }

    private static void UpcomingList()
    {
        using var host = new Host();
        Assert.True(host.W.Upcoming.Count == 0, "Upcoming not empty");
        Assert.True(host.Form.Controls.Find("UpcomingEmpty", true).Single().Visible, "Empty text hidden");

        CalendarNote ongoing = Seed(host, "Volno – hory", new DateOnly(2026, 11, 28), new DateOnly(2026, 12, 4), NoteKind.Volno);
        Seed(host, "Lékař 8:00", new DateOnly(2026, 12, 10), kind: NoteKind.Lekar);
        CalendarNote later = Seed(host, "Zítra HO", new DateOnly(2026, 12, 3), kind: NoteKind.HomeOffice);
        Seed(host, "Mimo přehled", new DateOnly(2026, 12, 16));

        Assert.Equal("Volno – hory|Zítra HO|Lékař 8:00", string.Join('|', host.W.Upcoming.Select(i => i.Note.Text)));
        Assert.True(!host.Form.Controls.Find("UpcomingEmpty", true).Single().Visible, "Empty text still visible");
        Assert.Equal("probíhá, do 4. 12.", host.W.Upcoming[0].DateLabel);
        Assert.Equal("zítra", host.W.Upcoming[1].DateLabel);
        Assert.True(host.W.Upcoming[0].AccessibleName!.StartsWith("Volno: Volno – hory"), "Accessible name");

        // Enter na položce v jiném týdnu otevře týden a zaměří poznámku.
        host.W.ShowWeek(new IsoWeek(2027, 5));
        Pump();
        host.W.Upcoming[2].Focus();
        Pump();
        Key(Keys.Up);
        Assert.Equal(host.W.Upcoming[1], Focused());
        Key(Keys.Enter);
        Pump(10);
        Assert.Equal(new IsoWeek(2026, 49), host.W.Week);
        Assert.True(Focused() is NoteLine line && line.Note.Id == later.Id, "Note not focused after open");

        // Půlnoc: probíhající poznámka zůstane do svého konce, pak zmizí.
        host.Time.Advance(TimeSpan.FromDays(3));
        host.W.CheckClock();
        Pump();
        Assert.True(host.W.Upcoming.All(i => i.Note.Id != ongoing.Id), "Ended note still listed");
        Assert.True(host.W.Upcoming.Any(i => i.Note.Text == "Mimo přehled"), "Window did not move with today");
    }

    private static void SearchResults()
    {
        using var host = new Host();
        CalendarNote doctor = Seed(host, "Zubní LÉKAŘ 14:30", new DateOnly(2027, 2, 9), kind: NoteKind.Lekar);
        Seed(host, "Porada týmu", Wednesday);
        TextBox search = host.W.SearchBox;
        search.Focus();
        search.Text = "zubni lekar";
        Thread.Sleep(250);
        Pump(10);
        Assert.True(host.W.ResultsView.Visible && !host.W.DaysView.Visible, "Results not shown after typing pause");
        Assert.Equal(1, host.W.Results.Count);
        Assert.Equal("Nalezena 1 poznámka", host.Form.Controls.Find("SearchResultsTitle", true).Single().Text);

        search.Text = "neexistuje";
        host.W.RunSearch();
        Pump();
        Assert.Equal(0, host.W.Results.Count);
        Assert.Equal("Nic nenalezeno.", host.Form.Controls.Find("SearchResultsTitle", true).Single().Text);

        Key(Keys.Escape);
        Assert.Equal("", search.Text);
        Assert.True(!host.W.ResultsView.Visible && host.W.DaysView.Visible, "Esc did not return to week");

        search.Text = "LÉKAŘ";
        host.W.RunSearch();
        Pump();
        Key(Keys.Down);
        Assert.Equal(host.W.Results[0], Focused());
        Key(Keys.Up);
        Assert.Equal(search, Focused());
        Key(Keys.Enter);
        Pump(10);
        Assert.Equal(IsoWeek.Of(doctor.From), host.W.Week);
        Assert.Equal("", search.Text);
        Assert.True(!host.W.ResultsView.Visible, "Results still visible");
        Assert.True(Focused() is NoteLine line && line.Note.Id == doctor.Id, "Found note not focused");

        // Přepnutí týdne zavře výsledky.
        search.Text = "porada";
        host.W.RunSearch();
        Pump();
        host.W.ShowToday();
        Pump();
        Assert.True(!host.W.ResultsView.Visible && host.W.DaysView.Visible && search.Text == "", "Week change kept results");
    }

    private static void SearchCommitsDraft()
    {
        using var host = new Host();
        CalendarNote target = Seed(host, "Smyšlený cíl", new DateOnly(2027, 3, 3));
        host.W.OpenNew(Wednesday);
        host.Type("Rozepsaná poznámka");
        host.W.SearchBox.Text = "cil";
        host.W.RunSearch();
        Pump();
        Assert.True(host.W.OpenResult(target), "Open result failed");
        Pump();
        Assert.True(host.Notes.Any(n => n.Text == "Rozepsaná poznámka" && n.From == Wednesday), "Draft lost");
        Assert.Equal(IsoWeek.Of(target.From), host.W.Week);

        // Při chybě uložení výsledek týden nezmění a text zůstane otevřený.
        host.W.ShowWeek(IsoWeek.Of(Wednesday));
        host.W.OpenNew(Wednesday);
        host.Type("Druhý koncept");
        File.WriteAllText(host.W.Book.FilePath, "{ poškozeno");
        Assert.True(!host.W.OpenResult(target), "Result opened despite failed save");
        Assert.Equal(IsoWeek.Of(Wednesday), host.W.Week);
        Assert.Equal("Druhý koncept", host.Editor.TextField.Text);
        Key(Keys.Escape);
    }

    private static void Legend()
    {
        using var host = new Host();
        string name = host.W.Legend.AccessibleName!;
        foreach (NoteKind kind in Enum.GetValues<NoteKind>())
        {
            Assert.True(name.Contains(NoteRules.Label(kind)), $"Legend misses {kind}");
            Assert.True(name.Contains(KalendarPalette.Shape(kind)), $"Legend misses shape of {kind}");
        }
        Assert.True(host.W.Legend.Visible && host.W.Legend.Height > 20, "Legend not visible");
    }

    private static void Artwork()
    {
        ModuleIdentity identity = ModuleIdentity.For("Kalendar");
        Assert.Equal(ModuleMotif.DeskCalendar, identity.Motif);
        foreach (bool dark in new[] { true, false })
        foreach (float scale in new[] { 1f, 1.25f, 1.5f, 2f })
        foreach (ArtworkMode mode in Enum.GetValues<ArtworkMode>())
        {
            SizeF size = mode == ArtworkMode.Compact ? new SizeF(16 * scale, 16 * scale) : new SizeF(224 * scale, 144 * scale);
            Color back = ControlTokens.For(dark).Panel;
            int margin = 12;
            using var bitmap = new Bitmap((int)Math.Ceiling(size.Width) + 2 * margin, (int)Math.Ceiling(size.Height) + 2 * margin);
            using (Graphics g = Graphics.FromImage(bitmap))
            {
                g.Clear(back);
                ModuleArtworkDrawing.Draw(g, new RectangleF(margin, margin, size.Width, size.Height), identity.Motif,
                    identity.Ink(dark), identity.AccentFor(dark), mode);
            }
            int inside = 0, outside = 0, accentish = 0;
            Color accent = identity.AccentFor(dark);
            for (int y = 0; y < bitmap.Height; y++)
            for (int x = 0; x < bitmap.Width; x++)
            {
                Color c = bitmap.GetPixel(x, y);
                if (c.ToArgb() == back.ToArgb()) continue;
                bool within = x >= margin && y >= margin && x < margin + Math.Ceiling(size.Width) && y < margin + Math.Ceiling(size.Height);
                if (within) inside++; else outside++;
                if (Math.Abs(c.R - accent.R) + Math.Abs(c.G - accent.G) + Math.Abs(c.B - accent.B) < 90) accentish++;
            }
            string label = $"{mode} {(dark ? "dark" : "light")} {scale:0.##}x";
            Assert.Equal(0, outside, label + ": pixels outside bounds");
            Assert.True(inside > size.Width * size.Height * (mode == ArtworkMode.Compact ? .2 : .03), label + ": too few pixels " + inside);
            if (mode != ArtworkMode.Background) Assert.True(accentish > 0, label + ": highlighted day missing");
        }
    }

    // ---- snímky bloku 3 ---------------------------------------------------------------------

    private static void OverviewScreenshots(string directory)
    {
        Directory.CreateDirectory(directory);
        foreach (HubTheme theme in new[] { HubTheme.Dark, HubTheme.Light })
        {
            using var host = new Host(theme: theme);
            Seed(host, "Volno – hory", new DateOnly(2026, 11, 28), new DateOnly(2026, 12, 4), NoteKind.Volno);
            Seed(host, "Home office", new DateOnly(2026, 12, 3), kind: NoteKind.HomeOffice);
            Seed(host, "Zubní lékař 14:30", new DateOnly(2026, 12, 9), kind: NoteKind.Lekar);
            Seed(host, "Odevzdat smyšlený report týmu Alfa do pátku", new DateOnly(2026, 12, 11));
            Seed(host, "Vánoce u rodiny", new DateOnly(2026, 12, 23), new DateOnly(2026, 12, 27), NoteKind.Volno);
            Seed(host, "Lékárna", new DateOnly(2027, 1, 14));
            Pump(20);
            Capture(host.Form, Path.Combine(directory, $"overview-{theme}.png"));

            host.W.SearchBox.Text = "lekar";
            host.W.RunSearch();
            Pump(20);
            Capture(host.Form, Path.Combine(directory, $"search-{theme}.png"));
            host.W.SearchBox.Text = "";
            host.W.RunSearch();

            host.Form.ClientSize = new Size(784, 521);
            Pump(20);
            Capture(host.Form, Path.Combine(directory, $"narrow-{theme}.png"));
        }
        ArtworkSheet(Path.Combine(directory, "artwork.png"));
    }

    private static void ArtworkSheet(string path)
    {
        ModuleIdentity identity = ModuleIdentity.For("Kalendar");
        float[] scales = [1f, 1.25f, 1.5f, 2f];
        using var bitmap = new Bitmap(1320, 760);
        using Graphics g = Graphics.FromImage(bitmap);
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        for (int row = 0; row < 2; row++)
        {
            bool dark = row == 0;
            ControlTokens t = ControlTokens.For(dark);
            var band = new Rectangle(0, row * 380, bitmap.Width, 380);
            using (var fill = new SolidBrush(t.Panel)) g.FillRectangle(fill, band);
            float x = 16;
            ModuleArtworkDrawing.Draw(g, new RectangleF(x, band.Y + 16, 448, 288), identity.Motif, identity.Ink(dark), identity.AccentFor(dark), ArtworkMode.Hero);
            x += 464;
            using (var card = new SolidBrush(t.Raised)) g.FillRectangle(card, x, band.Y + 16, 448, 288);
            ModuleArtworkDrawing.Draw(g, new RectangleF(x, band.Y + 16, 448, 288), identity.Motif, identity.Ink(dark), identity.AccentFor(dark), ArtworkMode.Background);
            x += 464;
            foreach (float scale in scales)
            {
                float s = 16 * scale;
                ModuleArtworkDrawing.Draw(g, new RectangleF(x, band.Y + 16, s, s), identity.Motif, identity.Ink(dark), identity.AccentFor(dark), ArtworkMode.Compact);
                float big = 32 * scale;
                ModuleArtworkDrawing.Draw(g, new RectangleF(x, band.Y + 80, big, big), identity.Motif, identity.Ink(dark), identity.AccentFor(dark), ArtworkMode.Compact);
                x += 90;
            }
            using var text = new SolidBrush(t.Muted);
            using var font = new Font("Segoe UI", 10f);
            g.DrawString("Hero 448×288 · Background 448×288 · Compact 16/20/24/32 a 32/40/48/64 px", font, text, 16, band.Y + 320);
        }
        bitmap.Save(path, ImageFormat.Png);
    }
}
