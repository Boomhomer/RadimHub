using System.Globalization;
using System.Runtime.InteropServices;

namespace RadimHub.Modules.Memoir.UI;

// The part of the Text Object Model of the rich edit control that Memoir uses. The order of the members is the order of the
// native interface, "Skip" stands for the ones that are never called.
#pragma warning disable IDE1006

[ComImport, Guid("8CC497C0-A1DF-11CE-8098-00AA0047BE5D"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
internal interface ITextDocument
{
    void SkipGetName(); ITextRange GetSelection(); void SkipGetStoryCount(); void SkipGetStoryRanges(); void SkipGetSaved(); void SkipSetSaved();
    void SkipGetDefaultTabStop(); void SkipSetDefaultTabStop(); void SkipNew(); void SkipOpen(); void SkipSave();
    int Freeze(); int Unfreeze(); void BeginEditCollection(); void EndEditCollection();
    [PreserveSig] int Undo(int count, out int done); [PreserveSig] int Redo(int count, out int done);
    ITextRange Range(int start, int end);
}

[ComImport, Guid("8CC497C2-A1DF-11CE-8098-00AA0047BE5D"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
internal interface ITextRange
{
    void SkipGetText(); void SkipSetText(); void SkipGetChar(); void SkipSetChar(); ITextRange GetDuplicate(); void SkipGetFormattedText(); void SkipSetFormattedText();
    int GetStart(); void SetStart(int value); int GetEnd(); void SetEnd(int value);
    ITextFont GetFont(); void SetFont(ITextFont value); ITextPara GetPara(); void SetPara(ITextPara value); int GetStoryLength(); void SkipGetStoryType();
    void Collapse(int start); int Expand(int unit);
}

[ComImport, Guid("8CC497C3-A1DF-11CE-8098-00AA0047BE5D"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
internal interface ITextFont
{
    ITextFont GetDuplicate(); void SetDuplicate(ITextFont value); void SkipCanChange(); void SkipIsEqual(); void SkipReset(); void SkipGetStyle(); void SkipSetStyle();
    void SkipGetAllCaps(); void SkipSetAllCaps(); void SkipGetAnimation(); void SkipSetAnimation(); int GetBackColor(); void SetBackColor(int value);
    int GetBold(); void SetBold(int value); void SkipGetEmboss(); void SkipSetEmboss(); int GetForeColor(); void SetForeColor(int value);
    void SkipGetHidden(); void SkipSetHidden(); void SkipGetEngrave(); void SkipSetEngrave(); int GetItalic(); void SetItalic(int value);
    void SkipGetKerning(); void SkipSetKerning(); void SkipGetLanguage(); void SkipSetLanguage(); void SkipGetName(); void SkipSetName();
    void SkipGetOutline(); void SkipSetOutline(); void SkipGetPosition(); void SkipSetPosition(); void SkipGetProtected(); void SkipSetProtected();
    void SkipGetShadow(); void SkipSetShadow(); float GetSize(); void SetSize(float value); void SkipGetSmallCaps(); void SkipSetSmallCaps();
    void SkipGetSpacing(); void SkipSetSpacing(); void SkipGetStrikeThrough(); void SkipSetStrikeThrough(); void SkipGetSubscript(); void SkipSetSubscript();
    void SkipGetSuperscript(); void SkipSetSuperscript(); int GetUnderline(); void SetUnderline(int value);
}

[ComImport, Guid("8CC497C4-A1DF-11CE-8098-00AA0047BE5D"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
internal interface ITextPara
{
    void SkipGetDuplicate(); void SkipSetDuplicate(); void SkipCanChange(); void SkipIsEqual(); void SkipReset(); void SkipGetStyle(); void SkipSetStyle();
    int GetAlignment(); void SetAlignment(int value); void SkipGetHyphenation(); void SkipSetHyphenation(); void SkipGetFirstLineIndent();
    void SkipGetKeepTogether(); void SkipSetKeepTogether(); void SkipGetKeepWithNext(); void SkipSetKeepWithNext(); float GetLeftIndent();
    void SkipGetLineSpacing(); void SkipGetLineSpacingRule(); void SkipGetListAlignment(); void SkipSetListAlignment(); void SkipGetListLevel(); void SkipSetListLevel();
    int GetListStart(); void SetListStart(int value); float GetListTab(); void SetListTab(float value); int GetListType(); void SetListType(int value);
    void SkipGetNoLineNumber(); void SkipSetNoLineNumber(); void SkipGetPageBreak(); void SkipSetPageBreak(); void SkipGetRightIndent(); void SkipSetRightIndent();
    void SetIndents(float first, float left, float right);
}
#pragma warning restore IDE1006

/// <summary>The three text levels of a note.</summary>
internal enum TextLevel { Text, Subheading, Heading }

/// <summary>The formatting of the selected text; null means that the selection mixes several values.</summary>
internal sealed record TextState(TextLevel? Level, float? Size, bool? Bold, bool? Italic, bool? Underline, string? Color, string? Highlight, int? List, int? Alignment);

/// <summary>
/// Formatting of one rich text editor. Every command changes only its own property and leaves the rest of a mixed selection
/// alone, and is one step of the editor's native undo. Colours are keys of <see cref="MemoirInk"/>: a change of the theme
/// repaints them in place without touching the undo history, the selection or the scroll position.
/// </summary>
internal sealed class RichText(RichTextBox box)
{
    internal const float BodySize = 10.5f, SubheadingSize = 13f, HeadingSize = 18f;
    internal const int Bullets = 1, Numbers = 0x20002;
    private const int On = -1, Mixed = -9999999, Auto = -9999997, Suspend = -9999995, Resume = -9999994, CharFormat = 13, Paragraph = 4;
    private const float ListIndent = 18;
    private ITextDocument? _document;
    private nint _handle;

    [DllImport("user32.dll")] private static extern nint SendMessage(nint window, int message, nint wParam, out nint lParam);
    [DllImport("user32.dll")] private static extern nint SendMessage(nint window, int message, nint wParam, nint lParam);

    private ITextDocument Document
    {
        get
        {
            if (_document is not null && _handle == box.Handle) return _document;
            _handle = box.Handle;
            SendMessage(_handle, 0x43C, 0, out nint pointer); // EM_GETOLEINTERFACE
            try { return _document = (ITextDocument)Marshal.GetObjectForIUnknown(pointer); }
            finally { Marshal.Release(pointer); }
        }
    }

    /// <summary>The next typed text starts a new undo step.</summary>
    public void EndTyping() { if (box.IsHandleCreated) SendMessage(box.Handle, 0x458, 0, 0); } // EM_STOPGROUPTYPING

    private void Edit(Action<ITextRange> change)
    {
        ITextDocument document = Document;
        document.BeginEditCollection();
        try { change(document.GetSelection()); }
        finally { document.EndEditCollection(); }
    }

    /// <summary>The paragraphs the selection touches.</summary>
    private static ITextRange Paragraphs(ITextRange selection)
    {
        ITextRange range = selection.GetDuplicate();
        range.Expand(Paragraph);
        return range;
    }

    private static bool? Flag(int value) => value == Mixed ? null : value != 0;

    public TextState State()
    {
        ITextRange selection = Document.GetSelection();
        ITextFont font = selection.GetFont();
        ITextPara para = selection.GetPara();
        float size = font.GetSize();
        int list = para.GetListType(), alignment = para.GetAlignment(), color = font.GetForeColor(), back = font.GetBackColor();
        bool? bold = Flag(font.GetBold());
        TextLevel? level = size <= 0 ? null : size >= HeadingSize - .1f ? TextLevel.Heading : size >= SubheadingSize - .1f && bold == true ? TextLevel.Subheading : TextLevel.Text;
        return new(level, size > 0 ? size : null, bold, Flag(font.GetItalic()), Flag(font.GetUnderline()),
            color == Mixed ? null : MemoirInk.KeyOf(MemoirInk.Texts, color) ?? "", back == Mixed ? null : MemoirInk.KeyOf(MemoirInk.Highlights, back) ?? "",
            list == Mixed ? null : list & 0xFFFF, alignment == Mixed ? null : alignment);
    }

    public void Toggle(FontStyle style) => Edit(selection =>
    {
        ITextFont font = selection.GetFont();
        if (style == FontStyle.Bold) font.SetBold(font.GetBold() == On ? 0 : On);
        if (style == FontStyle.Italic) font.SetItalic(font.GetItalic() == On ? 0 : On);
        if (style == FontStyle.Underline) font.SetUnderline(font.GetUnderline() is 0 or Mixed ? 1 : 0);
    });

    public void SetSize(float size) => Edit(selection => selection.GetFont().SetSize(size));

    /// <summary>The level belongs to whole paragraphs: size and weight, nothing else.</summary>
    public void SetLevel(TextLevel level) => Edit(selection =>
    {
        void Apply(ITextFont font)
        {
            font.SetSize(level switch { TextLevel.Heading => HeadingSize, TextLevel.Subheading => SubheadingSize, _ => BodySize });
            font.SetBold(level == TextLevel.Text ? 0 : On);
        }
        Apply(Paragraphs(selection).GetFont());
        if (selection.GetStart() == selection.GetEnd()) Apply(selection.GetFont()); // the text typed next in an empty paragraph
    });

    /// <summary>A key of <see cref="MemoirInk.Texts"/>, or null for the text colour of the theme.</summary>
    public void SetColor(string? key, MemoirPalette palette) => Edit(selection => selection.GetFont().SetForeColor(MemoirInk.Native(MemoirInk.Texts, key, palette) ?? Win32(palette.Text)));

    /// <summary>A key of <see cref="MemoirInk.Highlights"/>, or null for none.</summary>
    public void SetHighlight(string? key, MemoirPalette palette) => Edit(selection => selection.GetFont().SetBackColor(MemoirInk.Native(MemoirInk.Highlights, key, palette) ?? Auto));

    /// <summary>Bullets or numbers on the selected paragraphs; 0 removes the list.</summary>
    public void SetList(int type) => Edit(selection =>
    {
        ITextPara para = selection.GetPara();
        para.SetListType(type);
        if (type == Numbers) para.SetListStart(1);
        if (type != 0) para.SetListTab(ListIndent);
        para.SetIndents(type == 0 ? 0 : -ListIndent, type == 0 ? 0 : ListIndent, 0);
    });

    public void ToggleList(int type) => SetList(State().List == (type & 0xFFFF) ? 0 : type);

    /// <summary>0 left, 1 centre, 2 right.</summary>
    public void SetAlignment(int alignment) => Edit(selection => selection.GetPara().SetAlignment(alignment));

    private static int Win32(Color color) => ColorTranslator.ToWin32(color);

    /// <summary>
    /// Shows the text in the colours of the theme: a colour of the palette in the variant of the theme, every other one (also
    /// the ones older versions stored) as plain text. It is no edit, so the undo history neither records nor loses anything.
    /// </summary>
    public void Repaint(MemoirPalette palette)
    {
        ITextDocument document = Document;
        document.Undo(Suspend, out _);
        document.Freeze();
        try
        {
            int text = Win32(palette.Text), position = 0;
            if (box.TextLength == 0) { document.GetSelection().GetFont().SetForeColor(text); return; }
            int length = document.Range(0, 0).GetStoryLength();
            while (position < length)
            {
                ITextRange run = document.Range(position, position);
                run.Expand(CharFormat);
                int end = run.GetEnd();
                if (end <= position) break;
                ITextFont font = run.GetFont();
                int color = font.GetForeColor(), back = font.GetBackColor();
                int wanted = MemoirInk.Native(MemoirInk.Texts, MemoirInk.KeyOf(MemoirInk.Texts, color), palette) ?? text;
                int highlight = MemoirInk.Native(MemoirInk.Highlights, MemoirInk.KeyOf(MemoirInk.Highlights, back), palette) ?? Auto;
                if (color != wanted) font.SetForeColor(wanted);
                if (back != highlight) font.SetBackColor(highlight);
                position = end;
            }
        }
        finally
        {
            document.Unfreeze();
            document.Undo(Resume, out _);
        }
    }

    /// <summary>The http or https address at a character of the text, without the punctuation of the sentence around it.</summary>
    public static Uri? LinkAt(string text, int index)
    {
        if (index < 0 || index >= text.Length || char.IsWhiteSpace(text[index])) return null;
        int start = index, end = index;
        while (start > 0 && !char.IsWhiteSpace(text[start - 1])) start--;
        while (end < text.Length && !char.IsWhiteSpace(text[end])) end++;
        string word = text[start..end];
        int scheme = CultureInfo.InvariantCulture.CompareInfo.IndexOf(word, "http", CompareOptions.OrdinalIgnoreCase);
        if (scheme < 0 || index < start + scheme) return null;
        word = word[scheme..].TrimEnd('.', ',', ';', ':', '!', '?', ')', ']', '}', '"', '\'', '“', '”', '»', '>');
        return index < start + scheme + word.Length && Uri.TryCreate(word, UriKind.Absolute, out Uri? uri) && uri.Scheme is "http" or "https" && uri.Host.Length > 0 ? uri : null;
    }
}

/// <summary>One colour of the fixed palette for text and highlights, readable in both themes.</summary>
internal sealed record MemoirInk(string Key, string Name, int Light, int Dark)
{
    public static readonly MemoirInk[] Texts =
    [
        new("red", "Červená", 0xB42318, 0xFF9A8F), new("orange", "Oranžová", 0x934A00, 0xFFB870), new("green", "Zelená", 0x2F6B12, 0xA5DB6B),
        new("blue", "Modrá", 0x1D56B0, 0x8CC4FF), new("purple", "Fialová", 0x6B3FB5, 0xC9AEFF), new("gray", "Šedá", 0x52617C, 0xAFBBD3)
    ];

    public static readonly MemoirInk[] Highlights =
    [
        new("yellow", "Žluté", 0xFFF0A8, 0x5B4A12), new("green", "Zelené", 0xD3EDB8, 0x2F4F1C), new("blue", "Modré", 0xCFE5FF, 0x1F4673),
        new("pink", "Růžové", 0xFFD6E7, 0x632C49), new("orange", "Oranžové", 0xFFDDB8, 0x66401A)
    ];

    public Color For(MemoirPalette palette) => Color.FromArgb(255, Color.FromArgb(OnDark(palette) ? Dark : Light));

    /// <summary>High contrast keeps the colours of the user in the variant that suits the system background.</summary>
    private static bool OnDark(MemoirPalette palette) => palette.Page.GetBrightness() < .5f;

    /// <summary>The key of a native colour in either theme, or null for a colour outside the palette.</summary>
    public static string? KeyOf(MemoirInk[] inks, int native)
    {
        if (native < 0) return null;
        int rgb = ColorTranslator.FromWin32(native).ToArgb() & 0xFFFFFF;
        return inks.FirstOrDefault(ink => ink.Light == rgb || ink.Dark == rgb)?.Key;
    }

    public static int? Native(MemoirInk[] inks, string? key, MemoirPalette palette) =>
        inks.FirstOrDefault(ink => ink.Key == key) is { } ink ? ColorTranslator.ToWin32(ink.For(palette)) : null;
}
