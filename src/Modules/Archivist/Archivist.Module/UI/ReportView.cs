using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using RadimHub.Controls;

namespace RadimHub.Modules.Archivist.UI;

/// <summary>Lines of a read-only report: what is shown, without fonts and colours.</summary>
internal sealed class ReportText
{
    internal enum Kind { Title, Section, Pair, Text, Muted, Warning }
    internal readonly record struct Line(Kind Kind, string Text, string Value);

    public List<Line> Lines { get; } = [];
    public void Title(string text) => Lines.Add(new(Kind.Title, text, ""));
    public void Section(string text) => Lines.Add(new(Kind.Section, text, ""));
    public void Pair(string label, string value) => Lines.Add(new(Kind.Pair, label, value));
    public void Text(string text) => Lines.Add(new(Kind.Text, text, ""));
    public void Muted(string text) => Lines.Add(new(Kind.Muted, text, ""));
    public void Warning(string text) => Lines.Add(new(Kind.Warning, text, ""));

    public override string ToString() => string.Join('\n', Lines.Select(l => l.Kind == Kind.Pair ? $"{l.Text}: {l.Value}" : l.Text));
}

/// <summary>
/// A themed read-only text: one native control with selection, copying, keyboard scrolling and a screen reader instead of
/// hundreds of labels. It is only as high as its content, so the empty corner below stays free for the module motif.
/// </summary>
internal sealed class ReportView : Panel
{
    private readonly RichTextBox _text = new()
    {
        ReadOnly = true, BorderStyle = BorderStyle.None, DetectUrls = false, ScrollBars = RichTextBoxScrollBars.Vertical,
        ShortcutsEnabled = true, WordWrap = true
    };
    private readonly WorkspaceBackdrop _backdrop;
    private ReportText _report = new();
    private ControlTokens _tokens = ControlTokens.Dark;
    private Color _ink;
    private bool _dark = true;
    private int _content;

    public ReportView(string name, string accessibleName)
    {
        Name = name;
        Margin = Padding.Empty;
        Padding = new(16, 12, 6, 12);
        _text.Name = name + "Text";
        _text.AccessibleName = accessibleName;
        _text.ContentsResized += (_, e) => { _content = e.NewRectangle.Height; Fit(); };
        _text.HandleCreated += (_, _) =>
        {
            Scrollbars(_text, _dark);
            _text.BeginInvoke(() => { if (!IsDisposed) Render(); }); // a text given before the window exists loses its colours and sizes
        };
        Controls.Add(_text);
        _backdrop = new WorkspaceBackdrop(this, ArchivistModule.Id);
    }

    public RichTextBox Box => _text;
    public ReportText Report => _report;
    public bool MotifShown => _backdrop.IsShown;

    public void Show(ReportText report) { _report = report; Render(); }

    public void ApplyTheme(ControlTokens tokens, Color ink, bool dark)
    {
        (_tokens, _ink, _dark) = (tokens, ink, dark);
        BackColor = _text.BackColor = tokens.Canvas;
        _text.ForeColor = tokens.Text;
        if (_text.IsHandleCreated) Scrollbars(_text, dark);
        _backdrop.ApplyTheme(dark);
        Render();
    }

    protected override void OnLayout(LayoutEventArgs e) { base.OnLayout(e); Fit(); }

    private void Fit()
    {
        if (ClientSize.Width == 0) return;
        Rectangle area = DisplayRectangle;
        int height = Math.Min(area.Height, _content + LogicalToDeviceUnits(6));
        _text.SetBounds(area.X, area.Y, Math.Max(1, area.Width), Math.Max(1, height));
    }

    private void Render()
    {
        bool contrast = SystemInformation.HighContrast;
        var rtf = new StringBuilder(@"{\rtf1\ansi\deff0{\fonttbl{\f0 Segoe UI;}}{\colortbl");
        foreach (Color color in contrast ? [SystemColors.WindowText, SystemColors.WindowText, SystemColors.WindowText, SystemColors.WindowText]
            : new[] { _tokens.Text, _tokens.Muted, _ink, _tokens.Error })
            rtf.Append(CultureInfo.InvariantCulture, $@";\red{color.R}\green{color.G}\blue{color.B}");
        rtf.Append(@";}\uc1");
        foreach (var line in _report.Lines)
        {
            // Units: half points for fonts, twentieths of a point for distances.
            rtf.Append(line.Kind switch
            {
                ReportText.Kind.Title => @"\pard\sa80\cf1\b\fs28 ",
                ReportText.Kind.Section => @"\pard\sb200\sa60\cf3\b\fs20 ",
                ReportText.Kind.Pair => @"\pard\sa40\li2100\fi-2100\tx2100\cf2\b0\fs19 ",
                ReportText.Kind.Muted => @"\pard\sa60\cf2\b0\fs19 ",
                ReportText.Kind.Warning => @"\pard\sa60\cf4\b0\fs19 ",
                _ => @"\pard\sa60\cf1\b0\fs19 "
            });
            Escape(rtf, line.Text);
            if (line.Kind == ReportText.Kind.Pair) { rtf.Append(@"\tab\cf1 "); Escape(rtf, line.Value); }
            rtf.Append(@"\par");
        }
        rtf.Append('}');
        _text.Rtf = rtf.ToString();
        _text.Select(0, 0);
    }

    private static void Escape(StringBuilder rtf, string text)
    {
        foreach (char c in text)
            if (c is '\\' or '{' or '}') rtf.Append('\\').Append(c);
            else if (c == '\n') rtf.Append(@"\line ");
            else if (c < ' ') rtf.Append(' ');
            else if (c < 127) rtf.Append(c);
            else rtf.Append(CultureInfo.InvariantCulture, $@"\u{(short)c}?");
    }

    /// <summary>Dark or light system scroll bars of a native list or text.</summary>
    internal static void Scrollbars(Control control, bool dark) =>
        _ = SetWindowTheme(control.Handle, SystemInformation.HighContrast ? null : dark ? "DarkMode_Explorer" : "Explorer", null);

    /// <summary>The same for a table: also the free end of its header, which has no column to be drawn.</summary>
    internal static void Scrollbars(ListView table, bool dark)
    {
        Scrollbars((Control)table, dark);
        nint header = SendMessage(table.Handle, 0x101F /* LVM_GETHEADER */, 0, 0);
        if (header != 0) _ = SetWindowTheme(header, dark && !SystemInformation.HighContrast ? "DarkMode_ItemsView" : null, null);
    }

    [DllImport("user32.dll", EntryPoint = "SendMessageW")]
    private static extern nint SendMessage(nint window, int message, nint first, nint second);

    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
    private static extern int SetWindowTheme(nint hwnd, string? app, string? id);

    protected override void Dispose(bool disposing)
    {
        if (disposing) _backdrop.Dispose();
        base.Dispose(disposing);
    }
}
