using System.Diagnostics;
using System.Drawing.Imaging;
using System.Reflection;
using System.Runtime.InteropServices;
using RadimHub.Contracts;
using RadimHub.Controls;
using RadimHub.Core;
using RadimHub.Modules.ImageConverter;
using RadimHub.Modules.Rozcestnik;
using RadimHub.Modules.XmlFeedExplorer;
using RadimHub.Shell;
using RadimHub.Shell.UI;
using Rozcestnik;

internal static class ModuleDesignTests
{
    public static void Register(Action<string, Action> run, bool ui, string? screenshots = null)
    {
        if (!ui)
        {
            run("Module identity: single shared profiles, fallback and assembly boundaries", Profiles);
            run("Module identity: compact geometry, contrast and 100/125/150/200 percent rendering", Dpi);
            ArtworkRegressionTests.Register(run);
            return;
        }
        run("UI: sidebar uses accessible vector artwork, title, caption and original tray icon", Sidebar);
        run("UI: module identity follows themes without rebuilding workspace or changing data", State);
        run("UI: sidebar mark, labels and navigation fit minimum and wide windows", Layout);
        run("UI: the network has a separate area above readable sidebar text", Illustration);
        WorkspaceBackdropTests.Register(run, screenshots);
        if (screenshots is not null) run("UI: actual sidebar, workspace and home card captures", () => Screenshots(screenshots));
    }
    private static void Check(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    private static T Field<T>(object target, string name) => (T)target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(target)!;
    private static IEnumerable<Control> Descendants(Control root) => root.Controls.Cast<Control>()
        .SelectMany(child => new[] { child }.Concat(Descendants(child)));
    private static void Pump(Func<bool> condition)
    {
        var watch = Stopwatch.StartNew();
        while (!condition())
        { Check(watch.Elapsed < TimeSpan.FromSeconds(12), "Module design UI timeout"); Application.DoEvents(); Thread.Sleep(3); }
        Application.DoEvents();
    }
    private static readonly Assembly[] Consumers = [typeof(MainForm).Assembly, typeof(RozcestnikModule).Assembly,
        typeof(ImageConverterModule).Assembly, typeof(XmlFeedExplorerModule).Assembly];
    // Inspect each private compiled copy: shared presentation code does not need a
    // new public API or friend access from Shell just to support verification.
    private static Type IdentityType(Assembly assembly) => assembly.GetType("RadimHub.VisualIdentity.ModuleIdentity", throwOnError: true)!;
    private static object Identity(Assembly assembly, string id) => IdentityType(assembly).GetMethod("For")!.Invoke(null, [id])!;
    private static Color ColorOf(object identity, string property) => (Color)identity.GetType().GetProperty(property)!.GetValue(identity)!;
    private static void Profiles()
    {
        foreach (Assembly assembly in Consumers)
        {
            Check(!IdentityType(assembly).IsPublic, "Shared implementation leaked into public module API");
            foreach (string id in new[] { "Rozcestnik", "ImageConverter", "XmlFeedExplorer", "FutureModule" })
            {
                object identity = Identity(assembly, id); ModuleVisualProfile shell = ModuleVisualProfile.For(id);
                Check(ColorOf(identity, "Accent") == shell.Accent && ColorOf(identity, "Highlight") == shell.Highlight &&
                    ColorOf(identity, "LightInk") == shell.LightInk && ColorOf(identity, "LightAccent") == shell.LightAccent, "Shell and module colors diverged: " + id);
                Check(identity.GetType().GetProperty("Motif")!.GetValue(identity)!.ToString() == shell.Artwork.ToString(), "Motif diverged");
            }
        }
        Check(!typeof(RozcestnikModule).Assembly.GetReferencedAssemblies().Any(name => name.Name == "RadimHub.Shell"), "Module depends on Shell");
        Check(ModuleVisualProfile.For("FutureModule").Artwork == ModuleArtwork.Workspace, "Missing unknown-module fallback");
    }
    private static Bitmap Draw(Assembly assembly, string id, bool dark, float scale)
    {
        int extent = (int)Math.Ceiling(44 * scale);
        var bitmap = new Bitmap(extent, extent);
        using Graphics g = Graphics.FromImage(bitmap);
        g.Clear(ControlTokens.For(dark).Panel);
        object profile = Identity(assembly, id); Type type = profile.GetType();
        Color ink = (Color)type.GetMethod("Ink")!.Invoke(profile, [dark])!;
        Color accent = (Color)type.GetMethod("AccentFor")!.Invoke(profile, [dark])!;
        assembly.GetType("RadimHub.VisualIdentity.ModuleArtworkDrawing", true)!.GetMethod("DrawCompact")!.Invoke(null,
            [g, new RectangleF(4 * scale, 4 * scale, 36 * scale, 36 * scale), type.GetProperty("Motif")!.GetValue(profile)!, ink, accent]);
        return bitmap;
    }
    private static void Dpi()
    {
        foreach (float scale in new[] { 1f, 1.25f, 1.5f, 2f })
        foreach (bool dark in new[] { true, false })
        foreach (string id in new[] { "Rozcestnik", "ImageConverter", "XmlFeedExplorer", "FutureModule" })
        {
            using Bitmap shell = Draw(Consumers[0], id, dark, scale);
            using Bitmap module = Draw(id == "XmlFeedExplorer" ? Consumers[3] : Consumers[1], id, dark, scale);
            Color background = ControlTokens.For(dark).Panel;
            object profile = Identity(Consumers[1], id);
            Color ink = (Color)profile.GetType().GetMethod("Ink")!.Invoke(profile, [dark])!;
            Color accent = (Color)profile.GetType().GetMethod("AccentFor")!.Invoke(profile, [dark])!;
            Check(Ratio(ink, background) >= 4.5 && Ratio(accent, background) >= 3, "Insufficient compact mark contrast: " + id);
            int painted = 0;
            for (int y = 0; y < shell.Height; y++)
            for (int x = 0; x < shell.Width; x++)
            {
                Color pixel = shell.GetPixel(x, y);
                Check(pixel.ToArgb() == module.GetPixel(x, y).ToArgb(), "Shared compact geometry differs between consumers");
                if (pixel.ToArgb() != background.ToArgb()) painted++;
                if (x < 3 * scale || y < 3 * scale || x >= 41 * scale || y >= 41 * scale)
                    Check(pixel.ToArgb() == background.ToArgb(), "Compact mark exceeds its padded bounds");
            }
            Check(painted > 100 * scale * scale, "Compact mark disappeared at DPI scale " + scale);
            if (id == "Rozcestnik")
            {
                // The compass features must remain distinguishable at the smallest supported
                // size, not merely produce some non-background pixels (RN-05).
                Type geometryType = Consumers[1].GetType("RadimHub.VisualIdentity.CompassGeometry", true)!;
                object geometry = geometryType.GetProperty("Default")!.GetValue(null)!;
                T Value<T>(string name) => (T)geometryType.GetProperty(name)!.GetValue(geometry)!;
                RectangleF frame = Value<RectangleF>("CompactFrame");
                PointF OnDial(float degrees, float radius) => (PointF)geometryType.GetMethod("OnDial")!.Invoke(geometry, [degrees, radius])!;
                Point Device(PointF point) => new((int)((4 + 36 * (point.X - frame.X) / frame.Width) * scale),
                    (int)((4 + 36 * (point.Y - frame.Y) / frame.Height) * scale));
                bool Near(PointF point, Func<Color, bool> match)
                {
                    Point center = Device(point);
                    for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++)
                        if (match(shell.GetPixel(center.X + dx, center.Y + dy))) return true;
                    return false;
                }
                bool Close(Color pixel, Color target) => Math.Abs(pixel.R - target.R) + Math.Abs(pixel.G - target.G) + Math.Abs(pixel.B - target.B) <= 60;
                float radius = Value<float>("Radius"), angle = Value<float>("NeedleAngle"), needle = Value<float>("Needle");
                // SET-R17 (approved at SET-RELEASE): the north half is filled with the Key1 → Key2 gradient of the theme, not
                // with the plain accent; a pixel must lie within 60 (sum of channel differences) of that gradient and keep a
                // contrast of at least 3:1 to the background.
                Type paletteType = Consumers[1].GetType("RadimHub.VisualIdentity.ArtworkPalette", true)!;
                object palette = paletteType.GetMethod("For")!.Invoke(null, [profile.GetType().GetProperty("Motif")!.GetValue(profile)!, dark])!;
                Color key1 = (Color)paletteType.GetProperty("Key1")!.GetValue(palette)!, key2 = (Color)paletteType.GetProperty("Key2")!.GetValue(palette)!;
                bool OnKey(Color pixel)
                {
                    float dr = key2.R - key1.R, dg = key2.G - key1.G, db = key2.B - key1.B, length = dr * dr + dg * dg + db * db;
                    float t = length == 0 ? 0 : Math.Clamp(((pixel.R - key1.R) * dr + (pixel.G - key1.G) * dg + (pixel.B - key1.B) * db) / length, 0, 1);
                    float distance = Math.Abs(pixel.R - (key1.R + t * dr)) + Math.Abs(pixel.G - (key1.G + t * dg)) + Math.Abs(pixel.B - (key1.B + t * db));
                    return distance <= 60 && Ratio(pixel, background) >= 3;
                }
                Check(Near(OnDial(angle, needle * .5f), OnKey), "The north half of the needle lost its fill at " + scale);
                foreach (float rim in new[] { 135f, 225f, 315f })
                {
                    Check(Near(OnDial(rim, radius), pixel => Close(pixel, ink)), "The dial rim is not readable at " + scale);
                    // 225 degrees is the tail of the needle; across the needle the dial must stay open.
                    if (rim != 225) Check(!Near(OnDial(rim, radius * .55f), pixel => Close(pixel, ink)), "The dial merged with the needle at " + scale);
                }
                object course = ((System.Collections.IEnumerable)Value<object>("Traces")).Cast<object>()
                    .Single(trace => (bool)trace.GetType().GetProperty("Primary")!.GetValue(trace)!);
                var points = (IReadOnlyList<PointF>)course.GetType().GetProperty("Points")!.GetValue(course)!;
                Check(Near(new PointF((points[0].X + points[1].X) / 2, points[0].Y), pixel => Close(pixel, ink)), "The course lost its trace at " + scale);
            }
        }
    }
    private static double Ratio(Color first, Color second)
    {
        double Light(Color color)
        {
            double Channel(byte value) { double n = value / 255d; return n <= .04045 ? n / 12.92 : Math.Pow((n + .055) / 1.055, 2.4); }
            return .2126 * Channel(color.R) + .7152 * Channel(color.G) + .0722 * Channel(color.B);
        }
        double a = Light(first), b = Light(second); return (Math.Max(a, b) + .05) / (Math.Min(a, b) + .05);
    }
    private static void Sidebar()
    {
        using var session = new Session();
        Control mark = session.Mark; Control header = mark.Parent!;
        Check(!Descendants(header).OfType<PictureBox>().Any(), "Historical sidebar bitmap is still shown");
        Check(typeof(Form1).GetField("_applicationLogo", BindingFlags.Instance | BindingFlags.NonPublic) is null, "Sidebar still loads an unused historical bitmap");
        Check(Descendants(header).OfType<Label>().Any(label => label.Text == "Pathfinder") &&
            Descendants(header).OfType<Label>().Any(label => label.Text == "Vše důležité po ruce"), "Brand text changed");
        Check(!mark.TabStop && mark.AccessibilityObject.Role == AccessibleRole.Graphic && mark.AccessibleName!.Contains("Pathfinder"), "Mark is not accessible");
        using Icon original = AppIcon.Create(); using Bitmap expected = original.ToBitmap();
        using Bitmap retained = Field<Icon>(session.View, "_applicationIcon").ToBitmap();
        Check(Equal(expected, retained), "Original module/tray icon changed");
        string version = ComponentVersion.Of(typeof(RozcestnikModule));
        using Bitmap legacyResource = AppIcon.CreateBitmap();
        Check(legacyResource.Width > 0, "Other users lost the historical embedded resource");
        foreach (HubTheme theme in new[] { HubTheme.Dark, HubTheme.Light })
        {
            session.Shell.SetTheme(theme);
            Check(session.Module.Info.Version == version, "Module version differs from assembly metadata");
            session.Shell.ShowHome();
            ModuleCard card = Descendants(session.Shell).OfType<ModuleCard>().Single(item => item.Module.Id == "Rozcestnik");
            Check(card.Module.Version == version && card.AccessibleDescription!.Contains($"Verze {version}"), "Home card version is stale");
            card.PerformClick();
            HubHeader headerBar = Descendants(session.Shell).OfType<HubHeader>().Single();
            // RN-06: the header has tabs only, the version of the active module is in the status bar.
            HubStatusBar statusBar = Descendants(session.Shell).OfType<HubStatusBar>().Single();
            Check(statusBar.ModuleText == $"Pathfinder · v{version}" && statusBar.Controls["StatusModule"] is { Visible: true, Width: > 0 } &&
                headerBar.AccessibleName == $"Pathfinder, verze {version}", "Displayed module version is stale: " + statusBar.ModuleText);
            Check(ReferenceEquals(mark, session.Mark), "Version display/navigation recreated the artwork");
            Check(mark.BackColor == ControlTokens.For(theme == HubTheme.Dark).Panel,
                "Artwork does not follow the sidebar surface");
            using var rendered = new Bitmap(mark.Width, mark.Height); mark.DrawToBitmap(rendered, mark.ClientRectangle);
            Check(Enumerable.Range(0, rendered.Width).Any(x => rendered.GetPixel(x, rendered.Height / 2).ToArgb() != mark.BackColor.ToArgb()), "Sidebar mark is blank");
        }
    }
    private static bool Equal(Bitmap first, Bitmap second)
    {
        if (first.Size != second.Size) return false;
        for (int y = 0; y < first.Height; y++) for (int x = 0; x < first.Width; x++)
            if (first.GetPixel(x, y).ToArgb() != second.GetPixel(x, y).ToArgb()) return false;
        return true;
    }
    private static void Illustration()
    {
        using var session = new Session();
        Control artwork = session.Mark;
        Control header = artwork.Parent!;
        foreach (HubTheme theme in Enum.GetValues<HubTheme>())
        {
            session.Shell.SetTheme(theme);
            Check(ReferenceEquals(header, session.Mark.Parent), "Theme switch replaced the header");
            foreach (Label label in header.Controls.OfType<Label>())
                Check(!label.Bounds.IntersectsWith(artwork.Bounds) && Ratio(label.ForeColor, header.BackColor) >= 4.5,
                    "Artwork overlaps a header label or its text has low contrast");
        }
    }
    private static void State()
    {
        using var session = new Session();
        Control mark = session.Mark; Form1 view = session.View;
        Control brandPanel = mark.Parent!;
        TextBox search = Field<TextBox>(view, "_searchBox"); search.Text = "Dokumentace";
        FlowLayoutPanel groups = Field<FlowLayoutPanel>(view, "_groupsPanel");
        int generation = Field<int>(view, "_displayGeneration"); Control[] navigation = groups.Controls.Cast<Control>().ToArray();
        byte[] bytes = File.ReadAllBytes(session.Path);
        foreach (HubTheme theme in new[] { HubTheme.Light, HubTheme.Dark, HubTheme.Light })
        {
            session.Shell.SetTheme(theme); session.Shell.ShowHome(); session.Shell.OpenModule("ImageConverter");
            session.Shell.ShowHome(); session.Shell.OpenModule("Rozcestnik");
            Check(ReferenceEquals(view, session.Module.Screen) && ReferenceEquals(mark, session.Mark) && ReferenceEquals(brandPanel, mark.Parent), "Theme/navigation recreated workspace, mark or background");
            Check(search.Text == "Dokumentace" && navigation.SequenceEqual(groups.Controls.Cast<Control>()) && generation == Field<int>(view, "_displayGeneration"), "Identity refresh reset module state");
            Check(bytes.AsSpan().SequenceEqual(File.ReadAllBytes(session.Path)), "Visual change modified links.json");
        }
    }
    private static void Layout()
    {
        using var session = new Session();
        foreach (Size size in new[] { session.Shell.MinimumSize, new Size(1280, 920), new Size(1600, 1000) })
        {
            session.Shell.Size = size; session.Shell.PerformLayout(); Application.DoEvents();
            Control mark = session.Mark; Control header = mark.Parent!;
            Check(header.ClientRectangle.Contains(mark.Bounds), "Sidebar mark clipped");
            foreach (Label label in header.Controls.OfType<Label>())
                Check(header.ClientRectangle.Contains(label.Bounds) && !label.Bounds.IntersectsWith(mark.Bounds), "Sidebar text clipped or overlaps mark");
            var root = session.View.Controls.OfType<TableLayoutPanel>().Single();
            Check(Math.Abs(root.ColumnStyles[0].Width - ModuleLayoutTokens.SidebarWidth * session.View.DeviceDpi / 96f) <= 1, "Sidebar width changed");
            Check(session.View.ClientRectangle.Contains(session.View.RectangleToClient(mark.RectangleToScreen(mark.ClientRectangle))), "Brand is outside the module workspace");
            foreach (string name in new[] { "_searchBox", "_groupsPanel", "_gridViewButton", "_listViewButton", "_condensedViewButton", "_sortButton" })
            {
                Control control = Field<Control>(session.View, name);
                Check(control.Visible && session.View.ClientRectangle.Contains(session.View.RectangleToClient(control.RectangleToScreen(control.ClientRectangle))), "Navigation clipped: " + name);
            }
        }
    }
    internal static Bitmap Capture(Form form, bool pump = true)
    {
        form.Refresh();
        if (pump) Application.DoEvents();
        var bitmap = new Bitmap(form.ClientSize.Width, form.ClientSize.Height);
        using Graphics graphics = Graphics.FromImage(bitmap); nint context = graphics.GetHdc();
        try { Check(PrintWindow(form.Handle, context, 1), "Cannot capture live WinForms window"); }
        finally { graphics.ReleaseHdc(context); }
        return bitmap;
    }
    internal static void ControlSurfaces(string directory)
    {
        Directory.CreateDirectory(directory);
        using var session = new Session();
        var shell = session.Shell;
        shell.ClientSize = new(1120, 740);
        foreach (var theme in new[] { HubTheme.Dark, HubTheme.Light })
        {
            void Save(Form form, string name)
            {
                using var bitmap = Capture(form);
                bitmap.Save(Path.Combine(directory, $"{name}-{theme}.png"), ImageFormat.Png);
            }
            void Detail(Control control, string name)
            {
                using var window = Capture(shell);
                var bounds = shell.RectangleToClient(control.RectangleToScreen(control.ClientRectangle));
                bounds.Inflate(4, 4);
                using var detail = window.Clone(Rectangle.Intersect(bounds, shell.ClientRectangle), PixelFormat.Format32bppArgb);
                detail.Save(Path.Combine(directory, $"{name}-{theme}.png"), ImageFormat.Png);
            }
            shell.SetTheme(theme);
            CheckTextFrames(theme, directory);
            shell.ShowHome();
            Save(shell, "Shell");
            shell.OpenModule("Rozcestnik");
            var search = Descendants(shell).OfType<RadimHub.Controls.FluentTextBox>().First(t => t.Visible);
            search.Focus(); search.SelectAll();
            Save(shell, "Rozcestnik");
            Detail(search, "Input");
            shell.OpenModule("ImageConverter");
            // The output format selector: since SPB-07C.2 the profile selector comes first and stays disabled without a profile library.
            var choice = Descendants(shell).OfType<RadimHub.Controls.FluentComboBox>().First(c => c.Visible && c.Name == "OutputFormat");
            choice.Focus();
            choice.DroppedDown = true;
            Application.DoEvents();
            Check(choice.DroppedDown && choice.Focused, "Focused selector did not open");
            var popup = new ComboInfo { Size = Marshal.SizeOf<ComboInfo>() };
            Check(GetComboBoxInfo(choice.Handle, ref popup), "Missing native popup");
            Check(GetWindowRect(popup.List, out var area), "Missing popup bounds");
            using (var bitmap = new Bitmap(area.Right-area.Left, area.Bottom-area.Top))
            {
                using var g = Graphics.FromImage(bitmap);
                nint dc = g.GetHdc();
                try { Check(PrintWindow(popup.List, dc, 0), "Popup capture failed"); }
                finally { g.ReleaseHdc(dc); }
                bitmap.Save(Path.Combine(directory, $"Combo-menu-{theme}.png"), ImageFormat.Png);
            }
            choice.DroppedDown = false;
            Detail(choice,"Combo");
            Check(!Descendants(shell).OfType<Button>().Single(b => b.Name == "StartBatch").Enabled,
                "Empty workspace must expose the primary action as disabled");
            var slider = Descendants(shell).OfType<RadimHub.Controls.FluentSlider>().Single();
            int initial = slider.Value;
            slider.Focus();
            SendMessage(slider.Handle, 0x100, 0x27, 0); // WM_KEYDOWN, VK_RIGHT
            SendMessage(slider.Handle, 0x101, 0x27, 0);
            Check(slider.Value == initial + slider.SmallChange, "Right arrow did not advance by SmallChange");
            slider.Value = initial;
            int y = slider.Height / 2;
            foreach (var (x, expected) in new[] { (0, slider.Minimum), (slider.Width, slider.Maximum) })
            {
                SendMessage(slider.Handle, 0x201, 1, x | y << 16);
                SendMessage(slider.Handle, 0x202, 0, x | y << 16);
                Check(slider.Value == expected, "Pointer did not reach slider endpoint");
            }
            slider.Value = 50;
            Detail(slider, "Slider");
            using (var pixels = Capture(shell))
            {
                var bounds = shell.RectangleToClient(slider.RectangleToScreen(slider.ClientRectangle));
                int mid = bounds.Top + bounds.Height / 2;
                int trackX = bounds.Left + bounds.Width / 4;
                int thumbX = bounds.Left + bounds.Width / 2 - 1;
                int[] Rows(int x) => Enumerable.Range(bounds.Top, bounds.Height)
                    .Where(row => pixels.GetPixel(x, row).ToArgb() == slider.Accent.ToArgb()).ToArray();
                var rail = Rows(trackX);
                var thumb = Rows(thumbX);
                Check(rail.Length >= 3 && thumb.Length > 0, "Missing active track or thumb");
                Check(thumb.Last() - thumb.First() >= slider.LogicalToDeviceUnits(21), "Thumb too small");
                Check(Math.Abs(thumb.First() + thumb.Last() - rail.First() - rail.Last()) <= 3, "Thumb and rail axes differ");
                Check(pixels.GetPixel(bounds.Right - bounds.Width / 4, mid).ToArgb() != slider.Accent.ToArgb(),
                    "Active and remaining rail are indistinguishable");
            }
            SendMessage(slider.Handle, 0x201, 1, (slider.Width / 2 + 4) | y << 16);
            Check(slider.Value == 50, "Grabbing the thumb off-center changed the value");
            SendMessage(slider.Handle, 0x200, 1, slider.Width | y << 16);
            SendMessage(slider.Handle, 0x202, 0, slider.Width | y << 16);
            Check(slider.Value == slider.Maximum, "Captured drag did not reach the maximum");
            slider.Value = initial;
            slider.Enabled = false;
            Detail(slider, "Slider-disabled");
            slider.Enabled = true;
            var advanced = Descendants(shell).OfType<Button>().Single(b => b.Name == "AdvancedSettings");
            typeof(Control).GetMethod("OnMouseEnter", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(advanced, [EventArgs.Empty]);
            Save(shell, "ImageConverter");
            Detail(advanced,"Button-hover");
            advanced.PerformClick();
            {
                // IC-C C3: the advanced settings are a non-modal panel docked in the workspace.
                var panel = Descendants(shell).OfType<Panel>().Single(p => p.Name == "AdvancedSettingsPanel");
                try
                {
                    var tabs = Descendants(panel).OfType<TabControl>().Single();
                    // The Output tab is no longer the last one: IC-D added the graphic asset library after it.
                    var tree = Descendants(panel).OfType<RadimHub.Controls.FluentCheckBox>().Single(c => c.Name == "PreserveTree");
                    tabs.SelectedTab = tabs.TabPages.Cast<TabPage>().Single(page => page.Contains(tree));
                    Check(!tree.Enabled && tree.Visible, "Output tab lost its contextual disabled checkbox");
                    shell.Refresh(); Application.DoEvents();
                    Detail(panel, "Output");
                }
                finally { Descendants(panel).OfType<Button>().Single(b => b.Name == "CloseAdvancedSettings").PerformClick(); }
            }
            using var specimen = new Form { ClientSize = new(484, 138), Text = "RadimHub",
                ShowInTaskbar = false, BackColor = slider.BackColor, ForeColor = choice.ForeColor, Font = choice.Font };
            var primary = new RadimHub.Controls.FluentButton { Text = "Použít", Primary = true,
                Accent = slider.Accent, ForeColor = theme == HubTheme.Dark ? Color.Black : Color.White, Bounds = new(12, 12, 132, 38) };
            var secondary = new RadimHub.Controls.FluentButton { Text = "Procházet…", Bounds = new(154, 12, 148, 38),
                BackColor = choice.BackColor, ForeColor = choice.ForeColor, Accent = slider.Accent };
            var disabled = new RadimHub.Controls.FluentButton { Text = "Nedostupné", Enabled = false, Bounds = new(312, 12, 152, 38) };
            var check = new RadimHub.Controls.FluentCheckBox { Text = "Zachovat strukturu", Checked = true,
                Accent = slider.Accent, Bounds = new(12, 62, 216, 40) };
            var radio = new RadimHub.Controls.FluentRadioButton { Text = "Vybraná složka", Checked = true,
                Accent = slider.Accent, Bounds = new(236, 62, 226, 40) };
            specimen.Controls.AddRange([primary, secondary, disabled, check, radio]);
            specimen.Show(shell);
            primary.Focus();
            SendMessage(primary.Handle, 0x100, 0x20, 0);
            Save(specimen, "Buttons-selection-pressed");
            SendMessage(primary.Handle, 0x101, 0x20, 0);
            check.Focus();
            SendMessage(check.Handle, 0x100, 0x20, 0);
            SendMessage(check.Handle, 0x101, 0x20, 0);
            Check(!check.Checked && radio.Checked, "Keyboard checkbox toggle affected selection state");
        }
    }

    private static void CheckTextFrames(HubTheme theme,string directory)
    {
        var colors=RadimHub.Controls.ControlTokens.For(theme==HubTheme.Dark);
        using var form=new Form { ClientSize=new(580,250), BackColor=colors.Panel, ShowInTaskbar=false };
        var edit=TextBox("Upravitelná hodnota",20);
        var read=TextBox("Čitelná cesta /Feed/Produkt",70);
        read.ReadOnly=true;
        var search=TextBox("",120);
        search.PlaceholderText="Hledat ve struktuře";
        var password=TextBox("test-mask-42",170);
        password.UseSystemPasswordChar=true;
        form.Show();
        edit.Select();
        edit.Select(0,11);
        Check(edit.Focused && edit.SelectedText=="Upravitelná","native selection and focus in a framed edit");
        read.Select(0,7);
        Check(read.SelectedText=="Čitelná","read-only field supports text selection");
        Check(password.UseSystemPasswordChar && password.Text=="test-mask-42","native password mode preserves the input");
        using var larger=new Font(edit.Font.FontFamily,12.0f);
        edit.Font=larger;
        form.Width-=70;
        foreach(var box in new[]{edit,read,search,password})
        {
            Check(GetWindowRect(box.Handle,out var rect),"native text box window");
            var client=box.RectangleToScreen(box.ClientRectangle);
            Check(client.Top>rect.Top && client.Bottom<rect.Bottom && client.Left>rect.Left && client.Right<rect.Right,
                "editable area lies inside the non-client frame");
            Check(Math.Abs((client.Top-rect.Top)-(rect.Bottom-client.Bottom))<=1 &&
                client.Height>=box.Font.Height,"native edit geometry is centered after font and size changes");
        }
        using var shot=Capture(form);
        shot.Save(Path.Combine(directory,$"TextBox-variants-{theme}.png"),ImageFormat.Png);

        RadimHub.Controls.FluentTextBox TextBox(string text,int top)
        {
            var value=new RadimHub.Controls.FluentTextBox {Text=text,Left=14,Top=top,Width=500,
                BackColor=colors.Raised,ForeColor=colors.Text,
                Anchor=AnchorStyles.Left|AnchorStyles.Right|AnchorStyles.Top};
            form.Controls.Add(value);
            return value;
        }
    }
    [DllImport("user32.dll")] private static extern nint SendMessage(nint hwnd, uint message, nint w, nint l);
    [StructLayout(LayoutKind.Sequential)] private struct NativeRect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct ComboInfo
    {
        public int Size; public NativeRect Item, Button; public uint State; public nint Combo, Edit, List;
    }
    [DllImport("user32.dll")] private static extern bool GetComboBoxInfo(nint hwnd, ref ComboInfo info);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(nint hwnd, out NativeRect rect);
    private static void Screenshots(string directory)
    {
        Directory.CreateDirectory(directory); using var session = new Session();
        session.Shell.Size = new Size(1280, 920); session.Shell.Location = new Point(40, 40);
        foreach (HubTheme theme in new[] { HubTheme.Dark, HubTheme.Light })
        {
            string suffix = theme.ToString().ToLowerInvariant();
            session.Shell.SetTheme(theme); session.Shell.OpenModule("Rozcestnik");
            using (Bitmap bitmap = Capture(session.Shell))
            {
                bitmap.Save(System.IO.Path.Combine(directory, "artwork-workspace-" + suffix + ".png"), ImageFormat.Png);
                Control panel = session.Mark.Parent!;
                Rectangle bounds = session.Shell.RectangleToClient(panel.RectangleToScreen(panel.ClientRectangle));
                using Bitmap crop = bitmap.Clone(bounds, PixelFormat.Format32bppArgb);
                crop.Save(System.IO.Path.Combine(directory, "artwork-background-" + suffix + ".png"), ImageFormat.Png);
            }
            session.Shell.ShowHome();
            ModuleCard card = Descendants(session.Shell).OfType<ModuleCard>().Single(item => item.Module.Id == "Rozcestnik");
            using (Bitmap bitmap = Capture(session.Shell))
            {
                Rectangle bounds = session.Shell.RectangleToClient(card.RectangleToScreen(card.ClientRectangle));
                using Bitmap crop = bitmap.Clone(bounds, PixelFormat.Format32bppArgb);
                crop.Save(System.IO.Path.Combine(directory, "artwork-hero-" + suffix + ".png"), ImageFormat.Png);
                bitmap.Save(System.IO.Path.Combine(directory, "module-cards-" + suffix + ".png"), ImageFormat.Png);
            }
            session.Shell.OpenModule("ImageConverter");
            Control converterBrand = Descendants(session.Shell).OfType<ModuleBrandHeader>().Single(item => item.Visible);
            using (Bitmap bitmap = Capture(session.Shell))
            {
                Rectangle bounds = session.Shell.RectangleToClient(converterBrand.RectangleToScreen(converterBrand.ClientRectangle));
                using Bitmap crop = bitmap.Clone(bounds, PixelFormat.Format32bppArgb);
                crop.Save(System.IO.Path.Combine(directory, "converter-sidebar-" + suffix + ".png"), ImageFormat.Png);
            }
            using var hero = new Bitmap(System.IO.Path.Combine(directory, "artwork-hero-" + suffix + ".png"));
            using var backdrop = new Bitmap(System.IO.Path.Combine(directory, "artwork-background-" + suffix + ".png"));
            using var comparison = new Bitmap(hero.Width + backdrop.Width + 48, Math.Max(hero.Height, backdrop.Height) + 56);
            using (Graphics graphics = Graphics.FromImage(comparison))
            using (var text = new SolidBrush(ShellPalette.For(theme).Text))
            using (var font = new Font("Segoe UI", 10))
            {
                graphics.Clear(ShellPalette.For(theme).Canvas);
                graphics.DrawString("Hero – domovská karta", font, text, 16, 12);
                graphics.DrawString("Artwork – sidebar", font, text, hero.Width + 32, 12);
                graphics.DrawImageUnscaled(hero, 16, 40); graphics.DrawImageUnscaled(backdrop, hero.Width + 32, 40);
            }
            comparison.Save(System.IO.Path.Combine(directory, "artwork-comparison-" + suffix + ".png"), ImageFormat.Png);
        }
    }
    [DllImport("user32.dll")] private static extern bool PrintWindow(nint window, nint context, uint flags);
    private sealed class Session : IDisposable
    {
        private readonly string _root = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "RadimHub-module-design-" + Guid.NewGuid().ToString("N"));
        public string Path => System.IO.Path.Combine(_root, "links.json");
        private TaskService Tasks { get; } = new();
        public RozcestnikModule Module { get; }
        private ImageConverterModule Converter { get; } = new();
        private ModuleHost Host { get; }
        public MainForm Shell { get; }
        public Form1 View => (Form1)Module.Screen;
        public Control Mark => Descendants(View).Single(item => item.Name == "ModuleBrandArtwork");
        public Session()
        {
            Directory.CreateDirectory(_root); RozcestnikIntegrationTests.CreateFile(Path);
            var store = new LinkStore(Path); AppData data = store.LoadOrCreate().Data!;
            string[] names = ["Dokumentace", "Projektové poznámky", "Pracovní soubory", "Kalendář týmu", "Podklady k projektu", "Archiv"];
            data.Links = names.Select((name, index) => LinkItem.Create(name, System.IO.Path.Combine(_root, name + ".pdf"),
                index % 2 == 0 ? LinkGroups.WorkId : data.Groups[1].Id, ItemIconType.File, ItemColorPalette.All[index % ItemColorPalette.All.Count].Id)).ToList();
            Check(store.TrySave(data, out _), "Isolated fixture creation failed");
            Module = new RozcestnikModule(Path); Host = new ModuleHost([Module, Converter], new(_root), Tasks);
            Shell = new MainForm(Host, Tasks, new(System.IO.Path.Combine(_root, "settings")));
            Shell.Show(); Shell.OpenModule("Rozcestnik");
        }
        public void Dispose()
        {
            if (!Shell.IsDisposed) { Shell.Close(); Pump(() => Shell.IsDisposed); }
            Shell.Dispose(); Host.Dispose(); Module.Dispose(); Converter.Dispose(); Tasks.Dispose();
            string root = System.IO.Path.GetFullPath(_root);
            string parent = System.IO.Path.GetFullPath(System.IO.Path.GetTempPath()).TrimEnd(System.IO.Path.DirectorySeparatorChar) + System.IO.Path.DirectorySeparatorChar;
            Check(root.StartsWith(parent, StringComparison.OrdinalIgnoreCase) && System.IO.Path.GetFileName(root).StartsWith("RadimHub-module-design-", StringComparison.Ordinal), "Unsafe test cleanup path");
            Directory.Delete(root, true);
        }
    }
}
