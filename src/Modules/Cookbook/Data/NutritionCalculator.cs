namespace RadimHub.Modules.Cookbook.Data;

/// <param name="Reason">Why the ingredient is not counted, or null when it is.</param>
public sealed record IngredientNutrition(Ingredient Ingredient, NutritionValues Values, string? Reason)
{
    public bool Included => Reason is null;
}

/// <param name="PerServing">Null when the recipe has no servings or nothing was counted.</param>
/// <param name="Per100Grams">Null when the recipe has no prepared weight or nothing was counted.</param>
public sealed record RecipeNutrition(NutritionValues Total, NutritionValues? PerServing, NutritionValues? Per100Grams,
    IReadOnlyList<IngredientNutrition> Ingredients)
{
    public int IncludedCount => Ingredients.Count(item => item.Included);
    public bool Complete => Ingredients.Count > 0 && IncludedCount == Ingredients.Count;
    public IReadOnlyList<string> MissingNames => [.. Ingredients.Where(item => !item.Included).Select(item => item.Ingredient.DisplayName)];
}

/// <summary>
/// Nutrition of a recipe from its ingredients. An ingredient whose values cannot be computed is left out and named, never
/// guessed, so the coverage shows how far the totals can be trusted.
/// </summary>
public static class NutritionCalculator
{
    public static RecipeNutrition Calculate(Recipe recipe, IReadOnlyDictionary<long, FoodItem> foods)
    {
        IngredientNutrition[] items = [.. recipe.Ingredients.Select(ingredient => Of(ingredient, foods))];
        NutritionValues total = items.Aggregate(NutritionValues.Empty, (sum, item) => sum.Add(item.Values));
        bool any = items.Any(item => item.Included);
        return new(total,
            any && recipe.Servings > 0 ? total.Scale(1.0 / recipe.Servings) : null,
            any && recipe.PreparedWeight is > 0 ? total.Scale(100 / recipe.PreparedWeight.Value) : null,
            items);
    }

    /// <summary>One ingredient of the calculation.</summary>
    public static IngredientNutrition Of(Ingredient ingredient, IReadOnlyDictionary<long, FoodItem> foods)
    {
        IngredientNutrition Missing(string reason) => new(ingredient, NutritionValues.Empty, reason);

        if (ingredient.Source == NutritionSource.None) return Missing("Nemá vybraný zdroj nutričních hodnot.");
        if (ingredient.Quantity is not { } quantity) return Missing("Nemá číselné množství.");

        NutritionBasis basis = ingredient.ManualBasis;
        NutritionValues values = ingredient.ManualValues;
        if (ingredient.Source == NutritionSource.Food)
        {
            if (ingredient.FoodId is not { } id || !foods.TryGetValue(id, out FoodItem? food)) return Missing("Propojená surovina už neexistuje.");
            (basis, values) = (food.Basis, food.Values);
        }
        if (basis == NutritionBasis.None || !values.HasAny) return Missing("Nutriční hodnoty nejsou vyplněné.");
        return Factor(basis, quantity, ingredient.Unit) is { } factor
            ? new(ingredient, values.Scale(factor), null)
            : Missing("Jednotka neodpovídá základu nutričních hodnot.");
    }

    /// <summary>How many times the basis fits the quantity; null for a unit that cannot be converted, for example a spoon.</summary>
    private static double? Factor(NutritionBasis basis, double quantity, string unit) => (basis, unit.Trim().ToLowerInvariant()) switch
    {
        (NutritionBasis.Per100Grams, "g" or "gram" or "gramy" or "gramů" or "gramu") => quantity / 100,
        (NutritionBasis.Per100Grams, "kg" or "kilogram" or "kilogramy" or "kilogramů" or "kilogramu") => quantity * 10,
        (NutritionBasis.Per100Milliliters, "ml" or "mililitr" or "mililitry" or "mililitrů" or "mililitru") => quantity / 100,
        (NutritionBasis.Per100Milliliters, "dl") => quantity,
        (NutritionBasis.Per100Milliliters, "l") => quantity * 10,
        // 200 g of an item with values per piece is not 200 pieces.
        (NutritionBasis.PerPiece, "" or "ks") => quantity,
        _ => null
    };
}
