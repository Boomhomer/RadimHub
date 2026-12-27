namespace RadimHub.Modules.Cookbook.Data;

internal enum MeasureKind { Grams, Milliliters, Pieces }

/// <param name="Size">How many grams, milliliters or pieces one unit has.</param>
/// <param name="Metric">Written in decimals, unlike cups and spoons.</param>
internal sealed record Measure(MeasureKind Kind, double Size, bool Metric = false);

/// <summary>The units a quantity can be counted from. Cups and spoons are American: 240, 15 and 5 ml.</summary>
internal static class Measures
{
    private const double Cup = 240;
    private static readonly Dictionary<string, Measure> Units = Read(
        (new(MeasureKind.Grams, 1, true), "g gram gramy gramu"), (new(MeasureKind.Grams, 10, true), "dkg deka"),
        (new(MeasureKind.Grams, 1000, true), "kg kilogram kilogramy kilogramu kilo kila"),
        (new(MeasureKind.Milliliters, 1, true), "ml mililitr mililitry mililitru"), (new(MeasureKind.Milliliters, 10, true), "cl"),
        (new(MeasureKind.Milliliters, 100, true), "dl decilitr decilitry decilitru"), (new(MeasureKind.Milliliters, 1000, true), "l litr litry litru"),
        (new(MeasureKind.Milliliters, Cup), "hrnek hrnku hrnky hrnicek hrnicku hrnicky salek salku salky cup cups"),
        (new(MeasureKind.Milliliters, 15), "lzice lzic lzici lzicemi pl tbsp tablespoon tablespoons"),
        (new(MeasureKind.Milliliters, 5), "lzicka lzicky lzicek lzicku cl_ kl tsp teaspoon teaspoons"),
        (new(MeasureKind.Grams, 28.35), "oz ounce ounces"), (new(MeasureKind.Grams, 453.6), "lb lbs pound pounds"),
        (new(MeasureKind.Pieces, 1), "ks kus kusy kusu strouzek strouzky strouzku krajic krajice krajicu"));

    private static Dictionary<string, Measure> Read(params (Measure Measure, string Names)[] units) =>
        units.SelectMany(unit => unit.Names.Split(' '), (unit, name) => (name, unit.Measure)).ToDictionary();

    /// <summary>The unit in any case and form, or null. A quantity without a unit means pieces.</summary>
    public static Measure? Find(string unit)
    {
        string text = unit.Trim().TrimEnd('.').ToLowerInvariant();
        if (text.Length == 0) return Units["ks"];
        // Without accents a teaspoon (čl) would be a centilitre (cl).
        if (text == "čl") text = "cl_";
        text = RecipeSearch.Fold(text);
        foreach (string kind in new[] { "polevkova ", "polevkove ", "polevkovych ", "cajova ", "cajove ", "cajovych ", "kavova ", "kavove ", "kavovych " })
            if (text.StartsWith(kind, StringComparison.Ordinal)) text = text[kind.Length..].TrimStart();
        return Units.GetValueOrDefault(text);
    }

    public static bool IsMetric(string unit) => Find(unit) is { Metric: true };

    /// <summary>Grams in one milliliter or piece of a food, or null when its weight is not known.</summary>
    public static double? Grams(MeasureKind kind, FoodWeights weights) => kind switch
    {
        MeasureKind.Grams => 1,
        MeasureKind.Milliliters => weights.Cup / Cup,
        _ => weights.Piece
    };
}
