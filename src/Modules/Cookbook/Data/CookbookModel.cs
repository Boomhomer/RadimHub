namespace RadimHub.Modules.Cookbook.Data;

// The numeric values of these enums are stored in cookbook.db: never renumber them, only append.
public enum RecipeStatus { WantToTry = 0, Verified = 1, Favorite = 2 }
public enum NutritionSource { None = 0, Food = 1, Manual = 2 }
public enum NutritionBasis { None = 0, Per100Grams = 1, Per100Milliliters = 2, PerPiece = 3 }

/// <summary>Eight nutrition values; null means unknown, which is not the same as zero.</summary>
public sealed record NutritionValues(double? Calories = null, double? Protein = null, double? Carbs = null, double? Sugars = null,
    double? Fat = null, double? SaturatedFat = null, double? Fiber = null, double? Salt = null)
{
    public static readonly NutritionValues Empty = new();

    public bool HasAny => this != Empty;

    public NutritionValues Scale(double factor) => new(Calories * factor, Protein * factor, Carbs * factor, Sugars * factor,
        Fat * factor, SaturatedFat * factor, Fiber * factor, Salt * factor);

    public NutritionValues Add(NutritionValues other) => new(Sum(Calories, other.Calories), Sum(Protein, other.Protein),
        Sum(Carbs, other.Carbs), Sum(Sugars, other.Sugars), Sum(Fat, other.Fat), Sum(SaturatedFat, other.SaturatedFat),
        Sum(Fiber, other.Fiber), Sum(Salt, other.Salt));

    private static double? Sum(double? first, double? second) =>
        first is null && second is null ? null : (first ?? 0) + (second ?? 0);

    internal double?[] ToArray() => [Calories, Protein, Carbs, Sugars, Fat, SaturatedFat, Fiber, Salt];
}

/// <summary>
/// One line of the ingredient list: a quantity (a number or words such as "podle chuti"), unit, name and note. A line written
/// as free text has only the name.
/// </summary>
public sealed class Ingredient
{
    /// <summary>The heading above the line, empty outside sections. Neighbouring lines with the same heading form a section.</summary>
    public string Section { get; set; } = "";
    public double? Quantity { get; set; }
    /// <summary>A quantity that is not a number; used only without <see cref="Quantity"/>.</summary>
    public string QuantityText { get; set; } = "";
    /// <summary>The quantity to count with; a fraction in words, as version 0.1.0 stored it, is a number too.</summary>
    public double? Amount => Quantity ?? (Portions.TryParseQuantity(QuantityText, out double amount) ? amount : null);
    public string Unit { get; set; } = "";
    public string Name { get; set; } = "";
    public string Note { get; set; } = "";
    public NutritionSource Source { get; set; }
    /// <summary>The linked food item for <see cref="NutritionSource.Food"/>; null after the item was deleted.</summary>
    public long? FoodId { get; set; }
    /// <summary>Own values for <see cref="NutritionSource.Manual"/>.</summary>
    public NutritionBasis ManualBasis { get; set; }
    public NutritionValues ManualValues { get; set; } = NutritionValues.Empty;

    /// <summary>What to call the ingredient in a message.</summary>
    public string DisplayName => Name.Length > 0 ? Name : Portions.Unscaled.Format(this);
}

public sealed class RecipeStep
{
    public string Section { get; set; } = "";
    public string Text { get; set; } = "";
    public string Tip { get; set; } = "";
}

/// <summary>A stored photo. The image bytes are read separately; <see cref="NewImage"/> carries them only until the first save.</summary>
public sealed class RecipePhoto
{
    public long Id { get; set; }
    public bool Primary { get; set; }
    public PhotoImage? NewImage { get; set; }
}

/// <summary>An already reduced photo and its small preview, both encoded images.</summary>
public sealed record PhotoImage(byte[] Image, byte[] Thumbnail);

public sealed class Recipe
{
    /// <summary>Zero until the first save.</summary>
    public long Id { get; set; }
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    /// <summary>1 to 99, or 0 when not stated.</summary>
    public int Servings { get; set; }
    public int PrepMinutes { get; set; }
    public int CookMinutes { get; set; }
    /// <summary>Weight of the finished meal in grams, for the values per 100 g.</summary>
    public double? PreparedWeight { get; set; }
    public RecipeStatus Status { get; set; }
    public string Notes { get; set; } = "";
    public DateTimeOffset Created { get; set; }
    public DateTimeOffset Modified { get; set; }
    public List<string> Tags { get; set; } = [];
    public List<Ingredient> Ingredients { get; set; } = [];
    public List<RecipeStep> Steps { get; set; } = [];
    public List<long> CollectionIds { get; set; } = [];
    public List<RecipePhoto> Photos { get; set; } = [];
}

/// <summary>What the recipe list, the search and the filters need, without the content.</summary>
public sealed record RecipeSummary(long Id, string Title, string Description, int Servings, int PrepMinutes, int CookMinutes,
    RecipeStatus Status, DateTimeOffset Modified, IReadOnlyList<string> Tags, IReadOnlyList<long> CollectionIds, long? PhotoId)
{
    public int TotalMinutes => PrepMinutes + CookMinutes;
}

public sealed class RecipeCollection
{
    public long Id { get; set; }
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    /// <summary>One of <see cref="CookbookCatalog.CollectionIcons"/>.</summary>
    public string Icon { get; set; } = "folder";
    /// <summary>One of <see cref="CookbookCatalog.CollectionColors"/>.</summary>
    public string Color { get; set; } = "green";
}

/// <summary>Grams in a US cup and in one piece, for a quantity in another unit than the nutrition values; null when unknown.</summary>
public sealed record FoodWeights(double? Cup = null, double? Piece = null)
{
    public static readonly FoodWeights Unknown = new();
}

public sealed class FoodItem
{
    public long Id { get; set; }
    public string Name { get; set; } = "";
    public List<string> Aliases { get; set; } = [];
    /// <summary>One of <see cref="CookbookCatalog.FoodCategories"/>, or empty.</summary>
    public string Category { get; set; } = "";
    public NutritionBasis Basis { get; set; }
    public NutritionValues Values { get; set; } = NutritionValues.Empty;
    public FoodWeights Weights { get; set; } = FoodWeights.Unknown;
    public string Note { get; set; } = "";
    /// <summary>Not offered for new ingredients; recipes that use the item keep its values.</summary>
    public bool Archived { get; set; }
}
