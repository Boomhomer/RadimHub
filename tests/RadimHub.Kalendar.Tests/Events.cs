using RadimHub.Modules.Kalendar.Data;

internal static partial class Program
{
    static void Events()
    {
        using var temp = new TempFolder();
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
    }
}
