using System.Runtime.InteropServices;
using RadimHub.Contracts;
using RadimHub.Controls;
using RadimHub.Modules.Kalendar.Data;
using RadimHub.Modules.Kalendar.UI;

/// <summary>
/// RH-077 CAL-S4: kvalifikace škálování. Shell i testy jsou SystemAware, takže měřítko procesu určuje systémové DPI při
/// přihlášení a uvnitř procesu ho nelze změnit. Tento běh (<c>--dpi &lt;složka&gt;</c>) proto nezávisí na měřítku: okna
/// zadává v logických jednotkách, ověřuje rozložení (prvky uvnitř rodiče, bez překryvu, texty bez ořezu) a ukládá
/// snímky se skutečným DPI v názvu. Při 100 % ho spouští agent, při 125–200 % uživatel po změně měřítka a novém přihlášení.
/// </summary>
internal static partial class UiTests
{
    [DllImport("user32.dll")] private static extern uint GetDpiForSystem();

    public static void RegisterDpi(Action<string, Action> run, string directory)
    {
        int dpi = (int)GetDpiForSystem();
        Directory.CreateDirectory(directory);
        var report = new List<string> { $"System DPI {dpi} ({dpi * 100 / 96} %), {Screen.PrimaryScreen!.WorkingArea.Width}×{Screen.PrimaryScreen.WorkingArea.Height} px working area" };
        foreach ((int width, int height) in new[] { (840, 600), (1280, 800), (1920, 1080) })
        {
            Size client = LogicalClient(dpi, width, height);
            Rectangle area = Screen.PrimaryScreen.WorkingArea;
            if (client.Width + 40 > area.Width || client.Height + 80 > area.Height)
            {
                report.Add($"{width}×{height}: skipped, larger than the screen at {dpi} DPI");
                continue;
            }
            foreach (HubTheme theme in new[] { HubTheme.Dark, HubTheme.Light })
                run($"UI CAL-S4 DPI {dpi}: {width}×{height} {theme}: layout fits without overlap or clipping",
                    () => DpiLayout(directory, dpi, width, height, client, theme, report));
        }
        run($"UI CAL-S4 DPI {dpi}: report", () => File.WriteAllLines(Path.Combine(directory, $"dpi-{dpi}.txt"), report));
    }

    /// <summary>Klientská plocha okna logické velikosti (rámeček okna 16 × 39 logických px jako v ostatních testech).</summary>
    private static Size LogicalClient(int dpi, int width, int height) =>
        new((width - 16) * dpi / 96, (height - 39) * dpi / 96);

    private static void DpiLayout(string directory, int dpi, int width, int height, Size client, HubTheme theme, List<string> report)
    {
        using var host = new Host(theme: theme, size: client);
        KalendarWorkspace w = host.W;
        NoteEditor e = host.Editor;
        Assert.Equal(dpi, host.Form.DeviceDpi, "The window uses the system DPI");
        SeedShowcase(host);
        var problems = new List<string>();
        string name = $"{width}x{height}-{dpi}-{theme}";
        void Shot(string state)
        {
            Pump(4);
            CheckLayout(w, state, problems);
            Capture(host.Form, Path.Combine(directory, $"{state}-{name}.png"));
        }

        Shot("week");
        w.OpenNew(Thursday);
        host.Type("Rychlá poznámka při škálování");
        Shot("quick-note");
        w.CancelEdit(); Pump();

        CalendarNote detailed = w.Book.Add(new NoteDraft("Porada projektu Gama", Thursday, Thursday, NoteKind.Jine, new TimeSlot(10 * 60, 90),
            "Program:\n1. Rozpočet\n2. Termíny dodávek")).Note!;
        w.OpenEdit(detailed.Id, Thursday); Pump();
        Shot("event-details");
        e.TypeField.SelectedIndex = (int)RecordMode.AllDay;
        Shot("all-day");
        e.TypeField.SelectedIndex = (int)RecordMode.Note;
        Shot("note");
        w.CancelEdit(); Pump();

        w.OpenNewTimed(Thursday, 9 * 60); Pump();
        host.Type("Neplatný interval");
        Field(e.EndField, "08:00");
        e.TextField.Focus();
        Key(Keys.Control | Keys.Enter);
        Assert.True(e.Active && e.TimeProblem != null, "Invalid interval shown");
        Shot("invalid-interval");
        w.CancelEdit(); Pump();

        w.ShowWeek(w.Week, Friday); Pump();
        w.DayView.Timeline.ScrollToMinute(9 * 60 + 30); Pump();
        Shot("overlaps");

        report.Add($"{name}: window {host.Form.Width}×{host.Form.Height} px, client {host.Form.ClientSize.Width}×{host.Form.ClientSize.Height} px, " +
            $"narrow={w.Narrow}, problems {problems.Count}");
        Assert.True(problems.Count == 0, $"{name}: " + string.Join("; ", problems.Take(12)));
    }

    /// <summary>Rozložení oblastí, které se při škálování mění: editor, záhlaví dne, panel dne a záhlaví týdne.</summary>
    private static void CheckLayout(KalendarWorkspace w, string state, List<string> problems)
    {
        void Siblings(Control parent, string label, bool clip = true)
        {
            if (!parent.Visible) return;
            List<Control> shown = parent.Controls.Cast<Control>().Where(c => c.Visible && c.Width > 0 && c.Height > 0).ToList();
            foreach (Control c in shown)
            {
                if (clip && (c.Left < 0 || c.Top < 0 || c.Right > parent.ClientSize.Width || c.Bottom > parent.ClientSize.Height))
                    problems.Add($"{state}/{label}: {c.Name} {c.Bounds} outside {parent.ClientSize}");
                Fits(c, $"{state}/{label}", problems);
            }
            for (int i = 0; i < shown.Count; i++)
                for (int j = i + 1; j < shown.Count; j++)
                    if (shown[i].Bounds.IntersectsWith(shown[j].Bounds))
                        problems.Add($"{state}/{label}: {shown[i].Name} {shown[i].Bounds} overlaps {shown[j].Name} {shown[j].Bounds}");
        }
        NoteEditor e = w.Editor;
        if (e.Active && e.Parent != null) Siblings(e, "editor");
        DayPanel panel = w.DayView;
        if (panel.Visible)
        {
            Siblings(panel, "day panel");
            // Název dne kreslí záhlaví samo a zkracuje ho před tlačítky (TextRight); kontrolují se tlačítka.
            Siblings(panel.Header, "day header");
        }
        Siblings(w.SearchBox.Parent!, "week header", clip: false);
    }

    /// <summary>Text tlačítka nebo popisku se vejde bez ořezu (stejné měření jako vykreslení).</summary>
    private static void Fits(Control c, string label, List<string> problems)
    {
        if (string.IsNullOrEmpty(c.Text)) return;
        switch (c)
        {
            case FluentButton button:
                int needed = TextRenderer.MeasureText(button.Text, button.Font, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.SingleLine).Width;
                if (needed > button.ClientSize.Width)
                    problems.Add($"{label}: button {button.Name} '{button.Text}' needs {needed} px in {button.ClientSize.Width}");
                break;
            case Label text when !text.AutoSize:
                Size measured = TextRenderer.MeasureText(text.Text, text.Font, new Size(Math.Max(1, text.ClientSize.Width), int.MaxValue),
                    TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
                if (measured.Height > text.ClientSize.Height + 1 || measured.Width > text.ClientSize.Width + 1)
                    problems.Add($"{label}: label {text.Name} '{text.Text}' needs {measured} in {text.ClientSize}");
                break;
        }
    }
}
