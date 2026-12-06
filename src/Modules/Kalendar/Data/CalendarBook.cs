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

    public BookResult Add(string text, DateOnly from, DateOnly? to, NoteKind kind)
    {
        text = NoteRules.Clean(text);
        DateOnly end = to ?? from;
        string? problem = NoteRules.Problem(text, from, end, kind);
        if (problem != null) return BookResult.Fail(problem);
        var note = new CalendarNote(Guid.NewGuid(), Document.NextSequence, text, from, end, kind);
        return Commit(Document.With(note), note);
    }

    /// <summary>Úprava zachová ID i pořadí. Prázdný text změnu odmítne a poznámku nesmaže.</summary>
    public BookResult Update(Guid id, string text, DateOnly from, DateOnly? to, NoteKind kind)
    {
        CalendarNote? current = Document.Find(id);
        if (current == null) return BookResult.Fail("Poznámka už neexistuje.");
        text = NoteRules.Clean(text);
        DateOnly end = to ?? from;
        string? problem = NoteRules.Problem(text, from, end, kind);
        if (problem != null) return BookResult.Fail(problem);
        CalendarNote changed = current with { Text = text, From = from, To = end, Kind = kind };
        if (changed == current) return new(true, null, current);
        return Commit(Document.Replace(changed), changed);
    }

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
