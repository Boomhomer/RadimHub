using System.Diagnostics;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using RadimHub.Backup;
using RadimHub.Contracts;
using RadimHub.Core;
using RadimHub.Modules.ImageConverter;
using RadimHub.Modules.Kalendar;
using RadimHub.Modules.Rozcestnik;
using RadimHub.Modules.XmlFeedExplorer;
using RadimHub.Shell;
using RadimHub.Shell.UI;

/// <summary>
/// RH-066 / RN-01: RadimNexus display identity, derived branding assets and inactive placeholders of planned modules.
/// Every test uses temporary data; no user file is read or written.
/// </summary>
internal static partial class RadimNexusTests
{
    public static void Register(Action<string, Action> run, bool ui, string? screenshots = null)
    {
        if (!ui)
        {
            run("RN-01: originals are unchanged and production branding is their exact derivation", Derivation);
            run("RN-01: display names change, technical identity and data locations stay", Identity);
            run("RN-01: planned placeholders are presentation only and yield to a registered module", PlannedCatalog);
            run("RN-01: horizontal logo keeps proportions at 100, 125, 150 and 200 % DPI", LogoScales);
            RegisterHost(run);
            RegisterHomeLogic(run);
            RegisterAdaptiveLogic(run);
            RegisterLayoutsLogic(run);
            RegisterReleaseLogic(run);
            RegisterCalendarTimeLogic(run);
            return;
        }
        run("UI RN-01: header shows the theme variant of the horizontal logo without clipping", HeaderLogo);
        run("UI RN-01: placeholders are inactive, outside Tab order and keep both themes", Placeholders);
        run("UI RN-02: system actions share one metric and reflect task availability", HeaderActions);
        RegisterTabs(run, screenshots);
        RegisterHome(run, screenshots);
        RegisterAdaptive(run, screenshots);
        RegisterLayouts(run, screenshots);
        RegisterRelease(run, screenshots);
        RegisterCalendarTime(run, screenshots);
    }

    private static void Check(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }

    private static string RepositoryRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
            if (File.Exists(Path.Combine(directory.FullName, "RadimHub.slnx"))) return directory.FullName;
        throw new InvalidOperationException("Repository root not found");
    }

    private static int[] Pixels(Bitmap bitmap)
    {
        var pixels = new int[bitmap.Width * bitmap.Height];
        var data = bitmap.LockBits(new Rectangle(Point.Empty, bitmap.Size), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try { for (int y = 0; y < bitmap.Height; y++) Marshal.Copy(data.Scan0 + y * data.Stride, pixels, y * bitmap.Width, bitmap.Width); }
        finally { bitmap.UnlockBits(data); }
        return pixels;
    }

    private static Bitmap Load(string path)
    {
        using var file = new Bitmap(path);
        return file.Clone(new Rectangle(Point.Empty, file.Size), PixelFormat.Format32bppArgb);
    }

    private static byte[] Resource(string name)
    {
        using Stream stream = typeof(MainForm).Assembly.GetManifestResourceStream("RadimHub.Branding." + name)
            ?? throw new InvalidDataException("Missing embedded branding: " + name);
        using var bytes = new MemoryStream(); stream.CopyTo(bytes); return bytes.ToArray();
    }

    private static void Derivation()
    {
        string branding = Path.Combine(RepositoryRoot(), "assets", "branding");
        string source = Path.Combine(branding, "source");
        foreach (var (file, hash) in new[]
        {
            ("radimnexus-logo-horizontal-on-dark.png", "713DE850863B29C40ABC352D45D08E044EA6B851FF9A2C0DDB95E010AE807704"),
            ("radimnexus-logo-horizontal-transparent.png", "91FF353ACB22747F6D31C85C4F4778994A97DF1A759C5DEAB3661F7B52F2D21A"),
            ("radimnexus-symbol.png", "ECCB2655165FDB048FEFDC04F7B3DAC922B23E479B01AEF4BC27C0338FC86EA8")
        })
            Check(Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Path.Combine(source, file)))) == hash, "Original changed: " + file);

        // The embedded resources are the repository files, byte for byte.
        foreach (var (resource, file) in new[] { ("LogoDark", "radimnexus-logo-dark.png"), ("LogoLight", "radimnexus-logo-light.png"),
            ("ApplicationIcon", "radimnexus.ico") })
            Check(Resource(resource).AsSpan().SequenceEqual(File.ReadAllBytes(Path.Combine(branding, file))), "Embedded copy differs: " + file);

        using Bitmap transparent = Load(Path.Combine(source, "radimnexus-logo-horizontal-transparent.png"));
        using Bitmap dark = Load(Path.Combine(branding, "radimnexus-logo-dark.png"));
        using Bitmap light = Load(Path.Combine(branding, "radimnexus-logo-light.png"));
        Check(dark.Size == light.Size, "Theme variants differ in size");
        Rectangle crop = Located(transparent, dark);
        int[] original = Pixels(transparent), darkPixels = Pixels(dark), lightPixels = Pixels(light);
        int recolored = 0, visibleOriginal = 0, visibleCrop = 0;
        for (int y = 0; y < transparent.Height; y++)
            for (int x = 0; x < transparent.Width; x++)
                if ((original[y * transparent.Width + x] >>> 24) >= 16)
                {
                    visibleOriginal++;
                    if (crop.Contains(x, y)) visibleCrop++;
                }
        Check(visibleOriginal == visibleCrop, "The logo crop removed visible pixels");
        for (int i = 0; i < darkPixels.Length; i++)
        {
            int d = darkPixels[i], l = lightPixels[i];
            Check((d >>> 24) == (l >>> 24), "Light variant changed alpha or geometry");
            if (d == l) continue;
            recolored++;
            Check((l & 0xFFFFFF) == 0x0B1626, "Light variant uses an unapproved wordmark color");
            int r = (d >> 16) & 255, g = (d >> 8) & 255, b = d & 255;
            Check(Math.Min(r, Math.Min(g, b)) >= 96 && Math.Max(r, Math.Max(g, b)) - Math.Min(r, Math.Min(g, b)) <= 32,
                "Light variant changed a non-wordmark pixel");
        }
        Check(recolored > 50_000, "Light variant did not recolor the wordmark");
        Check(darkPixels.Count(p => (p >>> 24) >= 200 && (p & 255) > 200 && ((p >> 16) & 255) < 60) > 50_000,
            "Blue part of the logo is missing");

        using Bitmap symbol = Load(Path.Combine(source, "radimnexus-symbol.png"));
        using Bitmap icon = Load(Path.Combine(branding, "radimnexus-icon.png"));
        Check(icon.Width == icon.Height, "Icon source is not square");
        Rectangle square = Located(symbol, icon);
        int[] symbolPixels = Pixels(symbol);
        for (int y = 0; y < symbol.Height; y++)
            for (int x = 0; x < symbol.Width; x++)
                if ((symbolPixels[y * symbol.Width + x] >>> 24) >= 16)
                    Check(square.Contains(x, y), "The icon square removed visible symbol pixels");
    }

    // Finds the exact crop of a derived image in its original: every pixel must match.
    private static Rectangle Located(Bitmap original, Bitmap crop)
    {
        int[] source = Pixels(original), target = Pixels(crop);
        // Anchor on the first fully visible pixel of the crop to keep the search short.
        int anchor = Array.FindIndex(target, p => (p >>> 24) == 255 || (p >>> 24) >= 250);
        int ax = anchor % crop.Width, ay = anchor / crop.Width;
        for (int y = 0; y + crop.Height <= original.Height; y++)
            for (int x = 0; x + crop.Width <= original.Width; x++)
            {
                if (source[(y + ay) * original.Width + x + ax] != target[anchor]) continue;
                bool same = true;
                for (int row = 0; row < crop.Height && same; row++)
                    same = source.AsSpan((y + row) * original.Width + x, crop.Width).SequenceEqual(target.AsSpan(row * crop.Width, crop.Width));
                if (same) return new(x, y, crop.Width, crop.Height);
            }
        throw new InvalidOperationException("Derived image is not an exact crop of its original");
    }

    private static void Identity()
    {
        using var temp = new TestDirectory();
        string links = Path.Combine(temp.Root, "links.json");
        using var rozcestnik = new RozcestnikModule(links);
        using var image = new ImageConverterModule();
        using var xml = new XmlFeedExplorerModule();
        using var calendar = new KalendarModule();
        foreach (var (info, id, name) in new[]
        {
            (rozcestnik.Info, "Rozcestnik", "Pathfinder"), (image.Info, "ImageConverter", "Prism"),
            (xml.Info, "XmlFeedExplorer", "Synapse"), (calendar.Info, "Kalendar", "Calendar")
        })
        {
            Check(info.Id == id, "Module ID changed: " + info.Id);
            Check(info.Name == name, "Display name not applied: " + info.Name);
            Check(info.ApiVersion == ModuleApi.Version, "Module API changed");
        }
        Check(BackupComponentIds.Rozcestnik == "Rozcestnik" && BackupComponentIds.ImageConverter == "ImageConverter" &&
            BackupComponentIds.XmlFeedExplorer == "XmlFeedExplorer" && BackupComponentIds.Kalendar == "Kalendar" &&
            BackupComponentIds.Shell == "Shell", "Backup component IDs changed");
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var paths = new HubPaths();
        Check(paths.Root == Path.GetFullPath(Path.Combine(local, "RadimHub")), "Data root changed: " + paths.Root);
        Check(paths.ModuleDirectory("Kalendar") == Path.Combine(paths.Root, "Modules", "Kalendar") &&
            paths.ModuleDirectory("XmlFeedExplorer") == Path.Combine(paths.Root, "Modules", "XmlFeedExplorer"), "Module data paths changed");
        Check(Path.GetFileName(RozcestnikTransfer.StorageDirectory(null)) == "Rozcestnik", "Pathfinder data location changed");
        Check(typeof(MainForm).Assembly.GetName().Name == "RadimHub.Shell", "Shell assembly renamed");
        string exe = Path.ChangeExtension(typeof(MainForm).Assembly.Location, ".exe");
        var version = FileVersionInfo.GetVersionInfo(exe);
        Check(version.ProductName == "RadimNexus" && version.FileDescription == "RadimNexus",
            $"EXE display metadata: {version.ProductName} / {version.FileDescription}");
        Check(Path.GetFileName(exe) == "RadimHub.Shell.exe", "EXE file name changed");
        Check(BrandingAssets.ProductName == "RadimNexus", "Product display name");
    }

    private static void PlannedCatalog()
    {
        Check(PlannedModules.All.Select(module => module.Name).SequenceEqual(["Scribe", "AddressBook", "MyCookbook"]),
            "Planned module names");
        Check(PlannedModules.All.All(module => module.Description.Length is > 10 and < 70 && module.Description.EndsWith('.')),
            "Planned descriptions must be short Czech sentences");
        string[] existing = [BackupComponentIds.Rozcestnik, BackupComponentIds.ImageConverter, BackupComponentIds.XmlFeedExplorer, BackupComponentIds.Kalendar, RadimHub.Modules.ArchiveTool.ArchiveToolModule.Id];
        Check(!PlannedModules.All.Any(module => existing.Contains(module.Id, StringComparer.OrdinalIgnoreCase)), "Placeholder collides with a module");
        Check(PlannedModules.All.Select(module => module.Glyph).Distinct().Count() == 3, "Placeholder glyphs must differ");
        Check(PlannedModules.Except([]).Count == 3, "All placeholders shown without real modules");
        var real = new ModuleInfo("pdfconverter", "Scribe", "Skutečný modul.", "", "1.0.0", ModuleApi.Version);
        IReadOnlyList<PlannedModule> remaining = PlannedModules.Except([real]);
        Check(remaining.Count == 2 && remaining.All(module => module.Name != "Scribe"), "A registered module did not replace its placeholder");
        // No registry, backup or profile contract knows the planned modules. The exact backed-up set is the claim of SPB-07E.3.
        Check(!PlannedModules.All.Any(module => HubComponents.Required.Contains(module.Id, StringComparer.OrdinalIgnoreCase)),
            "Placeholders reached the backup registry");
    }

    private static void LogoScales()
    {
        using var cache = new LogoCache();
        foreach (bool dark in new[] { true, false })
        {
            using Bitmap source = BrandingAssets.CreateLogo(dark);
            double ratio = (double)source.Width / source.Height;
            foreach (int percent in new[] { 100, 125, 150, 200 })
            {
                int height = (int)Math.Round(HubHeader.LogoHeight * percent / 100.0);
                Bitmap scaled = cache.Get(height, dark);
                Check(scaled.Height == height && Math.Abs(scaled.Width - height * ratio) <= 1, $"Logo deformed at {percent} %");
                Check(ReferenceEquals(scaled, cache.Get(height, dark)), "Scaled logo is not cached");
                int[] pixels = Pixels(scaled);
                Check(pixels.Count(p => (p >>> 24) >= 230) > scaled.Width * scaled.Height / 6, $"Scaled logo lost its opaque body at {percent} %");
                Check((pixels[0] >>> 24) == 0 && (pixels[^1] >>> 24) == 0, "Scaled logo gained a background");
            }
        }
    }

    private static IEnumerable<Control> Descendants(Control root) => root.Controls.Cast<Control>()
        .SelectMany(child => new[] { child }.Concat(Descendants(child)));

    /// <summary>
    /// The tests pump with DoEvents instead of Application.Run. Each outermost WinForms loop, DoEvents included, installs a
    /// WinForms context and restores the thread's plain one when it ends, so a module timer could capture no UI context and
    /// its continuation would touch controls from the thread pool. The application runs inside Application.Run, whose loop
    /// keeps the WinForms context for its whole lifetime; <see cref="UiContext"/> gives a fixture the same condition.
    /// </summary>
    internal sealed class UiContext : IDisposable
    {
        private readonly SynchronizationContext? _previous = SynchronizationContext.Current;
        private readonly bool _autoInstall = WindowsFormsSynchronizationContext.AutoInstall;
        public UiContext()
        {
            WindowsFormsSynchronizationContext.AutoInstall = false;
            SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
        }
        public void Dispose()
        {
            SynchronizationContext.SetSynchronizationContext(_previous);
            WindowsFormsSynchronizationContext.AutoInstall = _autoInstall;
        }
    }

    /// <summary>DoEvents that fails fast when a fixture lost its WinForms context (<see cref="UiContext"/>).</summary>
    internal static void UiEvents()
    {
        Check(SynchronizationContext.Current is WindowsFormsSynchronizationContext || WindowsFormsSynchronizationContext.AutoInstall,
            "The UI fixture lost its WinForms synchronization context");
        Application.DoEvents();
    }

    private static void Pump(Func<bool> condition)
    {
        var watch = Stopwatch.StartNew();
        while (!condition()) { Check(watch.Elapsed < TimeSpan.FromSeconds(12), "RN-01 UI timeout"); UiEvents(); Thread.Sleep(3); }
        Application.DoEvents();
    }

    private static void WithShell(Action<MainForm, TaskService> test)
    {
        using var temp = new TestDirectory();
        string links = Path.Combine(temp.Root, "links.json");
        RozcestnikIntegrationTests.CreateFile(links);
        using var tasks = new TaskService();
        using var rozcestnik = new RozcestnikModule(links); using var image = new ImageConverterModule(); using var calendar = new KalendarModule();
        using var xml = new XmlFeedExplorerModule();
        // Synapse is registered for navigation but never opened here: opening it starts its worker process.
        using var host = new ModuleHost([rozcestnik, image, xml, calendar], new(temp.Root), tasks);
        using var form = new MainForm(host, tasks, new(Path.Combine(temp.Root, "shell")));
        try
        {
            form.WindowState = FormWindowState.Normal; form.Size = new Size(1280, 900); form.Location = new Point(60, 40);
            form.Show(); test(form, tasks);
        }
        finally { form.Close(); Pump(() => form.IsDisposed); }
    }

    private static Bitmap Capture(Form form)
    {
        UiEvents(); form.Refresh();
        var bitmap = new Bitmap(form.ClientSize.Width, form.ClientSize.Height);
        using Graphics graphics = Graphics.FromImage(bitmap);
        nint context = graphics.GetHdc();
        try { Check(PrintWindow(form.Handle, context, 3), "Cannot capture the live Shell"); }
        finally { graphics.ReleaseHdc(context); }
        return bitmap;
    }

    private static Bitmap Capture(Control control)
    {
        Form form = control.FindForm()!;
        using Bitmap window = Capture(form);
        var bounds = new Rectangle(form.PointToClient(control.PointToScreen(Point.Empty)), control.ClientSize);
        return window.Clone(bounds, PixelFormat.Format32bppArgb);
    }

    private static void HeaderLogo() => WithShell((form, _) =>
    {
        HubHeader header = Descendants(form).OfType<HubHeader>().Single();
        Check(form.Text == "RadimNexus" && header.AccessibleName == "RadimNexus", "Window or header still shows the old name");
        Check(!Descendants(header).OfType<Label>().Any(label => label.Visible && label.Text.Contains("Radim")),
            "The logo must not be replaced by text in another font");
        foreach (HubTheme theme in new[] { HubTheme.Dark, HubTheme.Light })
        {
            form.SetTheme(theme); form.ShowHome();
            Rectangle logo = header.LogoBounds;
            using Bitmap source = BrandingAssets.CreateLogo(theme == HubTheme.Dark);
            Check(header.ClientRectangle.Contains(logo) && logo.Right < header.SettingsButton.Left, "Header logo clipped or overlaps actions");
            Check(Math.Abs(logo.Width - logo.Height * (double)source.Width / source.Height) <= 1, "Header logo deformed");
            using Bitmap captured = Capture(header);
            using Bitmap area = captured.Clone(logo, PixelFormat.Format32bppArgb);
            int[] pixels = Pixels(area);
            bool wordmark = pixels.Any(p => theme == HubTheme.Dark
                ? ((p >> 16) & 255) > 225 && ((p >> 8) & 255) > 225 && (p & 255) > 225
                : ((p >> 16) & 255) < 50 && ((p >> 8) & 255) < 60 && (p & 255) < 80);
            Check(wordmark, "Header uses the wrong logo variant for " + theme);
            Check(pixels.Any(p => (p & 255) > 200 && ((p >> 16) & 255) < 70), "Blue part of the header logo missing");
            form.OpenModule("Rozcestnik");
            Check(header.LogoBounds == logo && header.AccessibleName!.StartsWith("Pathfinder, verze "), "Module header lost the logo (RN-02)");
            form.ShowHome();
        }
    });

    private static void Placeholders() => WithShell((form, tasks) =>
    {
        HubHome home = Descendants(form).OfType<HubHome>().Single();
        Check(home.Cards.Select(card => card.Module.Name).SequenceEqual(["Prism", "Synapse", "Pathfinder", "Calendar"]), "Functional cards");
        Check(home.PlannedCards.Select(card => card.Text).SequenceEqual(["Scribe", "AddressBook", "MyCookbook", "Singularity"]), "Placeholders missing");
        Check(!home.Controls.ContainsKey("PlannedSection") && home.Controls.ContainsKey("CardShellSettings"),
            "Unexpected planned section or missing Settings shortcut");
        foreach (PlannedModuleCard card in home.PlannedCards)
        {
            Check(!card.TabStop && !card.CanSelect && card.AccessibilityObject.Role == AccessibleRole.StaticText, "Placeholder is focusable");
            Check(card.AccessibleName!.Contains("připravujeme") && card.AccessibleDescription!.Contains("nelze otevřít"), "Placeholder accessibility");
            // Singularity (released) has its identity; its placeholder shows only here, where the module is not registered.
            Check(card.Module.Id == "ArchiveTool" || card.VisualProfile.Artwork == ModuleArtwork.Workspace, "Placeholder must use the neutral fallback identity");
            Check(card.Size == home.Cards[0].Size, "Placeholder size differs");
        }
        Control[] all = [.. home.Cards, .. home.PlannedCards];
        foreach (Control card in all)
            Check(all.Where(other => other != card).All(other => !card.Bounds.IntersectsWith(other.Bounds)), "Cards overlap");
        Check(home.PlannedCards[0].Left == home.Cards[0].Left && home.PlannedCards[0].Top > home.Cards[0].Bottom,
            "Scribe must follow the work tools");

        // A mouse click and a programmatic click change nothing: no navigation, no task, no error dialog.
        foreach (PlannedModuleCard card in home.PlannedCards)
        {
            home.ScrollControlIntoView(card); Application.DoEvents();
            SendMessage(card.Handle, 0x201, 1, MakeLParam(card.Width / 2, card.Height / 2));
            SendMessage(card.Handle, 0x202, 0, MakeLParam(card.Width / 2, card.Height / 2));
            typeof(Control).GetMethod("OnClick", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
                .Invoke(card, [EventArgs.Empty]);
            Application.DoEvents();
            Check(form.ActiveModuleId is null && home.Visible, "Placeholder opened something");
            Check(tasks.Snapshot.Count == 0, "Placeholder started work");
            Check(Application.OpenForms.Count == 1, "Placeholder opened a window");
        }

        // Tab cycles through header actions and functional cards only.
        home.AutoScrollPosition = Point.Empty;
        // ActiveControl follows the selection even when another desktop window holds the OS focus.
        static Control Leaf(ContainerControl container)
        {
            Control active = container.ActiveControl!;
            while (active is ContainerControl { ActiveControl: { } inner }) active = inner;
            return active;
        }
        form.Controls.Find("ShellSettings", true).Single().Select();
        var visited = new List<Control>();
        for (int step = 0; step < 12; step++)
        {
            form.SelectNextControl(Leaf(form), true, true, true, true);
            Control active = Leaf(form);
            Check(active is not PlannedModuleCard, "Tab reached a placeholder");
            visited.Add(active);
        }
        Check(home.Cards.All(card => visited.Contains(card)), "Tab no longer reaches every functional card");

        // About and registration list only real modules.
        Check(!AboutDialog.VersionDetails([.. home.Cards.Select(card => card.Module)]).Contains("Scribe"), "About lists a placeholder");

        foreach (HubTheme theme in new[] { HubTheme.Dark, HubTheme.Light })
        {
            form.SetTheme(theme);
            ShellPalette palette = ShellPalette.For(theme);
            foreach (PlannedModuleCard card in home.PlannedCards)
            {
                Check(card.Palette == palette, "Placeholder palette not updated");
                Check(Contrast(palette.Text, palette.Surface) >= 4.5 && Contrast(palette.Muted, palette.Surface) >= 4.5,
                    "Placeholder text contrast");
                Check(Contrast(card.VisualProfile.Ink(palette), palette.Surface) >= 4.5, "Placeholder badge contrast");
            }
            PlannedModuleCard first = home.PlannedCards[0];
            home.ScrollControlIntoView(first); Application.DoEvents();
            using Bitmap captured = Capture(first);
            int[] pixels = Pixels(captured);
            Check(pixels.Count(p => (p | unchecked((int)0xFF000000)) != palette.Surface.ToArgb() && (p | unchecked((int)0xFF000000)) != palette.Canvas.ToArgb())
                > captured.Width * captured.Height / 50, "Placeholder card was not painted");
        }
    });

    private static double Contrast(Color a, Color b)
    {
        static double L(Color c)
        {
            static double C(int v) { double s = v / 255.0; return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4); }
            return 0.2126 * C(c.R) + 0.7152 * C(c.G) + 0.0722 * C(c.B);
        }
        double x = L(a), y = L(b);
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }

    private static IEnumerable<Control> Visible(Control root) =>
        root.Controls.Cast<Control>().Where(control => control.Visible);

    private static void HeaderActions() => WithShell((form, tasks) =>
    {
        HubHeader header = Descendants(form).OfType<HubHeader>().Single();
        IReadOnlyList<HubButton> actions = header.ActionButtons;
        Check(actions.Select(action => action.Name).SequenceEqual(["ShellTasks", "ShellSettings", "ShellAbout"]), "Action group order");
        Check(actions.All(action => action.Size == actions[0].Size && action.Top == actions[0].Top && action.Width == action.Height),
            "Actions do not share one metric");
        Check(actions.Zip(actions.Skip(1)).Select(pair => pair.Second.Left - pair.First.Right).Distinct().Count() == 1, "Uneven action spacing");
        Check(actions.All(action => !string.IsNullOrEmpty(action.AccessibleName) && action.AccessibilityObject.Role == AccessibleRole.PushButton),
            "Action without accessible name");
        Check(header.HomeButton.Height == actions[0].Height,
            "Navigation and actions do not share the header item height");
        Check(!header.TasksButton.Enabled, "Task overview is offered without any task");

        using var release = new ManualResetEventSlim();
        tasks.Start("test", "Kontrolní úloha", (token, _) => { release.Wait(token); return Task.CompletedTask; });
        try
        {
            Pump(() => header.TasksButton.Enabled && header.TasksButton.Badge is not null);
            Check(header.TasksButton.AccessibleDescription!.Contains("běžící úlohy: 1"), "Running work is not announced");
            bool inspected = false;
            form.BeginInvoke((Action)(() =>
            {
                Form dialog = Application.OpenForms.Cast<Form>().Single(window => window.Text == "Stav a úlohy RadimNexusu");
                try { inspected = Descendants(dialog).OfType<TextBox>().Single().Text.Contains("Kontrolní úloha"); }
                finally { dialog.Close(); }
            }));
            header.TasksButton.PerformClick();
            Check(inspected, "Header did not open the existing task overview");
        }
        finally { release.Set(); }
        Pump(() => tasks.Snapshot.All(job => job.State != WorkState.Running));
        Pump(() => header.TasksButton.Badge is null);
        Check(Descendants(form).OfType<HubButton>().Single(button => button.Name == "StatusDetails").Enabled,
            "The status bar lost its own access to the overview");
    });

    private static nint MakeLParam(int x, int y) => (y << 16) | (x & 0xFFFF);
    [DllImport("user32.dll")] private static extern nint SendMessage(nint handle, uint message, nint wParam, nint lParam);
    [DllImport("user32.dll")] private static extern bool PrintWindow(nint handle, nint context, uint flags);

    private sealed class TestDirectory : IDisposable
    {
        public string Root { get; } = Path.Combine(Path.GetTempPath(), "RadimHub-rn01-" + Guid.NewGuid().ToString("N"));
        public TestDirectory() => Directory.CreateDirectory(Root);
        public void Dispose()
        {
            string root = Path.GetFullPath(Root), parent = Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            Check(root.StartsWith(parent, StringComparison.OrdinalIgnoreCase) && Path.GetFileName(root).StartsWith("RadimHub-rn01-", StringComparison.Ordinal),
                "Unsafe test cleanup path");
            Directory.Delete(root, true);
        }
    }
}
