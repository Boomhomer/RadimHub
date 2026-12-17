namespace RadimHub.Modules.Kalendar.Data;

public sealed record BookResult(bool Success, string? Error, CalendarNote? Note)
{
    public static BookResult Fail(string error) => new(false, error, null);
}

/// <summary>
/// Pracovní stav kalendáře nad úložištěm. Každá změna se nejdřív uloží; teprve po úspěchu
/// se převezme do paměti. Při chybě zůstane dokument v paměti v předchozím stavu.
/// </summary>
public sealed class CalendarBook(CalendarStore store, TimeProvider time)
{
    public static readonly TimeSpan UndoWindow = TimeSpan.FromSeconds(10);

    private (CalendarNote Note, DateTimeOffset At)? _deleted;

    public CalendarDocument Document { get; private set; } = CalendarDocument.Empty;
    /// <summary>Po zmrazení kvůli obnově dat se žádná změna neuloží.</summary>
    public bool Frozen { get; internal set; }
    public bool CanSave => store.CanSave;
    public string? BlockReason => store.BlockReason;
    public string FilePath => store.FilePath;
    public event EventHandler? Changed;

    public CalendarLoad Open()
    {
        CalendarLoad load = store.Load();
        Document = load.Document;
        _deleted = null;
        Changed?.Invoke(this, EventArgs.Empty);
        return load;
    }

    /// <summary>Přidá záznam s úplným obsahem (text, data, druh, volitelný čas a podrobnosti).</summary>
    public BookResult Add(NoteDraft draft)
    {
        draft = Normalize(draft);
        string? problem = NoteRules.Problem(draft);
        if (problem != null) return BookResult.Fail(problem);
        var note = new CalendarNote(Guid.NewGuid(), Document.NextSequence, draft.Text, draft.From, draft.To, draft.Kind, draft.Time, draft.Detail, draft.AllDay);
        return Commit(Document.With(note), note);
    }

    /// <summary>Rychlý zápis poznámky bez času a podrobností (dosavadní editor).</summary>
    public BookResult Add(string text, DateOnly from, DateOnly? to, NoteKind kind) => Add(new NoteDraft(text, from, to ?? from, kind));

    /// <summary>
    /// Nahradí celý obsah záznamu včetně času a podrobností. Zachová ID i pořadí. Prázdný text změnu
    /// odmítne a záznam nesmaže.
    /// </summary>
    public BookResult Update(Guid id, NoteDraft draft)
    {
        CalendarNote? current = Document.Find(id);
        if (current == null) return BookResult.Fail("Poznámka už neexistuje.");
        draft = Normalize(draft);
        string? problem = NoteRules.Problem(draft);
        if (problem != null) return BookResult.Fail(problem);
        CalendarNote changed = current with { Text = draft.Text, From = draft.From, To = draft.To, Kind = draft.Kind, Time = draft.Time, Detail = draft.Detail, AllDay = draft.AllDay };
        if (changed == current) return new(true, null, current);
        return Commit(Document.Replace(changed), changed);
    }

    /// <summary>
    /// Starší volající nemění čas ani podrobnosti. Bez výslovného konce se událost
    /// přesune se zachováním délky. Zadaný konec musí odpovídat uložené časové délce.
    /// </summary>
    public BookResult Update(Guid id, string text, DateOnly from, DateOnly? to, NoteKind kind)
    {
        CalendarNote? current = Document.Find(id);
        if (current == null) return BookResult.Fail("Poznámka už neexistuje.");
        int span = current.IsTimed || current.AllDay ? current.DayCount - 1 : 0;
        if (to == null && from.DayNumber + span > DateOnly.MaxValue.DayNumber)
            return BookResult.Fail("Konec události je mimo rozsah kalendáře.");
        DateOnly end = to ?? from.AddDays(span);
        return Update(id, new NoteDraft(text, from, end, kind, current.Time, current.Detail, current.AllDay));
    }

    private static NoteDraft Normalize(NoteDraft draft) =>
        draft with { Text = NoteRules.Clean(draft.Text), Detail = NoteRules.CleanDetail(draft.Detail) };

    /// <summary>Smaže celou poznámku a na <see cref="UndoWindow"/> ji nabídne k vrácení.</summary>
    public BookResult Delete(Guid id)
    {
        CalendarNote? current = Document.Find(id);
        if (current == null) return BookResult.Fail("Poznámka už neexistuje.");
        BookResult result = Commit(Document.Without(id), current);
        if (result.Success) _deleted = (current, time.GetUtcNow());
        return result;
    }

    /// <summary>Poslední smazaná poznámka, pokud ji lze ještě vrátit.</summary>
    public CalendarNote? Undoable
    {
        get
        {
            if (_deleted is not { } deleted) return null;
            if (time.GetUtcNow() - deleted.At >= UndoWindow) { _deleted = null; return null; }
            return deleted.Note;
        }
    }

    public TimeSpan UndoRemaining =>
        _deleted is { } deleted && Undoable != null ? UndoWindow - (time.GetUtcNow() - deleted.At) : TimeSpan.Zero;

    /// <summary>
    /// Vrátí poslední smazání se stejným ID i pořadím do aktuálního dokumentu.
    /// Pozdější změny ostatních poznámek zůstávají zachované.
    /// </summary>
    public BookResult Undo()
    {
        CalendarNote? note = Undoable;
        if (note == null) return BookResult.Fail("Smazání už nelze vrátit.");
        if (Document.Find(note.Id) != null) { _deleted = null; return BookResult.Fail("Poznámka už v kalendáři je."); }
        BookResult result = Commit(Document.With(note), note);
        if (result.Success) _deleted = null;
        return result;
    }

    internal (NoteDraft Draft, bool Duplicate)[] PreviewWeek(IsoWeek source, IsoWeek target)
    {
        DateOnly start = source.Monday;
        DateOnly destination = target.Monday;
        if (destination.DayNumber > DateOnly.MaxValue.DayNumber - 6)
            throw new ArgumentOutOfRangeException(nameof(target));
        int shift = destination.DayNumber - start.DayNumber;
        var existing = Document.Notes.Select(NoteRules.Draft).ToHashSet();
        return Document.Notes.Where(n => n.From >= start && n.From.DayNumber < start.DayNumber + 7)
            .Select(n => NoteRules.Draft(n) with { From = n.From.AddDays(shift), To = n.To.AddDays(shift) })
            .Select(d => (d, existing.Contains(d))).ToArray();
    }

    internal BookResult CopyWeek(IsoWeek source, IsoWeek target, bool includeDuplicates)
    {
        long sequence = Document.NextSequence;
        (NoteDraft Draft, bool Duplicate)[] plan;
        try { plan = PreviewWeek(source, target); }
        catch (ArgumentOutOfRangeException) { return BookResult.Fail("Cílový týden nebo konec záznamu je mimo rozsah kalendáře."); }
        var drafts = plan.Where(p => includeDuplicates || !p.Duplicate).ToArray();
        if (drafts.Length == 0) return BookResult.Fail("Žádné nové položky ke kopírování.");
        if (sequence >= long.MaxValue - drafts.Length) return BookResult.Fail("Došlo pořadí záznamů.");
        var copies = drafts.Select(p => new CalendarNote(Guid.NewGuid(), sequence++, p.Draft.Text, p.Draft.From,
            p.Draft.To, p.Draft.Kind, p.Draft.Time, p.Draft.Detail, p.Draft.AllDay)).ToArray();
        return Commit(CalendarDocument.Create(Document.Notes.Concat(copies), sequence, Document.Schema), copies[0]);
    }

    public void ForgetUndo() => _deleted = null;

    private BookResult Commit(CalendarDocument next, CalendarNote note)
    {
        if (Frozen) return BookResult.Fail("Calendar je uzamčený kvůli obnově dat. Změna se neuložila.");
        if (!store.Save(next, out string? error)) return BookResult.Fail(error ?? "Calendar se nepodařilo uložit.");
        Document = next;
        Changed?.Invoke(this, EventArgs.Empty);
        return new(true, null, note);
    }
}
