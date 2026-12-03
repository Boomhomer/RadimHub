using System.Diagnostics;
using System.Reflection;
using RadimHub.Contracts;
using RadimHub.Controls;
using RadimHub.Core;
using RadimHub.Modules.ImageConverter;
using RadimHub.Modules.Rozcestnik;
using RadimHub.Modules.XmlFeedExplorer;
using RadimHub.Shell;
using RadimHub.Shell.UI;

internal static class ModuleLayoutTests
{
    private static readonly string[] Ids = ["Rozcestnik", "ImageConverter", "XmlFeedExplorer"];

    public static void Register(Action<string, Action> run)
    {
        run("F1.1: shared brand, sidebar content and module switching", Integrations);
        run("F1.1: sidebar geometry at minimum, maximized and 100/125/150/200 percent", Geometry);
        run("F1.1: navigation contrast, wrapping, hover, focus, disabled and Space", NavigationStates);
        run("Rozcestnik: group management button fits above navigation", GroupSpacing);
    }

    public static void GroupSpacing()
    {
        using var session = new Session(linksOnly: true);
        var shell = session.Shell;
        shell.OpenModule(Ids[0]);
        var view = session.Views[0];
        var manage = Descendants(view).Single(control => control.AccessibleName == "Spravovat skupiny");
        var stack = Descendants(view).OfType<ModuleSidebarStack>().Single();
        var firstGroup = stack.Controls.OfType<ModuleNavigationItem>().First();
        shell.Size = shell.MinimumSize;

        float previous = 1;
        foreach (float scale in new[] { 1f, 1.25f, 1.5f, 2f })
        {
            if (scale != 1)
            {
                shell.ClientSize = new((int)(1100 * scale), (int)(640 * scale));
                view.Scale(new SizeF(scale / previous, scale / previous));
            }
            previous = scale;
            foreach (HubTheme theme in Enum.GetValues<HubTheme>())
            {
                shell.SetTheme(theme);
                Application.DoEvents();
                Rectangle button = view.RectangleToClient(manage.RectangleToScreen(manage.ClientRectangle));
                Rectangle group = view.RectangleToClient(firstGroup.RectangleToScreen(firstGroup.ClientRectangle));
                Check(manage.Parent!.ClientRectangle.Contains(manage.Bounds) &&
                    manage.Height >= ControlTokens.Height * scale - 3, "Group management button is clipped");
                Check(group.Top - button.Bottom >= 2 * ModuleLayoutTokens.NavigationGap * scale - 2,
                    "Group navigation is too close to the group management button");
            }
        }
    }

    private static void Integrations()
    {
        using var session = new Session();
        var shell = session.Shell;
        var cards = Descendants(shell).OfType<ModuleCard>().ToArray();
        Check(cards.Select(card => card.Module.Id).SequenceEqual(Ids), "Module registration");
        foreach (var card in cards)
        {
            shell.ShowHome();
            card.PerformClick();
            Check(shell.ActiveModuleId == card.Module.Id, "Opening " + card.Module.Id);
        }

        var links = session.Views[0];
        var groups = Descendants(links).OfType<ModuleSidebarStack>().Single();
        shell.OpenModule(Ids[0]);
        var group = groups.Controls.OfType<ModuleNavigationItem>().Single(item => (string?)item.Tag == "work");
        group.PerformClick();
        Check(group.IsSelected && groups.Controls.OfType<ModuleNavigationItem>().Count(item => item.IsSelected) == 1,
            "The links group did not switch");
        Check(Descendants(links).Any(c => c.AccessibleName == "Spravovat skupiny") &&
              Descendants(links).OfType<ModuleNavigationItem>().Any(c => c.Text == "Nastavení"), "Links actions are missing");

        var converter = session.Views[1];
        shell.OpenModule(Ids[1]);
        var basic = Descendants(converter).OfType<ModuleSidebarStack>().Single();
        foreach (string name in new[] { "OutputFormat", "Quality", "OutputLocation", "OutputDirectory", "OutputLocationSummary", "AdvancedSettings" })
            Check(Find(converter, name).AccessibleName is { Length: > 0 }, "Missing converter sidebar control " + name);
        Check(basic.Controls.Contains(Find(converter, "OutputFormat")) &&
              !Descendants(converter).OfType<ModuleNavigationItem>().Any(), "Converter sidebar no longer contains its existing settings");
        int currentFormat = ((ComboBox)Find(converter, "OutputFormat")).SelectedIndex;

        var xml = session.Views[2];
        shell.OpenModule(Ids[2]);
        var nav = Descendants(xml).OfType<ModuleNavigationItem>().ToArray();
        Check(nav.Select(item => item.Text).SequenceEqual(["Přehled", "Knihovna", "Prohlížeč XML", "Mapování", "Vyhledávání", "Analýza", "Úlohy"]),
            "XML navigation order");
        nav[2].PerformClick();
        Check(nav[2].IsSelected && Descendants(xml).Any(item => item.Visible && item.Name == "ViewerOpenFile"), "XML viewer section selection");

        var views = session.Views;
        var headers = views.Select(view => Descendants(view).OfType<ModuleBrandHeader>().Single()).ToArray();
        foreach (HubTheme theme in Enum.GetValues<HubTheme>())
        {
            shell.SetTheme(theme);
            for (int i = 0; i < Ids.Length; i++)
            {
                shell.OpenModule(Ids[i]);
                Check(ReferenceEquals(session.Views[i], views[i]) &&
                      ReferenceEquals(Descendants(views[i]).OfType<ModuleBrandHeader>().Single(), headers[i]), "Theme rebuilt a workspace");
                AssertBrand(views[i], 1, theme);
            }
            Check(group.IsSelected && nav[2].IsSelected && ((ComboBox)Find(converter, "OutputFormat")).SelectedIndex == currentFormat,
                "Theme or module switching changed sidebar state");
        }
    }

    private static void Geometry()
    {
        using var session = new Session();
        var shell = session.Shell;
        for (int i = 0; i < Ids.Length; i++)
        {
            shell.OpenModule(Ids[i]);
            shell.SetTheme(HubTheme.Dark);
            UserControl view = session.Views[i];
            shell.Size = shell.MinimumSize;
            Application.DoEvents();
            AssertBrand(view, 1, HubTheme.Dark);
            AssertViewport(view);
            shell.WindowState = FormWindowState.Maximized;
            Application.DoEvents();
            AssertBrand(view, 1, HubTheme.Dark);
            AssertViewport(view);
            shell.WindowState = FormWindowState.Normal;
            shell.ClientSize = new(1220, 760);
            float previous = 1;
            foreach (float scale in new[] { 1f, 1.25f, 1.5f, 2f })
            {
                shell.ClientSize = new((int)(1220 * scale), (int)(760 * scale));
                view.Scale(new SizeF(scale / previous, scale / previous));
                previous = scale;
                foreach (HubTheme theme in Enum.GetValues<HubTheme>())
                {
                    shell.SetTheme(theme);
                    Application.DoEvents();
                    AssertBrand(view, scale, theme);
                    AssertViewport(view);
                }
            }
            view.Scale(new SizeF(1 / previous, 1 / previous));
        }
    }

    private static void AssertBrand(Control view, float scale, HubTheme theme)
    {
        var sidebar = Descendants(view).OfType<ModuleSidebar>().Single();
        var header = Descendants(sidebar).OfType<ModuleBrandHeader>().Single();
        var artwork = Find(header, "ModuleBrandArtwork");
        var title = (Label)Find(header, "ModuleBrandTitle");
        Check(Math.Abs(sidebar.Width - ModuleLayoutTokens.SidebarWidth * scale) <= 3, "Sidebar width");
        Check(Math.Abs(artwork.Height - ModuleLayoutTokens.ArtworkHeight * scale) <= 3, "Artwork viewport height");
        Check(!artwork.TabStop && artwork.AccessibilityObject.Role == AccessibleRole.Graphic && artwork.BackgroundImage is null,
            "Artwork accessibility or vector source");
        Check(header.ClientRectangle.Contains(artwork.Bounds) && artwork.Bottom < title.Top, "Artwork overlaps the title");
        Color surface = ControlTokens.For(theme == HubTheme.Dark).Panel;
        Check(header.BackColor == surface && artwork.BackColor == surface, "Sidebar surface does not follow the theme");
        foreach (Label label in header.Controls.OfType<Label>())
        {
            Check(header.ClientRectangle.Contains(label.Bounds) && !artwork.Bounds.IntersectsWith(label.Bounds) &&
                  label.Width >= label.GetPreferredSize(Size.Empty).Width, "Brand label is clipped or overlaps the artwork");
            Check(Ratio(label.ForeColor, surface) >= 4.5, "Brand text contrast");
        }
        using var bitmap = Render(artwork);
        int painted = 0;
        for (int y = 0; y < bitmap.Height; y += 2)
        for (int x = 0; x < bitmap.Width; x += 2)
            if (bitmap.GetPixel(x, y).ToArgb() != surface.ToArgb()) painted++;
        Check(painted > 100 * scale * scale, "Artwork is blank or too small");
    }

    private static void AssertViewport(Control view)
    {
        var sidebar = Descendants(view).OfType<ModuleSidebar>().Single();
        var stack = Descendants(sidebar).OfType<ModuleSidebarStack>().Single();
        Check(!stack.HorizontalScroll.Visible, "Sidebar has horizontal overflow");
        foreach (Control child in stack.Controls)
            if (child.Visible)
                Check(child.Left >= 0 && child.Right <= stack.ClientSize.Width, $"Sidebar content clipped: {child.Name} {child.Text}");
        if (stack.VerticalScroll.Visible)
        {
            var last = stack.Controls.Cast<Control>().Last(c => c.Visible);
            stack.ScrollControlIntoView(last);
            Check(last.Bottom <= stack.ClientSize.Height, "The last sidebar item cannot be reached by scrolling");
            stack.AutoScrollPosition = Point.Empty;
        }
    }

    private static void NavigationStates()
    {
        const string label = "Podklady ke společným projektům";
        using var window = new Form { ClientSize = new(420, 260), StartPosition = FormStartPosition.CenterScreen };
        var stack = new ModuleSidebarStack();
        using var sidebar = new ModuleSidebar(new ModuleBrandHeader("Rozcestnik", "Rozcestník"), stack)
            { Dock = DockStyle.Left, Width = ModuleLayoutTokens.SidebarWidth };
        using var item = new ModuleNavigationItem(label, "\uE8B7");
        using var other = new Button { Text = "Další", Location = new(260, 40) };
        stack.Controls.Add(item);
        window.Controls.AddRange([other, sidebar]);
        window.Show();
        Application.DoEvents();
        Check(item.AccessibilityObject.Name == label && item.AccessibilityObject.Role == AccessibleRole.PushButton, "Navigation accessibility");
        Check(TextRenderer.MeasureText(label, item.Font).Width > item.Width - 55, "Navigation fixture should wrap");
        int clicked = 0;
        item.Click += (_, _) => clicked++;

        foreach (bool dark in new[] { true, false })
        foreach (string id in Ids)
        {
            sidebar.ApplyTheme(dark);
            item.ApplyTheme(id, dark);
            other.Focus();
            using var normal = Render(item);
            Invoke(item, "OnMouseEnter", EventArgs.Empty);
            using var hover = Render(item);
            Check(Changed(normal, hover, new(0, 0, item.Width, item.Height)) > 30, "Hover does not repaint navigation");
            Check(Ratio(item.ForeColor, hover.GetPixel(item.Width - 9, item.Height / 2)) >= 4.5, "Hover text contrast");
            Invoke(item, "OnMouseLeave", EventArgs.Empty);

            item.IsSelected = true;
            using var selected = Render(item);
            Check(item.AccessibleDescription == "Aktivní sekce" && selected.GetPixel(5, item.Height / 2) != normal.GetPixel(5, item.Height / 2),
                "Selected item lacks an announced marker");
            Check(Ratio(item.ForeColor, selected.GetPixel(item.Width - 9, item.Height / 2)) >= 4.5, "Selected text contrast");
            Check(Ratio(selected.GetPixel(5, item.Height / 2), selected.GetPixel(item.Width - 9, item.Height / 2)) >= 3,
                "Selection marker contrast");
            Check(item.Focus(), "Navigation cannot take keyboard focus");
            using var focused = Render(item);
            Check(Changed(selected, focused, new(0, 0, item.Width, item.Height)) > 12, "Focus lacks a visible edge");
            Invoke(item, "OnKeyDown", new KeyEventArgs(Keys.Space));
            Invoke(item, "OnKeyUp", new KeyEventArgs(Keys.Space));
            Check(clicked > 0, "Space did not activate navigation");
            clicked = 0;

            item.Enabled = false;
            using var disabled = Render(item);
            item.PerformClick();
            Check(!item.CanSelect && clicked == 0 && Changed(selected, disabled, new(0, 0, item.Width, item.Height)) > 12,
                "Disabled navigation still accepts focus or does not dim its content");
            item.Enabled = true;
            item.IsSelected = false;
        }
    }

    private static void Invoke(Control control, string method, EventArgs args) =>
        typeof(Control).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(control, [args]);

    private static int Changed(Bitmap before, Bitmap after, Rectangle area)
    {
        int result = 0;
        for (int y = area.Top; y < area.Bottom; y++)
        for (int x = area.Left; x < area.Right; x++)
            if (before.GetPixel(x, y) != after.GetPixel(x, y)) result++;
        return result;
    }

    private static Bitmap Render(Control control)
    {
        var bitmap = new Bitmap(control.Width, control.Height);
        control.DrawToBitmap(bitmap, control.ClientRectangle);
        return bitmap;
    }

    private static double Ratio(Color first, Color second)
    {
        static double Channel(byte value)
        {
            double n = value / 255d;
            return n <= .04045 ? n / 12.92 : Math.Pow((n + .055) / 1.055, 2.4);
        }
        static double Light(Color color) => .2126 * Channel(color.R) + .7152 * Channel(color.G) + .0722 * Channel(color.B);
        double a = Light(first), b = Light(second);
        return (Math.Max(a, b) + .05) / (Math.Min(a, b) + .05);
    }

    private static IEnumerable<Control> Descendants(Control root) => root.Controls.Cast<Control>()
        .SelectMany(child => new[] { child }.Concat(Descendants(child)));
    private static Control Find(Control root, string name) => Descendants(root).Single(control => control.Name == name);
    private static void Check(bool value, string message) { if (!value) throw new InvalidOperationException(message); }

    private sealed class Session : IDisposable
    {
        private readonly IModule[] _modules;
        public MainForm Shell { get; }
        public UserControl[] Views => _modules.Select(module => module.Screen).ToArray();

        public Session(bool linksOnly = false)
        {
            string root = Path.GetFullPath(Path.Combine("artifacts", "xml-feed-explorer-f1-1", "test-data", Guid.NewGuid().ToString("N")));
            Directory.CreateDirectory(root);
            string links = Path.Combine(root, "links.json");
            RozcestnikIntegrationTests.CreateFile(links);
            var linksModule = new RozcestnikModule(links);
            _modules = linksOnly ? [linksModule] : [linksModule, new ImageConverterModule(), new XmlFeedExplorerModule()];
            var tasks = new TaskService();
            var paths = new HubPaths(root);
            Shell = new MainForm(new ModuleHost(_modules, paths, tasks), tasks, new ShellSettingsStore(paths.ShellDirectory));
            Shell.Show();
            Shell.ClientSize = new(1220, 760);
            foreach (IModule module in _modules) Shell.OpenModule(module.Info.Id);
            Shell.ShowHome();
            Application.DoEvents();
        }

        public void Dispose()
        {
            Shell.Close();
            var timer = Stopwatch.StartNew();
            while (!Shell.IsDisposed && timer.Elapsed < TimeSpan.FromMilliseconds(5000))
            {
                Application.DoEvents();
                Thread.Sleep(5);
            }
            Check(Shell.IsDisposed, "Test window did not close");
        }
    }
}
