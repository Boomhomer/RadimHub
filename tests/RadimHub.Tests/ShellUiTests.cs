using System.Diagnostics;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using RadimHub.Contracts;
using RadimHub.Core;
using RadimHub.Modules.ImageConverter;
using RadimHub.Modules.Kalendar;
using RadimHub.Modules.Rozcestnik;
using RadimHub.Shell;
using RadimHub.Shell.UI;

internal static class ShellUiTests
{
    public static void Register(Action<string, Action> run, string? screenshots = null)
    {
        run("UI: Shell cards and Home preserve real module state", Navigation);
        run("UI: Shell palettes switch without painting module controls", Themes);
        run("UI: settings dialog confirms or cancels theme changes", Settings);
        run("UI: responsive cards wrap long text and many modules", Responsive);
        run("UI: minimum Shell keeps navigation and all cards reachable", Minimum);
        run("UI: Tab, Space and Enter activate accessible Shell buttons", Keyboard);
        run("UI: full task errors remain available in status details", Errors);
        run("UI: Kalendar opens from its card, keeps state on Home and saves draft on close", KalendarInShell);
        run("UI: Kalendar save failure on close keeps Shell open until the copy offer is answered", KalendarCloseFailure);
        ModuleIdentityTests.Register(run);
        if (screenshots is not null) run("UI: capture actual dark and light home windows", () => Screenshots(screenshots));
        if (screenshots is not null) run("UI: capture Home with the Kalendar card and Kalendar in Shell", () => KalendarScreenshots(screenshots));
    }
    private static void Check(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    private static void Pump(Func<bool> condition)
    {
        var watch = Stopwatch.StartNew();
        while (!condition())
        {
            Check(watch.Elapsed < TimeSpan.FromSeconds(12), "Shell UI timeout");
            Application.DoEvents(); Thread.Sleep(3);
        }
        Application.DoEvents();
    }
    private static IEnumerable<Control> Descendants(Control root) => root.Controls.Cast<Control>()
        .SelectMany(child => new[] { child }.Concat(Descendants(child)));
    private static T Find<T>(Control root, string name) where T : Control => Descendants(root).OfType<T>().Single(control => control.Name == name);
    private static HubHome Home(MainForm form) => Descendants(form).OfType<HubHome>().Single();
    private static void Navigation() => WithShell((form, module, _, _) =>
    {
        Check(form.ActiveModuleId is null, "Startup did not show Home");
        Find<ModuleCard>(form, "CardRozcestnik").PerformClick();
        Check(form.ActiveModuleId == "Rozcestnik", "Card did not open module");
        UserControl screen = module.Screen;
        var search = (TextBox)screen.GetType().GetField("_searchBox", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(screen)!;
        search.Text = "Rozpracovaný dotaz";
        Find<HubButton>(form, "HomeButton").PerformClick();
        Check(form.ActiveModuleId is null && !screen.IsDisposed, "Home disposed module");
        Find<ModuleCard>(form, "CardImageConverter").PerformClick();
        Find<HubButton>(form, "HomeButton").PerformClick();
        Find<ModuleCard>(form, "CardRozcestnik").PerformClick();
        Check(ReferenceEquals(screen, module.Screen) && search.Text == "Rozpracovaný dotaz", "Draft lost on navigation");
        Check(screen.Dock == DockStyle.Fill, "Module lost full workspace");
    });
    private static void Themes() => WithShell((form, module, converter, _) =>
    {
        form.OpenModule("Rozcestnik");
        form.ShowHome(); form.OpenModule("ImageConverter"); form.ShowHome();
        foreach (HubTheme theme in new[] { HubTheme.Light, HubTheme.Dark, HubTheme.Light })
        {
            form.SetTheme(theme);
            ShellPalette palette = ShellPalette.For(theme);
            Check(form.BackColor.ToArgb() == palette.Canvas.ToArgb(), "Shell canvas palette mismatch");
            Check(Home(form).Cards.All(card => card.Palette == palette), "Card palette not updated");
            Check(module.Screen.BackColor == global::Rozcestnik.ModulePalette.For(theme).Canvas,
                "Rozcestnik did not apply its own palette");
            Check(converter.Screen.BackColor == RadimHub.Controls.ControlTokens.For(theme == HubTheme.Dark).Canvas, "Module ApplyTheme not called");
            Check(Descendants(form).OfType<HubHeader>().Single().BackColor.ToArgb() == palette.Chrome.ToArgb(), "Header palette mismatch");
        }
    });
    private static void Responsive()
    {
        using var window = new Form { ClientSize = new Size(1280, 800), AutoScaleMode = AutoScaleMode.Dpi };
        ModuleInfo[] modules = Enumerable.Range(0, 9).Select(index => new ModuleInfo("test" + index,
            index == 3 ? "Velmi dlouhý název budoucího pracovního modulu" : "Modul " + index,
            string.Join(" ", Enumerable.Repeat("Delší popis pracovního nástroje pro každodenní úkoly.", 3)), "ignored", "1.2.3", 1)).ToArray();
        using var home = new HubHome(modules, _ => { }); home.ApplyPalette(ShellPalette.For(HubTheme.Dark));
        window.Controls.Add(home); window.Show();
        int wideColumns = 0;
        foreach (int width in new[] { 1280, 800, 520 })
        {
            window.ClientSize = new Size(width, 800); home.AutoScrollPosition = Point.Empty;
            window.PerformLayout(); home.PerformLayout(); Application.DoEvents();
            ModuleCard[] cards = home.Cards.ToArray();
            int columns = cards.Count(card => card.Top == cards[0].Top);
            if (width == 1280) wideColumns = columns;
            if (width == 520) Check(columns == 1 && wideColumns >= 2, "Cards did not reflow");
            Check(!home.HorizontalScroll.Visible, "Horizontal scrolling required");
            foreach (ModuleCard card in cards)
            {
                Check(card.Left >= 0 && card.Right <= home.ClientSize.Width, "Card clipped horizontally");
                Check(card.Height >= card.GetPreferredSize(Size.Empty).Height, "Card height invalid");
                Check(cards.Where(other => other != card).All(other => !card.Bounds.IntersectsWith(other.Bounds)), "Cards overlap");
            }
            home.ScrollControlIntoView(cards[^1]); Application.DoEvents();
            Check(home.ClientRectangle.Contains(cards[^1].Bounds), "Last card not reachable by scroll");
        }
        window.Close();
    }
    private static void Settings() => WithShell((form, _, _, _) =>
    {
        form.SetTheme(HubTheme.Dark);
        foreach (bool confirm in new[] { false, true })
        {
            Exception? failure = null; bool visited = false;
            using var timer = new System.Windows.Forms.Timer { Interval = 20 };
            timer.Tick += (_, _) =>
            {
                Form? dialog = Application.OpenForms.Cast<Form>().FirstOrDefault(window => window.Text == "Nastavení RadimHubu");
                if (dialog is null) return;
                timer.Stop();
                try
                {
                    ComboBox choices = Descendants(dialog).OfType<ComboBox>().Single();
                    choices.SelectedIndex = (int)HubTheme.Light;
                    HubButton button = Descendants(dialog).OfType<HubButton>().Single(control =>
                        control.DialogResult == (confirm ? DialogResult.OK : DialogResult.Cancel));
                    Check(button.Visible && dialog.ClientRectangle.Contains(dialog.RectangleToClient(
                        button.RectangleToScreen(button.ClientRectangle))), "Settings action clipped");
                    visited = true; button.PerformClick();
                }
                catch (Exception exception) { failure = exception; dialog.DialogResult = DialogResult.Cancel; dialog.Close(); }
            };
            timer.Start(); Find<HubButton>(form, "ShellSettings").PerformClick(); timer.Stop();
            if (failure is not null) throw failure;
            Check(visited, "Settings dialog not exercised");
            Check(Home(form).Cards[0].Palette == ShellPalette.For(confirm ? HubTheme.Light : HubTheme.Dark), "Incorrect dialog result handling");
        }
    });
    private static void Minimum() => WithShell((form, _, _, _) =>
    {
        form.Size = form.MinimumSize; form.PerformLayout(); Application.DoEvents();
        HubHome home = Home(form);
        foreach (Control control in Descendants(form).Where(control => control is HubHeader or HubStatusBar))
            Check(form.ClientRectangle.Contains(form.RectangleToClient(control.RectangleToScreen(control.ClientRectangle))), "Shell chrome clipped");
        foreach (ModuleCard card in home.Cards)
        {
            home.ScrollControlIntoView(card); Application.DoEvents();
            Check(home.ClientRectangle.Contains(card.Bounds), "Card inaccessible at minimum size");
        }
        Find<ModuleCard>(form, "CardRozcestnik").PerformClick();
        UserControl screen = Descendants(form).OfType<global::Rozcestnik.Form1>().Single();
        form.Size = form.MinimumSize; form.PerformLayout(); Application.DoEvents();
        Check(screen.ClientSize.Width >= screen.MinimumSize.Width && screen.ClientSize.Height >= screen.MinimumSize.Height,
            "Module minimum workspace clipped");
    });
    private static void Keyboard() => WithShell((form, _, _, _) =>
    {
        form.Activate(); Home(form).AutoScrollPosition = Point.Empty;
        HubButton settings = Find<HubButton>(form, "ShellSettings"); settings.Focus();
        Check(settings.Focused && settings.AccessibilityObject.Role == AccessibleRole.PushButton, "Settings inaccessible");
        // Use the same dialog-key path as Tab, without sending keystrokes to another desktop application.
        var dialogKey = typeof(Control).GetMethod("ProcessDialogKey", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        dialogKey.Invoke(settings, [Keys.Tab]);
        Check(Find<HubButton>(form, "ShellAbout").Focused, "Tab order did not reach About");
        dialogKey.Invoke(Find<HubButton>(form, "ShellAbout"), [Keys.Tab]);
        ModuleCard card = Find<ModuleCard>(form, "CardRozcestnik");
        Check(card.Focused && card.AccessibilityObject.Name == "Otevřít Rozcestník", "Tab did not reach named module card");
        SendMessage(card.Handle, 0x100, (nint)Keys.Space, 0); SendMessage(card.Handle, 0x101, (nint)Keys.Space, 0);
        Check(form.ActiveModuleId == "Rozcestnik", "Space did not activate module card");
        HubButton home = Find<HubButton>(form, "HomeButton"); home.Focus();
        dialogKey.Invoke(home, [Keys.Enter]);
        Check(form.ActiveModuleId is null, "Enter did not activate Home");
    });
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern nint SendMessage(nint handle, uint message, nint wParam, nint lParam);
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PrintWindow(nint handle, nint deviceContext, uint flags);
    private static void Errors() => WithShell((form, _, _, tasks) =>
    {
        string failure = "Kontrolní chyba: " + new string('x', 2048) + " KONEC";
        tasks.Start("test", "Dlouhá chyba", (_, _) => Task.FromException(new IOException(failure)));
        Pump(() => tasks.Snapshot.Any(job => job.State == WorkState.Failed));
        HubButton details = Find<HubButton>(form, "StatusDetails");
        Pump(() => details.AccessibleDescription?.Contains(failure) == true);
        bool inspected = false;
        form.BeginInvoke((Action)(() =>
        {
            Form dialog = Application.OpenForms.Cast<Form>().Single(window => window.Text == "Stav a úlohy RadimHubu");
            try { inspected = Find<TextBox>(dialog, "StatusDetailsText").Text.Contains(failure); }
            finally { dialog.Close(); }
        }));
        details.PerformClick();
        Check(inspected, "Full error was truncated or inaccessible");
    });
    private static void Screenshots(string directory) => WithShell((form, _, _, _) =>
    {
        Directory.CreateDirectory(directory);
        form.WindowState = FormWindowState.Normal;
        form.Size = new Size(1120, 780); form.Location = new Point(80, 60);
        foreach (HubTheme theme in new[] { HubTheme.Dark, HubTheme.Light })
        {
            form.SetTheme(theme); form.ShowHome();
            Application.DoEvents(); form.Refresh();
            using var bitmap = new Bitmap(form.ClientSize.Width, form.ClientSize.Height);
            using (Graphics graphics = Graphics.FromImage(bitmap))
            {
                nint context = graphics.GetHdc();
                try { Check(PrintWindow(form.Handle, context, 3), "PrintWindow could not capture the live Shell client area"); }
                finally { graphics.ReleaseHdc(context); }
            }
            Check(bitmap.GetPixel(12, 80).ToArgb() == ShellPalette.For(theme).Canvas.ToArgb(), "Screenshot does not contain the Shell canvas");
            bitmap.Save(Path.Combine(directory, "home-" + theme.ToString().ToLowerInvariant() + ".png"), ImageFormat.Png);
        }
    });
    private static void KalendarScreenshots(string directory)
    {
        string root = KalendarRoot();
        try
        {
            string links = Path.Combine(root, "links.json"); RozcestnikIntegrationTests.CreateFile(links);
            using var tasks = new TaskService();
            using var rozcestnik = new RozcestnikModule(links); using var converter = new ImageConverterModule();
            using var calendar = new KalendarModule();
            using var host = new ModuleHost([rozcestnik, converter, calendar], new(root), tasks);
            using var form = new MainForm(host, tasks, new(Path.Combine(root, "shell")));
            form.Show();
            Directory.CreateDirectory(directory);
            form.WindowState = FormWindowState.Normal;
            form.Size = new Size(1280, 800); form.Location = new Point(80, 60);
            foreach (HubTheme theme in new[] { HubTheme.Dark, HubTheme.Light })
            {
                form.SetTheme(theme);
                form.ShowHome();
                Capture(form, Path.Combine(directory, "home-kalendar-" + theme.ToString().ToLowerInvariant() + ".png"));
                Find<ModuleCard>(form, "CardKalendar").PerformClick();
                Capture(form, Path.Combine(directory, "kalendar-in-shell-" + theme.ToString().ToLowerInvariant() + ".png"));
            }
            form.Close();
            Pump(() => form.IsDisposed);
        }
        finally { Directory.Delete(root, true); }
    }
    private static void Capture(Form form, string path)
    {
        Application.DoEvents(); form.Refresh();
        using var bitmap = new Bitmap(form.ClientSize.Width, form.ClientSize.Height);
        using (Graphics graphics = Graphics.FromImage(bitmap))
        {
            nint context = graphics.GetHdc();
            try { Check(PrintWindow(form.Handle, context, 3), "PrintWindow could not capture the live Shell client area"); }
            finally { graphics.ReleaseHdc(context); }
        }
        bitmap.Save(path, ImageFormat.Png);
    }
    private static string KalendarRoot()
    {
        string root = Path.Combine(Path.GetTempPath(), "RadimHub-shell-ui-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        return root;
    }
    private static void KalendarInShell()
    {
        string root = KalendarRoot();
        var offers = new List<string>();
        try
        {
            using var tasks = new TaskService();
            using var calendar = new KalendarModule(TimeProvider.System, (text, _) => { offers.Add(text); return false; });
            using var host = new ModuleHost([calendar], new(root), tasks);
            using var form = new MainForm(host, tasks, new(Path.Combine(root, "shell")));
            form.Show();
            ModuleCard card = Find<ModuleCard>(form, "CardKalendar");
            Check(card.VisualProfile.Artwork == ModuleArtwork.DeskCalendar, "Kalendar card lost its motif");
            card.PerformClick();
            Check(form.ActiveModuleId == "Kalendar", "Card did not open Kalendar");
            var workspace = calendar.Workspace!;
            UserControl screen = calendar.Screen;
            workspace.ShowWeek(workspace.Week.Next);
            var week = workspace.Week;
            workspace.OpenNew(week.Monday);
            workspace.Editor.TextField.Text = "Smyšlený koncept";
            Find<HubButton>(form, "HomeButton").PerformClick();
            Check(form.ActiveModuleId is null && !screen.IsDisposed, "Home disposed Kalendar");
            Check(workspace.Book.Document.Notes.Any(n => n.Text == "Smyšlený koncept"), "Home did not save the draft");
            Find<ModuleCard>(form, "CardKalendar").PerformClick();
            Check(ReferenceEquals(screen, calendar.Screen) && workspace.Week == week && screen.Dock == DockStyle.Fill, "Kalendar state lost on Home");

            workspace.OpenNew(week.Monday);
            workspace.Editor.TextField.Text = "Koncept při zavření";
            form.Close();
            Pump(() => form.IsDisposed);
            string file = Path.Combine(root, "Modules", "Kalendar", "calendar.json");
            Check(File.ReadAllText(file).Contains("Koncept při zavření"), "Close did not save the draft");
            Check(offers.Count == 0, "Copy offered although saving worked");
        }
        finally { Directory.Delete(root, true); }
    }
    private static void KalendarCloseFailure()
    {
        string root = KalendarRoot();
        var offers = new List<string>();
        try
        {
            using var tasks = new TaskService();
            // The answer takes longer than the Shell's 2 s shutdown wait, like a user reading the dialog.
            using var calendar = new KalendarModule(TimeProvider.System, (text, _) =>
            {
                offers.Add(text);
                var watch = Stopwatch.StartNew();
                while (watch.Elapsed < TimeSpan.FromSeconds(3)) { Application.DoEvents(); Thread.Sleep(10); }
                return false;
            });
            using var host = new ModuleHost([calendar], new(root), tasks);
            using var form = new MainForm(host, tasks, new(Path.Combine(root, "shell")));
            form.Show();
            Find<ModuleCard>(form, "CardKalendar").PerformClick();
            var workspace = calendar.Workspace!;
            workspace.OpenNew(workspace.Today);
            workspace.Editor.TextField.Text = "Neuložitelný koncept";
            string file = Path.Combine(root, "Modules", "Kalendar", "calendar.json");
            File.WriteAllText(file, "{ cizí obsah");
            form.Close();
            Pump(() => offers.Count == 1 && form.Enabled);
            Check(!form.IsDisposed, "Shell closed before the copy offer was answered");
            Check(offers.Single() == "Neuložitelný koncept", "Wrong text offered for copy");
            form.Close();
            Pump(() => form.IsDisposed);
            Check(offers.Count == 1, "Copy offered twice");
            Check(File.ReadAllText(file) == "{ cizí obsah", "Foreign file was overwritten");
        }
        finally { Directory.Delete(root, true); }
    }
    private static void WithShell(Action<MainForm, RozcestnikModule, ImageConverterModule, TaskService> test)
    {
        string root = Path.Combine(Path.GetTempPath(), "RadimHub-shell-ui-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        string path = Path.Combine(root, "links.json"); RozcestnikIntegrationTests.CreateFile(path);
        using var tasks = new TaskService(); using var module = new RozcestnikModule(path); using var converter = new ImageConverterModule();
        using var host = new ModuleHost([module, converter], new(root), tasks);
        using var form = new MainForm(host, tasks, new(Path.Combine(root, "shell")));
        try { form.Show(); test(form, module, converter, tasks); }
        finally { form.Close(); Pump(() => form.IsDisposed); Directory.Delete(root, true); }
    }
}
