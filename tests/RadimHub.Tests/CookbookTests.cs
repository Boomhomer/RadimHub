using System.Text;
using Microsoft.Data.Sqlite;
using RadimHub.Modules.Cookbook.Data;

/// <summary>
/// CB-A: Cookbook store and calculations. Every test works in its own temporary directory with made-up recipes; no test
/// reads or writes the personal profile.
/// </summary>
internal static partial class CookbookTests
{
    internal static void Register(Action<string, Action> run, string? screenshots)
    {
        run("CB-A: portions – control examples of the original app, text quantities stay, rounding", PortionExamples);
        run("CB-A: nutrition – control examples of the original app, totals, per serving, per 100 g and coverage", NutritionExamples);
        run("CB-A: nutrition – values per piece count only without a unit or with ks", NutritionPieces);
        run("CB-A: nutrition – cups, spoons, fractions and pieces convert through the weight of the food", KitchenMeasures);
        run("CB-A: store – a new cookbook has six collections and a deleted one never returns", DefaultCollections);
        run("CB-A: store – a whole recipe survives a restart, an edit replaces it, delete removes everything", RecipeRoundTrip);
        run("CB-A: store – photos: one primary, order, replacement and removal", Photos);
        run("CB-A: store – collections and food items: edit, order, archive, delete keeps recipes", CollectionsAndFoods);
        run("CB-A: store – damaged, foreign and newer files block the store and stay unchanged", BlockedFiles);
        run("CB-A: store – version 1 is upgraded once and its backups stay readable", UpgradeFromVersion1);
        run("CB-A: store – a failed write or a running restore changes nothing, the next write succeeds", FailedWrites);
        run("CB-A: store – an interrupted write is rolled back on the next start", InterruptedWrite);
        run("CB-A: 20 recipes, 40 food items and 10 photos – list, search and one file on disk", SampleCookbook);
        run("CB 0.2: starter foods – complete, consistent and unambiguous", StarterFoodData);
        run("CB 0.2: starter foods – added once, own foods stay, deleted ones never return", StarterFoodSeeding);
        run("CB 0.2: starter foods – a new version adds and updates, changed and deleted foods stay", StarterFoodUpdate);
        run("CB 0.2: food items nearest to the ingredient come first", NearestFoods);
        BackupLab.RegisterCookbook(run);
        RegisterWindow(run, screenshots);
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static void Same<T>(T expected, T actual, string what) =>
        Check(EqualityComparer<T>.Default.Equals(expected, actual), $"{what}: expected '{expected}', got '{actual}'");

    private sealed class Folder : IDisposable
    {
        internal string Root { get; } = Directory.CreateTempSubdirectory("cookbook-test-").FullName;
        internal CookbookStore Open(Func<IDisposable>? enterWriter = null)
        {
            var store = new CookbookStore(Root, enterWriter);
            Check(store.Open(out string? error), "The cookbook did not open: " + error);
            return store;
        }
        public void Dispose() => Directory.Delete(Root, true);
    }

    private static void Ok(bool saved, string? error) => Check(saved && error is null, "The write failed: " + error);

    // ---- Calculations ----------------------------------------------------------------------------------------------

    private static Ingredient Line(double? quantity, string unit, string name, string note = "") =>
        new() { Quantity = quantity, Unit = unit, Name = name, Note = note };

    private static void PortionExamples()
    {
        Same("125 g mouky", new Portions(4, 2).Format(Line(250, "g", "mouky")), "half");
        Same("300 g mouky", new Portions(4, 6).Format(Line(200, "g", "mouky")), "one and a half");
        Same("125 g hladké mouky, prosáté", new Portions(4, 2).Format(Line(250, "g", "hladké mouky", "prosáté")), "note");
        Same("sůl podle chuti", new Portions(4, 2).Format(new Ingredient { Name = "sůl podle chuti" }), "free text");
        Same("1/4 lžičky soli", new Portions(4, 2).Format(new Ingredient { QuantityText = "1/2", Unit = "lžičky", Name = "soli" }), "text quantity");
        Same("250 g mouky", new Portions(0, 2).Format(Line(250, "g", "mouky")), "recipe without servings");
        Same("250 g mouky", Portions.Unscaled.Format(Line(250, "g", "mouky")), "unscaled");
        Same("prosáté", Portions.Unscaled.Format(Line(null, "", "", "prosáté")), "note only");
        foreach ((double value, string text) in new[] { (1.5, "1,5"), (0.333333, "0,33"), (250.0, "250"), (0.005, "0,01"), (1234567.0, "1234567"), (0.0, "0") })
            Same(text, Portions.FormatNumber(value), "number");
        Check(Portions.TryParseNumber(" 1,5 ", out double number) && number == 1.5, "decimal comma");
        Check(Portions.TryParseNumber("0.25", out number) && number == 0.25, "decimal point");
        foreach (string text in new[] { "", "podle chuti", "1/2", "-1", "1e5", "1 000" })
            Check(!Portions.TryParseNumber(text, out _), "Not a number, but accepted: " + text);
    }

    private static RecipeNutrition Nutrition(IEnumerable<Ingredient> ingredients, int servings = 2, double? weight = null, params FoodItem[] foods) =>
        NutritionCalculator.Calculate(new Recipe { Title = "Test", Servings = servings, PreparedWeight = weight, Ingredients = [.. ingredients] },
            foods.ToDictionary(food => food.Id));

    private static Ingredient Linked(double? quantity, string unit, long food) =>
        new() { Quantity = quantity, Unit = unit, Name = "kuřecí prsa", Source = NutritionSource.Food, FoodId = food };

    private static FoodItem Food(long id, NutritionBasis basis, double? calories = null, double? protein = null, double? carbs = null) =>
        new() { Id = id, Name = "Surovina " + id, Basis = basis, Values = new(calories, protein, carbs) };

    private static void NutritionExamples()
    {
        RecipeNutrition result = Nutrition([Linked(250, "g", 1)], foods: Food(1, NutritionBasis.Per100Grams, 110, 23));
        Same(275, result.Total.Calories, "250 g calories");
        Same(57.5, result.Total.Protein, "250 g protein");
        Same(null, result.Total.Fat, "unknown value stays unknown");
        Same(3600, Nutrition([Linked(1, "kg", 1)], foods: Food(1, NutritionBasis.Per100Grams, 360)).Total.Calories, "1 kg");
        FoodItem milk = Food(1, NutritionBasis.Per100Milliliters, 47);
        Same(117.5, Nutrition([Linked(250, "ml", 1)], foods: milk).Total.Calories, "250 ml");
        Same(47, Nutrition([Linked(1, "dl", 1)], foods: milk).Total.Calories, "1 dl");
        Same(470, Nutrition([Linked(1, " L ", 1)], foods: milk).Total.Calories, "1 l");

        var manual = Line(200, "g", "tvaroh");
        (manual.Source, manual.ManualBasis, manual.ManualValues) = (NutritionSource.Manual, NutritionBasis.Per100Grams, new(50, Carbs: 10));
        Same(new NutritionValues(100, Carbs: 20), Nutrition([manual]).Total, "manual values");

        result = Nutrition([Linked(250, "g", 1), Linked(100, "g", 2)], 4, 500,
            Food(1, NutritionBasis.Per100Grams, 100, 20), Food(2, NutritionBasis.Per100Grams, 300, carbs: 70));
        Same(550, result.Total.Calories, "total");
        Same(137.5, result.PerServing?.Calories, "per serving");
        Same(110, result.Per100Grams?.Calories, "per 100 g");
        Check(result.Complete, "complete coverage");

        // Everything that cannot be computed is left out, named and explained.
        Ingredient[] missing = [Line(1, "g", "bez zdroje"), new() { Name = "sůl podle chuti" }, Linked(null, "g", 1), Linked(1, "g", 9),
            Linked(2, "lžíce", 1), Linked(1, "ml", 1), Linked(1, "g", 2), Linked(1, "g", 3)];
        result = Nutrition([.. missing, Linked(100, "g", 1)], 0, null, Food(1, NutritionBasis.Per100Grams, 900), Food(2, NutritionBasis.None, 1), Food(3, NutritionBasis.Per100Grams));
        Same(1, result.IncludedCount, "coverage");
        Same(9, result.Ingredients.Count, "all ingredients");
        Same("bez zdroje, sůl podle chuti", string.Join(", ", result.MissingNames.Take(2)), "names");
        Check(result.Ingredients.Take(8).All(item => item.Reason is { Length: > 0 }), "missing reason");
        Same(900, result.Total.Calories, "only the known ingredient");
        Check(result.PerServing is null && result.Per100Grams is null && !result.Complete, "no servings and no weight");
        Check(Nutrition([Line(1, "g", "x")], weight: 100) is { PerServing: null, Per100Grams: null }, "nothing counted");
    }

    private static void NutritionPieces()
    {
        FoodItem egg = Food(1, NutritionBasis.PerPiece, 75, 6);
        Same(new NutritionValues(150, 12), Nutrition([Linked(2, "ks", 1)], foods: egg).Total, "2 ks");
        Same(150, Nutrition([Linked(2, "", 1)], foods: egg).Total.Calories, "2");
        Same(0, Nutrition([Linked(200, "g", 1)], foods: egg).IncludedCount, "200 g is not 200 pieces");
    }

    private static void KitchenMeasures()
    {
        FoodItem flour = Food(1, NutritionBasis.Per100Grams, 400), milk = Food(1, NutritionBasis.Per100Milliliters, 50), egg = Food(1, NutritionBasis.PerPiece, 70);
        (flour.Weights, egg.Weights) = (new(120, 60), new(null, 50));
        void Counts(double calories, string? converted, double quantity, string unit, FoodItem food)
        {
            IngredientNutrition result = Nutrition([Linked(quantity, unit, 1)], foods: food).Ingredients[0];
            Check(result.Included && Math.Abs(result.Values.Calories!.Value - calories) < 0.001, $"{quantity} {unit}: {result.Values.Calories} {result.Reason}");
            Same(converted, result.Converted, quantity + " " + unit);
        }
        foreach (string cup in new[] { "hrnek", "Hrnky", "hrnků", "hrníčku", "šálek", "cups" }) Counts(960, "240 g", 2, cup, flour);
        foreach (string spoon in new[] { "lžíce", "lžic", "polévková lžíce", "PL", "tbsp." }) Counts(30, "7,5 g", 1, spoon, flour);
        foreach (string spoon in new[] { "lžička", "lžiček", "čajové lžičky", "čl", "tsp" }) Counts(20, "5 g", 2, spoon, flour);
        Counts(240, "60 g", 1, "", flour);
        Counts(240, "60 g", 1, "stroužek", flour);
        Counts(400, null, 10, "dkg", flour);
        Counts(400, "100 g", 200, "ml", flour);
        Counts(1814.4, "454 g", 1, "lb", flour);
        Counts(120, "240 ml", 1, "hrnek", milk);
        Counts(5, null, 1, "cl", milk);
        Counts(140, "2 ks", 100, "g", egg);
        Counts(140, null, 2, "ks", egg);
        string? Reason(string unit, FoodItem food) => Nutrition([Linked(1, unit, 1)], foods: food).Ingredients[0].Reason;
        Check(Reason("lžíce", egg)!.EndsWith("hrnku.", StringComparison.Ordinal) && Reason("ks", milk)!.EndsWith("kusu.", StringComparison.Ordinal) &&
            Reason("g", milk)!.EndsWith("hrnku.", StringComparison.Ordinal) && Reason("hrst", flour) is { Length: > 0 }, "an unknown weight was guessed");

        foreach ((string text, double value) in new[] { ("1/2", 0.5), ("1 1/2", 1.5), ("1½", 1.5), ("¼", 0.25), (" 3 / 4 ", 0.75), ("2,5", 2.5) })
            Check(Portions.TryParseQuantity(text, out double read) && read == value, "not read: " + text);
        foreach (string text in new[] { "", "1/0", "1-2", "11 /", "/2", "1/2 hrnku", "podle chuti" }) Check(!Portions.TryParseQuantity(text, out _), "read: " + text);
        Same("1 1/2 hrnku mouky", new Portions(2, 1).Format(Line(3, "hrnku", "mouky")), "half of three cups");
        Same("2/3 hrnku mouky", new Portions(1, 2).Format(Line(1.0 / 3, "hrnku", "mouky")), "two thirds");
        Same("0,5 l mléka", Portions.Unscaled.Format(Line(0.5, "l", "mléka")), "a metric unit keeps decimals");
        Same("1/3|0,33|0,5", string.Join('|', Portions.EditQuantity(1.0 / 3, "hrnku"), Portions.EditQuantity(0.33, "hrnku"), Portions.EditQuantity(0.5, "kg")), "edit box");
    }

    // ---- Store -----------------------------------------------------------------------------------------------------

    private static void DefaultCollections()
    {
        using var folder = new Folder();
        CookbookStore store = folder.Open();
        Same(0, store.Recipes().Count, "recipes");
        IReadOnlyList<RecipeCollection> collections = store.Collections();
        Same("Rýžovar, Airfryer, Slowcooker, Zdravé vaření, Hubnutí, Protein overload", string.Join(", ", collections.Select(item => item.Name)), "collections");
        Check(collections.All(item => CookbookCatalog.CollectionIcons.Any(icon => icon.Key == item.Icon) &&
            CookbookCatalog.CollectionColors.Any(color => color.Key == item.Color)), "unknown icon or colour");
        Ok(store.DeleteCollection(collections[1].Id, out string? error), error);
        foreach (RecipeCollection item in folder.Open().Collections()) store.DeleteCollection(item.Id, out _);
        Same(0, folder.Open().Collections().Count, "a deleted collection returned");

        Same(28, CookbookCatalog.FoodCategories.Count, "food categories");
        string[] icons = [.. CookbookCatalog.FoodCategories.Concat(CookbookCatalog.CollectionIcons).Select(item => item.Icon)];
        Check(icons.All(id => RadimHub.Controls.IconCatalog.Find(id) is not null), "an icon is missing in the catalogue");
    }

    private static Recipe SampleRecipe(long food = 0) => new()
    {
        Title = "  Kuře na paprice ", Description = "Příliš žluťoučký kůň", Servings = 4, PrepMinutes = 15, CookMinutes = 45, PreparedWeight = 1250.5,
        Status = RecipeStatus.Verified, Notes = "První řádek\r\nDruhý řádek", Tags = ["kuře", " omáčka ", "Kuře", ""],
        Ingredients =
        [
            new() { Section = "Maso", Quantity = 600, Unit = "g", Name = "kuřecí prsa", Note = "na kostky", Source = food == 0 ? NutritionSource.None : NutritionSource.Food, FoodId = food == 0 ? null : food },
            new() { Section = "Omáčka", QuantityText = "podle chuti", Name = "sůl" },
            new() { Section = "Omáčka", Name = "hrst čerstvých bylinek" },
            new() { Quantity = 2, Unit = "ks", Name = "vejce", Source = NutritionSource.Manual, ManualBasis = NutritionBasis.PerPiece, ManualValues = new(75, 6, 0, null, 5, 1.5, null, 0.2) }
        ],
        Steps = [new() { Section = "Maso", Text = "Maso osmahnout.", Tip = "Nepřeplnit pánev." }, new() { Text = "Podávat." }]
    };

    private static void RecipeRoundTrip()
    {
        using var folder = new Folder();
        CookbookStore store = folder.Open();
        var food = Food(0, NutritionBasis.Per100Grams, 110, 23);
        Ok(store.SaveFood(food, out string? error), error);
        long[] collections = [.. store.Collections().Take(2).Select(item => item.Id)];
        Recipe recipe = SampleRecipe(food.Id);
        recipe.CollectionIds = [.. collections, 999];
        Ok(store.SaveRecipe(recipe, out error), error);

        Recipe loaded = folder.Open().Recipe(recipe.Id)!;
        Same("Kuře na paprice", loaded.Title, "title");
        Same(recipe.Notes, loaded.Notes, "notes");
        Same((4, 15, 45, 1250.5, RecipeStatus.Verified), (loaded.Servings, loaded.PrepMinutes, loaded.CookMinutes, loaded.PreparedWeight!.Value, loaded.Status), "fields");
        Same("kuře|omáčka", string.Join('|', loaded.Tags), "tags");
        Check(loaded.CollectionIds.Order().SequenceEqual(collections), "collections");
        Same(System.Text.Json.JsonSerializer.Serialize(recipe.Ingredients), System.Text.Json.JsonSerializer.Serialize(loaded.Ingredients), "ingredients");
        Same(System.Text.Json.JsonSerializer.Serialize(recipe.Steps), System.Text.Json.JsonSerializer.Serialize(loaded.Steps), "steps");
        Same(recipe.Created, loaded.Created, "created");

        loaded.Title = "Kuře na smetaně";
        loaded.Ingredients.RemoveAt(0);
        loaded.Steps.Reverse();
        loaded.Tags = [];
        loaded.CollectionIds = [];
        Ok(store.SaveRecipe(loaded, out error), error);
        Recipe again = folder.Open().Recipe(recipe.Id)!;
        Same("Kuře na smetaně/3/Podávat./0/0", $"{again.Title}/{again.Ingredients.Count}/{again.Steps[0].Text}/{again.Tags.Count}/{again.CollectionIds.Count}", "edited recipe");
        Check(again.Created == recipe.Created && again.Modified >= recipe.Modified, "dates");
        Same(1, store.Recipes().Count, "an edit must not add a recipe");

        foreach ((Action<Recipe> spoil, string what) in new (Action<Recipe>, string)[]
        {
            (item => item.Title = " ", "title"), (item => item.Servings = 100, "servings"), (item => item.CookMinutes = -1, "time"),
            (item => item.PreparedWeight = 0, "weight"), (item => item.Ingredients[0].Quantity = double.NaN, "quantity"),
            (item => item.Ingredients[0].ManualValues = new(-1), "values")
        })
        {
            Recipe invalid = SampleRecipe();
            spoil(invalid);
            Check(!store.SaveRecipe(invalid, out error) && error is { Length: > 0 } && invalid.Id == 0, "An invalid recipe was saved: " + what);
        }

        Ok(store.DeleteRecipe(recipe.Id, out error), error);
        Check(store.Recipe(recipe.Id) is null && store.Recipes().Count == 0, "the recipe stayed");
        Same(0L, Count(store, "ingredient") + Count(store, "step") + Count(store, "recipe_tag") + Count(store, "recipe_collection"), "leftover rows");
        Check(!store.SaveRecipe(again, out error) && error is not null, "a deleted recipe was saved");
    }

    private static long Count(CookbookStore store, string table)
    {
        using var connection = new SqliteConnection($"Data Source={store.FilePath};Mode=ReadOnly;Pooling=False");
        connection.Open();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "SELECT count(*) FROM " + table;
        return (long)command.ExecuteScalar()!;
    }

    private static PhotoImage Image(byte seed, int size = 3000) => new([.. Enumerable.Repeat(seed, size)], [seed, seed]);

    private static void Photos()
    {
        using var folder = new Folder();
        CookbookStore store = folder.Open();
        Recipe recipe = SampleRecipe();
        recipe.Photos = [new() { NewImage = Image(1) }, new() { NewImage = Image(2), Primary = true }, new() { NewImage = Image(3) }];
        Ok(store.SaveRecipe(recipe, out string? error), error);
        Check(recipe.Photos.All(photo => photo.Id != 0 && photo.NewImage is null), "saved photos keep their bytes in memory");
        long second = recipe.Photos[1].Id;
        Same(second, store.Recipes()[0].PhotoId, "photo in the list");
        Check(store.Photo(second, thumbnail: false)!.SequenceEqual(Image(2).Image) && store.Photo(second, thumbnail: true)!.SequenceEqual(Image(2).Thumbnail), "photo bytes");

        Recipe loaded = store.Recipe(recipe.Id)!;
        loaded.Photos = [loaded.Photos[2], loaded.Photos[0], new() { NewImage = Image(4) }];
        Ok(store.SaveRecipe(loaded, out error), error);
        loaded = folder.Open().Recipe(recipe.Id)!;
        Same("3,1,4", string.Join(',', loaded.Photos.Select(photo => store.Photo(photo.Id, true)![0])), "order");
        Same("True,False,False", string.Join(',', loaded.Photos.Select(photo => photo.Primary)), "without a choice the first photo is primary");
        Check(store.Photo(second, false) is null, "a removed photo stayed");
        Ok(store.DeleteRecipe(recipe.Id, out error), error);
        Same(0L, Count(store, "photo"), "photos of a deleted recipe");
    }

    private static void CollectionsAndFoods()
    {
        using var folder = new Folder();
        CookbookStore store = folder.Open();
        var collection = new RecipeCollection { Name = " Vánoce ", Description = "Cukroví", Icon = "star", Color = "red" };
        Ok(store.SaveCollection(collection, out string? error), error);
        Same("Vánoce", store.Collections()[^1].Name, "a new collection comes last");
        long[] order = [.. store.Collections().Select(item => item.Id).Reverse()];
        Ok(store.OrderCollections(order, out error), error);
        Check(folder.Open().Collections().Select(item => item.Id).SequenceEqual(order), "order");
        collection.Name = "Svátky";
        Ok(store.SaveCollection(collection, out error), error);
        Same("Svátky", store.Collections()[0].Name, "an edit keeps the position");

        var food = new FoodItem { Name = "Kuřecí prsa", Aliases = ["kuřecí řízek", "Kuřecí řízek", " "], Category = "poultry", Basis = NutritionBasis.Per100Grams, Values = new(110, 23, 0, 0, 1.2, 0.3, null, 0.1), Note = "syrové" };
        Ok(store.SaveFood(food, out error), error);
        Recipe recipe = SampleRecipe(food.Id);
        recipe.CollectionIds = [collection.Id];
        Ok(store.SaveRecipe(recipe, out error), error);
        Same(1, store.FoodUsage(food.Id), "usage");
        food.Archived = true;
        Ok(store.SaveFood(food, out error), error);
        FoodItem loaded = folder.Open().Foods().Single();
        Same((food.Name, "kuřecí řízek", food.Category, food.Basis, food.Values, food.Note, true),
            (loaded.Name, string.Join('|', loaded.Aliases), loaded.Category, loaded.Basis, loaded.Values, loaded.Note, loaded.Archived), "food item");
        Check(!store.SaveFood(new FoodItem { Name = "x", Values = new(Salt: -1) }, out error) && !store.SaveFood(new FoodItem(), out error) &&
            !store.SaveCollection(new RecipeCollection(), out error), "invalid items were saved");

        Ok(store.DeleteFood(food.Id, out error), error);
        Ok(store.DeleteCollection(collection.Id, out error), error);
        Recipe kept = store.Recipe(recipe.Id)!;
        Check(kept.Ingredients[0] is { Name: "kuřecí prsa", FoodId: null } && kept.CollectionIds.Count == 0, "the recipe lost its text or kept a dead link");
        Same("Propojená surovina už neexistuje.", NutritionCalculator.Calculate(kept, new Dictionary<long, FoodItem>()).Ingredients[0].Reason, "deleted food item");
    }

    private static void BlockedFiles()
    {
        foreach ((string name, Func<string, byte[]> content) in new (string, Func<string, byte[]>)[]
        {
            ("text", _ => Encoding.UTF8.GetBytes("This is not a database. " + new string('x', 5000))),
            ("foreign", path => Database(path, "CREATE TABLE other(id INTEGER)")),
            ("newer", path => Database(path, "CREATE TABLE recipe(id INTEGER); PRAGMA user_version = 3")),
        })
        {
            using var folder = new Folder();
            var store = new CookbookStore(folder.Root);
            Directory.CreateDirectory(Path.GetDirectoryName(store.FilePath)!);
            byte[] bytes = content(store.FilePath);
            File.WriteAllBytes(store.FilePath, bytes);
            Check(!store.Open(out string? error) && error!.Contains(store.FilePath, StringComparison.Ordinal) && store.BlockReason == error, name + " was opened");
            Check(!store.SaveRecipe(SampleRecipe(), out _), name + " was written");
            try { store.Recipes(); Check(false, name + " was read"); } catch (IOException) { }
            Check(File.ReadAllBytes(store.FilePath).SequenceEqual(bytes), name + " was changed");
        }
    }

    private static byte[] Database(string path, string sql)
    {
        using (var connection = new SqliteConnection($"Data Source={path};Pooling=False"))
        {
            connection.Open();
            using SqliteCommand command = connection.CreateCommand();
            command.CommandText = sql;
            command.ExecuteNonQuery();
        }
        return File.ReadAllBytes(path);
    }

    private static void UpgradeFromVersion1()
    {
        using var folder = new Folder();
        CookbookStore store = folder.Open();
        var food = new FoodItem { Name = "Mouka", Basis = NutritionBasis.Per100Grams, Values = new(350) };
        Ok(store.SaveFood(food, out string? error), error);
        Recipe recipe = SampleRecipe(food.Id);
        Ok(store.SaveRecipe(recipe, out error), error);
        byte[] old = Database(store.FilePath, "DROP TABLE food_weight; DROP TABLE starter_food; PRAGMA user_version = 1");

        // A backup of version 1 can be read and copied without a change.
        string copy = Path.Combine(folder.Root, "copy.db");
        new CookbookStore(folder.Root).CopyTo(copy);
        Check(CookbookStore.OpenCopy(copy).Foods().Single().Weights == FoodWeights.Unknown && File.ReadAllBytes(store.FilePath).SequenceEqual(old), "a backup changed version 1");

        store = new CookbookStore(folder.Root) { FailNextWrite = () => new IOException("plný disk") };
        Check(!store.Open(out error) && error!.Contains("plný disk", StringComparison.Ordinal) && File.ReadAllBytes(store.FilePath).SequenceEqual(old), "a failed upgrade changed the file");
        store = folder.Open();
        Same("Kuře na paprice", store.Recipes().Single().Title, "recipe after the upgrade");
        food.Weights = new(125, null);
        Ok(store.SaveFood(food, out error), error);
        Same(food.Weights, folder.Open().Foods().Single().Weights, "weights");
        Check(!store.SaveFood(new FoodItem { Name = "x", Weights = new(0) }, out error), "a zero weight was saved");
        File.Delete(copy);
        store.CopyTo(copy);
        Same(food.Weights, CookbookStore.OpenCopy(copy).Foods().Single().Weights, "the upgraded file in a backup");
        food.Weights = FoodWeights.Unknown;
        Ok(store.SaveFood(food, out error) && store.Foods().Single().Weights == FoodWeights.Unknown, error);
    }

    private static void FailedWrites()
    {
        using var folder = new Folder();
        bool restoring = false;
        int entered = 0;
        CookbookStore store = folder.Open(() =>
        {
            if (restoring) throw new InvalidOperationException("restore");
            entered++;
            return new MemoryStream();
        });
        Recipe recipe = SampleRecipe();
        Ok(store.SaveRecipe(recipe, out string? error), error);
        byte[] before = File.ReadAllBytes(store.FilePath);

        recipe.Title = "Změněný název";
        recipe.Photos = [new() { NewImage = Image(1) }];
        store.FailNextWrite = () => new IOException("plný disk");
        Check(!store.SaveRecipe(recipe, out error) && error!.Contains("plný disk", StringComparison.Ordinal), "the failure was not reported");
        Check(recipe.Photos[0].NewImage is not null && recipe.Photos[0].Id == 0, "a failed save lost the new photo");
        Same("Kuře na paprice", store.Recipe(recipe.Id)!.Title, "title after a failed write");
        restoring = true;
        Check(!store.SaveRecipe(recipe, out error) && error!.Contains("obnovou", StringComparison.Ordinal), "a write passed a running restore");
        Check(File.ReadAllBytes(store.FilePath).SequenceEqual(before), "a failed write changed the file");
        restoring = false;
        Ok(store.SaveRecipe(recipe, out error), error);
        Same("Změněný název", store.Recipe(recipe.Id)!.Title, "the next write");
        Check(entered > 2, "writes do not pass the restore gate");
    }

    private static void InterruptedWrite()
    {
        using var folder = new Folder();
        CookbookStore store = folder.Open();
        Ok(store.SaveRecipe(SampleRecipe(), out string? error), error);
        // A process killed in the middle of a write leaves the changed file with its journal: copy both during the transaction.
        using var crashed = new Folder();
        var after = new CookbookStore(crashed.Root);
        Directory.CreateDirectory(Path.GetDirectoryName(after.FilePath)!);
        using (var connection = new SqliteConnection($"Data Source={store.FilePath};Pooling=False"))
        {
            connection.Open();
            using SqliteCommand command = connection.CreateCommand();
            command.CommandText = "PRAGMA cache_size = 1; BEGIN IMMEDIATE; UPDATE recipe SET title = 'rozepsané'; " +
                "INSERT INTO photo(recipe_id, position, is_primary, thumbnail, image) SELECT id, 0, 1, zeroblob(10), zeroblob(4000000) FROM recipe";
            command.ExecuteNonQuery();
            foreach (string suffix in new[] { "", "-journal" })
            {
                using var source = new FileStream(store.FilePath + suffix, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var target = File.Create(after.FilePath + suffix);
                source.CopyTo(target);
            }
        }
        Check(new FileInfo(after.FilePath).Length > 1_000_000, "the copy is not an interrupted write");
        Check(after.Open(out error), "the interrupted cookbook did not open: " + error);
        Same("Kuře na paprice", after.Recipes().Single().Title, "the interrupted write stayed");
        Check(!File.Exists(after.FilePath + "-journal"), "the journal stayed");
    }

    // ---- Starter foods ---------------------------------------------------------------------------------------------

    private static void StarterFoodData()
    {
        IReadOnlyList<FoodItem> foods = [.. StarterFoods.Read().Items.Select(item => item.Food)];
        Same((1, 543), (StarterFoods.Read().Version, foods.Count), "a change of the list needs a new version");
        Same(543, StarterFoods.Read().Items.Select(item => item.Number).Distinct().Count(), "one number for two foods");
        Check(CookbookCatalog.FoodCategories.All(category => foods.Count(food => food.Category == category.Key) >= 5), "a category is nearly empty");
        string[] names = [.. foods.SelectMany(food => food.Aliases.Prepend(food.Name)).Select(RecipeSearch.Fold)];
        Same("", string.Join(", ", names.GroupBy(name => name).Where(group => group.Count() > 1).Select(group => group.Key)), "one name for two foods");
        foreach (FoodItem food in foods)
        {
            NutritionValues v = food.Values;
            Check(CookbookCatalog.FoodCategories.Any(category => category.Key == food.Category) && food.Basis != NutritionBasis.None && food.Note.Contains("zdroj: ", StringComparison.Ordinal), food.Name);
            Check(v is { Calories: >= 0, Protein: >= 0, Carbs: >= 0, Fat: >= 0 }, "a main value is missing: " + food.Name);
            Check(!(v.Sugars > v.Carbs) && !(v.SaturatedFat > v.Fat), "a part is larger than the whole: " + food.Name);
            // Alcohol, organic acids and polyols are the only energy without its own column.
            double energy = 4 * v.Protein!.Value + 4 * v.Carbs!.Value + 9 * v.Fat!.Value + 2 * (v.Fiber ?? 0);
            if (food.Category != "alcohol" && food.Name is not ("Xylitol" or "Kvasný ocet lihový"))
                Check(Math.Abs(energy - v.Calories!.Value) <= 26, $"energy of {food.Name}: {energy} and {v.Calories}");
            Check(food.Weights.Cup is null or (>= 5 and <= 350) && food.Weights.Piece is null or (> 0 and < 1000), "weight of " + food.Name);
            if (food.Basis == NutritionBasis.Per100Grams) Check(v.Protein + v.Carbs + v.Fat + (v.Fiber ?? 0) <= 101, "more than 100 g: " + food.Name);
        }
        foreach (string name in new[] { "vejce", "hladká mouka", "cukr", "máslo", "mléko", "rýže", "cibule", "olej", "sůl", "kuřecí prsa", "mleté maso", "brambory" })
            Check(RecipeSearch.Find(foods, name) is not null, "missing: " + name);
        Same(136, NutritionCalculator.Of(Linked(2, "ks", 1), new Dictionary<long, FoodItem> { [1] = RecipeSearch.Find(foods, "vejce")! }).Values.Calories, "two eggs");
        string Amount(double quantity, string unit, string name) =>
            NutritionCalculator.Of(Linked(quantity, unit, 1), new Dictionary<long, FoodItem> { [1] = RecipeSearch.Find(foods, name)! }).Converted ?? "";
        Same("125 g, 100 g, 30 ml, 110 g, 6 g, 2,6 g", string.Join(", ", Amount(1, "hrnek", "hladká mouka"), Amount(0.5, "hrnku", "cukr"), Amount(2, "lžíce", "olivový olej"),
            Amount(1, "", "cibule"), Amount(2, "stroužky", "česnek"), Amount(1, "lžička", "skořice")), "common amounts");
    }

    private static void StarterFoodSeeding()
    {
        using var folder = new Folder();
        CookbookStore store = folder.Open();
        var own = new FoodItem { Name = "MASLO", Aliases = ["mouka"], Basis = NutritionBasis.Per100Grams, Values = new(1) };
        Ok(store.SaveFood(own, out string? error), error);
        store.FailNextWrite = () => new IOException("simulated");
        Check(!store.UpdateStarterFoods(out error) && error is not null && store.Foods().Count == 1, "a failed write added something");
        Ok(store.UpdateStarterFoods(out error), error);
        IReadOnlyList<FoodItem> foods = store.Foods();
        Same(543, foods.Count, "own food instead of the starter one");
        Same(1, foods.Single(food => food.Id == own.Id).Values.Calories, "own values");
        Check(RecipeSearch.Find(foods, "mouka")!.Id == own.Id && foods.Single(food => food.Name == "Hladká mouka").Aliases.Count > 0, "own other name wins");

        FoodItem gone = foods.Single(food => food.Name == "Humr");
        Ok(store.DeleteFood(gone.Id, out error), error);
        store = folder.Open();
        Ok(store.UpdateStarterFoods(out error), error);
        Same(542, store.Foods().Count, "a deleted food returned");
        string copy = Path.Combine(folder.Root, "copy.db");
        store.CopyTo(copy);
        Same(542, CookbookStore.OpenCopy(copy).Foods().Count, "the copy for a backup");
    }

    private static void StarterFoodUpdate()
    {
        static StarterFood Item(int number, string name, double calories, params string[] aliases) =>
            new(number, new FoodItem { Name = name, Aliases = [.. aliases], Category = "baking", Basis = NutritionBasis.Per100Grams, Values = new(calories), Weights = new(100), Note = "zdroj" });
        using var folder = new Folder();
        CookbookStore store = folder.Open();
        Ok(store.UpdateStarterFoods(new(1, [Item(1, "Mouka", 1), Item(2, "Cukr", 2), Item(3, "Sůl", 3), Item(4, "Med", 4), Item(5, "Kakao", 5)]), out string? error), error);
        FoodItem Named(string name) => store.Foods().Single(food => food.Name == name);
        Recipe recipe = SampleRecipe(Named("Mouka").Id);
        Ok(store.SaveRecipe(recipe, out error), error);
        FoodItem edited = Named("Cukr"), archived = Named("Med");
        (edited.Values, archived.Archived) = (new(222), true);
        Ok(store.SaveFood(edited, out error) && store.SaveFood(archived, out error), error);
        Ok(store.DeleteFood(Named("Sůl").Id, out error), error);
        Ok(store.SaveFood(new FoodItem { Name = "vanilka", Basis = NutritionBasis.Per100Grams, Values = new(7) }, out error), error);

        // Renamed, edited, deleted, archived, removed from the list, taken by an own food, and new.
        StarterFoods next = new(2, [Item(1, "Hladká mouka", 10, "mouka", "vanilka"), Item(2, "Cukr", 20), Item(3, "Sůl", 30), Item(4, "Med", 40), Item(6, "Vanilka", 60), Item(7, "Droždí", 70)]);
        store.FailNextWrite = () => new IOException("simulated");
        Check(!store.UpdateStarterFoods(next, out error) && store.StarterFoodsVersion() == 1 && Named("Mouka").Values.Calories == 1, "a failed update changed something");
        Ok(store.UpdateStarterFoods(next, out error), error);
        Same("Cukr 222, Droždí 70, Hladká mouka 10, Kakao 5, Med 40, vanilka 7", string.Join(", ", store.Foods().Select(food => food.Name + " " + food.Values.Calories)), "after the update");
        Check(Named("Med").Archived && Named("Hladká mouka").Aliases.SequenceEqual(["mouka"]), "archived food or taken other name");
        Same(Named("Hladká mouka").Id, store.Recipe(recipe.Id)!.Ingredients[0].FoodId!.Value, "the recipe keeps its food");
        Ok(store.UpdateStarterFoods(new(1, [Item(9, "Starší", 9)]), out error), error);
        Same((2, 6), (store.StarterFoodsVersion(), store.Foods().Count), "an older list changes nothing");
        Ok(store.UpdateStarterFoods(new(3, [Item(1, "Hladká mouka", 11, "mouka"), Item(2, "Cukr", 21), Item(3, "Sůl", 31)]), out error), error);
        Same("11, 222, 6", $"{Named("Hladká mouka").Values.Calories}, {Named("Cukr").Values.Calories}, {store.Foods().Count}", "the third version");
    }

    private static void NearestFoods()
    {
        IReadOnlyList<FoodItem> foods = [.. StarterFoods.Read().Items.Select(item => item.Food)];
        Same("Hladká mouka", RecipeSearch.Nearest(foods, "hladké mouky")[0].Name, "inflected");
        Same("Kuřecí prsa", RecipeSearch.Nearest(foods, "kuřecích prsou")[0].Name, "two words");
        Check(RecipeSearch.Nearest(foods, " ").SequenceEqual(foods) && RecipeSearch.Nearest(foods, "xyz").SequenceEqual(foods), "nothing in common keeps the order");
        Same(foods.Count, RecipeSearch.Nearest(foods, "mouka").Count, "all foods stay offered");
    }

    // ---- Sample data -----------------------------------------------------------------------------------------------

    /// <summary>The test data of the plan: 20 recipes, five collections, 40 food items and 10 photos.</summary>
    internal static void Fill(CookbookStore store, Func<int, PhotoImage> image)
    {
        Ok(store.DeleteCollection(store.Collections()[^1].Id, out string? error), error);
        long[] collections = [.. store.Collections().Select(item => item.Id)];
        var foods = new long[40];
        for (int i = 0; i < foods.Length; i++)
        {
            var food = new FoodItem
            {
                Name = $"Zkušební surovina {i + 1}", Category = CookbookCatalog.FoodCategories[i % 28].Key, Basis = (NutritionBasis)(1 + i % 3),
                Values = new(50 + 10 * i, i, 2 * i, i, i / 2.0, i / 4.0, 1, 0.1)
            };
            Ok(store.SaveFood(food, out error), error);
            foods[i] = food.Id;
        }
        string[] titles = ["Čočková polévka", "Rizoto s houbami", "Šťavnaté kuře z airfryeru", "Žitný chléb", "Ančka"];
        for (int i = 0; i < 20; i++)
        {
            Recipe recipe = SampleRecipe(foods[3 * (i % 10)]);
            recipe.Title = titles[i % 5] + " " + (i + 1);
            recipe.Status = (RecipeStatus)(i % 3);
            recipe.Tags = [i % 2 == 0 ? "rychlé" : "víkend"];
            recipe.CollectionIds = [collections[i % 5]];
            if (i < 10) recipe.Photos = [new() { NewImage = image(i) }];
            Ok(store.SaveRecipe(recipe, out error), error);
        }
    }

    private static void SampleCookbook()
    {
        using var folder = new Folder();
        Fill(folder.Open(), i => Image((byte)i, 200_000));
        CookbookStore store = folder.Open();
        IReadOnlyList<RecipeSummary> recipes = store.Recipes();
        Same("20/5/40", $"{recipes.Count}/{store.Collections().Count}/{store.Foods().Count}", "counts");
        Check(recipes[0].Title.StartsWith("Ančka", StringComparison.Ordinal) && recipes[4].Title.StartsWith("Čočková", StringComparison.Ordinal) &&
            recipes[^1].Title.StartsWith("Žitný", StringComparison.Ordinal), "Czech order");
        Same(10, recipes.Count(recipe => recipe.PhotoId is not null), "photos in the list");
        int Found(string query) => recipes.Count(recipe => RecipeSearch.Matches(recipe, query));
        Same("20/4/4/10/2/6/0", $"{Found(" ")}/{Found("COCKOVA polevka")}/{Found("kuře")}/{Found("rychle")}/{Found("chléb víkend")}/{Found("oblibene")}/{Found("neexistuje")}", "search");
        Same(CookbookStore.FileName, string.Join(',', Directory.GetFiles(folder.Root, "*", SearchOption.AllDirectories).Select(Path.GetFileName)), "files on disk");
    }
}
