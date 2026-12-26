using System.Globalization;
using System.Text;

namespace RadimHub.Modules.Cookbook.Data;

/// <summary>Search over the recipe list: every word must occur in the title, description, status or a tag; case and accents are ignored.</summary>
public static class RecipeSearch
{
    public static bool Matches(RecipeSummary recipe, string query)
    {
        string[] words = Fold(query).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0) return true;
        string text = Fold(string.Join('\n', recipe.Tags.Prepend(CookbookCatalog.StatusLabel(recipe.Status)).Prepend(recipe.Description).Prepend(recipe.Title)));
        return words.All(word => text.Contains(word, StringComparison.Ordinal));
    }

    internal static string Fold(string text) => string.Concat(text.Normalize(NormalizationForm.FormD)
        .Where(character => CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark)).ToLowerInvariant();
}
