using System.Runtime.InteropServices;

namespace Rozcestnik;

internal static class GlobalHotKey
{
    public const int Identifier = 0x524F;
    public const int MessageId = 0x0312;

    [Flags]
    internal enum Modifiers : uint
    {
        Alt = 0x0001,
        Control = 0x0002,
        NoRepeat = 0x4000
    }

    public static bool TryRegister(
        nint windowHandle,
        int identifier,
        Modifiers modifiers,
        Keys key)
    {
        return RegisterHotKey(
            windowHandle,
            identifier,
            (uint)modifiers,
            (uint)key);
    }

    public static void Unregister(nint windowHandle, int identifier)
    {
        UnregisterHotKey(windowHandle, identifier);
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RegisterHotKey(
        nint windowHandle,
        int identifier,
        uint modifiers,
        uint virtualKey);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnregisterHotKey(
        nint windowHandle,
        int identifier);
}
