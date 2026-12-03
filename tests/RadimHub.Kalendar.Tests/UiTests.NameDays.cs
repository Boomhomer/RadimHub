using RadimHub.Contracts;
using RadimHub.Modules.Kalendar.Data;
using RadimHub.Modules.Kalendar.UI;

/// <summary>Etapa K-A, blok 1: jmeniny v záhlaví dne, v tooltipu malého měsíce a v sidebaru.</summary>
internal static partial class UiTests
{
    private static void RegisterNameDays(Action<string, Action> run, string? screenshots)
    {
        run("UI K-A: day header shows name day under the date, holiday stays first", NameDayHeader);
        run("UI K-A: long holiday and names fit the header in the minimal window", NameDayLongTexts);
        run("UI K-A: mini month tooltip and accessible name carry holiday and name day", NameDayTooltip);
        run("UI K-A: sidebar line 'Dnes má svátek' follows midnight and hides on days without a name", NameDaySidebar);
        if (screenshots != null)
            run("UI K-A: name day screenshots in both themes", () =>
                NameDayScreenshots(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(screenshots))!, "ka-block1")));
    }

    private static void NameDayHeader()
    {
        using var host = new Host();
        DayRow wednesday = host.Row(Wednesday);
        Assert.Equal("Blanka", wednesday.NameDay);
        Assert.True(wednesday.AccessibleName!.Contains("jmeniny Blanka"), "Name day missing in accessible name: " + wednesday.AccessibleName);

        // 28. 9. 2026 (pondělí): státní svátek i jmeniny.
        host.W.ShowWeek(IsoWeek.Of(new DateOnly(2026, 9, 28)));
        Pump();
        DayRow both = host.Row(new DateOnly(2026, 9, 28));
        Assert.Equal("Den české státnosti", both.Holiday);
        Assert.Equal("Václav", both.NameDay);
        Assert.True(both.AccessibleName!.Contains("Den české státnosti, jmeniny Václav"), "Holiday must precede name day: " + both.AccessibleName);
        Assert.True(both.Height >= both.HeaderContentBottom(both.HeaderWidth), "Header text clipped");

        // 25. 12.: svátek bez jména. Jméno se nevymýšlí.
        host.W.ShowWeek(IsoWeek.Of(new DateOnly(2026, 12, 25)));
        Pump();
        DayRow christmas = host.Row(new DateOnly(2026, 12, 25));
        Assert.True(christmas.Holiday != null && christmas.NameDay == null, "25. 12. must have holiday and no name");
        Assert.True(!christmas.AccessibleName!.Contains("jmeniny"), "No name day expected on 25. 12.");
        Assert.Equal("Adam a Eva", host.Row(new DateOnly(2026, 12, 24)).NameDay);
    }

    private static void NameDayLongTexts()
    {
        using var host = new Host(size: new Size(800 - 16, 560 - 39)); // minimální okno Shellu bez rámečku
        // 5. 7. 2026 je neděle (nižší řádek) s nejdelším názvem svátku; 10. 7. a 27. 10. mají dvě jména.
        foreach (DateOnly day in new[] { new DateOnly(2026, 7, 5), new DateOnly(2026, 7, 10), new DateOnly(2026, 10, 27), new DateOnly(2027, 7, 5) })
        {
            host.W.ShowWeek(IsoWeek.Of(day));
            Pump();
            DayRow row = host.Row(day);
            Assert.True(row.HeaderWidth == row.LogicalToDeviceUnits(128), "Narrow header expected in the minimal window");
            int bottom = row.HeaderContentBottom(row.HeaderWidth);
            Assert.True(row.Height >= bottom, $"{day}: header text {bottom} px does not fit row {row.Height} px");
        }
        Assert.True(host.Row(new DateOnly(2027, 7, 5)).NameDay == null, "5. 7. has only the holiday");
        host.W.ShowWeek(IsoWeek.Of(new DateOnly(2026, 7, 10)));
        Pump();
        Assert.Equal("Libuše a Amálie", host.Row(new DateOnly(2026, 7, 10)).NameDay);
        // Běžný všední den s jedním jménem se také vejde.
        DayRow plain = host.Row(new DateOnly(2026, 7, 8));
        Assert.True(plain.Height >= plain.HeaderContentBottom(plain.HeaderWidth), "Plain day header clipped");
    }

    private static void NameDayTooltip()
    {
        using var host = new Host();
        MiniMonth month = host.W.MonthView;
        Seed(host, "Smyšlená schůzka", new DateOnly(2026, 12, 24));
        foreach ((DateOnly day, string[] expected, string[] absent) in new[]
        {
            (new DateOnly(2026, 12, 24), new[] { "Čtvrtek 24. prosince 2026", "Štědrý den", "Jmeniny: Adam a Eva", "Má poznámky" }, Array.Empty<string>()),
            (new DateOnly(2026, 12, 25), new[] { "1. svátek vánoční" }, new[] { "Jmeniny", "Má poznámky" }),
            (new DateOnly(2026, 12, 2), new[] { "Jmeniny: Blanka" }, new[] { "Má poznámky" }),
        })
        {
            Rectangle cell = month.CellBounds(day.DayNumber - month.GridStart.DayNumber);
            nint position = ((cell.Y + cell.Height / 2) << 16) | ((cell.X + cell.Width / 2) & 0xFFFF);
            // WM_MOUSEMOVE se zpracuje synchronně. Bez Pump: skutečný kurzor není nad oknem,
            // takže následné WM_MOUSELEAVE by stav pod myší hned zrušilo.
            SendMessage(month.Handle, 0x0200, 0, position);
            Assert.Equal(day, month.HoverDay);
            string tip = host.W.Tips.GetToolTip(month) ?? "";
            foreach (string part in expected) Assert.True(tip.Contains(part), $"{day}: tooltip lacks '{part}': {tip}");
            foreach (string part in absent) Assert.True(!tip.Contains(part), $"{day}: tooltip must not contain '{part}': {tip}");
        }
        // Odchod myši tooltip zruší.
        SendMessage(month.Handle, 0x02A3, 0, 0); // WM_MOUSELEAVE
        Pump();
        Assert.True(month.HoverDay == null && string.IsNullOrEmpty(host.W.Tips.GetToolTip(month)), "Tooltip must clear when the mouse leaves");

        // Vybraný den pro čtečku: svátek, jmeniny a poznámky.
        month.Focus();
        Pump();
        Key(Keys.Right); Key(Keys.Right); Key(Keys.Right); // 2. 12. -> 5. 12.
        Assert.True(month.AccessibleName!.Contains("vybraný den 5. prosince 2026, jmeniny Jitka"), month.AccessibleName);
        Key(Keys.Down); Key(Keys.Down); Key(Keys.Right); Key(Keys.Right); Key(Keys.Right); Key(Keys.Right); Key(Keys.Right); // 24. 12.
        Assert.True(month.AccessibleName!.Contains("Štědrý den, jmeniny Adam a Eva, má poznámky"), month.AccessibleName);
    }

    private static void NameDaySidebar()
    {
        using var host = new Host(now: new DateTimeOffset(2026, 12, 24, 23, 59, 50, TimeSpan.Zero));
        Label line = host.W.TodayNameDay;
        Assert.True(line.Visible && line.Text == "Dnes má svátek Adam a Eva", "Sidebar line: " + line.Text);
        Assert.True(line.Height >= line.Font.Height && line.Right <= line.Parent!.ClientSize.Width, "Sidebar line must fit the sidebar");

        // Půlnoc: 25. 12. nemá jméno, řádek zmizí; další půlnoc ukáže Štěpána.
        host.Time.Advance(TimeSpan.FromSeconds(20));
        host.W.CheckClock();
        Pump();
        Assert.True(!line.Visible, "Line must hide on a day without a name");
        host.Time.Advance(TimeSpan.FromDays(1));
        host.W.CheckClock();
        Pump();
        Assert.True(line.Visible && line.Text == "Dnes má svátek Štěpán", "Line after second midnight: " + line.Text);
        // Změna týdne řádek nemění; patří dnešku, ne zobrazenému týdnu.
        host.W.ShowWeek(new IsoWeek(2027, 10));
        Pump();
        Assert.Equal("Dnes má svátek Štěpán", line.Text);
    }

    private static void NameDayScreenshots(string directory)
    {
        Directory.CreateDirectory(directory);
        foreach (HubTheme theme in new[] { HubTheme.Dark, HubTheme.Light })
        {
            // Týden 27/28: neděle 5. 7. má nejdelší název svátku, pátek 10. 7. dvě jména.
            using var host = new Host(theme: theme, now: new DateTimeOffset(2026, 7, 10, 9, 0, 0, TimeSpan.Zero));
            Seed(host, "Volno – smyšlená chata", new DateOnly(2026, 7, 3), new DateOnly(2026, 7, 6), NoteKind.Volno);
            Seed(host, "Porada týmu Alfa", new DateOnly(2026, 6, 29));
            Seed(host, "Smyšlená oslava", new DateOnly(2026, 7, 5));
            host.W.ShowWeek(IsoWeek.Of(new DateOnly(2026, 7, 5)));
            Pump(20);
            Capture(host.Form, Path.Combine(directory, $"week-holidays-{theme}.png"));

            host.W.ShowWeek(IsoWeek.Of(new DateOnly(2026, 9, 28)));
            Pump(20);
            Capture(host.Form, Path.Combine(directory, $"week-statehood-{theme}.png"));

            host.Form.ClientSize = new Size(784, 521);
            host.W.ShowWeek(IsoWeek.Of(new DateOnly(2026, 7, 5)));
            host.W.DaysView.AutoScrollPosition = new Point(0, 10_000);
            Pump(20);
            Capture(host.Form, Path.Combine(directory, $"narrow-{theme}.png"));
        }
    }
}
