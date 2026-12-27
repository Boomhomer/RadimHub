using System.Globalization;
using System.Text;

namespace RadimHub.Modules.Cookbook.Data;

/// <summary>Search over the recipe list: every word must occur in the title, description, status or a tag; case and accents are ignored.</summary>
public static class RecipeSearch
{
    public static bool Matches(RecipeSummary recipe, string query)
    {
        return Matches(recipe.Tags.Prepend(CookbookCatalog.StatusLabel(recipe.Status)).Prepend(recipe.Description).Prepend(recipe.Title), query);
    }

    /// <summary>A food item is searched by its name and its other names.</summary>
    public static bool Matches(FoodItem food, string query) => Matches(food.Aliases.Prepend(food.Name), query);

    /// <summary>The item called exactly like the ingredient, or null.</summary>
    public static FoodItem? Find(IEnumerable<FoodItem> foods, string name)
    {
        string wanted = Fold(name.Trim());
        return wanted.Length == 0 ? null : foods.FirstOrDefault(food => food.Aliases.Prepend(food.Name).Any(item => Fold(item) == wanted));
    }

    /// <summary>
    /// All items, those that share the most words with the ingredient first and otherwise in their order. Only the beginning of
    /// a word is compared, so "hladké mouky" finds "Hladká mouka".
    /// </summary>
    public static IReadOnlyList<FoodItem> Nearest(IReadOnlyList<FoodItem> foods, string name)
    {
        string[] wanted = [.. Words(name).Where(word => word.Length > 2).Select(word => word[..Math.Min(4, word.Length)]).Distinct()];
        if (wanted.Length == 0) return foods;
        int Score(FoodItem food) => food.Aliases.Prepend(food.Name).Max(text =>
        {
            string[] words = Words(text);
            return wanted.Count(start => words.Any(word => word.StartsWith(start, StringComparison.Ordinal)));
        });
        return [.. foods.OrderByDescending(Score)];
    }

    private static string[] Words(string text) => Fold(text).Split([' ', ',', '(', ')', '-', '/'], StringSplitOptions.RemoveEmptyEntries);

    private static bool Matches(IEnumerable<string> texts, string query)
    {
        string[] words = Fold(query).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0) return true;
        string text = Fold(string.Join('\n', texts));
        return words.All(word => text.Contains(word, StringComparison.Ordinal));
    }

    internal static string Fold(string text) => string.Concat(text.Normalize(NormalizationForm.FormD)
        .Where(character => CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark)).ToLowerInvariant();
}
