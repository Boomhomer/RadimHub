using System.ComponentModel;
using System.Drawing.Drawing2D;

namespace RadimHub.Controls;

// The native range supplies keyboard and accessibility semantics. Pointer input
// and painting share the same endpoints, including the space for the focus halo.
public sealed class FluentSlider : TrackBar, IAccentControl
{
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color Accent { get; set; } = SystemColors.Highlight;
    private bool dragging, hot;
    private double grabOffset;
    public FluentSlider()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        AutoSize = false;
        Height = 38;
    }
    private bool Vertical => Orientation == Orientation.Vertical;
    private bool Reverse => Vertical || RightToLeft == RightToLeft.Yes;
    private int Length => Vertical ? Height : Width;
    private int Cross => Vertical ? Width : Height;
    private int Radius => Math.Max(1, Math.Min(LogicalToDeviceUnits(12), (Cross - LogicalToDeviceUnits(6)) / 2));
    private int Start => Math.Min(Length / 2, Radius + LogicalToDeviceUnits(4));
    private int Span => Math.Max(1, Length - 2 * Start);
    private PointF PointAt(float along) => Vertical ? new(Cross / 2f, along) : new(along, Cross / 2f);
    private double ThumbPosition
    {
        get
        {
            double t = Maximum == Minimum ? 0 : (Value - (double)Minimum) / (Maximum - (double)Minimum);
            return Start + (Reverse ? 1 - t : t) * Span;
        }
    }
    private void SetFromPointer(double along)
    {
        double t = Math.Clamp((along - Start) / (double)Span, 0, 1);
        int next = (int)Math.Round(Minimum + (Reverse ? 1 - t : t) * ((double)Maximum - Minimum));
        if (Value == next) return;
        Value = next;
        OnScroll(EventArgs.Empty);
    }
    protected override void OnMouseEnter(EventArgs e) { hot = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hot = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseCaptureChanged(EventArgs e) { if (!Capture) dragging = false; Invalidate(); base.OnMouseCaptureChanged(e); }
    protected override void OnValueChanged(EventArgs e) { Invalidate(); base.OnValueChanged(e); }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    protected override void WndProc(ref Message m)
    {
        const int down = 0x201, move = 0x200, up = 0x202;
        if (Enabled && (m.Msg == down || dragging && (m.Msg == move || m.Msg == up)))
        {
            int packed = unchecked((int)m.LParam);
            int x = (short)packed, y = (short)(packed >> 16);
            var args = new MouseEventArgs(MouseButtons.Left, m.Msg == move ? 0 : 1, x, y, 0);
            int along = Vertical ? y : x;
            if (m.Msg == down)
            {
                double offset = along - ThumbPosition;
                grabOffset = Math.Abs(offset) <= Radius ? offset : 0;
                Focus(); Capture = true; dragging = true; OnMouseDown(args);
            }
            SetFromPointer(along - grabOffset);
            if (m.Msg == move) OnMouseMove(args);
            if (m.Msg == up) { dragging = false; Capture = false; OnMouseUp(args); }
            Invalidate();
            return;
        }
        base.WndProc(ref m);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        PointF center = PointAt((float)ThumbPosition);
        Color accent = SystemInformation.HighContrast ? SystemColors.Highlight : Accent;
        Color railInk = BackColor.GetBrightness() < .5f ? Color.White : Color.Black;
        Color active = Enabled ? accent : FluentPaint.Blend(BackColor, railInk, 56);
        using var rail = new Pen(FluentPaint.Blend(BackColor, railInk, Enabled ? 34 : 22), LogicalToDeviceUnits(6))
        { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawLine(rail, PointAt(Start), PointAt(Start + Span));
        rail.Color = active;
        g.DrawLine(rail, PointAt(Reverse ? Start + Span : Start), center);
        void Disc(float radius, Color color)
        {
            using var brush = new SolidBrush(color);
            g.FillEllipse(brush, center.X - radius, center.Y - radius, radius * 2, radius * 2);
        }
        if (Focused || hot) Disc(Radius + LogicalToDeviceUnits(3), Focused ? active : FluentPaint.Blend(BackColor, active, 40));
        Disc(Radius, Enabled ? Color.White : ControlTokens.On(BackColor).Muted);
        float inner = Math.Max(1, Radius - LogicalToDeviceUnits(2));
        var thumb = new RectangleF(center.X - inner, center.Y - inner, 2 * inner, 2 * inner);
        using var enamel = new LinearGradientBrush(thumb, FluentPaint.Blend(active, Color.White, hot ? 42 : 28),
            FluentPaint.Blend(active, Color.Black, dragging ? 25 : 8), 90f);
        g.FillEllipse(enamel, thumb);
    }
}
