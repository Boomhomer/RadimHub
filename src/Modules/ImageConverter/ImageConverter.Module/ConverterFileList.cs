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
    // RN-05: the shared workspace motif in the empty area below the last row.
    private readonly WorkspaceBackdrop backdrop;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Func<int, bool>? IsProblem { get; set; }

    public ConverterFileList()
    {
        header = new HeaderLayout(this);
        GridLines = false;
        DoubleBuffered = true;
        SmallImageList = rowMetrics;
        backdrop = new WorkspaceBackdrop(this, "ImageConverter", () => [new Rectangle(0, 0, ClientSize.Width, RowsBottom())], paintSurface: false, horizontalScrollRepaints: true);
    }

    internal WorkspaceBackdrop Backdrop => backdrop;

    private int RowsBottom()
    {
        if (!IsHandleCreated) return ClientSize.Height;
        int count = VirtualListSize, top = header.Height;
        return count == 0 ? top : Math.Clamp(GetItemRect(count - 1).Bottom, top, Math.Max(ClientSize.Height, top));
    }

    internal void ApplyPalette(ControlTokens tokens, Color moduleAccent, bool darkMode)
    {
        palette = tokens;
        accent = moduleAccent;
        dark = darkMode;
        backdrop.ApplyTheme(darkMode);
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

    /// <summary>
    /// IC-E7.1 (E7-R02): where the context menu was asked for, in client coordinates; null when it was opened by the
    /// keyboard (Apps key, Shift+F10). Set before the menu opens.
    /// </summary>
    internal Point? ContextPoint { get; private set; }
    private bool contextRequested;

    /// <summary>The position of the last context menu request (null: keyboard or shown by the program), taken once.</summary>
    internal Point? TakeContextPoint()
    {
        var point = contextRequested ? ContextPoint : null;
        contextRequested = false; ContextPoint = null;
        return point;
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x007B) // WM_CONTEXTMENU: -1 for the keyboard, otherwise the screen position of the mouse
        {
            long position = m.LParam;
            contextRequested = true;
            ContextPoint = position == -1 ? null : PointToClient(new Point((short)(position & 0xFFFF), (short)((position >> 16) & 0xFFFF)));
        }
        base.WndProc(ref m);
        // WM_HSCROLL, WM_MOUSEHWHEEL: the list shifts its pixels; the fixed motif below the rows needs a full repaint.
        if ((m.Msg == 0x0114 || m.Msg == 0x020E) && backdrop.IsShown) Invalidate();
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
        int bottom = RowsBottom();
        if (bottom < area.Height)
        {
            graphics.FillRectangle(surface, 0, bottom, area.Width, area.Height - bottom);
            graphics.SetClip(new Rectangle(0, bottom, area.Width, area.Height - bottom));
            backdrop.Paint(graphics, this);
            graphics.ResetClip();
        }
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
        if (disposing) backdrop.Dispose();
        base.Dispose(disposing);
        if (disposing) { rowMetrics.Dispose(); headerFont?.Dispose(); }
    }
}
