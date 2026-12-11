using System.Drawing.Imaging;
using System.Reflection;
using RadimHub.Controls;

/// <summary>
/// RH-077 CAL-S2: sdílený <see cref="RatioSplitContainer"/> v RadimHub.Controls. Poměr jako preference, minima,
/// přepočet bez přepsání preference, klávesnice, myš, přístupnost a vykreslení v obou motivech. Bez dat.
/// </summary>
internal static class RatioSplitContainerTests
{
    public static void Register(Action<string, Action> run, string? screenshots)
    {
        run("RatioSplit: default ratio, splitter width and panel bounds", Bounds);
        run("RatioSplit: minima limit the width but never rewrite the preference", MinimaKeepPreference);
        run("RatioSplit: narrow width reports !Fits and splits by the minima", Narrow);
        run("RatioSplit: keyboard steps, Shift, Home and End commit once per change", Keyboard);
        run("RatioSplit: mouse drag commits on release only, Esc restores the ratio", Mouse);
        run("RatioSplit: double-click restores the default ratio", DoubleClick);
        run("RatioSplit: single-panel modes hide the splitter and keep the ratio", SinglePanel);
        run("RatioSplit: accessibility role, name, value and focus", Accessibility);
        run("RatioSplit: logical minima and splitter scale with the device DPI", DpiScaling);
        if (screenshots is not null) run("RatioSplit: screenshots in both themes", () => Screenshots(screenshots));
    }

    private static void Check(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }

    private sealed class Host : IDisposable
    {
        public readonly Form Form;
        public readonly RatioSplitContainer Split;
        public int Commits;

        public Host(int width = 1007, int height = 400, double ratio = .35, int first = 300, int second = 420)
        {
            Split = new RatioSplitContainer { Dock = DockStyle.Fill, FirstMinimum = first, SecondMinimum = second, SplitterSize = 7,
                DefaultRatio = .35, MinimumRatio = .2, MaximumRatio = .8, Ratio = ratio, SplitterName = "Dělič týdne a dne" };
            Split.RatioCommitted += (_, _) => Commits++;
            Form = new Form { StartPosition = FormStartPosition.Manual, Location = new Point(60, 60), FormBorderStyle = FormBorderStyle.None,
                ClientSize = new Size(width, height), AutoScaleMode = AutoScaleMode.None, ShowInTaskbar = false };
            Form.Controls.Add(Split);
            Form.Show();
            Pump();
        }

        public int Scale(int logical) => Split.LogicalToDeviceUnits(logical);

        public void Dispose() => Form.Dispose();
    }

    private static void Pump()
    {
        for (int i = 0; i < 4; i++) Application.DoEvents();
    }

    private static void Invoke(Control control, string method, EventArgs args) =>
        typeof(Control).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic, [args.GetType()])!.Invoke(control, [args]);

    private static void Key(Control control, Keys key) => Invoke(control, "OnKeyDown", new KeyEventArgs(key));

    private static void Bounds()
    {
        using var host = new Host();
        int splitter = host.Scale(7), available = host.Form.ClientSize.Width - splitter;
        Check(host.Split.Available == available && host.Split.Fits, "Available width");
        Check(host.Split.First.Width == (int)Math.Round(available * .35, MidpointRounding.AwayFromZero), "First width " + host.Split.First.Width);
        Check(host.Split.Splitter.Left == host.Split.First.Right && host.Split.Splitter.Width == splitter, "Splitter bounds");
        Check(host.Split.Second.Left == host.Split.Splitter.Right && host.Split.Second.Right == host.Form.ClientSize.Width, "Second bounds");
        Check(host.Commits == 0, "Layout must not commit");
    }

    private static void MinimaKeepPreference()
    {
        using var host = new Host(ratio: .2);
        Check(host.Split.First.Width == host.Scale(300) && host.Split.Ratio == .2, "Minimum must limit width, not preference");
        host.Form.ClientSize = new Size(2007, 400);
        Pump();
        Check(host.Split.First.Width == (int)Math.Round(host.Split.Available * .2, MidpointRounding.AwayFromZero), "Preference applies again when wide");
        host.Split.Ratio = .8;
        host.Form.ClientSize = new Size(900, 400);
        Pump();
        Check(host.Split.Second.Width == host.Scale(420) && host.Split.Ratio == .8, "Second minimum must limit width, not preference");
        Check(host.Commits == 0, "Automatic resizing must not commit");
        host.Split.Ratio = 5;
        Check(host.Split.Ratio == .8, "Ratio is clamped to its range");
        host.Split.Ratio = double.NaN;
        Check(host.Split.Ratio == .35, "Invalid ratio falls back to the default");
    }

    private static void Narrow()
    {
        using var host = new Host(width: 600);
        Check(!host.Split.Fits && !host.Split.FitsWidth(600) && host.Split.FitsWidth(host.Scale(727)), "Fits");
        int available = host.Split.Available;
        Check(host.Split.First.Width == (int)Math.Round(available * 300d / 720) && host.Split.Second.Width > 0, "Proportional split by minima");
        Check(host.Split.Ratio == .35, "Narrow width must not change the preference");
    }

    private static void Keyboard()
    {
        using var host = new Host();
        Control splitter = host.Split.Splitter;
        splitter.Focus();
        Pump();
        Check(splitter.Focused, "Splitter takes focus");
        double before = host.Split.EffectiveRatio;
        Key(splitter, Keys.Right);
        Check(host.Commits == 1 && Math.Abs(host.Split.Ratio - (before + .01)) < .0002, "Right moves by 1 %");
        Key(splitter, Keys.Left | Keys.Shift);
        Check(host.Commits == 2 && Math.Abs(host.Split.Ratio - (before + .01 - .1)) < .0002 || host.Split.First.Width == host.Scale(300),
            "Shift+Left moves by 10 %");
        Key(splitter, Keys.Home);
        Check(host.Split.First.Width == host.Scale(300), "Home reaches the first minimum");
        int commits = host.Commits;
        Key(splitter, Keys.Home);
        Key(splitter, Keys.Left);
        Check(host.Commits == commits, "No change, no commit");
        Key(splitter, Keys.End);
        Check(host.Split.Second.Width == host.Scale(420), "End reaches the second minimum");
        Key(splitter, Keys.Up);
        Check(host.Commits == commits + 1, "Unrelated keys do nothing");
    }

    private static void Mouse()
    {
        using var host = new Host();
        Control splitter = host.Split.Splitter;
        int start = host.Split.First.Width;
        double ratio = host.Split.Ratio;
        Invoke(splitter, "OnMouseDown", new MouseEventArgs(MouseButtons.Left, 1, 3, 10, 0));
        Invoke(splitter, "OnMouseMove", new MouseEventArgs(MouseButtons.Left, 0, 3 + 120, 10, 0));
        Pump();
        Check(host.Split.First.Width == start + 120 && host.Commits == 0, "Drag moves without committing");
        Invoke(splitter, "OnMouseUp", new MouseEventArgs(MouseButtons.Left, 1, 3 + 120, 10, 0));
        Check(host.Commits == 1 && host.Split.Ratio > ratio, "Release commits once");
        double committed = host.Split.Ratio;
        Invoke(splitter, "OnMouseDown", new MouseEventArgs(MouseButtons.Left, 1, 3, 10, 0));
        Invoke(splitter, "OnMouseMove", new MouseEventArgs(MouseButtons.Left, 0, 3 - 2000, 10, 0));
        Check(host.Split.First.Width == host.Scale(300), "Drag stops at the minimum");
        Key(splitter, Keys.Escape);
        Check(host.Split.Ratio == committed && host.Commits == 1, "Esc restores the ratio without commit");
        Invoke(splitter, "OnMouseUp", new MouseEventArgs(MouseButtons.Left, 1, 3, 10, 0));
        Check(host.Commits == 1, "Release after Esc does nothing");
    }

    private static void DoubleClick()
    {
        using var host = new Host(ratio: .6);
        Invoke(host.Split.Splitter, "OnDoubleClick", EventArgs.Empty);
        Check(host.Split.Ratio == .35 && host.Commits == 1, "Double-click restores the default");
    }

    private static void SinglePanel()
    {
        using var host = new Host(ratio: .42);
        host.Split.Panels = RatioSplitPanels.Second;
        Pump();
        Check(!host.Split.First.Visible && !host.Split.Splitter.Visible && host.Split.Second.Width == host.Form.ClientSize.Width, "Second only");
        host.Split.Panels = RatioSplitPanels.First;
        Pump();
        Check(host.Split.First.Visible && !host.Split.Second.Visible && host.Split.First.Width == host.Form.ClientSize.Width, "First only");
        host.Split.Panels = RatioSplitPanels.Both;
        Pump();
        Check(host.Split.Ratio == .42 && host.Split.Splitter.Visible && host.Commits == 0, "Ratio kept across modes");
    }

    private static void Accessibility()
    {
        using var host = new Host();
        AccessibleObject splitter = host.Split.Splitter.AccessibilityObject;
        Check(splitter.Role == AccessibleRole.Grip && splitter.Name == "Dělič týdne a dne", "Role and name");
        Check(splitter.Value == "35 %", "Value " + splitter.Value);
        Check((splitter.State & AccessibleStates.Focusable) != 0 && host.Split.Splitter.TabStop, "Focusable");
        Check(!string.IsNullOrEmpty(host.Split.Splitter.AccessibleDescription), "Description");
        Check(host.Split.Splitter.Cursor == Cursors.VSplit, "Cursor");
    }

    /// <summary>
    /// Syntetická kontrola DPI: minima a šířka děliče jsou logické hodnoty převedené přes DeviceDpi kontejneru.
    /// Fyzickou změnu DPI test neprovádí; ověřuje převod při skutečném DPI tohoto sezení.
    /// </summary>
    private static void DpiScaling()
    {
        using var host = new Host(width: 1600);
        double scale = host.Split.DeviceDpi / 96d;
        Check(host.Split.Splitter.Width == (int)Math.Round(7 * scale) || host.Split.Splitter.Width == host.Scale(7), "Splitter scales");
        Check(host.Split.FitsWidth(host.Scale(7) + host.Scale(300) + host.Scale(420)) &&
            !host.Split.FitsWidth(host.Scale(7) + host.Scale(300) + host.Scale(420) - 1), "Threshold in device pixels");
        Console.WriteLine($"  RatioSplit DPI of this session: {host.Split.DeviceDpi}");
    }

    private static void Screenshots(string directory)
    {
        Directory.CreateDirectory(directory);
        foreach (bool dark in new[] { true, false })
        {
            ControlTokens tokens = ControlTokens.For(dark);
            Color accent = dark ? Color.FromArgb(0xF4, 0x72, 0xB6) : Color.FromArgb(0x9D, 0x17, 0x7E);
            using var host = new Host(width: 640, height: 220, first: 160, second: 220);
            host.Split.ApplyTheme(tokens, accent);
            host.Form.BackColor = tokens.Canvas;
            foreach (var (panel, text, back) in new[] { (host.Split.First, "Týden", tokens.Panel), (host.Split.Second, "Den", tokens.Canvas) })
            {
                panel.BackColor = back;
                panel.Controls.Add(new Label { Text = text, ForeColor = tokens.Text, AutoSize = true, Location = new Point(16, 16), Font = new Font("Segoe UI", 11f) });
            }
            Pump();
            string theme = dark ? "Dark" : "Light";
            Save(host.Form, Path.Combine(directory, $"ratio-split-idle-{theme}.png"));
            host.Split.Splitter.Focus();
            Pump();
            Save(host.Form, Path.Combine(directory, $"ratio-split-focus-{theme}.png"));
        }
    }

    private static void Save(Form form, string path)
    {
        using var bitmap = new Bitmap(form.ClientSize.Width, form.ClientSize.Height);
        form.DrawToBitmap(bitmap, new Rectangle(Point.Empty, form.ClientSize));
        bitmap.Save(path, ImageFormat.Png);
    }
}
