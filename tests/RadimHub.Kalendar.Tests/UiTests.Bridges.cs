using RadimHub.Contracts;
using RadimHub.Modules.Kalendar.Data;
using RadimHub.Modules.Kalendar.UI;

/// <summary>Etapa K-A, blok 2: mosty v týdnu a v malém měsíci, čísla týdnů v malém měsíci.</summary>
internal static partial class UiTests
{
    private static readonly DateOnly Bridge = new(2026, 11, 16); // pondělí před 17. 11. (úterý)

    private static void RegisterBridges(Action<string, Action> run, string? screenshots)
    {
        run("UI K-A: bridge day has a label, header tooltip and accessible name, also when it is today", BridgeInWeek);
        run("UI K-A: bridge mark in the mini month avoids today ring, note dot and week band", BridgeInMiniMonth);
        run("UI K-A: week numbers in the mini month open the week by click, Enter and arrows", WeekNumbers);
        run("UI K-A: week column and day cells fit the narrowest sidebar", WeekColumnFits);
        if (screenshots != null)
            run("UI K-A: bridge and week number screenshots in both themes", () =>
                BridgeScreenshots(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(screenshots))!, "ka-block2")));
    }

    private static void Hover(Control control, Point point)
    {
        // Bez Pump: skutečný kurzor není nad oknem a WM_MOUSELEAVE by stav pod myší hned zrušilo.
        SendMessage(control.Handle, 0x0200, 0, (point.Y << 16) | (point.X & 0xFFFF));
    }

    private static void BridgeInWeek()
    {
        // Dnešek je zároveň mostem: zvýraznění dneška i štítek mostu musí být vidět současně.
        using var host = new Host(now: new DateTimeOffset(2026, 11, 16, 9, 0, 0, TimeSpan.Zero));
        Seed(host, "Smyšlená schůzka", Bridge);
        DayRow row = host.Row(Bridge);
        Assert.True(row.IsBridge && row.IsToday, "16. 11. 2026 must be a bridge and today");
        Assert.True(host.W.Rows.Count(r => r.IsBridge) == 1, "Only one bridge in week 47");
        Assert.True(!host.Row(new DateOnly(2026, 11, 17)).IsBridge, "Holiday is not a bridge");
        Assert.True(row.AccessibleName!.Contains("dnes, most – vhodný den na volno, jmeniny Otmar"), row.AccessibleName);
        Assert.True(row.Height >= row.HeaderContentBottom(row.HeaderWidth), "Bridge label clipped");

        Hover(row, new Point(row.LogicalToDeviceUnits(30), row.LogicalToDeviceUnits(20)));
        Assert.Equal(DayInfo.BridgeTip, host.W.Tips.GetToolTip(row));
        Hover(row, new Point(row.Width - row.LogicalToDeviceUnits(40), row.LogicalToDeviceUnits(20)));
        Assert.True(string.IsNullOrEmpty(host.W.Tips.GetToolTip(row)), "Bridge tooltip only over the day header");
        DayRow tuesday = host.Row(new DateOnly(2026, 11, 17));
        Hover(tuesday, new Point(tuesday.LogicalToDeviceUnits(30), tuesday.LogicalToDeviceUnits(20)));
        Assert.True(string.IsNullOrEmpty(host.W.Tips.GetToolTip(tuesday)), "No bridge tooltip on other days");

        // V minimálním okně se štítek vejde do úzkého záhlaví.
        host.Form.ClientSize = new Size(800 - 16, 560 - 39);
        Pump();
        Assert.True(row.HeaderWidth == row.LogicalToDeviceUnits(128) && row.Height >= row.HeaderContentBottom(row.HeaderWidth), "Narrow header");
    }

    private static void BridgeInMiniMonth()
    {
        using var host = new Host(now: new DateTimeOffset(2026, 11, 16, 9, 0, 0, TimeSpan.Zero));
        Seed(host, "Smyšlená schůzka", Bridge);
        MiniMonth month = host.W.MonthView;
        Assert.Equal(new DateOnly(2026, 11, 1), month.Month);
        int index = Bridge.DayNumber - month.GridStart.DayNumber;
        foreach (int width in new[] { month.Width, month.Width - month.LogicalToDeviceUnits(17) }) // se svislým posuvníkem
        {
            month.Width = width;
            Rectangle cell = month.CellBounds(index);
            int size = Math.Min(cell.Width, cell.Height) - month.LogicalToDeviceUnits(3);
            var center = new PointF(cell.X + cell.Width / 2f, cell.Y + cell.Height / 2f - month.LogicalToDeviceUnits(1));
            float ring = size / 2f + month.LogicalToDeviceUnits(1); // kroužek dneška včetně tloušťky čáry
            int dot = month.LogicalToDeviceUnits(4);
            var dotBox = new Rectangle(cell.X + (cell.Width - dot) / 2, cell.Bottom - dot - month.LogicalToDeviceUnits(1), dot, dot);
            Point[] mark = month.BridgeMark(cell);
            foreach (Point p in mark)
            {
                Assert.True(cell.Contains(p), $"Mark outside cell at width {width}");
                float distance = MathF.Sqrt(MathF.Pow(p.X - center.X, 2) + MathF.Pow(p.Y - center.Y, 2));
                Assert.True(distance > ring, $"Mark point {p} touches today ring ({distance:0.0} <= {ring:0.0}) at width {width}");
                Assert.True(!dotBox.Contains(p), "Mark touches note dot");
            }
            // Šikmá hrana trojúhelníku: i její střed leží mimo kroužek.
            var middle = new PointF((mark[0].X + mark[2].X) / 2f, (mark[0].Y + mark[2].Y) / 2f);
            Assert.True(MathF.Sqrt(MathF.Pow(middle.X - center.X, 2) + MathF.Pow(middle.Y - center.Y, 2)) > ring, "Mark edge touches today ring");
            // Pruh zobrazeného týdne začíná pod horním okrajem buňky; značka mostu nad ním zůstává vidět.
            Assert.True(mark.Min(p => p.Y) < cell.Y + month.LogicalToDeviceUnits(2) + 1, "Mark must start above the week band");
        }

        // Tooltip a název pro čtečku.
        Rectangle bridgeCell = month.CellBounds(index);
        Hover(month, new Point(bridgeCell.X + bridgeCell.Width / 2, bridgeCell.Y + bridgeCell.Height / 2));
        string tip = host.W.Tips.GetToolTip(month) ?? "";
        Assert.True(tip.Contains("Pondělí 16. listopadu 2026") && tip.Contains(DayInfo.BridgeTip) && tip.Contains("Jmeniny: Otmar") && tip.Contains("Má poznámky"), tip);
        Assert.True(month.AccessibleName!.Contains("vybraný den 16. listopadu 2026, most – vhodný den na volno"), month.AccessibleName);
    }

    private static void WeekNumbers()
    {
        using var host = new Host();
        MiniMonth month = host.W.MonthView;
        Assert.Equal(new DateOnly(2026, 12, 1), month.Month);

        // Klik na číslo týdne 51 (třetí řádek prosince) otevře týden a ponechá prosinec.
        Rectangle w51 = month.WeekBounds(2);
        Hover(month, new Point(w51.X + w51.Width / 2, w51.Y + w51.Height / 2));
        Assert.Equal(new IsoWeek(2026, 51), month.HoverWeek);
        Assert.True((host.W.Tips.GetToolTip(month) ?? "").Contains("Týden 51: 14. 12. – 20. 12. 2026"), host.W.Tips.GetToolTip(month) ?? "");
        Click(month, new Point(w51.X + w51.Width / 2, w51.Y + w51.Height / 2));
        Assert.Equal(new IsoWeek(2026, 51), host.W.Week);
        Assert.Equal(new DateOnly(2026, 12, 1), month.Month);
        Assert.True(month.WeekSelected && month.Focused, "Week number selected and focused after click");
        Assert.True(month.AccessibleName!.Contains("vybraný týden 51, 14. 12. – 20. 12. 2026"), month.AccessibleName);

        // Klávesnice: šipka vpravo na pondělí, vlevo zpět na číslo, dolů o týden, Enter otevře týden.
        Key(Keys.Right);
        Assert.True(!month.WeekSelected && month.SelectedDay == new DateOnly(2026, 12, 14), "Right moves to Monday");
        Key(Keys.Left);
        Assert.True(month.WeekSelected, "Left from Monday selects the week number");
        Key(Keys.Left);
        Assert.True(month.WeekSelected && month.SelectedDay == new DateOnly(2026, 12, 14), "Left in the week column stays");
        Key(Keys.Down);
        Assert.True(month.WeekSelected && month.SelectedDay == new DateOnly(2026, 12, 21), "Down moves to next week number");
        Key(Keys.Enter);
        Assert.Equal(new IsoWeek(2026, 52), host.W.Week);
        Key(Keys.Down);
        Key(Keys.Enter);
        // Týden 53 přes přelom roku: měsíc se řídí čtvrtkem 31. 12., zůstává prosinec.
        Assert.Equal(new IsoWeek(2026, 53), host.W.Week);
        Assert.Equal(new DateOnly(2026, 12, 1), month.Month);
        // Šipka vlevo z jiného dne než pondělí posouvá den jako dřív.
        Key(Keys.Right); Key(Keys.Right);
        Assert.True(!month.WeekSelected && month.SelectedDay == new DateOnly(2026, 12, 29), "Right from week column, then next day");
        Key(Keys.Left);
        Assert.Equal(new DateOnly(2026, 12, 28), month.SelectedDay);

        // Leden 2027 začíná týdnem 53 roku 2026.
        Key(Keys.PageDown);
        Assert.Equal(new DateOnly(2027, 1, 1), month.Month);
        Rectangle first = month.WeekBounds(0);
        Hover(month, new Point(first.X + first.Width / 2, first.Y + first.Height / 2));
        Assert.Equal(new IsoWeek(2026, 53), month.HoverWeek);
    }

    private static void WeekColumnFits()
    {
        using var host = new Host(size: new Size(800 - 16, 560 - 39));
        MiniMonth month = host.W.MonthView;
        using var small = new Font("Segoe UI", 8.5f);
        using var font = new Font("Segoe UI", 10.5f, FontStyle.Bold); // dnešek je tučně
        foreach (int width in new[] { month.Width, month.Width - month.LogicalToDeviceUnits(17) })
        {
            month.Width = width;
            // Šířka samotných znaků (bez vnitřního okraje TextRendereru) a rezerva 2 px.
            const TextFormatFlags glyphs = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;
            int spare = month.LogicalToDeviceUnits(2);
            Assert.True(TextRenderer.MeasureText("53", small, Size.Empty, glyphs).Width + spare <= month.WeekColumnWidth, "Week number does not fit the column");
            Rectangle cell = month.CellBounds(0);
            int digits = TextRenderer.MeasureText("30", font, Size.Empty, glyphs).Width;
            Assert.True(digits + spare <= cell.Width, $"Day number {digits} px does not fit the cell {cell.Width} px at width {width}");
            int ring = Math.Min(cell.Width, cell.Height) - month.LogicalToDeviceUnits(3) - 2;
            Assert.True(digits <= ring, $"Today ring {ring} px narrower than the number {digits} px at width {width}");
            Assert.True(month.CellBounds(6).Right <= month.Width + 1, "Last column outside the control");
        }
    }

    private static void BridgeScreenshots(string directory)
    {
        Directory.CreateDirectory(directory);
        foreach (HubTheme theme in new[] { HubTheme.Dark, HubTheme.Light })
        {
            using var host = new Host(theme: theme, now: new DateTimeOffset(2026, 11, 16, 9, 0, 0, TimeSpan.Zero));
            Seed(host, "Volno – most", Bridge, kind: NoteKind.Volno);
            Seed(host, "Smyšlená porada", new DateOnly(2026, 11, 19));
            Pump(20);
            Capture(host.Form, Path.Combine(directory, $"week47-today-bridge-{theme}.png"));

            host.W.MonthView.Focus();
            host.W.MonthView.SelectWeek(new IsoWeek(2026, 48));
            Pump(20);
            Capture(host.Form, Path.Combine(directory, $"week-number-focus-{theme}.png"));

            host.Form.ClientSize = new Size(784, 521);
            host.W.ShowWeek(IsoWeek.Of(new DateOnly(2025, 5, 9)));
            Pump(20);
            Capture(host.Form, Path.Combine(directory, $"narrow-may2025-{theme}.png"));
        }
    }
}
