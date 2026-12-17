using RadimHub.Modules.Kalendar.Data;

internal static partial class Program
{
    static void Events()
    {
        using var temp = new TempFolder();
        var zone = TimeZoneInfo.FindSystemTimeZoneById("Central Europe Standard Time");
        Assert.True(TimeText.Warning(new(2026,3,29), new(150,10), zone)!.StartsWith("Neexistující"));
        Assert.True(TimeText.Warning(new(2026,10,25), new(150,10), zone)!.StartsWith("Dvojznačný"));
        Assert.True(TimeText.Warning(new(2026,10,25), new(150,10), TimeZoneInfo.Utc) == null);
        var store = new CalendarStore(Path.GetDirectoryName(temp.File)!);
        var book = new CalendarBook(store, TimeProvider.System);
        book.Open();
        DateOnly d = new(2028, 2, 28);
        Assert.True(book.Add("old", d, null, NoteKind.Jine).Success);
        var old = book.Document;
        var id = book.Add(new("midnight", d, d, NoteKind.Jine, new(1439, 1))).Note!.Id;
        Assert.True(book.Document.Schema == 2 && !book.Document.Notes.Last().Covers(d.AddDays(1)));
        var n = book.Update(id, new("overnight", d, d.AddDays(2), NoteKind.Jine, new(1439, 1442))).Note!;
        Assert.True(n.Id == id && n.Slice(d) == new TimeSlot(1439,1) && n.Slice(d.AddDays(1)) == new TimeSlot(0,1440)
            && n.Slice(d.AddDays(2)) == new TimeSlot(0,1) && File.Exists(store.LastMigrationCopy));
        Assert.True(book.Add(new("holiday", d, d.AddDays(1), NoteKind.Jine, AllDay:true)).Success);
        var doc = CalendarDocument.FromJson(File.ReadAllBytes(temp.File));
        Assert.True(doc.Schema == 3 && doc.SameAs(book.Document) && doc.Notes.Last().AllDay && !doc.Notes.First().AllDay);
        Assert.True(CalendarTransfer.ToDocument(CalendarTransfer.ToPortable(doc)).SameAs(doc));
        Assert.True(!store.Save(old, out _));
        Assert.True(CalendarQueries.Search(doc, "overnight", d.AddDays(1), d.AddDays(2)).Single().Id == id);
        Assert.True(CalendarQueries.Search(doc, "midnight", d.AddDays(1)).Count == 0);
        var source = IsoWeek.Of(new DateOnly(2026,12,31));
        var target = source.Next;
        var sunday = source.Sunday;
        Assert.True(book.Add(new("before", source.Monday.AddDays(-1), source.Monday, NoteKind.Jine)).Success);
        Assert.True(book.Add(new("all", sunday, sunday.AddDays(1), NoteKind.Jine, AllDay:true)).Success);
        Assert.True(book.Add(new("overnight", sunday, sunday.AddDays(1), NoteKind.Jine, new(1439,2))).Success);
        Assert.True(book.Add(new("note", sunday, sunday, NoteKind.Jine)).Success);
        var original = book.Document;
        Assert.True(book.PreviewWeek(source,target).Length == 3 && book.CopyWeek(source,target,false).Success);
        Assert.True(book.Document.Notes.Take(original.Notes.Length).SequenceEqual(original.Notes));
        Assert.True(book.Document.Notes.TakeLast(3).All(c => c.From == target.Sunday && original.Find(c.Id) == null));
        Assert.True(book.PreviewWeek(source,target).All(p => p.Duplicate) && !book.CopyWeek(source,target,false).Success);
        Assert.True(book.CopyWeek(source,target,true).Success && book.Document.Notes.Length == original.Notes.Length + 6);
    }
}
