using System.Globalization;
using System.Text.RegularExpressions;

namespace RadimHub.Modules.Cookbook.Data;

/// <summary>Recalculates ingredient quantities for another number of servings. Only for display, the recipe never changes.</summary>
public readonly record struct Portions(int Original, int Target)
{
    public const int Minimum = 1, Maximum = 99;
    private static readonly CultureInfo Czech = CultureInfo.GetCultureInfo("cs-CZ");

    /// <summary>Shows the quantities as they are written in the recipe.</summary>
    public static Portions Unscaled => default;

    public bool CanScale => Original > 0 && Target > 0;
    public double Factor => CanScale ? (double)Target / Original : 1;

    /// <summary>The whole line. Quantities in words stay as written.</summary>
    public string Format(Ingredient ingredient)
    {
        string line = string.Join(' ', new[] { FormatQuantity(ingredient), ingredient.Unit, ingredient.Name }.Where(part => part.Length > 0));
        return ingredient.Note.Length == 0 ? line : line.Length == 0 ? ingredient.Note : line + ", " + ingredient.Note;
    }

    /// <summary>Only the recalculated quantity, without the unit.</summary>
    public string FormatQuantity(Ingredient ingredient) =>
        ingredient.Amount is { } amount ? Fraction(amount * Factor, ingredient.Unit, 0.005) ?? FormatNumber(amount * Factor) : ingredient.QuantityText;

    /// <summary>A whole number, or at most two decimals without trailing zeros.</summary>
    public static string FormatNumber(double value) =>
        double.IsFinite(value) ? Math.Round(value, 2, MidpointRounding.AwayFromZero).ToString("0.##", Czech) : "";

    /// <summary>The number as it was typed, without rounding, for an edit box.</summary>
    public static string EditNumber(double? value) => value?.ToString("0.##########", Czech) ?? "";

    /// <summary>The quantity for an edit box; a fraction only when it reads back as the same number.</summary>
    public static string EditQuantity(double value, string unit) => Fraction(value, unit, 1e-9) ?? EditNumber(value);

    /// <summary>"1 1/2" for cups, spoons and pieces, where decimals are hard to measure; null when no common fraction is that near.</summary>
    private static string? Fraction(double value, string unit, double tolerance)
    {
        if (Measures.IsMetric(unit) || !(value < 1000)) return null;
        double whole = Math.Floor(value), rest = value - whole;
        foreach ((int part, int of) in new[] { (1, 2), (1, 3), (2, 3), (1, 4), (3, 4), (1, 8), (3, 8), (5, 8), (7, 8) })
            if (Math.Abs(rest - (double)part / of) <= tolerance) return (whole > 0 ? whole.ToString("0", Czech) + " " : "") + part + "/" + of;
        return null;
    }

    /// <summary>Reads a quantity of an ingredient: a number, or a fraction such as "1/2", "1 1/2" or "1½".</summary>
    public static bool TryParseQuantity(string text, out double value)
    {
        if (TryParseNumber(text, out value)) return true;
        foreach ((string sign, string fraction) in new[] { ("½", " 1/2"), ("⅓", " 1/3"), ("⅔", " 2/3"), ("¼", " 1/4"), ("¾", " 3/4"), ("⅛", " 1/8") })
            text = text.Replace(sign, fraction, StringComparison.Ordinal);
        Match match = Regex.Match(text.Trim(), "^(?:([0-9]{1,4}) +)?([0-9]{1,4}) ?/ ?([0-9]{1,4})$", RegexOptions.CultureInvariant);
        if (!match.Success) return false;
        double Part(int group) => match.Groups[group].Success ? double.Parse(match.Groups[group].Value, CultureInfo.InvariantCulture) : 0;
        value = Part(1) + Part(2) / Part(3);
        return double.IsFinite(value);
    }

    /// <summary>Reads a typed non-negative number with a decimal comma or point.</summary>
    public static bool TryParseNumber(string text, out double value) =>
        double.TryParse(text.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value) &&
        double.IsFinite(value);
}
