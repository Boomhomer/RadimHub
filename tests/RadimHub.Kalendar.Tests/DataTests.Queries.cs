using RadimHub.Modules.Kalendar.Data;

/// <summary>Blok 3: dotazy pro přehled na 14 dní, tečky v malém měsíci a hledání.</summary>
internal static partial class DataTests
{
    private static void RegisterQueries(Action<string, Action> run)
    {
        run("Query: 14-day overview includes ongoing notes, each note once, in order", Upcoming);
        run("Query: days with notes are clipped to the month grid", DaysWithNotes);
        run("Query: search ignores case and diacritics and needs every word", Search);
    }

    private static CalendarDocument Document(params (string Text, DateOnly From, DateOnly To, NoteKind Kind)[] notes)
    {
        long sequence = 0;
        return CalendarDocument.Create(
            notes.Select(n => new CalendarNote(Guid.NewGuid(), ++sequence, n.Text, n.From, n.To, n.Kind)).ToArray(),
            sequence + 1);
    }

    private static void Upcoming()
    {
        DateOnly today = Day; // středa 2. 12. 2026
        CalendarDocument doc = Document(
            ("Konec okna", today.AddDays(13), today.AddDays(13), NoteKind.Jine),
            ("Mimo okno", today.AddDays(14), today.AddDays(14), NoteKind.Jine),
            ("Probíhající volno", today.AddDays(-3), today.AddDays(2), NoteKind.Volno),
            ("Včera skončilo", today.AddDays(-5), today.AddDays(-1), NoteKind.Volno),
            ("Dnes druhá", today, today, NoteKind.Lekar),
            ("Dlouhé přes okno", today.AddDays(5), today.AddDays(40), NoteKind.Volno),
            ("Zítra", today.AddDays(1), today.AddDays(1), NoteKind.HomeOffice));

        string[] texts = CalendarQueries.Upcoming(doc, today).Select(n => n.Text).ToArray();
        Assert.Equal("Probíhající volno|Dnes druhá|Zítra|Dlouhé přes okno|Konec okna", string.Join('|', texts));
        Assert.Equal(texts.Length, texts.Distinct().Count(), "Note listed twice");
        Assert.Equal(0, CalendarQueries.Upcoming(CalendarDocument.Create([], 1), today).Count);
    }

    private static void DaysWithNotes()
    {
        DateOnly first = new(2026, 11, 30), last = new(2027, 1, 10);
        CalendarDocument doc = Document(
            ("Přes začátek", new(2026, 11, 25), new(2026, 12, 1), NoteKind.Volno),
            ("Jeden den", new(2026, 12, 24), new(2026, 12, 24), NoteKind.Jine),
            ("Přes konec", new(2027, 1, 9), new(2027, 1, 20), NoteKind.Volno),
            ("Mimo", new(2027, 2, 1), new(2027, 2, 1), NoteKind.Jine));
        HashSet<DateOnly> days = CalendarQueries.DaysWithNotes(doc, first, last);
        DateOnly[] expected = [new(2026, 11, 30), new(2026, 12, 1), new(2026, 12, 24), new(2027, 1, 9), new(2027, 1, 10)];
        Assert.Equal(string.Join(',', expected), string.Join(',', days.Order()));
    }

    private static void Search()
    {
        CalendarDocument doc = Document(
            ("Zubní LÉKAŘ 14:30", new(2026, 12, 9), new(2026, 12, 9), NoteKind.Lekar),
            ("Práce z domu", new(2026, 12, 1), new(2026, 12, 1), NoteKind.HomeOffice),
            ("Porada  týmu   Alfa", new(2026, 11, 2), new(2026, 11, 2), NoteKind.Jine),
            ("Lekarna vyzvednout", new(2026, 12, 9), new(2026, 12, 9), NoteKind.Jine));

        string Find(string query) => string.Join('|', CalendarQueries.Search(doc, query).Select(n => n.Text));
        Assert.Equal("Zubní LÉKAŘ 14:30|Lekarna vyzvednout", Find("lekar"));
        Assert.Equal("Zubní LÉKAŘ 14:30", Find("ZUBNI lékař"));
        Assert.Equal("Zubní LÉKAŘ 14:30", Find("  lékař   zub "));
        Assert.Equal("Práce z domu", Find("home office"));
        Assert.Equal("Porada  týmu   Alfa", Find("tymu alfa"));
        Assert.Equal("Porada  týmu   Alfa", Find("týmu    alfa"));
        Assert.Equal("", Find("lékař alfa"));
        Assert.Equal("", Find("   "));
        Assert.Equal("prace z domu", CalendarQueries.Fold("  PRÁCE\tz  DOMU "));
    }
}
