using System.Diagnostics;
using RadimHub.Contracts;
using RadimHub.Modules.Kalendar.Data;
using RadimHub.Modules.Kalendar.UI;

/// <summary>Závěrečné ověření: odezva s 5 000 poznámkami a dlouhé texty. Data jsou smyšlená.</summary>
internal static partial class UiTests
{
    private static void RegisterFinal(Action<string, Action> run, string? screenshots)
    {
        run("UI: 5 000 notes keep week change, search and saving responsive", ManyNotes);
        run("UI: 500-character texts stay on one line in days, overview and results", () => LongTexts(screenshots));
    }

    private static readonly string[] Words = ["porada", "lékař", "volno", "home office", "report", "školení", "servis", "nákup", "cesta", "oběd"];

    /// <summary>Zapíše kalendář přímo do souboru, aby příprava netrvala 5 000 uložení.</summary>
    private static void WriteCalendar(TempFolder temp, int count)
    {
        var random = new Random(49);
        DateOnly first = new(2026, 1, 1);
        var notes = new List<CalendarNote>(count);
        for (int i = 0; i < count; i++)
        {
            DateOnly from = first.AddDays(random.Next(0, 730));
            int length = random.Next(10) == 0 ? random.Next(1, 10) : 0;
            string text = $"{Words[random.Next(Words.Length)]} {i} smyšlená poznámka";
            notes.Add(new CalendarNote(Guid.NewGuid(), i + 1, text, from, from.AddDays(length), (NoteKind)random.Next(4)));
        }
        File.WriteAllBytes(Path.Combine(temp.Root, CalendarStore.FileName), CalendarDocument.Create(notes, count + 1).ToJson());
    }

    private static double Measure(Action action)
    {
        var watch = Stopwatch.StartNew();
        action();
        Pump(1);
        return watch.Elapsed.TotalMilliseconds;
    }

    private static void ManyNotes()
    {
        var temp = new TempFolder();
        WriteCalendar(temp, 5000);
        var open = Stopwatch.StartNew();
        using var host = new Host(temp);
        double opened = open.Elapsed.TotalMilliseconds;
        Assert.Equal(5000, host.Notes.Count);

        var weeks = new List<double>();
        for (int i = 0; i < 12; i++) weeks.Add(Measure(() => host.W.ShowWeek(host.W.Week.Next)));
        for (int i = 0; i < 12; i++) weeks.Add(Measure(() => host.W.ShowWeek(host.W.Week.Previous)));
        double month = Measure(() => { host.W.MonthView.Focus(); Key(Keys.PageDown); });

        host.W.SearchBox.Text = "lekar";
        double search = Measure(host.W.RunSearch);
        Assert.True(host.W.Results.Count == 200, "Results not capped at 200");
        Assert.True(host.Form.Controls.Find("SearchResultsTitle", true).Single().Text.Contains("zobrazeno prvních 200"), "Cap not explained");
        host.W.SearchBox.Text = "";
        host.W.RunSearch();

        host.W.ShowToday();
        double save = Measure(() =>
        {
            host.W.OpenNew(Wednesday);
            host.Type("Nová smyšlená poznámka");
            Key(Keys.Enter);
        });
        Assert.Equal(5001, host.W.Book.Document.Notes.Length);
        Key(Keys.Escape);

        weeks.Sort();
        double median = weeks[weeks.Count / 2], worst = weeks[^1];
        Console.WriteLine($"  5 000 notes: open {opened:0} ms, week median {median:0} ms / max {worst:0} ms, " +
            $"month {month:0} ms, search {search:0} ms, save {save:0} ms");
        Assert.True(median < 150 && worst < 400, $"Week change too slow: {median:0}/{worst:0} ms");
        Assert.True(search < 1000, $"Search too slow: {search:0} ms");
        Assert.True(save < 1000, $"Save too slow: {save:0} ms");
        Assert.True(month < 300, $"Month change too slow: {month:0} ms");
    }

    private static void LongTexts(string? screenshots)
    {
        string longText = string.Concat(Enumerable.Repeat("Velmi dlouhá smyšlená poznámka bez konce ", 13))[..500].TrimEnd();
        if (longText.Length < 500) longText = longText.PadRight(500, 'x');
        foreach (HubTheme theme in new[] { HubTheme.Dark, HubTheme.Light })
        {
            using var host = new Host(theme: theme);
            Seed(host, longText, Wednesday, kind: NoteKind.Volno);
            Seed(host, "Krátká", Wednesday);
            Seed(host, longText, new DateOnly(2026, 12, 3), new DateOnly(2026, 12, 20), NoteKind.Lekar);
            NoteLine[] lines = host.Row(Wednesday).Lines.ToArray();
            Assert.Equal(lines[1].Height, lines[0].Height, "Long note is taller than a short note");
            Assert.True(lines[0].Right <= host.Row(Wednesday).ClientSize.Width, "Long note overflows the day");
            Assert.True(host.W.Upcoming.All(i => i.Height == host.W.Upcoming[0].Height), "Overview item grew with text");
            Assert.True(host.W.Upcoming.All(i => i.Right <= i.Parent!.ClientSize.Width), "Overview item overflows the sidebar");
            if (screenshots != null)
            {
                string directory = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(screenshots))!, "final");
                Directory.CreateDirectory(directory);
                Capture(host.Form, Path.Combine(directory, $"long-{theme}.png"));
                host.W.SearchBox.Text = "konce";
                host.W.RunSearch();
                Pump(10);
                Assert.True(host.W.Results.All(i => i.Right <= host.W.ResultsView.ClientSize.Width), "Result overflows");
                Capture(host.Form, Path.Combine(directory, $"long-search-{theme}.png"));
                host.W.SearchBox.Text = "";
                host.W.RunSearch();
                host.Form.ClientSize = new Size(784, 521);
                host.W.OpenEdit(lines[0].Note.Id, Wednesday);
                Pump(20);
                Capture(host.Form, Path.Combine(directory, $"long-edit-narrow-{theme}.png"));
                Key(Keys.Escape);
            }
        }
    }
}
