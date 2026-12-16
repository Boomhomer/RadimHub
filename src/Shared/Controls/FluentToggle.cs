using System.ComponentModel;
using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace RadimHub.Controls;

/// <summary>
/// An on/off switch for binary settings (SET-01). It is a <see cref="CheckBox"/>, so <c>Checked</c>, <c>Click</c>,
/// keyboard (Space), mnemonic-free text and UI Automation (check button) behave as before; only the painting differs.
/// The text sits on the left and the switch is drawn at the right edge, so a stack of toggles aligns on one line.
/// SET-R14: the knob and the colors move in about 160 ms. <c>Checked</c> changes at once (the setting applies and saves
/// immediately); only the painting follows. The timer runs only during a move, and with animations turned off in
/// Windows the switch jumps as before.
/// </summary>
public sealed class FluentToggle : CheckBox, IAccentControl
{
    internal const int AnimationMilliseconds = 160;
    private bool _hot;
    // 0 = off, 1 = on: where the painting is; it follows Checked.
    private float _position;
    private float _from;
    private readonly Stopwatch _clock = new();
    private System.Windows.Forms.Timer? _timer;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color Accent { get; set; } = SystemColors.Highlight;

    /// <summary>Optional text shown after the switch, for example „Zapnuto“; empty by default.</summary>
    [DefaultValue(false)]
    public bool ShowState { get; set; }

    public FluentToggle()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw, true);
        MinimumSize = new(0, 30);
        UseMnemonic = false;
        AccessibleRole = AccessibleRole.CheckButton;
        Cursor = Cursors.Hand;
    }

    private Size Track => new(LogicalToDeviceUnits(40), LogicalToDeviceUnits(20));
    private int Gap => LogicalToDeviceUnits(12);
    private string StateText => ShowState ? Checked ? "Zapnuto" : "Vypnuto" : "";

    public override Size GetPreferredSize(Size proposedSize)
    {
        Size text = string.IsNullOrEmpty(Text) ? Size.Empty : TextRenderer.MeasureText(Text, Font);
        Size state = ShowState ? TextRenderer.MeasureText("Vypnuto", Font) : Size.Empty;
        int width = text.Width + (text.Width > 0 ? Gap : 0) + Track.Width + (ShowState ? Gap / 2 + state.Width : 0) + LogicalToDeviceUnits(4);
        return new(width, Math.Max(LogicalToDeviceUnits(30), Math.Max(text.Height, Track.Height) + LogicalToDeviceUnits(8)));
    }

    protected override void OnMouseEnter(EventArgs e) { _hot = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hot = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnCheckedChanged(EventArgs e)
    {
        float target = Checked ? 1 : 0;
        if (!IsHandleCreated || !Visible || !AnimationsEnabled) Settle(target);
        else
        {
            _from = _position;
            _clock.Restart();
            _timer ??= CreateTimer();
            _timer.Start();
        }
        Invalidate();
        base.OnCheckedChanged(e);
    }

    /// <summary>True while the knob is moving (tests and diagnostics).</summary>
    internal bool Animating => _timer?.Enabled == true;
    internal float Position => _position;

    private System.Windows.Forms.Timer CreateTimer()
    {
        var timer = new System.Windows.Forms.Timer { Interval = 15 };
        timer.Tick += (_, _) =>
        {
            float target = Checked ? 1 : 0, t = Math.Min(1f, _clock.ElapsedMilliseconds / (float)AnimationMilliseconds);
            float eased = 1 - (1 - t) * (1 - t) * (1 - t);
            _position = _from + (target - _from) * eased;
            // WinForms does not tell a child that its parent was hidden: a hidden toggle stops at the next tick.
            if (t >= 1 || !Visible) Settle(target);
            Invalidate();
        };
        return timer;
    }

    private void Settle(float target)
    {
        _timer?.Stop();
        _clock.Reset();
        _position = target;
    }

    protected override void OnCreateControl() { base.OnCreateControl(); Settle(Checked ? 1 : 0); }
    protected override void OnVisibleChanged(EventArgs e) { if (!Visible) Settle(Checked ? 1 : 0); base.OnVisibleChanged(e); }
    protected override void Dispose(bool disposing)
    {
        if (disposing) _timer?.Dispose();
        base.Dispose(disposing);
    }

    /// <summary>Windows „Zobrazit animace ve Windows“ (SPI_GETCLIENTAREAANIMATION); off means no motion.</summary>
    internal static bool AnimationsEnabled =>
        !SystemInformation.HighContrast && (!SystemParametersInfo(0x1042, 0, out int on, 0) || on != 0);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SystemParametersInfo(int action, int param, out int value, int ignore);
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        bool contrast = SystemInformation.HighContrast;
        Color back = contrast ? SystemColors.Window : BackColor;
        Color text = contrast ? Enabled ? SystemColors.WindowText : SystemColors.GrayText
            : Enabled ? ForeColor : FluentPaint.Blend(back, ForeColor, 55);
        Color accent = contrast ? SystemColors.Highlight : Accent;
        g.Clear(back);
        g.SmoothingMode = SmoothingMode.AntiAlias;

        Size track = Track;
        string state = StateText;
        int stateWidth = state.Length > 0 ? TextRenderer.MeasureText("Vypnuto", Font).Width : 0;
        int right = Width - LogicalToDeviceUnits(2) - (stateWidth > 0 ? stateWidth + Gap / 2 : 0);
        var bounds = new Rectangle(right - track.Width, (Height - track.Height) / 2, track.Width, track.Height);
        if (!string.IsNullOrEmpty(Text))
            TextRenderer.DrawText(g, Text, Font, new Rectangle(0, 0, Math.Max(1, bounds.Left - Gap), Height), text,
                TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        if (stateWidth > 0)
            TextRenderer.DrawText(g, state, Font, new Rectangle(bounds.Right + Gap / 2, 0, stateWidth, Height), text,
                TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

        float radius = track.Height / 2f;
        using var path = new GraphicsPath();
        path.AddArc(bounds.Left, bounds.Top, track.Height, track.Height, 90, 180);
        path.AddArc(bounds.Right - track.Height, bounds.Top, track.Height, track.Height, 270, 180);
        path.CloseFigure();
        var tokens = ControlTokens.On(back);
        // p moves from 0 (off) to 1 (on); with no animation it equals Checked.
        float p = _position;
        int percent = (int)Math.Round(p * 100);
        Color offEdge = !Enabled ? FluentPaint.Blend(tokens.Border, back, 30)
            : _hot ? FluentPaint.Blend(tokens.Border, accent, 60) : FluentPaint.Blend(tokens.Border, tokens.Muted, 45);
        Color onEdge = !Enabled ? FluentPaint.Blend(tokens.Border, back, 30) : accent;
        Color edge = FluentPaint.Blend(offEdge, onEdge, percent);
        if (p > 0)
        {
            Color on = Enabled ? _hot ? FluentPaint.Blend(accent, Color.White, 12) : accent : FluentPaint.Blend(back, tokens.Muted, 40);
            using var fill = new SolidBrush(FluentPaint.Blend(back, on, percent));
            g.FillPath(fill, path);
        }
        using (var pen = new Pen(edge, LogicalToDeviceUnits(1))) g.DrawPath(pen, path);
        float knob = track.Height - LogicalToDeviceUnits(10) + LogicalToDeviceUnits(2) * p;
        float cx = bounds.Left + radius + (bounds.Width - 2 * radius) * p;
        Color offKnob = Enabled ? FluentPaint.Blend(tokens.Muted, text, 30) : tokens.Border;
        Color onKnob = accent.GetBrightness() > .6f ? Color.Black : Color.White;
        Color knobColor = FluentPaint.Blend(offKnob, onKnob, percent);
        using (var brush = new SolidBrush(knobColor))
            g.FillEllipse(brush, cx - knob / 2, bounds.Top + (track.Height - knob) / 2f, knob, knob);
        if (Focused && ShowFocusCues && Enabled)
        {
            var ring = Rectangle.Inflate(bounds, LogicalToDeviceUnits(3), LogicalToDeviceUnits(3));
            using var focus = new GraphicsPath();
            focus.AddArc(ring.Left, ring.Top, ring.Height, ring.Height, 90, 180);
            focus.AddArc(ring.Right - ring.Height, ring.Top, ring.Height, ring.Height, 270, 180);
            focus.CloseFigure();
            using var pen = new Pen(accent, LogicalToDeviceUnits(2));
            g.DrawPath(pen, focus);
        }
    }
}
