using System.ComponentModel;
using System.Runtime.InteropServices;

namespace RadimHub.Controls;

// Reserve a non-client frame around the real edit window. Selection, caret,
// clipboard, IME and horizontal scrolling stay inside the native client area.
public class FluentTextBox : TextBox, IAccentControl
{
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color Accent { get; set; } = SystemColors.Highlight;
    private bool invalid;
    [DefaultValue(false)]
    public bool InvalidInput
    {
        get => invalid;
        set { if (invalid != value) { invalid = value; RefreshFrame(); } }
    }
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
        Height = ControlTokens.Height;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct Rect { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll")] private static extern nint GetWindowDC(nint window);
    [DllImport("user32.dll")] private static extern int ReleaseDC(nint window, nint dc);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(nint window, out Rect bounds);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(nint window, nint insertAfter,
        int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")] private static extern bool RedrawWindow(nint window, nint rect, nint region, uint flags);
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); RefreshFrame(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); RefreshFrame(); }
    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); RefreshFrame(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); RefreshFrame(); }
    protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); RefreshFrame(); }
    protected override void OnBackColorChanged(EventArgs e) { base.OnBackColorChanged(e); RefreshFrame(); }
    protected override void OnFontChanged(EventArgs e) { base.OnFontChanged(e); RecalculateFrame(); }
    protected override void OnDpiChangedAfterParent(EventArgs e) { base.OnDpiChangedAfterParent(e); RecalculateFrame(); }

    private void RecalculateFrame()
    {
        if (IsHandleCreated && Framed)
            SetWindowPos(Handle, 0, 0, 0, 0, 0, 0x37); // FRAMECHANGED | NOACTIVATE | NOZORDER | NOMOVE | NOSIZE
    }

    private void RefreshFrame()
    {
        if (IsHandleCreated && Framed) RedrawWindow(Handle, 0, 0, 0x401); // RDW_FRAME | RDW_INVALIDATE
    }
    private void DrawFrame(Graphics g)
    {
        if (!GetWindowRect(Handle, out var window)) return;
        var client = RectangleToScreen(ClientRectangle);
        client.Offset(-window.Left, -window.Top);
        var bounds = new Rectangle(0, 0, window.Right - window.Left, window.Bottom - window.Top);
        var state = g.Save();
        g.ExcludeClip(client);
        using var backdrop = new SolidBrush(Parent?.BackColor ?? SystemColors.Control);
        g.FillRectangle(backdrop, bounds);
        Color edge = invalid && Enabled ? ControlTokens.On(BackColor).Error : FluentPaint.Edge(this, Accent);
        FluentPaint.Frame(this, g, edge, BackColor, flatFill: true, bounds: bounds);
        g.Restore(state);
    }
    protected override void WndProc(ref Message m)
    {
        if (Framed && m.Msg == 0x83 && m.LParam != 0) // WM_NCCALCSIZE: first RECT in either message form
        {
            var r = Marshal.PtrToStructure<Rect>(m.LParam);
            int dx = Math.Min(LogicalToDeviceUnits(ControlTokens.PaddingX), Math.Max(0, (r.Right - r.Left - 1) / 2));
            int height = r.Bottom - r.Top;
            int edge = Math.Min(LogicalToDeviceUnits(4), Math.Max(0, (height - 1) / 2));
            int spare = Math.Max(edge * 2, height - Font.Height - LogicalToDeviceUnits(2));
            r.Left += dx; r.Right -= dx; r.Top += spare / 2; r.Bottom -= (spare + 1) / 2;
            Marshal.StructureToPtr(r, m.LParam, false);
            m.Result = 0; return;
        }
        base.WndProc(ref m);
        if (!Framed || !IsHandleCreated || Parent == null) return;
        if (m.Msg == 15 && !Focused && TextLength == 0 && PlaceholderText.Length > 0)
        {
            using var g = Graphics.FromHwnd(Handle);
            using var background = new SolidBrush(BackColor);
            g.FillRectangle(background, ClientRectangle);
            TextRenderer.DrawText(g, PlaceholderText, Font, ClientRectangle, ControlTokens.On(BackColor).Muted,
                TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
                TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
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
