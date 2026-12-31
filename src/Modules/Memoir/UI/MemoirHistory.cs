using System.Text.RegularExpressions;
using RadimHub.Modules.Memoir.Data;

namespace RadimHub.Modules.Memoir.UI;

/// <summary>
/// The undo history of one page, kept in memory until the application ends. It holds every kind of change in the order it was
/// made. Typing and formatting are undone by the editor itself, step by step, as long as the same editor is open; the
/// history only remembers where the typing began and ended, and falls back to these two states when the editor is gone.
/// The steps change the shared notes, never a view.
/// </summary>
internal sealed class MemoirHistory(MemoirPage page, Action commit)
{
    internal const int Limit = 200;
    private readonly List<Step> _steps = [];
    private int _at;
    private bool _quiet;

    public bool CanUndo => _at > 0;
    public bool CanRedo => _at < _steps.Count || _at > 0 && _steps[_at - 1] is Typing { Partial: true };

    /// <summary>What a step did: the note to show, or the notes of a group step, and the other page it changed.</summary>
    public sealed record Result(MemoirNote? Note, MemoirPage? Other, IReadOnlyList<MemoirNote>? Group = null);

    private enum Outcome { Done, Partial, Skip }

    private abstract class Step(MemoirNote note)
    {
        public MemoirNote Note { get; } = note;
        public MemoirPage? Other { get; init; }
        public IReadOnlyList<MemoirNote>? Group { get; init; }
        public abstract Outcome Run(bool undo, NoteBlock? block);
        /// <summary>Another step follows, or this one is about to be undone: the state it ended in is final.</summary>
        public virtual void Close() { }
    }

    private sealed class Change(MemoirNote note, Func<bool> undo, Func<bool> redo) : Step(note)
    {
        public override Outcome Run(bool back, NoteBlock? block) => (back ? undo() : redo()) ? Outcome.Done : Outcome.Skip;
    }

    private sealed class Title(MemoirNote note, Func<bool> present) : Step(note)
    {
        private readonly string? _start = note.Title;
        private string? _end;
        public override void Close() => _end = Note.Title;
        public override Outcome Run(bool undo, NoteBlock? block)
        {
            string? title = undo ? _start : _end;
            if (!present() || Note.Title == title) return Outcome.Skip;
            Note.Title = title;
            return Outcome.Done;
        }
    }

    private sealed class Items(MemoirNote note, List<MemoirItem> before, Guid? typed, Func<bool> present) : Step(note)
    {
        private List<MemoirItem> _after = Copy(note.Items!);
        public Guid? Typed => typed;
        public void Update() => _after = Copy(Note.Items!);
        public override Outcome Run(bool undo, NoteBlock? block)
        {
            List<MemoirItem> items = undo ? before : _after;
            if (!present() || Same(items, Note.Items!)) return Outcome.Skip;
            Note.Items = Copy(items);
            Note.Text = MemoirNote.ItemsText(Note.Items);
            return Outcome.Done;
        }
    }

    private sealed class Cells(MemoirNote note, MemoirTable before, (int Row, int Column) typed, Func<bool> present) : Step(note)
    {
        private MemoirTable _after = note.Table!;
        public (int Row, int Column) Typed => typed;
        public void Update() => _after = Note.Table!;
        public override Outcome Run(bool undo, NoteBlock? block)
        {
            MemoirTable table = undo ? before : _after;
            if (!present() || table.Same(Note.Table!)) return Outcome.Skip;
            Note.Table = table;
            Note.Text = table.ToText();
            return Outcome.Done;
        }
    }

    private sealed class Typing(MemoirNote note, Func<bool> present) : Step(note)
    {
        private readonly string _startRtf = note.Rtf, _startText = note.Text;
        private string _endRtf = "", _endText = "";
        private bool _closed;
        /// <summary>The editor undid only a part of it: redo continues here.</summary>
        public bool Partial { get; private set; }
        public void Reopen() => _closed = Partial = false;
        public override void Close() { if (!_closed) (_endRtf, _endText, _closed) = (Note.Rtf, Note.Text, true); }

        public override Outcome Run(bool undo, NoteBlock? block)
        {
            if (!present()) return Outcome.Skip;
            Close();
            (string rtf, string text) = undo ? (_startRtf, _startText) : (_endRtf, _endText);
            if (block is null ? Note.Rtf == rtf && Note.Text == text : At(block, rtf, text)) { Partial = false; return Outcome.Skip; }
            if (block is not null && (undo ? block.Editor.CanUndo : block.Editor.CanRedo))
            {
                block.RunNative(undo);
                Partial = !At(block, rtf, text);
                return Partial ? Outcome.Partial : Outcome.Done;
            }
            (Note.Rtf, Note.Text, Partial) = (rtf, text, false);
            return Outcome.Done;
        }

        /// <summary>The editor shows this content; its colours depend on the theme and do not count.</summary>
        private static bool At(NoteBlock block, string rtf, string text)
        {
            if (block.Editor.Text != text.ReplaceLineEndings("\n")) return false;
            // The editor writes a loaded note in its own way, so the loaded content is compared in the form it had after loading.
            return Plain(block.Editor.Rtf ?? "") == Plain(rtf == block.BaseRtf ? block.LoadedRtf : rtf);
        }

        /// <summary>The text with colour keys in place of the numbers of the colour table.</summary>
        private static string Plain(string rtf)
        {
            Match table = Regex.Match(rtf, @"\{\\colortbl[^}]*\}");
            int[] colors = [.. table.Value.Split(';').SkipLast(1).Select(entry => Regex.Matches(entry, @"\d+") is { Count: 3 } rgb
                ? ColorTranslator.ToWin32(Color.FromArgb(int.Parse(rgb[0].Value), int.Parse(rgb[1].Value), int.Parse(rgb[2].Value))) : -1)];
            string Key(MemoirInk[] inks, string number) => int.Parse(number) is var index && index < colors.Length ? MemoirInk.KeyOf(inks, colors[index]) ?? "" : "";
            return Regex.Replace(table.Success ? rtf.Remove(table.Index, table.Length) : rtf, @"\\highlight(\d+)|\\cf(\d+)|[\r\n]", match =>
                match.Groups[1].Success ? "\\hl" + Key(MemoirInk.Highlights, match.Groups[1].Value) : match.Groups[2].Success ? "\\cf" + Key(MemoirInk.Texts, match.Groups[2].Value) : "");
        }
    }

    private Func<bool> Present(MemoirNote note) => () => page.Notes.Contains(note);
    internal static List<MemoirItem> Copy(IEnumerable<MemoirItem> items) => [.. items.Select(item => new MemoirItem { Id = item.Id, Text = item.Text, Done = item.Done })];
    private static bool Same(List<MemoirItem> a, List<MemoirItem> b) => a.Count == b.Count && a.Zip(b).All(pair => pair.First.Id == pair.Second.Id &&
        pair.First.Text == pair.Second.Text && pair.First.Done == pair.Second.Done);

    /// <summary>Changes made inside are not recorded (a part of another step).</summary>
    public void Quietly(Action run)
    {
        bool quiet = _quiet;
        _quiet = true;
        try { run(); } finally { _quiet = quiet; }
    }

    private Step? Top => _at > 0 ? _steps[_at - 1] : null;

    private void Push(Step step)
    {
        commit();
        Top?.Close();
        Truncate();
        _steps.Add(step);
        if (_steps.Count > Limit) _steps.RemoveAt(0);
        _at = _steps.Count;
    }

    private void Truncate() => _steps.RemoveRange(_at, _steps.Count - _at);

    /// <summary>The text or its formatting changed in an editor and is not committed yet: the note still holds the state before.</summary>
    public void Typed(MemoirNote note)
    {
        if (_quiet) return;
        if (Top is Typing top && top.Note == note) { Truncate(); top.Reopen(); }
        else Push(new Typing(note, Present(note)));
    }

    /// <summary>The title changed and is not committed yet.</summary>
    public void Titled(MemoirNote note)
    {
        if (_quiet) return;
        if (Top is Title top && top.Note == note) Truncate(); else Push(new Title(note, Present(note)));
    }

    /// <summary>The items of a checklist changed; typing in one item is one step.</summary>
    public void ItemsChanged(MemoirNote note, List<MemoirItem> before, Guid? typed)
    {
        if (_quiet) return;
        if (typed is not null && Top is Items top && top.Note == note && top.Typed == typed) { Truncate(); top.Update(); }
        else Push(new Items(note, before, typed, Present(note)));
    }

    /// <summary>
    /// The table of a note changed. Typing in one cell is one step; a change of its rows, columns or look belongs to the page,
    /// so it is not undone on Home.
    /// </summary>
    public void TableChanged(MemoirNote note, MemoirTable before, (int Row, int Column)? typed, bool shape)
    {
        if (_quiet) return;
        if (shape)
        {
            MemoirTable after = note.Table!;
            bool Put(MemoirTable table) { if (!page.Notes.Contains(note)) return false; (note.Table, note.Text) = (table, table.ToText()); return true; }
            Push(new Change(note, () => Put(before), () => Put(after)));
        }
        else if (typed is not null && Top is Cells top && top.Note == note && top.Typed == typed) { Truncate(); top.Update(); }
        else Push(new Cells(note, before, typed ?? (-1, -1), Present(note)));
    }

    /// <summary>A change of the page itself, already made. The functions return false when it no longer applies.</summary>
    public void Record(MemoirNote note, Func<bool> undo, Func<bool> redo, MemoirPage? other = null)
    {
        if (!_quiet) Push(new Change(note, undo, redo) { Other = other });
    }

    /// <summary>One change of several notes at once, already made. Returns the step for <see cref="IsLast"/>.</summary>
    public object? Record(IReadOnlyList<MemoirNote> notes, Func<bool> undo, Func<bool> redo, MemoirPage? other = null)
    {
        if (_quiet || notes.Count == 0) return null;
        Push(new Change(notes[0], undo, redo) { Other = other, Group = notes });
        return Top;
    }

    /// <summary>Nothing was changed, undone or repeated since this step.</summary>
    public bool IsLast(object? step) => step is not null && Top == step && _at == _steps.Count;

    public Result? Undo(Func<MemoirNote, NoteBlock?> open) => Run(undo: true, open);
    public Result? Redo(Func<MemoirNote, NoteBlock?> open) => Run(undo: false, open);
    /// <summary>
    /// Home shows single notes, not pages: a step runs only when it changed the content of this note. It stops at a step of
    /// another note and at a change of the page (a new, moved or deleted note).
    /// </summary>
    public Result? RunContent(NoteBlock block, bool undo) => Run(undo, _ => block, step => step.Note == block.Note && step is not Change);

    private Result? Run(bool undo, Func<MemoirNote, NoteBlock?> open, Func<Step, bool>? allowed = null)
    {
        commit();
        Result? result = null;
        Quietly(() =>
        {
            if (undo) Top?.Close();
            while (undo ? _at > 0 : CanRedo)
            {
                bool rest = !undo && Top is Typing { Partial: true };
                Step step = undo || rest ? Top! : _steps[_at];
                if (allowed?.Invoke(step) == false) return;
                Outcome outcome = step.Run(undo, open(step.Note));
                commit();
                if (undo && outcome != Outcome.Partial) _at--;
                if (!undo && !rest) _at++;
                if (outcome == Outcome.Skip) continue;
                result = new(step.Note, step.Other, step.Group);
                return;
            }
        });
        return result;
    }
}
