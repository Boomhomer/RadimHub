using System.Text;
using RadimHub.Modules.Kalendar.Data;

/// <summary>Blok 1: data, ukládání, týdny a svátky. Všechna data jsou smyšlená.</summary>
internal static partial class DataTests
{
    private static readonly DateOnly Day = new(2026, 12, 2);

    public static void Register(Action<string, Action> run)
    {
        run("Data: save and reload keeps ids, order, ranges and kinds", RoundTrip);
        run("Data: missing file is an empty calendar and first save creates it", MissingFile);
        run("Data: notes in a day keep entry order, edits keep id and order", EntryOrder);
        run("Data: invalid text and ranges are refused without change", InvalidInput);
        run("Data: write failure keeps memory and file unchanged, later save works", WriteFailure);
        run("Data: corrupt files are never overwritten and block saving", CorruptFiles);
        run("Data: unknown schema is never overwritten and blocks saving", UnknownSchema);
        run("Data: external change blocks saving and keeps foreign bytes", ExternalChange);
        run("Data: file created by someone else before first save is kept", CompetingCreation);
        run("Data: no temporary files remain after success or failure", NoTemporaryFiles);
        StorageTests.Register(run);
        run("Data: delete and undo keep id and order within 10 s window", DeleteUndo);
        run("Data: undo does not overwrite later changes of other notes", UndoKeepsLaterChanges);
        run("Data: failed undo save keeps undo available", UndoFailure);
        run("Data: kind detection uses whole words and first occurrence", Detection);
        run("Calendar: ISO weeks, year boundary and week 53 of 2026", IsoWeeks);
        run("Calendar: leap years and 366-day ranges", LeapYears);
        run("Calendar: Easter and all 13 Czech public holidays", Holidays);
        run("Data: multi-day note spans week and year boundary once", MultiDay);
        RegisterQueries(run);
        RegisterNameDays(run);
        RegisterBridges(run);
        RegisterWeekText(run);
        RegisterDateWords(run);
        RegisterTimed(run);
        RegisterTimeline(run);
        RegisterCalVis(run);
    }

    private static (CalendarBook Book, CalendarStore Store, ManualTime Time) Open(TempFolder temp, ManualTime? time = null)
    {
        var store = new CalendarStore(temp.Root);
        time ??= new ManualTime(new DateTimeOffset(2026, 12, 2, 9, 0, 0, TimeSpan.Zero));
        var book = new CalendarBook(store, time);
        book.Open();
        return (book, store, time);
    }

    private static CalendarNote Added(CalendarBook book, string text, DateOnly from, DateOnly? to = null, NoteKind kind = NoteKind.Jine)
    {
        BookResult result = book.Add(text, from, to, kind);
        Assert.True(result.Success, "Add failed: " + result.Error);
        return result.Note!;
    }

    private static void RoundTrip()
    {
        using var temp = new TempFolder();
        var (book, _, _) = Open(temp);
        CalendarNote a = Added(book, "Smyšlená porada týmu Alfa", Day, kind: NoteKind.Jine);
        CalendarNote b = Added(book, "Volno – výlet", Day.AddDays(1), Day.AddDays(3), NoteKind.Volno);
        CalendarNote c = Added(book, "Lékař 8:30 (smyšlené)", Day, kind: NoteKind.Lekar);
        CalendarNote d = Added(book, "Práce z domu", Day.AddDays(7), kind: NoteKind.HomeOffice);
        CalendarNote e = Added(book, "Uvozovky \"a\" \\ lomítko, emoji 📅 a čeština ěščřžýáíé", Day);

        var (reloaded, _, _) = Open(temp);
        Assert.Equal(5, reloaded.Document.Notes.Length);
        foreach (CalendarNote note in new[] { a, b, c, d, e })
            Assert.Equal(note, reloaded.Document.Find(note.Id), "Reloaded note differs");
        Assert.Equal(book.Document.NextSequence, reloaded.Document.NextSequence);
        string json = File.ReadAllText(temp.File, Encoding.UTF8);
        Assert.True(json.Contains("\"schemaVersion\": 1") && json.Contains("\"from\": \"2026-12-03\"") && json.Contains("\"to\": \"2026-12-05\""),
            "JSON does not use schema number or yyyy-MM-dd dates");
        Assert.True(json.Contains("\"kind\": \"homeOffice\"") && json.Contains("\"kind\": \"lekar\""), "Kinds not stored by stable names");
        Assert.True(!json.Contains("T00:00"), "Dates must not contain time");
        Assert.Equal(1, json.Split("Volno – výlet").Length - 1, "Multi-day note must be stored only once");
    }

    private static void MissingFile()
    {
        using var temp = new TempFolder();
        var nested = Path.Combine(temp.Root, "Modules", "Kalendar");
        var store = new CalendarStore(nested);
        var book = new CalendarBook(store, TimeProvider.System);
        CalendarLoad load = book.Open();
        Assert.True(load.CanSave && load.Error == null && book.Document.Notes.IsEmpty);
        Assert.True(!File.Exists(store.FilePath), "Opening must not create the file");
        Assert.True(book.Add("První smyšlená poznámka", Day, null, NoteKind.Jine).Success);
        Assert.True(File.Exists(store.FilePath));
    }

    private static void EntryOrder()
    {
        using var temp = new TempFolder();
        var (book, _, _) = Open(temp);
        CalendarNote first = Added(book, "První", Day);
        CalendarNote longOne = Added(book, "Dlouhá", Day.AddDays(-5), Day.AddDays(5));
        CalendarNote third = Added(book, "Třetí", Day);
        Assert.True(book.Document.On(Day).Select(n => n.Id).SequenceEqual([first.Id, longOne.Id, third.Id]), "Day order must follow entry order");

        BookResult edit = book.Update(first.Id, "První upravená", Day, Day.AddDays(1), NoteKind.Volno);
        Assert.True(edit.Success);
        Assert.Equal(first.Id, edit.Note!.Id);
        Assert.Equal(first.Sequence, edit.Note.Sequence);
        Assert.True(book.Document.On(Day).Select(n => n.Id).SequenceEqual([first.Id, longOne.Id, third.Id]), "Edit must not reorder");

        BookResult empty = book.Update(third.Id, "   ", Day, null, NoteKind.Jine);
        Assert.True(!empty.Success && book.Document.Find(third.Id)!.Text == "Třetí", "Empty edit must neither change nor delete");

        var (reloaded, _, _) = Open(temp);
        Assert.True(reloaded.Document.On(Day).Select(n => n.Id).SequenceEqual([first.Id, longOne.Id, third.Id]));
    }

    private static void InvalidInput()
    {
        using var temp = new TempFolder();
        var (book, _, _) = Open(temp);
        Added(book, "Základ", Day);
        byte[] bytes = File.ReadAllBytes(temp.File);
        CalendarDocument before = book.Document;

        Assert.True(!book.Add("", Day, null, NoteKind.Jine).Success);
        Assert.True(!book.Add(" \t ", Day, null, NoteKind.Jine).Success);
        Assert.True(!book.Add(new string('x', 501), Day, null, NoteKind.Jine).Success, "501 characters accepted");
        Assert.True(book.Add(new string('y', 500), Day, null, NoteKind.Jine).Success, "500 characters refused");
        before = book.Document; bytes = File.ReadAllBytes(temp.File);
        Assert.True(!book.Add("Konec před začátkem", Day, Day.AddDays(-1), NoteKind.Jine).Success);
        Assert.True(!book.Add("Příliš dlouhé", Day, Day.AddDays(366), NoteKind.Jine).Success, "367 days accepted");
        Assert.True(!book.Add("Neznámý druh", Day, null, (NoteKind)42).Success);
        Assert.True(ReferenceEquals(before, book.Document), "Refused input changed memory");
        Assert.SameBytes(bytes, temp.File);

        BookResult pasted = book.Add("  Řádek jedna\r\nřádek dva\t ", Day, null, NoteKind.Jine);
        Assert.True(pasted.Success && pasted.Note!.Text == "Řádek jedna  řádek dva", "Pasted line breaks must become one line");
        Assert.True(NoteRules.Problem("a\nb", Day, Day, NoteKind.Jine) != null, "Raw line break must be invalid");
    }

    private static void WriteFailure()
    {
        using var temp = new TempFolder();
        var (book, _, _) = Open(temp);
        CalendarNote kept = Added(book, "Zůstane", Day);
        byte[] bytes = File.ReadAllBytes(temp.File);
        CalendarDocument before = book.Document;
        File.SetAttributes(temp.File, FileAttributes.ReadOnly);
        try
        {
            BookResult add = book.Add("Neuloží se", Day, null, NoteKind.Jine);
            Assert.True(!add.Success && add.Error != null, "Save to read-only file reported success");
            Assert.True(!add.Error!.Contains("Neuloží se"), "Error message must not contain note text");
            Assert.True(ReferenceEquals(before, book.Document), "Memory not rolled back after add failure");
            Assert.True(!book.Update(kept.Id, "Změna", Day, null, NoteKind.Volno).Success);
            Assert.True(!book.Delete(kept.Id).Success);
            Assert.True(ReferenceEquals(before, book.Document) && book.Undoable == null, "Memory not rolled back");
            Assert.SameBytes(bytes, temp.File);
            Assert.True(book.CanSave, "Transient write failure must not block saving permanently");
        }
        finally { File.SetAttributes(temp.File, FileAttributes.Normal); }
        Assert.True(book.Add("Po opravě", Day, null, NoteKind.Jine).Success, "Save after recovered failure");
        var (reloaded, _, _) = Open(temp);
        Assert.Equal(2, reloaded.Document.Notes.Length);
    }

    private static void CorruptFiles()
    {
        string valid = "{\"schemaVersion\":1,\"nextSequence\":2,\"notes\":[{\"id\":\"6f9619ff-8b86-4011-b42d-00c04fc964ff\",\"sequence\":1,\"text\":\"Smyšlená\",\"from\":\"2026-12-02\",\"to\":\"2026-12-02\",\"kind\":\"jine\"}]}";
        string[] corrupt =
        [
            "", "{broken", "null", "[]", "{}", "{\"schemaVersion\":\"1\"}",
            valid.Replace("\"nextSequence\":2", "\"nextSequence\":1"),
            valid.Replace("2026-12-02\",\"kind", "2026-12-01\",\"kind"),
            valid.Replace("\"from\":\"2026-12-02\"", "\"from\":\"2.12.2026\""),
            valid.Replace("\"from\":\"2026-12-02\"", "\"from\":\"2026-12-02T00:00:00\""),
            valid.Replace("\"jine\"", "\"Jiné\""),
            valid.Replace("\"Smyšlená\"", "\"\""),
            valid.Replace("\"Smyšlená\"", "\"a\\nb\""),
            valid.Replace("\"kind\":\"jine\"", "\"kind\":\"jine\",\"extra\":1"),
            valid.Replace("\"kind\":\"jine\"", "\"kind\":\"jine\",\"Kind\":\"volno\""),
            valid.Replace("\"notes\":[", "\"notes\":[{\"id\":\"6f9619ff-8b86-4011-b42d-00c04fc964ff\",\"sequence\":0,\"text\":\"x\",\"from\":\"2026-12-02\",\"to\":\"2026-12-02\",\"kind\":\"jine\"},"),
            valid.Replace("\"notes\":[", "\"notes\":[{\"id\":\"6f9619ff-8b86-4011-b42d-00c04fc964ff\",\"sequence\":2,\"text\":\"x\",\"from\":\"2026-12-02\",\"to\":\"2026-12-02\",\"kind\":\"jine\"},").Replace("\"nextSequence\":2", "\"nextSequence\":3"),
            valid.Replace("\"to\":\"2026-12-02\"", "\"to\":\"2027-12-03\""),
        ];
        Assert.True(CalendarDocument.FromJson(Encoding.UTF8.GetBytes(valid)).Notes.Length == 1, "Valid sample must load");
        Assert.True(CalendarDocument.FromJson(Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(valid)).ToArray()).Notes.Length == 1, "BOM must be accepted");
        foreach (string json in corrupt)
        {
            using var temp = new TempFolder();
            byte[] bytes = Encoding.UTF8.GetBytes(json);
            File.WriteAllBytes(temp.File, bytes);
            var (book, _, _) = Open(temp);
            Assert.True(!book.CanSave && book.BlockReason != null, "Corrupt file accepted: " + json);
            Assert.True(!book.BlockReason!.Contains("Smyšlená"), "Error message must not contain note text");
            Assert.True(!book.Add("Nová", Day, null, NoteKind.Jine).Success, "Save allowed over corrupt file");
            Assert.SameBytes(bytes, temp.File);
        }
    }

    private static void UnknownSchema()
    {
        // Schéma 2 je od RH-077 známé (poškozený soubor schématu 2 testuje DataTests.Timed); neznámé je 3 a vyšší.
        foreach (string json in new[] { "{\"schemaVersion\":4,\"notes\":[]}", "{\"schemaVersion\":0}", "{\"schemaVersion\":99,\"future\":true}" })
        {
            using var temp = new TempFolder();
            byte[] bytes = Encoding.UTF8.GetBytes(json);
            File.WriteAllBytes(temp.File, bytes);
            var (book, _, _) = Open(temp);
            Assert.True(!book.CanSave && book.BlockReason!.Contains("neznámé schéma"), "Unknown schema not reported");
            Assert.True(!book.Add("Nová", Day, null, NoteKind.Jine).Success);
            Assert.SameBytes(bytes, temp.File);
        }
    }

    private static void ExternalChange()
    {
        using var temp = new TempFolder();
        var (book, _, _) = Open(temp);
        CalendarNote note = Added(book, "Původní", Day);
        CalendarDocument before = book.Document;
        byte[] foreign = Encoding.UTF8.GetBytes("{\"schemaVersion\":1,\"nextSequence\":1,\"notes\":[]}");
        File.WriteAllBytes(temp.File, foreign);
        BookResult result = book.Update(note.Id, "Moje změna", Day, null, NoteKind.Jine);
        Assert.True(!result.Success && !book.CanSave, "External change not detected");
        Assert.True(ReferenceEquals(before, book.Document), "Memory changed after refused save");
        Assert.SameBytes(foreign, temp.File);
        Assert.True(!book.Add("Další", Day, null, NoteKind.Jine).Success, "Saving must stay blocked");
        Assert.SameBytes(foreign, temp.File);

        using var removed = new TempFolder();
        var (other, _, _) = Open(removed);
        Added(other, "Bude smazán soubor", Day);
        File.Delete(removed.File);
        Assert.True(!other.Add("Další", Day, null, NoteKind.Jine).Success && !other.CanSave, "Removed file must block saving");
        Assert.True(!File.Exists(removed.File), "Removed file must not be silently recreated");
    }

    private static void CompetingCreation()
    {
        using var temp = new TempFolder();
        var (book, _, _) = Open(temp);
        byte[] foreign = Encoding.UTF8.GetBytes("cizí obsah");
        File.WriteAllBytes(temp.File, foreign);
        Assert.True(!book.Add("Moje", Day, null, NoteKind.Jine).Success && !book.CanSave);
        Assert.SameBytes(foreign, temp.File);
    }

    private static void NoTemporaryFiles()
    {
        using var temp = new TempFolder();
        var (book, _, _) = Open(temp);
        Added(book, "Jedna", Day);
        File.SetAttributes(temp.File, FileAttributes.ReadOnly);
        book.Add("Dvě", Day, null, NoteKind.Jine);
        File.SetAttributes(temp.File, FileAttributes.Normal);
        Assert.True(Directory.GetFiles(temp.Root).Select(Path.GetFileName).ToHashSet()
            .SetEquals([CalendarStore.FileName, CalendarStore.FileName + ".write.lock"]),
            "Unexpected files: " + string.Join(", ", Directory.GetFiles(temp.Root)));
    }

    private static void DeleteUndo()
    {
        using var temp = new TempFolder();
        var (book, _, time) = Open(temp);
        CalendarNote a = Added(book, "A", Day);
        CalendarNote b = Added(book, "B", Day);
        CalendarNote c = Added(book, "C", Day);
        Assert.True(book.Delete(b.Id).Success);
        Assert.True(book.Document.Find(b.Id) == null && book.Undoable == b);
        time.Advance(TimeSpan.FromSeconds(9.9));
        Assert.True(book.Undo().Success, "Undo within 10 s failed");
        Assert.True(book.Document.On(Day).Select(n => n.Id).SequenceEqual([a.Id, b.Id, c.Id]), "Undo must restore order");
        Assert.Equal(b, book.Document.Find(b.Id));
        Assert.True(book.Undoable == null && !book.Undo().Success, "Undo can be applied only once");

        Assert.True(book.Delete(a.Id).Success);
        time.Advance(TimeSpan.FromSeconds(10));
        Assert.True(book.Undoable == null && !book.Undo().Success, "Undo after 10 s must be refused");

        Assert.True(book.Delete(b.Id).Success && book.Delete(c.Id).Success);
        Assert.Equal(c, book.Undoable, "Only the last delete is undoable");
        CalendarNote d = Added(book, "D", Day);
        Assert.True(d.Sequence > c.Sequence, "Sequence must not be reused after delete");
        Assert.True(book.Undo().Success);
        var (reloaded, _, _) = Open(temp);
        Assert.True(reloaded.Document.On(Day).Select(n => n.Id).SequenceEqual([c.Id, d.Id]));
        Assert.True(reloaded.Undoable == null, "Undo must not survive reopening");
    }

    private static void UndoKeepsLaterChanges()
    {
        using var temp = new TempFolder();
        var (book, _, _) = Open(temp);
        CalendarNote a = Added(book, "A", Day);
        CalendarNote b = Added(book, "B", Day);
        Assert.True(book.Delete(a.Id).Success);
        Assert.True(book.Update(b.Id, "B upravená po smazání", Day, Day.AddDays(2), NoteKind.Volno).Success);
        CalendarNote c = Added(book, "C přidaná po smazání", Day);
        Assert.True(book.Undo().Success);
        Assert.Equal("B upravená po smazání", book.Document.Find(b.Id)!.Text);
        Assert.True(book.Document.Find(c.Id) != null);
        Assert.True(book.Document.On(Day).Select(n => n.Id).SequenceEqual([a.Id, b.Id, c.Id]));
    }

    private static void UndoFailure()
    {
        using var temp = new TempFolder();
        var (book, _, _) = Open(temp);
        CalendarNote a = Added(book, "A", Day);
        Assert.True(book.Delete(a.Id).Success);
        File.SetAttributes(temp.File, FileAttributes.ReadOnly);
        try { Assert.True(!book.Undo().Success && book.Undoable == a, "Failed undo must stay available"); }
        finally { File.SetAttributes(temp.File, FileAttributes.Normal); }
        Assert.True(book.Undo().Success && book.Document.Find(a.Id) == a);
    }

    private static void Detection()
    {
        (string Text, NoteKind? Kind)[] cases =
        [
            ("Volno", NoteKind.Volno), ("celý den VOLNO", NoteKind.Volno), ("volno!", NoteKind.Volno),
            ("Home Office", NoteKind.HomeOffice), ("dnes home  office", NoteKind.HomeOffice), ("HO", NoteKind.HomeOffice),
            ("ho celý týden", NoteKind.HomeOffice), ("(HO)", NoteKind.HomeOffice),
            ("Lékař", NoteKind.Lekar), ("LÉKAŘ 10:00", NoteKind.Lekar), ("zubní lékař", NoteKind.Lekar),
            ("Lékař, pak volno", NoteKind.Lekar), ("volno, ráno lékař", NoteKind.Volno), ("HO a lékař", NoteKind.HomeOffice),
            ("volnost", null), ("dovolno", null), ("homeoffice", null), ("hotel", null), ("echo", null), ("HO2", null),
            ("lékaře", null), ("lekar", null), ("porada", null), ("", null),
        ];
        foreach (var (text, kind) in cases)
            Assert.Equal(kind, KindDetector.Detect(text), "Detection of '" + text + "'");
    }

    private static void IsoWeeks()
    {
        Assert.Equal(53, IsoWeek.WeeksInYear(2026));
        Assert.Equal(52, IsoWeek.WeeksInYear(2027));
        var week53 = new IsoWeek(2026, 53);
        Assert.Equal(new DateOnly(2026, 12, 28), week53.Monday);
        Assert.Equal(new DateOnly(2027, 1, 3), week53.Sunday);
        Assert.Equal(week53, IsoWeek.Of(new DateOnly(2027, 1, 1)));
        Assert.Equal(new IsoWeek(2027, 1), week53.Next);
        Assert.Equal(week53, new IsoWeek(2027, 1).Previous);
        Assert.Equal(new IsoWeek(2026, 52), week53.Previous);
        Assert.Equal(new IsoWeek(2026, 1), IsoWeek.Of(new DateOnly(2025, 12, 29)));
        Assert.Equal(new DateOnly(2025, 12, 29), new IsoWeek(2026, 1).Monday);
        Assert.Equal(new IsoWeek(2025, 1), IsoWeek.Of(new DateOnly(2024, 12, 30)));
        Assert.Equal(new IsoWeek(2026, 49), IsoWeek.Of(Day));
        Assert.Equal(DayOfWeek.Monday, IsoWeek.Of(Day).Monday.DayOfWeek);
        Assert.True(new IsoWeek(2026, 53).Days.SequenceEqual(Enumerable.Range(0, 7).Select(i => new DateOnly(2026, 12, 28).AddDays(i))));
        var walk = new IsoWeek(2025, 50);
        for (int i = 0; i < 120; i++)
        {
            IsoWeek next = walk.Next;
            Assert.Equal(walk.Monday.AddDays(7), next.Monday, "Weeks must be continuous");
            walk = next;
        }
    }

    private static void LeapYears()
    {
        using var temp = new TempFolder();
        var (book, _, _) = Open(temp);
        CalendarNote leap = Added(book, "Přes přestupný den", new DateOnly(2028, 2, 28), new DateOnly(2028, 3, 1));
        Assert.Equal(3, leap.DayCount);
        Assert.True(book.Document.On(new DateOnly(2028, 2, 29)).Any(n => n.Id == leap.Id));
        Assert.Equal(2, Added(book, "Nepřestupný", new DateOnly(2027, 2, 28), new DateOnly(2027, 3, 1)).DayCount);
        Assert.True(book.Add("Celý přestupný rok", new DateOnly(2028, 1, 1), new DateOnly(2028, 12, 31), NoteKind.Jine).Success, "366 days refused");
        Assert.True(!book.Add("367 dní", new DateOnly(2028, 1, 1), new DateOnly(2029, 1, 1), NoteKind.Jine).Success, "367 days accepted");
        Assert.True(book.Add("366 dní přes konec roku", new DateOnly(2027, 7, 1), new DateOnly(2028, 6, 30), NoteKind.Jine).Success);
        var (reloaded, _, _) = Open(temp);
        Assert.Equal(new DateOnly(2028, 2, 28), reloaded.Document.Find(leap.Id)!.From);
    }

    private static void Holidays()
    {
        (int Year, DateOnly Easter)[] easter =
        [
            (2000, new(2000, 4, 23)), (2008, new(2008, 3, 23)), (2019, new(2019, 4, 21)), (2024, new(2024, 3, 31)),
            (2025, new(2025, 4, 20)), (2026, new(2026, 4, 5)), (2027, new(2027, 3, 28)), (2038, new(2038, 4, 25)), (2285, new(2285, 3, 22)),
        ];
        foreach (var (year, sunday) in easter) Assert.Equal(sunday, CzechCalendar.EasterSunday(year), "Easter " + year);

        var y2026 = CzechCalendar.Holidays(2026);
        Assert.Equal(13, y2026.Count);
        Assert.Equal(13, y2026.Select(h => h.Date).Distinct().Count());
        DateOnly[] expected =
        [
            new(2026, 1, 1), new(2026, 4, 3), new(2026, 4, 6), new(2026, 5, 1), new(2026, 5, 8), new(2026, 7, 5), new(2026, 7, 6),
            new(2026, 9, 28), new(2026, 10, 28), new(2026, 11, 17), new(2026, 12, 24), new(2026, 12, 25), new(2026, 12, 26),
        ];
        Assert.True(y2026.Select(h => h.Date).SequenceEqual(expected), "Holiday dates 2026");
        Assert.Equal("Velký pátek", CzechCalendar.HolidayName(new DateOnly(2026, 4, 3)));
        Assert.Equal("Velikonoční pondělí", CzechCalendar.HolidayName(new DateOnly(2027, 3, 29)));
        Assert.Equal("Velký pátek", CzechCalendar.HolidayName(new DateOnly(2027, 3, 26)));
        Assert.Equal("Štědrý den", CzechCalendar.HolidayName(new DateOnly(2027, 12, 24)));
        Assert.Equal<string?>(null, CzechCalendar.HolidayName(new DateOnly(2026, 4, 5)), "Easter Sunday is not an extra holiday");
        Assert.Equal<string?>(null, CzechCalendar.HolidayName(Day));
        Assert.True(CzechCalendar.IsWeekend(new DateOnly(2026, 12, 5)) && !CzechCalendar.IsWeekend(Day));
    }

    private static void MultiDay()
    {
        using var temp = new TempFolder();
        var (book, _, _) = Open(temp);
        CalendarNote trip = Added(book, "Dovolená přes Silvestra", new DateOnly(2026, 12, 23), new DateOnly(2027, 1, 6), NoteKind.Volno);
        foreach (IsoWeek week in new[] { new IsoWeek(2026, 52), new IsoWeek(2026, 53), new IsoWeek(2027, 1) })
            Assert.True(book.Document.Between(week.Monday, week.Sunday).Count(n => n.Id == trip.Id) == 1, "Visible once per week " + week);
        foreach (DateOnly day in new[] { new DateOnly(2026, 12, 26), new DateOnly(2027, 1, 1), new DateOnly(2027, 1, 3) })
            Assert.True(book.Document.On(day).Single().Id == trip.Id, "Shown on weekend and holiday " + day);
        Assert.True(!book.Document.On(new DateOnly(2027, 1, 7)).Any());
        Assert.Equal(1, book.Document.Notes.Length);
    }
}
