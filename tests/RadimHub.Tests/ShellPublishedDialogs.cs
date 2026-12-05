using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

internal static partial class XmlRestorePlanTests
{
    private static string ObservePublishedDialog(Process process, string title, string expected, string screenshot)
    {
        nint dialog = 0;
        var timer = Stopwatch.StartNew();
        while (dialog == 0)
        {
            Assert(!process.HasExited && timer.Elapsed < TimeSpan.FromSeconds(50), $"Published process {process.Id} did not show {title}.");
            EnumWindows((window, _) =>
            {
                GetWindowThreadProcessId(window, out uint pid);
                if (pid != process.Id || !IsWindowVisible(window)) return true;
                var caption = new StringBuilder(160);
                GetWindowText(window, caption, caption.Capacity);
                if (caption.ToString() != title) return true;
                dialog = window;
                return false;
            }, 0);
            if (dialog == 0) Thread.Sleep(40);
        }

        var lines = new List<string>();
        EnumChildWindows(dialog, (child, context) =>
        {
            var value = new StringBuilder(1500);
            SendMessageTimeout(child, 0x000D, (nuint)value.Capacity, value, 2, 1000, out _);
            if (value.Length > 0) lines.Add(value.ToString());
            return true;
        }, 0);
        string text = string.Join(Environment.NewLine, lines);
        Assert(text.Contains(expected, StringComparison.Ordinal), $"The {title} dialog did not contain the expected text: {text}");
        Assert(GetWindowRect(dialog, out var bounds), "Cannot measure the dialog.");
        using var bitmap = new Bitmap(bounds.Right - bounds.Left, bounds.Bottom - bounds.Top);
        using (var graphics = Graphics.FromImage(bitmap))
        {
            nint dc = graphics.GetHdc();
            try { Assert(PrintWindow(dialog, dc, 2), "Cannot capture the actual published dialog."); }
            finally { graphics.ReleaseHdc(dc); }
        }
        bitmap.Save(screenshot);
        Assert(PostMessage(dialog, 0x0010, 0, 0), "Cannot dismiss the dialog."); // WM_CLOSE
        return text;
    }

    private delegate bool WindowVisitor(nint window, nint context);

    [StructLayout(LayoutKind.Sequential)]
    private struct PublishedRect { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll")] private static extern bool EnumWindows(WindowVisitor visitor, nint context);
    [DllImport("user32.dll")] private static extern bool EnumChildWindows(nint window, WindowVisitor visitor, nint context);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint window, out uint pid);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint window);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(nint window, StringBuilder text, int length);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern nint SendMessageTimeout(nint window, uint message,
        nuint wParam, StringBuilder text, uint flags, uint timeout, out nuint result);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(nint window, out PublishedRect rect);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool PostMessage(nint window, uint message, nuint wParam, nint lParam);
}
