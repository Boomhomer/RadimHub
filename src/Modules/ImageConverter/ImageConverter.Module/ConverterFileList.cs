using System.Runtime.InteropServices;
using RadimHub.Controls;

namespace RadimHub.Modules.ImageConverter;

internal sealed class ConverterFileList : ListView
{
    private readonly ImageList rowMetrics = new();
    private readonly HeaderLayout header;
    private Font? headerFont;
    private int hotRow = -1;
    private ControlTokens palette = ControlTokens.Dark;
    private Color accent;
    private bool dark;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Func<int, bool>? IsProblem { get; set; }

    public ConverterFileList()
    {
        header = new HeaderLayout(this);
        GridLines = false;
        DoubleBuffered = true;
        SmallImageList = rowMetrics;
    }

    internal void ApplyPalette(ControlTokens tokens, Color moduleAccent, bool darkMode)
    {
        palette = tokens;
        accent = moduleAccent;
        dark = darkMode;
        if (IsHandleCreated) ThemeScrollbars();
        Invalidate(true);
    }

    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
    private static extern int SetWindowTheme(nint hwnd, string? app, string? id);
    [DllImport("user32.dll")]
    private static extern nint SendMessage(nint hwnd, int msg, nint wParam, nint lParam);

    private void ThemeScrollbars() => SetWindowTheme(Handle, SystemInformation.HighContrast ? null : dark ? "DarkMode_Explorer" : "Explorer", null);

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        var handle = SendMessage(Handle, 0x101F, 0, 0); // LVM_GETHEADER
        if (handle != 0) header.AssignHandle(handle);
        UpdateMetrics();
        ThemeScrollbars();
    }

    protected override void OnHandleDestroyed(EventArgs e)
    {
        if (header.Handle != 0) header.ReleaseHandle();
        base.OnHandleDestroyed(e);
    }

    protected override void OnDpiChangedAfterParent(EventArgs e)
    {
        base.OnDpiChangedAfterParent(e);
        UpdateMetrics();
    }

    protected override void OnFontChanged(EventArgs e)
    {
        if (IsHandleCreated) UpdateMetrics();
        base.OnFontChanged(e);
        headerFont?.Dispose();
        headerFont = null;
    }

    private void UpdateMetrics()
    {
        header.Height = Math.Max(LogicalToDeviceUnits(29), Font.Height + LogicalToDeviceUnits(6));
        // The details view derives its native row and hit-test height from the small-image list.
        rowMetrics.ImageSize = new Size(1, Math.Min(256, Math.Max(LogicalToDeviceUnits(25), Font.Height + LogicalToDeviceUnits(4))));
        SendMessage(Handle, 0x0005, 0, (ClientSize.Height << 16) | (ClientSize.Width & 0xffff)); // WM_SIZE relays HDM_LAYOUT
    }

    private sealed class HeaderLayout(ConverterFileList owner) : NativeWindow
    {
        internal int Height;
        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            // The native header paints the area after its last item separately from owner-drawn cells.
            if (m.Msg is 0x000F or 0x0317 or 0x0318 && !SystemInformation.HighContrast)
            {
                int end = owner.Columns.Cast<ColumnHeader>().Sum(column => column.Width);
                if (end < owner.ClientSize.Width)
                {
                    using var graphics = m.WParam == 0 ? Graphics.FromHwnd(Handle) : Graphics.FromHdc(m.WParam);
                    using var surface = new SolidBrush(owner.palette.Raised);
                    graphics.FillRectangle(surface, end, 0, owner.ClientSize.Width - end, Height);
                    using var edge = new Pen(owner.palette.Border);
                    graphics.DrawLine(edge, end, Height - 1, owner.ClientSize.Width, Height - 1);
                }
            }
            if (m.Msg != 0x1205 || m.Result == 0 || Height == 0) return; // HDM_LAYOUT
            var rect = Marshal.ReadIntPtr(m.LParam);
            var pos = Marshal.ReadIntPtr(m.LParam, IntPtr.Size);
            int heightOffset = 2 * IntPtr.Size + 3 * sizeof(int); // WINDOWPOS.cy
            int extra = Height - Marshal.ReadInt32(pos, heightOffset);
            Marshal.WriteInt32(pos, heightOffset, Height);
            Marshal.WriteInt32(rect, sizeof(int), Marshal.ReadInt32(rect, sizeof(int)) + extra);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NotificationHeader
    {
        internal nint Window, Id;
        internal int Code;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct CustomDraw
    {
        internal NotificationHeader Header;
        internal int Stage;
        internal nint DeviceContext;
    }

    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);
        // Explorer draws column guides in unused space even with LVS_EX_GRIDLINES off.
        // Use the list's paint DC so cleanup shares its clipping and double buffer.
        if (m.Msg != 0x204E || m.LParam == 0 || SystemInformation.HighContrast) return; // reflected WM_NOTIFY
        var notification = Marshal.PtrToStructure<NotificationHeader>(m.LParam);
        if (notification.Code != -12 || notification.Window != Handle) return; // NM_CUSTOMDRAW
        var draw = Marshal.PtrToStructure<CustomDraw>(m.LParam);
        if (draw.Stage == 1) m.Result |= 0x10; // CDDS_PREPAINT: request CDDS_POSTPAINT
        if (draw.Stage != 2) return;
        using var graphics = Graphics.FromHdc(draw.DeviceContext);
        using var surface = new SolidBrush(palette.Panel);
        var area = ClientRectangle;
        int count = VirtualListSize;
        int bottom = count == 0 ? header.Height : Math.Clamp(GetItemRect(count - 1).Bottom, header.Height, Math.Max(area.Height, header.Height));
        if (bottom < area.Height)
            graphics.FillRectangle(surface, 0, bottom, area.Width, area.Height - bottom);
        int end = Columns.Cast<ColumnHeader>().Sum(column => column.Width);
        if (end < area.Width && bottom > header.Height)
            graphics.FillRectangle(surface, end, header.Height, area.Width - end, bottom - header.Height);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        SetHotRow(GetItemAt(e.X, e.Y)?.Index ?? -1);
    }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); SetHotRow(-1); }
    private void SetHotRow(int next)
    {
        if (hotRow == next) return;
        int previous = hotRow;
        hotRow = next;
        if (previous >= 0 && previous < VirtualListSize) RedrawItems(previous, previous, true);
        if (next >= 0 && next < VirtualListSize) RedrawItems(next, next, true);
    }

    private static Color Mix(Color surface, Color ink, int percent) => Color.FromArgb(
        (surface.R * (100 - percent) + ink.R * percent) / 100,
        (surface.G * (100 - percent) + ink.G * percent) / 100,
        (surface.B * (100 - percent) + ink.B * percent) / 100);

    private Rectangle Inset(Rectangle bounds)
    {
        int padding = Math.Min(LogicalToDeviceUnits(9), bounds.Width / 2);
        return Rectangle.Inflate(bounds, -padding, 0);
    }

    private const TextFormatFlags TextFlags = TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter |
        TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.PreserveGraphicsClipping;

    protected override void OnDrawColumnHeader(DrawListViewColumnHeaderEventArgs e)
    {
        if (SystemInformation.HighContrast) { e.DrawDefault = true; return; }
        using var surface = new SolidBrush(palette.Raised);
        e.Graphics.FillRectangle(surface, e.Bounds);
        using var rule = new Pen(palette.Border);
        e.Graphics.DrawLine(rule, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
        headerFont ??= new Font(Font, FontStyle.Bold);
        var align = e.ColumnIndex == 4 ? TextFormatFlags.Right : TextFormatFlags.Left;
        TextRenderer.DrawText(e.Graphics, e.Header?.Text, headerFont, Inset(e.Bounds), palette.Text, TextFlags | align | TextFormatFlags.EndEllipsis);
    }

    protected override void OnDrawSubItem(DrawListViewSubItemEventArgs e)
    {
        if (SystemInformation.HighContrast) { e.DrawDefault = true; return; }
        bool selected = SelectedIndices.Contains(e.ItemIndex);
        bool focused = Focused && e.Item?.Focused == true;
        bool hover = e.ItemIndex == hotRow;
        Color fill = selected ? Mix(palette.Panel, accent, Focused ? 19 : 13) : hover ? Mix(palette.Panel, palette.Raised, 65) : palette.Panel;
        var bounds = e.Bounds;
        if (e.ColumnIndex == 0) bounds.Width = Columns[0].Width;
        using var background = new SolidBrush(fill);
        e.Graphics.FillRectangle(background, bounds);
        using var rule = new Pen(Mix(fill, palette.Border, 20));
        e.Graphics.DrawLine(rule, bounds.Left, bounds.Bottom - 1, bounds.Right, bounds.Bottom - 1);
        if (e.ColumnIndex == 0 && (selected || focused))
        {
            using var mark = new SolidBrush(focused ? accent : Mix(fill, accent, 65));
            int inset = LogicalToDeviceUnits(5);
            e.Graphics.FillRectangle(mark, bounds.Left, bounds.Top + inset, LogicalToDeviceUnits(focused ? 3 : 2), Math.Max(1, bounds.Height - 2 * inset));
        }
        var text = Inset(bounds);
        Color ink = Enabled && (selected || e.ColumnIndex == 0) ? palette.Text : palette.Muted;
        if (e.ColumnIndex == 5 && IsProblem?.Invoke(e.ItemIndex) == true)
            ink = dark ? Mix(palette.Error, palette.Text, 40) : palette.Error;
        var ellipsis = e.ColumnIndex is 1 or 6 ? TextFormatFlags.PathEllipsis : TextFormatFlags.EndEllipsis;
        var align = e.ColumnIndex == 4 ? TextFormatFlags.Right : TextFormatFlags.Left;
        TextRenderer.DrawText(e.Graphics, e.SubItem?.Text, Font, text, ink, TextFlags | align | ellipsis);
    }

    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing) { rowMetrics.Dispose(); headerFont?.Dispose(); }
    }
}
