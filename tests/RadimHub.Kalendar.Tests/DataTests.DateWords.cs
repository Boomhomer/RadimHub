using RadimHub.Modules.Kalendar.UI;

/// <summary>Etapa K-A, blok 4: data zadaná slovy (dnes, zítra, pozítří, názvy dnů, +N).</summary>
internal static partial class DataTests
{
    private static void RegisterDateWords(Action<string, Action> run)
    {
        run("Date words: today, tomorrow, day after tomorrow and +N from the reference", DateWordsRelative);
        run("Date words: dnes, zítra, pozítří count from the real today, day names and +N from the reference", DateWordsToday);
        run("Date words: day names and abbreviations with and without diacritics, never the same day", DateWordsDayNames);
        run("Date words: week, month, leap day and year boundaries", DateWordsBoundaries);
        run("Date words: invalid words are refused, numeric dates are unchanged", DateWordsInvalid);
        run("Date words: non-ASCII Unicode digits are refused without an exception", DateWordsUnicodeDigits);
    }

    /// <summary>Bez <paramref name="today"/> je dnešek shodný s výchozím bodem.</summary>
    private static DateOnly Word(string text, DateOnly reference, DateOnly? today = null)
    {
        Assert.True(DateText.TryParseWord(text, reference, today ?? reference, out DateOnly date), $"'{text}' not read from {reference}");
        return date;
    }

    private static void DateWordsToday()
    {
        // Poznámka 10. 12. 2026, dnes je 2. 12. 2026.
        DateOnly reference = new(2026, 12, 10), today = new(2026, 12, 2);
        Assert.Equal(today, Word("dnes", reference, today));
        Assert.Equal(new DateOnly(2026, 12, 3), Word("Zítra", reference, today));
        Assert.Equal(new DateOnly(2026, 12, 4), Word("pozitri", reference, today));
        Assert.Equal(new DateOnly(2026, 12, 11), Word("+1", reference, today));
        Assert.Equal(new DateOnly(2026, 12, 14), Word("po", reference, today));
        Assert.Equal(new DateOnly(2026, 12, 17), Word("čtvrtek", reference, today));
        // Dnešek na přelomu roku a výchozí bod daleko jinde.
        Assert.Equal(new DateOnly(2027, 1, 1), Word("zítra", new DateOnly(2020, 5, 5), new DateOnly(2026, 12, 31)));
        Assert.Equal(new DateOnly(2027, 1, 2), Word("pozítří", new DateOnly(2030, 1, 1), new DateOnly(2026, 12, 31)));
        // Konec rozsahu se kontroluje od skutečného výchozího bodu slova.
        Assert.True(!DateText.TryParseWord("zítra", reference, DateOnly.MaxValue, out _), "zítra past DateOnly.MaxValue");
        Assert.Equal(new DateOnly(2026, 12, 11), Word("+1", reference, DateOnly.MaxValue));
        Assert.True(!DateText.TryParseWord("+1", DateOnly.MaxValue, today, out _), "+1 past DateOnly.MaxValue");
        Assert.Equal(new DateOnly(2026, 12, 3), Word("zítra", DateOnly.MaxValue, today));
    }

    private static void DateWordsUnicodeDigits()
    {
        DateOnly wednesday = new(2026, 12, 2);
        // Plnošířkové, arabsko-indické a dévanágarí číslice: \d by je přijalo, int.Parse ne.
        foreach (string text in new[] { "+３", "+٣", "+१२", "+1２", "+ ٣" })
            Assert.True(!DateText.TryParseWord(text, wednesday, wednesday, out _), $"'{text}' must not be read");
        foreach (string text in new[] { "４. １２.", "٤. ١٢.", "4. ١٢. 2026", "4. 12. ２０２６" })
            Assert.True(!DateText.TryParse(text, wednesday, out _), $"'{text}' must not be read as a date");
        Assert.True(DateText.TryParseWord("+12", wednesday, wednesday, out DateOnly ascii) && ascii == new DateOnly(2026, 12, 14), "ASCII +N");
    }

    private static void DateWordsRelative()
    {
        DateOnly wednesday = new(2026, 12, 2);
        foreach (string text in new[] { "dnes", "Dnes", "DNES", " dnes ", "+0", "+ 0" })
            Assert.Equal(wednesday, Word(text, wednesday), text);
        foreach (string text in new[] { "zítra", "Zítra", "ZÍTRA", "zitra", "ZITRA", "\tzítra  ", "+1", "+01" })
            Assert.Equal(new DateOnly(2026, 12, 3), Word(text, wednesday), text);
        foreach (string text in new[] { "pozítří", "Pozítří", "POZITRI", "pozitri", "+2" })
            Assert.Equal(new DateOnly(2026, 12, 4), Word(text, wednesday), text);
        Assert.Equal(new DateOnly(2026, 12, 9), Word("+ 7", wednesday));
        Assert.Equal(new DateOnly(2027, 12, 3), Word("+366", wednesday));
        Assert.Equal(new DateOnly(2054, 4, 18), Word("+9999", wednesday));
    }

    private static void DateWordsDayNames()
    {
        // Středa 2. 12. 2026: dny po ní, středa až za týden.
        DateOnly wednesday = new(2026, 12, 2);
        var expected = new (string[] Words, DateOnly Day)[]
        {
            (["pondělí", "Pondělí", "PONDELI", "pondeli", "po", "Po", "PO"], new(2026, 12, 7)),
            (["úterý", "Úterý", "utery", "UTERY", "út", "Út", "ut"], new(2026, 12, 8)),
            (["středa", "Středa", "streda", "st", "St"], new(2026, 12, 9)),
            (["čtvrtek", "Čtvrtek", "ctvrtek", "čt", "Čt", "ct", "CT"], new(2026, 12, 3)),
            (["pátek", "Pátek", "patek", "PATEK", "pá", "Pá", "pa"], new(2026, 12, 4)),
            (["sobota", "Sobota", "SOBOTA", "so", "So"], new(2026, 12, 5)),
            (["neděle", "Neděle", "nedele", "ne", "Ne", "NE"], new(2026, 12, 6)),
        };
        foreach (var (words, day) in expected)
            foreach (string word in words)
                Assert.Equal(day, Word(word, wednesday), word);

        // Každý výchozí den a každý cílový den: 1 až 7 dní dopředu, nikdy tentýž den.
        string[] shortNames = ["po", "út", "st", "čt", "pá", "so", "ne"];
        for (int start = 0; start < 7; start++)
        {
            DateOnly reference = new DateOnly(2026, 11, 30).AddDays(start);
            for (int target = 0; target < 7; target++)
            {
                DateOnly day = Word(shortNames[target], reference);
                int distance = day.DayNumber - reference.DayNumber;
                int expectedDistance = target > start ? target - start : target - start + 7;
                Assert.Equal(expectedDistance, distance, $"{shortNames[target]} from {reference}");
            }
        }
    }

    private static void DateWordsBoundaries()
    {
        // Přelom týdne: z neděle je zítra a pondělí v dalším týdnu, neděle za týden.
        DateOnly sunday = new(2026, 12, 6);
        Assert.Equal(new DateOnly(2026, 12, 7), Word("zítra", sunday));
        Assert.Equal(new DateOnly(2026, 12, 7), Word("po", sunday));
        Assert.Equal(new DateOnly(2026, 12, 13), Word("ne", sunday));
        Assert.Equal(new DateOnly(2026, 12, 13), Word("neděle", new DateOnly(2026, 12, 7)));

        // Přelom měsíce včetně 29. 2. v přestupném roce.
        Assert.Equal(new DateOnly(2026, 12, 2), Word("pozítří", new DateOnly(2026, 11, 30)));
        Assert.Equal(new DateOnly(2027, 2, 1), Word("zítra", new DateOnly(2027, 1, 31)));
        Assert.Equal(new DateOnly(2027, 3, 1), Word("zítra", new DateOnly(2027, 2, 28)));
        Assert.Equal(new DateOnly(2028, 2, 29), Word("zítra", new DateOnly(2028, 2, 28)));
        Assert.Equal(new DateOnly(2028, 3, 1), Word("pozítří", new DateOnly(2028, 2, 28)));
        Assert.Equal(new DateOnly(2028, 3, 3), Word("pá", new DateOnly(2028, 2, 28)));

        // Přelom roku.
        DateOnly silvestr = new(2026, 12, 31);
        Assert.Equal(new DateOnly(2027, 1, 1), Word("zítra", silvestr));
        Assert.Equal(new DateOnly(2027, 1, 1), Word("pátek", silvestr));
        Assert.Equal(new DateOnly(2027, 1, 4), Word("po", silvestr));
        Assert.Equal(new DateOnly(2027, 1, 7), Word("čt", silvestr));
        Assert.Equal(new DateOnly(2027, 1, 2), Word("+3", new DateOnly(2026, 12, 30)));
        Assert.Equal(new DateOnly(2029, 1, 1), Word("+366", new DateOnly(2028, 1, 1)));

        // Konec rozsahu DateOnly: posun za něj se nepřečte.
        Assert.Equal(DateOnly.MaxValue, Word("dnes", DateOnly.MaxValue));
        Assert.True(!DateText.TryParseWord("zítra", DateOnly.MaxValue, DateOnly.MaxValue, out _), "Past DateOnly.MaxValue");
        Assert.True(!DateText.TryParseWord("po", DateOnly.MaxValue, DateOnly.MaxValue, out _), "Past DateOnly.MaxValue");
    }

    private static void DateWordsInvalid()
    {
        DateOnly wednesday = new(2026, 12, 2);
        foreach (string text in new[] { "", "  ", "zítřek", "zitra!", "z", "p", "pon", "nedel", "po.", "příští pátek", "pátek 4. 12.",
                     "+", "-1", "+-1", "+ -1", "1", "+12345", "+1.5", "+ 1 den", "dnes+1", "5. 12.", "12" })
            Assert.True(!DateText.TryParseWord(text, wednesday, wednesday, out _), $"'{text}' must not be read as a word");
        // Číselné formáty se nemění a slova nečtou.
        Assert.True(!DateText.TryParse("zítra", wednesday, out _) && !DateText.TryParse("+1", wednesday, out _), "Numeric parser reads words");
        Assert.True(DateText.TryParse("4. 12.", wednesday, out DateOnly numeric) && numeric == new DateOnly(2026, 12, 4), "Numeric date");
        Assert.True(DateText.TryParse("3. 1.", wednesday, out numeric) && numeric == new DateOnly(2027, 1, 3), "Numeric date next year");
    }
}
