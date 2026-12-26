using System.Runtime.InteropServices;

namespace RadimHub.PdfProcessing;

/// <summary>
/// FPDF_FORMFILLINFO version 1 for drawing only: every callback exists and does nothing, so no form can make PDFium call
/// a null pointer. Links, named actions, timers and page requests of a document have no effect, scripts are not available.
/// </summary>
internal static class FormCallbacks
{
    private const int Size = 512, Slots = 14, LocalTimeSlot = 6;

    // On Windows x64 the caller owns the arguments, so one function without parameters serves every callback that
    // returns nothing, a number or a pointer. The local time is returned as a structure and needs its own function.
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate nint Nothing();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate SystemTime LocalTime(nint info);
    [StructLayout(LayoutKind.Sequential)]
    private struct SystemTime { public ushort Year, Month, DayOfWeek, Day, Hour, Minute, Second, Milliseconds; }

    // Kept in static fields: PDFium holds the pointers for as long as a document is open.
    private static readonly Nothing DoNothing = () => 0;
    private static readonly LocalTime Now = _ =>
    {
        DateTime now = DateTime.Now;
        return new()
        {
            Year = (ushort)now.Year, Month = (ushort)now.Month, DayOfWeek = (ushort)now.DayOfWeek, Day = (ushort)now.Day,
            Hour = (ushort)now.Hour, Minute = (ushort)now.Minute, Second = (ushort)now.Second, Milliseconds = (ushort)now.Millisecond
        };
    };

    /// <summary>Version, then the pointers Release (0) to FFI_DoGoToAction (14); the rest, JavaScript included, stays zero.</summary>
    internal static nint Allocate()
    {
        nint info = Marshal.AllocHGlobal(Size);
        Marshal.Copy(new byte[Size], 0, info, Size);
        Marshal.WriteInt32(info, 1);
        nint nothing = Marshal.GetFunctionPointerForDelegate(DoNothing), now = Marshal.GetFunctionPointerForDelegate(Now);
        for (int slot = 0; slot <= Slots; slot++) Marshal.WriteIntPtr(info, 8 + slot * nint.Size, slot == LocalTimeSlot ? now : nothing);
        return info;
    }
}
