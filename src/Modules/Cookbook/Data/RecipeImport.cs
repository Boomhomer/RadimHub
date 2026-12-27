using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace RadimHub.Modules.Cookbook.Data;

/// <summary>
/// Recipes read from a CSV file of the fixed template: one line for the recipe, then one line for every ingredient and step.
/// Reading changes nothing. An error means that no recipe of the file can be stored; a warning names what will be missing.
/// </summary>
internal sealed partial record RecipeImport(IReadOnlyList<Recipe> Recipes, IReadOnlyList<string> Errors, IReadOnlyList<string> Warnings)
{
    private const int MaxBytes = 5_000_000;
    internal static readonly string[] Columns =
        ["Recept", "Řádek", "Sekce", "Množství", "Jednotka", "Text", "Poznámka", "Surovina z databáze", "Porce", "Příprava min", "Vaření min", "Hotové jídlo g", "Stav", "Štítky", "Kolekce"];

    /// <summary>Reads the file; a file that cannot be read is an error in the result too.</summary>
    public static RecipeImport Load(string path, IReadOnlyList<FoodItem> foods, IReadOnlyList<RecipeCollection> collections)
    {
        try
        {
            var file = new FileInfo(path);
            if (file.Length > MaxBytes) return Failed("Soubor je větší než 5 MB, to není vzor pro recepty.");
            return Parse(Decode(File.ReadAllBytes(path)), foods, collections);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { return Failed("Soubor nejde přečíst. " + exception.Message); }
    }

    private static RecipeImport Failed(string error) => new([], [error], []);

    // Excel can store the template back in the Czech Windows encoding.
    private static string Decode(byte[] bytes)
    {
        try { return new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(bytes).TrimStart('\uFEFF'); }
        catch (DecoderFallbackException) { return CodePagesEncodingProvider.Instance.GetEncoding(1250)!.GetString(bytes); }
    }

    internal static RecipeImport Parse(string text, IReadOnlyList<FoodItem> foods, IReadOnlyList<RecipeCollection> collections)
    {
        if (Lines(text) is not { } lines) return Failed("V souboru chybí uzavírací uvozovky.");
        string[] header = lines.Count == 0 ? [] : [.. lines[0].Cells.Select(cell => RecipeSearch.Fold(cell.Trim()))];
        int[] places = [.. Columns.Select(column => Array.IndexOf(header, RecipeSearch.Fold(column)))];
        string[] missing = [.. Columns.Where((_, i) => places[i] < 0)];
        if (missing.Length > 0) return Failed("Soubor neodpovídá vzoru, chybí sloupce: " + string.Join(", ", missing) + ".");

        var recipes = new List<Recipe>();
        var errors = new List<string>();
        var warnings = new List<string>();
        foreach ((int number, string[] cells) in lines.Skip(1))
        {
            string Cell(int column) => places[column] < cells.Length ? cells[places[column]].Trim() : "";
            if (cells.All(cell => cell.Trim().Length == 0)) continue;
            void Error(string message) => errors.Add($"Řádek {number}: {message}");
            string title = Cell(0), kind = RecipeSearch.Fold(Cell(1));
            if (kind == "recept")
            {
                if (title.Length == 0) Error("recept nemá název.");
                if (recipes.Any(recipe => RecipeSearch.Fold(recipe.Title) == RecipeSearch.Fold(title))) Error($"recept „{title}“ je v souboru dvakrát.");
                int Whole(int column, int minimum, int maximum)
                {
                    if (Cell(column).Length == 0) return 0;
                    if (int.TryParse(Cell(column), NumberStyles.None, CultureInfo.InvariantCulture, out int value) && value >= minimum && value <= maximum) return value;
                    Error($"{Columns[column]} musí být celé číslo od {minimum} do {maximum}.");
                    return 0;
                }
                double? weight = null;
                if (Cell(11).Length > 0)
                {
                    if (Portions.TryParseNumber(Cell(11), out double grams) && grams > 0) weight = grams;
                    else Error("hmotnost hotového jídla musí být číslo větší než nula.");
                }
                RecipeStatus status = RecipeStatus.WantToTry;
                if (Cell(12).Length > 0)
                {
                    RecipeStatus[] same = [.. Enum.GetValues<RecipeStatus>().Where(item => RecipeSearch.Fold(CookbookCatalog.StatusLabel(item)) == RecipeSearch.Fold(Cell(12)))];
                    if (same.Length == 0) Error($"neznámý stav „{Cell(12)}“, použijte Chci zkusit, Ověřeno nebo Oblíbené.");
                    else status = same[0];
                }
                var chosen = new List<long>();
                foreach (string name in Names(Cell(14)))
                    if (collections.FirstOrDefault(item => RecipeSearch.Fold(item.Name.Trim()) == RecipeSearch.Fold(name)) is { } collection) chosen.Add(collection.Id);
                    else warnings.Add($"{title}: kolekce „{name}“ v kuchařce není.");
                recipes.Add(new Recipe
                {
                    Title = title, Description = Cell(5), Notes = Cell(6), Servings = Whole(8, Portions.Minimum, Portions.Maximum), PrepMinutes = Whole(9, 0, 9999),
                    CookMinutes = Whole(10, 0, 9999), PreparedWeight = weight, Status = status, Tags = [.. Names(Cell(13))], CollectionIds = chosen
                });
                continue;
            }
            if (kind is not ("surovina" or "krok")) { Error($"neznámý druh řádku „{Cell(1)}“, použijte recept, surovina nebo krok."); continue; }
            if (recipes.Count == 0 || title.Length > 0 && RecipeSearch.Fold(title) != RecipeSearch.Fold(recipes[^1].Title))
            {
                Error("chybí nad ním řádek receptu, ke kterému patří.");
                continue;
            }
            if (kind == "krok")
            {
                if (Cell(5).Length == 0) Error("krok nemá text.");
                recipes[^1].Steps.Add(new RecipeStep { Section = Cell(2), Text = Cell(5), Tip = Cell(6) });
            }
            else
            {
                string quantity = Cell(3), wanted = Cell(7), name = Cell(5).Length > 0 ? Cell(5) : wanted;
                if (name.Length == 0) Error("surovina nemá název.");
                if (ExcelDate().IsMatch(quantity)) Error($"množství „{quantity}“ je datum. Excel takto mění zlomky, napište třeba 0,5.");
                bool counted = Portions.TryParseQuantity(quantity, out double amount);
                FoodItem? food = RecipeSearch.Find(foods, wanted.Length > 0 ? wanted : name);
                if (food is null && wanted.Length > 0) warnings.Add($"{recipes[^1].Title}: surovina „{wanted}“ v databázi není, její hodnoty se nezapočítají.");
                recipes[^1].Ingredients.Add(new Ingredient
                {
                    Section = Cell(2), Quantity = counted ? amount : null, QuantityText = counted ? "" : quantity, Unit = Cell(4), Name = name, Note = Cell(6),
                    Source = food is null ? NutritionSource.None : NutritionSource.Food, FoodId = food?.Id
                });
            }
        }
        if (recipes.Count == 0 && errors.Count == 0) errors.Add("V souboru není žádný recept.");
        return new(recipes, errors, warnings);
    }

    private static IEnumerable<string> Names(string text) => text.Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    /// <summary>Lines of the CSV with their numbers in the file, or null when a quoted cell never ends.</summary>
    private static List<(int Number, string[] Cells)>? Lines(string text)
    {
        // Czech Excel separates by a semicolon, other programs by a comma or a tab.
        string first = text.Split('\n', 2)[0];
        char separator = new[] { ';', ',', '\t' }.MaxBy(sign => first.Count(character => character == sign));
        var lines = new List<(int, string[])>();
        var cells = new List<string>();
        var cell = new StringBuilder();
        bool quoted = false;
        int number = 1, start = 1;
        for (int i = 0; i <= text.Length; i++)
        {
            char character = i < text.Length ? text[i] : '\n';
            if (quoted)
            {
                if (i == text.Length) return null;
                if (character == '\n') number++;
                if (character != '"') cell.Append(character);
                else if (i + 1 < text.Length && text[i + 1] == '"') { cell.Append('"'); i++; }
                else quoted = false;
            }
            else if (character == '"' && cell.ToString().Trim().Length == 0) { cell.Clear(); quoted = true; }
            else if (character == separator || character == '\n')
            {
                cells.Add(cell.ToString());
                cell.Clear();
                if (character == separator) continue;
                lines.Add((start, [.. cells]));
                cells.Clear();
                start = ++number;
            }
            else if (character != '\r') cell.Append(character);
        }
        return lines;
    }

    // "1/2" becomes "01.II", "1. 2." or "01.02.2026" in Czech Excel.
    [GeneratedRegex(@"^[0-9]{1,2}\. ?(\p{L}+|[0-9]{1,2}\.( ?[0-9]{2,4})?)$")]
    private static partial Regex ExcelDate();
}
