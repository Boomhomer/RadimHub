using System.Runtime.InteropServices;

namespace Rozcestnik;

internal sealed class BufferedFlowLayoutPanel : FlowLayoutPanel
{
    private const int WmSetRedraw = 0x000B;
    private const uint RdwInvalidate = 0x0001;
    private const uint RdwErase = 0x0004;
    private const uint RdwAllChildren = 0x0080;
    private const uint RdwFrame = 0x0400;

    private int _updateDepth;

    public BufferedFlowLayoutPanel()
    {
        SetStyle(
            ControlStyles.UserPaint |
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw,
            true);

        DoubleBuffered = true;
        UpdateStyles();
    }

    /// <summary>
    /// Pozastaví překreslování během hromadných změn položek. Skrytí, zobrazení
    /// a zrušení oken položek je pak několikanásobně rychlejší.
    /// </summary>
    internal void BeginUpdate()
    {
        if (_updateDepth++ == 0 && IsHandleCreated)
        {
            SendMessage(Handle, WmSetRedraw, IntPtr.Zero, IntPtr.Zero);
        }
    }

    internal void EndUpdate()
    {
        if (_updateDepth == 0 || --_updateDepth > 0 || !IsHandleCreated)
        {
            return;
        }

        SendMessage(Handle, WmSetRedraw, new IntPtr(1), IntPtr.Zero);
        RedrawWindow(Handle, IntPtr.Zero, IntPtr.Zero, RdwInvalidate | RdwErase | RdwAllChildren | RdwFrame);
    }

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RedrawWindow(IntPtr hWnd, IntPtr updateRect, IntPtr updateRegion, uint flags);
}
