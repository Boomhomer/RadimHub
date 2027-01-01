using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Globalization;
using RadimHub.Controls;
using RadimHub.Modules.Memoir.Data;

namespace RadimHub.Modules.Memoir.UI;

/// <summary>Reads a file as it is into the storage. A folder becomes a link, a file over <see cref="MemoirMedia.MaxFile"/> may become one.</summary>
internal static class FileImport
{
    public static async Task<(Picture? Picture, string? Error)> ReadAsync(string path, CancellationToken cancellation)
    {
        try
        {
            if (Directory.Exists(path)) return MemoirTarget.From(path) is { } folder ? (new(null, null, folder), null) : (null, "Složku nejde vložit.");
            // Another program may have the file open, for example Word.
            using var source = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 65536, FileOptions.Asynchronous);
            if (source.Length > MemoirMedia.MaxFile) return MemoirTarget.From(path) is { } target ? (new(null, null, target, Ask: true), null) : (null, "Soubor má víc než 50 MB.");
            if (source.Length == 0) return (null, "Soubor je prázdný.");
            byte[] data = new byte[source.Length];
            await source.ReadExactlyAsync(data, cancellation).ConfigureAwait(false);
            string name = Path.GetFileName(path), type = Path.GetExtension(name).TrimStart('.').ToLowerInvariant();
            if (!MemoirMedia.IsType(type)) type = "";
            if (name.Length > MemoirMedia.MaxFileName) name = type.Length == 0 ? name[..MemoirMedia.MaxFileName] : name[..(MemoirMedia.MaxFileName - type.Length - 1)] + "." + type;
            var content = new MediaContent(type, data);
            return (new(content, new(content.Sha256, name, type, data.Length, 0, 0)), null);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            return (null, "Soubor nelze přečíst.");
        }
    }
}

/// <summary>Opens what a file or link note stands for, from Memoir and from Home. Nothing that could run is ever started.</summary>
internal static class NoteOpener
{
    /// <summary>What Windows runs, installs or takes commands from when it is opened.</summary>
    private static readonly HashSet<string> Programs = new(("ade adp app appinstaller application appref-ms appx appxbundle bat chm cmd com cpl diagcab dll exe gadget hlp hta inf ins isp " +
        "iso img jar job js jse library-ms lnk mde msc msi msix msixbundle msp mst ocx pif ps1 ps1xml ps2 psc1 psd1 psm1 py pyw pyz rb reg scf scr sct search-ms searchconnector-ms " +
        "settingcontent-ms sh shb shs sys theme themepack url vb vbe vbs vhd vhdx vxd website wll ws wsc wsf wsh xbap xll").Split(' '), StringComparer.OrdinalIgnoreCase);

    internal static bool IsProgram(string path)
    {
        // Windows ignores spaces and dots at the end of a name.
        string extension = Path.GetExtension(path.TrimEnd(' ', '.')).TrimStart('.').TrimEnd();
        return Programs.Contains(extension) || (Environment.GetEnvironmentVariable("PATHEXT") ?? "").Split(';').Contains("." + extension, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>The stored bytes; when they are missing, the user learns where to get them.</summary>
    public static byte[]? Content(MemoirSession session, MemoirMedia media, Action<string> tell)
    {
        byte[]? data = session.Media.Read(media.Sha256);
        if (data is null) tell(session.Frozen ? "Probíhá obnova dat, obsah teď nejde otevřít." : "Obsah tu není. Obnovte ze zálohy součást „Memoir – obrázky a soubory“.");
        return data;
    }

    public static async Task OpenAsync(MemoirSession session, MemoirNote note, Action<string> tell)
    {
        try
        {
            if (note.Media is { } media)
            {
                if (IsProgram(MediaCopies.SafeName(media))) tell("Programy a skripty se z Memoiru nespouštějí. Kopii můžete uložit na disk.");
                else if (Content(session, media, tell) is { } data) MediaCopies.Open(media, data);
            }
            else if (note.Target is { } target)
            {
                if (MemoirTarget.Web(target) is { } address) { MemoirWorkspace.OpenLink(address); return; }
                // A network folder that does not answer must not stop the window.
                var (folder, file) = await Task.Run(() => (Directory.Exists(target), File.Exists(target)));
                if (!folder && !file) tell("Cíl odkazu tu není nebo k němu není přístup:\n\n" + target);
                else MediaCopies.Start(!folder && IsProgram(target) ? Path.GetDirectoryName(target)! : target);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or Win32Exception) { tell("Nepodařilo se to otevřít.\n\n" + error.Message); }
    }
}

/// <summary>
/// The row of a file or a link: what it is, its name and where it lies. A click opens a link, a double click a file, Enter
/// both; the mark on the right opens the menu. On the board it can be dragged like the handle of the note.
/// </summary>
internal sealed class NoteRow : NoteHandle
{
    internal const string Outside = "jen odkaz, není v záloze", MissingText = "Obsah tu není, obnovte Memoir – obrázky a soubory";
    private static readonly CultureInfo Czech = CultureInfo.GetCultureInfo("cs-CZ");
    private readonly MemoirNote _note;
    private MemoirPalette _palette = MemoirPalette.For(true);
    private bool? _stored;
    private long _opened = long.MinValue / 2;

    public NoteRow(MemoirNote note)
    {
        _note = note;
        Name = "NoteRow";
        AccessibleRole = note.Kind == NoteKind.Link ? AccessibleRole.Link : AccessibleRole.PushButton;
        Click += (_, e) => // never after a drag
        {
            if (e is not MouseEventArgs mouse) Open(); // Enter or Space
            else if (Dots.Contains(mouse.Location)) MenuRequested?.Invoke(new(Dots.Left, Dots.Bottom));
            else if (note.Kind == NoteKind.Link) Open();
        };
    }

    /// <summary>Says whether the content is stored.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Func<string, bool>? Stored { get; set { field = value; Reload(); } }
    /// <summary>Resolves internal memoir:// links against the live document.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Func<string, ResolvedLink>? ResolveInternal { get; set { field = value; Reload(); } }
    /// <summary>The part at the bottom right that belongs to the resizing of the card.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Func<Rectangle>? Corner { get; set; }
    /// <summary>The row draws its own frame on a page; elsewhere the card does.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Framed { get; set { if (field == value) return; field = value; Invalidate(); } }
    public event Action? Opened;
    public event Action<Point>? MenuRequested;

    private bool IsInternalLink => _note.Kind == NoteKind.Link && MemoirTarget.IsInternal(_note.Target);
    private ResolvedLink? ResolvedInternal => IsInternalLink ? ResolveInternal?.Invoke(_note.Target!) : null;
    private bool Missing => _note.Media is { } media
        ? !(_stored ??= Stored?.Invoke(media.Sha256) ?? true)
        : ResolvedInternal is { Found: false };
    internal string Heading => _note.Title ?? _note.Media?.Name ?? (ResolvedInternal is { Found: true } res ? res.DisplayTitle : MemoirTarget.NameOf(_note.Target!));
    /// <summary>The second line: what the row is and whether a backup holds it.</summary>
    internal string Detail => _note.Media is { } media
        ? Missing ? MissingText : string.Join(" · ", new[] { _note.Title is null ? "" : media.Name, media.Type.ToUpperInvariant(), SizeText(media.Bytes), "kopie v Memoiru" }.Where(part => part.Length > 0))
        : IsInternalLink
            ? ResolvedInternal is { } r
                ? r.Found ? "Interní odkaz · " + r.Location : "Cíl odkazu chybí · klikněte pro výběr náhrady"
                : "Interní odkaz Memoiru"
            : Leads is null ? Shown + " · " + Outside : Shown;
    private Uri? Leads => MemoirTarget.Web(_note.Target!);
    private string Shown => MemoirTarget.Shown(_note.Target!);

    internal static string SizeText(long bytes) => bytes < 1024 * 1024 ? Math.Max(1, (bytes + 512) / 1024).ToString("N0", Czech) + " kB" : (bytes / (1024d * 1024)).ToString("N1", Czech) + " MB";

    public void Colour(MemoirPalette palette, Color surface) { _palette = palette; ApplyPalette(palette, surface); }
    public void Reload() { _stored = null; Invalidate(); }

    private int Px(float logical) => (int)Math.Round(logical * Zoom * DeviceDpi / 96f);
    /// <summary>The mark that opens the menu.</summary>
    internal Rectangle Dots => new(Width - Px(40), (Height - Px(28)) / 2, Px(28), Px(28));

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.Clear(BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        if (Framed)
        {
            float width = Focused ? Px(2) : 1;
            using GraphicsPath frame = MemoirIcons.Rounded(new RectangleF(width / 2, width / 2, Width - width - .5f, Height - width - .5f), Px(9));
            using (var fill = new SolidBrush(_palette.Card)) g.FillPath(fill, frame);
            using (var edge = new Pen(Focused ? _palette.Accent : _palette.Line, width)) g.DrawPath(edge, frame);
        }
        Color surface = Framed ? _palette.Card : BackColor;
        int tile = Px(34), x = Px(Framed ? 12 : 10);
        PaintTile(g, new Rectangle(x, (Height - tile) / 2, tile, tile));
        x += tile + Px(12);
        Rectangle dots = Dots;
        if (dots.Contains(PointToClient(MousePosition))) using (GraphicsPath path = MemoirIcons.Rounded(dots, Px(6))) using (var fill = new SolidBrush(_palette.Selected)) g.FillPath(fill, path);
        MemoirIcons.Draw(g, MemoirIcon.Dots, RectangleF.Inflate(dots, -Px(6), -Px(6)), _palette.Muted);
        int room = dots.Left - Px(6) - x;
        if (_note.Pinned && !Framed)
        {
            NoteBlock.DrawPin(g, new RectangleF(dots.Left - Px(16), (Height - Px(14)) / 2f, Px(14), Px(14)), _palette.Accent);
            room -= Px(18);
        }
        if (room < 1) return;
        const TextFormatFlags flags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis;
        using Font bold = new("Segoe UI", 10.5f * Zoom, FontStyle.Bold), small = new("Segoe UI", 9.25f * Zoom);
        int y = (Height - bold.Height - small.Height) / 2;
        TextRenderer.DrawText(g, Heading, bold, new Rectangle(x, y, room, bold.Height), _palette.Text, surface, flags);
        y += bold.Height;
        if (_note.Target is null || Leads is not null || IsInternalLink) { TextRenderer.DrawText(g, Detail, small, new Rectangle(x, y, room, small.Height), Missing ? _palette.Error : _palette.Muted, surface, flags); return; }
        // A long path gets shorter, never the words that it is not in a backup.
        string outside = " · " + Outside;
        const TextFormatFlags whole = flags & ~TextFormatFlags.EndEllipsis; // with an ellipsis it would measure the shortened text
        int words = Math.Min(room, TextRenderer.MeasureText(g, outside, small, Size.Empty, whole).Width), path0 = Math.Min(room - words, TextRenderer.MeasureText(g, Shown, small, Size.Empty, whole).Width);
        if (path0 > 0) TextRenderer.DrawText(g, Shown, small, new Rectangle(x, y, path0, small.Height), _palette.Muted, surface, whole | TextFormatFlags.PathEllipsis);
        TextRenderer.DrawText(g, outside, small, new Rectangle(x + path0, y, words, small.Height), _palette.Muted, surface, flags);
    }

    private void PaintTile(Graphics g, Rectangle tile)
    {
        MemoirMedia? media = _note.Media;
        FileTypeIcon? known = media is null ? null : FileTypeIcons.FromPath("x." + media.Type);
        Color back = media is not null ? known?.Color ?? Color.FromArgb(0x54, 0x6E, 0x7A)
            : IsInternalLink ? (Missing ? Color.FromArgb(0xDC, 0x26, 0x26) : Color.FromArgb(0x25, 0x63, 0xEB))
            : Leads is not null ? Color.FromArgb(0x4F, 0x7A, 0x12) : Color.FromArgb(0x7A, 0x62, 0x40);
        using (GraphicsPath path = MemoirIcons.Rounded(tile, Px(7))) using (var fill = new SolidBrush(back)) g.FillPath(fill, path);
        string label = known?.ShortLabel ?? media?.Type.ToUpperInvariant() ?? "";
        if (label.Length is 0 or > 4)
        {
            MemoirIcons.Draw(g, media is null ? MemoirIcon.Link : MemoirIcon.Attachment, RectangleF.Inflate(tile, -Px(8), -Px(8)), Color.White);
            return;
        }
        using var font = new Font("Segoe UI", (label.Length > 3 ? 6.5f : 7.25f) * Zoom, FontStyle.Bold);
        TextRenderer.DrawText(g, label, font, tile, Color.White, back, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x84 && CanDrag && Corner is { } corner && Parent is { } card) // WM_NCHITTEST: the corner belongs to the card
        {
            var at = new Point((short)(m.LParam & 0xFFFF), (short)((m.LParam >> 16) & 0xFFFF));
            if (corner().Contains(card.PointToClient(at))) { m.Result = -1; return; } // HTTRANSPARENT
        }
        if (m.Msg == 0x7B) // WM_CONTEXTMENU: −1 is the keyboard
        {
            MenuRequested?.Invoke(m.LParam == -1 ? new(Dots.Left, Dots.Bottom) : PointToClient(new((short)(m.LParam & 0xFFFF), (short)((m.LParam >> 16) & 0xFFFF))));
            m.Result = 0;
            return;
        }
        base.WndProc(ref m);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        Cursor = _note.Kind == NoteKind.Link || Dots.Contains(e.Location) ? Cursors.Hand : Cursors.Default;
        Invalidate(Dots);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (!Focused) Focus();
        if (_note.Kind == NoteKind.File && e is { Button: MouseButtons.Left, Clicks: 2 } && !Dots.Contains(e.Location) && IsHandleCreated) BeginInvoke(Open);
    }

    /// <summary>A double click on a link opens it once.</summary>
    private void Open()
    {
        if (Environment.TickCount64 - _opened < SystemInformation.DoubleClickTime) return;
        _opened = Environment.TickCount64;
        Opened?.Invoke();
    }

    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
}

/// <summary>The name and the target of a link. It closes only with a target that can be stored.</summary>
internal sealed class LinkDialog : Form
{
    private const string Hint = "Webová adresa, nebo cesta k souboru či složce. Cíl na disku nebude v záloze.";
    private readonly FluentTextBox _name, _target;
    private readonly Label _hint;

    public LinkDialog(string title, string name, string target, ControlTokens tokens, Color accent)
    {
        (Text, Name) = (title, "MemoirLinkDialog");
        AutoScaleDimensions = new(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = ShowInTaskbar = false;
        Font = new Font("Segoe UI", 10f);
        ClientSize = new(500, 274);
        (BackColor, ForeColor) = (tokens.Panel, tokens.Text);
        FluentTextBox Box(string id, string label, string text, int y, int width, int limit) => new()
        {
            Name = id, AccessibleName = label, Text = text, MaxLength = limit, Location = new(16, y), Width = width, Accent = accent, BackColor = tokens.Raised, ForeColor = tokens.Text
        };
        FluentButton Button(string text, int x, int y, int width) => new()
        {
            Text = text, Location = new(x, y), Size = new(width, 34), Accent = accent, BackColor = tokens.Panel, ForeColor = tokens.Text
        };
        _target = Box("MemoirLinkTarget", "Cíl odkazu", target, 40, 468, MemoirTarget.MaxLength);
        _name = Box("MemoirLinkName", "Název odkazu, nepovinný", name, 174, 468, MemoirDocument.MaxName);
        _hint = new() { Text = Hint, AutoSize = false, Location = new(16, 82), Size = new(260, 40), ForeColor = tokens.Muted, Font = new Font("Segoe UI", 9f) };
        FluentButton file = Button("Soubor…", 284, 84, 96), folder = Button("Složka…", 388, 84, 96), ok = Button("OK", 280, 224, 96), cancel = Button("Zrušit", 388, 224, 96);
        ok.Primary = true;
        cancel.DialogResult = DialogResult.Cancel;
        Controls.AddRange([new Label { Text = "Cíl", AutoSize = true, Location = new(16, 16) }, _target, _hint, file, folder,
            new Label { Text = "Název (nepovinný)", AutoSize = true, Location = new(16, 150) }, _name, ok, cancel]);
        (AcceptButton, CancelButton) = (ok, cancel);
        file.Click += (_, _) =>
        {
            using var pick = new OpenFileDialog { Title = "Odkaz na soubor", Filter = "Všechny soubory|*.*", DereferenceLinks = false };
            if (pick.ShowDialog(this) == DialogResult.OK) _target.Text = pick.FileName;
        };
        folder.Click += (_, _) =>
        {
            using var pick = new FolderBrowserDialog { Description = "Odkaz na složku", UseDescriptionForTitle = true };
            if (pick.ShowDialog(this) == DialogResult.OK) _target.Text = pick.SelectedPath;
        };
        _target.TextChanged += (_, _) => (_hint.Text, _hint.ForeColor) = (Hint, tokens.Muted);
        ok.Click += (_, _) =>
        {
            if (MemoirTarget.From(_target.Text) is { } valid)
            {
                Result = (_name.Text.Trim() is { Length: > 0 } text ? text : null, valid);
                DialogResult = DialogResult.OK;
                return;
            }
            (_hint.Text, _hint.ForeColor) = ("Napište adresu jako www.priklad.cz, nebo celou cestu jako D:\\Foto\\Koupelna.", tokens.Error);
            _target.Focus();
        };
        Shown += (_, _) => { _target.Focus(); _target.SelectAll(); };
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public (string? Name, string Target) Result { get; private set; }

    protected override void Dispose(bool disposing)
    {
        Font font = Font, hint = _hint.Font;
        base.Dispose(disposing);
        if (disposing) { font.Dispose(); hint.Dispose(); }
    }
}
