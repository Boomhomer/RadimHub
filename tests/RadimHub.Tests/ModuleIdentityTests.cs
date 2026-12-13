using System.Reflection;
using RadimHub.Contracts;
using RadimHub.Shell.UI;

internal static class ModuleIdentityTests
{
    public static void Register(Action<string, Action> run, string? screenshots)
    {
        run("UI: known module visual profiles and unknown fallback are independent", Profiles);
        run("UI: card text, CTA and primary buttons retain readable contrast", () => Contrast(screenshots));
        run("UI: each card highlights its artwork and exposes a keyboard focus ring", Interaction);
        run("UI: two module cards keep the grid column width on a wide window and stack when narrow", TwoCards);
    }
    private static void Check(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    private static ModuleInfo Module(string id) => new(id, id, "Krátký popis pracovního nástroje.", "ignored", "1.0.0", ModuleApi.Version);
    private static ModuleCard Card(string id, HubTheme theme) => new(Module(id))
    { Size = new Size(420, 360), Palette = ShellPalette.For(theme), BackColor = ShellPalette.For(theme).Canvas };
    private static Bitmap Render(Control control)
    {
        var bitmap = new Bitmap(control.Width, control.Height);
        control.DrawToBitmap(bitmap, control.ClientRectangle);
        return bitmap;
    }
    private static void Mouse(ModuleCard card, string eventName) => typeof(HubButton)
        .GetMethod(eventName, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(card, [EventArgs.Empty]);
    private static void Profiles()
    {
        using var links = Card("Rozcestnik", HubTheme.Dark);
        using var image = Card("ImageConverter", HubTheme.Dark);
        using var unknown = Card("FutureModule", HubTheme.Dark);
        // Keep a live top-level parent: previous shutdown scenarios may have
        // destroyed WinForms' thread parking window for unparented controls.
        using var window = new Form { ClientSize = new Size(450, 400) };
        window.Controls.Add(unknown); window.Show();
        Check(links.VisualProfile.Artwork == ModuleArtwork.Compass && links.VisualProfile.Icon == HubIcon.Links, "Wrong link profile");
        Check(image.VisualProfile.Artwork == ModuleArtwork.ImageLayers && image.VisualProfile.Icon == HubIcon.Image, "Wrong image profile");
        Check(links.VisualProfile.Accent == Color.FromArgb(33, 183, 170), "Teal accent changed");
        Check(image.VisualProfile.Accent == Color.FromArgb(139, 140, 248), "Violet accent changed");
        Check(unknown.VisualProfile.Artwork == ModuleArtwork.Workspace && unknown.VisualProfile.Icon == HubIcon.Hub, "Unknown module has no fallback");
        using var calendar = Card("Kalendar", HubTheme.Dark);
        Check(calendar.VisualProfile.Artwork == ModuleArtwork.DeskCalendar && calendar.VisualProfile.Accent == Color.FromArgb(238, 106, 200), "Wrong calendar profile");
        Check(new[] { links.VisualProfile.Accent, image.VisualProfile.Accent, calendar.VisualProfile.Accent, unknown.VisualProfile.Accent }.Distinct().Count() == 4, "Profiles lost identity");
        foreach (HubTheme theme in Enum.GetValues<HubTheme>())
        {
            unknown.Palette = ShellPalette.For(theme); unknown.BackColor = unknown.Palette.Canvas;
            using Bitmap bitmap = Render(unknown);
            Check(bitmap.GetPixel(12, 180).ToArgb() != unknown.BackColor.ToArgb(), "Fallback did not render");
            Check(unknown.AccessibleName == "Otevřít FutureModule", "Unknown module lost accessibility");
        }
        window.Close();
    }
    private static void Contrast(string? screenshots)
    {
        using var window = new Form { ClientSize = new Size(450, 400) }; window.Show();
        // Collect every low-contrast case so one module's failure does not hide the others.
        var failures = new List<string>();
        foreach (HubTheme theme in Enum.GetValues<HubTheme>())
        {
            ShellPalette palette = ShellPalette.For(theme);
            Check(Ratio(palette.PrimaryText, palette.Accent) >= 4.5, "Primary button text lacks contrast");
            foreach (string id in new[] { "Rozcestnik", "ImageConverter", "Kalendar", "FutureModule" })
            {
                using var card = Card(id, theme);
                window.Controls.Add(card);
                foreach (string state in new[] { "normal", "hover", "pressed" })
                {
                    Mouse(card, state == "normal" ? "OnMouseLeave" : "OnMouseEnter");
                    if (state == "pressed")
                        typeof(HubButton).GetMethod("OnKeyDown", BindingFlags.Instance | BindingFlags.NonPublic)!
                            .Invoke(card, [new KeyEventArgs(Keys.Space)]);
                    using Bitmap bitmap = Render(card);
                    if (screenshots is not null && id == "Rozcestnik")
                    {
                        Directory.CreateDirectory(screenshots);
                        bitmap.Save(Path.Combine(screenshots, $"rozcestnik-card-{theme}-{state}.png"));
                    }
                    foreach (var (text, y) in new[] { (palette.Text, 180), (palette.Muted, 180), (card.VisualProfile.Ink(palette), card.Height - 36) })
                    {
                        Color background = bitmap.GetPixel(12, y);
                        double ratio = Ratio(text, background);
                        if (id == "Rozcestnik" && theme == HubTheme.Light && text == card.VisualProfile.Ink(palette))
                            Console.WriteLine($"Rozcestník Light {state}: {ratio:G17}:1 ({text.ToArgb():X8} on {background.ToArgb():X8})");
                        if (ratio < 4.5) failures.Add($"{id}, {theme}, {state}, {ratio:G17}");
                    }
                }
                window.Controls.Remove(card);
            }
        }
        window.Close();
        Check(failures.Count == 0, "Low text/CTA contrast: " + string.Join("; ", failures.Distinct()));
    }
    internal static double Ratio(Color first, Color second)
    {
        double Light(Color color)
        {
            double Channel(byte value) { double n = value / 255d; return n <= .04045 ? n / 12.92 : Math.Pow((n + .055) / 1.055, 2.4); }
            return .2126 * Channel(color.R) + .7152 * Channel(color.G) + .0722 * Channel(color.B);
        }
        double a = Light(first), b = Light(second);
        return (Math.Max(a, b) + .05) / (Math.Min(a, b) + .05);
    }
    private static void Interaction()
    {
        using var window = new Form { ClientSize = new Size(500, 430) };
        var other = new Button { Text = "Other", Bounds = new Rectangle(0, 390, 80, 30) };
        window.Controls.Add(other);
        foreach (HubTheme theme in Enum.GetValues<HubTheme>())
        foreach (string id in new[] { "Rozcestnik", "ImageConverter", "Kalendar", "FutureModule" })
        {
            using var card = Card(id, theme); window.Controls.Add(card); window.Show(); other.Focus();
            Mouse(card, "OnMouseLeave"); using Bitmap normal = Render(card);
            Mouse(card, "OnMouseEnter"); using Bitmap hover = Render(card);
            Check(normal.GetPixel(12, 180) != hover.GetPixel(12, 180), "Hover did not highlight card surface");
            int changed = 0;
            for (int y = 60; y < 170; y += 2)
            for (int x = 180; x < 390; x += 2)
                if (normal.GetPixel(x, y) != hover.GetPixel(x, y)) changed++;
            Check(changed > 100, "Hover did not update decorative artwork");
            Mouse(card, "OnMouseLeave");
            Check(card.Focus() && card.Focused, "Card could not receive focus");
            using Bitmap focus = Render(card);
            int ring = 0;
            for (int y = 30; y < card.Height - 30; y++)
                if (focus.GetPixel(1, y).ToArgb() == card.VisualProfile.Ink(card.Palette).ToArgb()) ring++;
            Check(ring > 100, "Visible focus ring missing");
            Check(card.AccessibilityObject.Role == AccessibleRole.PushButton && card.AccessibleName!.StartsWith("Otevřít"), "Card not accessible as an action");
            window.Controls.Remove(card);
        }
        window.Close();
    }
    private static void TwoCards()
    {
        // RN-03: compact cards keep the column metric of the grid; a short row does not stretch into posters.
        using var window = new Form { ClientSize = new Size(1480, 900) };
        using var home = new HubHome([Module("Rozcestnik"), Module("ImageConverter")], _ => { });
        home.ApplyPalette(ShellPalette.For(HubTheme.Dark)); window.Controls.Add(home); window.Show(); Application.DoEvents();
        ModuleCard left = home.Cards[0], right = home.Cards[1];
        Control section = home.Controls.OfType<Label>().First(label => label.Visible && label.Text == "Pracovní nástroje");
        int gap = (int)Math.Round(home.Adaptive.Gap * window.DeviceDpi / 96f);
        // RN-03.1: two modules take one row of two cards; a card stops at its maximum width instead of filling the row.
        Check(left.Top == right.Top && left.Width == right.Width && right.Left - left.Right == gap && left.Left == section.Left &&
            home.Columns == 2 && left.Width <= (int)Math.Round(home.Adaptive.CardWidth * window.DeviceDpi / 96f) &&
            left.Width < window.ClientSize.Width / 2.5, $"Two cards left the grid: left={left.Bounds}, right={right.Bounds}");
        window.ClientSize = new Size(360, 900); Application.DoEvents();
        Check(right.Top > left.Top && left.Left == right.Left && !home.HorizontalScroll.Visible,
            $"Narrow cards did not stack: window={window.ClientSize}, home={home.ClientSize}, left={left.Bounds}, right={right.Bounds}, hscroll={home.HorizontalScroll.Visible}");
        window.Close();
    }
}
