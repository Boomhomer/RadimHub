using System.Reflection;
using System.Runtime.InteropServices;
using RadimHub.Contracts;
using RadimHub.Controls;
using RadimHub.Modules.Kalendar.Data;
using RadimHub.Modules.Kalendar.UI;

/// <summary>Etapa K-A, blok 3: kopírování týdne tlačítkem a zkratkou Ctrl+Shift+C.</summary>
internal static partial class UiTests
{
    private static void RegisterCopyWeek(Action<string, Action> run, string? screenshots, bool realClipboard)
    {
        run("UI K-A: copy button in the week header copies the shown week and confirms", CopyWeekButton);
        run("UI K-A: Ctrl+Shift+C saves the open entry first and copies it", CopyWeekShortcut);
        run("UI K-A: busy clipboard shows an error and copies nothing", CopyWeekBusyClipboard);
        // Skutečná schránka jen s přepínačem --clipboard: test přepíše uživatelovu schránku a obnoví jen text.
        if (realClipboard) run("UI K-A: copy reaches the real Windows clipboard (--clipboard)", CopyWeekRealClipboard);
        run("UI K-A: header buttons and search fit the minimal window", CopyWeekHeaderFits);
        run("UI K-A: header keeps its height when the window shrinks", HeaderHeightAfterResize);
        if (screenshots != null)
            run("UI K-A: copy week screenshots in both themes", () =>
                CopyWeekScreenshots(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(screenshots))!, "ka-block3")));
    }

    /// <summary>Zkratka přes skutečné ProcessCmdKey: syntetická zpráva nenese stav Ctrl a Shift.</summary>
    private static bool Shortcut(Control target, Keys keys)
    {
        MethodInfo method = typeof(Control).GetMethod("ProcessCmdKey", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var message = Message.Create(target.Handle, 0x0100, (nint)(keys & Keys.KeyCode), 0);
        object[] args = [message, keys];
        bool handled = (bool)method.Invoke(target, args)!;
        Pump();
        return handled;
    }

    private static void CopyWeekButton()
    {
        using var host = new Host();
        var copied = new List<string>();
        host.W.SetClipboard = copied.Add;
        Seed(host, "Porada týmu Alfa", new DateOnly(2026, 11, 30));
        FluentButton button = host.W.CopyWeekButton;
        Assert.Equal("Kopírovat týden", button.AccessibleName);
        Assert.True((host.W.Tips.GetToolTip(button) ?? "").Contains("Ctrl+Shift+C"), "Tooltip names the shortcut");
        Assert.True(button.Visible && button.Parent == host.W.WeekTitle.Parent, "Button belongs to the week header");
        button.PerformClick();
        Pump();
        Assert.True(host.W.CopyMenu.Visible && host.W.CopyMenu.Items.Count == 2);
        host.W.CopyMenu.Items[0].PerformClick();
        host.W.CopyMenu.Close();
        Pump();
        Assert.Equal(1, copied.Count);
        Assert.True(copied[0].StartsWith("Týden 49 (30. 11. – 6. 12. 2026)") && copied[0].Contains("Po 30. 11.: Jiné – Porada týmu Alfa"), copied[0]);
        Assert.True(host.W.NoticeText == "Týden zkopírován." && !host.W.MessageIsError, "Confirmation: " + host.W.NoticeText);

        // Kopíruje se zobrazený týden, ne dnešní.
        host.W.ShowWeek(new IsoWeek(2026, 52));
        Pump();
        button.PerformClick();
        Pump();
        Assert.True(host.W.CopyMenu.Visible && host.W.CopyMenu.Items.Count == 2);
        host.W.CopyMenu.Items[0].PerformClick();
        host.W.CopyMenu.Close();
        Pump();
        Assert.True(copied[^1].StartsWith("Týden 52 (21. 12. – 27. 12. 2026)") && copied[^1].Contains("Čt 24. 12. (Štědrý den)"), copied[^1]);
    }

    private static void CopyWeekShortcut()
    {
        using var host = new Host();
        var copied = new List<string>();
        host.W.SetClipboard = copied.Add;
        host.Row(Wednesday).Focus();
        Pump();
        Assert.True(Shortcut(host.Row(Wednesday), Keys.Control | Keys.Shift | Keys.C), "Shortcut not handled on a day");
        Assert.Equal("Týden 49 (30. 11. – 6. 12. 2026)", copied.Single());

        // Rozepsaný text se nejdřív uloží a do schránky se dostane.
        host.W.OpenNew(Wednesday);
        host.Type("Smyšlený rozepsaný zápis");
        Assert.True(Shortcut(host.Editor.TextField, Keys.Control | Keys.Shift | Keys.C), "Shortcut not handled while typing");
        Assert.True(!host.Editor.Active && host.Notes.Single().Text == "Smyšlený rozepsaný zápis", "Draft must be saved first");
        Assert.True(copied[^1].Contains("St 2. 12.: Jiné – Smyšlený rozepsaný zápis"), copied[^1]);
        // Ctrl+C bez Shift zůstává běžným kopírováním textu.
        Assert.True(!Shortcut(host.Row(Wednesday), Keys.Control | Keys.C) || copied.Count == 2, "Ctrl+C must not copy the week");
        Assert.Equal(2, copied.Count);

        // Chyba uložení: týden se nezkopíruje a text zůstane v editoru.
        string file = Path.Combine(host.Temp.Root, CalendarStore.FileName);
        host.W.OpenNew(Wednesday);
        host.Type("Nelze uložit");
        File.SetAttributes(file, FileAttributes.ReadOnly);
        try
        {
            Shortcut(host.Editor.TextField, Keys.Control | Keys.Shift | Keys.C);
            Assert.True(host.Editor.Active && host.Editor.Draft == "Nelze uložit" && host.W.MessageIsError, "Failed save keeps the draft");
            Assert.Equal(2, copied.Count);
        }
        finally { File.SetAttributes(file, FileAttributes.Normal); }
        Key(Keys.Escape);
    }

    private static void CopyWeekBusyClipboard()
    {
        using var host = new Host();
        host.W.SetClipboard = _ => throw new ExternalException("Requested Clipboard operation did not succeed.");
        Assert.True(!host.W.CopyWeek(), "Copy must report failure");
        Assert.True(host.W.MessageIsError && host.W.NoticeText!.Contains("Schránka je právě obsazená"), "Error: " + host.W.NoticeText);
    }

    private static void CopyWeekRealClipboard()
    {
        using var host = new Host();
        host.W.SetClipboard = Clipboard.SetText;
        Seed(host, "Smyšlené volno", Wednesday, kind: NoteKind.Volno);
        string? previous = Retry(() => Clipboard.ContainsText() ? Clipboard.GetText() : null);
        try
        {
            Assert.True(Retry(() => host.W.CopyWeek()), "Copy failed: " + host.W.NoticeText);
            string text = Retry(Clipboard.GetText);
            Assert.Equal(WeekText.Build(new IsoWeek(2026, 49), host.W.Book.Document), text);
            Assert.True(text.Contains("St 2. 12.: Volno – Smyšlené volno"), text);
        }
        finally
        {
            Retry(() => { if (!string.IsNullOrEmpty(previous)) Clipboard.SetText(previous); else Clipboard.Clear(); return true; });
        }
    }

    /// <summary>Schránku sdílí celý systém; krátce obsazená schránka se zkusí znovu.</summary>
    private static T Retry<T>(Func<T> action)
    {
        for (int attempt = 0; ; attempt++)
        {
            try { return action(); }
            catch (ExternalException) when (attempt < 10) { Thread.Sleep(50); }
        }
    }

    private static void CopyWeekHeaderFits()
    {
        using var host = new Host(size: new Size(800 - 16, 560 - 39));
        FluentButton copy = host.W.CopyWeekButton;
        Control header = copy.Parent!;
        Rectangle Bounds(Control c) => header.RectangleToClient(c.RectangleToScreen(c.ClientRectangle));
        Rectangle next = Bounds(host.W.Controls.Find("NextWeek", true).Single());
        Rectangle copyBounds = Bounds(copy), search = Bounds(host.W.SearchBox);
        Assert.True(next.Right <= copyBounds.Left && copyBounds.Right <= search.Left, $"Overlap: next {next}, copy {copyBounds}, search {search}");
        Assert.True(search.Right <= header.ClientSize.Width, "Search outside the header");
        Assert.True(Bounds(host.W.WeekRange).Right <= Bounds(host.W.Controls.Find("PreviousWeek", true).Single()).Left, "Week range overlaps buttons");
    }

    /// <summary>Zmenšení okna za běhu: hledání se zúží dřív, než se změří výška záhlaví.</summary>
    private static void HeaderHeightAfterResize()
    {
        using var host = new Host();
        Control header = host.W.CopyWeekButton.Parent!;
        int wide = header.Height;
        Assert.Equal(header.PreferredSize.Height, wide, "Header height in the wide window");
        foreach (Size size in new[] { new Size(784, 521), new Size(1180, 760), new Size(784, 521) })
        {
            host.Form.ClientSize = size;
            Pump();
            Assert.Equal(wide, header.Height, $"Header height after resize to {size}");
            Assert.Equal(TextRenderer.MeasureText(host.W.WeekRange.Text, host.W.WeekRange.Font).Height, host.W.WeekRange.Height, "Week range wraps");
        }
    }

    private static void CopyWeekScreenshots(string directory)
    {
        Directory.CreateDirectory(directory);
        foreach (HubTheme theme in new[] { HubTheme.Dark, HubTheme.Light })
        {
            using var host = new Host(theme: theme);
            host.W.SetClipboard = _ => { };
            Seed(host, "Porada týmu Alfa", new DateOnly(2026, 11, 30));
            Seed(host, "Volno – dovolená", new DateOnly(2026, 12, 3), new DateOnly(2026, 12, 8), NoteKind.Volno);
            host.W.CopyWeek();
            host.W.CopyWeekButton.Focus();
            Pump(20);
            Capture(host.Form, Path.Combine(directory, $"copied-{theme}.png"));
            host.Form.ClientSize = new Size(784, 521);
            Pump(20);
            Capture(host.Form, Path.Combine(directory, $"narrow-{theme}.png"));
        }
    }
}
