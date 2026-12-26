namespace RadimHub.Modules.Cookbook.Data;

/// <summary>Fixed choices. The keys are stored in cookbook.db; an unknown key is shown as the first choice.</summary>
public static class CookbookCatalog
{
    public sealed record Choice(string Key, string Label, string Icon);

    /// <summary>One category for every food icon of the shared catalogue; the icon is "food-" and the key.</summary>
    public static readonly IReadOnlyList<Choice> FoodCategories = [.. new (string Key, string Label)[]
    {
        ("meat", "Maso"), ("poultry", "Drůbež"), ("fish", "Ryby"), ("seafood", "Mořské plody"), ("egg", "Vejce"),
        ("dairy", "Mléčné výrobky"), ("cheese", "Sýry"),
        ("vegetable", "Zelenina"), ("potato", "Brambory"), ("mushroom", "Houby"), ("fruit", "Ovoce"), ("legume", "Luštěniny"),
        ("nut", "Ořechy a semínka"),
        ("bread", "Pečivo"), ("grain", "Obiloviny"), ("rice", "Rýže"), ("pasta", "Těstoviny"),
        ("oil", "Oleje a tuky"), ("spice", "Koření"), ("herb", "Bylinky"), ("sauce", "Omáčky"), ("baking", "Pečení"),
        ("sweet", "Sladkosti"),
        ("jar", "Konzervy a zavařeniny"), ("frozen", "Mražené"), ("drink", "Nápoje"), ("coffee", "Káva a čaj"), ("alcohol", "Alkohol")
    }.Select(item => new Choice(item.Key, item.Label, "food-" + item.Key))];

    public static readonly IReadOnlyList<Choice> CollectionIcons =
    [
        new("folder", "Složka", "org-folder"), new("star", "Hvězda", "prio-star"), new("rice", "Rýže", "food-rice"),
        new("airfryer", "Airfryer", "food-airfryer"), new("slowcooker", "Pomalý hrnec", "food-pot"), new("soup", "Polévka", "food-pot"),
        new("healthy", "Zdravé", "food-herb"), new("weight_loss", "Hubnutí", "food-scale"), new("protein", "Protein", "food-meat"),
        new("dessert", "Dezert", "food-sweet"), new("breakfast", "Snídaně", "food-coffee"), new("dinner", "Večeře", "food-servings")
    ];

    public static readonly IReadOnlyList<(string Key, string Label)> CollectionColors =
    [
        ("green", "Zelená"), ("orange", "Oranžová"), ("brown", "Hnědá"), ("teal", "Tyrkysová"), ("blue", "Modrá"),
        ("purple", "Fialová"), ("red", "Červená"), ("yellow", "Žlutá"), ("gray", "Šedá")
    ];

    /// <summary>Collections of a new cookbook, written once together with the database, so a deleted one never returns.</summary>
    internal static readonly IReadOnlyList<(string Name, string Icon, string Color)> DefaultCollections =
    [
        ("Rýžovar", "rice", "green"), ("Airfryer", "airfryer", "orange"), ("Slowcooker", "slowcooker", "brown"),
        ("Zdravé vaření", "healthy", "teal"), ("Hubnutí", "weight_loss", "blue"), ("Protein overload", "protein", "purple")
    ];

    public static string StatusLabel(RecipeStatus status) => status switch
    {
        RecipeStatus.Verified => "Ověřeno",
        RecipeStatus.Favorite => "Oblíbené",
        _ => "Chci zkusit"
    };
}
