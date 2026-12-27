using System.Globalization;
using System.Text.RegularExpressions;

namespace RadimHub.Modules.Cookbook.Data;

/// <param name="Number">Identifies the food in every version of the list, also after a new name.</param>
internal sealed record StarterFood(int Number, FoodItem Food);

/// <summary>
/// The foods every cookbook gets, with the version of the list. The sources, their licences and the rules for changing the list
/// are in the header of starter-foods.tsv.
/// </summary>
internal sealed partial record StarterFoods(int Version, IReadOnlyList<StarterFood> Items)
{
    public static StarterFoods Read()
    {
        using Stream stream = typeof(StarterFoods).Assembly.GetManifestResourceStream("RadimHub.Cookbook.StarterFoods")!;
        using var reader = new StreamReader(stream);
        int version = 0;
        var foods = new List<StarterFood>();
        while (reader.ReadLine() is { } line)
        {
            // One line for each version, so the header is also the history of the list.
            if (VersionLine().Match(line) is { Success: true } match) version = Math.Max(version, int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture));
            if (line.Length == 0 || line[0] == '#') continue;
            string[] parts = line.Split('\t');
            double? Value(int index) => parts[index].Length == 0 ? null : double.Parse(parts[index], CultureInfo.InvariantCulture);
            string note = parts.Length > 16 ? parts[16] + " " : "";
            foods.Add(new(int.Parse(parts[0], CultureInfo.InvariantCulture), new FoodItem
            {
                Name = parts[1], Category = parts[2], Basis = (NutritionBasis)int.Parse(parts[3], CultureInfo.InvariantCulture),
                Values = new(Value(4), Value(5), Value(6), Value(7), Value(8), Value(9), Value(10), Value(11)),
                Weights = new(Value(12), Value(13)),
                Aliases = [.. parts[14].Split("; ", StringSplitOptions.RemoveEmptyEntries)], Note = $"{note}Průměrné hodnoty, zdroj: {parts[15]}."
            }));
        }
        return new(version, foods);
    }

    [GeneratedRegex("^# version ([0-9]+), ")]
    private static partial Regex VersionLine();
}
