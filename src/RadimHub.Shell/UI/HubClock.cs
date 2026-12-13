using System.ComponentModel;
using System.Drawing.Text;
using System.Globalization;
using Microsoft.Win32;
using RadimHub.Core;
using RadimHub.Modules.Kalendar.Data;

namespace RadimHub.Shell.UI;

/// <summary>
/// Text of the home clock for one local minute (RH-066 RN-03): 24-hour time, the Czech date and the ISO 8601 week with
/// the name day, and since RN-03.1 the name of a public holiday on its own line (empty on other days). Name days, ISO
/// weeks and holidays come from the Calendar data assembly (pure static tables, no module context).
/// </summary>
internal readonly record struct ClockFace(string Time, string Date, string Detail, string Holiday = "")
{
    private static readonly CultureInfo Czech = CultureInfo.GetCultureInfo("cs-CZ");

    public static ClockFace For(DateTime local, HomeAppearance? options = null)
    {
        options ??= new();
        var day = DateOnly.FromDateTime(local);
        string weekday = Czech.DateTimeFormat.GetDayName(local.DayOfWeek);
        string date = $"{char.ToUpper(weekday[0], Czech)}{weekday[1..]}, {day.Day}. " +
            $"{Czech.DateTimeFormat.MonthGenitiveNames[day.Month - 1]} {day.Year}";
        var details = new List<string>();
        if (options.Week) details.Add($"{IsoWeek.Of(day).Week}. týden");
        if (options.NameDays)
        {
            var names = CzechNameDays.Names(day);
            if (names.Count == 1) details.Add($"Svátek má {names[0]}");
            if (names.Count > 1) details.Add($"Svátek mají {CzechNameDays.Join(names)}");
        }
        string format = (options.TwelveHour ? "hh:mm" : "HH:mm") + (options.Seconds ? ":ss" : "") +
            (options.TwelveHour ? " tt" : "");
        return new(local.ToString(format, CultureInfo.InvariantCulture), date, string.Join(" · ", details),
            options.Holidays ? CzechCalendar.HolidayName(day) ?? "" : "");
    }

    public string Spoken => $"{Time}, {Date}, {Detail.Replace(" · ", ", ")}" + (Holiday.Length > 0 ? ", " + Holiday : "");
}

/// <summary>
/// Large home clock (RH-066 RN-03). It reads the local time from a <see cref="TimeProvider"/>, runs a WinForms timer
/// only while it is visible in a window that is not minimized, and wakes once per minute at the minute boundary.
/// A system time or time zone change and a resume from sleep refresh it at once. The control repaints only when the
/// shown text changes; it takes no focus and starts no TaskService work. Since RN-03.1 it sits in the bottom right
/// corner of every home layout and shows a public holiday on its own line, wrapped within the clock's width.
/// </summary>
public sealed class HubClock : Control
{
    /// <summary>
    /// Logical pixel sizes at the smallest tier; the home enlarges them up to 110, 24 and 18 (RN-03.1).
    /// </summary>
    internal const float MinTimeSize = 80, MinDateSize = 18, MinDetailSize = 14, MaxTimeSize = 110;
    internal float TimeSize { get; private set; } = MinTimeSize;
    internal float DateSize { get; private set; } = MinDateSize;
    internal float DetailSize { get; private set; } = MinDetailSize;
    /// <summary>
    /// Raised when a new day changes the size the date, detail or holiday lines need (RN-03 review P3-01); an ordinary
    /// minute never raises it.
    /// </summary>
    internal event EventHandler? ContentSizeChanged;
    /// <summary>Raised when the shown date changes (midnight, a time change or a resume); the home overview reads again.</summary>
    internal event EventHandler? DayChanged;
    private const int LineGap = 2;
    private readonly TimeProvider _time;
    private readonly System.Windows.Forms.Timer _timer = new();
    private readonly Font?[] _fonts = new Font?[3];
    private ShellPalette _palette = ShellPalette.For(Contracts.HubTheme.Dark);
    private Form? _form;
    private bool _subscribed;
    private HomeAppearance _options = new();

    internal void Configure(HomeAppearance options, float maxWidth)
    {
        _maxWidth = Math.Max(240, maxWidth);
        if (_options == options) return;
        _timer.Stop();
        _options = options;
        _width = null;
        Face = ClockFace.For(_time.GetLocalNow().DateTime, options);
        UpdateAccessibility();
        if (ShouldRun) Schedule(_time.GetLocalNow());
        Invalidate();
    }

    private float _maxWidth = float.MaxValue;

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

    /// <summary>Height of the lines at <see cref="ContentWidth"/>; a holiday adds its wrapped line(s).</summary>
    internal int ContentHeight => HeightFor(ContentWidth);
    // Light digits carry a generous internal leading; trim it so the time sits close to the date.
    private int TimeHeight => (int)Math.Ceiling(TimeFont.Height * .86f);
    private int HolidayGap => (int)Math.Round(6 * DpiScale);

    /// <summary>Height of all lines when the clock is <paramref name="width"/> px wide (the holiday wraps within it).</summary>
    internal int HeightFor(int width)
    {
        int height = TimeHeight + LineGap + DateFont.Height + (Face.Detail.Length == 0 ? 0 : LineGap + DetailFont.Height);
        if (Face.Holiday.Length == 0) return height;
        return height + HolidayGap + TextRenderer.MeasureText(Face.Holiday, DetailFont, new Size(Math.Max(1, width), 0),
            TextFormatFlags.NoPadding | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height;
    }

    /// <summary>
    /// Width that fits any time, a long date and detail line and the shown lines at the current DPI. A holiday does not
    /// widen the clock; its name wraps within this width.
    /// </summary>
    internal int ContentWidth
    {
        get
        {
            var key = (DpiScale, TimeSize, DateSize, Face.Date, Face.Detail);
            if (_width is { } cached && cached.Key == key) return cached.Width;
            // Segoe UI digits are tabular: "00:00" is as wide as any other time.
            int width = new[]
            {
                Measure("00:00" + (_options.Seconds ? ":00" : "") + (_options.TwelveHour ? " AM" : ""), TimeFont), Measure("Čtvrtek, 28. listopadu 2026", DateFont),
                Measure("53. týden · Svátek má Bohumila", DetailFont), Measure(Face.Date, DateFont), Measure(Face.Detail, DetailFont),
            }.Max();
            _width = (key, width);
            return width;
        }
    }
    private ((float, float, float, string, string) Key, int Width)? _width;

    /// <summary>Sets the logical type sizes (the home's adaptive tier); a change releases the fonts and repaints.</summary>
    internal void SetSizes(float time, float date, float detail)
    {
        time *= _options.ClockSize switch { HomeTextSize.Small => .72f, HomeTextSize.Large => 1.2f, _ => 1 };
        date *= _options.DateSize switch { HomeTextSize.Small => .85f, HomeTextSize.Large => 1.2f, _ => 1 };
        time = Math.Min(time, _maxWidth / (2.6f + (_options.Seconds ? 1.4f : 0) + (_options.TwelveHour ? 2 : 0)));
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
        ClockFace face = ClockFace.For(now.DateTime, _options);
        if (face != Face)
        {
            // Only a new day can change the date, detail or holiday line; an ordinary minute measures and lays out nothing.
            bool lines = face.Date != Face.Date || face.Detail != Face.Detail || face.Holiday != Face.Holiday;
            Size before = lines ? new(ContentWidth, ContentHeight) : Size.Empty;
            Face = face; Changes++;
            UpdateAccessibility();
            Invalidate();
            if (lines && new Size(ContentWidth, ContentHeight) != before) ContentSizeChanged?.Invoke(this, EventArgs.Empty);
            if (lines) DayChanged?.Invoke(this, EventArgs.Empty);
        }
        if (schedule && ShouldRun) Schedule(now);
    }

    private void Schedule(DateTimeOffset now)
    {
        // Wake just after the next minute boundary; a slightly early tick only reschedules the remainder.
        long period = _options.Seconds ? TimeSpan.TicksPerSecond : TimeSpan.TicksPerMinute;
        long ticksIntoMinute = now.Ticks % period;
        int delay = (int)Math.Ceiling((period - ticksIntoMinute) / (double)TimeSpan.TicksPerMillisecond) + 50;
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
        if (Face.Detail.Length > 0) TextRenderer.DrawText(g, Face.Detail, DetailFont, new Rectangle(0, y, w, DetailFont.Height), muted, back,
            Flags | align | TextFormatFlags.EndEllipsis);
        if (Face.Holiday.Length == 0) return;
        // The holiday keeps the name day line and gets its own line(s) in a quiet accent.
        y += (Face.Detail.Length > 0 ? DetailFont.Height : 0) + HolidayGap;
        Color holiday = contrast ? SystemColors.WindowText : Palette.AccentLight;
        TextRenderer.DrawText(g, Face.Holiday, DetailFont, new Rectangle(0, y, w, Math.Max(0, ClientSize.Height - y)), holiday, back,
            TextFormatFlags.NoPadding | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | align);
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
