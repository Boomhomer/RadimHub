using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using RadimHub.Contracts;
using RadimHub.Controls;
using RadimHub.Modules.Kalendar;
using RadimHub.Modules.Kalendar.Data;
using RadimHub.Modules.Kalendar.UI;

/// <summary>
/// Blok 2: týden a poznámky ve skutečném okně WinForms. Vyžaduje interaktivní relaci Windows.
/// Klávesy jdou cestou smyčky zpráv: PreProcessMessage a poté WM_KEYDOWN do okna prvku.
/// </summary>
internal static partial class UiTests
{
    // Středa 2. 12. 2026, týden 49. Čas je v UTC, místní pásmo testu je také UTC.
    private static readonly DateTimeOffset Start = new(2026, 12, 2, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Wednesday = new(2026, 12, 2);

    public static void Register(Action<string, Action> run, string? screenshots, bool realClipboard = false)
    {
        run("CAL-EVT UI", () => Modern(screenshots));
        run("UI: Enter saves and prepares the next entry, Esc discards it", EnterAndEscape);
        run("UI: moving between text, kind and date keeps the entry open", FieldsKeepEntry);
        run("UI: click elsewhere saves non-empty text and drops empty entry", ClickElsewhere);
        run("UI: kind is detected for new text but never overrides manual or edited kind", KindDetection);
        run("UI: edit keeps id, empty edit changes nothing, Esc cancels", EditNote);
        run("UI: week change and Home keep unsaved text on save failure", SaveFailureKeepsDraft);
        run("UI: multi-day note across week and year boundary", MultiDay);
        run("UI: Delete removes note, Delete in text only edits text, undo for 10 s", DeleteAndUndo);
        run("UI: keyboard selects days in week, Enter edits only in day", Keyboard);
        run("UI: today highlight follows midnight", Midnight);
        run("UI: corrupt file shows error and keeps text open", CorruptFile);
        run("UI: closing saves draft or offers copy without exception", () => Shutdown(realClipboard: false));
        if (realClipboard) run("UI: closing copies the draft to the real Windows clipboard (--clipboard)", () => Shutdown(realClipboard: true));
        run("UI: day grows with notes, weekend rows are lower, holiday shown", Layout);
        run("UI: marker and text contrast on rows, hover and selection", Contrast);
        RegisterOverview(run);
        RegisterFinal(run, screenshots);
        RegisterNameDays(run, screenshots);
        RegisterBridges(run, screenshots);
        RegisterCopyWeek(run, screenshots, realClipboard);
        RegisterDateWords(run, screenshots);
        RegisterTimed(run, screenshots);
        RegisterSplit(run, screenshots);
        RegisterEvents(run, screenshots);
        if (screenshots != null) run("UI: screenshots in both themes", () => Screenshots(screenshots));
    }

    // ---- prostředí -------------------------------------------------------------------------

    private sealed class Host : IDisposable
    {
        public readonly TempFolder Temp;
        public readonly ManualTime Time;
        public readonly Form Form;
        public readonly KalendarModule Module;
        public readonly List<(string Text, string Error)> Offers = [];
        public bool CopyAnswer = true;
        /// <summary>Texty, které by modul vložil do schránky; skutečnou schránku běžné testy nepoužívají.</summary>
        public readonly List<string> Clipboarded = [];

        public Host(TempFolder? temp = null, DateTimeOffset? now = null, HubTheme theme = HubTheme.Dark, Size? size = null,
            Func<IDisposable>? enterWriter = null)
        {
            Temp = temp ?? new TempFolder();
            Time = new ManualTime(now ?? Start);
            Module = new KalendarModule(Time, (text, error) => { Offers.Add((text, error)); return CopyAnswer; }, enterWriter);
            Module.Initialize(new ModuleContext(Temp.Root, new NoTasks(), CancellationToken.None));
            Module.ApplyTheme(theme);
            Form = new Form
            {
                Text = "Kalendář – test", StartPosition = FormStartPosition.Manual, Location = new Point(40, 40),
                ClientSize = size ?? new Size(1180, 760), AutoScaleMode = AutoScaleMode.Dpi,
            };
            Form.Controls.Add(Module.Screen);
            Form.Show();
            Form.Activate();
            W.SetClipboard = Clipboarded.Add;
            Pump();
        }

        public KalendarWorkspace W => Module.Workspace!;
        public NoteEditor Editor => W.Editor;
        public DayRow Row(DateOnly day) => W.Rows.Single(r => r.Day == day);
        public IReadOnlyList<CalendarNote> Notes => W.Book.Document.Notes;

        public void Type(string text)
        {
            Editor.TextField.Focus();
            Editor.TextField.Text = text;
            Editor.TextField.SelectionStart = text.Length;
            Pump();
        }

        public void Dispose()
        {
            if (!Module.ShutdownAsync(CancellationToken.None).Wait(TimeSpan.FromSeconds(5)))
                throw new TimeoutException("Shutdown did not finish");
            Form.Controls.Clear();
            Module.Dispose();
            Form.Dispose();
            Temp.Dispose();
        }
    }

    private sealed class NoTasks : ITaskService
    {
        public IReadOnlyList<WorkInfo> Snapshot => [];
        public Guid Start(string moduleId, string name, Func<CancellationToken, IProgress<double>, Task> operation) =>
            throw new InvalidOperationException("Kalendář nemá spouštět úlohy.");
        public bool Cancel(Guid id) => false;
    }

    private static void Pump(int rounds = 6)
    {
        for (int i = 0; i < rounds; i++) { Application.DoEvents(); Thread.Sleep(5); }
        RestoreThreadFocus();
    }

    [DllImport("user32.dll")] private static extern nint SendMessage(nint hwnd, int msg, nint wParam, nint lParam);

    /// <summary>Stisk klávesy na prvku s fokusem: stejná cesta jako smyčka zpráv WinForms.</summary>
    private static void Key(Keys key, Control? expectedTarget = null)
    {
        Control target = Focused() ?? throw new InvalidOperationException("No focused control (and none remembered by the active form)");
        if (expectedTarget != null && target != expectedTarget)
            throw new InvalidOperationException($"Key {key}: expected focus on {expectedTarget.Name}, actual {target.Name}, modifiers {Control.ModifierKeys}");
        var message = Message.Create(target.Handle, 0x0100, (nint)key, 0);
        if (!target.PreProcessMessage(ref message)) SendMessage(target.Handle, 0x0100, (nint)key, 0);
        Pump(2);
        if (!target.IsDisposed && target.IsHandleCreated) SendMessage(target.Handle, 0x0101, (nint)key, unchecked((nint)0xC0000001));
        Pump();
    }

    [DllImport("user32.dll")] private static extern nint GetFocus();
    [DllImport("user32.dll")] private static extern nint SetFocus(nint hwnd);

    private static Control? Focused()
    {
        RestoreThreadFocus();
        return Control.FromHandle(GetFocus()) ?? Control.FromChildHandle(GetFocus());
    }

    /// <summary>Počet obnovení fokusu po ztrátě aktivace okna testu (zapisuje se do protokolu).</summary>
    internal static int FocusRestores;

    /// <summary>
    /// R12: když uživatel během běhu klikne do jiné aplikace, okno testu se deaktivuje a Windows vláknu odebere fokus
    /// (<c>GetFocus</c> = 0), WinForms si ale aktivní prvek pamatuje. Stejně jako návrat uživatele do okna vrátí fokus
    /// vlákna na zapamatovaný prvek; <c>ActiveControl</c> se nemění, takže nevzniká Leave ani Enter a stav aplikace
    /// zůstává. Skutečnou ztrátu fokusu v aplikaci (fokus na jiném prvku nebo na formuláři) to nezakryje.
    /// </summary>
    private static void RestoreThreadFocus()
    {
        if (GetFocus() != 0) return;
        Form? form = Application.OpenForms.Cast<Form>().LastOrDefault(f => f.Visible && !f.IsDisposed);
        Control? leaf = form;
        while (leaf is ContainerControl { ActiveControl: { } next }) leaf = next;
        if (form == null || leaf == null || leaf == form || !leaf.CanFocus) return;
        SetFocus(leaf.Handle);
        Application.DoEvents();
        if (GetFocus() == 0) return;
        FocusRestores++;
        Console.WriteLine($"  [R12] thread focus restored to '{leaf.Name}' after the test window lost activation");
    }

    private static CalendarNote Seed(Host host, string text, DateOnly from, DateOnly? to = null, NoteKind kind = NoteKind.Jine)
    {
        BookResult result = host.W.Book.Add(text, from, to, kind);
        Assert.True(result.Success, result.Error ?? "seed failed");
        host.W.ShowWeek(host.W.Week);
        Pump();
        return result.Note!;
    }

    // ---- testy -----------------------------------------------------------------------------

    private static void EnterAndEscape()
    {
        using var host = new Host();
        host.W.OpenNew(Wednesday);
        Pump();
        Assert.True(host.Editor.Active && host.Editor.TextField.Focused, "Editor not focused after opening");
        host.Type("Porada týmu Alfa");
        Key(Keys.Enter);
        Assert.Equal(1, host.Notes.Count);
        Assert.True(host.Editor.Active && host.Editor.Mode == EditorMode.New && host.Editor.HostDay == Wednesday, "Next entry not prepared");
        Assert.Equal("", host.Editor.Draft);
        Assert.True(host.Editor.TextField.Focused, "Focus must stay in the next entry");
        host.Type("Druhá poznámka");
        Key(Keys.Enter);
        Assert.True(host.W.Book.Document.On(Wednesday).Select(n => n.Text).SequenceEqual(["Porada týmu Alfa", "Druhá poznámka"]));
        Assert.Equal(2, host.Row(Wednesday).Lines.Count);
        host.Type("Tohle zahodím");
        Key(Keys.Escape);
        Assert.True(!host.Editor.Active && host.Notes.Count == 2, "Esc must discard the entry");
        Assert.True(host.W.DayView.Header.Focused, "Focus returns to the day header after Esc");
        host.W.OpenNew(Wednesday);
        Pump();
        Key(Keys.Enter);
        Assert.Equal(2, host.Notes.Count);
    }

    private static void FieldsKeepEntry()
    {
        using var host = new Host();
        host.W.OpenNew(Wednesday);
        host.Type("Lékař – kontrola");
        Assert.Equal(NoteKind.Lekar, host.Editor.Kind);
        host.Editor.KindField.Focus(); Pump();
        host.Editor.ToField.Focus(); Pump();
        host.Editor.TextField.Focus(); Pump();
        host.Editor.ToField.Focus(); Pump();
        Assert.True(host.Editor.Active && host.Notes.Count == 0, "Moving between fields ended the entry");
        host.Editor.ToField.Text = "4. 12.";
        Key(Keys.Enter);
        CalendarNote note = host.Notes.Single();
        Assert.Equal(new DateOnly(2026, 12, 4), note.To);
        Assert.Equal(NoteKind.Lekar, note.Kind);

        host.W.OpenNew(Wednesday);
        host.Type("Chybné datum");
        host.Editor.ToField.Focus();
        host.Editor.ToField.Text = "31. 2.";
        Key(Keys.Enter);
        Assert.True(host.Editor.Active && host.Editor.ToField.InvalidInput && host.W.MessageIsError, "Invalid date must keep entry open");
        Assert.Equal(1, host.Notes.Count);
        host.Editor.ToField.Text = "";
        Key(Keys.Enter);
        Assert.Equal(2, host.Notes.Count);
    }

    private static void ClickElsewhere()
    {
        using var host = new Host();
        host.W.OpenNew(Wednesday);
        host.Type("Uloží se kliknutím jinam");
        host.Row(Wednesday.AddDays(1)).Focus();
        Pump();
        Assert.True(!host.Editor.Active && host.Notes.Single().Text == "Uloží se kliknutím jinam", "Focus elsewhere did not save");

        host.W.OpenNew(Wednesday);
        host.Type("   ");
        host.Row(Wednesday.AddDays(-1)).Focus();
        Pump();
        Assert.True(!host.Editor.Active && host.Notes.Count == 1, "Empty entry must be discarded");

        host.W.OpenNew(Wednesday);
        host.Type("Klik do jiného dne");
        host.W.OpenNew(Wednesday.AddDays(2)); // klik do volného místa jiného dne
        Pump();
        Assert.True(host.Notes.Count == 2 && host.Editor.HostDay == Wednesday.AddDays(2) && host.Editor.Draft == "", "Click into another day");
        host.Type("Klik na záhlaví");
        // Záhlaví není fokusovatelné: klik na něj musí rozepsaný text uložit.
        var down = typeof(Control).GetMethod("OnMouseDown", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        down.Invoke(host.W.WeekTitle, [new MouseEventArgs(MouseButtons.Left, 1, 2, 2, 0)]);
        Pump();
        Assert.True(host.Editor.Active && host.Notes.Count == 2, "Week header must leave the draft alone");
        Click(host.Row(host.W.SelectedDay)); Pump();
        Assert.True(host.Editor.Active && host.Notes.Count == 2, "Selecting the current day keeps the draft");
        host.Editor.SaveButton.PerformClick();
        Assert.True(host.Notes.Count == 3, "Save in day panel");
    }

    private static void KindDetection()
    {
        using var host = new Host();
        host.W.OpenNew(Wednesday);
        host.Type("dnes HO");
        Assert.Equal(NoteKind.HomeOffice, host.Editor.Kind);
        host.Type("dnes HO, odpoledne lékař");
        Assert.Equal(NoteKind.HomeOffice, host.Editor.Kind, "First occurrence decides");
        host.Type("porada");
        Assert.Equal(NoteKind.Jine, host.Editor.Kind);
        host.Editor.KindField.Focus(); Pump();
        Key(Keys.Up); // ruční výběr z klávesnice: Jiné → Lékař
        Assert.True(host.Editor.KindManual && host.Editor.Kind == NoteKind.Lekar, "Manual selection not recorded");
        host.Type("porada a pak volno");
        Assert.Equal(NoteKind.Lekar, host.Editor.Kind, "Manual kind must not change");
        Key(Keys.Enter);
        CalendarNote note = host.Notes.Single();
        Assert.Equal(NoteKind.Lekar, note.Kind);

        host.W.OpenEdit(note.Id, Wednesday);
        Pump();
        host.Type("teď volno");
        Assert.Equal(NoteKind.Lekar, host.Editor.Kind, "Edited note kind must not change automatically");
        Key(Keys.Escape);
    }

    private static void EditNote()
    {
        using var host = new Host();
        CalendarNote a = Seed(host, "První", Wednesday);
        CalendarNote b = Seed(host, "Druhá", Wednesday);
        host.W.OpenEdit(a.Id, Wednesday);
        Pump();
        Assert.True(host.Editor.Mode == EditorMode.Edit && host.Editor.FromField.Visible, "Edit shows from date");
        Assert.True(host.Row(Wednesday).Lines.Single(l => l.Note.Id == a.Id).Visible == false, "Edited line replaced by editor");
        host.Type("První upravená");
        host.Editor.ToField.Text = "3. 12. 2026";
        Key(Keys.Enter);
        CalendarNote edited = host.W.Book.Document.Find(a.Id)!;
        Assert.True(edited.Text == "První upravená" && edited.To == Wednesday.AddDays(1) && edited.Sequence == a.Sequence);
        Assert.True(host.W.Book.Document.On(Wednesday).Select(n => n.Id).SequenceEqual([a.Id, b.Id]), "Order kept after edit");
        Assert.True(!host.Editor.Active, "Edit closes after Enter");

        host.W.OpenEdit(b.Id, Wednesday);
        host.Type("   ");
        Key(Keys.Enter);
        Assert.True(host.W.Book.Document.Find(b.Id) == b && host.W.NoticeText!.Contains("beze změny"), "Empty edit must not change or delete");

        host.W.OpenEdit(b.Id, Wednesday);
        host.Type("Zahozená změna");
        Key(Keys.Escape);
        Assert.Equal(b, host.W.Book.Document.Find(b.Id));

        host.W.OpenEdit(b.Id, Wednesday);
        host.Editor.FromField.Text = "5. 12. 2026";
        host.Editor.ToField.Text = "1. 12. 2026";
        host.Editor.TextField.Focus();
        Key(Keys.Enter);
        Assert.True(host.Editor.Active && host.W.MessageIsError, "End before start must be refused");
        host.Editor.FromField.Text = "1. 12.";
        host.Editor.ToField.Text = "";
        Key(Keys.Enter);
        Assert.Equal(new DateOnly(2026, 12, 1), host.W.Book.Document.Find(b.Id)!.From);
    }

    private static void SaveFailureKeepsDraft()
    {
        using var host = new Host();
        Seed(host, "Základ", Wednesday);
        IsoWeek week = host.W.Week;
        File.SetAttributes(host.Temp.File, FileAttributes.ReadOnly);
        try
        {
            host.W.OpenNew(Wednesday);
            host.Type("Neuloží se");
            Assert.True(!host.W.ShowWeek(week.Next), "Week change must fail");
            Assert.True(host.W.Week == week && host.Editor.Active && host.Editor.Draft == "Neuloží se" && host.W.MessageIsError);
            Key(Keys.PageDown);
            Assert.True(host.W.Week == week && host.Editor.Draft == "Neuloží se", "PageDown moved week despite failure");
            Assert.True(!host.W.ShowToday() && host.Editor.Active, "Today must fail too");

            host.W.Visible = false; // Domů skryje modul
            Pump();
            Assert.True(host.Editor.Active && host.Editor.Draft == "Neuloží se", "Draft lost on Home");
            host.W.Visible = true;
            Pump();
            Assert.True(host.Editor.Active && host.Editor.Draft == "Neuloží se", "Draft lost after returning");
            Key(Keys.Enter);
            Assert.True(host.Editor.Active && host.Editor.Draft == "Neuloží se" && host.Notes.Count == 1, "Enter on failure must keep text");
        }
        finally { File.SetAttributes(host.Temp.File, FileAttributes.Normal); }
        Key(Keys.PageDown);
        Assert.True(host.W.Week == week.Next && !host.Editor.Active && host.Notes.Count == 2, "Week change after recovery must save");
        Assert.True(!host.W.MessageIsError, "Error must clear after success");

        host.W.OpenNew(host.W.Week.Monday);
        host.Type("Uloží se při návratu Domů");
        host.W.Visible = false;
        Pump();
        Assert.True(!host.Editor.Active && host.Notes.Count == 3, "Home must save non-empty text");
        host.W.Visible = true;
    }

    private static void MultiDay()
    {
        using var host = new Host();
        CalendarNote trip = Seed(host, "Dovolená přes Nový rok", new DateOnly(2026, 12, 24), new DateOnly(2027, 1, 5), NoteKind.Volno);
        int[] Counts() => host.W.Rows.Select(r => r.Lines.Count(l => l.Note.Id == trip.Id)).ToArray();
        host.W.ShowWeek(new IsoWeek(2026, 52)); Pump();
        Assert.True(Counts().SequenceEqual([0, 0, 0, 1, 1, 1, 1]), "Week 52");
        Assert.True(host.Row(new DateOnly(2026, 12, 24)).Holiday == "Štědrý den");
        host.W.ShowWeek(new IsoWeek(2026, 52).Next); Pump();
        Assert.True(host.W.Week == new IsoWeek(2026, 53) && Counts().All(c => c == 1), "Week 53 incl. weekend and holiday");
        Assert.Equal("Týden 53", host.W.WeekTitle.Text);
        Assert.Equal("28. 12. 2026 – 3. 1. 2027", host.W.WeekRange.Text);
        NoteLine line = host.Row(new DateOnly(2027, 1, 1)).Lines.Single();
        Assert.True(line.AccessibleName!.Contains("24. 12. 2026 – 5. 1. 2027") && line.ToolTipText.Contains("Volno (kolečko)"), "Range/kind text");
        host.W.ShowWeek(host.W.Week.Next); Pump();
        Assert.True(host.W.Week == new IsoWeek(2027, 1) && Counts().SequenceEqual([1, 1, 0, 0, 0, 0, 0]), "Week 1 of 2027");
        Assert.Equal(1, host.Notes.Count);

        host.W.OpenNew(new DateOnly(2027, 1, 7));
        host.Type("Přes víkend");
        host.Editor.ToField.Text = "11. 1.";
        Key(Keys.Enter);
        Key(Keys.Escape);
        CalendarNote weekend = host.Notes.Single(n => n.Text == "Přes víkend");
        Assert.Equal(new DateOnly(2027, 1, 11), weekend.To);
        Assert.True(host.Row(new DateOnly(2027, 1, 9)).Lines.Any(l => l.Note.Id == weekend.Id), "Shown on Saturday");
    }

    private static void DeleteAndUndo()
    {
        using var host = new Host();
        CalendarNote a = Seed(host, "A", Wednesday);
        CalendarNote b = Seed(host, "B", Wednesday);
        CalendarNote c = Seed(host, "C", Wednesday);

        host.W.OpenEdit(b.Id, Wednesday);
        Pump();
        Key(Keys.Delete); // při psaní maže Delete jen text
        Assert.True(host.Notes.Count == 3 && host.Editor.Active, "Delete in text field must not delete note");
        Key(Keys.Escape);

        host.Row(Wednesday).Lines.Single(l => l.Note.Id == b.Id).Focus();
        Pump();
        Key(Keys.Delete);
        Assert.True(host.Notes.Count == 3, "Week is read-only");
        host.W.DayView.FocusNote(b.Id);
        Pump();
        Key(Keys.Delete);
        Assert.True(host.Notes.Count == 2 && host.W.UndoVisible, "Delete key or undo offer failed");
        host.Row(Wednesday).Focus(); Pump();
        Key(Keys.Control | Keys.Z);
        Assert.True(host.Notes.Count == 2, "Week shortcut cannot undo a deletion");
        host.Time.Advance(TimeSpan.FromSeconds(9));
        host.W.UndoButton.PerformClick();
        Pump();
        Assert.True(host.W.Book.Document.On(Wednesday).Select(n => n.Id).SequenceEqual([a.Id, b.Id, c.Id]), "Undo order");
        Assert.True(!host.W.UndoVisible, "Undo offer must disappear");

        host.W.DayView.FocusNote(c.Id);
        Pump();
        Key(Keys.Delete);
        host.Time.Advance(TimeSpan.FromSeconds(10));
        Thread.Sleep(300);
        Pump();
        Assert.True(!host.W.UndoVisible && !host.W.Undo(), "Undo after 10 s must be gone");
        Assert.Equal(2, host.Notes.Count);

        ToolStripItem delete = host.W.NoteMenu.Items["MenuDelete"]!;
        Assert.True(delete.Text == "Smazat" && host.Row(Wednesday).Lines.All(l => l.ContextMenuStrip == null) && host.W.DayView.Lines.All(l => l.ContextMenuStrip == host.W.NoteMenu), "Context menu");
    }

    private static void Keyboard()
    {
        using var host = new Host();
        CalendarNote a = Seed(host, "Úterní", Wednesday.AddDays(-1));
        host.Row(Wednesday.AddDays(-2)).Focus();
        Pump();
        Key(Keys.Down);
        Assert.True(host.Row(Wednesday.AddDays(-1)).Focused, "Down to Tuesday");
        Key(Keys.Down);
        Assert.True(host.Row(Wednesday.AddDays(-1)).Lines.Single().Focused, "Down into note");
        Key(Keys.Enter);
        Assert.True(!host.Editor.Active && host.W.SelectedDay == a.From, "Enter in week selects");
        host.W.DayView.FocusNote(a.Id); Pump();
        Key(Keys.Enter);
        Assert.True(host.Editor.Active && host.Editor.NoteId == a.Id && host.Editor.TextField.Focused, "Enter opens edit");
        Key(Keys.Escape);
        Assert.True(host.W.DayView.Lines.Single().Focused, "Esc returns to note in day panel");
        host.Row(Wednesday.AddDays(-1)).Lines.Single().Focus(); Pump();
        Key(Keys.Down);
        Assert.True(host.Row(Wednesday).Focused, "Down to Wednesday");
        Key(Keys.Enter);
        Assert.True(!host.Editor.Active && host.W.SelectedDay == Wednesday, "Enter on day selects only");
        Key(Keys.Escape);
        Key(Keys.PageDown);
        Assert.Equal(new IsoWeek(2026, 50), host.W.Week);
        Key(Keys.PageUp);
        Key(Keys.PageUp);
        Assert.Equal(new IsoWeek(2026, 48), host.W.Week);
        host.W.ShowToday();
        Pump();
        Assert.True(host.W.Week == new IsoWeek(2026, 49) && host.Row(Wednesday).Focused, "Today button focuses today");
        Assert.True(host.Row(Wednesday).AccessibleName!.StartsWith("Středa 2. prosince 2026, dnes"), "Accessible day name: " + host.Row(Wednesday).AccessibleName);
        Assert.True(host.Row(Wednesday.AddDays(-1)).Lines.Single().AccessibleName == "Jiné: Úterní", "Accessible note name");
    }

    private static void Midnight()
    {
        using var host = new Host(now: new DateTimeOffset(2026, 12, 2, 23, 59, 50, TimeSpan.Zero));
        Assert.True(host.Row(Wednesday).IsToday && !host.Row(Wednesday.AddDays(1)).IsToday);
        host.Time.Advance(TimeSpan.FromSeconds(20));
        host.W.CheckClock();
        Pump();
        Assert.True(!host.Row(Wednesday).IsToday && host.Row(Wednesday.AddDays(1)).IsToday && host.W.Today == Wednesday.AddDays(1), "Midnight");
        Assert.Equal(new IsoWeek(2026, 49), host.W.Week);
    }

    private static void CorruptFile()
    {
        var temp = new TempFolder();
        byte[] corrupt = "{nepoškoditelné? ne"u8.ToArray();
        File.WriteAllBytes(temp.File, corrupt);
        using var host = new Host(temp);
        Assert.True(host.W.MessageIsError && host.W.NoticeText!.Contains("poškozený"), "Corrupt file not reported");
        host.W.OpenNew(Wednesday);
        host.Type("Nelze uložit");
        Key(Keys.Enter);
        Assert.True(host.Editor.Active && host.Editor.Draft == "Nelze uložit", "Draft must stay");
        Assert.SameBytes(corrupt, temp.File);
        Key(Keys.Escape);
        Assert.True(host.W.MessageIsError, "Block reason must stay visible");
    }

    /// <summary>
    /// Zavření s rozepsaným textem. Bez <paramref name="realClipboard"/> se zápis do schránky jen
    /// zachytí, aby běžné testy nezasahovaly do uživatelovy schránky.
    /// </summary>
    private static void Shutdown(bool realClipboard)
    {
        var temp = new TempFolder();
        using (var host = new Host(temp: new TempFolder()))
        {
            host.W.OpenNew(Wednesday);
            host.Type("Uloží se při zavření");
            Assert.True(host.Module.ShutdownAsync(CancellationToken.None).Wait(2000), "Shutdown");
            Assert.True(host.Notes.Single().Text == "Uloží se při zavření" && host.Offers.Count == 0, "Draft saved on close");
        }

        using var failing = new Host(temp);
        Seed(failing, "Základ", Wednesday);
        failing.W.OpenNew(Wednesday);
        failing.Type("Rozepsaný text při chybě");
        File.SetAttributes(temp.File, FileAttributes.ReadOnly);
        string? clipboard = null;
        if (realClipboard) failing.W.SetClipboard = Clipboard.SetText;
        IDataObject? saved = realClipboard ? Clipboard.GetDataObject() : null;
        try
        {
            Task stop = failing.Module.ShutdownAsync(CancellationToken.None);
            for (int i = 0; i < 100 && !stop.IsCompleted; i++) Pump(1);
            Assert.True(stop.IsCompletedSuccessfully, "Shutdown must complete without exception");
            // CAL-S3: nouzová kopie nese celý koncept (text, datum, druh), ne jen název.
            Assert.True(failing.Offers.Single().Text.StartsWith("Rozepsaný text při chybě" + Environment.NewLine + "Datum: 2. 12. 2026") &&
                failing.Offers[0].Text.Contains("Druh: Jiné") && failing.Offers[0].Error.Length > 0, "Copy offer: " + failing.Offers.SingleOrDefault().Text);
            clipboard = realClipboard ? (Clipboard.ContainsText() ? Clipboard.GetText() : null) : failing.Clipboarded.SingleOrDefault();
        }
        finally
        {
            File.SetAttributes(temp.File, FileAttributes.Normal);
            if (realClipboard)
            {
                if (saved != null) Clipboard.SetDataObject(saved, copy: true); // test nesmí přepsat uživatelovu schránku
                else Clipboard.Clear();
            }
        }
        Assert.Equal(failing.Offers.Single().Text, clipboard, "Clipboard");
        Assert.Equal(1, failing.Notes.Count);
    }

    private static void Layout()
    {
        using var host = new Host();
        DayRow wednesday = host.Row(Wednesday), saturday = host.Row(new DateOnly(2026, 12, 5)), monday = host.Row(new DateOnly(2026, 11, 30));
        Assert.True(saturday.Height < monday.Height, "Weekend rows must be lower");
        int empty = wednesday.Height;
        for (int i = 1; i <= 20; i++) host.W.Book.Add($"Smyšlená poznámka číslo {i} s delším textem, který se musí zkrátit výpustkou na konci řádku", Wednesday, null, (NoteKind)(i % 4));
        host.W.ShowWeek(host.W.Week);
        Pump();
        // CAL-S2 (O8): rozdělená plocha ukazuje nejvýše 5 položek a „+15 dalších“; úzké okno celý seznam jako dřív.
        Assert.True(!host.W.Narrow && wednesday.Lines.Count == 5 && wednesday.MoreCount == 15 && wednesday.More.Visible && wednesday.More.Text == "+15 dalších",
            $"Compact day: lines {wednesday.Lines.Count}, more {wednesday.MoreCount}");
        Assert.True(wednesday.More.Bottom <= wednesday.Height && wednesday.AccessibleName!.Contains("20 poznámek"), "More link inside row, count spoken");
        host.Form.ClientSize = new Size(900, 760);
        Pump();
        Assert.True(host.W.Narrow, "900 px window must use the narrow mode");
        Assert.True(wednesday.Height > empty + 19 * 28 && wednesday.Lines.Count == 20 && !wednesday.More.Visible, $"Day must grow with 20 notes: {empty} -> {wednesday.Height}, lines {wednesday.Lines.Count}");
        Assert.True(host.W.DaysView.VerticalScroll.Visible, "Week must scroll");
        Assert.True(wednesday.Lines.All(l => l.Right <= wednesday.Width), "Lines inside row");
        host.Form.ClientSize = new Size(1180, 760);
        Pump();

        host.W.ShowWeek(IsoWeek.Of(new DateOnly(2026, 11, 17)));
        Pump();
        DayRow holiday = host.Row(new DateOnly(2026, 11, 17));
        Assert.True(holiday.Holiday == "Den boje za svobodu a demokracii a Mezinárodní den studentstva" && holiday.AccessibleName!.Contains("Den boje"), "Holiday");
        // The full name of 17. 11. wraps in the day header; the row grows so the name day below stays visible.
        DayRow ordinary = host.Row(new DateOnly(2026, 11, 18));
        Assert.True(holiday.Height >= holiday.HeaderContentBottom(holiday.HeaderWidth) &&
            holiday.HeaderContentBottom(holiday.HeaderWidth) > ordinary.HeaderContentBottom(ordinary.HeaderWidth), "Long holiday name clipped");

        host.Form.ClientSize = new Size(800 - 16, 560 - 39); // minimální okno Shellu bez rámečku
        host.W.ShowWeek(IsoWeek.Of(Wednesday));
        host.W.OpenEdit(host.Notes[0].Id, Wednesday);
        Pump();
        Assert.True(host.Editor.Height > 40 && host.Editor.ToField.Right <= host.Editor.Width, "Editor wraps in narrow window");
        Assert.True(host.W.SearchBox.Right <= host.W.SearchBox.Parent!.ClientSize.Width, "Search box visible");
        Key(Keys.Escape);
    }

    private static void Contrast()
    {
        foreach (bool dark in new[] { true, false })
        {
            ControlTokens t = ControlTokens.For(dark);
            Color[] surfaces = [t.Panel, t.Canvas, KalendarPalette.Hover(t), KalendarPalette.Selected(t, dark)];
            foreach (Color surface in surfaces)
            {
                foreach (NoteKind kind in Enum.GetValues<NoteKind>())
                {
                    double ratio = KalendarPalette.Contrast(KalendarPalette.Kind(kind, dark), surface);
                    Assert.True(ratio >= 3, $"{(dark ? "Dark" : "Light")} {kind} marker {ratio:0.00} on {surface}");
                }
                Assert.True(KalendarPalette.Contrast(t.Text, surface) >= 4.5, $"Text on {surface}");
                Assert.True(KalendarPalette.Contrast(t.Muted, surface) >= 4.5, $"Muted text on {surface}");
            }
            Assert.True(KalendarPalette.Contrast(KalendarPalette.Accent(dark), KalendarPalette.Selected(t, dark)) >= 3, "Focus outline");
            Assert.True(KalendarPalette.Contrast(KalendarPalette.Ink(dark), t.Panel) >= 4.5, "Today label");
            Assert.True(KalendarPalette.Contrast(KalendarPalette.OnAccent(dark), KalendarPalette.Accent(dark)) >= 4.5, "Undo button");
        }
    }

    // ---- snímky -----------------------------------------------------------------------------

    private static void Screenshots(string directory)
    {
        Directory.CreateDirectory(directory);
        foreach (HubTheme theme in new[] { HubTheme.Dark, HubTheme.Light })
        {
            using var host = new Host(theme: theme);
            Seed(host, "Porada týmu Alfa 9:00", new DateOnly(2026, 11, 30));
            Seed(host, "Home office", new DateOnly(2026, 12, 1), kind: NoteKind.HomeOffice);
            Seed(host, "Zubní lékař 14:30", Wednesday, kind: NoteKind.Lekar);
            Seed(host, "Volno – dovolená", new DateOnly(2026, 12, 3), new DateOnly(2026, 12, 8), NoteKind.Volno);
            Seed(host, "Odevzdat smyšlený report", Wednesday);
            host.W.OpenNew(new DateOnly(2026, 12, 4));
            host.Type("dnes HO");
            Pump(20);
            Capture(host.Form, Path.Combine(directory, $"week-{theme}.png"));

            Key(Keys.Escape);
            host.Row(Wednesday).Lines[0].Focus();
            Pump();
            Key(Keys.Delete);
            Pump(20);
            Capture(host.Form, Path.Combine(directory, $"undo-{theme}.png"));

            host.Form.ClientSize = new Size(784, 521);
            host.W.OpenEdit(host.Notes.First(n => n.Kind == NoteKind.Volno).Id, new DateOnly(2026, 12, 3));
            Pump(20);
            Capture(host.Form, Path.Combine(directory, $"narrow-edit-{theme}.png"));
            Key(Keys.Escape);
        }
        OverviewScreenshots(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(directory))!, "block3"));
    }

    [DllImport("user32.dll")] private static extern bool PrintWindow(nint hwnd, nint hdc, uint flags);

    /// <summary>
    /// Snímek vykreslí samo testovací okno (PrintWindow), ne obrazovku: do souboru se tak nikdy
    /// nedostane jiné okno, které testované okno právě překrývá.
    /// </summary>
    private static void Capture(Form form, string path)
    {
        const uint ClientOnly = 1, RenderFullContent = 2;
        Pump(10);
        Size size = form.ClientSize;
        if (size.Width <= 0 || size.Height <= 0) throw new InvalidOperationException("Window has no client area for a screenshot");
        using var bitmap = new Bitmap(size.Width, size.Height);
        using (Graphics g = Graphics.FromImage(bitmap))
        {
            nint hdc = g.GetHdc();
            bool ok;
            try { ok = PrintWindow(form.Handle, hdc, ClientOnly | RenderFullContent); }
            finally { g.ReleaseHdc(hdc); }
            if (!ok) throw new InvalidOperationException("PrintWindow failed");
        }
        bitmap.Save(path, ImageFormat.Png);
    }
}
