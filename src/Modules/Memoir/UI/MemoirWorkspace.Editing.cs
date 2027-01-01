using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using RadimHub.Modules.Memoir.Data;

namespace RadimHub.Modules.Memoir.UI;

/// <summary>What the insert menu adds: a kind of note, or a form of the text.</summary>
internal enum InsertKind { Text, Heading, Subheading, Bullets, Numbers, Checklist, Sticky, Callout, Image, File, Table, Link, InternalLink }

/// <summary>Writing: the format bar at the selected text, inserting with a slash or the plus button, undo and links.</summary>
internal sealed partial class MemoirWorkspace
{
    private static readonly float[] Sizes = [9, 10.5f, 12, 13, 14, 18, 24];
    private readonly QuietButton _level = Tool("MemoirFormatLevel", "Text", "Úroveň textu", drop: true), _size = Tool("MemoirFormatSize", "10,5", "Velikost písma", drop: true),
        _bold = Tool("MemoirFormatBold", "B", "Tučné (Ctrl+B)", style: FontStyle.Bold), _italic = Tool("MemoirFormatItalic", "I", "Kurzíva (Ctrl+I)", style: FontStyle.Italic),
        _underline = Tool("MemoirFormatUnderline", "U", "Podtržené (Ctrl+U)", style: FontStyle.Underline),
        _color = Tool("MemoirFormatColor", "A", "Barva textu", style: FontStyle.Bold), _highlight = new() { Name = "MemoirFormatHighlight", Text = "a", AccessibleName = "Zvýraznění", KeepsFocus = true, MarkBehind = true },
        _bullets = Tool("MemoirFormatBullets", "", "Odrážky (Ctrl+Shift+L)", MemoirIcon.Bullets), _numbers = Tool("MemoirFormatNumbers", "", "Číslovaný seznam", MemoirIcon.Numbers),
        _align = Tool("MemoirFormatAlign", "", "Zarovnání", MemoirIcon.AlignLeft);
    private readonly ContextMenuStrip _levelMenu = new() { Name = "MemoirLevelMenu", ShowImageMargin = false, ShowCheckMargin = true }, _sizeMenu = new() { Name = "MemoirSizeMenu", ShowImageMargin = false, ShowCheckMargin = true },
        _colorMenu = new() { Name = "MemoirColorMenu" }, _highlightMenu = new() { Name = "MemoirHighlightMenu" }, _alignMenu = new() { Name = "MemoirAlignMenu", ShowImageMargin = false, ShowCheckMargin = true };
    private FloatingBar _formatBar = null!;
    private NoteBlock? _formatted, _slash;
    private bool _placingBar;

    internal FloatingBar FormatBar => _formatBar;
    internal ContextMenuStrip InsertMenu => _insertMenu;
    /// <summary>Test seam: receives an address instead of the browser.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal static Action<Uri>? OpenLinkOverride { get; set; }

    private static QuietButton Tool(string name, string text, string label, MemoirIcon icon = MemoirIcon.None, bool drop = false, FontStyle style = FontStyle.Regular) =>
        new() { Name = name, Text = text, AccessibleName = label, Icon = icon, Drop = drop, Style = style, KeepsFocus = true };

    private void BuildFormatBar()
    {
        _formatBar = new FloatingBar([_level, _size], [_bold, _italic, _underline], [_color, _highlight], [_bullets, _numbers, _align])
            { Name = "MemoirFormatBar", AccessibleName = "Formátování označeného textu", Visible = false };
        foreach (QuietButton button in _formatBar.Buttons) _tips.SetToolTip(button, button.AccessibleName);
        void Style(QuietButton button, Action<RichText> run) => button.Click += (_, _) => Format(run);
        Style(_bold, text => text.Toggle(FontStyle.Bold)); Style(_italic, text => text.Toggle(FontStyle.Italic)); Style(_underline, text => text.Toggle(FontStyle.Underline));
        Style(_bullets, text => text.ToggleList(RichText.Bullets)); Style(_numbers, text => text.ToggleList(RichText.Numbers));
        void Choice(QuietButton button, ContextMenuStrip menu, IEnumerable<(string Text, object? Tag, string? Keys, Action<RichText> Run)> choices, Func<TextState, object?> current)
        {
            foreach (var choice in choices) menu.Items.Add(new ToolStripMenuItem(choice.Text, null, (_, _) => Format(choice.Run)) { Tag = choice.Tag, ShortcutKeyDisplayString = choice.Keys });
            menu.Opening += (_, _) =>
            {
                object? now = _formatted is { } block ? current(block.Format.State()) : null;
                foreach (ToolStripMenuItem item in menu.Items) { item.Checked = now is not null && Equals(item.Tag, now); item.AccessibleDescription = item.Checked ? "Vybráno" : null; }
            };
            button.Click += (_, _) => menu.Show(button, new Point(0, button.Height + Px(4)));
        }
        Choice(_level, _levelMenu, [("Nadpis", TextLevel.Heading, "Ctrl+1", text => text.SetLevel(TextLevel.Heading)), ("Podnadpis", TextLevel.Subheading, "Ctrl+2", text => text.SetLevel(TextLevel.Subheading)),
            ("Text", TextLevel.Text, "Ctrl+0", text => text.SetLevel(TextLevel.Text))], state => state.Level);
        Choice(_size, _sizeMenu, Sizes.Select(size => (SizeName(size), (object?)size, (string?)null, (Action<RichText>)(text => text.SetSize(size)))), state => state.Size);
        Choice(_color, _colorMenu, MemoirInk.Texts.Select(ink => (ink.Name, (object?)ink.Key, (string?)null, (Action<RichText>)(text => text.SetColor(ink.Key, _palette))))
            .Prepend(("Výchozí", "", null, text => text.SetColor(null, _palette))), state => state.Color);
        Choice(_highlight, _highlightMenu, MemoirInk.Highlights.Select(ink => (ink.Name, (object?)ink.Key, (string?)null, (Action<RichText>)(text => text.SetHighlight(ink.Key, _palette))))
            .Prepend(("Bez zvýraznění", "", null, text => text.SetHighlight(null, _palette))), state => state.Highlight);
        Choice(_align, _alignMenu, [("Vlevo", 0, "Ctrl+L", text => text.SetAlignment(0)), ("Na střed", 1, "Ctrl+E", text => text.SetAlignment(1)), ("Vpravo", 2, "Ctrl+R", text => text.SetAlignment(2))],
            state => state.Alignment);
        foreach (ContextMenuStrip menu in FormatMenus) menu.Closed += (_, _) => { if (!IsDisposed && IsHandleCreated) BeginInvoke(UpdateFormatBar); };
    }

    private ContextMenuStrip[] FormatMenus => [_levelMenu, _sizeMenu, _colorMenu, _highlightMenu, _alignMenu];
    private static string SizeName(float size) => size.ToString("0.#", CultureInfo.GetCultureInfo("cs-CZ"));

    private void ThemeFormatBar()
    {
        _formatBar.ApplyPalette(_palette);
        foreach (var (menu, inks) in new[] { (_colorMenu, MemoirInk.Texts), (_highlightMenu, MemoirInk.Highlights) })
            foreach (ToolStripMenuItem item in menu.Items)
            {
                item.Image?.Dispose();
                item.Image = Swatch(inks.FirstOrDefault(ink => ink.Key == (string)item.Tag!)?.For(_palette) ?? (menu == _colorMenu ? _palette.Text : _palette.Line));
            }
        UpdateFormatBar();
    }

    private void Format(Action<RichText> run)
    {
        if (_formatted is not { IsDisposed: false } block || block.Editor.ReadOnly) return;
        run(block.Format);
        UpdateFormatBar();
    }

    /// <summary>Shows the bar at the selected text of the focused note with the state of the selection, or hides it.</summary>
    private void UpdateFormatBar()
    {
        if (_placingBar || IsDisposed || _formatBar is null) return;
        // While the mouse still selects, the bar waits; it would appear under the pointer.
        NoteBlock? block = _blocks.FirstOrDefault(candidate => candidate.HasEditor && candidate.Editor is { Focused: true, SelectionLength: > 0, ReadOnly: false });
        if (block is null || block.Editor.Capture)
        {
            if (!FormatMenus.Any(menu => menu.Visible)) { _formatBar.Visible = false; _formatted = null; }
            return;
        }
        _placingBar = true;
        try
        {
            _formatted = block;
            TextState state = block.Format.State();
            _level.Text = state.Level switch { TextLevel.Heading => "Nadpis", TextLevel.Subheading => "Podnadpis", TextLevel.Text => "Text", _ => "Různé" };
            _size.Text = state.Size is { } size ? SizeName(size) : "–";
            _bold.Active = state.Bold == true; _italic.Active = state.Italic == true; _underline.Active = state.Underline == true;
            _bullets.Active = state.List == RichText.Bullets; _numbers.Active = state.List == (RichText.Numbers & 0xFFFF);
            _align.Icon = state.Alignment switch { 1 => MemoirIcon.AlignCenter, 2 => MemoirIcon.AlignRight, _ => MemoirIcon.AlignLeft };
            _color.Mark = MemoirInk.Texts.FirstOrDefault(ink => ink.Key == state.Color)?.For(_palette) ?? _palette.Text;
            _highlight.Mark = MemoirInk.Highlights.FirstOrDefault(ink => ink.Key == state.Highlight)?.For(_palette) ?? _palette.Selected;
            foreach (QuietButton button in _formatBar.Buttons) { button.AccessibleDescription = button.Active ? "Zapnuto" : null; button.Invalidate(); }
            Size bar = _formatBar.Arrange();
            Point At(int index) => _stage.PointToClient(block.Editor.PointToScreen(block.Editor.GetPositionFromCharIndex(index)));
            int start = block.Editor.SelectionStart, end = start + block.Editor.SelectionLength;
            Point from = At(start), to = At(end);
            // Below the last selected line, or above the first one when there is no room.
            int line = LineHeight(block.Editor, end), y = to.Y + line + Px(6);
            if (y + bar.Height > _stage.Height - Px(4)) y = from.Y - bar.Height - Px(6);
            bool visible = to.Y + line > 0 && from.Y < _stage.Height;
            _formatBar.SetBounds(Math.Clamp(Math.Min(from.X, to.X), Px(4), Math.Max(Px(4), _stage.Width - bar.Width - Px(4))), Math.Clamp(y, Px(4), Math.Max(Px(4), _stage.Height - bar.Height - Px(4))), bar.Width, bar.Height);
            _formatBar.Visible = visible;
            if (visible) _formatBar.BringToFront();
        }
        finally { _placingBar = false; }
    }

    private int LineHeight(NoteEditor editor, int index)
    {
        int line = editor.GetLineFromCharIndex(index), next = editor.GetFirstCharIndexFromLine(line + 1);
        return next > 0 ? Math.Max(editor.LineHeight, editor.GetPositionFromCharIndex(next).Y - editor.GetPositionFromCharIndex(index).Y) : (int)(editor.LineHeight * Math.Max(1, (editor.SelectionFont?.Size ?? 0) / editor.Font.Size));
    }

    // ---- Insert ----------------------------------------------------------------------------------------------------

    private void BuildInsertMenu()
    {
        void Item(string name, string text, string? hint, InsertKind kind) =>
            _insertMenu.Items.Add(new ToolStripMenuItem(text, null, (_, _) => Insert(kind)) { Name = name, Tag = kind, ShortcutKeyDisplayString = hint, Margin = new(0, 3, 0, 3) });
        Item("MemoirInsertText", "Text", "odstavec", InsertKind.Text);
        Item("MemoirInsertHeading", "Nadpis", "velký", InsertKind.Heading);
        Item("MemoirInsertSubheading", "Podnadpis", "menší", InsertKind.Subheading);
        Item("MemoirInsertBullets", "Odrážky", null, InsertKind.Bullets);
        Item("MemoirInsertNumbers", "Číslovaný seznam", null, InsertKind.Numbers);
        _insertMenu.Items.Add(new ToolStripSeparator());
        Item("MemoirInsertChecklist", "Checklist", "s počítadlem", InsertKind.Checklist);
        Item("MemoirInsertSticky", "Lístek", "barevná poznámka", InsertKind.Sticky);
        Item("MemoirInsertCallout", "Rámeček", "informace, tip, pozor…", InsertKind.Callout);
        _insertMenu.Items.Add(new ToolStripSeparator());
        Item("MemoirInsertImage", "Obrázek", "nebo Ctrl+V", InsertKind.Image);
        Item("MemoirInsertFile", "Soubor", "kopie v Memoiru", InsertKind.File);
        Item("MemoirInsertTable", "Tabulka", "nebo vložit z Excelu", InsertKind.Table);
        Item("MemoirInsertLink", "Odkaz", "web, soubor, složka", InsertKind.Link);
        Item("MemoirInsertInternalLink", "Interní odkaz…", "stránka nebo blok Memoiru", InsertKind.InternalLink);
        _insertMenu.Opening += (_, e) => e.Cancel = ReadOnlyNow || _page is null;
        _insertMenu.Opened += (_, _) => _insertMenu.Items[0].Select();
    }

    private static MemoirIcon InsertIcon(InsertKind kind) => kind switch
    {
        InsertKind.Heading or InsertKind.Subheading => MemoirIcon.Heading, InsertKind.Bullets => MemoirIcon.Bullets, InsertKind.Numbers => MemoirIcon.Numbers,
        InsertKind.Checklist => MemoirIcon.Check, InsertKind.Sticky => MemoirIcon.Sticky, InsertKind.Image => MemoirIcon.Image,
        InsertKind.Callout => MemoirIcon.Info, InsertKind.File => MemoirIcon.Attachment, InsertKind.Table => MemoirIcon.Table, InsertKind.Link or InsertKind.InternalLink => MemoirIcon.Link, _ => MemoirIcon.Text
    };

    private void ThemeInsertMenu()
    {
        void Icon(ToolStripMenuItem item, MemoirIcon icon, Color ink)
        {
            item.Image?.Dispose();
            var bitmap = new Bitmap(Px(16), Px(16));
            using (Graphics g = Graphics.FromImage(bitmap)) MemoirIcons.Draw(g, icon, new RectangleF(0, 0, bitmap.Width, bitmap.Height), ink);
            item.Image = bitmap;
            item.ImageScaling = ToolStripItemImageScaling.None;
        }
        foreach (ToolStripMenuItem item in _insertMenu.Items.OfType<ToolStripMenuItem>()) Icon(item, InsertIcon((InsertKind)item.Tag!), _palette.Text);
        foreach (ToolStripMenuItem item in _calloutMenu.Items) Icon(item, NoteBlock.CalloutIcon((CalloutKind)item.Tag!), _palette.CalloutInk((CalloutKind)item.Tag!));
    }

    private void SlashMenu(NoteBlock block)
    {
        _slash = block;
        _insertAfter = block;
        Point caret = block.Editor.GetPositionFromCharIndex(block.Editor.SelectionStart);
        _insertMenu.Show(block.Editor, new Point(caret.X, caret.Y + block.Editor.LineHeight + Px(4)));
    }

    /// <summary>
    /// The chosen command: after a slash the text forms change the line it was written on; everything else is a new note
    /// below. A text note that held nothing but the slash is replaced by the new one.
    /// </summary>
    internal void Insert(InsertKind kind)
    {
        NoteBlock? slash = _slash is { IsDisposed: false } typed && _blocks.Contains(typed) ? typed : null;
        _slash = null;
        if (ReadOnlyNow || _page is null) return;
        if (slash is not null)
        {
            RichTextBox editor = slash.Editor;
            int caret = editor.SelectionStart;
            if (caret > 0 && editor.Text[caret - 1] == '/') { editor.Select(caret - 1, 1); editor.SelectedText = ""; }
        }
        bool empty = slash is { Note: { Kind: NoteKind.Text, Pinned: false } } && slash.Editor.TextLength == 0 && slash.TitleBox.TextLength == 0;
        if (kind is InsertKind.Image or InsertKind.File) { PickPictures(slash ?? _insertAfter, empty ? slash : null, asFiles: kind == InsertKind.File); return; }
        if (kind == InsertKind.Link) { AddLink(slash ?? _insertAfter, empty ? slash : null); return; }
        if (kind == InsertKind.InternalLink) { AddInternalLink(slash ?? _insertAfter, empty ? slash : null); return; }
        NoteKind? note = kind switch { InsertKind.Checklist => NoteKind.Checklist, InsertKind.Sticky => NoteKind.Sticky, InsertKind.Callout => NoteKind.Callout, InsertKind.Table => NoteKind.Table, _ => null };
        if (slash is not null && note is null) { Shape(slash, kind); slash.Editor.Focus(); return; }
        AddNote(note ?? NoteKind.Text, slash ?? _insertAfter, kind, replace: empty ? slash : null);
    }

    private static void Shape(NoteBlock block, InsertKind kind)
    {
        if (kind is InsertKind.Checklist or InsertKind.Sticky or InsertKind.Callout or InsertKind.Table) return;
        if (kind is InsertKind.Bullets or InsertKind.Numbers) { block.Format.SetList(kind == InsertKind.Bullets ? RichText.Bullets : RichText.Numbers); return; }
        block.Format.SetLevel(kind switch { InsertKind.Heading => TextLevel.Heading, InsertKind.Subheading => TextLevel.Subheading, _ => TextLevel.Text });
        if (kind == InsertKind.Text) block.Format.SetList(0);
    }

    // ---- Undo ------------------------------------------------------------------------------------------------------

    private MemoirHistory? PageHistory => _page is { } page ? _session.History(page) : null;

    /// <summary>A change of the page that was just made; what was typed before it stays a step of its own.</summary>
    private void Record(MemoirNote note, Func<bool> undo, Func<bool> redo, MemoirPage? other = null)
    {
        foreach (NoteBlock block in _blocks) block.Format.EndTyping();
        PageHistory?.Record(note, undo, redo, other);
    }

    private object? Record(IReadOnlyList<MemoirNote> notes, Func<bool> undo, Func<bool> redo, MemoirPage? other = null)
    {
        foreach (NoteBlock block in _blocks) block.Format.EndTyping();
        return PageHistory?.Record(notes, undo, redo, other);
    }

    /// <summary>Takes back or repeats the last change of the open page, whatever kind it was.</summary>
    internal bool RunHistory(bool undo)
    {
        if (_page is not { } page || ReadOnlyNow) return false;
        MemoirHistory history = _session.History(page);
        NoteBlock? Open(MemoirNote note) => _blocks.FirstOrDefault(block => block.Note == note);
        if ((undo ? history.Undo(Open) : history.Redo(Open)) is not { } result) return false;
        SyncBlocks();
        if (result.Other is { } other) MarkDirty(other);
        MarkDirty(page, others: true);
        if (result.Group is { } group && !Flowing)
        {
            // The notes of a group step stay selected, so the next command can follow.
            SelectNotes(_blocks.Where(block => group.Contains(block.Note)));
            if (Selection.FirstOrDefault() is { } first) _canvas.ScrollControlIntoView(first);
            UpdateSelectionBar();
        }
        else if (result.Note is { } note && Open(note) is { } changed)
        {
            if (!changed.ContainsFocus) { BringIntoView(changed); changed.FocusContent(); }
        }
        else if (!_canvas.ContainsFocus) _canvas.Focus();
        UpdateFormatBar();
        return true;
    }

    /// <summary>Shows the notes of the open page as they are now; the editors of the remaining ones stay.</summary>
    private void SyncBlocks()
    {
        if (_page is not { } page) return;
        foreach (NoteBlock gone in _blocks.Where(block => !page.Notes.Contains(block.Note)).ToArray()) DropBlock(gone);
        for (int i = 0; i < page.Notes.Count; i++)
        {
            NoteBlock? block = _blocks.FirstOrDefault(existing => existing.Note == page.Notes[i]);
            if (block is null) { AddBlock(page.Notes[i], i); continue; }
            if (_blocks[i] != block) { _blocks.Remove(block); _blocks.Insert(i, block); }
            block.Reload();
            block.ApplyTheme(_dark);
        }
        for (int i = 0; i < _blocks.Count; i++) _blocks[i].TabIndex = i;
        UpdatePageTitle();
        PlaceBlocks();
    }

    // ---- Links -----------------------------------------------------------------------------------------------------

    /// <summary>Opens an http or https address in the default browser.</summary>
    internal static void OpenLink(Uri uri)
    {
        if (uri.Scheme is not ("http" or "https")) return;
        if (OpenLinkOverride is { } open) { open(uri); return; }
        try { using Process? browser = Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true }); }
        catch (Win32Exception error) { MessageBox.Show("Odkaz se nepodařilo otevřít.\n\n" + error.Message, "Memoir", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
    }
}
