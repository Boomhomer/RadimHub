using System.Diagnostics;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;
using RadimHub.Core;
using RadimHub.ImageProcessing;
using RadimHub.Modules.ImageConverter;
using RadimHub.Shell;
using static ImageWorkspaceTests;

/// <summary>
/// IC-E7.1 (E7-R03): the context actions against the real Windows shell, without the test hook. Synthetic files in a
/// folder whose path has spaces, Czech diacritics and common special characters. Explorer windows are found and checked
/// through the Shell.Application automation (folder and selected items); a file opened in its application is found by
/// a new visible window whose title names it. Opened windows are closed again. A check the environment cannot make is
/// reported as NOT VERIFIED (remaining manual qualification), never as passed. Run separately: --prism-shell-live.
/// </summary>
internal static class IceShellLiveTests
{
    internal static void Register(Action<string, Action> run) => run("IC-E7.1 live shell: open and show original and result, missing file, special paths", Live);

    private static void Check(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    private static readonly List<string> Report = [];
    private static void Note(string check, bool? verified, string detail)
    {
        string line = $"    {(verified switch { true => "VERIFIED", false => "NOT VERIFIED", null => "INFO" }),-12} {check}: {detail}";
        Report.Add(line); Console.WriteLine(line);
    }

    private static void Live()
    {
        string root = Path.Combine(Path.GetTempPath(), "RadimHub-E7-" + Guid.NewGuid().ToString("N"));
        string folder = Path.Combine(root, "Zkouška – mezery & (závorky), #1 ü+@[x]'!");
        string output = Path.Combine(root, "Výstup – č. 1 & spol");
        Directory.CreateDirectory(folder);
        string original = Path.Combine(folder, "Žluťoučký kůň – 01 (kopie) & spol, č. 2.png");
        using (var image = new Bitmap(320, 200))
        {
            using (var g = Graphics.FromImage(image)) g.Clear(Color.DarkCyan);
            image.Save(original, ImageFormat.Png);
        }
        Note("association .png", null, Association(".png"));
        Note("association .jpg", null, Association(".jpg"));
        var tasks = new TaskService();
        var module = new ImageConverterModule();
        var paths = new HubPaths(root);
        var host = new ModuleHost([module], paths, tasks);
        var shell = new MainForm(host, tasks, new(Path.Combine(root, "settings"))) { ClientSize = new(1280, 820), StartPosition = FormStartPosition.Manual, Location = new(20, 20) };
        try
        {
            shell.Show(); shell.OpenModule("ImageConverter"); Application.DoEvents();
            var view = (ConverterWorkspace)module.Screen;
            Check(view.ShellActionForTest is null, "a test hook is set");
            view.Import([new ImageBatchInput(original)]); Pump(() => !view.Importing, 120);
            Check(view.Items.Count == 1, "import");
            view.Controls.Find("OutputLocation", true).OfType<ComboBox>().Single().SelectedIndex = 0;
            view.Controls.Find("OutputDirectory", true).OfType<TextBox>().Single().Text = output; Application.DoEvents();
            view.StartBatch(); Pump(() => view.BatchRunning || view.LastBatchResult is not null, 30); Pump(() => !view.BatchRunning && tasks.IsQuiescent, 120);
            string result = view.Outcomes[original].Result.Image!.OutputPath!;
            Check(File.Exists(result), "result");
            Note("paths", null, original + " | " + result);
            var list = view.Controls.Find("Images", true).OfType<ListView>().Single();
            list.SelectedIndices.Clear(); list.SelectedIndices.Add(0); list.Items[0].Focused = true;
            Pump(() => view.SelectedPaths.Contains(original));
            var status = view.Controls.Find("WorkspaceStatus", true).OfType<Label>().Single();
            void Act(Action action)
            {
                action();
                if (view.ShellActionCompletion is { } done) Pump(() => done.IsCompleted, 30);
                Pump(() => view.ShellActionCompletion is null, 30);
            }

            // Show in Explorer: a window of the folder with exactly the file selected.
            foreach (var (name, file, action) in new (string, string, Action)[] { ("show original", original, view.ShowOriginal), ("show result", result, view.ShowResult) })
            {
                var before = ExplorerWindows();
                Act(action);
                Check(!status.Text.Contains("nelze") && !status.Text.Contains("není"), name + ": " + status.Text);
                var found = WaitExplorer(before, w => SamePath(w.Folder, Path.GetDirectoryName(file)!) && w.Selected.Any(s => SamePath(s, file)));
                Note(name + " in Explorer", found is not null, found is null ? "no Explorer window with the file selected within 20 s; status: " + status.Text
                    : $"folder {found.Folder}, selected {string.Join(", ", found.Selected)}");
                CloseExplorer(before);
            }

            // Open with the associated application: a new visible window naming the file.
            foreach (var (name, file, action) in new (string, string, Action)[] { ("open original", original, view.OpenOriginal), ("open result", result, view.OpenResult) })
            {
                var before = Windows();
                Act(action);
                Check(!status.Text.Contains("nelze") && !status.Text.Contains("není"), name + ": " + status.Text);
                string stem = Path.GetFileNameWithoutExtension(file);
                var window = WaitWindow(before, title => title.Contains(stem[..12], StringComparison.CurrentCultureIgnoreCase));
                Note(name + " in its application", window is not null, window is null
                    ? $"no new window naming the file within 20 s (handler {Association(Path.GetExtension(file))}); status: {status.Text}"
                    : $"window \"{window.Value.Title}\" of process {window.Value.Process}");
                if (window is { } opened) Close(opened.Handle);
            }

            // A missing result: its existing parent folder opens in Explorer.
            File.Delete(result);
            {
                var before = ExplorerWindows();
                Act(view.ShowResult);
                Check(status.Text.Contains("už není") && status.Text.Contains("Otevřena"), "missing result status: " + status.Text);
                var found = WaitExplorer(before, w => SamePath(w.Folder, output));
                Note("missing result opens its folder", found is not null, found is null ? "no Explorer window of the folder within 20 s; status: " + status.Text
                    : $"folder {found.Folder}; status: {status.Text}");
                CloseExplorer(before);
            }
        }
        finally
        {
            if (!shell.IsDisposed) { shell.Close(); Pump(() => shell.IsDisposed, 60); }
            shell.Dispose(); host.Dispose(); module.Dispose(); tasks.Dispose();
            Directory.CreateDirectory("TestResults");
            File.WriteAllLines(Path.Combine("TestResults", "ice-shell-live.txt"), Report);
            if (Path.GetFileName(root).StartsWith("RadimHub-E7-") && Directory.Exists(root))
                try { Directory.Delete(root, true); } catch (IOException) { }
        }
    }

    private static bool SamePath(string? a, string b) => a is not null && string.Equals(Path.GetFullPath(a).TrimEnd('\\'), Path.GetFullPath(b).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);

    private sealed record ExplorerWindow(nint Handle, string? Folder, string[] Selected, object Window);

    /// <summary>The Explorer windows (and tabs) of the shell with their folder and selection.</summary>
    private static List<ExplorerWindow> ExplorerWindows()
    {
        var found = new List<ExplorerWindow>();
        dynamic application = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application")!)!;
        foreach (dynamic window in application.Windows())
        {
            try
            {
                string? folder = window.Document.Folder.Self.Path;
                var selected = new List<string>();
                foreach (dynamic item in window.Document.SelectedItems()) selected.Add((string)item.Path);
                found.Add(new((nint)(long)window.HWND, folder, selected.ToArray(), window));
            }
            catch (Exception error) when (error is COMException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException or InvalidCastException) { }
        }
        return found;
    }

    private static ExplorerWindow? WaitExplorer(List<ExplorerWindow> before, Func<ExplorerWindow, bool> wanted)
    {
        var watch = Stopwatch.StartNew();
        while (watch.Elapsed.TotalSeconds < 20)
        {
            Application.DoEvents();
            if (ExplorerWindows().FirstOrDefault(wanted) is { } window) return window;
            Thread.Sleep(250);
        }
        return null;
    }

    /// <summary>Closes the Explorer windows that were not there before.</summary>
    private static void CloseExplorer(List<ExplorerWindow> before)
    {
        Thread.Sleep(500);
        foreach (var window in ExplorerWindows().Where(w => before.All(b => !SamePath(b.Folder, w.Folder ?? "?") || b.Handle != w.Handle)))
            if (window.Folder is { } f && f.Contains("RadimHub-E7-", StringComparison.OrdinalIgnoreCase))
                try { ((dynamic)window.Window).Quit(); } catch (COMException) { }
    }

    private static Dictionary<nint, string> Windows()
    {
        var windows = new Dictionary<nint, string>();
        EnumWindows((handle, _) =>
        {
            if (!IsWindowVisible(handle)) return true;
            var text = new StringBuilder(512);
            GetWindowText(handle, text, text.Capacity);
            if (text.Length > 0) windows[handle] = text.ToString();
            return true;
        }, 0);
        return windows;
    }

    private static (nint Handle, string Title, string Process)? WaitWindow(Dictionary<nint, string> before, Func<string, bool> wanted)
    {
        var watch = Stopwatch.StartNew();
        while (watch.Elapsed.TotalSeconds < 20)
        {
            Application.DoEvents();
            foreach (var (handle, title) in Windows())
                if ((!before.TryGetValue(handle, out var old) || old != title) && wanted(title))
                {
                    GetWindowThreadProcessId(handle, out uint id);
                    string process = "?";
                    try { process = Process.GetProcessById((int)id).ProcessName; } catch (ArgumentException) { }
                    return (handle, title, process);
                }
            Thread.Sleep(250);
        }
        return null;
    }

    private static void Close(nint handle) => PostMessage(handle, 0x0010, 0, 0); // WM_CLOSE

    private static string Association(string extension)
    {
        uint size = 1024; var text = new StringBuilder((int)size);
        int result = AssocQueryString(0, 2, extension, null, text, ref size); // ASSOCSTR_EXECUTABLE
        var name = new StringBuilder(1024); uint nameSize = 1024;
        AssocQueryString(0, 4, extension, null, name, ref nameSize); // ASSOCSTR_FRIENDLYAPPNAME
        return result == 0 ? $"{name} ({text})" : $"none (0x{result:X8})";
    }

    private delegate bool EnumProc(nint handle, nint parameter);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumProc callback, nint parameter);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint handle);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(nint handle, StringBuilder text, int count);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint handle, out uint process);
    [DllImport("user32.dll")] private static extern bool PostMessage(nint handle, int message, nint wParam, nint lParam);
    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
    private static extern int AssocQueryString(int flags, int kind, string association, string? extra, StringBuilder output, ref uint size);
}
