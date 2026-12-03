using RadimHub.Contracts;
using RadimHub.Modules.Kalendar.Data;
using RadimHub.Modules.Kalendar.UI;

/// <summary>Etapa K-A, blok 4: data slovy v polích „od“ a „do“. Všechna data jsou smyšlená.</summary>
internal static partial class UiTests
{
    private static void RegisterDateWords(Action<string, Action> run, string? screenshots)
    {
        run("UI K-A: word in 'do' becomes a date on leaving the field and on saving", DateWordsNewNote);
        run("UI K-A: edit counts words from today, day names and +N from the edited day and the start", DateWordsEdit);
        run("UI K-A: dnes, zítra and pozítří follow the real today across midnight and the year", DateWordsToday);
        run("UI K-A: words across week, month and year boundaries", DateWordsBoundariesUi);
        run("UI K-A: invalid words and range rules behave as before", DateWordsInvalidUi);
        if (screenshots != null)
            run("UI K-A: date word screenshots in both themes", () =>
                DateWordsScreenshots(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(screenshots))!, "ka-block4")));
    }

    private static void DateWordsNewNote()
    {
        using var host = new Host();
        host.W.OpenNew(Wednesday);
        host.Type("Smyšlená služební cesta");
        host.Editor.ToField.Focus();
        host.Editor.ToField.Text = "Pá";
        host.Editor.TextField.Focus();
        Pump();
        Assert.Equal("4. 12. 2026", host.Editor.ToField.Text, "Word replaced after leaving the field");
        Assert.True(!host.Editor.ToField.InvalidInput && !host.W.MessageIsError && host.Editor.Active, "Leaving only shows the date");
        Key(Keys.Enter);
        CalendarNote trip = host.Notes.Single();
        Assert.True(trip.From == Wednesday && trip.To == new DateOnly(2026, 12, 4), $"Saved {trip.From} – {trip.To}");

        // Uložení Enterem přímo z pole: slovo se přečte i bez opuštění pole.
        Assert.True(host.Editor.Active && host.Editor.ToField.Text == "", "Next entry is prepared with an empty 'do'");
        host.Type("Smyšlené školení");
        host.Editor.ToField.Focus();
        host.Editor.ToField.Text = "+3";
        Key(Keys.Enter);
        Assert.Equal(new DateOnly(2026, 12, 5), host.Notes.Single(n => n.Text == "Smyšlené školení").To);
        Key(Keys.Escape);
        // „dnes“ v „do“ je skutečný dnešek (středa 2. 12.), ne začátek poznámky v pondělí 30. 11.
        host.W.OpenNew(new DateOnly(2026, 11, 30));
        host.Type("Do dneška");
        host.Editor.ToField.Focus();
        host.Editor.ToField.Text = "dnes";
        Key(Keys.Enter);
        Key(Keys.Escape);
        CalendarNote untilToday = host.Notes.Single(n => n.Text == "Do dneška");
        Assert.True(untilToday.From == new DateOnly(2026, 11, 30) && untilToday.To == Wednesday, $"Saved {untilToday.From} – {untilToday.To}");
    }

    private static void DateWordsEdit()
    {
        using var host = new Host();
        CalendarNote note = Seed(host, "Smyšlená dovolená", new DateOnly(2026, 12, 3), new DateOnly(2026, 12, 8), NoteKind.Volno);
        // Úprava z pátku 4. 12., dnes je středa 2. 12.: „zítra“ je 3. 12. od skutečného dneška.
        host.W.OpenEdit(note.Id, new DateOnly(2026, 12, 4));
        Pump();
        host.Editor.FromField.Focus();
        host.Editor.FromField.Text = "zítra";
        host.Editor.ToField.Focus();
        Pump();
        Assert.Equal("3. 12. 2026", host.Editor.FromField.Text);
        // +N v „do“ se počítá od nového začátku 3. 12., ne od upravovaného dne 4. 12.
        host.Editor.ToField.Text = "+2";
        host.Editor.TextField.Focus();
        Pump();
        Assert.Equal("5. 12. 2026", host.Editor.ToField.Text);
        Key(Keys.Enter);
        CalendarNote edited = host.W.Book.Document.Find(note.Id)!;
        Assert.True(edited.From == new DateOnly(2026, 12, 3) && edited.To == new DateOnly(2026, 12, 5), $"Saved {edited.From} – {edited.To}");

        // „dnes“ v „od“ je skutečný dnešek, ne upravovaný den.
        host.W.OpenEdit(note.Id, new DateOnly(2026, 12, 4));
        host.Editor.FromField.Text = "Dnes";
        host.Editor.TextField.Focus();
        Key(Keys.Enter);
        Assert.Equal(Wednesday, host.W.Book.Document.Find(note.Id)!.From);

        // Názvy dnů v obou polích při uložení bez opuštění polí: „od“ od upravovaného dne 5. 12.,
        // „do“ od přečteného „od“.
        host.W.OpenEdit(note.Id, new DateOnly(2026, 12, 5));
        host.Editor.FromField.Text = "po";
        host.Editor.ToField.Text = "st";
        host.Editor.ToField.Focus();
        Key(Keys.Enter);
        edited = host.W.Book.Document.Find(note.Id)!;
        Assert.True(edited.From == new DateOnly(2026, 12, 7) && edited.To == new DateOnly(2026, 12, 9), $"Saved {edited.From} – {edited.To}");
    }

    private static void DateWordsBoundariesUi()
    {
        using var host = new Host();
        // Přelom roku: čtvrtek 31. 12. 2026, „po“ je 4. 1. 2027.
        host.W.ShowWeek(new IsoWeek(2026, 53));
        host.W.OpenNew(new DateOnly(2026, 12, 31));
        host.Type("Smyšlený výlet");
        host.Editor.ToField.Focus();
        host.Editor.ToField.Text = "po";
        host.Editor.TextField.Focus();
        Pump();
        Assert.Equal("4. 1. 2027", host.Editor.ToField.Text);
        Key(Keys.Enter);
        Key(Keys.Escape);
        CalendarNote trip = host.Notes.Single();
        Assert.True(trip.From == new DateOnly(2026, 12, 31) && trip.To == new DateOnly(2027, 1, 4), $"Saved {trip.From} – {trip.To}");
        host.W.ShowWeek(new IsoWeek(2027, 1));
        Pump();
        Assert.True(host.Row(new DateOnly(2027, 1, 4)).Lines.Any(l => l.Note.Id == trip.Id), "Shown on Monday of the next year");

        // Přelom týdne a měsíce: z neděle 6. 12. je „po“ pondělí dalšího týdne, z 30. 11. je +2 2. 12.
        host.W.ShowWeek(new IsoWeek(2026, 49));
        host.W.OpenNew(new DateOnly(2026, 12, 6));
        host.Type("Přes týden");
        host.Editor.ToField.Text = "po";
        Key(Keys.Enter);
        Key(Keys.Escape);
        Assert.Equal(new DateOnly(2026, 12, 7), host.Notes.Single(n => n.Text == "Přes týden").To);
        host.W.OpenNew(new DateOnly(2026, 11, 30));
        host.Type("Přes měsíc");
        host.Editor.ToField.Text = "+ 2";
        Key(Keys.Enter);
        Key(Keys.Escape);
        Assert.Equal(new DateOnly(2026, 12, 2), host.Notes.Single(n => n.Text == "Přes měsíc").To);
    }

    private static void DateWordsToday()
    {
        // Dnes je čtvrtek 31. 12. 2026 ve 23:59.
        using var host = new Host(now: new DateTimeOffset(2026, 12, 31, 23, 59, 0, TimeSpan.Zero));
        host.W.OpenNew(new DateOnly(2026, 12, 31));
        host.Type("Smyšlený silvestr");
        host.Editor.ToField.Focus();
        host.Editor.ToField.Text = "zítra";
        host.Editor.TextField.Focus();
        Pump();
        Assert.Equal("1. 1. 2027", host.Editor.ToField.Text);
        // Po půlnoci se „pozítří“ počítá od nového dneška 1. 1. 2027.
        host.Time.Advance(TimeSpan.FromMinutes(2));
        host.Editor.ToField.Focus();
        host.Editor.ToField.Text = "pozítří";
        host.Editor.TextField.Focus();
        Pump();
        Assert.Equal("3. 1. 2027", host.Editor.ToField.Text);
        Key(Keys.Enter);
        Key(Keys.Escape);
        CalendarNote note = host.Notes.Single();
        Assert.True(note.From == new DateOnly(2026, 12, 31) && note.To == new DateOnly(2027, 1, 3), $"Saved {note.From} – {note.To}");
        // „zítra“ před začátkem poznámky platí pravidlo konce před začátkem beze změny.
        host.W.OpenNew(new DateOnly(2027, 1, 3));
        host.Type("Konec před začátkem");
        host.Editor.ToField.Text = "zítra";
        Key(Keys.Enter);
        Assert.True(host.Editor.Active && host.W.NoticeText == "Konec poznámky nesmí být před začátkem." && host.Editor.ToField.Text == "2. 1. 2027",
            "End before start: " + host.W.NoticeText);
        Key(Keys.Escape);
    }

    private static void DateWordsInvalidUi()
    {
        using var host = new Host();
        host.W.OpenNew(Wednesday);
        host.Type("Neplatné slovo");
        host.Editor.ToField.Focus();
        host.Editor.ToField.Text = "zítřek";
        host.Editor.TextField.Focus();
        Pump();
        Assert.True(host.Editor.ToField.Text == "zítřek" && !host.Editor.ToField.InvalidInput && !host.W.MessageIsError, "Leaving keeps invalid text quietly");
        Key(Keys.Enter);
        Assert.True(host.Editor.Active && host.Editor.ToField.InvalidInput && host.W.MessageIsError, "Invalid word refused on save");
        Assert.Equal("Datum „do“ zadejte jako den a měsíc, například 5. 12. nebo 5. 12. 2026.", host.W.NoticeText);
        Assert.Equal(0, host.Notes.Count);

        // Nejvýše 366 dní: +366 od 2. 12. 2026 je 367. den. Pole ukáže, co by se uložilo.
        host.Editor.ToField.Text = "+366";
        Key(Keys.Enter);
        Assert.True(host.Editor.Active && host.W.NoticeText == "Poznámka může trvat nejvýše 366 dní.", "Range limit: " + host.W.NoticeText);
        Assert.Equal("3. 12. 2027", host.Editor.ToField.Text);
        host.Editor.ToField.Text = "+365";
        Key(Keys.Enter);
        Assert.Equal(new DateOnly(2027, 12, 2), host.Notes.Single().To);
        Key(Keys.Escape);

        // Konec před začátkem: „od“ slovem za původním koncem.
        CalendarNote note = Seed(host, "Smyšlená porada", Wednesday, new DateOnly(2026, 12, 4));
        host.W.OpenEdit(note.Id, Wednesday);
        host.Editor.FromField.Text = "+10";
        host.Editor.TextField.Focus();
        Key(Keys.Enter);
        Assert.True(host.Editor.Active && host.W.NoticeText == "Konec poznámky nesmí být před začátkem.", "End before start: " + host.W.NoticeText);
        Assert.Equal("12. 12. 2026", host.Editor.FromField.Text);
        Assert.Equal(note, host.W.Book.Document.Find(note.Id));

        // Neplatné „od“: slovo v „do“ nemá výchozí bod a zůstane, chyba je u „od“ jako dosud.
        host.Editor.FromField.Text = "včera";
        host.Editor.ToField.Text = "zítra";
        Key(Keys.Enter);
        Assert.True(host.Editor.FromField.InvalidInput && host.Editor.ToField.Text == "zítra", "Invalid 'od' keeps 'do' word");
        Assert.True(host.W.NoticeText!.StartsWith("Datum „od“ zadejte"), host.W.NoticeText);
        Key(Keys.Escape);
        Assert.Equal(note, host.W.Book.Document.Find(note.Id));
    }

    private static void DateWordsScreenshots(string directory)
    {
        Directory.CreateDirectory(directory);
        foreach (HubTheme theme in new[] { HubTheme.Dark, HubTheme.Light })
        {
            using var host = new Host(theme: theme);
            CalendarNote note = Seed(host, "Smyšlená dovolená", new DateOnly(2026, 12, 3), new DateOnly(2026, 12, 8), NoteKind.Volno);
            Seed(host, "Porada týmu Alfa", new DateOnly(2026, 11, 30));
            host.W.OpenEdit(note.Id, new DateOnly(2026, 12, 4));
            host.Editor.FromField.Focus();
            host.Editor.FromField.Text = "zítra";
            host.Editor.ToField.Focus();
            host.Editor.ToField.Text = "ne";
            host.Editor.TextField.Focus();
            Pump(20);
            Capture(host.Form, Path.Combine(directory, $"edit-resolved-{theme}.png"));
            host.Form.ClientSize = new Size(784, 521);
            Pump(20);
            host.W.DaysView.EnsureVisible(host.Editor);
            Pump(20);
            Capture(host.Form, Path.Combine(directory, $"narrow-{theme}.png"));
            Key(Keys.Escape);
        }
    }
}
