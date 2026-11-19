using System.ComponentModel;
using System.Runtime.InteropServices;

namespace RadimHub.Controls;

// Reserve a non-client frame around the real edit window. Selection, caret,
// clipboard, IME and horizontal scrolling stay inside the native client area.
public sealed class FluentTextBox : TextBox, IAccentControl
{
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color Accent { get; set; } = SystemColors.Highlight;
    private bool Framed => !Multiline && BorderStyle != BorderStyle.None && !SystemInformation.HighContrast;
    protected override CreateParams CreateParams
    {
        get
        {
            var p = base.CreateParams;
            if (Framed) { p.Style &= ~0x00800000; p.ExStyle &= ~0x200; } // WS_BORDER, WS_EX_CLIENTEDGE
            return p;
        }
    }
    public FluentTextBox()
    {
        AutoSize = false;
        BorderStyle = BorderStyle.FixedSingle;
        Height = 34;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct Rect { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll")] private static extern nint GetWindowDC(nint window);
    [DllImport("user32.dll")] private static extern int ReleaseDC(nint window, nint dc);
    [DllImport("user32.dll")] private static extern bool RedrawWindow(nint window, nint rect, nint region, uint flags);
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); RefreshFrame(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); RefreshFrame(); }
    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); RefreshFrame(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); RefreshFrame(); }
    protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); RefreshFrame(); }
    protected override void OnBackColorChanged(EventArgs e) { base.OnBackColorChanged(e); RefreshFrame(); }
    private void RefreshFrame()
    {
        if (IsHandleCreated && Framed) RedrawWindow(Handle, 0, 0, 0x401); // RDW_FRAME | RDW_INVALIDATE
    }
    private void DrawFrame(Graphics g)
    {
        var client = RectangleToScreen(ClientRectangle);
        var window = Parent!.RectangleToScreen(Bounds);
        client.Offset(-window.X, -window.Y);
        var state = g.Save();
        g.ExcludeClip(client);
        using var backdrop = new SolidBrush(Parent.BackColor);
        g.FillRectangle(backdrop, 0, 0, Width, Height);
        FluentPaint.Frame(this, g, FluentPaint.Edge(this, Accent), BackColor);
        g.Restore(state);
    }
    protected override void WndProc(ref Message m)
    {
        if (Framed && m.Msg == 0x83 && m.LParam != 0) // WM_NCCALCSIZE: first RECT in either message form
        {
            var r = Marshal.PtrToStructure<Rect>(m.LParam);
            int dx = Math.Min(LogicalToDeviceUnits(10), Math.Max(0, (r.Right - r.Left - 1) / 2));
            int dy = Math.Max(0, (r.Bottom - r.Top - Font.Height - 2) / 2);
            r.Left += dx; r.Right -= dx; r.Top += dy; r.Bottom -= dy;
            Marshal.StructureToPtr(r, m.LParam, false);
            m.Result = 0; return;
        }
        base.WndProc(ref m);
        if (!Framed || !IsHandleCreated || Parent == null) return;
        if (m.Msg == 0x85)
        {
            nint dc = GetWindowDC(Handle);
            if (dc == 0) return;
            try { using var g = Graphics.FromHdc(dc); DrawFrame(g); }
            finally { ReleaseDC(Handle, dc); }
        }
        else if (m.Msg == 0x317 && m.WParam != 0)
        {
            using var g = Graphics.FromHdc(m.WParam);
            DrawFrame(g);
        }
    }
}
