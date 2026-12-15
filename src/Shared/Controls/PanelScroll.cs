namespace RadimHub.Controls;

/// <summary>
/// RH-080: independent vertical scrolling of a side panel without a global hook. The panel scrolls on its own
/// (AutoScroll, a scroll bar only when its content is taller), and <see cref="Attach"/> adds two local rules:
/// <list type="bullet">
/// <item>The mouse wheel over a value control of the panel (combo box, slider, numeric box) that does not have the focus
/// scrolls the panel instead of changing the value; a focused control keeps its own wheel behavior. Other children
/// already pass the wheel to their parent, so the panel under the pointer scrolls.</item>
/// <item>The scroll position survives hiding and showing the panel (switching tabs, modules or layouts).</item>
/// </list>
/// Headers and footers stay fixed when they are outside the attached panel (as in <see cref="ModuleSidebar"/>).
/// </summary>
public static class PanelScroll
{
    private sealed class State { public Point Position; }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<ScrollableControl, State> Attached = new();
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Control, object> Watched = new();

    /// <summary>True when <see cref="Attach"/> was called for the panel.</summary>
    public static bool IsAttached(ScrollableControl panel) => Attached.TryGetValue(panel, out _);

    /// <summary>Makes the panel scroll on its own; calling it again for the same panel does nothing.</summary>
    public static void Attach(ScrollableControl panel)
    {
        ArgumentNullException.ThrowIfNull(panel);
        if (Attached.TryGetValue(panel, out _)) return;
        var state = new State();
        Attached.Add(panel, state);
        panel.AutoScroll = true;
        foreach (Control child in panel.Controls) Watch(panel, child);
        panel.ControlAdded += (_, e) => { if (e.Control is { } child) Watch(panel, child); };
        panel.VisibleChanged += (_, _) =>
        {
            // Hidden (also with its tab, module or layout): remember the offset; shown again: return to it after layout.
            if (!panel.Visible) { state.Position = Offset(panel); return; }
            Point position = state.Position;
            if (position == Point.Empty || !panel.IsHandleCreated) return;
            panel.BeginInvoke(() =>
            {
                if (!panel.IsDisposed && panel.Visible && Offset(panel) != position) panel.AutoScrollPosition = position;
            });
        };
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<ScrollableControl, System.Runtime.CompilerServices.StrongBox<bool>> Themes = new();

    [System.Runtime.InteropServices.DllImport("uxtheme.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern int SetWindowTheme(nint hwnd, string? app, string? id);

    /// <summary>Gives the panel's own scroll bars the dark or light system style (high contrast keeps the system one).</summary>
    public static void ApplyTheme(ScrollableControl panel, bool dark)
    {
        ArgumentNullException.ThrowIfNull(panel);
        if (!Themes.TryGetValue(panel, out var theme))
        {
            theme = new(dark);
            Themes.Add(panel, theme);
            panel.HandleCreated += (_, _) => Style(panel, theme.Value);
        }
        theme.Value = dark;
        if (panel.IsHandleCreated) Style(panel, dark);
    }

    private static void Style(ScrollableControl panel, bool dark) =>
        SetWindowTheme(panel.Handle, SystemInformation.HighContrast ? null : dark ? "DarkMode_Explorer" : "Explorer", null);

    /// <summary>Scrolls the panel by one wheel step in the same way as the system wheel over its free area.</summary>
    public static void Wheel(ScrollableControl panel, int delta)
    {
        if (!panel.VerticalScroll.Visible) return;
        int step = SystemInformation.MouseWheelScrollLines > 0
            ? SystemInformation.MouseWheelScrollLines * panel.LogicalToDeviceUnits(16) : panel.ClientSize.Height;
        int max = Math.Max(0, panel.DisplayRectangle.Height - panel.ClientSize.Height);
        int y = Math.Clamp(-panel.AutoScrollPosition.Y - delta / 120 * step, 0, max);
        panel.AutoScrollPosition = new Point(-panel.AutoScrollPosition.X, y);
    }

    private static Point Offset(ScrollableControl panel) => new(-panel.AutoScrollPosition.X, -panel.AutoScrollPosition.Y);

    private static void Watch(ScrollableControl panel, Control control)
    {
        // A nested scrolling list keeps its own wheel; its children belong to it.
        if (control is ScrollableControl { AutoScroll: true } || control is ListBox || control is TextBoxBase { Multiline: true }) return;
        if (Watched.TryGetValue(control, out _)) return;
        Watched.Add(control, panel);
        if (control is ComboBox or TrackBar or NumericUpDown or DateTimePicker)
            control.MouseWheel += (_, e) =>
            {
                if (control.Focused || control is ComboBox { DroppedDown: true }) return;
                if (e is HandledMouseEventArgs handled) handled.Handled = true;
                Wheel(panel, e.Delta);
            };
        foreach (Control child in control.Controls) Watch(panel, child);
        control.ControlAdded += (_, e) => { if (e.Control is { } child) Watch(panel, child); };
    }
}
