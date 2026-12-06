using System.ComponentModel;
using System.Drawing.Text;
using System.Globalization;
using Microsoft.Win32;
using RadimHub.Modules.Kalendar.Data;

namespace RadimHub.Shell.UI;

/// <summary>
/// Text of the home clock for one local minute (RH-066 RN-03): 24-hour time, the Czech date and the ISO 8601 week with
/// the name day. Name days and ISO weeks come from the Calendar data assembly (pure static tables, no module context).
/// </summary>
internal readonly record struct ClockFace(string Time, string Date, string Detail)
{
    private static readonly CultureInfo Czech = CultureInfo.GetCultureInfo("cs-CZ");

    public static ClockFace For(DateTime local)
    {
        var day = DateOnly.FromDateTime(local);
        string weekday = Czech.DateTimeFormat.GetDayName(local.DayOfWeek);
        string date = $"{char.ToUpper(weekday[0], Czech)}{weekday[1..]}, {day.Day}. " +
            $"{Czech.DateTimeFormat.MonthGenitiveNames[day.Month - 1]} {day.Year}";
        string week = $"{IsoWeek.Of(day).Week}. týden";
        IReadOnlyList<string> names = CzechNameDays.Names(day);
        string detail = names.Count switch
        {
            0 => week,
            1 => $"{week} · Svátek má {names[0]}",
            _ => $"{week} · Svátek mají {CzechNameDays.Join(names)}",
        };
        return new(local.ToString("HH:mm", CultureInfo.InvariantCulture), date, detail);
    }

    public string Spoken => $"{Time}, {Date}, {Detail.Replace(" · ", ", ")}";
}

/// <summary>
/// Large home clock (RH-066 RN-03). It reads the local time from a <see cref="TimeProvider"/>, runs a WinForms timer
/// only while it is visible in a window that is not minimized, and wakes once per minute at the minute boundary.
/// A system time or time zone change and a resume from sleep refresh it at once. The control repaints only when the
/// shown text changes; it takes no focus and starts no TaskService work.
/// </summary>
public sealed class HubClock : Control
{
    /// <summary>Logical pixel sizes at the most compact layout; the home enlarges them up to 100, 20 and 16 (RN-03.1).</summary>
    internal const float MinTimeSize = 64, MinDateSize = 15, MinDetailSize = 13;
    internal float TimeSize { get; private set; } = MinTimeSize;
    internal float DateSize { get; private set; } = MinDateSize;
    internal float DetailSize { get; private set; } = MinDetailSize;
    /// <summary>Raised when a new day changes the width the date or detail line needs (RN-03 review P3-01).</summary>
    internal event EventHandler? ContentWidthChanged;
    private const int LineGap = 2;
    private readonly TimeProvider _time;
    private readonly System.Windows.Forms.Timer _timer = new();
    private readonly Font?[] _fonts = new Font?[3];
    private ShellPalette _palette = ShellPalette.For(Contracts.HubTheme.Dark);
    private Form? _form;
    private bool _subscribed;

    public HubClock() : this(TimeProvider.System) { }
    internal HubClock(TimeProvider time)
    {
        _time = time;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        SetStyle(ControlStyles.Selectable, false);
        TabStop = false; Name = "HomeClock";
        AccessibleRole = AccessibleRole.StaticText;
        _timer.Tick += (_, _) => UpdateFace(schedule: true);
        Face = ClockFace.For(_time.GetLocalNow().DateTime);
        UpdateAccessibility();
    }

    /// <summary>The text currently shown.</summary>
    internal ClockFace Face { get; private set; }
    /// <summary>True while the minute timer runs (visible, not minimized, handle created).</summary>
    internal bool Running => _timer.Enabled;
    /// <summary>Interval of the scheduled wake-up in milliseconds.</summary>
    internal int Interval => _timer.Interval;
    /// <summary>How many times the shown text changed; a refresh within the same minute does not count.</summary>
    internal int Changes { get; private set; }
    /// <summary>True when the system event handlers are attached.</summary>
    internal bool Subscribed => _subscribed;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public ShellPalette Palette { get => _palette; set { _palette = value; Invalidate(); } }

    /// <summary>Right-aligned next to the intro, left-aligned when the home stacks it below the intro.</summary>
    [DefaultValue(StringAlignment.Far)]
    public StringAlignment Alignment { get; set { if (field == value) return; field = value; Invalidate(); } } = StringAlignment.Far;

    private float DpiScale => ScaleOverride ?? DeviceDpi / 96f;
    /// <summary>Test hook: measures and paints as at the given scale instead of the monitor DPI.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal float? ScaleOverride { get; set { field = value; ReleaseFonts(); Invalidate(); } }
    private Font TimeFont => _fonts[0] ??= new Font("Segoe UI Light", TimeSize * DpiScale, FontStyle.Regular, GraphicsUnit.Pixel);
    private Font DateFont => _fonts[1] ??= new Font("Segoe UI", DateSize * DpiScale, FontStyle.Regular, GraphicsUnit.Pixel);
    private Font DetailFont => _fonts[2] ??= new Font("Segoe UI", DetailSize * DpiScale, FontStyle.Regular, GraphicsUnit.Pixel);

    /// <summary>Height of the three lines at the current DPI; independent of the shown text, so nothing shifts.</summary>
    internal int ContentHeight => TimeHeight + LineGap + DateFont.Height + LineGap + DetailFont.Height;
    // Light digits carry a generous internal leading; trim it so the time sits close to the date.
    private int TimeHeight => (int)Math.Ceiling(TimeFont.Height * .86f);

    /// <summary>Width that fits any time, a long date and detail line and the shown lines at the current DPI.</summary>
    internal int ContentWidth
    {
        get
        {
            var key = (DpiScale, TimeSize, Face.Date, Face.Detail);
            if (_width is { } cached && cached.Key == key) return cached.Width;
            // Segoe UI digits are tabular: "00:00" is as wide as any other time.
            int width = new[]
            {
                Measure("00:00", TimeFont), Measure("Čtvrtek, 28. listopadu 2026", DateFont),
                Measure("53. týden · Svátek má Bohumila", DetailFont), Measure(Face.Date, DateFont), Measure(Face.Detail, DetailFont),
            }.Max();
            _width = (key, width);
            return width;
        }
    }
    private ((float, float, string, string) Key, int Width)? _width;

    /// <summary>Sets the logical type sizes (the home's adaptive tier); a change releases the fonts and repaints.</summary>
    internal void SetSizes(float time, float date, float detail)
    {
        if (time == TimeSize && date == DateSize && detail == DetailSize) return;
        TimeSize = time; DateSize = date; DetailSize = detail;
        ReleaseFonts();
        Invalidate();
    }
    private static int Measure(string text, Font font) => TextRenderer.MeasureText(text, font, Size.Empty, Flags).Width;

    private const TextFormatFlags Flags = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;

    /// <summary>Reads the time, repaints only on a change and, when asked, schedules the next minute boundary.</summary>
    internal void UpdateFace(bool schedule)
    {
        DateTimeOffset now = _time.GetLocalNow();
        ClockFace face = ClockFace.For(now.DateTime);
        if (face != Face)
        {
            // Only a new day can change the date or detail line; an ordinary minute measures and lays out nothing.
            bool lines = face.Date != Face.Date || face.Detail != Face.Detail;
            int before = lines ? ContentWidth : 0;
            Face = face; Changes++;
            UpdateAccessibility();
            Invalidate();
            if (lines && ContentWidth != before) ContentWidthChanged?.Invoke(this, EventArgs.Empty);
        }
        if (schedule && ShouldRun) Schedule(now);
    }

    private void Schedule(DateTimeOffset now)
    {
        // Wake just after the next minute boundary; a slightly early tick only reschedules the remainder.
        long ticksIntoMinute = now.Ticks % TimeSpan.TicksPerMinute;
        int delay = (int)Math.Ceiling((TimeSpan.TicksPerMinute - ticksIntoMinute) / (double)TimeSpan.TicksPerMillisecond) + 50;
        _timer.Stop();
        _timer.Interval = Math.Clamp(delay, 50, 60_050);
        _timer.Start();
    }

    private bool ShouldRun => IsHandleCreated && !IsDisposed && Visible && _form is { WindowState: not FormWindowState.Minimized };

    /// <summary>Starts or stops the timer for the current visibility; a start refreshes at once.</summary>
    internal void UpdateRunning()
    {
        if (ShouldRun)
        {
            if (!_timer.Enabled) UpdateFace(schedule: true);
        }
        else _timer.Stop();
    }

    private void UpdateAccessibility()
    {
        AccessibleName = "Aktuální čas " + Face.Spoken;
        Text = Face.Time;
    }

    protected override void OnVisibleChanged(EventArgs e) { base.OnVisibleChanged(e); UpdateRunning(); }

    protected override void OnParentChanged(EventArgs e) { base.OnParentChanged(e); AttachForm(); }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        AttachForm();
        if (!_subscribed)
        {
            SystemEvents.TimeChanged += OnSystemTimeChanged;
            SystemEvents.PowerModeChanged += OnPowerModeChanged;
            _subscribed = true;
        }
        UpdateRunning();
    }

    protected override void OnHandleDestroyed(EventArgs e)
    {
        _timer.Stop();
        Unsubscribe();
        base.OnHandleDestroyed(e);
    }

    private void AttachForm()
    {
        Form? form = FindForm();
        if (form == _form) return;
        if (_form is not null) _form.Resize -= OnFormResize;
        _form = form;
        if (_form is not null) _form.Resize += OnFormResize;
        UpdateRunning();
    }

    // WindowState changes (minimize, restore) raise Resize.
    private void OnFormResize(object? sender, EventArgs e) => UpdateRunning();

    private void OnSystemTimeChanged(object? sender, EventArgs e) => OnUi(() =>
    {
        // A time zone change also raises WM_TIMECHANGE; the cached local zone must be read again.
        TimeZoneInfo.ClearCachedData();
        SystemChanged();
    });

    private void OnPowerModeChanged(object? sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Resume) OnUi(SystemChanged);
    }

    /// <summary>Handles a system time, time zone or resume change: refresh and reschedule if running.</summary>
    internal void SystemChanged()
    {
        if (ShouldRun) UpdateFace(schedule: true);
    }

    private void OnUi(Action action)
    {
        // SystemEvents normally post to the subscribing UI thread; marshal defensively otherwise.
        if (IsDisposed || !IsHandleCreated) return;
        if (InvokeRequired)
        {
            try { BeginInvoke(action); } catch (InvalidOperationException) { }
        }
        else action();
    }

    private void Unsubscribe()
    {
        if (!_subscribed) return;
        SystemEvents.TimeChanged -= OnSystemTimeChanged;
        SystemEvents.PowerModeChanged -= OnPowerModeChanged;
        _subscribed = false;
    }

    protected override void OnDpiChangedAfterParent(EventArgs e)
    {
        base.OnDpiChangedAfterParent(e);
        ReleaseFonts();
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        bool contrast = SystemInformation.HighContrast;
        Color back = contrast ? SystemColors.Window : BackColor;
        g.Clear(back);
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        Color strong = contrast ? SystemColors.WindowText : Palette.Text;
        Color muted = contrast ? SystemColors.WindowText : Palette.Muted;
        TextFormatFlags align = Alignment switch
        {
            StringAlignment.Far => TextFormatFlags.Right,
            StringAlignment.Center => TextFormatFlags.HorizontalCenter,
            _ => TextFormatFlags.Left,
        };
        int y = 0, w = ClientSize.Width;
        // The light face's ascent leaves empty space above the digits; start the box slightly higher.
        int lift = TimeFont.Height - TimeHeight;
        TextRenderer.DrawText(g, Face.Time, TimeFont, new Rectangle(0, y - lift / 2, w, TimeFont.Height), strong, back,
            Flags | align | TextFormatFlags.Top);
        y += TimeHeight + LineGap;
        TextRenderer.DrawText(g, Face.Date, DateFont, new Rectangle(0, y, w, DateFont.Height), strong, back,
            Flags | align | TextFormatFlags.EndEllipsis);
        y += DateFont.Height + LineGap;
        TextRenderer.DrawText(g, Face.Detail, DetailFont, new Rectangle(0, y, w, DetailFont.Height), muted, back,
            Flags | align | TextFormatFlags.EndEllipsis);
    }

    private void ReleaseFonts()
    {
        _width = null;
        for (int i = 0; i < _fonts.Length; i++) { _fonts[i]?.Dispose(); _fonts[i] = null; }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _timer.Stop();
            _timer.Dispose();
            Unsubscribe();
            if (_form is not null) { _form.Resize -= OnFormResize; _form = null; }
            ReleaseFonts();
        }
        base.Dispose(disposing);
    }
}
