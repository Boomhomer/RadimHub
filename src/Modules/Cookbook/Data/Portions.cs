using System.Globalization;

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
        ingredient.Quantity is { } quantity ? FormatNumber(quantity * Factor) : ingredient.QuantityText;

    /// <summary>A whole number, or at most two decimals without trailing zeros.</summary>
    public static string FormatNumber(double value) =>
        double.IsFinite(value) ? Math.Round(value, 2, MidpointRounding.AwayFromZero).ToString("0.##", Czech) : "";

    /// <summary>The number as it was typed, without rounding, for an edit box.</summary>
    public static string EditNumber(double? value) => value?.ToString("0.##########", Czech) ?? "";

    /// <summary>Reads a typed non-negative number with a decimal comma or point.</summary>
    public static bool TryParseNumber(string text, out double value) =>
        double.TryParse(text.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value) &&
        double.IsFinite(value);
}
