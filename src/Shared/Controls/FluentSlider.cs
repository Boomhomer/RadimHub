using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Drawing.Drawing2D;
namespace RadimHub.Controls;

// NM_CUSTOMDRAW supplies native geometry, including the thumb hit area.
// Windows still handles drag, keyboard, ticks and accessibility.
public sealed class FluentSlider : TrackBar, IAccentControl
{
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color Accent { get; set; } = SystemColors.Highlight;
    [StructLayout(LayoutKind.Sequential)]
    private struct Header { public nint Window; public nuint Id; public int Code; }
    [StructLayout(LayoutKind.Sequential)]
    private struct DrawInfo
    {
        public Header Header; public uint Stage; public nint Dc;
        public int Left, Top, Right, Bottom; public nuint Part;
    }
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x204E && m.LParam != 0 && Orientation == Orientation.Horizontal && !SystemInformation.HighContrast)
        {
            if (Marshal.PtrToStructure<Header>(m.LParam).Code == -12)
            {
                var d = Marshal.PtrToStructure<DrawInfo>(m.LParam);
                if (d.Stage == 1) { m.Result = 0x20; return; }
                if (d.Stage == 0x10001 && d.Part is 1 or 2)
                {
                    using var g = Graphics.FromHdc(d.Dc);
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    int cy = (d.Top + d.Bottom) / 2;
                    if (d.Part == 1)
                    {
                        using var track = new Pen(FluentPaint.Blend(BackColor, ForeColor, 42), LogicalToDeviceUnits(3));
                        g.DrawLine(track, d.Left, cy, d.Right, cy);
                    }
                    else
                    {
                        int size = Math.Min(d.Right - d.Left, LogicalToDeviceUnits(16));
                        using var thumb = new SolidBrush(Enabled ? Accent : SystemColors.GrayText);
                        g.FillEllipse(thumb, (d.Left + d.Right - size) / 2, cy - size / 2, size, size);
                    }
                    m.Result = 4; return;
                }
            }
        }
        base.WndProc(ref m);
    }
}
