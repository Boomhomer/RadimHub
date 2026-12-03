namespace RadimHub.XmlProcessing;

/// <summary>
/// Délka hodnoty v jednotkách UTF-16, stejně jako u stávajících limitů mapování. Znak mimo základní
/// rovinu, například 😀, zabírá dvě jednotky. Vícehodnotová pole se měří po jednotlivých hodnotách.
/// </summary>
public static class ValueLength
{
    /// <summary>Identifikátor definice uložený u měření, aby šlo starší měření rozpoznat a neplatné nepoužít.</summary>
    public const string Algorithm = "utf16-v1";
    /// <summary>Nejmenší navržený limit, aby krátké hodnoty měly rozumnou rezervu.</summary>
    public const int MinimumSuggestion = 16;
    /// <summary>Nejvyšší limit hodnoty mapovaného pole.</summary>
    public const int MaximumSuggestion = MappingRules.MaximumValueCharacters;

    /// <summary>Délka hodnoty v jednotkách UTF-16.</summary>
    public static int Of(ReadOnlySpan<char> value) => value.Length;

    /// <summary>Délky částí se sčítají i při rozdělení dvojice náhradních znaků.</summary>
    public static int OfChunk(ReadOnlySpan<char> chunk) => Of(chunk);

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
