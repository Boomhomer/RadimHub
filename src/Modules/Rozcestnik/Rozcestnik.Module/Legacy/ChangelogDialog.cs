using System.Reflection;
using System.Text;

namespace Rozcestnik;

internal static class ChangelogContent
{
    private const string ResourceName = "Rozcestnik.CHANGELOG.md";

    public static bool TryLoad(
        out string content,
        out string errorMessage)
    {
        try
        {
            Assembly assembly = typeof(ChangelogContent).Assembly;
            using Stream? stream =
                assembly.GetManifestResourceStream(ResourceName);

            if (stream is null)
            {
                content = string.Empty;
                errorMessage =
                    "Přehled změn není součástí této verze aplikace.";
                return false;
            }

            using var reader = new StreamReader(
                stream,
                Encoding.UTF8,
                detectEncodingFromByteOrderMarks: true);
            content = reader.ReadToEnd();

            if (string.IsNullOrWhiteSpace(content))
            {
                content = string.Empty;
                errorMessage = "Přehled změn je prázdný.";
                return false;
            }

            errorMessage = string.Empty;
            return true;
        }
        catch (Exception exception) when (
            exception is IOException or
            UnauthorizedAccessException or
            NotSupportedException)
        {
            content = string.Empty;
            errorMessage =
                "Přehled změn se nepodařilo načíst.\n\n" +
                exception.Message;
            return false;
        }
    }
}

internal sealed class ChangelogDialog : Form
{
    private Color BackgroundColor => UiTheme.For(this).Canvas;
    private Color AccentColor => UiTheme.For(this).Accent;
    private Color TextColor => UiTheme.For(this).Text;
    private Color MutedTextColor => UiTheme.For(this).TextMuted;

    private readonly RichTextBox _contentBox = new();
    private readonly Font _titleFont =
        UiTheme.CreateFont(18F, FontStyle.Bold);
    private readonly Font _versionFont =
        UiTheme.CreateFont(14F, FontStyle.Bold);
    private readonly Font _sectionFont =
        UiTheme.CreateFont(11F, FontStyle.Bold);
    private readonly Font _bodyFont =
        UiTheme.CreateFont(9.8F);
    private readonly Font _codeFont =
        new("Cascadia Mono", 9.5F);

    public ChangelogDialog(string markdown)
    {
        ArgumentNullException.ThrowIfNull(markdown);
        BuildInterface();
        RenderMarkdown(markdown);
        UiTheme.AfterChange(this, () =>
        {
            int start = _contentBox.SelectionStart, length = _contentBox.SelectionLength;
            int first = _contentBox.GetCharIndexFromPosition(Point.Empty);
            _contentBox.SelectAll(); _contentBox.SelectionProtected = false;
            // RichEdit ignores default text-color changes while its selection is protected.
            _contentBox.ForeColor = UiTheme.For(this).Text;
            RenderMarkdown(markdown);
            _contentBox.Select(Math.Min(first, _contentBox.TextLength), 0);
            _contentBox.ScrollToCaret();
            _contentBox.Select(Math.Min(start, _contentBox.TextLength), Math.Min(length, Math.Max(0, _contentBox.TextLength - start)));
        });
    }

    internal RichTextBox ContentBox => _contentBox;

    private void BuildInterface()
    {
        Text = "Co je nového";
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.Sizable;
        MaximizeBox = true;
        MinimizeBox = false;
        ShowInTaskbar = false;
        AutoScaleMode = AutoScaleMode.Dpi;
        Size = new Size(820, 680);
        MinimumSize = new Size(560, 420);
        UiTheme.Bind(this, this, "BackColor", (c, p) => c.BackColor = p.Canvas);
        UiTheme.Bind(this, this, "ForeColor", (c, p) => c.ForeColor = p.Text);
        Font = _bodyFont;

        var root = UiTheme.Bind(this, new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            Padding = new Padding(30, 24, 30, 22),
            BackColor = BackgroundColor
        }, (c, p) => { c.BackColor = p.Canvas; });

        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 80F));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 58F));

        root.Controls.Add(CreateHeader(), 0, 0);
        root.Controls.Add(CreateContentPanel(), 0, 1);
        root.Controls.Add(CreateButtons(), 0, 2);
        Controls.Add(root);

        Shown += (_, _) =>
        {
            _contentBox.SelectionStart = 0;
            _contentBox.SelectionLength = 0;
            _contentBox.ScrollToCaret();
        };
    }

    private Control CreateHeader()
    {
        var panel = new Panel
        {
            Dock = DockStyle.Fill,
            Margin = Padding.Empty
        };

        var title = UiTheme.Bind(this, new Label
        {
            AutoSize = true,
            Text = "Co je nového",
            ForeColor = TextColor,
            Font = UiTheme.CreateFont(21F, FontStyle.Bold),
            Location = new Point(0, 0)
        }, (c, p) => { c.ForeColor = p.Text; });

        var subtitle = UiTheme.Bind(this, new Label
        {
            AutoSize = true,
            Text = "Přehled významných změn aplikace Pathfinder",
            ForeColor = MutedTextColor,
            Font = UiTheme.CreateFont(9.3F),
            Location = new Point(2, 43)
        }, (c, p) => { c.ForeColor = p.TextMuted; });

        var badge = UiTheme.Bind(this, new PillLabel
        {
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            Location = new Point(620, 7),
            Size = new Size(116, 25),
            Text = "PŘEHLED ZMĚN",
            FillColor = UiTheme.For(this).AccentSoft,
            BorderColor = Color.Transparent,
            ForeColor = UiTheme.For(this).AccentInk,
            Font = UiTheme.CreateFont(7.8F, FontStyle.Bold)
        }, (c, p) => { c.FillColor = p.AccentSoft; c.ForeColor = p.AccentInk; });

        panel.Controls.Add(title);
        panel.Controls.Add(subtitle);
        panel.Controls.Add(badge);
        panel.Resize += (_, _) =>
        {
            badge.Left = Math.Max(0, panel.ClientSize.Width - badge.Width);
        };
        return panel;
    }

    private Control CreateContentPanel()
    {
        var panel = UiTheme.Bind(this, new RoundedPanel
        {
            Dock = DockStyle.Fill,
            BackColor = UiTheme.For(this).Surface,
            CornerRadius = 15,
            BorderColor = UiTheme.For(this).Border,
            BorderWidth = 1,
            Padding = new Padding(22, 18, 14, 18),
            Margin = Padding.Empty
        }, (c, p) => { c.BackColor = p.Surface; c.BorderColor = p.Border; });

        _contentBox.Dock = DockStyle.Fill;
        _contentBox.ReadOnly = true;
        _contentBox.BorderStyle = BorderStyle.None;
        UiTheme.Bind(this, _contentBox, "BackColor", (c, p) => c.BackColor = p.Surface);
        UiTheme.Bind(this, _contentBox, "ForeColor", (c, p) => c.ForeColor = p.Text);
        _contentBox.Font = _bodyFont;
        _contentBox.DetectUrls = false;
        _contentBox.WordWrap = true;
        _contentBox.ScrollBars = RichTextBoxScrollBars.Vertical;
        _contentBox.TabStop = true;
        _contentBox.AccessibleName = "Přehled změn aplikace";

        panel.Controls.Add(_contentBox);
        return panel;
    }

    private Control CreateButtons()
    {
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };

        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 128F));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

        var closeButton = new RoundedButton
        {
            Dock = DockStyle.Fill,
            Text = "Zavřít",
            DialogResult = DialogResult.Cancel,
            Margin = new Padding(0, 10, 0, 9)
        };
        UiTheme.StylePrimaryButton(closeButton, this);

        layout.Controls.Add(closeButton, 1, 0);
        CancelButton = closeButton;
        return layout;
    }

    private void RenderMarkdown(string markdown)
    {
        _contentBox.SuspendLayout();
        _contentBox.Clear();

        string normalized = markdown
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace('\r', '\n');

        foreach (string line in normalized.Split('\n'))
        {
            if (line.StartsWith("### ", StringComparison.Ordinal))
            {
                AppendBlock(
                    line[4..],
                    _sectionFont,
                    TextColor,
                    spaceBefore: 8,
                    spaceAfter: 3);
            }
            else if (line.StartsWith("## ", StringComparison.Ordinal))
            {
                AppendBlock(
                    line[3..],
                    _versionFont,
                    AccentColor,
                    spaceBefore: 13,
                    spaceAfter: 5);
            }
            else if (line.StartsWith("# ", StringComparison.Ordinal))
            {
                AppendBlock(
                    line[2..],
                    _titleFont,
                    TextColor,
                    spaceBefore: 0,
                    spaceAfter: 7);
            }
            else if (line.StartsWith("* ", StringComparison.Ordinal) ||
                     line.StartsWith("- ", StringComparison.Ordinal))
            {
                AppendBullet(line[2..]);
            }
            else if (line.Length == 0)
            {
                AppendBlankLine();
            }
            else
            {
                AppendInlineText(line, _bodyFont, TextColor);
                AppendNewLine();
            }
        }

        _contentBox.SelectAll();
        _contentBox.SelectionProtected = true;
        _contentBox.DeselectAll();
        _contentBox.ResumeLayout();
    }

    private void AppendBlock(
        string text,
        Font font,
        Color color,
        int spaceBefore,
        int spaceAfter)
    {
        _contentBox.SelectionIndent = 0;
        _contentBox.SelectionHangingIndent = 0;
        _contentBox.SelectionFont = font;
        _contentBox.SelectionColor = color;
        _contentBox.SelectionBackColor = UiTheme.For(this).Surface;
        _contentBox.SelectionCharOffset = 0;
        _contentBox.SelectionLength = 0;
        _contentBox.SelectionTabs = [];
        _contentBox.SelectionStart = _contentBox.TextLength;
        _contentBox.SelectionLength = 0;
        _contentBox.SelectionFont = font;
        _contentBox.SelectionColor = color;
        _contentBox.SelectionBackColor = UiTheme.For(this).Surface;
        _contentBox.SelectionAlignment = HorizontalAlignment.Left;
        _contentBox.SelectionBullet = false;
        _contentBox.SelectionRightIndent = 8;

        if (spaceBefore > 0)
        {
            _contentBox.SelectionCharOffset = 0;
        }

        _contentBox.AppendText(text);
        AppendNewLine();

        if (spaceAfter > 0)
        {
            AppendBlankLine();
        }
    }

    private void AppendBullet(string text)
    {
        _contentBox.SelectionStart = _contentBox.TextLength;
        _contentBox.SelectionIndent = 24;
        _contentBox.SelectionHangingIndent = 14;
        _contentBox.SelectionFont = _bodyFont;
        _contentBox.SelectionColor = TextColor;
        _contentBox.SelectionBackColor = UiTheme.For(this).Surface;
        _contentBox.AppendText("• ");
        AppendInlineText(text, _bodyFont, TextColor);
        AppendNewLine();
        _contentBox.SelectionIndent = 0;
        _contentBox.SelectionHangingIndent = 0;
    }

    private void AppendInlineText(
        string text,
        Font normalFont,
        Color normalColor)
    {
        string[] parts = text.Split('`');

        for (int index = 0; index < parts.Length; index++)
        {
            bool code = index % 2 == 1;
            _contentBox.SelectionStart = _contentBox.TextLength;
            _contentBox.SelectionLength = 0;
            _contentBox.SelectionFont = code ? _codeFont : normalFont;
            _contentBox.SelectionColor = code
                ? UiTheme.For(this).Text
                : normalColor;
            _contentBox.SelectionBackColor = code
                ? UiTheme.For(this).AccentSoft
                : UiTheme.For(this).Surface;
            _contentBox.AppendText(parts[index]);
        }

        _contentBox.SelectionBackColor = UiTheme.For(this).Surface;
    }

    private void AppendBlankLine()
    {
        _contentBox.SelectionStart = _contentBox.TextLength;
        _contentBox.SelectionLength = 0;
        _contentBox.SelectionFont = _bodyFont;
        _contentBox.SelectionBackColor = UiTheme.For(this).Surface;
        _contentBox.AppendText(Environment.NewLine);
    }

    private void AppendNewLine()
    {
        _contentBox.SelectionBackColor = UiTheme.For(this).Surface;
        _contentBox.AppendText(Environment.NewLine);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _titleFont.Dispose();
            _versionFont.Dispose();
            _sectionFont.Dispose();
            _bodyFont.Dispose();
            _codeFont.Dispose();
        }

        base.Dispose(disposing);
    }
}
