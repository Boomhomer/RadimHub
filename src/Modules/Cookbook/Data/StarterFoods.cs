using System.Globalization;

namespace RadimHub.Modules.Cookbook.Data;

/// <summary>The foods every cookbook gets once. The sources and their licences are in the header of starter-foods.tsv.</summary>
internal static class StarterFoods
{
    /// <summary>Stored in the database after the foods were added, so deleted ones never return.</summary>
    public const int Version = 1;

    public static IReadOnlyList<FoodItem> Read()
    {
        using Stream stream = typeof(StarterFoods).Assembly.GetManifestResourceStream("RadimHub.Cookbook.StarterFoods")!;
        using var reader = new StreamReader(stream);
        var foods = new List<FoodItem>();
        while (reader.ReadLine() is { } line)
        {
            if (line.Length == 0 || line[0] == '#') continue;
            string[] parts = line.Split('\t');
            double? Value(int index) => parts[index].Length == 0 ? null : double.Parse(parts[index], CultureInfo.InvariantCulture);
            string note = parts.Length > 13 ? parts[13] + " " : "";
            foods.Add(new FoodItem
            {
                Name = parts[0], Category = parts[1], Basis = (NutritionBasis)int.Parse(parts[2], CultureInfo.InvariantCulture),
                Values = new(Value(3), Value(4), Value(5), Value(6), Value(7), Value(8), Value(9), Value(10)),
                Aliases = [.. parts[11].Split("; ", StringSplitOptions.RemoveEmptyEntries)], Note = $"{note}Průměrné hodnoty, zdroj: {parts[12]}."
            });
        }
        return foods;
    }
}
