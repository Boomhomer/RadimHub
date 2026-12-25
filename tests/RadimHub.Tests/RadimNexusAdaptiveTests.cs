using System.Diagnostics;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using RadimHub.Contracts;
using RadimHub.Core;
using RadimHub.Modules.Kalendar.Data;
using RadimHub.Modules.Kalendar.UI;
using RadimHub.Shell;
using RadimHub.Shell.UI;

/// <summary>
/// RH-066 / RN-03.1: adaptive home layout. The rules are checked as pure numbers, the rendered home at several logical
/// sizes and scales, and the real Shell window at the window sizes of the brief.
/// </summary>
internal static partial class RadimNexusTests
{
    private static void RegisterAdaptiveLogic(Action<string, Action> run)
    {
        run("RN-03.1: adaptive rules – tier, margins, columns, card limits and ultrawide cap", AdaptiveRules);
    }

    private static void RegisterAdaptive(Action<string, Action> run, string? screenshots)
    {
        run("UI RN-03.1: home grows with the area at 100–200 % without overlap, clipping or horizontal scrolling", AdaptiveHome);
        run("UI RN-03.1: a new day re-lays out the clock only when its lines need another size; a minute never does", AdaptiveClockDays);
        run("UI RN-03.1: maximized Shell keeps tabs and navigation and fills the area", AdaptiveShell);
        // The screenshots of the four layouts replace the single-layout set (RadimNexusLayoutsTests).
        _ = screenshots;
    }

    private static void AdaptiveRules()
    {
        void Expect(float width, float height, int count, Func<HomeLayout, bool> rule, string what)
        {
            HomeLayout layout = HubHome.LayoutFor(width, height, 17, count);
            Check(rule(layout), $"{what} at {width} × {height}, {count} modules: {layout}");
        }
        // Margins 3–5 % (4 %, bounded 24–112 px) and the block centered between them.
        foreach (float width in new[] { 824f, 1264, 1920, 2560, 3440, 3840 })
            Expect(width, 900, 4, l => l.Side == Math.Clamp(width * .04f, 24, 112) && l.Left >= l.Side - .5f &&
                Math.Abs(l.Left - (width - 17 - l.Left - l.Width)) <= 1, "Margins");
        // Tier grows with both dimensions: a wide but low window stays compact.
        Expect(1920, 500, 4, l => l.Tier == 0, "Low window must stay compact");
        Expect(824, 1200, 4, l => l.Tier == 0, "Narrow window must stay compact");
        Expect(1920, 911, 4, l => l.Tier == 1 && l.Extra == 0, "Maximized 1920 × 1080");
        Expect(1264, 731, 4, l => l.Tier is > 0 and < 1, "Default window is in between");
        Expect(824, 506, 4, l => l.Columns == 2, "Two pairs at minimum size");
        Expect(1920, 911, 4, l => l.Columns == 4 && l.CardWidth is >= 310 and <= 460, "Four horizontal cards");
        Expect(3840, 1951, 4, l => l.Extra == 1 && l.CardWidth == 460 && l.Width <= 1900, "4K width cap");
        // More modules: more columns on large areas, wrapping on small ones, never below the minimum card width.
        Expect(2560, 1271, 9, l => l.Columns is >= 4 and <= 8 && l.CardWidth >= 260, "Nine modules at 2560");
        Expect(1920, 911, 9, l => l.Columns >= 4 && l.CardWidth >= 260, "Nine modules at 1920");
        Expect(824, 506, 9, l => l.Columns == 2 && l.CardWidth >= 310, "Nine modules at the minimum");
        Expect(520, 600, 9, l => l.Columns == 1, "Nine modules on a narrow home");
        Expect(360, 600, 9, l => l.Columns == 1, "Nine modules on a very narrow home");
        foreach (HomeCardSize size in Enum.GetValues<HomeCardSize>())
        foreach (HomeCardStyle style in Enum.GetValues<HomeCardStyle>())
        {
            var settings = new ShellSettings { HomeLayout = HomeLayouts.ApplicationDock, Cards = new(style, size, 25, true) };
            Check(ShellSettingsStore.Parse(ShellSettingsStore.Serialize(settings)) == settings, "Card preferences lost");
        }
        // A single module does not become a poster.
        Expect(2560, 1271, 1, l => l.Columns == 1 && l.CardWidth <= 460 && l.Width >= 960, "Single module card");
    }

    private static (Form Window, HubHome Home) AdaptiveHome(TimeProvider time, int count = 4)
    {
        ModuleInfo[] modules =
        [
            new("Rozcestnik", "Pathfinder", "Pracovní odkazy a cesty.", "", "1.14.0", 1),
            new("ImageConverter", "Prism", "Konverze a úpravy obrázků.", "", "0.5.0", 1),
            new("XmlFeedExplorer", "Synapse", "XML feedy a produktová data.", "", "0.6.0", 1),
            new("Kalendar", "Calendar", "Poznámky a plánování.", "", "0.3.0", 1),
            .. Enumerable.Range(5, Math.Max(0, count - 4)).Select(index => new ModuleInfo("Future" + index, "Budoucí modul " + index,
                "Delší popis budoucího pracovního nástroje pro každodenní úkoly.", "", "1.0.0", 1))
        ];
        var window = new Form { FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, Location = new(0, 0) };
        var home = new HubHome(modules.Take(count), _ => { }, PlannedModules.All, time);
        home.ApplyPalette(ShellPalette.For(HubTheme.Dark));
        window.Controls.Add(home);
        return (window, home);
    }

    private static void AdaptiveHome()
    {
        using var context = new UiContext();
        var time = new FakeTime(DateTimeOffset.UnixEpoch, TimeSpan.FromHours(1));
        time.Local(2026, 12, 6, 21, 53);
        foreach (int count in new[] { 4, 9 })
        {
            var (window, home) = AdaptiveHome(time, count);
            using (window)
            {
                window.Show();
                foreach (HubTheme theme in new[] { HubTheme.Dark, HubTheme.Light })
                {
                    home.ApplyPalette(ShellPalette.For(theme));
                    Rectangle area = Screen.PrimaryScreen!.WorkingArea;
                    // Logical home areas of the brief's windows (header 56 px, status 34 px, a maximized window caption).
                    foreach (float scale in new[] { 1f, 1.25f, 1.5f, 2f })
                    foreach (var (width, height) in new[] { (824, 506), (1264, 551), (1904, 911), (2544, 1271), (3424, 1271), (520, 640) })
                    {
                        if (width * scale > area.Width || height * scale > area.Height) continue; // the test window cannot exceed WorkingArea
                        window.ClientSize = new((int)(width * scale), (int)(height * scale));
                        home.ScaleOverride = scale; home.AutoScrollPosition = Point.Empty; home.PerformLayout(); UiEvents();
                        string state = $"{theme} {count} {scale:P0} {width}×{height}";
                        HomeLayout layout = home.Adaptive;
                        Check(!home.HorizontalScroll.Visible, "Horizontal scrolling at " + state);
                        foreach (Control control in home.Controls.Cast<Control>().Where(control => control.Visible))
                            Check(control.Left >= 0 && control.Right <= home.ClientSize.Width, $"{control.Name} clipped at {state}");
                        Label[] headings = [.. home.Controls.OfType<Label>().Where(label => label.Visible)];
                        Check(headings.All(label => !label.Bounds.IntersectsWith(home.Clock.Bounds)), "Heading and clock overlap at " + state);
                        Check(home.Clock.Width >= home.Clock.ContentWidth && home.Clock.Height >= home.Clock.ContentHeight, "Clock clipped at " + state);
                        CheckClockTier(home, state);
                        Check(headings.All(label => TextRenderer.MeasureText(label.Text, label.Font).Width - 12 <= label.Width), "Heading text clipped at " + state);
                        Control[] cards = [.. home.Cards, .. home.PlannedCards];
                        foreach (Control card in cards)
                            Check(cards.Where(other => other != card).All(other => !other.Bounds.IntersectsWith(card.Bounds)), "Cards overlap at " + state);
                        int columns = home.Cards.Count(card => card.Top == home.Cards[0].Top);
                        Check(columns <= layout.Columns && columns >= 1 && (count != 4 || columns == (layout.Columns >= 4 ? 4 : layout.Columns >= 2 ? 2 : 1)), $"{columns} columns at {state}");
                        Check(home.Cards.All(card => card.Width <= Math.Ceiling(layout.CardWidth * scale) + 1), "Card above its maximum at " + state);
                        foreach (ModuleCard card in home.Cards)
                        {
                            RectangleF art = ModuleIllustration.Fit(new(0, 0, card.Width * .36f, card.Height - 12 * scale), 224f / 144);
                            Check(art.Height > 0 && Math.Abs(art.Width / art.Height - 224f / 144) < .01f,
                                "Artwork lost its ratio at " + state);
                            Check(card.Height >= card.HeightForWidth(card.Width) - 1, "Card text clipped at " + state);
                        }
                        home.ScrollControlIntoView(home.PlannedCards[^1]); UiEvents();
                        Check(home.ClientRectangle.Contains(home.PlannedCards[^1].Bounds), "Last placeholder not reachable at " + state);
                    }
                }
                home.ScaleOverride = null;
                window.Close();
            }
        }
    }

    private static void AdaptiveClockDays()
    {
        using var context = new UiContext();
        var time = new FakeTime(DateTimeOffset.UnixEpoch, TimeSpan.FromHours(1));
        time.Local(2026, 1, 1, 12, 0);
        var (window, home) = AdaptiveHome(time);
        using (window)
        {
            window.ClientSize = new(1904, 911); window.Show(); UiEvents();
            HubClock clock = home.Clock;
            int relayouts = 0;
            // Every day of a leap year: a minute never lays out; a new day only when the needed width changes.
            for (var day = new DateOnly(2028, 1, 1); day.Year == 2028; day = day.AddDays(1))
            {
                time.Local(day.Year, day.Month, day.Day, 12, 0); clock.UpdateFace(schedule: false);
                int before = home.Arrangements;
                time.Local(day.Year, day.Month, day.Day, 12, 1); clock.UpdateFace(schedule: false);
                Check(home.Arrangements == before, "A minute re-laid out the home on " + day);
                var size = new Size(clock.ContentWidth, clock.ContentHeight);
                time.Local(day.Year, day.Month, day.Day, 23, 59); clock.UpdateFace(schedule: false);
                before = home.Arrangements;
                DateOnly next = day.AddDays(1);
                time.Local(next.Year, next.Month, next.Day, 0, 0); clock.UpdateFace(schedule: false);
                // RN-03.1: the holiday line can change the height without changing the width.
                bool changed = new Size(clock.ContentWidth, clock.ContentHeight) != size;
                Check((home.Arrangements > before) == changed, $"Midnight to {next}: size {size}→{clock.ContentWidth}×{clock.ContentHeight}, layouts {before}→{home.Arrangements}");
                if (changed) relayouts++;
                Check(clock.Width >= clock.ContentWidth && home.Controls.OfType<Label>().All(label => !clock.Bounds.IntersectsWith(label.Bounds)),
                    "Clock clipped after midnight to " + next);
            }
            Console.WriteLine($"RN-03.1: {relayouts} day changes in 2028 needed a wider or narrower clock box");
            window.Close();
        }
    }

    private static void AdaptiveShell() => WithTabs(t =>
    {
        t.Form.WindowState = FormWindowState.Maximized; UiEvents();
        HomeLayout layout = t.Home.Adaptive;
        float scale = t.Form.DeviceDpi / 96f;
        Check(layout.Tier > 0 && t.Home.Clock.TimeSize > 64, $"Maximized Shell did not grow the home: {layout}");
        Check(t.Home.Cards.Count(card => card.Top == t.Home.Cards[0].Top) == Math.Min(4, layout.Columns == 3 ? 2 : layout.Columns), "Wrong column count when maximized");
        Check(!t.Home.HorizontalScroll.Visible, "Horizontal scrolling when maximized");
        t.Card("Rozcestnik"); t.Card("Kalendar");
        t.Form.ShowHome();
        Check(t.Order.SequenceEqual(["Rozcestnik", "Kalendar"]) && t.Header.HomeButton.Selected, "Tabs lost in the maximized Shell");
        t.Home.Cards.Single(card => card.Module.Id == "Rozcestnik").PerformClick();
        Check(t.Tab("Rozcestnik").Selected && t.Order.Length == 2, "Card did not activate the existing tab");
        Check(t.Close("Rozcestnik", "Kalendar"), "Tabs did not close");
        t.Form.WindowState = FormWindowState.Normal; t.Form.Size = t.Form.MinimumSize; UiEvents();
        Check(t.Home.Adaptive.Tier == 0 && t.Home.Columns == 2 && !t.Home.HorizontalScroll.Visible && Math.Abs(scale) > 0,
            "Minimum window lost the compact layout");
    });

    [DllImport("user32.dll")] private static extern bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);
}
