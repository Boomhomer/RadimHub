using System.Globalization;
using System.Text;
using System.Text.Json;
using RadimHub.Modules.Kalendar.Data;

/// <summary>RH-077 CAL-S1: časované události, podrobnosti, schéma 2, převod a preference. Jen smyšlená data.</summary>
internal static partial class DataTests
{
    private static readonly TimeSlot Morning = new(9 * 60, 90);

    private static void RegisterTimed(Action<string, Action> run)
    {
        run("Timed: schema 1 documents are written byte-identically to Calendar 0.4.0", SchemaOneBytes);
        run("Timed: opening a schema 1 file never migrates or writes", OpenDoesNotMigrate);
        run("Timed: schema 2 round-trip keeps time, details, ids and order", SchemaTwoRoundTrip);
        run("Timed: schema 2 stays after the last time and detail are removed (also undo, update)", SchemaTwoIsPermanent);
        run("Timed: first migration creates a verified copy of exactly the migrated file", MigrationCopy);
        run("Timed: a new document without a previous file gets no migration copy", NoCopyForNewFile);
        run("Timed: failure before publication keeps the original and allows a retry", MigrationFailsBeforeWrite);
        run("Timed: failed publication of a migration keeps the original, retry works", MigrationPublishFails);
        run("Timed: failed check after migration blocks writing and names the copy", MigrationCheckFails);
        run("Timed: external change during migration blocks writing and keeps foreign bytes", MigrationExternalChange);
        run("Timed: strict schema 1 and 2 reading refuses malformed and extreme data", StrictSchemaTwo);
        run("Timed: time slot validation is overflow-safe and refuses invalid intervals", SlotValidation);
        run("Timed: timed dates must match duration; multi-day notes without time stay supported", TimedSingleDay);
        run("Timed: details are cleaned, limited to 2 000 characters and searchable", Details);
        run("Timed: legacy editor update keeps hidden time and details, refuses inconsistent end dates", LegacyUpdateKeepsHidden);
        run("Timed: draft update and undo keep id, sequence, time and details", DraftUpdateAndUndo);
        run("Timed: agenda, upcoming and search order; unchanged without time", Ordering);
        run("Timed: TimeText parses times, end of day, durations and recalculates", TimeTextRules);
        run("Timed: daylight saving days are detected for Europe/Prague", ClockChanges);
        run("Timed: read-only consumers read schema 2 without the UI", ReadOnlyConsumers);
        run("Layout: preferences default, save, reload and validate", LayoutBasics);
        run("Layout: corrupt or unknown preferences are not overwritten and never touch notes", LayoutCorrupt);
        run("Layout: external change blocks preference writing", LayoutExternalChange);
    }

    // ---- pomocné -----------------------------------------------------------------------------

    private static CalendarNote AddedDraft(CalendarBook book, NoteDraft draft)
    {
        BookResult result = book.Add(draft);
        Assert.True(result.Success, "Add failed: " + result.Error);
        return result.Note!;
    }

    /// <summary>Doslovná kopie zapisovače CalendarDocument.ToJson z Calendaru 0.4.0 (a9342ab) jako referenční výstup.</summary>
    private static byte[] LegacyJson(CalendarDocument document)
    {
        using var stream = new MemoryStream();
        var options = new JsonWriterOptions { Indented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
        using (var writer = new Utf8JsonWriter(stream, options))
        {
            writer.WriteStartObject();
            writer.WriteNumber("schemaVersion", 1);
            writer.WriteNumber("nextSequence", document.NextSequence);
            writer.WriteStartArray("notes");
            foreach (CalendarNote note in document.Notes)
            {
                writer.WriteStartObject();
                writer.WriteString("id", note.Id.ToString("D"));
                writer.WriteNumber("sequence", note.Sequence);
                writer.WriteString("text", note.Text);
                writer.WriteString("from", note.From.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
                writer.WriteString("to", note.To.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
                writer.WriteString("kind", note.Kind switch
                {
                    NoteKind.Volno => "volno", NoteKind.HomeOffice => "homeOffice", NoteKind.Lekar => "lekar", _ => "jine"
                });
                writer.WriteEndObject();
            }
            writer.WriteEndArray();
            writer.WriteEndObject();
        }
        return stream.ToArray();
    }

    private static byte[] SeedSchemaOne(TempFolder temp)
    {
        var (book, _, _) = Open(temp);
        Added(book, "Smyšlená porada", Day);
        Added(book, "Volno – hory", Day.AddDays(1), Day.AddDays(4), NoteKind.Volno);
        return File.ReadAllBytes(temp.File);
    }

    private static string[] MigrationCopies(TempFolder temp) =>
        Directory.Exists(Path.Combine(temp.Root, CalendarStore.MigrationDirectoryName))
            ? Directory.GetFiles(Path.Combine(temp.Root, CalendarStore.MigrationDirectoryName)) : [];

    private static void ExpectInvalid(string json, string because)
    {
        try { CalendarDocument.FromJson(Encoding.UTF8.GetBytes(json)); }
        catch (Exception error) when (error is InvalidDataException or JsonException) { return; }
        throw new InvalidOperationException("Accepted invalid calendar: " + because);
    }

    private const string Id1 = "11111111-1111-4111-8111-111111111111";

    private static string NoteJson(string extra, string from = "2026-12-02", string to = "2026-12-02") =>
        $"{{\"id\":\"{Id1}\",\"sequence\":1,\"text\":\"A\",\"from\":\"{from}\",\"to\":\"{to}\",\"kind\":\"jine\"{extra}}}";

    private static string Doc(int schema, string note) => $"{{\"schemaVersion\":{schema},\"nextSequence\":2,\"notes\":[{note}]}}";

    // ---- schéma a převod -----------------------------------------------------------------------

    private static void SchemaOneBytes()
    {
        using var temp = new TempFolder();
        var (book, _, _) = Open(temp);
        Added(book, "Uvozovky \"a\" \\ lomítko, emoji 📅 a čeština ěščřžýáíé", Day);
        CalendarNote b = Added(book, "Volno – výlet", Day.AddDays(1), Day.AddDays(3), NoteKind.Volno);
        Added(book, "Lékař", Day, kind: NoteKind.Lekar);
        Added(book, "HO", Day.AddDays(7), kind: NoteKind.HomeOffice);
        Assert.True(book.Delete(b.Id).Success);
        Assert.Equal(1, book.Document.Schema);
        Assert.True(LegacyJson(book.Document).AsSpan().SequenceEqual(File.ReadAllBytes(temp.File)), "Schema 1 bytes differ from 0.4.0");
        Assert.True(LegacyJson(CalendarDocument.Empty).AsSpan().SequenceEqual(CalendarDocument.Empty.ToJson()), "Empty document differs");
        // Soubor 0.4.0 se načte a beze změny obsahu zapíše zpět bajtově shodně.
        byte[] legacy = File.ReadAllBytes(temp.File);
        Assert.True(CalendarDocument.FromJson(legacy).ToJson().AsSpan().SequenceEqual(legacy), "Re-encoding changed schema 1 bytes");
    }

    private static void OpenDoesNotMigrate()
    {
        using var temp = new TempFolder();
        byte[] original = SeedSchemaOne(temp);
        DateTime written = File.GetLastWriteTimeUtc(temp.File);
        var (book, _, _) = Open(temp);
        Assert.Equal(1, book.Document.Schema);
        Assert.SameBytes(original, temp.File);
        Assert.Equal(written, File.GetLastWriteTimeUtc(temp.File));
        Assert.Equal(0, MigrationCopies(temp).Length);
        Assert.True(CalendarTransfer.Read(temp.Root).Schema == 1 && MigrationCopies(temp).Length == 0, "Read-only access migrated");
    }

    private static void SchemaTwoRoundTrip()
    {
        using var temp = new TempFolder();
        var (book, _, _) = Open(temp);
        CalendarNote plain = Added(book, "Bez času", Day);
        CalendarNote timed = AddedDraft(book, new("Porada", Day, Day, NoteKind.Jine, Morning));
        CalendarNote full = AddedDraft(book, new("Celý den", Day, Day, NoteKind.Volno, new TimeSlot(0, 1440), "Řádek 1\nŘádek 2 – „uvozovky“ 📅"));
        CalendarNote last = AddedDraft(book, new("Poslední minuta", Day, Day, NoteKind.Lekar, new TimeSlot(1439, 1)));
        CalendarNote detailOnly = AddedDraft(book, new("Vícedenní s podrobnostmi", Day, Day.AddDays(2), NoteKind.Volno, null, "Jen podrobnosti"));
        Assert.Equal(2, book.Document.Schema);
        var (reloaded, _, _) = Open(temp);
        Assert.Equal(2, reloaded.Document.Schema);
        Assert.True(reloaded.Document.SameAs(book.Document), "Reloaded document differs");
        foreach (CalendarNote note in new[] { plain, timed, full, last, detailOnly }) Assert.Equal(note, reloaded.Document.Find(note.Id));
        string json = File.ReadAllText(temp.File, Encoding.UTF8);
        Assert.True(json.Contains("\"schemaVersion\": 2") && json.Contains("\"start\": \"09:00\"") && json.Contains("\"durationMinutes\": 90") &&
            json.Contains("\"start\": \"23:59\"") && json.Contains("\"durationMinutes\": 1440") && json.Contains("Řádek 1\\nŘádek 2"),
            "Schema 2 properties are missing");
        Assert.Equal(1, json.Split("\"start\"").Length - 1 - 2, "Only timed notes carry start");
        Assert.True(timed.Time!.Value.EndMinute == 630 && full.Time!.Value.EndMinute == 1440, "End is not derived");
    }

    private static void SchemaTwoIsPermanent()
    {
        using var temp = new TempFolder();
        SeedSchemaOne(temp);
        var (book, _, time) = Open(temp);
        CalendarNote timed = AddedDraft(book, new("Porada", Day, Day, NoteKind.Jine, Morning));
        Assert.True(book.Delete(timed.Id).Success);
        Assert.Equal(2, book.Document.Schema);
        Assert.True(book.Undo().Success && book.Document.Find(timed.Id) == timed, "Undo lost time");
        Assert.True(book.Update(timed.Id, new NoteDraft("Porada", Day, Day, NoteKind.Jine)).Success, "Removing time failed");
        Assert.True(book.Document.Notes.All(n => !n.UsesSchema2) && book.Document.Schema == 2, "Schema dropped after removing time");
        CalendarNote plain = Added(book, "Další", Day);
        Assert.True(book.Delete(plain.Id).Success);
        var (reloaded, _, _) = Open(temp);
        Assert.Equal(2, reloaded.Document.Schema);
        Assert.True(File.ReadAllText(temp.File).Contains("\"schemaVersion\": 2") && !File.ReadAllText(temp.File).Contains("\"start\""));
        Assert.Equal(1, MigrationCopies(temp).Length, "Only the first migration needs a copy");
        _ = time;
    }

    private static void MigrationCopy()
    {
        using var temp = new TempFolder();
        byte[] original = SeedSchemaOne(temp);
        // Cizí starší kopie ve složce nesmí nahradit kopii právě převáděného obsahu.
        string folder = Directory.CreateDirectory(Path.Combine(temp.Root, CalendarStore.MigrationDirectoryName)).FullName;
        File.WriteAllBytes(Path.Combine(folder, "calendar.json.older.pre-migration"), "{\"schemaVersion\":1,\"nextSequence\":1,\"notes\":[]}"u8.ToArray());
        var (book, store, _) = Open(temp);
        AddedDraft(book, new("Porada", Day, Day, NoteKind.Jine, Morning));
        string copy = store.LastMigrationCopy!;
        Assert.True(copy.StartsWith(folder, StringComparison.OrdinalIgnoreCase) && File.Exists(copy), "Copy missing");
        Assert.SameBytes(original, copy);
        Assert.Equal(2, MigrationCopies(temp).Length);
        Assert.True(CalendarDocument.FromJson(File.ReadAllBytes(copy)).Schema == 1, "Copy is not the schema 1 original");
        Assert.True(CalendarDocument.FromJson(File.ReadAllBytes(temp.File)).SameAs(book.Document), "Published document differs");
        Assert.True(!Directory.GetFiles(temp.Root, "*.tmp").Any() && !Directory.GetFiles(folder, "*.tmp").Any(), "Temporary files remain");
    }

    private static void NoCopyForNewFile()
    {
        using var temp = new TempFolder();
        var (book, _, _) = Open(temp);
        AddedDraft(book, new("Porada", Day, Day, NoteKind.Jine, Morning));
        Assert.True(!Directory.Exists(Path.Combine(temp.Root, CalendarStore.MigrationDirectoryName)), "New document got a fictitious copy");
        Assert.Equal(2, CalendarTransfer.Read(temp.Root).Schema);
        // Prázdný soubor schématu 1 je existující dokument: jeho převod kopii má.
        using var other = new TempFolder();
        var (empty, _, _) = Open(other);
        CalendarNote first = Added(empty, "Krátce", Day);
        Assert.True(empty.Delete(first.Id).Success);
        AddedDraft(empty, new("Porada", Day, Day, NoteKind.Jine, Morning));
        Assert.Equal(1, MigrationCopies(other).Length);
    }

    private static void MigrationFailsBeforeWrite()
    {
        using var temp = new TempFolder();
        byte[] original = SeedSchemaOne(temp);
        var (book, store, _) = Open(temp);
        CalendarDocument before = book.Document;
        store.MigrationStepForTest = step => { if (step == "before-write") throw new IOException("Simulovaná chyba."); };
        BookResult failed = book.Add(new NoteDraft("Porada", Day, Day, NoteKind.Jine, Morning));
        Assert.True(!failed.Success && failed.Error!.Contains("nepodařilo uložit") && store.CanSave, "Transient failure must not block");
        Assert.True(ReferenceEquals(before, book.Document), "Memory changed");
        Assert.SameBytes(original, temp.File);
        Assert.Equal(0, MigrationCopies(temp).Length);
        store.MigrationStepForTest = null;
        AddedDraft(book, new("Porada", Day, Day, NoteKind.Jine, Morning));
        Assert.Equal(1, MigrationCopies(temp).Length);
        Assert.SameBytes(original, store.LastMigrationCopy!);
    }

    private static void MigrationPublishFails()
    {
        using var temp = new TempFolder();
        byte[] original = SeedSchemaOne(temp);
        var (book, store, _) = Open(temp);
        File.SetAttributes(temp.File, FileAttributes.ReadOnly);
        BookResult failed = book.Add(new NoteDraft("Porada", Day, Day, NoteKind.Jine, Morning));
        File.SetAttributes(temp.File, FileAttributes.Normal);
        Assert.True(!failed.Success && store.CanSave && book.Document.Schema == 1, "Failed publication must keep the original state");
        Assert.SameBytes(original, temp.File);
        AddedDraft(book, new("Porada", Day, Day, NoteKind.Jine, Morning));
        Assert.SameBytes(original, store.LastMigrationCopy!);
        Assert.Equal(2, CalendarTransfer.Read(temp.Root).Schema);
    }

    private static void MigrationCheckFails()
    {
        using var temp = new TempFolder();
        SeedSchemaOne(temp);
        var (book, store, _) = Open(temp);
        CalendarDocument before = book.Document;
        store.MigrationStepForTest = step => { if (step == "after-write") throw new IOException("Simulovaná chyba kontroly."); };
        BookResult result = book.Add(new NoteDraft("Porada", Day, Day, NoteKind.Jine, Morning));
        Assert.True(!result.Success && !store.CanSave, "Uncertain result must block writing");
        Assert.True(result.Error!.Contains(store.LastMigrationCopy!, StringComparison.Ordinal), "Message must name the copy");
        Assert.True(ReferenceEquals(before, book.Document), "Uncertain result must not be shown as saved");
        Assert.True(!book.Add("Další", Day, null, NoteKind.Jine).Success, "Later writes must stay blocked");
        Assert.Equal(1, MigrationCopies(temp).Length);
    }

    private static void MigrationExternalChange()
    {
        using var temp = new TempFolder();
        SeedSchemaOne(temp);
        var (book, store, _) = Open(temp);
        byte[] foreign = "{\"schemaVersion\":1,\"nextSequence\":1,\"notes\":[]}"u8.ToArray();
        store.MigrationStepForTest = step => { if (step == "before-write") File.WriteAllBytes(temp.File, foreign); };
        BookResult result = book.Add(new NoteDraft("Porada", Day, Day, NoteKind.Jine, Morning));
        Assert.True(!result.Success && !store.CanSave, "External change must block");
        Assert.SameBytes(foreign, temp.File);
        Assert.Equal(0, MigrationCopies(temp).Length);
    }

    private static void StrictSchemaTwo()
    {
        var bad = new (string Json, string Why)[]
        {
            (Doc(1, NoteJson(",\"start\":\"09:00\",\"durationMinutes\":30")), "schema 1 with time"),
            (Doc(1, NoteJson(",\"detail\":\"x\"")), "schema 1 with detail"),
            (Doc(2, NoteJson(",\"start\":\"09:00\"")), "start without duration"),
            (Doc(2, NoteJson(",\"durationMinutes\":30")), "duration without start"),
            (Doc(2, NoteJson(",\"start\":\"24:00\",\"durationMinutes\":1")), "start 24:00"),
            (Doc(2, NoteJson(",\"start\":\"9:00\",\"durationMinutes\":30")), "start not HH:mm"),
            (Doc(2, NoteJson(",\"start\":\"09:60\",\"durationMinutes\":30")), "minute 60"),
            (Doc(2, NoteJson(",\"start\":\"０９:00\",\"durationMinutes\":30")), "non-ASCII digits"),
            (Doc(2, NoteJson(",\"start\":\"09:00\",\"durationMinutes\":0")), "zero duration"),
            (Doc(2, NoteJson(",\"start\":\"09:00\",\"durationMinutes\":-5")), "negative duration"),
            (Doc(2, NoteJson(",\"start\":\"23:30\",\"durationMinutes\":31")), "past midnight"),
            (Doc(2, NoteJson(",\"start\":\"00:00\",\"durationMinutes\":2147483647")), "int max duration"),
            (Doc(2, NoteJson(",\"start\":\"00:00\",\"durationMinutes\":9223372036854775807")), "long max duration"),
            (Doc(2, NoteJson(",\"start\":\"00:00\",\"durationMinutes\":99999999999999999999999")), "huge duration"),
            (Doc(2, NoteJson(",\"start\":\"00:00\",\"durationMinutes\":1.5")), "fractional duration"),
            (Doc(2, NoteJson(",\"start\":\"00:00\",\"durationMinutes\":\"30\"")), "duration as text"),
            (Doc(2, NoteJson(",\"start\":\"09:00\",\"durationMinutes\":30", to: "2026-12-03")), "multi-day timed"),
            (Doc(2, NoteJson(",\"detail\":\"\"")), "empty detail"),
            (Doc(2, NoteJson(",\"detail\":\" x\"")), "untrimmed detail"),
            (Doc(2, NoteJson(",\"detail\":\"a\\r\\nb\"")), "CR in detail"),
            (Doc(2, NoteJson(",\"detail\":\"a\\tb\"")), "tab in detail"),
            (Doc(2, NoteJson(",\"detail\":\"" + new string('x', 2001) + "\"")), "detail over 2 000"),
            (Doc(2, NoteJson(",\"detail\":null")), "null detail"),
            (Doc(2, NoteJson(",\"detail\":\"a\",\"Detail\":\"b\"")), "duplicate detail"),
            (Doc(2, NoteJson(",\"start\":\"09:00\",\"durationMinutes\":30,\"Start\":\"10:00\"")), "duplicate start"),
            (Doc(2, NoteJson(",\"end\":\"10:00\"")), "unknown property"),
            ("{\"schemaVersion\":2,\"notes\":[]}", "schema 2 without nextSequence"),
        };
        foreach (var (json, why) in bad) ExpectInvalid(json, why);
        Assert.Equal(2, CalendarDocument.FromJson(Encoding.UTF8.GetBytes(Doc(2, NoteJson(",\"detail\":\"" + new string('x', 2000) + "\"")))).Schema);
        CalendarNote edge = CalendarDocument.FromJson(Encoding.UTF8.GetBytes(Doc(2, NoteJson(",\"start\":\"00:00\",\"durationMinutes\":1440")))).Notes[0];
        Assert.Equal(new TimeSlot(0, 1440), edge.Time!.Value);
        // Poškozený soubor schématu 2 zablokuje zápis jako poškozený, ne jako neznámé schéma, a nepřepíše se.
        using var temp = new TempFolder();
        byte[] corrupt = Encoding.UTF8.GetBytes(Doc(2, NoteJson(",\"start\":\"09:00\"")));
        File.WriteAllBytes(temp.File, corrupt);
        var (book, _, _) = Open(temp);
        Assert.True(!book.CanSave && book.BlockReason!.Contains("poškozený"), "Corrupt schema 2 not reported");
        Assert.SameBytes(corrupt, temp.File);
    }

    private static void SlotValidation()
    {
        foreach (var (start, duration) in new[] { (0, 0), (0, -1), (-1, 10), (1440, 1), (1439, 366 * 1440), (0, 366 * 1440 + 1), (int.MaxValue, int.MaxValue),
            (1, int.MaxValue), (int.MinValue, 5), (0, int.MinValue), (720, int.MaxValue - 100) })
            Assert.True(TimeSlot.Problem(start, duration) is not null, $"Accepted {start}+{duration}");
        foreach (var (start, duration) in new[] { (0, 1440), (1439, 2), (0, 1441), (1439, 1), (0, 1), (23 * 60 + 59, 1), (720, 720) })
            Assert.True(TimeSlot.Problem(start, duration) is null, $"Refused {start}+{duration}");
        using var temp = new TempFolder();
        var (book, _, _) = Open(temp);
        foreach (TimeSlot slot in new[] { new TimeSlot(1430, 30), new TimeSlot(0, 0), new TimeSlot(int.MaxValue, int.MaxValue), default })
            Assert.True(!book.Add(new NoteDraft("Neplatná", Day, Day, NoteKind.Jine, slot)).Success, "Invalid slot saved");
        Assert.Equal(0, book.Document.Notes.Length);
        Assert.True(!File.Exists(temp.File), "Refused entry wrote the file");
    }

    private static void TimedSingleDay()
    {
        using var temp = new TempFolder();
        var (book, _, _) = Open(temp);
        BookResult multi = book.Add(new NoteDraft("Školení", Day, Day.AddDays(1), NoteKind.Jine, Morning));
        Assert.True(!multi.Success && multi.Error!.Contains("délce"), "Inconsistent dates must be refused with an explanation");
        CalendarNote week = Added(book, "Dovolená", Day, Day.AddDays(365), NoteKind.Volno);
        Assert.True(week.Time is null && week.DayCount == 366 && book.Document.Schema == 1, "Multi-day note changed");
        Assert.True(!book.Add("Moc dlouhá", Day, Day.AddDays(366), NoteKind.Volno).Success, "366-day limit changed");
        Assert.True(CalendarQueries.Agenda(book.Document, Day.AddDays(200)).Single() == week, "Multi-day note not in agenda");
    }

    private static void Details()
    {
        Assert.Equal("a\nb\n\nc  d", NoteRules.CleanDetail("  a\r\nb\r\rc\t d \n "));
        Assert.Equal("a" + '\n' + "b", NoteRules.CleanDetail("a" + (char)0x2028 + "b"));
        Assert.True(NoteRules.CleanDetail(" \r\n\t ") is null && NoteRules.CleanDetail(null) is null, "Blank detail must be none");
        using var temp = new TempFolder();
        var (book, _, _) = Open(temp);
        CalendarNote note = AddedDraft(book, new("Lékař", Day, Day, NoteKind.Lekar, null, "Vzít  kartičku\r\npojišťovny ŽLUTÁ"));
        Assert.Equal("Vzít  kartičku\npojišťovny ŽLUTÁ", note.Detail);
        Assert.True(!book.Add(new NoteDraft("Dlouhé", Day, Day, NoteKind.Jine, null, new string('x', 2001))).Success, "Over 2 000 saved");
        Assert.True(book.Add(new NoteDraft("Hraniční", Day, Day, NoteKind.Jine, null, new string('y', 2000))).Success, "2 000 refused");
        Assert.Equal(note.Id, CalendarQueries.Search(book.Document, "zluta karticku").Single().Id);
        Assert.Equal(note.Id, CalendarQueries.Search(book.Document, "lekar pojistovny").Single().Id);
        Assert.Equal(0, CalendarQueries.Search(book.Document, "neexistuje").Count);
        string week = WeekTextFor(book.Document);
        Assert.True(!week.Contains("kartičku") && !week.Contains("yyyy"), "Copied week must not contain details");
    }

    private static string WeekTextFor(CalendarDocument document) =>
        RadimHub.Modules.Kalendar.UI.WeekText.Build(IsoWeek.Of(Day), document);

    private static void LegacyUpdateKeepsHidden()
    {
        using var temp = new TempFolder();
        var (book, _, _) = Open(temp);
        CalendarNote timed = AddedDraft(book, new("Porada", Day, Day, NoteKind.Jine, Morning, "Agenda bodů"));
        BookResult edited = book.Update(timed.Id, "Porada týmu", Day, null, NoteKind.Lekar);
        Assert.True(edited.Success && edited.Note == timed with { Text = "Porada týmu", Kind = NoteKind.Lekar }, "Legacy edit lost time or details");
        BookResult moved = book.Update(timed.Id, "Porada týmu", Day.AddDays(1), null, NoteKind.Lekar);
        Assert.True(moved.Success && moved.Note!.Time == Morning && moved.Note.Detail == "Agenda bodů" && moved.Note.From == Day.AddDays(1),
            "Moving a timed entry must keep its time");
        CalendarDocument before = book.Document;
        BookResult multi = book.Update(timed.Id, "Porada týmu", Day.AddDays(1), Day.AddDays(2), NoteKind.Lekar);
        Assert.True(!multi.Success && multi.Error!.Contains("délce") && ReferenceEquals(before, book.Document), "Multi-day legacy edit not refused");
        CalendarNote detailed = AddedDraft(book, new("Volno", Day, Day, NoteKind.Volno, null, "Podrobnosti"));
        BookResult range = book.Update(detailed.Id, "Volno", Day, Day.AddDays(3), NoteKind.Volno);
        Assert.True(range.Success && range.Note!.Detail == "Podrobnosti" && range.Note.To == Day.AddDays(3), "Untimed detail lost on range edit");
        Assert.True(range.Note!.Id == detailed.Id && range.Note.Sequence == detailed.Sequence, "Identity changed");
    }

    private static void DraftUpdateAndUndo()
    {
        using var temp = new TempFolder();
        var (book, _, time) = Open(temp);
        CalendarNote a = Added(book, "A", Day);
        CalendarNote b = AddedDraft(book, new("B", Day, Day, NoteKind.Jine, Morning, "Detail"));
        BookResult changed = book.Update(b.Id, new NoteDraft("B2", Day, Day, NoteKind.Volno, new TimeSlot(600, 15), "Jiný"));
        Assert.True(changed.Success && changed.Note!.Id == b.Id && changed.Note.Sequence == b.Sequence, "Draft update changed identity");
        Assert.True(book.Delete(changed.Note!.Id).Success);
        time.Advance(TimeSpan.FromSeconds(5));
        Assert.True(book.Update(a.Id, "A2", Day, null, NoteKind.Jine).Success);
        Assert.True(book.Undo().Success, "Undo failed");
        Assert.Equal(changed.Note, book.Document.Find(b.Id));
        Assert.Equal("A2", book.Document.Find(a.Id)!.Text);
        var (reloaded, _, _) = Open(temp);
        Assert.Equal(changed.Note, reloaded.Document.Find(b.Id));
    }

    private static void Ordering()
    {
        using var temp = new TempFolder();
        var (book, _, _) = Open(temp);
        CalendarNote late = AddedDraft(book, new("Pozdě", Day, Day, NoteKind.Jine, new TimeSlot(900, 30)));
        CalendarNote plain1 = Added(book, "Bez času 1", Day);
        CalendarNote earlyLong = AddedDraft(book, new("Brzy dlouhá", Day, Day, NoteKind.Jine, new TimeSlot(480, 120)));
        CalendarNote earlyShort = AddedDraft(book, new("Brzy krátká", Day, Day, NoteKind.Jine, new TimeSlot(480, 30)));
        CalendarNote earlyShort2 = AddedDraft(book, new("Brzy krátká 2", Day, Day, NoteKind.Jine, new TimeSlot(480, 30)));
        CalendarNote range = Added(book, "Rozsah", Day.AddDays(-1), Day.AddDays(1));
        CalendarNote plain2 = Added(book, "Bez času 2", Day);
        CalendarNote[] expected = [plain1, range, plain2, earlyShort, earlyShort2, earlyLong, late];
        Assert.True(CalendarQueries.Agenda(book.Document, Day).SequenceEqual(expected), "Agenda order is wrong");
        var upcoming = CalendarQueries.Upcoming(book.Document, Day);
        Assert.True(upcoming.SequenceEqual(expected), "Upcoming order is wrong");
        AddedDraft(book, new("Zítra brzy", Day.AddDays(1), Day.AddDays(1), NoteKind.Jine, new TimeSlot(60, 30)));
        Assert.True(CalendarQueries.Upcoming(book.Document, Day).Take(expected.Length).SequenceEqual(expected), "Tomorrow sorted into today");
        Assert.True(CalendarQueries.Search(book.Document, "brzy").Select(n => n.Text).SequenceEqual(["Brzy krátká", "Brzy krátká 2", "Brzy dlouhá", "Zítra brzy"]),
            "Search order is wrong");

        // Bez časů: stejné výsledky jako dosavadní řazení 0.4.0 (den, pak pořadí zápisu).
        using var plainTemp = new TempFolder();
        var (plain, _, _) = Open(plainTemp);
        var random = new Random(77);
        for (int i = 0; i < 300; i++)
        {
            DateOnly from = Day.AddDays(random.Next(-10, 20));
            Added(plain, "Poznámka " + random.Next(5), from, from.AddDays(random.Next(0, 4)));
        }
        CalendarDocument doc = plain.Document;
        Assert.True(CalendarQueries.Upcoming(doc, Day).SequenceEqual(doc.Between(Day, Day.AddDays(13))
            .OrderBy(n => n.From < Day ? Day : n.From).ThenBy(n => n.Sequence)), "Upcoming changed without time");
        Assert.True(CalendarQueries.Search(doc, "poznamka 3").SequenceEqual(doc.Notes.Where(n => n.Text == "Poznámka 3")
            .OrderBy(n => n.From).ThenBy(n => n.Sequence)), "Search changed without time");
        for (int d = -5; d < 25; d++)
            Assert.True(CalendarQueries.Agenda(doc, Day.AddDays(d)).SequenceEqual(doc.On(Day.AddDays(d))), "Day order changed without time");
    }

    private static void TimeTextRules()
    {
        foreach (var (text, minute) in new[] { ("9", 540), ("09", 540), ("9:30", 570), ("09:30", 570), ("9.30", 570), ("930", 570),
            ("0930", 570), (" 0:00 ", 0), ("00:00", 0), ("23:59", 1439), ("2359", 1439) })
            Assert.True(TimeText.TryParseStart(text, out int m) && m == minute, "Start " + text);
        foreach (string text in new[] { "24:00", "24", "2400", "25", "9:60", "9:5", "12345", "", "9:", ":30", "-1", "９:00", "9h", "9 30" })
            Assert.True(!TimeText.TryParseStart(text, out _), "Accepted start " + text);
        Assert.True(TimeText.TryParseEnd("24:00", out int end) && end == 1440 && TimeText.TryParseEnd("0:00", out int zero) && zero == 0);

        Assert.True(TimeText.TryInterval(1439, 1440, out TimeSlot last, out _) && last == new TimeSlot(1439, 1), "23:59–24:00");
        Assert.True(TimeText.TryInterval(0, 1440, out TimeSlot all, out _) && all == new TimeSlot(0, 1440), "00:00–24:00");
        Assert.True(!TimeText.TryInterval(0, 0, out _, out string? ambiguous) && ambiguous == TimeText.AmbiguousDay, "00:00–00:00");
        Assert.True(TimeText.TryInterval(1320, 0, out TimeSlot toMidnight, out _) && toMidnight == new TimeSlot(1320, 120), "0:00 as end");
        Assert.Equal("22:00–24:00", TimeText.FormatSlot(toMidnight));
        Assert.True(!TimeText.TryInterval(600, 600, out _, out _) && !TimeText.TryInterval(600, 540, out _, out string? before) &&
            before == TimeText.EndBeforeStart, "End before or at start");
        Assert.True(!TimeText.TryInterval(1440, 1440, out _, out _) && !TimeText.TryInterval(-1, 60, out _, out _) &&
            !TimeText.TryInterval(0, 1441, out _, out _), "Out of range interval");

        foreach (var (text, minutes) in new[] { ("90", 90), ("90 min", 90), ("90min", 90), ("1:30", 90), ("1 h", 60), ("1h", 60),
            ("1,5 h", 90), ("1.5 h", 90), ("1,25 h", 75), ("24 h", 1440), ("1440", 1440), ("1", 1) })
            Assert.True(TimeText.TryParseDuration(text, out int m) && m == minutes, "Duration " + text);
        foreach (string text in new[] { "0", "0 min", "-5", "1441", "25 h", "99999", "2147483648", "1,01 h", "0,01 h", "1,333 h", "", "h", "min",
            "1:60", "abc", "1,5", "１h" })
            Assert.True(!TimeText.TryParseDuration(text, out _), "Accepted duration " + text);

        Assert.True(TimeText.TryWithStart(Morning, 600, out TimeSlot moved, out _) && moved == new TimeSlot(600, 90), "Start keeps duration");
        Assert.True(TimeText.TryWithStart(Morning, 1400, out var overnight, out _) && overnight.DurationMinutes == 90, "Keep duration across midnight");
        Assert.True(TimeText.TryWithEnd(Morning, 720, out TimeSlot ended, out _) && ended == new TimeSlot(540, 180), "End recalculates duration");
        Assert.True(TimeText.TryWithDuration(Morning, 15, out TimeSlot shorter, out _) && shorter.EndMinute == 555, "Duration recalculates end");
        Assert.True(!TimeText.TryWithDuration(Morning, int.MaxValue, out _, out _) && !TimeText.TryWithDuration(Morning, 0, out _, out _));
        Assert.True(TimeText.TryDefault(540, out TimeSlot standard, out _) && standard.DurationMinutes == 60 && TimeText.TryDefault(1410, out var late, out _) && late.EndMinute == 1470,
            "Default duration is 60 min and never shortened");
        Assert.True(TimeText.QuickDurations.SequenceEqual([15, 30, 60, 90, 120]));
        Assert.Equal("1 h 30 min", TimeText.FormatDuration(90));
    }

    private static void ClockChanges()
    {
        TimeZoneInfo prague = TimeZoneInfo.FindSystemTimeZoneById("Central Europe Standard Time");
        Assert.Equal(new ClockChange(120, 180), TimeText.ClockChangeOn(prague, new DateOnly(2026, 3, 29)));
        Assert.Equal(new ClockChange(180, 120), TimeText.ClockChangeOn(prague, new DateOnly(2026, 10, 25)));
        Assert.True(TimeText.ClockChangeOn(prague, new DateOnly(2026, 3, 28)) is null && TimeText.ClockChangeOn(prague, Day) is null &&
            TimeText.ClockChangeOn(TimeZoneInfo.Utc, new DateOnly(2026, 3, 29)) is null, "False clock change");
        // Nominální čas: událost v neexistující hodině se uloží beze změny.
        using var temp = new TempFolder();
        var (book, _, _) = Open(temp);
        CalendarNote spring = AddedDraft(book, new("Noční", new DateOnly(2026, 3, 29), new DateOnly(2026, 3, 29), NoteKind.Jine, new TimeSlot(150, 60)));
        var (reloaded, _, _) = Open(temp);
        Assert.Equal(spring, reloaded.Document.Find(spring.Id));
    }

    private static void ReadOnlyConsumers()
    {
        using var temp = new TempFolder();
        var (book, _, _) = Open(temp);
        AddedDraft(book, new("Odpoledne", Day, Day, NoteKind.Jine, new TimeSlot(840, 60)));
        AddedDraft(book, new("Ráno", Day, Day, NoteKind.Jine, new TimeSlot(480, 60)));
        Added(book, "Celý den", Day);
        DateTime written = File.GetLastWriteTimeUtc(temp.File);
        CalendarDocument read = CalendarTransfer.Read(temp.Root);
        Assert.True(CalendarQueries.Upcoming(read, Day).Select(n => n.Text).SequenceEqual(["Celý den", "Ráno", "Odpoledne"]), "Home order is wrong");
        Assert.Equal(written, File.GetLastWriteTimeUtc(temp.File));
    }

    // ---- preference rozložení ---------------------------------------------------------------

    private static void LayoutBasics()
    {
        using var temp = new TempFolder();
        var store = new CalendarLayoutStore(temp.Root);
        CalendarLayoutLoad load = store.Load();
        Assert.True(load is { CanSave: true, Exists: false } && load.Layout.WeekPercent == 35, "Default is 35:65");
        Assert.True(!File.Exists(store.FilePath), "Load created the file");
        Assert.True(store.Save(new CalendarLayout(42), out _));
        Assert.Equal(42, new CalendarLayoutStore(temp.Root).Load().Layout.WeekPercent);
        Assert.True(!store.Save(new CalendarLayout(81), out string? error) && error!.Contains("20–80"), "Out-of-range saved");
        Assert.True(!store.Save(new CalendarLayout(int.MinValue), out _));
        Assert.Equal(42, new CalendarLayoutStore(temp.Root).Load().Layout.WeekPercent);
        Assert.True(!File.Exists(temp.File), "Preferences touched calendar.json");
    }

    private static void LayoutCorrupt()
    {
        foreach (string json in new[] { "{", "{\"schemaVersion\":2,\"weekPercent\":40}", "{\"schemaVersion\":1,\"weekPercent\":95}",
            "{\"schemaVersion\":1,\"weekPercent\":40,\"x\":1}", "{\"schemaVersion\":1}", "{\"schemaVersion\":1,\"weekPercent\":\"40\"}", "[]" })
        {
            using var temp = new TempFolder();
            var (book, _, _) = Open(temp);
            Added(book, "Poznámka zůstává", Day);
            byte[] bytes = Encoding.UTF8.GetBytes(json);
            string path = CalendarLayoutStore.PathOf(temp.Root);
            File.WriteAllBytes(path, bytes);
            var store = new CalendarLayoutStore(temp.Root);
            CalendarLayoutLoad load = store.Load();
            Assert.True(load is { CanSave: false } && load.Layout == CalendarLayout.Default && load.Error!.Contains("Poznámek se to netýká"),
                "Corrupt preferences not reported: " + json);
            Assert.True(!store.Save(new CalendarLayout(50), out _), "Corrupt preferences overwritten: " + json);
            Assert.SameBytes(bytes, path);
            var (reopened, _, _) = Open(temp);
            Assert.True(reopened.CanSave && reopened.Add("Další", Day, null, NoteKind.Jine).Success, "Notes blocked by preferences");
        }
    }

    private static void LayoutExternalChange()
    {
        using var temp = new TempFolder();
        var store = new CalendarLayoutStore(temp.Root);
        store.Load();
        Assert.True(store.Save(new CalendarLayout(40), out _));
        byte[] foreign = CalendarLayoutStore.Encode(new CalendarLayout(60));
        File.WriteAllBytes(store.FilePath, foreign);
        Assert.True(!store.Save(new CalendarLayout(45), out string? error) && error!.Contains("jiný program"), "External change not detected");
        Assert.SameBytes(foreign, store.FilePath);
    }
}
