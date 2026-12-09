using System.Runtime.InteropServices;

namespace RadimHub.Modules.ImageConverter;

/// <summary>
/// IC-E6.2 (E6-R05): a warning that must reach the user even while the application is ending. The message box runs on a
/// foreground STA thread of its own: it does not depend on the message loop of the closing main window, it is shown in the
/// foreground and on top, and the process does not end before the user dismisses it. Nobody waits for it, so closing the
/// application is never held up or refused because of it.
/// </summary>
internal static class PrismNotice
{
    internal const string UnsavedCaption = "Prism – pracovní seznam neuložen";
    private const uint IconWarning = 0x30, SetForeground = 0x10000, TopMost = 0x40000;

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int MessageBoxW(nint owner, string text, string caption, uint type);

    internal static Thread Show(string text, string caption)
    {
        var thread = new Thread(() => MessageBoxW(0, text, caption, IconWarning | SetForeground | TopMost))
        {
            IsBackground = false,
            Name = "Prism notice"
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return thread;
    }
}
