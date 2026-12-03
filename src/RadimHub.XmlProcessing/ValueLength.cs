namespace RadimHub.XmlProcessing;

/// <summary>
/// Jednotná definice délky hodnoty pro analýzu struktury, transformace a indexaci: počet znaků Unicode
/// (code points). Znak mimo základní rovinu, například emoji, zapsaný v UTF-16 dvojicí náhradních znaků,
/// se počítá jako jeden znak. Vícehodnotová pole se měří po jednotlivých hodnotách.
/// </summary>
public static class ValueLength
{
    /// <summary>Identifikátor definice uložený u měření, aby šlo starší měření rozpoznat a neplatné nepoužít.</summary>
    public const string Algorithm = "codepoints-v1";
    /// <summary>Nejmenší navržený limit, aby krátké hodnoty měly rozumnou rezervu.</summary>
    public const int MinimumSuggestion = 16;
    /// <summary>Nejvyšší limit hodnoty mapovaného pole.</summary>
    public const int MaximumSuggestion = MappingRules.MaximumValueCharacters;

    /// <summary>Délka hodnoty ve znacích Unicode. Osamocený náhradní znak se počítá jako jeden znak.</summary>
    public static int Of(ReadOnlySpan<char> value)
    {
        // Běžný text bez náhradních znaků vyřídí jediné vektorizované hledání.
        int first = value.IndexOfAnyInRange(LowSurrogateStart, LowSurrogateEnd);
        if (first < 0) return value.Length;
        int length = value.Length;
        for (int i = Math.Max(first, 1); i < value.Length; i++)
            if (char.IsLowSurrogate(value[i]) && char.IsHighSurrogate(value[i - 1])) length--;
        return length;
    }

    private const char LowSurrogateStart = '\uDC00', LowSurrogateEnd = '\uDFFF';

    /// <summary>
    /// Příspěvek části souvislého platného textu k délce. Dvojice rozdělená mezi dvě části se započte jednou,
    /// protože se odečítá jen její druhá polovina. Platí pro text z XML parseru, který osamocené náhradní znaky odmítá.
    /// </summary>
    public static int OfChunk(ReadOnlySpan<char> chunk)
    {
        int first = chunk.IndexOfAnyInRange(LowSurrogateStart, LowSurrogateEnd);
        if (first < 0) return chunk.Length;
        int length = chunk.Length;
        foreach (char c in chunk[first..])
            if (char.IsLowSurrogate(c)) length--;
        return length;
    }

    /// <summary>
    /// Navržený limit pro naměřené maximum: maximum zvýšené o 25 %, zaokrouhlené nahoru na dvě platné číslice
    /// a omezené na rozsah <see cref="MinimumSuggestion"/> až <see cref="MaximumSuggestion"/>. Návrh se nikdy
    /// nepoužije bez potvrzení uživatelem.
    /// </summary>
    public static int Suggest(long maximum)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maximum);
        if (maximum >= MaximumSuggestion) return MaximumSuggestion;
        long reserve = (maximum * 5 + 3) / 4;
        long magnitude = 1;
        while (reserve / magnitude >= 100) magnitude *= 10;
        long rounded = (reserve + magnitude - 1) / magnitude * magnitude;
        return (int)Math.Clamp(rounded, MinimumSuggestion, MaximumSuggestion);
    }
}

/// <summary>
/// Největší naměřené délky hodnot jedné cesty ve snapshotu podle <see cref="ValueLength"/>.
/// <paramref name="Text"/> je přímý text prvku (bez potomků), hodnota atributu nebo textového uzlu;
/// <paramref name="Deep"/> je text prvku včetně všech potomků (XPath string-value). U uzlů, které nejsou prvky,
/// se obě hodnoty rovnají.
/// </summary>
public sealed record PathValueLength(string Canonical, long Text, long Deep);
