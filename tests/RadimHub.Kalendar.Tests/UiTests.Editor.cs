using System.Diagnostics;
using RadimHub.Controls;
using RadimHub.Modules.Kalendar.Data;
using RadimHub.Modules.Kalendar.UI;
using RadimHub.Restore;

/// <summary>
/// RH-077 CAL-S3: jediný editor ve dvou hostitelích, přepočty času, hranice dne, vytvoření z osy, cesty úprav,
/// ochrana konceptu, podrobnosti, hledání, přehledy, kopie týdne, restart, záloha a výkon. Jen smyšlená data.
/// </summary>
internal static partial class UiTests
{
    private static void RegisterEditor(Action<string, Action> run)
    {
        run("UI CAL-S3: quick note stays schema 1; first event from '+ Událost' migrates safely to schema 2", QuickNoteAndFirstEvent);
        run("UI CAL-S3: start keeps the duration, end and duration recalculate, partial input is never overwritten", TimeFields);
        run("UI CAL-S3: Tab follows the visual order of the quick entry and of the event form", EditorTabOrder);
        run("UI CAL-S4 R12: lost window activation restores the remembered focus without Leave or a commit", LostActivation);
        run("UI CAL-S3: day edges 00:00–24:00 and 23:59–24:00, late default never shortened, overlaps allowed", DayEdges);
        run("UI CAL-S3: click on free axis opens a snapped draft without writing; end of axis gives 23:45; block click edits", CreateFromAxis);
        run("UI CAL-S3: the same entry selects from week and edits from axis, +N, search and overview with one editor", EditPaths);
        run("UI CAL-S3: date change moves the entry to its day and week", DateChangeMoves);
        run("UI CAL-S3: switch record type preserves the same draft", MoveEditor);
        run("UI CAL-S3: narrow window shows the editor's panel; resizing neither loses nor commits the draft", NarrowEditor);
        run("UI CAL-S3: invalid draft survives day, week, search, Home, close, restore freeze, midnight and save failure", DraftProtection);
        run("UI CAL-S3: closing with a failing save offers a copy of every field of the event", ShutdownFullCopy);
        run("UI CAL-S3: details: multi-line Unicode, Enter adds a line, Ctrl+Enter saves, 2 000 limit without truncation", Details);
        run("UI CAL-S3: undo restores a deleted event with time and details", UndoTimedDetails);
        run("UI CAL-S3: search, overview and week copy show times; details searchable but not copied", SearchOverviewCopy);
        run("UI CAL-S3: events survive restart, backup and restore", RestartAndBackup);
        run("UI CAL-S3: editor latency, save and search with 5 000 entries", EditorPerformance);
    }

    private static bool InPanel(Host host) => host.Editor.Parent is EditorArea && host.W.DayView.HostsEditor && host.Editor.Timed;
    private static bool NoteInDay(Host host) => host.Editor.Parent is EditorArea && !host.Editor.Timed;
    private static byte[]? Bytes(Host host) => File.Exists(host.Temp.File) ? File.ReadAllBytes(host.Temp.File) : null;
    private static bool SameBytes(byte[]? a, byte[]? b) => a == null ? b == null : b != null && a.AsSpan().SequenceEqual(b);

    private static void Field(Control box, string text)
    {
        box.Focus();
        box.Text = text;
        if (box is TextBoxBase textBox) textBox.SelectionStart = text.Length;
        Pump(2);
    }

    /// <summary>Klik levým tlačítkem do bodu plátna osy (souřadnice plátna).</summary>
    private static void ClickCanvas(Host host, Point point)
    {
        TimelineCanvas canvas = host.W.DayView.Timeline.Canvas;
        nint position = (point.Y << 16) | (point.X & 0xFFFF);
        SendMessage(canvas.Handle, 0x0201, 1, position);
        SendMessage(canvas.Handle, 0x0202, 0, position);
        Pump();
    }

    private static void Click(Control control)
    {
        SendMessage(control.Handle, 0x0201, 1, (5 << 16) | 5);
        SendMessage(control.Handle, 0x0202, 0, (5 << 16) | 5);
        Pump();
    }

    private static CalendarNote Single(Host host, string text) => host.Notes.Single(n => n.Text == text);

    private static void QuickNoteAndFirstEvent()
    {
        using var host = new Host();
        KalendarWorkspace w = host.W;
        w.OpenNew(Wednesday);
        Assert.True(NoteInDay(host) && host.Editor.RecordType == RecordMode.Note && !host.Editor.StartField.Visible,
            "Quick entry stays inline with '+ Čas'");
        host.Type("Rychlá poznámka");
        Key(Keys.Enter);
        Assert.True(host.Notes.Single().Time == null && host.Editor.Active && NoteInDay(host) && host.Editor.Draft == "", "Enter saves and continues");
        Assert.Equal(1, CalendarTransfer.Read(host.Temp.Root).Schema, "Quick note keeps schema 1");
        Key(Keys.Escape);
        byte[]? before = Bytes(host);

        w.DayView.Header.AddButton.PerformClick(); Pump();
        Assert.True(InPanel(host) && host.Editor.Mode == EditorMode.New && host.Editor.StartField.Text == "09:00" && host.Editor.EndField.Text == "10:00" &&
            host.Editor.DurationField.Text == "1 h" && host.Editor.FromField.Text == "2. 12. 2026", "'+ Událost' opens the form with defaults");
        Assert.True(SameBytes(before, Bytes(host)), "Opening the form writes nothing");
        host.Type("První událost");
        Key(Keys.Control | Keys.Enter);
        CalendarNote first = Single(host, "První událost");
        Assert.True(first.Time == new TimeSlot(540, 60) && first.From == Wednesday && !host.Editor.Active, "Event saved");
        Assert.Equal(2, CalendarTransfer.Read(host.Temp.Root).Schema, "First event migrates to schema 2");
        Assert.True(Directory.GetFiles(Path.Combine(host.Temp.Root, CalendarStore.MigrationDirectoryName)).Length == 1, "Migration copy of the original");
        Assert.True(FocusedNote() == first.Id, "Focus on the saved event");
    }

    private static void LostActivation()
    {
        using var host = new Host();
        KalendarWorkspace w = host.W;
        NoteEditor e = host.Editor;
        byte[]? before = Bytes(host);
        int restores = FocusRestores;

        // Rychlý zápis: ztráta aktivace (jako klik do jiné aplikace) nic neuloží a Esc pak zápis zruší.
        w.OpenNew(Wednesday);
        host.Type("Koncept při ztrátě aktivace");
        int generation = e.Generation;
        SetFocus(0);
        Application.DoEvents();
        Assert.True(GetFocus() == 0 && e.Active && SameBytes(before, Bytes(host)), "Lost activation keeps the draft and writes nothing");
        Key(Keys.Escape);
        Assert.True(!e.Active && SameBytes(before, Bytes(host)) && FocusRestores == restores + 1 && e.Generation > generation,
            "Esc after the restored focus cancels; one restore logged");

        // Formulář události: obnovený fokus je v editoru, Ctrl+Enter uloží jednou.
        w.OpenNewTimed(Wednesday, 600); Pump();
        host.Type("Událost po návratu do okna");
        SetFocus(0);
        Application.DoEvents();
        Key(Keys.Control | Keys.Enter);
        Assert.True(host.Notes.Count(n => n.Text == "Událost po návratu do okna") == 1 && !e.Active, "Saved once after the restored focus");
    }

    private static void EditorTabOrder()
    {
        using var host = new Host();
        NoteEditor e = host.Editor;
        // Pořadí tabulátoru mezi přímými prvky editoru (bez fokusu okna: stejné pořadí, jaké používá klávesa Tab).
        string Order()
        {
            var names = new List<string>();
            for (Control? c = e.GetNextControl(e, true); c != null; c = e.GetNextControl(c, true))
                if (c.Parent == e && c.Visible && c.TabStop) names.Add(c.Name);
            return string.Join(" ", names);
        }
        host.W.OpenNew(Wednesday); Pump();
        Assert.Equal("RecordType NoteText NoteFrom NoteTo NoteKind NoteDetail EditorSave EditorCancel", Order(), "Note");
        e.TypeField.SelectedIndex = (int)RecordMode.Event; Pump();
        Assert.Equal("RecordType NoteText NoteFrom EventStart NoteTo EventEnd EventDuration DurationChoices NoteKind NoteDetail EditorSave EditorCancel",
            Order(), "Event");
        e.TypeField.SelectedIndex = (int)RecordMode.AllDay; Pump();
        Assert.Equal("RecordType NoteText NoteFrom NoteTo NoteKind NoteDetail EditorSave EditorCancel", Order(), "All-day");
        host.W.CancelEdit();
    }

    private static void TimeFields()
    {
        using var host = new Host();
        KalendarWorkspace w = host.W;
        NoteEditor e = host.Editor;
        w.OpenNewTimed(Wednesday, 10 * 60 + 15); Pump();
        Assert.True(e.StartField.Text == "10:15" && e.EndField.Text == "11:15", "Start from the request");
        Field(e.DurationField, "90");
        Assert.True(e.EndField.Text == "11:45" && e.DurationField.Text == "90", "Duration recalculates the end and keeps the typed text");
        Field(e.EndField, "12:00");
        Assert.True(e.DurationField.Text == "1 h 45 min" && e.EndField.Text == "12:00", "End recalculates the duration");
        e.DurationField.Focus();
        Key(Keys.Alt | Keys.Down);
        Assert.True(e.DurationMenu.Visible && e.DurationMenu.Items.Cast<ToolStripItem>().Select(item => item.Text)
            .SequenceEqual(["15 min", "30 min", "60 min", "90 min", "120 min"]));
        e.DurationMenu.Items[1].PerformClick();
        e.DurationMenu.Close();
        Pump();
        Assert.True(e.DurationField.Text == "30 min" && e.EndField.Text == "10:45", "Quick 30 min");
        Field(e.StartField, "1");
        Assert.True(e.StartField.Text == "1" && e.EndField.Text == "01:30", "Partial start keeps the duration and is not reformatted");
        Field(e.StartField, "13");
        Assert.True(e.StartField.Text == "13" && e.EndField.Text == "13:30", "Start keeps the duration");
        Field(e.StartField, "25");
        Assert.True(e.StartField.Text == "25" && e.EndField.Text == "13:30" && !e.StartField.InvalidInput, "Invalid start changes nothing while typing");
        host.Type("Neplatný začátek");
        byte[]? before = Bytes(host);
        Key(Keys.Control | Keys.Enter);
        Assert.True(e.Active && w.MessageIsError && w.NoticeText!.Contains("Začátek") && e.StartField.InvalidInput && e.StartField.Text == "25" &&
            e.TimeProblem != null && SameBytes(before, Bytes(host)), "Invalid start refused, values kept");
        Field(e.StartField, "0:00");
        Field(e.EndField, "0:00");
        Assert.True(e.TimeProblem == TimeText.AmbiguousDay, "00:00–00:00 is ambiguous: " + e.TimeProblem);
        e.TextField.Focus();
        Key(Keys.Control | Keys.Enter);
        Assert.True(e.Active && e.EndField.InvalidInput && e.EndField.Text == "0:00" && SameBytes(before, Bytes(host)), "Ambiguous interval refused");
        Field(e.EndField, "24:00");
        Assert.True(e.DurationField.Text == "24 h" && e.TimeProblem == null, "00:00–24:00 is the whole day");
        Field(e.DurationField, "0");
        e.TextField.Focus();
        Key(Keys.Control | Keys.Enter);
        Assert.True(e.Active && w.NoticeText!.Contains("Délku"), "Zero duration refused");
        Field(e.DurationField, "1 h 30 min");
        Assert.True(e.EndField.Text == "01:30", "CAL-R08 duration format");
        e.TextField.Focus();
        Key(Keys.Control | Keys.Enter);
        Assert.Equal(new TimeSlot(0, 90), Single(host, "Neplatný začátek").Time);
    }

    private static void DayEdges()
    {
        using var host = new Host();
        KalendarWorkspace w = host.W;
        NoteEditor e = host.Editor;
        w.OpenNewTimed(Wednesday, 23 * 60 + 30); Pump();
        Assert.True(e.DurationField.Text == "1 h" && e.EndField.Text == "00:30" && e.ToField.Text == DateText.Full(Thursday),
            "Default spans midnight without truncation");
        host.Type("Pozdě večer");
        Field(e.ToField, DateText.Full(Wednesday));
        Field(e.EndField, "24:00");
        Assert.True(e.DurationField.Text == "30 min" && e.TimeProblem == null, "End 24:00 fixes it");
        e.TextField.Focus();
        Key(Keys.Control | Keys.Enter);
        Assert.Equal(new TimeSlot(1410, 30), Single(host, "Pozdě večer").Time);

        w.OpenNewTimed(Wednesday, 23 * 60 + 59); Pump();
        Field(e.DurationField, "1");
        Assert.True(e.EndField.Text == "24:00", "23:59 + 1 min ends at 24:00");
        host.Type("Poslední minuta");
        Key(Keys.Control | Keys.Enter);
        Assert.Equal(new TimeSlot(1439, 1), Single(host, "Poslední minuta").Time);

        w.OpenNewTimed(Thursday, 0); Pump();
        Field(e.EndField, "24:00");
        host.Type("Celý den s časem");
        Key(Keys.Control | Keys.Enter);
        Assert.Equal(new TimeSlot(0, 1440), Single(host, "Celý den s časem").Time);

        // Překryv je povolený.
        w.OpenNewTimed(Wednesday, 23 * 60 + 30); Pump();
        Field(e.DurationField, "30");
        host.Type("Souběžně");
        Key(Keys.Control | Keys.Enter);
        Assert.True(Single(host, "Souběžně").Time == new TimeSlot(1410, 30) && !e.Active, "Overlap allowed");
    }

    private static void CreateFromAxis()
    {
        using var host = new Host();
        KalendarWorkspace w = host.W;
        CalendarNote existing = Timed(host, "Existující", Wednesday, 10 * 60, 60);
        TimelineCanvas canvas = w.DayView.Timeline.Canvas;
        byte[]? before = Bytes(host);
        var free = new Point(canvas.AreaRight - 6, canvas.YFor(9 * 60 + 50));
        Assert.True(canvas.ItemAt(free) == null && canvas.StartAt(free) == 9 * 60 + 45, "Free slot snaps down to 09:45");
        ClickCanvas(host, free);
        Assert.True(InPanel(host) && host.Editor.Mode == EditorMode.New && host.Editor.HostDay == Wednesday &&
            host.Editor.StartField.Text == "09:45" && host.Editor.EndField.Text == "10:45", "Click opens a draft at 09:45");
        Assert.True(SameBytes(before, Bytes(host)), "Opening from the axis writes nothing");
        Key(Keys.Escape);
        Assert.True(!host.Editor.Active && SameBytes(before, Bytes(host)) && CalendarTransfer.Read(host.Temp.Root).Schema == 2, "Cancel changes nothing");

        ClickCanvas(host, new Point(canvas.AreaRight - 6, canvas.YFor(TimelineLayout.Day) - 1));
        Assert.True(host.Editor.StartField.Text == "23:45", "End of the axis gives 23:45, never 24:00: " + host.Editor.StartField.Text);
        Key(Keys.Escape);

        EventItem block = w.DayView.Blocks.Single(b => b.Note.Id == existing.Id);
        ClickCanvas(host, new Point(block.Bounds.Left + 10, block.Bounds.Top + 10));
        Assert.True(InPanel(host) && host.Editor.Mode == EditorMode.Edit && host.Editor.NoteId == existing.Id, "Block click edits the event");
        Key(Keys.Escape);

        ClickCanvas(host, free);
        Field(host.Editor.StartField, "9:07");
        Assert.True(host.Editor.EndField.Text == "10:07", "Any minute can be typed");
        host.Type("Ruční minuta");
        Key(Keys.Control | Keys.Enter);
        Assert.Equal(new TimeSlot(9 * 60 + 7, 60), Single(host, "Ruční minuta").Time);
    }

    private static void EditPaths()
    {
        using var host = new Host();
        KalendarWorkspace w = host.W;
        BookResult added = w.Book.Add(new NoteDraft("Porada s agendou", Wednesday, Wednesday, NoteKind.Jine, new TimeSlot(600, 60), "Agenda: rozpočet"));
        CalendarNote timed = added.Note!;
        CalendarNote plain = Seed(host, "Bez času", Wednesday);
        void EditsTimed(string path)
        {
            Pump();
            Assert.True(InPanel(host) && host.Editor.NoteId == timed.Id && host.Editor.DetailField.Visible && host.Editor.DetailText == "Agenda: rozpočet" &&
                host.Editor.StartField.Text == "10:00" && w.SelectedDay == Wednesday, path + ": edits in the day panel");
            Key(Keys.Escape);
            Assert.True(!host.Editor.Active, path + ": closed");
        }
        Click(host.Row(Wednesday).Lines.Single(l => l.Note.Id == timed.Id));
        Pump(); Assert.True(!host.Editor.Active && w.SelectedDay == Wednesday, "Week selects only");
        var weekLine = host.Row(Wednesday).Lines.Single(l => l.Note.Id == timed.Id);
        var doubleClick = typeof(Control).GetMethod("OnMouseDoubleClick",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        doubleClick.Invoke(weekLine, [new MouseEventArgs(MouseButtons.Left, 2, 8, 8, 0)]);
        Assert.True(!host.Editor.Active && weekLine.ContextMenuStrip == null, "Week double-click has no editor or context menu");
        w.DayView.FocusNote(timed.Id); Pump();
        Key(Keys.Enter);
        EditsTimed("Axis");
        w.SearchBox.Text = "rozpočet";
        w.RunSearch();
        Assert.True(w.Results.Single().DateLabel.EndsWith("10:00–11:00"), "Search result shows the time: " + w.Results.Single().DateLabel);
        w.OpenResult(w.Results.Single().Note);
        EditsTimed("Search");
        NoteItem upcoming = w.Upcoming.Single(i => i.Note.Id == timed.Id);
        Assert.Equal("dnes 10:00–11:00", upcoming.DateLabel, "Overview label");
        upcoming.Focus(); Pump();
        Key(Keys.Enter);
        EditsTimed("Overview");

        // „+N“: skrytá událost se upravuje stejným editorem.
        for (int i = 0; i < 12; i++) Timed(host, $"Souběh {i}", Friday, 14 * 60, 60, show: false);
        w.ShowWeek(w.Week, Friday); Pump();
        OverflowItem chip = w.DayView.Chips.Single();
        Guid hidden = chip.Notes[0].Id;
        FocusEntry(host, chip);
        Key(Keys.Enter);
        ((ToolStripMenuItem)w.OverflowMenu.Items[0]).PerformClick();
        w.OverflowMenu.Close();
        Pump();
        Assert.True(InPanel(host) && host.Editor.NoteId == hidden && w.SelectedDay == Friday, "Hidden event edits through +N");
        host.Type("Skrytá upravená");
        Key(Keys.Control | Keys.Enter);
        Assert.True(w.Book.Document.Find(hidden) is { Text: "Skrytá upravená", Time: { StartMinute: 840 } }, "Hidden event saved");

        // Poznámka bez času z panelu dne se upravuje inline v týdnu.
        w.ShowWeek(w.Week, Wednesday); Pump();
        w.DayView.FocusNote(plain.Id); Pump();
        Key(Keys.Enter);
        Assert.True(NoteInDay(host) && host.Editor.NoteId == plain.Id, "Untimed entry edits in the day");
        Key(Keys.Escape);
    }

    private static void DateChangeMoves()
    {
        using var host = new Host();
        KalendarWorkspace w = host.W;
        CalendarNote timed = Timed(host, "Přesouvaná", Wednesday, 600, 30);
        w.OpenEdit(timed.Id, Wednesday); Pump();
        Field(host.Editor.FromField, "3. 12. 2026");
        Key(Keys.Control | Keys.Enter);
        Assert.True(w.Book.Document.Find(timed.Id)!.From == Thursday && w.SelectedDay == Thursday && FocusedNote() == timed.Id,
            "Same week: the selected day follows the event");
        w.OpenEdit(timed.Id, Thursday); Pump();
        Field(host.Editor.FromField, "10. 12. 2026");
        Key(Keys.Control | Keys.Enter);
        var next = new DateOnly(2026, 12, 10);
        Assert.True(w.Week == IsoWeek.Of(next) && w.SelectedDay == next && FocusedNote() == timed.Id, "Other week: the week follows the event");
        Assert.True(w.Book.Document.Find(timed.Id) is { Time: { StartMinute: 600, DurationMinutes: 30 } } moved && moved.Sequence == timed.Sequence, "ID, sequence and time kept");

        CalendarNote plain = Seed(host, "Poznámka do dalšího týdne", next);
        w.OpenEdit(plain.Id, next); Pump();
        Field(host.Editor.FromField, "16. 12. 2026");
        host.Editor.TextField.Focus();
        Key(Keys.Enter);
        Assert.True(w.Week == IsoWeek.Of(new DateOnly(2026, 12, 16)) && w.SelectedDay == new DateOnly(2026, 12, 16), "Untimed note: same rule");
    }

    private static void MoveEditor()
    {
        using var host = new Host();
        KalendarWorkspace w = host.W;
        NoteEditor e = host.Editor;
        Seed(host, "Základ", Monday0);
        byte[]? before = Bytes(host);
        w.OpenNew(Wednesday);
        host.Type("Koncept k přesunu");
        Key(Keys.Control | Keys.D);
        Assert.True(e.DetailField.Visible && e.DetailField.Focused && e.SaveButton.Visible, "Ctrl+D opens details");
        Field(e.DetailField, "Detail konceptu");
        int generation = e.Generation;
        e.TypeField.Focus();
        e.TypeField.SelectedIndex = (int)RecordMode.Event;
        Assert.True(InPanel(host) && e.Draft == "Koncept k přesunu" && e.DetailText == "Detail konceptu" &&
            e.StartField.Text == "09:00" && e.Generation > generation);
        Field(e.ToField, "4. 12. 2026");
        Field(e.StartField, "23:00");
        e.TypeField.SelectedIndex = (int)RecordMode.AllDay;
        e.TypeField.SelectedIndex = (int)RecordMode.Note;
        e.TypeField.SelectedIndex = (int)RecordMode.Event;
        Assert.True(e.StartField.Text == "23:00" && e.ToField.Text == "4. 12. 2026" && SameBytes(before, Bytes(host)));
        Field(e.StartField, "09:00");
        Field(e.DurationField, "60");
        Field(e.ToField, DateText.Full(Wednesday));
        e.TextField.Focus();
        Key(Keys.Control | Keys.Enter);
        CalendarNote saved = Single(host, "Koncept k přesunu");
        Assert.True(saved.Time == new TimeSlot(540, 60) && saved.To == Wednesday && saved.Detail == "Detail konceptu", "Saved once, as an event");

        // Zrušení času zachová text, datum, druh i podrobnosti.
        w.OpenEdit(saved.Id, Wednesday); Pump();
        e.TypeField.SelectedIndex = (int)RecordMode.Note; e.FocusText(); Pump();
        Assert.True(NoteInDay(host) && e.Draft == "Koncept k přesunu" && e.FromField.Visible, "Note stays in the day panel");
        Key(Keys.Enter);
        Assert.True(w.Book.Document.Find(saved.Id) is { Time: null, Detail: "Detail konceptu", Kind: NoteKind.Jine } back && back.From == Wednesday &&
            back.Sequence == saved.Sequence && host.Notes.Count == 2, "Time removed, the rest kept, no duplicate");
    }

    private static readonly DateOnly Monday0 = Wednesday.AddDays(-2);

    private static void NarrowEditor()
    {
        using var host = new Host(size: new Size(840 - 16, 600 - 39));
        KalendarWorkspace w = host.W;
        NoteEditor e = host.Editor;
        Assert.True(w.Narrow && !w.NarrowShowsDay, "Narrow week");
        Seed(host, "Základ", Monday0);
        byte[]? before = Bytes(host);
        w.OpenNew(Wednesday);
        host.Type("Úzké okno");
        e.TypeField.SelectedIndex = (int)RecordMode.Event; Pump();
        Assert.True(w.NarrowShowsDay && InPanel(host) && e.Visible, "Adding time shows the day panel");
        Assert.True(e.Bottom <= w.DayView.EditorArea.DisplayRectangle.Height + 2 * w.LogicalToDeviceUnits(14) || w.DayView.EditorArea.VerticalScroll.Visible,
            "Form fits or scrolls in the minimal window");
        e.TypeField.SelectedIndex = (int)RecordMode.Note; Pump();
        Assert.True(w.NarrowShowsDay && NoteInDay(host), "Removing time keeps Day");
        e.TypeField.SelectedIndex = (int)RecordMode.Event; Pump();
        host.Form.ClientSize = new Size(1180, 760); Pump(10);
        Assert.True(!w.Narrow && InPanel(host) && e.Draft == "Úzké okno" && SameBytes(before, Bytes(host)), "Widening keeps the draft uncommitted");
        host.Form.ClientSize = new Size(840 - 16, 600 - 39); Pump(10);
        Assert.True(w.NarrowShowsDay && InPanel(host) && SameBytes(before, Bytes(host)), "Narrowing shows the editor's panel");
        Field(e.StartField, "99");
        Assert.True(!w.SetNarrowDay(false) && w.NarrowShowsDay && e.Active, "Invalid draft blocks switching to Week");
        Field(e.StartField, "9:00");
        Assert.True(w.SetNarrowDay(false) && !w.NarrowShowsDay && Single(host, "Úzké okno").Time == new TimeSlot(540, 60), "Valid draft saved on switch");

        CalendarNote timed = Timed(host, "Úzká událost", Thursday, 600, 30);
        Click(host.Row(Thursday).Lines.Single(l => l.Note.Id == timed.Id));
        Assert.True(w.NarrowShowsDay && !e.Active && w.SelectedDay == Thursday, "Week selects day without opening editor");
        Key(Keys.Escape);
    }

    private static void DraftProtection()
    {
        using var host = new Host();
        KalendarWorkspace w = host.W;
        NoteEditor e = host.Editor;
        CalendarNote plain = Seed(host, "Hledaná poznámka", Monday0);
        w.OpenNewTimed(Wednesday, 600); Pump();
        host.Type("Chráněný koncept");
        Field(e.StartField, "x");
        byte[]? before = Bytes(host);
        void Kept(string step)
        {
            Pump(10);
            Assert.True(e.Active && InPanel(host) && e.Draft == "Chráněný koncept" && e.StartField.Text == "x" && w.SelectedDay == Wednesday &&
                SameBytes(before, Bytes(host)), step + ": draft kept, nothing written");
        }
        host.Row(Thursday).Focus();
        Kept("Another day");
        Assert.True(!w.ShowWeek(w.Week.Next), "Week change refused");
        Kept("Week change");
        Assert.True(!w.OpenResult(plain), "Search result refused");
        Kept("Search result");
        w.ShowDayOf(Friday);
        Kept("'+N dalších'");
        host.Module.Screen.Visible = false; Pump();
        host.Module.Screen.Visible = true;
        Kept("Home");
        w.ConfirmClose = () => DialogResult.Yes;
        Assert.True(w.PrepareClose() != null, "Closing the tab refused");
        Kept("Close tab");
        Assert.True(!w.TryFreezeForRestore() && !w.Book.Frozen, "Restore freeze refused");
        Kept("Restore");
        host.Time.Advance(TimeSpan.FromHours(16));
        w.CheckClock();
        Kept("Midnight");
        Field(e.StartField, "10:00");
        File.SetAttributes(host.Temp.File, FileAttributes.ReadOnly);
        try
        {
            e.TextField.Focus();
            Key(Keys.Control | Keys.Enter);
            Assert.True(e.Active && e.StartField.Text == "10:00" && e.DurationField.Text == "1 h" && w.MessageIsError && SameBytes(before, Bytes(host)),
                "Save failure keeps every field");
        }
        finally { File.SetAttributes(host.Temp.File, FileAttributes.Normal); }
        e.TextField.Focus();
        Key(Keys.Control | Keys.Enter);
        Assert.True(Single(host, "Chráněný koncept").Time == new TimeSlot(600, 60), "Saved after the problem is gone");
    }

    private static void ShutdownFullCopy()
    {
        var temp = new TempFolder();
        using var host = new Host(temp);
        Seed(host, "Základ", Wednesday);
        host.W.OpenNewTimed(Wednesday, 9 * 60); Pump();
        host.Type("Událost při chybě");
        host.Editor.FocusDetails();
        Field(host.Editor.DetailField, "Poznámka k události");
        File.SetAttributes(temp.File, FileAttributes.ReadOnly);
        try
        {
            Task stop = host.Module.ShutdownAsync(CancellationToken.None);
            for (int i = 0; i < 100 && !stop.IsCompleted; i++) Pump(1);
            Assert.True(stop.IsCompletedSuccessfully, "Shutdown completes");
            string offer = host.Offers.Single().Text;
            Assert.True(offer.StartsWith("Událost při chybě") && offer.Contains("Datum: 2. 12. 2026") && offer.Contains("Čas: 09:00–10:00 (1 h)") &&
                offer.Contains("Druh: Jiné") && offer.Contains("Poznámka k události"), "Copy offer has every field: " + offer);
            Assert.Equal(offer, host.Clipboarded.Single(), "Copied");
        }
        finally { File.SetAttributes(temp.File, FileAttributes.Normal); }
    }

    private static void Details()
    {
        using var host = new Host();
        KalendarWorkspace w = host.W;
        NoteEditor e = host.Editor;
        w.OpenNew(Wednesday);
        host.Type("S podrobnostmi");
        Key(Keys.Control | Keys.D);
        Field(e.DetailField, "Řádek jedna");
        Key(Keys.Enter);
        Assert.True(e.Active && host.Notes.Count == 0, "Enter in details does not save");
        const string text = "Řádek jedna\r\nŘádek dvě – ěščřžýáíé ✓ 😀";
        Field(e.DetailField, text);
        Key(Keys.Control | Keys.Enter);
        CalendarNote saved = Single(host, "S podrobnostmi");
        Assert.Equal("Řádek jedna\nŘádek dvě – ěščřžýáíé ✓ 😀", saved.Detail, "Lines and Unicode kept");
        Assert.Equal(2, CalendarTransfer.Read(host.Temp.Root).Schema, "Details use schema 2");
        Assert.True(host.Row(Wednesday).Lines.Single(l => l.Note.Id == saved.Id).ToolTipText.Contains("Řádek dvě"), "Tooltip shows details");
        w.CopyWeek();
        Assert.True(host.Clipboarded.Last().Contains("S podrobnostmi") && !host.Clipboarded.Last().Contains("Řádek"), "Week copy without details");
        w.SearchBox.Text = "radek dve";
        w.RunSearch();
        Assert.True(w.Results.Single().Note.Id == saved.Id, "Search finds details without diacritics");
        w.SearchBox.Text = ""; w.RunSearch();

        w.OpenEdit(saved.Id, Wednesday); Pump();
        Assert.True(e.DetailField.Visible && e.DetailText == text.Replace("\r\n", Environment.NewLine), "Edit opens details");
        string tooLong = new('a', CalendarNote.MaxDetailLength + 1);
        Field(e.DetailField, tooLong);
        Key(Keys.Control | Keys.Enter);
        Assert.True(e.Active && e.DetailField.Text == tooLong && w.NoticeText!.Contains("nejvýše 2") && w.Book.Document.Find(saved.Id)!.Detail == saved.Detail,
            "Over the limit: refused without truncation");
        Field(e.DetailField, new string('b', CalendarNote.MaxDetailLength));
        Key(Keys.Control | Keys.Enter);
        Assert.Equal(CalendarNote.MaxDetailLength, w.Book.Document.Find(saved.Id)!.Detail!.Length, "Exactly 2 000 saved");
        w.OpenEdit(saved.Id, Wednesday); Pump();
        Field(e.DetailField, "   ");
        e.SaveButton.PerformClick(); Pump();
        Assert.True(w.Book.Document.Find(saved.Id)!.Detail == null && !e.Active, "Empty details mean none; Save button saves");
    }

    private static void UndoTimedDetails()
    {
        using var host = new Host();
        KalendarWorkspace w = host.W;
        CalendarNote note = w.Book.Add(new NoteDraft("Smazaná událost", Wednesday, Wednesday, NoteKind.Lekar, new TimeSlot(600, 45), "Doklady s sebou")).Note!;
        w.ShowWeek(w.Week, Wednesday); Pump();
        w.DayView.FocusNote(note.Id); Pump();
        Key(Keys.Delete);
        Assert.True(w.Book.Document.Find(note.Id) == null && w.UndoVisible, "Deleted");
        Key(Keys.Control | Keys.Z);
        Assert.Equal(note, w.Book.Document.Find(note.Id), "Undo restores time and details");
    }

    private static void SearchOverviewCopy()
    {
        using var host = new Host();
        KalendarWorkspace w = host.W;
        CalendarNote late = w.Book.Add(new NoteDraft("Porada Alfa", Wednesday, Wednesday, NoteKind.Jine, new TimeSlot(600, 60), "Rozpočet")).Note!;
        CalendarNote early = w.Book.Add(new NoteDraft("Porada Beta", Wednesday, Wednesday, NoteKind.Jine, new TimeSlot(480, 30))).Note!;
        CalendarNote plain = Seed(host, "Porada bez času", Wednesday);
        CalendarNote range = Seed(host, "Volno na hory", Wednesday, Friday, NoteKind.Volno);
        w.ShowWeek(w.Week, Wednesday); Pump();
        w.SearchBox.Text = "porada";
        w.RunSearch();
        Assert.True(w.Results.Select(r => r.Note.Id).SequenceEqual([plain.Id, early.Id, late.Id]), "Untimed first, then chronologically");
        Assert.True(w.Results[1].DateLabel.EndsWith("08:00–08:30") && !w.Results[0].DateLabel.Contains(':'), "Times in results");
        w.SearchBox.Text = ""; w.RunSearch();
        Assert.Equal(1, w.Upcoming.Count(i => i.Note.Id == range.Id), "Multi-day note once in the overview");
        Assert.Equal("dnes 08:00–08:30", w.Upcoming.Single(i => i.Note.Id == early.Id).DateLabel, "Overview time");
        w.CopyWeek();
        string copy = host.Clipboarded.Last();
        Assert.True(copy.Contains("Jiné – 08:00–08:30 Porada Beta; Jiné – 10:00–11:00 Porada Alfa") && copy.Contains("Jiné – Porada bez času; ") &&
            copy.Contains("Volno – Volno na hory (" + DateText.NoteRange(Wednesday, Friday) + ")") && !copy.Contains("Rozpočet"), "Week copy with intervals: " + copy);
    }

    private static void RestartAndBackup()
    {
        var copy = new TempFolder();
        CalendarNote timed, plain;
        using (var host = new Host())
        {
            host.W.OpenNew(Wednesday);
            host.Type("Rychlá před restartem");
            Key(Keys.Enter);
            Key(Keys.Escape);
            host.W.OpenNewTimed(Thursday, 13 * 60 + 30); Pump();
            host.Type("Událost před restartem");
            Key(Keys.Control | Keys.D);
            Field(host.Editor.DetailField, "Podrobnosti před restartem");
            Key(Keys.Control | Keys.Enter);
            timed = Single(host, "Událost před restartem");
            plain = Single(host, "Rychlá před restartem");
            Assert.True(host.Module.ShutdownAsync(CancellationToken.None).Wait(2000), "Shutdown");
            File.Copy(host.Temp.File, copy.File);
        }
        using (var reopened = new Host(copy))
        {
            Assert.True(reopened.W.Book.Document.Find(timed.Id) == timed && reopened.W.Book.Document.Find(plain.Id) == plain, "Both survive restart");
        }
        // Host smazal složku kopie; záloha a obnova jdou přes nový zdroj se stejnými záznamy.
        var temp = new TempFolder();
        string source = Path.Combine(temp.Root, "source");
        TransferTests.Save(source, CalendarDocument.Create([plain, timed], 3));
        byte[] backup = TransferTests.Export(temp, source);
        var preview = TransferTests.PreviewWith(temp.Root, backup, RestoreMode.Replace);
        Assert.Equal(RestoreOutcome.Committed, TransferTests.Apply(temp, preview).Outcome);
        CalendarDocument restored = CalendarTransfer.Read(temp.Root);
        Assert.True(restored.Find(timed.Id) == timed && restored.Find(plain.Id) == plain && restored.Schema == 2, "Backup and restore keep both");
        temp.Dispose();
    }

    private static void EditorPerformance()
    {
        TempFolder temp = LargeCalendar();
        using var host = new Host(temp);
        KalendarWorkspace w = host.W;
        CalendarNote target = w.Book.Document.On(Wednesday).First(n => n.IsTimed);
        var opens = new List<double>();
        var edits = new List<double>();
        var toggles = new List<double>();
        for (int i = 0; i < 10; i++)
        {
            opens.Add(MeasureUi(() => w.OpenNewTimed(Wednesday, 600)));
            w.CancelEdit();
            edits.Add(MeasureUi(() => w.OpenEdit(target.Id, Wednesday)));
            w.CancelEdit();
            w.OpenNew(Thursday);
            toggles.Add(MeasureUi(() => w.Editor.TypeField.SelectedIndex = w.Editor.Timed ? (int)RecordMode.Note : (int)RecordMode.Event));
            w.CancelEdit();
            Pump(1);
        }
        w.OpenNewTimed(Wednesday, 600);
        host.Type("Měřené uložení");
        double save = MeasureUi(() => w.TryCommit(continueNew: false));
        w.SearchBox.Text = "smyšlená 12";
        double search = MeasureUi(() => w.RunSearch());
        w.SearchBox.Text = ""; w.RunSearch();
        opens.Sort(); edits.Sort(); toggles.Sort();
        Console.WriteLine($"  CAL-S3 5 000/1 500: new event median {opens[5]:0.0} / max {opens[^1]:0.0} ms, edit median {edits[5]:0.0} / max {edits[^1]:0.0} ms, " +
            $"Přidat čas median {toggles[5]:0.0} / max {toggles[^1]:0.0} ms, save {save:0} ms, search {search:0} ms");
        Assert.True(host.Notes.Count == 5001 && Single(host, "Měřené uložení").IsTimed, "Saved");
        // Vlastní limity CAL-S3 (8.1 limit editoru nestanovuje): medián otevření a úpravy pod hranicí vnímané prodlevy
        // 200 ms, přesun konceptu mezi hostiteli („Přidat čas“: přepnutí výběru dne, rozvržení panelu i týdne) do 250 ms;
        // maximum do 400 ms. Naměřené hodnoty bez zátěže jsou výrazně nižší (zapsáno v CALENDAR_RH077, kap. 14).
        Assert.True(opens[5] < 200 && edits[5] < 200 && toggles[5] < 250 && opens[^1] < 400 && edits[^1] < 400 && toggles[^1] < 400,
            $"Editor too slow: open {opens[5]:0} / {opens[^1]:0}, edit {edits[5]:0} / {edits[^1]:0}, toggle {toggles[5]:0} / {toggles[^1]:0} ms");
        Assert.True(save < 1000 && search < 1000, $"Save {save:0} / search {search:0} ms over the 8.1 limits");
    }
}
