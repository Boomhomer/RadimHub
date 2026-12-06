using System.Diagnostics;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using RadimHub.Contracts;
using RadimHub.Core;
using RadimHub.Modules.ImageConverter;
using RadimHub.Modules.Rozcestnik;
using RadimHub.Shell;
using RadimHub.Shell.UI;

internal static class BrandingTests
{
    private static readonly int[] Sizes = [16, 24, 32, 48, 64, 128, 256];
    public static void Register(Action<string, Action> run, bool ui, string? screenshots = null)
    {
        if (!ui)
        {
            run("Branding: exact RadimNexus PNG resources and seven transparent ICO frames", Resources);
            run("Branding: built Shell EXE contains all seven exact native icon resources", Executable);
            return;
        }
        run("UI: official Shell icon reaches native window and survives refused shutdown", WindowIcon);
        run("UI: Rozcestnik retains its own tray identity across navigation and themes", ModuleIdentity);
        run("UI: branded About dialog, themes, versions, keyboard and live header", () => Dialogs(screenshots));
        run("UI: packaged Shell branding works without any assets directory", Packaged);
    }
    private static void Check(bool condition, string message)
    { if (!condition) throw new InvalidOperationException(message); }
    private static byte[] Resource(string name)
    {
        using Stream stream = typeof(MainForm).Assembly.GetManifestResourceStream("RadimHub.Branding." + name)
            ?? throw new InvalidDataException("Missing embedded branding: " + name);
        using var bytes = new MemoryStream(); stream.CopyTo(bytes); return bytes.ToArray();
    }
    private static Dictionary<int, byte[]> Frames()
    {
        byte[] icon = Resource("ApplicationIcon");
        using var reader = new BinaryReader(new MemoryStream(icon));
        Check(reader.ReadUInt16() == 0 && reader.ReadUInt16() == 1 && reader.ReadUInt16() == Sizes.Length, "Invalid ICO header");
        var frames = new Dictionary<int, byte[]>();
        foreach (int expected in Sizes)
        {
            int width = reader.ReadByte(); width = width == 0 ? 256 : width;
            int height = reader.ReadByte(); height = height == 0 ? 256 : height;
            Check(width == expected && height == expected, "Missing ICO size: " + expected);
            reader.ReadUInt16();
            Check(reader.ReadUInt16() == 1 && reader.ReadUInt16() == 32, "ICO is not 32-bit RGBA");
            int length = reader.ReadInt32(), offset = reader.ReadInt32();
            frames.Add(expected, icon.AsSpan(offset, length).ToArray());
        }
        return frames;
    }
    private static void Resources()
    {
        // Production derivatives of the unchanged originals (RN-01); RadimNexusTests verify the derivation itself.
        foreach (var (name, size, hash) in new[]
        {
            ("LogoDark", new Size(1987, 412), "C7DA91FF4099128EA01A1E52CCC57E8690012ACF45EAC57E6C253BC2297B53AD"),
            ("LogoLight", new Size(1987, 412), "B3A3F1D71E16E9B5418B77E76497CC4A15A20DBA8255387D19D51B2A259B66D0")
        })
        {
            byte[] bytes = Resource(name);
            Check(Convert.ToHexString(SHA256.HashData(bytes)) == hash, "Official PNG was changed: " + name);
            Check(Convert.ToHexString(SHA256.HashData(Resource("ApplicationIcon"))) == "EE2C9E4FDF987954C2AAA3B81C802CD45662CA43E4AC47C4A50AC50A5F399233",
                "Official ICO was changed");
            using var stream = new MemoryStream(bytes); using var bitmap = new Bitmap(stream);
            Check(bitmap.Size == size && Image.IsAlphaPixelFormat(bitmap.PixelFormat), "PNG size/alpha lost");
            Check(bitmap.GetPixel(0, 0).A == 0, "PNG background is no longer transparent");
        }
        foreach (var (size, bytes) in Frames())
        {
            using var stream = new MemoryStream(bytes); using var bitmap = new Bitmap(stream);
            Check(bitmap.Size == new Size(size, size), "ICO payload dimensions differ");
            // The RadimNexus symbol has a diagonal gap through its center, so the opaque body is measured as an area.
            int opaque = Enumerable.Range(0, size * size).Count(i => bitmap.GetPixel(i % size, i / size).A >= 250);
            Check(bitmap.GetPixel(0, 0).A <= 1 && opaque >= size * size / 5,
                $"ICO alpha lost at {size}px: corner={bitmap.GetPixel(0, 0).A}, opaque={opaque}/{size * size}");
            nint handle = CreateIconFromResourceEx(bytes, checked((uint)bytes.Length), true, 0x00030000, size, size, 0);
            Check(handle != 0, "Windows cannot decode ICO frame " + size);
            try
            {
                using Icon icon = Icon.FromHandle(handle);
                Check(icon.Size == bitmap.Size, "Native ICO dimensions differ at " + size);
            }
            finally { DestroyIcon(handle); }
        }
    }
    private static void Executable()
    {
        string executable = Path.ChangeExtension(typeof(MainForm).Assembly.Location, ".exe");
        nint module = LoadLibraryEx(executable, 0, 0x22); // Data + image resource, never execute the app.
        Check(module != 0, "Cannot read built Shell EXE resources: " + Marshal.GetLastWin32Error());
        try
        {
            var groups = new List<nint>();
            EnumResourceName callback = (_, _, name, _) => { groups.Add(name); return true; };
            Check(EnumResourceNames(module, 14, callback, 0) && groups.Count == 1, "Expected one native EXE icon group");
            using var reader = new BinaryReader(new MemoryStream(NativeResource(module, 14, groups[0])));
            Check(reader.ReadUInt16() == 0 && reader.ReadUInt16() == 1 && reader.ReadUInt16() == Sizes.Length, "EXE icon group incomplete");
            Dictionary<int, byte[]> expected = Frames();
            foreach (int size in Sizes)
            {
                int width = reader.ReadByte(); width = width == 0 ? 256 : width;
                int height = reader.ReadByte(); height = height == 0 ? 256 : height;
                Check(width == size && height == size, "EXE lacks native icon size " + size);
                reader.ReadUInt16();
                Check(reader.ReadUInt16() == 1 && reader.ReadUInt16() == 32, "EXE icon depth changed");
                uint length = reader.ReadUInt32(); ushort id = reader.ReadUInt16();
                byte[] actual = NativeResource(module, 3, id);
                Check(actual.Length == length && actual.AsSpan().SequenceEqual(expected[size]), "EXE icon differs from official ICO at " + size);
            }
            GC.KeepAlive(callback);
        }
        finally { FreeLibrary(module); }
    }
    private static byte[] NativeResource(nint module, nint type, nint name)
    {
        nint resource = FindResource(module, name, type);
        Check(resource != 0, "Native icon resource missing");
        int length = checked((int)SizeofResource(module, resource));
        nint bytes = LockResource(LoadResource(module, resource));
        Check(bytes != 0 && length > 0, "Cannot load native icon resource");
        byte[] result = new byte[length]; Marshal.Copy(bytes, result, 0, length); return result;
    }
    private static void Pump(Func<bool> condition)
    {
        var watch = Stopwatch.StartNew();
        while (!condition())
        { Check(watch.Elapsed < TimeSpan.FromSeconds(12), "Branding UI timeout"); Application.DoEvents(); Thread.Sleep(3); }
        Application.DoEvents();
    }
    private static IEnumerable<Control> Descendants(Control root) => root.Controls.Cast<Control>()
        .SelectMany(child => new[] { child }.Concat(Descendants(child)));
    private static T Find<T>(Control root, string name) where T : Control =>
        Descendants(root).OfType<T>().Single(control => control.Name == name);
    private static void WindowIcon() => WithShell((form, tasks) =>
    {
        Check(form.ShowInTaskbar, "Shell is absent from the taskbar");
        CheckNativeIcon(form);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        tasks.Start("branding", "Shutdown veto", async (_, _) => await release.Task);
        try
        {
            form.Hide(); form.Close();
            Pump(() => form.Enabled && form.Visible);
            Check(!form.IsDisposed, "Uncooperative work disposed Shell"); CheckNativeIcon(form);
        }
        finally { release.TrySetResult(); }
    });
    private static void CheckNativeIcon(MainForm form)
    {
        Check(form.Icon is not null, "Missing Form.Icon");
        nint big = SendMessage(form.Handle, 0x7F, 1, 0); // WM_GETICON / ICON_BIG
        Check(big != 0 && SendMessage(form.Handle, 0x7F, 0, 0) != 0, "Native window icons were not assigned");
        using Icon native = Icon.FromHandle(big); using Bitmap actual = native.ToBitmap();
        using var stream = new MemoryStream(Resource("ApplicationIcon"));
        using var expectedIcon = new Icon(stream, form.Icon!.Size); using Bitmap expected = expectedIcon.ToBitmap();
        Check(actual.Size == expected.Size, "Native window icon size differs");
        for (int y = 0; y < actual.Height; y++)
            for (int x = 0; x < actual.Width; x++)
                Check(actual.GetPixel(x, y).ToArgb() == expected.GetPixel(x, y).ToArgb(), "Native window icon is not official branding");
    }
    private static void ModuleIdentity() => WithShell((form, _) =>
    {
        form.OpenModule("Rozcestnik");
        var screen = Descendants(form).OfType<global::Rozcestnik.Form1>().Single();
        var tray = (NotifyIcon)screen.GetType().GetField("_trayIcon", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(screen)!;
        // Isolated module instances disable system integration. Exercise the same
        // original icon in a real tray without registering the user's global hotkey.
        tray.Icon = (Icon)screen.GetType().GetField("_applicationIcon", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(screen)!;
        tray.Text = "Pathfinder"; tray.Visible = true;
        using Icon original = global::Rozcestnik.AppIcon.Create(); using Bitmap expected = original.ToBitmap();
        foreach (HubTheme theme in new[] { HubTheme.Dark, HubTheme.Light })
        {
            form.ShowHome(); form.SetTheme(theme); form.OpenModule("Rozcestnik");
            CheckNativeIcon(form);
            Check(tray.Visible && tray.Text == "Pathfinder" && tray.Icon is not null, "Module tray identity lost");
            using Bitmap actual = tray.Icon!.ToBitmap();
            Check(actual.Size == expected.Size, "Module tray icon size changed");
            for (int y = 0; y < actual.Height; y++)
                for (int x = 0; x < actual.Width; x++)
                    Check(actual.GetPixel(x, y).ToArgb() == expected.GetPixel(x, y).ToArgb(), "Shell replaced the module tray icon");
        }
    });
    private static void Dialogs(string? screenshots) => WithShell((form, _) =>
    {
        form.Size = new Size(1120, 780); form.Location = new Point(80, 60);
        foreach (HubTheme theme in new[] { HubTheme.Dark, HubTheme.Light })
        {
            form.SetTheme(theme); form.ShowHome(); form.Refresh(); Application.DoEvents();
            HubHeader header = Descendants(form).OfType<HubHeader>().Single();
            using (Bitmap bitmap = Capture(header))
            {
                float scale = header.DeviceDpi / 96f;
                Color center = bitmap.GetPixel((int)(37 * scale), header.Height / 2);
                Check(center.ToArgb() != ShellPalette.For(theme).Chrome.ToArgb(), "Official header image not painted");
            }
            if (screenshots is not null) Save(form, screenshots, "branding-home-" + theme.ToString().ToLowerInvariant());
            Exception? failure = null; bool visited = false;
            using var timer = new System.Windows.Forms.Timer { Interval = 20 };
            timer.Tick += (_, _) =>
            {
                Form? dialog = Application.OpenForms.Cast<Form>().FirstOrDefault(window => window.Name == "AboutRadimHub");
                if (dialog is null || !dialog.Visible || !dialog.IsHandleCreated) return;
                timer.Stop();
                try
                {
                    Check(dialog.BackColor.ToArgb() == ShellPalette.For(theme).Canvas.ToArgb(), "About theme stale");
                    TextBox details = Find<TextBox>(dialog, "AboutVersions");
                    foreach (string text in new[] { $"RadimNexus Shell  {ComponentVersion.Of(typeof(MainForm))}", $"Core  {ComponentVersion.Of(typeof(ModuleHost))}", $"Contracts  {ComponentVersion.Of(typeof(IModule))}", $"Pathfinder  {ComponentVersion.Of(typeof(RozcestnikModule))}", $"Prism  {ComponentVersion.Of(typeof(ImageConverterModule))}", "Společné API: 1" })
                        Check(details.Text.Contains(text), "Missing About information: " + text);
                    Control plate = Find<Control>(dialog, "AboutBrandLogo");
                    Check(plate.AccessibilityObject.Role == AccessibleRole.Graphic && plate.AccessibleName == "Oficiální logo RadimNexus", "Logo accessibility missing");
                    using Bitmap snapshot = Capture(dialog);
                    var logoBounds = new Rectangle(dialog.PointToClient(plate.PointToScreen(Point.Empty)), plate.ClientSize);
                    using Bitmap logo = snapshot.Clone(logoBounds, PixelFormat.Format32bppArgb);
                    ShellPalette palette = ShellPalette.For(theme);
                    Check(logo.GetPixel(logo.Width / 2, 5).ToArgb() == palette.Surface.ToArgb(), "Logo plate must follow the theme surface: " + theme + " " + logo.GetPixel(logo.Width / 2, 5));
                    // Wordmark "Radim": white on the dark surface, navy on the light one; "Nexus" stays blue in both.
                    Color[] row = Enumerable.Range(0, logo.Width).Select(x => logo.GetPixel(x, logo.Height / 2)).ToArray();
                    Check(row.Any(pixel => theme == HubTheme.Dark ? pixel.R > 220 && pixel.G > 220 && pixel.B > 220 : pixel.R < 40 && pixel.G < 50 && pixel.B < 70),
                        "Theme variant of the horizontal logo is absent: " + theme);
                    Check(row.Any(pixel => pixel.B > 200 && pixel.R < 60), "Blue part of the horizontal logo is absent");
                    HubButton close = Find<HubButton>(dialog, "CloseAbout");
                    Check(close.Visible && close.CanSelect && dialog.ClientRectangle.Contains(dialog.RectangleToClient(close.RectangleToScreen(close.ClientRectangle))), "About close button clipped/inaccessible");
                    Check(details.ReadOnly && details.CanSelect && details.AccessibleName is not null, "Version text inaccessible");
                    if (screenshots is not null)
                        snapshot.Save(Path.Combine(screenshots, "branding-about-" + theme.ToString().ToLowerInvariant() + ".png"), ImageFormat.Png);
                    close.Focus(); Check(close.Focused, "About button cannot receive keyboard focus");
                    visited = true;
                    typeof(Control).GetMethod("ProcessDialogKey", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(close, [Keys.Escape]);
                    Check(dialog.DialogResult == DialogResult.OK, "Escape did not accept the Close action");
                }
                catch (Exception exception) { failure = exception; dialog.Close(); }
            };
            timer.Start(); Find<HubButton>(form, "ShellAbout").PerformClick(); timer.Stop();
            if (failure is not null) throw failure;
            Check(!Application.OpenForms.Cast<Form>().Any(window => window.Name == "AboutRadimHub"), "Escape did not close About");
            Check(visited && form.ActiveModuleId is null, "About changed navigation or was not shown");
        }
    });
    private static Bitmap Capture(Control control)
    {
        control.Refresh(); Application.DoEvents();
        if (control is not Form && control.FindForm() is Form form)
        {
            // PrintWindow on a child HWND can return a black surface. Capture the live
            // top-level window and take the exact client bounds of the requested child.
            using Bitmap window = Capture(form);
            var bounds = new Rectangle(form.PointToClient(control.PointToScreen(Point.Empty)), control.ClientSize);
            return window.Clone(bounds, PixelFormat.Format32bppArgb);
        }
        var bitmap = new Bitmap(control.ClientSize.Width, control.ClientSize.Height);
        using Graphics graphics = Graphics.FromImage(bitmap); nint context = graphics.GetHdc();
        try { Check(PrintWindow(control.Handle, context, 1), "Cannot capture live branding UI"); }
        finally { graphics.ReleaseHdc(context); }
        return bitmap;
    }
    private static void Save(Control control, string directory, string name)
    {
        Directory.CreateDirectory(directory); using Bitmap bitmap = Capture(control);
        bitmap.Save(Path.Combine(directory, name + ".png"), ImageFormat.Png);
    }
    private static void WithShell(Action<MainForm, TaskService> test)
    {
        using var temp = new TestDirectory(); string path = Path.Combine(temp.Root, "links.json");
        RozcestnikIntegrationTests.CreateFile(path);
        using var tasks = new TaskService(); using var module = new RozcestnikModule(path); using var converter = new ImageConverterModule();
        using var host = new ModuleHost([module, converter], new(temp.Root), tasks);
        using var form = new MainForm(host, tasks, new(Path.Combine(temp.Root, "settings")));
        try { form.Show(); test(form, tasks); }
        finally { form.Close(); Pump(() => form.IsDisposed); }
    }
    private static void Packaged()
    {
        using var temp = new TestDirectory();
        foreach (string file in Directory.GetFiles(AppContext.BaseDirectory))
            File.Copy(file, Path.Combine(temp.Root, Path.GetFileName(file)));
        Check(!Directory.Exists(Path.Combine(temp.Root, "assets")), "Packaged test accidentally includes sources");
        using Process process = Process.Start(new ProcessStartInfo(Path.Combine(temp.Root, "RadimHub.Tests.exe"), "--branding-packaged")
        {
            WorkingDirectory = temp.Root, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true
        }) ?? throw new InvalidOperationException("Cannot launch packaged branding test");
        Task<string> stdout = process.StandardOutput.ReadToEndAsync(), stderr = process.StandardError.ReadToEndAsync();
        Check(process.WaitForExit(45000), "Packaged branding test timeout");
        Check(process.ExitCode == 0, stdout.GetAwaiter().GetResult() + stderr.GetAwaiter().GetResult());
    }
    public static void PackagedChild()
    {
        Check(!Directory.Exists(Path.Combine(Environment.CurrentDirectory, "assets")), "Assets must not exist in packaged test");
        Resources(); Executable(); Dialogs(null);
    }
    private sealed class TestDirectory : IDisposable
    {
        public string Root { get; } = Path.Combine(Path.GetTempPath(), "RadimHub-branding-" + Guid.NewGuid().ToString("N"));
        public TestDirectory() => Directory.CreateDirectory(Root);
        public void Dispose()
        {
            string root = Path.GetFullPath(Root), parent = Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            Check(root.StartsWith(parent, StringComparison.OrdinalIgnoreCase) && Path.GetFileName(root).StartsWith("RadimHub-branding-", StringComparison.Ordinal), "Unsafe test cleanup path");
            Directory.Delete(root, true);
        }
    }
    private delegate bool EnumResourceName(nint module, nint type, nint name, nint parameter);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern nint LoadLibraryEx(string path, nint file, uint flags);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern bool EnumResourceNames(nint module, nint type, EnumResourceName callback, nint parameter);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern nint FindResource(nint module, nint name, nint type);
    [DllImport("kernel32.dll")] private static extern nint LoadResource(nint module, nint resource);
    [DllImport("kernel32.dll")] private static extern nint LockResource(nint resource);
    [DllImport("kernel32.dll")] private static extern uint SizeofResource(nint module, nint resource);
    [DllImport("kernel32.dll")] private static extern bool FreeLibrary(nint module);
    [DllImport("user32.dll")] private static extern nint SendMessage(nint handle, uint message, nint wParam, nint lParam);
    [DllImport("user32.dll")] private static extern bool PrintWindow(nint handle, nint context, uint flags);
    [DllImport("user32.dll")] private static extern nint CreateIconFromResourceEx(byte[] bytes, uint size, bool icon, uint version, int width, int height, uint flags);
    [DllImport("user32.dll")] private static extern bool DestroyIcon(nint icon);
}
