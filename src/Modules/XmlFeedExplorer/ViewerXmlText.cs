using System.Text.RegularExpressions;
using RadimHub.Controls;

namespace RadimHub.Modules.XmlFeedExplorer;

internal sealed class ViewerXmlText : UserControl
{
    private static readonly Regex Markup = new("""<!--[\s\S]*?(?:-->|\z)|<!\[CDATA\[[\s\S]*?(?:\]\]>|\z)|<[^<>]*>""",
        RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(90));
    private static readonly Regex Quoted = new("""(?:"[^"]*"|'[^']*')""", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(50));
    private readonly Font _font = new("Consolas", 10);
    private readonly RichTextBox _text = new()
    {
        Dock = DockStyle.Fill, Name = "ViewerXmlText", ReadOnly = true, WordWrap = false, DetectUrls = false,
        BorderStyle = BorderStyle.None, ShortcutsEnabled = true, AccessibleName = "Text XML"
    };
    private readonly Control _numbers = new() { Dock = DockStyle.Left, Width = 47, TabStop = false };
    private string _value = "";
    private string? _copyWarning;
    private int[] _lines = [0];
    private bool _dark, _colored;
    internal event EventHandler? CopyRequested;

    public ViewerXmlText()
    {
        Dock = DockStyle.Fill;
        _text.Font = _font;
        Controls.Add(_text);
        Controls.Add(_numbers);
        _text.VScroll += (_, _) => _numbers.Invalidate();
        _text.TextChanged += (_, _) => _numbers.Invalidate();
        _text.Resize += (_, _) => _numbers.Invalidate();
        _text.KeyDown += (_, e) =>
        {
            if (!e.Control || e.KeyCode is not (Keys.C or Keys.Insert)) return;
            e.SuppressKeyPress = true;
            CopyRequested?.Invoke(this, EventArgs.Empty);
        };
        _numbers.Paint += DrawLines;
    }

    internal void SetWrap(bool wrap)
    {
        _text.WordWrap = wrap;
        _numbers.Invalidate();
    }

    public string CopyText => (_copyWarning is null ? "" : $"<!-- {_copyWarning} -->\r\n") +
        (_text.SelectionLength == 0 ? _value : _text.SelectedText);

    public void SetXml(string value, string? copyWarning = null)
    {
        _copyWarning = copyWarning;
        if (_colored && _value == value) return;
        _value = value;
        _text.Text = value;
        var visual = _text.Text;
        _lines = Enumerable.Range(0, visual.Length).Where(i => visual[i] == '\n').Select(i => i + 1).Prepend(0).ToArray();
        Color tag = _dark ? Color.FromArgb(247, 198, 115) : Color.FromArgb(130, 65, 12);
        Color quote = _dark ? Color.FromArgb(139, 224, 196) : Color.FromArgb(26, 109, 83);
        _text.SuspendLayout();
        try
        {
            foreach (Match match in Markup.Matches(visual).Cast<Match>().Take(600))
            {
                _text.Select(match.Index, match.Length);
                _text.SelectionColor = tag;
                if (match.Value.StartsWith("<!", StringComparison.Ordinal)) continue;
                foreach (Match attribute in Quoted.Matches(match.Value).Cast<Match>().Take(32))
                {
                    _text.Select(match.Index + attribute.Index, attribute.Length);
                    _text.SelectionColor = quote;
                }
            }
        }
        catch (RegexMatchTimeoutException) { /* Remaining text is still readable. */ }
        finally
        {
            _text.Select(0, 0);
            _text.ScrollToCaret();
            _text.ResumeLayout();
        }
        _colored = true;
        _numbers.Invalidate();
    }

    public void ApplyTheme(ControlTokens colors, bool dark)
    {
        _dark = dark;
        _text.BackColor = colors.Panel;
        _text.ForeColor = colors.Text;
        _numbers.BackColor = colors.Raised;
        _numbers.ForeColor = colors.Muted;
        _colored = false;
        SetXml(_value, _copyWarning);
    }

    private void DrawLines(object? sender, PaintEventArgs e)
    {
        if (!_text.IsHandleCreated || _value.Length == 0) return;
        int first = Array.BinarySearch(_lines, _text.GetCharIndexFromPosition(new(1, 1)));
        if (first < 0) first = Math.Max(0, ~first - 1);
        for (int i = first; i < _lines.Length; i++)
        {
            int y = _text.GetPositionFromCharIndex(_lines[i]).Y;
            if (y >= _numbers.Height) break;
            if (y < -_font.Height) continue;
            TextRenderer.DrawText(e.Graphics, (i + 1).ToString(), _font,
                new Rectangle(0, y, _numbers.Width - 8, _font.Height + 2), _numbers.ForeColor,
                TextFormatFlags.Right | TextFormatFlags.NoPadding);
        }
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing) _font.Dispose();
    }
}
