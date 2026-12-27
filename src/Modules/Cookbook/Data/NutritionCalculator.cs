namespace RadimHub.Modules.Cookbook.Data;

/// <param name="Reason">Why the ingredient is not counted, or null when it is.</param>
/// <param name="Converted">What a quantity in cups, spoons or pieces was counted as, for example "125 g"; otherwise null.</param>
public sealed record IngredientNutrition(Ingredient Ingredient, NutritionValues Values, string? Reason, string? Converted = null)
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
        if (ingredient.Amount is not { } quantity) return Missing("Nemá číselné množství.");

        NutritionBasis basis = ingredient.ManualBasis;
        NutritionValues values = ingredient.ManualValues;
        FoodWeights weights = FoodWeights.Unknown;
        if (ingredient.Source == NutritionSource.Food)
        {
            if (ingredient.FoodId is not { } id || !foods.TryGetValue(id, out FoodItem? food)) return Missing("Propojená surovina už neexistuje.");
            (basis, values, weights) = (food.Basis, food.Values, food.Weights);
        }
        if (basis == NutritionBasis.None || !values.HasAny) return Missing("Nutriční hodnoty nejsou vyplněné.");
        if (Measures.Find(ingredient.Unit) is not { } unit) return Missing("Jednotka neodpovídá základu nutričních hodnot.");
        MeasureKind wanted = basis switch { NutritionBasis.Per100Grams => MeasureKind.Grams, NutritionBasis.Per100Milliliters => MeasureKind.Milliliters, _ => MeasureKind.Pieces };
        double amount = quantity * unit.Size;
        if (unit.Kind != wanted)
        {
            // Everything is converted through grams, so both units need their weight.
            double? from = Measures.Grams(unit.Kind, weights), to = Measures.Grams(wanted, weights);
            if (from is null || to is null)
                return Missing(ingredient.Source == NutritionSource.Manual ? "Jednotka neodpovídá základu nutričních hodnot."
                    : "Jednotku nejde převést, surovina nemá hmotnost " + ((from is null ? unit.Kind : wanted) == MeasureKind.Pieces ? "kusu." : "hrnku."));
            amount *= from.Value / to.Value;
        }
        string? converted = unit.Kind == wanted && (unit.Metric || wanted == MeasureKind.Pieces) ? null
            : Portions.FormatNumber(amount >= 10 ? Math.Round(amount) : Math.Round(amount, 1)) + wanted switch { MeasureKind.Grams => " g", MeasureKind.Milliliters => " ml", _ => " ks" };
        return new(ingredient, values.Scale(wanted == MeasureKind.Pieces ? amount : amount / 100), null, converted);
    }
}
