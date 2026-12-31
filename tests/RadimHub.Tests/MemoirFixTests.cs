using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using RadimHub.Core;
using RadimHub.Modules.Memoir.Data;
using RadimHub.Modules.Memoir.UI;
using RadimHub.Shell;
using RadimHub.Shell.UI;
using ComDataObject = System.Runtime.InteropServices.ComTypes.IDataObject;

/// <summary>
/// Memoir 0.2.1: the fixes after the independent review (docs/MEMOIR_0_2_1_PLAN.md). Synthetic data in temporary
/// directories only; the clipboard of the user is put back after the paste tests.
/// </summary>
internal static partial class RadimNexusTests
{
    private const Keys UndoKey = Keys.Control | Keys.Z, RedoKey = Keys.Control | Keys.Y, RedoShiftKey = Keys.Control | Keys.Shift | Keys.Z;

    internal static void RegisterMemoirFixes(Action<string, Action> run, string? screenshots)
    {
        run("MEM-021-1: Enter inside a checklist item is one undo step and no later typing loses the text", ChecklistSplit);
        run("MEM-021-1: Enter with 500 items changes nothing, a selected text included", ChecklistSplitLimit);
        run("MEM-021-2: undo on Home and redo in Memoir – text, title and checklist, all three shortcuts", HomeUndoContinues);
        run("MEM-021-2: undo on Home never changes another note of the page", HomeUndoOtherNote);
        run("MEM-021-2: repeated undo on Home neither removes nor moves a new pinned note", HomeUndoKeepsNote);
        run("MEM-021-3: a change of the title keeps the stored text and formatting", TitleKeepsText);
        run("MEM-021-3: a note with a cut rich text opens with its plain text", DamagedTextOpens);
        run("MEM-021-4: a new note beyond the edge of the board fits in and Memoir still saves", NewNoteAtEdge);
        run("MEM-021-5: every way of pasting inserts plain text only, dropping is refused", PastePlainOnly);
        if (screenshots is not null) run("MEM-021: capture Home and a checklist after the fixes", () => MemoirFixShots(screenshots));
    }

    private static void Letters(Control target, string text)
    {
        foreach (char letter in text) SendMessage(target.Handle, 0x102, letter, 0);
        UiEvents();
    }

    // ---- 1: checklist ----------------------------------------------------------------------------------------------

    private static void ChecklistSplit()
    {
        using var f = OnPage("A");
        MemoirWorkspace ws = f.Workspace;
        NoteBlock block = ws.AddNote(NoteKind.Checklist)!;
        ChecklistView list = block.List!;
        string Now() => Rows(block.Note);
        void Is(string expected, string step) => Check(Now() == expected, $"{step}: {Now()} instead of {expected}");
        // Just written: the writing stays a step of its own.
        Letters(list.Box, "Drevo");
        list.Edit(0, 2); Press(list.Box, Keys.Enter);
        Is("Dr|evo", "Split");
        Check(list.Editing && list.Row == 1 && list.Box.Text == "evo" && list.Box.SelectionStart == 0, "The caret is not at the second part");
        ws.RunKey(UndoKey); UiEvents(); Is("Drevo", "One undo");
        ws.RunKey(RedoKey); UiEvents(); Is("Dr|evo", "One redo");
        ws.RunKey(UndoKey); UiEvents(); Is("Drevo", "Undo again");
        list.Edit(0); Letters(list.Box, "!");
        Is("Drevo!", "Writing after the undo");
        Press(list.Box, Keys.Escape);
        ws.RunKey(UndoKey); UiEvents();
        Check(!Now().Contains("Dr|", StringComparison.Ordinal) && Now() is "Drevo" or "", "Undo after the writing: " + Now());
        ws.RunKey(RedoKey); UiEvents(); Is("Drevo!", "Redo of the writing");

        // Writing on in the second part is undone alone, then the split.
        list.Edit(0, 2); Press(list.Box, Keys.Enter); Letters(list.Box, "x");
        Is("Dr|xevo!", "Writing in the second part");
        ws.RunKey(UndoKey); UiEvents(); Is("Dr|evo!", "Undo of the writing in the second part");
        ws.RunKey(UndoKey); UiEvents(); Is("Drevo!", "Undo of the split");
        // A selected text is replaced by the split, in the same step.
        list.Edit(0, 2); list.Box.Select(2, 2); Press(list.Box, Keys.Enter);
        Is("Dr|o!", "Split of a selection");
        ws.RunKey(UndoKey); UiEvents(); Is("Drevo!", "Undo of the split of a selection");
        // At the start there is nothing to split off: the item, its tick and the history stay.
        Press(list.Box, Keys.Escape); list.Select(0); list.Toggle(0);
        Guid id = block.Note.Items![0].Id;
        list.Edit(0, 0); Press(list.Box, Keys.Enter);
        Check(Now() == "+Drevo!" && block.Note.Items!.Single().Id == id, "Enter at the start: " + Now());
        ws.RunKey(UndoKey); UiEvents(); Is("Drevo!", "Undo after Enter at the start");
        // At the end a new item follows, as before.
        list.Edit(0); Press(list.Box, Keys.Enter); Letters(list.Box, "Okapy"); Press(list.Box, Keys.Escape);
        Is("Drevo!|Okapy", "Enter at the end");
        Check(ws.Flush(), "Save");
    }

    private static void ChecklistSplitLimit()
    {
        using var f = OnPage("A");
        MemoirWorkspace ws = f.Workspace;
        NoteBlock block = ws.AddNote(NoteKind.Checklist)!;
        ChecklistView list = block.List!;
        Press(list.Box, Keys.Escape);
        block.Note.Items!.Clear();
        for (int i = 0; i < MemoirDocument.MaxItems; i++) block.Note.Items.Add(new() { Text = "Drevo" });
        list.Relayout();
        string before = Rows(block.Note);
        list.Edit(3, 2); Press(list.Box, Keys.Enter);
        Check(Rows(block.Note) == before && list.Box.Text == "Drevo" && list.Box.SelectionStart == 2, "Enter at the limit changed the item: " + block.Note.Items[3].Text);
        list.Box.Select(1, 3); Press(list.Box, Keys.Enter);
        Check(Rows(block.Note) == before && list.Box.SelectionLength == 3, "Enter at the limit deleted the selection: " + block.Note.Items[3].Text);
    }

    // ---- 2: undo on Home -------------------------------------------------------------------------------------------

    /// <summary>A page with two pinned texts and a pinned checklist, the first note with a title.</summary>
    private static MemoirDocument PinnedDocument()
    {
        var page = new MemoirPage { Title = "Stránka", Mode = PageMode.Page, Modified = DateTimeOffset.Now };
        page.Notes.Add(new() { Title = "Nadpis", Text = "první", X = 24, Y = 24, Width = 300, Height = 180, Pinned = true });
        page.Notes.Add(new() { Text = "druhá", X = 24, Y = 224, Width = 300, Height = 180, Pinned = true });
        page.Notes.Add(new() { Kind = NoteKind.Checklist, X = 24, Y = 424, Width = 300, Height = 180, Pinned = true, Items = [new() { Text = "Drevo" }, new() { Text = "Okapy" }] });
        var document = new MemoirDocument();
        document.Notebooks.Add(new MemoirNotebook { Name = "Blok", Pages = { page } });
        MemoirDocument.DeriveTexts(document);
        return document;
    }

    private static NoteBlock OnHome(NotesFixture f, MemoirNote note) { f.ShowHome(); return f.Board.Blocks.Single(block => block.Note == note); }
    private static NoteBlock InMemoir(NotesFixture f, MemoirNote note) { f.ShowWorkspace(); return f.Workspace!.Blocks.Single(block => block.Note == note); }

    /// <summary>
    /// A key as the message loop delivers it: first the shortcuts of the parents, then the control. No other message comes
    /// in between, because real input (a move of the mouse) would reset the simulated modifiers.
    /// </summary>
    private static void HomeKey(Control focused, Keys keys)
    {
        focused.Focus(); UiEvents();
        int system = (keys & (Keys.Alt | Keys.Control)) == Keys.Alt ? 4 : 0; // WM_SYSKEYDOWN
        WithModifiers(keys & Keys.Modifiers, () =>
        {
            var down = Message.Create(focused.Handle, 0x100 + system, (int)(keys & Keys.KeyCode), 1);
            Check(Control.ModifierKeys == (keys & Keys.Modifiers), "Modifiers " + Control.ModifierKeys);
            if (!focused.PreProcessMessage(ref down)) SendMessage(focused.Handle, (uint)down.Msg, down.WParam, down.LParam);
            if (!focused.IsDisposed) SendMessage(focused.Handle, (uint)(0x101 + system), (int)(keys & Keys.KeyCode), 1);
        });
        UiEvents();
    }

    private static void WithModifiers(Keys modifiers, Action run)
    {
        var saved = new byte[256];
        Check(GetKeyboardState(saved), "Keyboard state");
        var state = new byte[256];
        if ((modifiers & Keys.Control) != 0) state[0x11] = state[0xA2] = 0x80;
        if ((modifiers & Keys.Shift) != 0) state[0x10] = state[0xA0] = 0x80;
        if ((modifiers & Keys.Alt) != 0) state[0x12] = state[0xA4] = 0x80;
        Check(SetKeyboardState(state), "Keyboard state");
        try { run(); } finally { SetKeyboardState(saved); }
    }

    private static void HomeUndoContinues()
    {
        foreach (Keys redo in new[] { RedoKey, RedoShiftKey })
        {
            using var f = new NotesFixture(PinnedDocument());
            MemoirNote[] notes = [.. f.Workspace!.Document.Notebooks[0].Pages[0].Notes];
            string All() { f.Module.Session!.CommitAll(); return string.Join(";", notes.Select(note => $"{note.Title}/{note.Text.TrimEnd()}/{(note.Items is null ? "" : Rows(note))}")); }
            string start = All();

            // Text: written on Home, undone there, repeated in Memoir, undone in Memoir, repeated on Home.
            NoteBlock card = OnHome(f, notes[0]);
            Color ink = card.Editor.ForeColor;
            card.Editor.Focus(); card.Editor.Select(card.Editor.TextLength, 0); Letters(card.Editor, " text");
            string typed = All();
            Check(typed != start, "Nothing written");
            for (int i = 0; i < 10 && All() != start; i++) HomeKey(card.Editor, UndoKey);
            Check(All() == start && card.Editor.Text == "první", "Undo of a text on Home: " + All());
            HomeKey(card.Editor, UndoKey); // nothing more
            Check(All() == start, "More to undo on Home: " + All());
            InMemoir(f, notes[0]);
            Check(f.Workspace.RunHistory(undo: false) && All() == typed, "Redo of a Home text in Memoir: " + All());
            Check(f.Workspace.RunHistory(undo: true) && All() == start, "Undo in Memoir: " + All());
            card = OnHome(f, notes[0]);
            HomeKey(card.Editor, redo);
            Check(All() == typed && card.Editor.Text == "první text", $"Redo ({redo}) of a text on Home: {All()}");
            // Formatting has no text of its own; it goes the same way. Every step keeps the colours of the theme.
            card.Editor.Select(0, 3); card.ToggleStyle(FontStyle.Bold); UiEvents();
            HomeKey(card.Editor, UndoKey); card.Editor.Select(0, 3);
            Check(!card.Editor.SelectionFont!.Bold && All() == typed, "Undo of formatting on Home");
            HomeKey(card.Editor, redo); card.Editor.Select(0, 3);
            Check(card.Editor.SelectionFont!.Bold && card.Editor.SelectionColor.ToArgb() == MemoirPalette.For(true).Text.ToArgb(), $"Redo of formatting on Home ({redo}), colour {card.Editor.SelectionColor}");

            // Undone only in part on Home: redo continues from there, on Home and in Memoir.
            string before = All();
            card.Format.EndTyping(); card.Editor.Select(card.Editor.TextLength, 0); Letters(card.Editor, "1");
            card.Format.EndTyping(); Letters(card.Editor, "2");
            HomeKey(card.Editor, UndoKey);
            Check(card.Editor.Text == "první text1", "Part of the writing: " + card.Editor.Text);
            HomeKey(card.Editor, redo);
            Check(card.Editor.Text == "první text12", $"Redo of a part on Home ({redo}): {card.Editor.Text}");
            HomeKey(card.Editor, UndoKey); InMemoir(f, notes[0]);
            Check(f.Workspace.RunHistory(undo: false) && notes[0].Text.TrimEnd() == "první text12", "Redo of a part in Memoir: " + notes[0].Text);

            // Title.
            card = OnHome(f, notes[0]);
            before = All();
            card.TitleBox.Focus(); card.TitleBox.Select(card.TitleBox.TextLength, 0); Letters(card.TitleBox, " nový");
            string titled = All();
            Check(titled != before && card.TitleBox.Text == "Nadpis nový", "Title not written");
            HomeKey(card.TitleBox, UndoKey);
            Check(All() == before && card.TitleBox.Text == "Nadpis", "Undo of a title on Home: " + All());
            InMemoir(f, notes[0]);
            Check(f.Workspace.RunHistory(undo: false) && All() == titled, "Redo of a Home title in Memoir: " + All());
            f.Workspace.RunHistory(undo: true);
            card = OnHome(f, notes[0]);
            HomeKey(card.TitleBox, redo);
            Check(All() == titled && card.TitleBox.Text == "Nadpis nový" && card.ContainsFocus, $"Redo of a title on Home ({redo}): {All()}");

            // Checklist.
            card = OnHome(f, notes[2]);
            before = All();
            card.List!.Edit(0); Letters(card.List.Box, "!");
            string ticked = All();
            HomeKey(card.List.Box, UndoKey);
            Check(All() == before && card.List.Box.Text == "Drevo", "Undo of an item on Home: " + All());
            InMemoir(f, notes[2]);
            Check(f.Workspace.RunHistory(undo: false) && All() == ticked, "Redo of a Home item in Memoir: " + All());
            f.Workspace.RunHistory(undo: true);
            card = OnHome(f, notes[2]);
            HomeKey(card.List!, redo);
            Check(All() == ticked, $"Redo of an item on Home ({redo}): {All()}");
            Check(f.Module.Session!.Flush() && MemoirDocument.FromJson(File.ReadAllBytes(f.File)).Notebooks[0].Pages[0].Notes[2].Items![0].Text == "Drevo!", "Save");
        }
    }

    private static void HomeUndoOtherNote()
    {
        using var f = new NotesFixture(PinnedDocument());
        MemoirNote[] notes = [.. f.Workspace!.Document.Notebooks[0].Pages[0].Notes];
        NoteBlock first = OnHome(f, notes[0]), second = OnHome(f, notes[1]);
        void Write(NoteBlock block, string text) { block.Editor.Focus(); block.Editor.Select(block.Editor.TextLength, 0); Letters(block.Editor, text); }
        Write(first, " A"); Write(second, " B");
        string State() { f.Module.Session!.CommitAll(); return notes[0].Text.TrimEnd() + "|" + notes[1].Text.TrimEnd(); }
        Check(State() == "první A|druhá B", "Writing: " + State());
        // The last step belongs to the second note: in the first one nothing happens, neither in the editor itself.
        foreach (Keys key in new[] { UndoKey, RedoKey, RedoShiftKey }) HomeKey(first.Editor, key);
        HomeKey(first.TitleBox, UndoKey);
        Check(State() == "první A|druhá B", "Undo in the first card: " + State());
        for (int i = 0; i < 6; i++) HomeKey(second.Editor, UndoKey);
        Check(State() == "první A|druhá", "Undo in the second card went on to the first: " + State());
        HomeKey(first.Editor, RedoKey);
        Check(State() == "první A|druhá", "Redo in the first card: " + State());
        for (int i = 0; i < 6; i++) HomeKey(first.Editor, UndoKey);
        Check(State() == "první|druhá", "Undo in the first card: " + State());
        HomeKey(second.Editor, RedoKey);
        Check(State() == "první|druhá", "Redo in the second card repeated the first: " + State());
        for (int i = 0; i < 6; i++) HomeKey(first.Editor, RedoShiftKey);
        Check(State() == "první A|druhá", "Redo in the first card went on to the second: " + State());
        HomeKey(second.Editor, RedoShiftKey);
        Check(State() == "první A|druhá B", "Redo in the second card: " + State());
        // Read-only: the shortcut does nothing.
        using (f.Module.TryFreezeForRestore())
        {
            HomeKey(second.Editor, UndoKey);
            Check(second.Editor.Text == "druhá B", "Undo during a restore");
        }
    }

    private static void HomeUndoKeepsNote()
    {
        using var f = new NotesFixture(PinnedDocument());
        MemoirWorkspace ws = f.Workspace!;
        MemoirPage page = ws.CurrentPage!;
        MemoirNote note = ws.AddNote(NoteKind.Text)!.Note;
        ws.TogglePin(ws.Blocks.Single(block => block.Note == note));
        Letters(InMemoir(f, note).Editor, "nová");
        ws.MoveNote(ws.Blocks.Single(block => block.Note == note), 0);
        NoteBlock card = OnHome(f, note);
        card.Editor.Focus(); card.Editor.Select(card.Editor.TextLength, 0); Letters(card.Editor, " doma");
        for (int i = 0; i < 12; i++) HomeKey(card.Editor, UndoKey);
        Check(page.Notes.IndexOf(note) == 0 && note.Pinned && f.Board.Blocks.Contains(card) && !card.IsDisposed, "Undo on Home moved or removed the note");
        Check(card.Editor.Text == "nová", "Undo on Home: " + card.Editor.Text);
        for (int i = 0; i < 12; i++) HomeKey(card.Editor, RedoKey);
        Check(card.Editor.Text == "nová doma" && page.Notes.IndexOf(note) == 0, "Redo on Home: " + card.Editor.Text);
        // In Memoir the same history still goes through every change.
        InMemoir(f, note);
        for (int i = 0; i < 20 && ws.RunHistory(undo: true); i++) UiEvents();
        Check(!page.Notes.Contains(note) && page.Notes.Count == 3, "Undo in Memoir stopped early");
        for (int i = 0; i < 20 && ws.RunHistory(undo: false); i++) UiEvents();
        Check(page.Notes.IndexOf(note) == 0 && note.Text.TrimEnd() == "nová doma" && ws.Flush(), "Redo in Memoir: " + note.Text);
    }

    // ---- 3: title --------------------------------------------------------------------------------------------------

    private static void TitleKeepsText()
    {
        // A colour outside the palette (older versions stored it) and a content the editor cannot read.
        const string colored = @"{\rtf1\ansi\deff0{\fonttbl{\f0 Segoe UI;}}{\colortbl ;\red1\green2\blue3;}\f0\fs21\cf1 barevn\'fd\b  text\b0\par}";
        const string broken = "not a rich text";
        MemoirDocument document = PinnedDocument();
        List<MemoirNote> notes = document.Notebooks[0].Pages[0].Notes;
        (notes[0].Rtf, notes[0].Text) = (colored, "barevný text");
        (notes[1].Rtf, notes[1].Text, notes[1].Title) = (broken, "nečitelné", "Druhý");
        using var f = new NotesFixture(document);
        MemoirWorkspace ws = f.Workspace!;
        MemoirNote first = ws.CurrentPage!.Notes[0], second = ws.CurrentPage.Notes[1];
        void Title(NoteBlock block, string text) { block.TitleBox.Focus(); block.TitleBox.Select(block.TitleBox.TextLength, 0); Letters(block.TitleBox, text); f.Module.Session!.CommitAll(); }
        void Kept(string step) => Check(first.Rtf == colored && first.Text == "barevný text" && second.Rtf == broken && second.Text == "nečitelné", $"{step}: {first.Rtf} | {second.Rtf}");
        Kept("Opening");
        Title(InMemoir(f, first), "1"); Title(InMemoir(f, second), "2"); Kept("Title in Memoir");
        Check(first.Title == "Nadpis1" && second.Title == "Druhý2", "Titles");
        Title(OnHome(f, first), "3"); Title(OnHome(f, second), "4"); Kept("Title on Home");
        InMemoir(f, second); ws.RunHistory(undo: true); ws.RunHistory(undo: true); Kept("Undo of the titles");
        ws.RunHistory(undo: false); ws.RunHistory(undo: false); Kept("Redo of the titles");
        Check(first.Title == "Nadpis13" && second.Title == "Druhý24" && ws.Flush(), "Titles after redo: " + first.Title + " " + second.Title);
        MemoirNote saved = MemoirDocument.FromJson(File.ReadAllBytes(f.File)).Notebooks[0].Pages[0].Notes[0];
        Check(saved.Rtf == colored && saved.Title == "Nadpis13", "Saved: " + saved.Rtf);

        // A real change is written: formatting without another text, its undo, and a text together with a title.
        NoteBlock card = OnHome(f, first);
        card.Editor.Select(0, 3); card.ToggleStyle(FontStyle.Italic); f.Module.Session!.CommitAll();
        Check(first.Rtf.Contains(@"\i", StringComparison.Ordinal) && first.Rtf != colored, "Formatting alone was not stored");
        HomeKey(card.Editor, UndoKey); f.Module.Session.CommitAll();
        Check(!first.Rtf.Contains(@"\i ", StringComparison.Ordinal) && !first.Rtf.Contains(@"\i\", StringComparison.Ordinal), "Undo of formatting was not stored: " + first.Rtf);
        card.Editor.Focus(); card.Editor.Select(card.Editor.TextLength, 0); Letters(card.Editor, " dal"); Title(card, "5");
        Check(first.Text.TrimEnd() == "barevný text dal" && first.Rtf.Contains(" dal", StringComparison.Ordinal) && first.Title == "Nadpis135", "Text with a title: " + first.Text);
        // A title typed in one view never hides a text changed meanwhile in the other one.
        NoteBlock open = InMemoir(f, first);
        open.TitleBox.Focus(); open.TitleBox.Select(open.TitleBox.TextLength, 0); Letters(open.TitleBox, "6");
        (first.Rtf, first.Text) = ("", "odjinud");
        f.Module.Session.CommitAll(); ws.RefreshNotes();
        Check(first.Title == "Nadpis1356" && first.Text == "odjinud" && open.Editor.Text == "odjinud", "Text changed elsewhere: " + first.Text + " / " + open.Editor.Text);
    }

    private static void DamagedTextOpens()
    {
        const string cut = @"{\rtf1 broken";
        MemoirDocument document = PinnedDocument();
        MemoirNote note = document.Notebooks[0].Pages[0].Notes[0];
        (note.Rtf, note.Text) = (cut, "nečitelné");
        using var f = new NotesFixture(document);
        note = f.Workspace!.CurrentPage!.Notes[0];
        foreach (bool home in new[] { false, true })
        {
            NoteBlock block = home ? OnHome(f, note) : InMemoir(f, note);
            Check(block.Editor.Text == "nečitelné", "Plain text not shown: " + block.Editor.Text);
            block.TitleBox.Focus(); block.TitleBox.Select(block.TitleBox.TextLength, 0); Letters(block.TitleBox, "1"); f.Module.Session!.CommitAll();
            Check(note.Rtf == cut && note.Text == "nečitelné", "The title rewrote the text: " + note.Rtf);
        }
        Check(note.Title == "Nadpis11" && f.Module.Session!.Flush(), "Title: " + note.Title);
    }

    // ---- 4: the edge of the board ----------------------------------------------------------------------------------

    private static void NewNoteAtEdge()
    {
        using var f = OnPage("A");
        MemoirWorkspace ws = f.Workspace;
        ws.SetMode(PageMode.Board);
        MemoirNote edge = ws.Blocks[0].Note;
        (edge.X, edge.Y, edge.Width, edge.Height) = (MemoirDocument.MaxPosition, MemoirDocument.MaxPosition, MemoirDocument.MaxSize, MemoirDocument.MaxSize);
        ws.RefreshNotes(); ws.OpenPage(ws.CurrentNotebook!.Pages[1]); ws.OpenPage(ws.CurrentNotebook.Pages[0]); UiEvents();
        ws.Canvas.AutoScrollPosition = new(int.MaxValue / 4, int.MaxValue / 4); UiEvents();
        Check(-ws.Canvas.AutoScrollPosition.X > MemoirDocument.MaxPosition, "The board does not scroll beyond the edge: " + ws.Canvas.AutoScrollPosition);
        foreach (NoteKind kind in new[] { NoteKind.Text, NoteKind.Sticky, NoteKind.Checklist })
        {
            MemoirNote note = ws.AddNote(kind)!.Note;
            Check(note.X is >= 0 and <= MemoirDocument.MaxPosition && note.Y is >= 0 and <= MemoirDocument.MaxPosition, $"New {kind} at {note.X}, {note.Y}");
            Check(ws.Flush() && !ws.Session.SaveFailed, "Not saved: " + ws.Session.LastError);
        }
        Check(MemoirDocument.FromJson(File.ReadAllBytes(ws.Store.FilePath)).Notebooks[0].Pages[0].Notes.Count == 4, "Saved notes");
    }

    // ---- 5: pasting ------------------------------------------------------------------------------------------------

    private const string RichClip = @"{\rtf1\ansi{\fonttbl{\f0 Courier New;}}{\colortbl ;\red255\green0\blue0;}\f0\fs60\b\cf1 vlo\'9eeno\par}";

    private static void SetClipboard(params (string Format, object Value)[] content)
    {
        var data = new DataObject();
        foreach (var (format, value) in content) data.SetData(format, autoConvert: false, value);
        Clipboard.SetDataObject(data, copy: true, retryTimes: 20, retryDelay: 50);
        Thread.Sleep(150); // other programs (the clipboard history) read a new content at once and keep it locked meanwhile
    }

    /// <summary>Runs with the clipboard for itself and puts the usual contents of the user back.</summary>
    private static void KeepClipboard(Action run)
    {
        var kept = new DataObject();
        bool any = false;
        if (Clipboard.GetDataObject() is { } old)
            foreach (string format in new[] { DataFormats.UnicodeText, DataFormats.Rtf, DataFormats.Html, DataFormats.Bitmap, DataFormats.FileDrop })
                if (old.GetDataPresent(format, autoConvert: false) && old.GetData(format, autoConvert: false) is { } value) { kept.SetData(format, false, value); any = true; }
        try { run(); }
        finally { if (any) Clipboard.SetDataObject(kept, true, 20, 50); else Clipboard.Clear(); }
    }

    private static void PastePlainOnly() => KeepClipboard(() =>
    {
        using var bitmap = new Bitmap(24, 24);
        (string, object)[] rich = [(DataFormats.UnicodeText, "vloženo"), (DataFormats.Rtf, RichClip), (DataFormats.Bitmap, bitmap)], picture = [(DataFormats.Bitmap, bitmap)],
            onlyRtf = [(DataFormats.Rtf, RichClip)];
        using var f = new NotesFixture(PinnedDocument());
        MemoirNote note = f.Workspace!.CurrentPage!.Notes[0];
        foreach (bool home in new[] { false, true })
        {
            NoteEditor editor = (home ? OnHome(f, note) : InMemoir(f, note)).Editor;
            string where = home ? "Home" : "Memoir";
            var ways = new List<(string Name, Action Run, bool Must)>
            {
                ("Ctrl+V", () => HomeKey(editor, Keys.Control | Keys.V), true), ("Shift+Insert", () => HomeKey(editor, Keys.Shift | Keys.Insert), true),
                ("Ctrl+Shift+V", () => HomeKey(editor, Keys.Control | Keys.Shift | Keys.V), true),
                ("Ctrl+Shift+Insert", () => HomeKey(editor, Keys.Control | Keys.Shift | Keys.Insert), true),
                // Alt never pastes; Ctrl+Alt+V may write a character of the keyboard layout (AltGr).
                ("Alt+Shift+Insert", () => HomeKey(editor, Keys.Alt | Keys.Shift | Keys.Insert), false), ("Ctrl+Alt+Insert", () => HomeKey(editor, Keys.Control | Keys.Alt | Keys.Insert), false),
                ("Ctrl+Alt+Shift+Insert", () => HomeKey(editor, Keys.Control | Keys.Alt | Keys.Shift | Keys.Insert), false), ("Alt+Shift+V", () => HomeKey(editor, Keys.Alt | Keys.Shift | Keys.V), false),
                ("WM_PASTE", () => SendMessage(editor.Handle, 0x302, 0, 0), true), ("EM_PASTESPECIAL", () => SendMessage(editor.Handle, 0x440, 0, 0), true),
                ("EM_PASTESPECIAL RTF", () => SendMessage(editor.Handle, 0x440, DataFormats.GetFormat(DataFormats.Rtf).Id, 0), true),
                ("EM_PASTESPECIAL picture", () => SendMessage(editor.Handle, 0x440, 2, 0), true), ("Paste()", editor.Paste, true)
            };
            foreach (var (name, paste, must) in ways)
            {
                string Pasted((string, object)[] content)
                {
                    SetClipboard(content);
                    editor.Focus(); editor.Clear(); editor.SelectedText = "a"; UiEvents();
                    paste(); UiEvents();
                    string rtf = editor.Rtf ?? "";
                    Check(!rtf.Contains(@"\pict", StringComparison.Ordinal) && !rtf.Contains(@"\object", StringComparison.Ordinal) && !editor.Text.Contains('\uFFFC'), $"{where}, {name}: a picture or an object was pasted");
                    Check(!rtf.Contains("Courier", StringComparison.Ordinal) && !rtf.Contains(@"\fs60", StringComparison.Ordinal), $"{where}, {name}: formatting was pasted: {rtf}");
                    return editor.Text;
                }
                string text = Pasted(rich);
                // Nothing at all: another program may hold the clipboard just now. The content is checked in every attempt.
                for (int attempt = 0; must && text == "a" && attempt < 3; attempt++) text = Pasted(rich);
                Console.WriteLine($"  {where}, {name}: '{text}'");
                Check(text == "avloženo" || !must && text == "a", $"{where}, {name}: plain text not pasted: '{text}', clipboard text {Clipboard.ContainsText()}, focus {editor.Focused}");
                Check(Pasted(picture) == "a", $"{where}, {name}: a picture changed the text: '{editor.Text}'");
                Check(Pasted(onlyRtf) is "a" or "avloženo", $"{where}, {name}: RTF alone: '{editor.Text}'");
            }
            // One paste is one undo step, read-only text refuses it.
            for (int attempt = 0; attempt < 4 && editor.Text != "avloženo"; attempt++) { SetClipboard(rich); editor.Clear(); editor.SelectedText = "a"; editor.Paste(); }
            Check(editor.Text == "avloženo", where + ": paste before undo: " + editor.Text);
            editor.Undo();
            Check(editor.Text == "a", where + ": undo of a paste: " + editor.Text);
            editor.ReadOnly = true; editor.Paste(); SendMessage(editor.Handle, 0x440, 0, 0);
            Check(editor.Text == "a", where + ": pasted into a read-only text");
            editor.ReadOnly = false;

            // Dropping stays off on Home. In Memoir the editor passes files on to the page (0.4.0), but still refuses any text, RTF or picture,
            // also through the drop target the rich edit control registers itself.
            Check(editor.AllowDrop == !home && !editor.EnableAutoDragDrop, where + ": dropping");
            nint registered = GetProp(editor.Handle, "OleDropTargetInterface");
            if (registered != 0)
            {
                var target = (IOleDropTarget)Marshal.GetObjectForIUnknown(registered);
                var data = new DataObject();
                foreach (var (format, value) in rich) data.SetData(format, false, value);
                Point at = editor.PointToScreen(new Point(4, 4));
                long point = ((long)at.Y << 32) | (uint)at.X;
                int effect = 1;
                target.DragEnter((ComDataObject)data, 1, point, ref effect);
                int offered = effect;
                effect = 1; target.DragOver(1, point, ref effect);
                if (offered != 0 || effect != 0) { effect = 1; target.Drop((ComDataObject)data, 1, point, ref effect); } else target.DragLeave();
                UiEvents();
                Check(editor.Text == "a", $"{where}: dropped '{editor.Text}'");
                Check(offered == 0 && effect == 0, $"{where}: a drop of a text was offered: {offered}, {effect}");
                effect = 1; target.DragEnter((ComDataObject)new DataObject(DataFormats.FileDrop, new[] { Path.Combine(Path.GetTempPath(), "obrázek.png") }), 1, point, ref effect);
                target.DragLeave(); UiEvents();
                Check(effect == (home ? 0 : 1) && editor.Text == "a", $"{where}: a dragged file: {effect}, '{editor.Text}'");
            }
            Check(home || registered != 0, "Memoir: no drop target for files");
            Console.WriteLine($"  {where}, drop target registered: {registered != 0}");
        }
        // The item of a checklist is a plain text box.
        ChecklistView list = OnHome(f, f.Workspace.CurrentPage.Notes.Single(other => other.Kind == NoteKind.Checklist)).List!; // a pasted picture added notes of its own above it
        list.Edit(0);
        for (int attempt = 0; attempt < 4 && list.Box.Text == "Drevo"; attempt++) { SetClipboard(rich); SendMessage(list.Box.Handle, 0x302, 0, 0); UiEvents(); }
        Check(list.Box.Text == "Drevovloženo", "Checklist: " + list.Box.Text);
    });

    // ---- Pictures --------------------------------------------------------------------------------------------------

    private static void MemoirFixShots(string directory)
    {
        Directory.CreateDirectory(directory);
        foreach (bool dark in new[] { false, true })
        {
            string theme = dark ? "dark" : "light";
            MemoirDocument document = HomeCardDocument();
            using var shell = new HomeShell(new HomeAppearance(Notes: true), dark, new Size(1280, 860), document);
            HubHome home = shell.Home;
            home.Mode = HomeLayoutKind.ClassicGrid; Settle(home);
            void Shot(string name) { UiEvents(); using Bitmap shot = Capture(shell.Form); shot.Save(Path.Combine(directory, $"mem021-{name}-{theme}.png"), ImageFormat.Png); }
            home.ScrollControlIntoView(home.Board!); Settle(home);
            NoteBlock text = home.Board!.Blocks.First(block => block.List is null), items = home.Board.Blocks.Single(block => block.List is not null);
            text.Editor.Focus(); text.Editor.Select(text.Editor.TextLength, 0); Letters(text.Editor, " navíc"); HomeKey(text.Editor, UndoKey); HomeKey(text.Editor, RedoShiftKey);
            Shot("home-text-redo");
            items.List!.Edit(0, 3); Press(items.List.Box, Keys.Enter);
            Shot("home-checklist-split");
            HomeKey(items.List.Box, UndoKey);
            Shot("home-checklist-undo");
            items.MenuButton.PerformClick(); UiEvents(); home.Board.Menu.Items["HomeNotesOpen"]!.PerformClick(); home.Board.Menu.Close(); UiEvents();
            NoteBlock open = shell.Memoir.Workspace!.Blocks.Single(block => block.Note == items.Note);
            open.List!.Edit(0, 3); Press(open.List.Box, Keys.Enter);
            Shot("memoir-checklist-split");
        }
    }

    [ComImport, Guid("00000122-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IOleDropTarget
    {
        [PreserveSig] int DragEnter(ComDataObject data, int keys, long point, ref int effect);
        [PreserveSig] int DragOver(int keys, long point, ref int effect);
        [PreserveSig] int DragLeave();
        [PreserveSig] int Drop(ComDataObject data, int keys, long point, ref int effect);
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern nint GetProp(nint window, string name);
    [DllImport("user32.dll")] private static extern bool GetKeyboardState(byte[] state);
    [DllImport("user32.dll")] private static extern bool SetKeyboardState(byte[] state);
}
