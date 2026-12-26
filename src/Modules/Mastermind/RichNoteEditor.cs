using RadimHub.Controls;

namespace RadimHub.Mastermind;

internal sealed class RichNoteEditor : Panel
{
    private sealed class SafeRichTextBox : RichTextBox
    {
        private const int WM_PASTE = 0x0302;
        public event Action<Keys>? FormattingShortcut;

        public SafeRichTextBox()
        {
            BorderStyle = BorderStyle.None;
            DetectUrls = false;
            EnableAutoDragDrop = false;
            AcceptsTab = false;
            MaxLength = RichNote.MaxCharacters;
            ScrollBars = RichTextBoxScrollBars.Vertical;
            HideSelection = false;
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_PASTE)
            {
                PastePlainText();
                return;
            }
            base.WndProc(ref m);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData is (Keys.Control | Keys.V) or (Keys.Shift | Keys.Insert))
            {
                PastePlainText();
                return true;
            }
            if (keyData is (Keys.Control | Keys.B) or (Keys.Control | Keys.I) or (Keys.Control | Keys.U) or (Keys.Control | Keys.Shift | Keys.L))
            {
                FormattingShortcut?.Invoke(keyData);
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        private void PastePlainText()
        {
            try
            {
                if (!Clipboard.ContainsText()) return;
                string raw = Clipboard.GetText(TextDataFormat.UnicodeText);
                if (string.IsNullOrEmpty(raw)) return;
                // Strip any non-printable control chars except \r, \n, \t
                var clean = new string(raw.ReplaceLineEndings("\n").Where(c => !char.IsControl(c) || c is '\n' or '\t').ToArray());
                if (TextLength - SelectionLength + clean.Length > MaxLength)
                    clean = clean[..Math.Max(0, MaxLength - (TextLength - SelectionLength))];
                SelectedText = clean;
            }
            catch (System.Runtime.InteropServices.ExternalException) { }
        }
    }

    private readonly FlowLayoutPanel bar = new()
    {
        Dock = DockStyle.Top, Height = 28, WrapContents = false, Padding = new(2, 2, 2, 2)
    };
    private readonly ToolActionButton btnBold, btnItalic, btnUnderline, btnBullet;
    private readonly SafeRichTextBox box = new() { Dock = DockStyle.Fill, AccessibleName = "Formátovaná poznámka" };
    private bool loading, edited;
    private (string Text, RichNote? Rich)? shown;
    private Color accentColor = Color.RoyalBlue;
    private ControlTokens currentTokens = ControlTokens.For(false);

    public event EventHandler? ContentModified;
    public event EventHandler? CommitRequested;

    public bool EditorFocused => box.Focused || ContainsFocus;

    public RichNoteEditor()
    {
        Padding = new(4);
        btnBold = MakeBtn("B", "Tučně (Ctrl+B)", FontStyle.Bold, () => ToggleStyle(FontStyle.Bold));
        btnItalic = MakeBtn("I", "Kurzíva (Ctrl+I)", FontStyle.Italic, () => ToggleStyle(FontStyle.Italic));
        btnUnderline = MakeBtn("U", "Podtržení (Ctrl+U)", FontStyle.Underline, () => ToggleStyle(FontStyle.Underline));
        btnBullet = MakeBtn("•", "Odrážkový seznam (Ctrl+Shift+L)", FontStyle.Regular, ToggleBullet);

        bar.Controls.AddRange([btnBold, btnItalic, btnUnderline, btnBullet]);
        Controls.Add(box);
        Controls.Add(bar);

        box.Font = new Font("Segoe UI", 9.25f);
        box.BulletIndent = 14;
        box.TextChanged += (_, _) => Modified();
        box.SelectionChanged += (_, _) => SyncFormatButtons();
        box.GotFocus += (_, _) => Invalidate();
        box.LostFocus += (_, _) =>
        {
            Invalidate();
            // Do not commit if focus moved to one of our own formatting buttons
            if (!ContainsFocus) CommitRequested?.Invoke(this, EventArgs.Empty);
        };
        box.FormattingShortcut += key =>
        {
            if (key == (Keys.Control | Keys.B)) ToggleStyle(FontStyle.Bold);
            else if (key == (Keys.Control | Keys.I)) ToggleStyle(FontStyle.Italic);
            else if (key == (Keys.Control | Keys.U)) ToggleStyle(FontStyle.Underline);
            else if (key == (Keys.Control | Keys.Shift | Keys.L)) ToggleBullet();
        };

        Paint += (_, e) =>
        {
            using var pen = new Pen(box.Focused ? accentColor : currentTokens.Border);
            e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
            using var sep = new Pen(currentTokens.Border);
            e.Graphics.DrawLine(sep, 1, bar.Bottom, Width - 2, bar.Bottom);
        };
    }

    private ToolActionButton MakeBtn(string text, string tip, FontStyle style, Action click)
    {
        var b = new ToolActionButton(UiIcon.None, text, tip)
        {
            Width = 26, Height = 22, Margin = new(0, 0, 2, 0),
            Font = new Font("Segoe UI", 8.5f, style)
        };
        b.Click += (_, _) => { click(); box.Focus(); };
        return b;
    }

    private void ToggleStyle(FontStyle flag)
    {
        var current = box.SelectionFont ?? box.Font;
        var nextStyle = current.Style ^ flag;
        box.SelectionFont = new Font(current.FontFamily, current.Size, nextStyle);
        SyncFormatButtons();
        Modified();
    }

    private void ToggleBullet()
    {
        box.SelectionBullet = !box.SelectionBullet;
        SyncFormatButtons();
        Modified();
    }

    private void Modified()
    {
        if (loading) return;
        edited = true;
        ContentModified?.Invoke(this, EventArgs.Empty);
    }

    private void SyncFormatButtons()
    {
        var f = box.SelectionFont ?? box.Font;
        btnBold.Active = f.Bold;
        btnItalic.Active = f.Italic;
        btnUnderline.Active = f.Underline;
        btnBullet.Active = box.SelectionBullet;
    }

    /// <summary>
    /// Načte poznámku a kurzor dá na začátek. Obnova téhož tématu (<paramref name="sameNode"/>) s textem, který v poli
    /// už je, ho nechá být: přichází i při ukládání zotavovací kopie uprostřed psaní.
    /// </summary>
    public void LoadNote(string plainNote, RichNote? richNote, bool sameNode = false)
    {
        if (sameNode && !edited && shown is { } now && now.Text == plainNote && Equals(now.Rich, richNote)) return;
        shown = (plainNote, richNote);
        edited = false;
        loading = true;
        try
        {
            box.Clear();
            box.SelectionBullet = false;
            box.SelectionFont = box.Font;
            if (richNote == null)
            {
                // Preserve legacy plain text literally (never interpret RTF control sequences)
                box.Text = (plainNote ?? "").ReplaceLineEndings("\n");
            }
            else
            {
                for (int i = 0; i < richNote.Paragraphs.Length; i++)
                {
                    if (i > 0)
                    {
                        box.Select(box.TextLength, 0);
                        box.SelectionFont = box.Font;
                        box.SelectedText = "\n";
                    }
                    var para = richNote.Paragraphs[i];
                    box.Select(box.TextLength, 0);
                    box.SelectionBullet = para.Bullet;
                    foreach (var run in para.Runs)
                    {
                        box.Select(box.TextLength, 0);
                        var style = (run.Bold ? FontStyle.Bold : FontStyle.Regular)
                            | (run.Italic ? FontStyle.Italic : FontStyle.Regular)
                            | (run.Underline ? FontStyle.Underline : FontStyle.Regular);
                        box.SelectionFont = new Font(box.Font.FontFamily, box.Font.Size, style);
                        box.SelectedText = run.Text;
                    }
                }
            }
            box.Select(0, 0);
            SyncFormatButtons();
        }
        finally { loading = false; }
    }

    public void ExtractNote(out string plainText, out RichNote? richNote)
    {
        ReadNote(out plainText, out richNote);
        shown = (plainText, richNote);
        edited = false;
    }

    private void ReadNote(out string plainText, out RichNote? richNote)
    {
        string raw = box.Text.ReplaceLineEndings("\n");
        if (raw.Length == 0)
        {
            plainText = "";
            richNote = null;
            return;
        }

        int savedStart = box.SelectionStart;
        int savedLen = box.SelectionLength;
        loading = true;
        try
        {
            var paragraphs = new List<NoteParagraph>();
            int pos = 0;
            string[] lines = raw.Split('\n');
            for (int li = 0; li < lines.Length && paragraphs.Count < RichNote.MaxParagraphs; li++)
            {
                string line = lines[li];
                box.Select(pos, 0);
                bool bullet = box.SelectionBullet;
                var runs = new List<NoteRun>();
                if (line.Length > 0)
                {
                    bool curB = false, curI = false, curU = false;
                    int runStart = 0;
                    for (int ci = 0; ci < line.Length; ci++)
                    {
                        box.Select(pos + ci, 1);
                        var f = box.SelectionFont ?? box.Font;
                        bool b = f.Bold, it = f.Italic, u = f.Underline;
                        if (ci == 0) { curB = b; curI = it; curU = u; }
                        else if (b != curB || it != curI || u != curU)
                        {
                            runs.Add(new NoteRun(line[runStart..ci], curB, curI, curU));
                            runStart = ci;
                            curB = b; curI = it; curU = u;
                        }
                    }
                    runs.Add(new NoteRun(line[runStart..], curB, curI, curU));
                }
                paragraphs.Add(new NoteParagraph(runs.ToArray(), bullet));
                pos += line.Length + 1;
            }
            var candidate = new RichNote(paragraphs.ToArray());
            if (!candidate.HasFormatting)
            {
                plainText = raw;
                richNote = null;
            }
            else
            {
                richNote = candidate;
                plainText = candidate.ToPlainText();
            }
        }
        finally
        {
            box.Select(savedStart, savedLen);
            loading = false;
        }
    }

    public void ApplyTheme(ControlTokens tokens, Color accent, bool dark)
    {
        UiChrome.ThemeScrollBars(box, dark);
        currentTokens = tokens;
        accentColor = accent;
        BackColor = tokens.Raised;
        bar.BackColor = tokens.Panel;
        box.BackColor = tokens.Raised;
        box.ForeColor = tokens.Text;
        foreach (Control c in bar.Controls)
        {
            if (c is ToolActionButton tb)
            {
                tb.BackColor = tokens.Panel;
                tb.ForeColor = tokens.Text;
                tb.Accent = accent;
            }
        }
        Invalidate();
    }
}
