using RadimHub.Modules.Kalendar.Data;

internal static partial class Program
{
    static void ReviewEvents()
    {
        DateOnly first = DateOnly.MinValue, last = DateOnly.MaxValue;
        // The minute difference used to wrap modulo 2^32 to a small positive interval.
        Assert.True(!TimeText.Range(first, first.AddDays(2982617), 0, 0, out var invalid) && invalid == default);
        Assert.True(!TimeText.Range(first, last, 0, 1440, out _));
        Assert.True(!TimeText.Range(last, first, 1439, 0, out _));
        Assert.True(!TimeText.Range(first, first, int.MinValue, int.MaxValue, out _));
        Assert.True(TimeText.Range(first, first.AddDays(366), 0, 0, out var limit) && limit.DurationMinutes == 366 * 1440);
        Assert.True(!TimeText.Range(first, first.AddDays(366), 0, 1, out _));
        Assert.True(TimeText.Range(last, last, 1439, 1440, out var minute) && minute.DurationMinutes == 1);

        using var temp = new TempFolder();
        var book = new CalendarBook(new CalendarStore(temp.Root), TimeProvider.System);
        book.Open();
        DateOnly day = new(2026, 12, 8);
        var morning = book.Add(new("event", day, day, NoteKind.Jine, new(5, 1))).Note!;
        var late = book.Add(new("event", day.AddDays(-1), day, NoteKind.Lekar, new(1439, 31), "detail")).Note!;
        var early = book.Add(new("event", day.AddDays(-1), day, NoteKind.Jine, new(1320, 121))).Note!;
        CalendarNote[] expected = [early, late, morning];
        Assert.True(CalendarQueries.Agenda(book.Document, day).SequenceEqual(expected));
        Assert.True(CalendarQueries.Upcoming(book.Document, day).SequenceEqual(expected));
        Assert.True(CalendarQueries.Search(book.Document, "event", day, day.AddDays(1)).SequenceEqual(expected));
        Assert.True(book.Update(late.Id, "moved", day, null, late.Kind).Note ==
            late with { Text = "moved", From = day, To = day.AddDays(1) });
        Assert.True(book.Update(late.Id, late.Text, late.From, late.To, late.Kind).Note == late);
        Assert.True(!book.Update(late.Id, "bad", last, null, late.Kind).Success);
        var all = book.Add(new("all", day, day.AddDays(2), NoteKind.Volno, AllDay:true)).Note!;
        Assert.True(book.Update(all.Id, all.Text, day.AddDays(1), null, all.Kind).Note ==
            all with { From = day.AddDays(1), To = day.AddDays(3) });

        var source = IsoWeek.Of(day);
        var target = IsoWeek.Of(last.AddDays(-7));
        Assert.True(book.Add("too long", source.Sunday, source.Sunday.AddDays(10), NoteKind.Jine).Success);
        var before = book.Document;
        byte[] bytes = File.ReadAllBytes(temp.File);
        Assert.True(!book.CopyWeek(source, target, true).Success && !book.CopyWeek(source, IsoWeek.Of(last), false).Success);
        Assert.True(ReferenceEquals(before, book.Document));
        Assert.SameBytes(bytes, temp.File);
    }
}
