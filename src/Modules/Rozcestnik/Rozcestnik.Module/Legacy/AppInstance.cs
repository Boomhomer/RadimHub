using System.Runtime.InteropServices;

namespace Rozcestnik;

internal static class AppInstance
{
    public const string MutexName =
        @"Local\Rozcestnik-6D49E4A8-90C8-45B4-A94C-1B5DCBD77184";
    public const string ActivationEventName =
        @"Local\Rozcestnik.Activate-6D49E4A8-90C8-45B4-A94C-1B5DCBD77184";
    public const string WindowTitle = "Pathfinder";

    public static void ActivateRunningInstance(
        EventWaitHandle activationEvent)
    {
        AllowSetForegroundWindow(-1);
        activationEvent.Set();
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AllowSetForegroundWindow(int processId);
}
