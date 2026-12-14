using System.Collections;
using System.Diagnostics;
using System.Drawing.Imaging;
using System.Reflection;
using System.Runtime.InteropServices;
using RadimHub.Contracts;
using RadimHub.Core;
using RadimHub.Modules.Rozcestnik;
using RadimHub.Shell;
using Rozcestnik;

internal static class RozcestnikThemeTests
{
    public static void Register(Action<string, Action> run, string? screenshots = null)
    {
        run("PF-A: Pathfinder", () => RadimNexusTests.Pathfinder(screenshots));
        run("UI: condensed view fills the viewport before deferred rendering", () => CondensedViewport(screenshots));
        run("UI: Rozcestnik remembers first theme and isolates module instances", Initial);
        run("UI: theme changes preserve search, group, scroll, controls and original JSON in all views", State);
        run("UI: Rozcestnik custom controls and important text use readable current palette", Colors);
        run("UI: module dialogs, rich text and menus follow live theme changes", DialogProcess);
        run("UI: theme changes do not cancel or duplicate folder scans", Metadata);
        run("UI: navigation, schema-4 saving and shutdown survive repeated theme changes", SaveAndClose);
        if (screenshots is not null) run("UI: capture actual Rozcestnik in both themes", () => Capture(screenshots));
    }
    private static T Field<T>(object target, string name) => (T)target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(target)!;
    private static object? Call(object target, string name, params object[] arguments) => target.GetType().GetMethod(name,
        BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(target, arguments);
    private static void Check(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    private static bool Same(Color a, Color b) => a.ToArgb() == b.ToArgb();
    private static IEnumerable<Control> Descendants(Control root) => root.Controls.Cast<Control>()
        .SelectMany(child => new[] { child }.Concat(Descendants(child)));
    private static void Pump(Func<bool> condition)
    {
        var watch = Stopwatch.StartNew();
        while (!condition())
        { Check(watch.Elapsed < TimeSpan.FromSeconds(12), "Theme UI timeout"); Application.DoEvents(); Thread.Sleep(2); }
        Application.DoEvents();
    }
    private static void CondensedViewport(string? screenshots)
    {
        using var session = new Session(HubTheme.Light, 160);
        session.Shell.Size = new Size(1280, 760);
        session.Data.Settings.GetGroupView(LinkGroups.AllId).CondensedColumnCount = 2;
        Field<Button>(session.View, "_condensedViewButton").PerformClick();
        var panel = Field<FlowLayoutPanel>(session.View, "_tilesPanel");
        int CheckCoverage()
        {
            var cards = Field<IList>(session.View, "_displayedItemControls").Cast<Control>().ToArray();
            Check(cards.Length < session.Data.Links.Count, "Off-screen work was not deferred");
            Check(cards.Length >= 2 && cards[0].Top == cards[1].Top && cards[1].Left > cards[0].Left,
                "Fixture needs two columns");
            Check(cards[^1].Left == cards[1].Left && cards[^1].Bottom + cards[^1].Margin.Bottom >= panel.ClientSize.Height,
                "First paint left part of the condensed viewport empty");
            return cards.Length;
        }

        int initial = CheckCoverage();
        session.Shell.Height += 150;
        Check(CheckCoverage() > initial, "Growing the window did not render the newly visible rows");
        if (screenshots is not null)
        {
            Directory.CreateDirectory(screenshots);
            SaveCapture(session.Shell, System.IO.Path.Combine(screenshots, "rozcestnik-condensed.png"));
        }
    }
    private static void Initial()
    {
        using var dark = new Session(HubTheme.Dark, 4);
        using var light = new Session(HubTheme.Light, 4);
        Check(Same(dark.View.BackColor, ModulePalette.Dark.Canvas), "First dark open used a light palette");
        Check(Same(light.View.BackColor, ModulePalette.Light.Canvas), "First light open used a dark palette");
        light.Shell.SetTheme(HubTheme.Dark);
        dark.Shell.SetTheme(HubTheme.Light);
        Check(UiTheme.For(light.View).IsDark && !UiTheme.For(dark.View).IsDark, "Theme leaked between instances");
    }
    private static void State()
    {
        using var session = new Session(HubTheme.Dark, 80);
        Form1 view = session.View;
        var panel = Field<FlowLayoutPanel>(view, "_tilesPanel");
        var search = Field<TextBox>(view, "_searchBox");
        Field<FlowLayoutPanel>(view, "_groupsPanel").Controls.OfType<Button>()
            .Single(button => (string)button.Tag! == LinkGroups.WorkId).PerformClick();
        Call(view, "SetSortMode", LinkSortMode.NameDescending);
        foreach (string buttonName in new[] { "_gridViewButton", "_listViewButton", "_condensedViewButton" })
        {
            Field<Button>(view, buttonName).PerformClick(); search.Text = "Položka";
            Pump(() => Field<IList>(view, "_displayedItemControls").Count == Field<IList>(view, "_displayedItems").Count);
            Call(view, "MoveItemSelection", 1);
            panel.AutoScrollPosition = new Point(0, 160); Application.DoEvents();
            Point scroll = panel.AutoScrollPosition;
            Check(scroll.Y < 0, "Fixture has no scrolling");
            int generation = Field<int>(view, "_displayGeneration");
            Control[] controls = Field<IList>(view, "_displayedItemControls").Cast<Control>().ToArray();
            int selected = Field<int>(view, "_selectedItemIndex");
            string[] order = Field<IList>(view, "_displayedItems").Cast<LinkItem>().Select(item => item.Id).ToArray();
            byte[] bytes = File.ReadAllBytes(session.Path);
            foreach (HubTheme theme in new[] { HubTheme.Light, HubTheme.Dark, HubTheme.Light })
            {
                session.Shell.SetTheme(theme); Application.DoEvents();
                Check(search.Text == "Položka" && Field<string>(view, "_selectedGroupId") == LinkGroups.WorkId, "Search or group reset");
                Check(panel.AutoScrollPosition == scroll, "Theme changed scroll position");
                Check(selected == Field<int>(view, "_selectedItemIndex") && Field<bool>(view, "_isKeyboardSelectionVisible"), "Keyboard selection reset");
                Check(Field<LinkSortMode>(view, "_sortMode") == LinkSortMode.NameDescending && order.SequenceEqual(
                    Field<IList>(view, "_displayedItems").Cast<LinkItem>().Select(item => item.Id)), "Theme reset sorting");
                Check(generation == Field<int>(view, "_displayGeneration") && controls.SequenceEqual(
                    Field<IList>(view, "_displayedItemControls").Cast<Control>()), "Theme rebuilt the workspace");
                Check(bytes.AsSpan().SequenceEqual(File.ReadAllBytes(session.Path)), "Theme changed links.json");
            }
        }
    }
    private static void Colors()
    {
        using var session = new Session(HubTheme.Dark, 4);
        foreach (HubTheme theme in new[] { HubTheme.Light, HubTheme.Dark, HubTheme.Light })
        {
            session.Shell.SetTheme(theme); ModulePalette p = ModulePalette.For(theme);
            Check(Same(session.View.BackColor, p.Canvas), "Canvas stale");
            Check(Same(Field<TextBox>(session.View, "_searchBox").BackColor, p.SurfaceMuted), "Search stale");
            Check(Same(Field<PillLabel>(session.View, "_itemCountLabel").FillColor, p.AccentSoft), "Counter stale");
            var counter = Field<PillLabel>(session.View, "_itemCountLabel");
            Check(Ratio(counter.ForeColor, counter.FillColor) >= 4.5, "Low counter text contrast");
            Check(Same(Field<Button>(session.View, "_gridViewButton").ForeColor, p.AccentText), "Selected view text stale");
            RoundedButton add = Descendants(session.View).OfType<RoundedButton>().Single(button => button.Text.Contains("Přidat položku"));
            Check(Same(add.BackColor, p.Accent) && Same(add.ForeColor, p.AccentText), "Primary style stale");
            foreach (Color ink in new[] { p.Text, p.TextMuted, p.AccentInk })
                Check(Ratio(ink, p.Surface) >= 4.5, "Low text contrast");
            Check(Ratio(p.AccentText, p.Accent) >= 4.5, "Low primary/selected contrast");
            Check(Ratio(p.AccentText, p.AccentPressed) >= 4.5, "Low primary pressed contrast");
            Check(Ratio(p.TextMuted, p.SurfaceHover) >= 3, "Low action icon hover contrast");
            Check(Ratio(p.Text, p.SurfaceMuted) >= 4.5, "Low sidebar selection contrast");
            foreach (ItemCard card in Field<IList>(session.View, "_displayedItemControls"))
            {
                Check(Same(card.BackColor, p.Surface) && Same(card.GradientColor, p.Surface), "Item retained a light/pastel surface");
                Check(Same(card.AccentColor, ItemColorPalette.GetScheme(card.Item.ColorId).BaseColor), "Semantic icon color lost");
                typeof(Control).GetMethod("OnMouseEnter", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(card, [EventArgs.Empty]);
                foreach (Color text in new[] { card.NameColor, card.SecondaryTextColor })
                    Check(Ratio(text, card.BackColor) >= 4.5, "Unreadable card hover text");
                var item = (LinkItem)card.Tag!;
                Field<HashSet<string>>(session.View, "_hoveredItemIds").Remove(item.Id);
                Call(session.View, "ApplyItemCardState", card, item, false);
            }
        }
    }
    private static double Ratio(Color a, Color b)
    {
        double Light(Color c)
        {
            double Channel(byte n) { double v = n / 255d; return v <= .04045 ? v / 12.92 : Math.Pow((v + .055) / 1.055, 2.4); }
            return .2126 * Channel(c.R) + .7152 * Channel(c.G) + .0722 * Channel(c.B);
        }
        double first = Light(a), second = Light(b); return (Math.Max(first, second) + .05) / (Math.Min(first, second) + .05);
    }
    private static void DialogProcess()
    {
        // Owner-drawn ComboBox creation uses WinForms' native parking window.
        // Prior shutdown scenarios dispose its thread context; use the same fresh
        // application boundary as a real launch, without changing production controls.
        var start = new ProcessStartInfo(Environment.ProcessPath!)
        { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
        if (string.Equals(System.IO.Path.GetFileNameWithoutExtension(Environment.ProcessPath), "dotnet", StringComparison.OrdinalIgnoreCase))
            start.ArgumentList.Add(typeof(RozcestnikThemeTests).Assembly.Location);
        start.ArgumentList.Add("--rozcestnik-dialogs");
        using Process child = Process.Start(start)!;
        Task<string> output = child.StandardOutput.ReadToEndAsync(), error = child.StandardError.ReadToEndAsync();
        Check(child.WaitForExit(45000), "Dialog child process timed out");
        Check(child.ExitCode == 0, output.GetAwaiter().GetResult() + error.GetAwaiter().GetResult());
    }
    public static void Dialogs()
    {
        using var session = new Session(HubTheme.Dark, 4);
        Form[] dialogs = [new LinkItemDialog(session.Data.Groups),
            new SettingsDialog(ItemViewMode.Tiles, LinkSortMode.NameAscending, session.Path),
            new GroupManagerDialog(session.Data.Groups, session.Data.Links),
            new BulkLinkImportDialog([new("Test", "test.txt", ItemIconType.File)], session.Data.Groups, LinkGroups.WorkId),
            new GroupReassignmentDialog("Test", 2, session.Data.Groups),
            new ChangelogDialog("# Přehled\n## Verze\n- Důležitý text\nDalší `ukázka`.")];
        try
        {
            foreach (Form dialog in dialogs)
            {
                UiTheme.Follow(dialog, session.View); dialog.Show(session.Shell);
                foreach (HubTheme theme in new[] { HubTheme.Light, HubTheme.Dark })
                {
                    session.Shell.SetTheme(theme); ModulePalette palette = ModulePalette.For(theme);
                    Check(Same(dialog.BackColor, palette.Canvas), "Dialog canvas stale: " + dialog.GetType().Name);
                    foreach (Control input in Descendants(dialog).Where(control => control is TextBoxBase or ComboBox or ListBox))
                        Check(Same(input.BackColor, palette.Surface) && Ratio(input.ForeColor, input.BackColor) >= 4.5,
                            $"Unreadable input: {dialog.GetType().Name}/{input.GetType().Name}, {theme}, back={input.BackColor}, fore={input.ForeColor}, expected={palette.Surface}, ratio={Ratio(input.ForeColor, input.BackColor)}");
                    foreach (FieldSurface field in Descendants(dialog).OfType<FieldSurface>())
                        Check(Same(field.BackColor, palette.Surface), "Input wrapper stale");
                    foreach (PillLabel pill in Descendants(dialog).OfType<PillLabel>())
                        Check(Same(pill.FillColor, palette.AccentSoft) && Ratio(pill.ForeColor, pill.FillColor) >= 4.5, "Dialog badge stale or low contrast");
                    if (dialog is ChangelogDialog changelog)
                    {
                        changelog.ContentBox.Select(0, 1);
                        Check(Same(changelog.ContentBox.SelectionColor, palette.Text), "Formatted rich text stale");
                    }
                    using var bitmap = new Bitmap(dialog.Width, dialog.Height); dialog.DrawToBitmap(bitmap, new Rectangle(Point.Empty, bitmap.Size));
                }
                dialog.Close();
            }
            using var menu = new ContextMenuStrip(); UiTheme.StyleContextMenu(menu, session.View);
            menu.Items.Add("Otevřít");
            foreach (HubTheme theme in new[] { HubTheme.Light, HubTheme.Dark })
            {
                session.Shell.SetTheme(theme); ModulePalette p = ModulePalette.For(theme);
                Check(Same(menu.BackColor, p.Surface) && Same(menu.Items[0].ForeColor, p.Text), "Menu palette stale");
                var table = ((ToolStripProfessionalRenderer)menu.Renderer).ColorTable;
                Check(Same(table.MenuItemSelected, p.AccentSoft), "Menu hover stale");
            }
        }
        finally { foreach (Form dialog in dialogs) dialog.Dispose(); }
    }
    private static void Metadata()
    {
        using var started = new ManualResetEventSlim(); using var release = new ManualResetEventSlim(); int calls = 0;
        var result = new FolderMetadata(2, 3, 4096, true, false);
        var provider = new FolderMetadataProvider((_, _) => { Interlocked.Increment(ref calls); started.Set(); release.Wait(); return result; }, TimeProvider.System, _ => false);
        using var session = new Session(HubTheme.Dark, 2, provider, folders: true);
        try
        {
            Pump(() => started.IsSet);
            int generation = Field<int>(session.View, "_displayGeneration");
            foreach (HubTheme theme in new[] { HubTheme.Light, HubTheme.Dark, HubTheme.Light }) session.Shell.SetTheme(theme);
            Check(calls == 1 && generation == Field<int>(session.View, "_displayGeneration"), "Theme restarted scans");
            release.Set();
            Pump(() => Field<IList>(session.View, "_displayedItemControls").OfType<ItemCard>().Any(card => card.MetadataText == FolderMetadataFormatter.Format(result)));
        }
        finally { release.Set(); }
    }
    private static void SaveAndClose()
    {
        using var session = new Session(HubTheme.Dark, 4);
        for (int i = 0; i < 6; i++) session.Shell.SetTheme(i % 2 == 0 ? HubTheme.Light : HubTheme.Dark);
        session.Data.Links[0].Name = "Uložená úprava";
        Check(Field<LinkStore>(session.View, "_linkStore").TrySave(session.Data, out _), "Save failed after theme changes");
        session.Shell.ShowHome(); session.Shell.OpenModule("Rozcestnik");
        Check(ReferenceEquals(session.View, session.Module.Screen), "Navigation recreated module");
        AppData loaded = new LinkStore(session.Path).LoadOrCreate().Data!;
        Check(loaded.SchemaVersion == 4 && loaded.Links[0].Name == "Uložená úprava", "Schema/data changed");
        session.Shell.Close(); Pump(() => session.Shell.IsDisposed);
        Check(session.View.IsDisposed, "Module not safely released");
    }
    [DllImport("user32.dll")][return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PrintWindow(nint window, nint context, uint flags);
    private static void Capture(string directory)
    {
        using var session = new Session(HubTheme.Dark, 6, sample: true);
        session.Shell.Size = new Size(1280, 920);
        Directory.CreateDirectory(directory);
        foreach (HubTheme theme in new[] { HubTheme.Dark, HubTheme.Light })
        {
            session.Shell.SetTheme(theme); session.Shell.Refresh(); Application.DoEvents();
            SaveCapture(session.Shell, System.IO.Path.Combine(directory, "rozcestnik-" + theme.ToString().ToLowerInvariant() + ".png"));
        }
    }

    private static void SaveCapture(Form window, string path)
    {
        using var bitmap = new Bitmap(window.ClientSize.Width, window.ClientSize.Height);
        using (Graphics g = Graphics.FromImage(bitmap))
        {
            nint context = g.GetHdc();
            try { Check(PrintWindow(window.Handle, context, 3), "Window capture failed"); }
            finally { g.ReleaseHdc(context); }
        }
        bitmap.Save(path, ImageFormat.Png);
    }
    private sealed class Session : IDisposable
    {
        private readonly string _root = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "RadimHub-theme-" + Guid.NewGuid().ToString("N"));
        public string Path => System.IO.Path.Combine(_root, "links.json");
        public TaskService Tasks { get; } = new();
        public RozcestnikModule Module { get; }
        public ModuleHost Host { get; }
        public MainForm Shell { get; }
        public Form1 View { get; }
        public AppData Data { get; }
        public Session(HubTheme theme, int count, FolderMetadataProvider? provider = null, bool folders = false, bool sample = false)
        {
            Directory.CreateDirectory(_root); RozcestnikIntegrationTests.CreateFile(Path);
            var store = new LinkStore(Path); AppData data = store.LoadOrCreate().Data!;
            string[] names = ["Dokumentace", "Projektové poznámky", "Pracovní soubory", "Kalendář týmu", "Podklady k projektu", "Archiv"];
            data.Links = Enumerable.Range(0, count).Select(index => LinkItem.Create(sample ? names[index % names.Length] : $"Položka {index:00}",
                folders ? System.IO.Path.Combine(_root, "folder") : sample ? @"Projekty\" + names[index % names.Length] + ".pdf" : System.IO.Path.Combine(_root, "item-" + index + ".txt"),
                index % 2 == 0 ? LinkGroups.WorkId : data.Groups[1].Id, folders ? ItemIconType.Folder : ItemIconType.File,
                ItemColorPalette.All[index % ItemColorPalette.All.Count].Id)).ToList();
            data.Links.ForEach(item => item.Favorite = true);
            Check(store.TrySave(data, out _), "Fixture save failed");
            Module = provider is null ? new RozcestnikModule(Path) : new RozcestnikModule(Path, provider);
            Host = new ModuleHost([Module], new(_root), Tasks); Shell = new MainForm(Host, Tasks, new(System.IO.Path.Combine(_root, "shell")));
            Shell.SetTheme(theme); Shell.Show(); Shell.OpenModule("Rozcestnik"); View = (Form1)Module.Screen;
            Data = Field<AppData>(View, "_appData");
        }
        public void Dispose()
        {
            if (!Shell.IsDisposed) { Shell.Close(); Pump(() => Shell.IsDisposed); }
            Shell.Dispose(); Host.Dispose(); Module.Dispose(); Tasks.Dispose(); Directory.Delete(_root, true);
        }
    }
}
