using System.Globalization;
using Microsoft.Data.Sqlite;
using RadimHub.Restore;

namespace RadimHub.Modules.Cookbook.Data;

/// <summary>
/// The cookbook in one SQLite file, photos included, in its own folder so a restore can replace that folder as a whole. The
/// parent of that folder is private to the user, as Backup V2 requires.
/// Every operation opens and closes the file, and the DELETE journal leaves nothing beside it, so between operations the file
/// is complete and unlocked. Every write is one transaction behind the shared restore gate. A damaged, unknown or newer file
/// blocks the store and is never changed. Reads throw <see cref="IOException"/>; writes return the reason of a failure.
/// </summary>
public sealed class CookbookStore
{
    public const string FolderName = "library", FileName = "cookbook.db";
    public const int SchemaVersion = 2;
    private readonly Func<IDisposable>? _enterWriter;
    private string? _blocked = "Kuchařka ještě nebyla otevřena.";

    /// <param name="directory">The module's data directory.</param>
    /// <param name="enterWriter">The shared restore gate; a busy gate refuses only the current write.</param>
    public CookbookStore(string directory, Func<IDisposable>? enterWriter = null)
    {
        FilePath = Path.Combine(ParentOf(directory), FolderName, FileName);
        _enterWriter = enterWriter;
    }

    private CookbookStore(string file) => FilePath = file;

    /// <summary>The private folder that holds the database folder, and the snapshots of running backups.</summary>
    internal static string ParentOf(string directory) => Path.Combine(directory, "managed");

    public string FilePath { get; }
    /// <summary>Why the cookbook cannot be used, or null.</summary>
    public string? BlockReason => _blocked;

    /// <summary>Test seam: throws before the commit to simulate a failing disk.</summary>
    internal Func<Exception?>? FailNextWrite { get; set; }

    /// <summary>Opens the cookbook, or creates it with the default collections. False with a reason when it cannot be used.</summary>
    public bool Open(out string? error) => Open(upgrade: true, out error);

    private bool Open(bool upgrade, out string? error)
    {
        _blocked = null;
        try
        {
            if (File.Exists(FilePath) && new FileInfo(FilePath).Length > 0)
            {
                // Writable, because only that lets SQLite roll back a write interrupted by a crash.
                if (Check(SqliteOpenMode.ReadWrite) < SchemaVersion && upgrade && !Write(connection => Execute(connection, Version2), out string? refused))
                    _blocked = "Kuchařku se nepodařilo převést na novou verzi. " + refused;
            }
            else if (!Write(Create, out string? failed)) _blocked = "Kuchařku se nepodařilo založit. " + failed;
        }
        catch (InvalidDataException exception)
        {
            _blocked = exception.Message + " Soubor zůstal beze změny: " + FilePath;
        }
        catch (Exception exception) when (IsStorageError(exception))
        {
            _blocked = "Kuchařku nelze přečíst, soubor je poškozený nebo nedostupný. Soubor zůstal beze změny: " + FilePath;
        }
        error = _blocked;
        return _blocked is null;
    }

    /// <summary>
    /// Writes a consistent snapshot into a new file, also while another write runs. A cookbook that was never opened gives the
    /// same file as its first opening. Throws <see cref="InvalidDataException"/> when the cookbook is damaged.
    /// </summary>
    internal void CopyTo(string path)
    {
        var copy = new CookbookStore(path) { _blocked = null };
        if (!File.Exists(FilePath) || new FileInfo(FilePath).Length == 0)
        {
            if (!copy.Write(Create, out string? failed)) throw new IOException(failed);
            return;
        }
        if (!Open(upgrade: false, out string? error)) throw new InvalidDataException(error);
        try
        {
            using SqliteConnection source = Connect(SqliteOpenMode.ReadOnly), target = copy.Connect(SqliteOpenMode.ReadWriteCreate);
            // The copy itself does not wait for a running write, so a read lock is taken first; the first read waits for it.
            using SqliteTransaction transaction = source.BeginTransaction(deferred: true);
            Scalar(source, "SELECT count(*) FROM recipe");
            source.BackupDatabase(target);
        }
        catch (Exception exception) when (IsStorageError(exception)) { throw new IOException("Kuchařku se nepodařilo přečíst. " + exception.Message, exception); }
        _ = OpenCopy(path);
    }

    /// <summary>
    /// Opens a file only for reading, after the complete check that a file from a backup needs: version, integrity, relations
    /// and exactly the expected tables. Throws <see cref="InvalidDataException"/> when it is not a usable cookbook.
    /// </summary>
    internal static CookbookStore OpenCopy(string path)
    {
        var store = new CookbookStore(path);
        try
        {
            long version = store.Check(SqliteOpenMode.ReadOnly);
            using SqliteConnection connection = store.Connect(SqliteOpenMode.ReadOnly), model = new("Data Source=:memory:;Pooling=False");
            model.Open();
            Execute(model, Schema);
            if (version > 1) Execute(model, Version2);
            if (!Tables(connection).SequenceEqual(Tables(model))) throw new InvalidDataException("Databáze kuchařky nemá očekávané tabulky.");
            if (Query(connection, "PRAGMA foreign_key_check", _ => 0).Count > 0) throw new InvalidDataException("Databáze kuchařky má porušené vazby.");
        }
        catch (SqliteException exception) { throw new InvalidDataException("Databáze kuchařky je poškozená.", exception); }
        store._blocked = null;
        return store;
    }

    private static List<string> Tables(SqliteConnection connection) =>
        Query(connection, "SELECT type || ' ' || name || ' ' || ifnull(sql, '') FROM sqlite_master ORDER BY type, name", row => row.GetString(0));

    /// <summary>The version of the file. A file of version 1 is complete, it only has no weights of foods yet.</summary>
    private long Check(SqliteOpenMode mode)
    {
        using SqliteConnection connection = Connect(mode);
        long version = Scalar(connection, "PRAGMA user_version");
        if (version > SchemaVersion) throw new InvalidDataException("Kuchařku uložila novější verze Cookbooku.");
        if (version < 1) throw new InvalidDataException("Soubor není databáze Cookbooku.");
        using SqliteCommand check = Command(connection, "PRAGMA quick_check(1)");
        if (check.ExecuteScalar() as string != "ok") throw new InvalidDataException("Databáze kuchařky je poškozená.");
        return version;
    }

    private static void Create(SqliteConnection connection)
    {
        Execute(connection, Schema);
        Execute(connection, Version2);
        for (int i = 0; i < CookbookCatalog.DefaultCollections.Count; i++)
        {
            (string name, string icon, string color) = CookbookCatalog.DefaultCollections[i];
            Execute(connection, "INSERT INTO collection(name, description, position, icon, color) VALUES($1, '', $2, $3, $4)", name, i, icon, color);
        }
    }

    // user_version is written in the same transaction, so an interrupted creation leaves an empty file that is created again.
    private const string Schema = """
        CREATE TABLE recipe(id INTEGER PRIMARY KEY AUTOINCREMENT, title TEXT NOT NULL, description TEXT NOT NULL, servings INTEGER NOT NULL,
          prep_minutes INTEGER NOT NULL, cook_minutes INTEGER NOT NULL, prepared_weight REAL, status INTEGER NOT NULL, notes TEXT NOT NULL,
          created TEXT NOT NULL, modified TEXT NOT NULL);
        CREATE TABLE recipe_tag(recipe_id INTEGER NOT NULL REFERENCES recipe(id) ON DELETE CASCADE, position INTEGER NOT NULL, name TEXT NOT NULL,
          PRIMARY KEY(recipe_id, position)) WITHOUT ROWID;
        CREATE TABLE food(id INTEGER PRIMARY KEY AUTOINCREMENT, name TEXT NOT NULL, category TEXT NOT NULL, basis INTEGER NOT NULL,
          calories REAL, protein REAL, carbs REAL, sugars REAL, fat REAL, saturated_fat REAL, fiber REAL, salt REAL,
          note TEXT NOT NULL, archived INTEGER NOT NULL);
        CREATE TABLE food_alias(food_id INTEGER NOT NULL REFERENCES food(id) ON DELETE CASCADE, position INTEGER NOT NULL, name TEXT NOT NULL,
          PRIMARY KEY(food_id, position)) WITHOUT ROWID;
        CREATE TABLE ingredient(recipe_id INTEGER NOT NULL REFERENCES recipe(id) ON DELETE CASCADE, position INTEGER NOT NULL, section TEXT NOT NULL,
          quantity REAL, quantity_text TEXT NOT NULL, unit TEXT NOT NULL, name TEXT NOT NULL, note TEXT NOT NULL,
          source INTEGER NOT NULL, food_id INTEGER REFERENCES food(id) ON DELETE SET NULL, basis INTEGER NOT NULL,
          calories REAL, protein REAL, carbs REAL, sugars REAL, fat REAL, saturated_fat REAL, fiber REAL, salt REAL,
          PRIMARY KEY(recipe_id, position)) WITHOUT ROWID;
        CREATE INDEX ingredient_food ON ingredient(food_id);
        CREATE TABLE step(recipe_id INTEGER NOT NULL REFERENCES recipe(id) ON DELETE CASCADE, position INTEGER NOT NULL, section TEXT NOT NULL,
          text TEXT NOT NULL, tip TEXT NOT NULL, PRIMARY KEY(recipe_id, position)) WITHOUT ROWID;
        CREATE TABLE collection(id INTEGER PRIMARY KEY AUTOINCREMENT, name TEXT NOT NULL, description TEXT NOT NULL, position INTEGER NOT NULL,
          icon TEXT NOT NULL, color TEXT NOT NULL);
        CREATE TABLE recipe_collection(recipe_id INTEGER NOT NULL REFERENCES recipe(id) ON DELETE CASCADE,
          collection_id INTEGER NOT NULL REFERENCES collection(id) ON DELETE CASCADE, PRIMARY KEY(recipe_id, collection_id)) WITHOUT ROWID;
        CREATE INDEX recipe_collection_collection ON recipe_collection(collection_id);
        CREATE TABLE photo(id INTEGER PRIMARY KEY AUTOINCREMENT, recipe_id INTEGER NOT NULL REFERENCES recipe(id) ON DELETE CASCADE,
          position INTEGER NOT NULL, is_primary INTEGER NOT NULL, thumbnail BLOB NOT NULL, image BLOB NOT NULL);
        CREATE INDEX photo_recipe ON photo(recipe_id, position);
        PRAGMA user_version = 1;
        """;

    // Version 2 (Cookbook 0.2.0). A new file and an upgraded one run the same script, so their tables are the same.
    private const string Version2 = """
        CREATE TABLE food_weight(food_id INTEGER PRIMARY KEY REFERENCES food(id) ON DELETE CASCADE, cup REAL, piece REAL);
        CREATE TABLE starter_food(number INTEGER PRIMARY KEY, food_id INTEGER REFERENCES food(id) ON DELETE SET NULL, content TEXT NOT NULL);
        PRAGMA user_version = 2;
        """;

    // ---- Recipes ---------------------------------------------------------------------------------------------------

    /// <summary>All recipes without their content, in Czech alphabetical order.</summary>
    public IReadOnlyList<RecipeSummary> Recipes() => Read(connection =>
    {
        ILookup<long, string> tags = Query(connection, "SELECT recipe_id, name FROM recipe_tag ORDER BY recipe_id, position",
            row => (Id: row.GetInt64(0), Name: row.GetString(1))).ToLookup(item => item.Id, item => item.Name);
        ILookup<long, long> collections = Query(connection, "SELECT recipe_id, collection_id FROM recipe_collection",
            row => (Id: row.GetInt64(0), Collection: row.GetInt64(1))).ToLookup(item => item.Id, item => item.Collection);
        List<RecipeSummary> recipes = Query(connection, """
            SELECT id, title, description, servings, prep_minutes, cook_minutes, status, modified,
              (SELECT photo.id FROM photo WHERE photo.recipe_id = recipe.id ORDER BY is_primary DESC, position LIMIT 1) FROM recipe
            """, row => new RecipeSummary(row.GetInt64(0), row.GetString(1), row.GetString(2), row.GetInt32(3), row.GetInt32(4), row.GetInt32(5),
                (RecipeStatus)row.GetInt32(6), Time(row.GetString(7)), [.. tags[row.GetInt64(0)]], [.. collections[row.GetInt64(0)]],
                row.IsDBNull(8) ? null : row.GetInt64(8)));
        return recipes.OrderBy(recipe => recipe.Title, Order).ThenBy(recipe => recipe.Id).ToList();
    });

    /// <summary>The whole recipe without the photo bytes, or null when it no longer exists.</summary>
    public Recipe? Recipe(long id) => Read(connection =>
    {
        Recipe? recipe = Query(connection, """
            SELECT id, title, description, servings, prep_minutes, cook_minutes, prepared_weight, status, notes, created, modified
            FROM recipe WHERE id = $1
            """, row => new Recipe
            {
                Id = row.GetInt64(0), Title = row.GetString(1), Description = row.GetString(2), Servings = row.GetInt32(3),
                PrepMinutes = row.GetInt32(4), CookMinutes = row.GetInt32(5), PreparedWeight = Number(row, 6),
                Status = (RecipeStatus)row.GetInt32(7), Notes = row.GetString(8), Created = Time(row.GetString(9)), Modified = Time(row.GetString(10))
            }, id).SingleOrDefault();
        if (recipe is null) return null;
        recipe.Tags = Query(connection, "SELECT name FROM recipe_tag WHERE recipe_id = $1 ORDER BY position", row => row.GetString(0), id);
        recipe.CollectionIds = Query(connection, "SELECT collection_id FROM recipe_collection WHERE recipe_id = $1", row => row.GetInt64(0), id);
        recipe.Ingredients = Query(connection, """
            SELECT section, quantity, quantity_text, unit, name, note, source, food_id, basis,
              calories, protein, carbs, sugars, fat, saturated_fat, fiber, salt FROM ingredient WHERE recipe_id = $1 ORDER BY position
            """, row => new Ingredient
            {
                Section = row.GetString(0), Quantity = Number(row, 1), QuantityText = row.GetString(2), Unit = row.GetString(3),
                Name = row.GetString(4), Note = row.GetString(5), Source = (NutritionSource)row.GetInt32(6),
                FoodId = row.IsDBNull(7) ? null : row.GetInt64(7), ManualBasis = (NutritionBasis)row.GetInt32(8), ManualValues = Values(row, 9)
            }, id);
        recipe.Steps = Query(connection, "SELECT section, text, tip FROM step WHERE recipe_id = $1 ORDER BY position",
            row => new RecipeStep { Section = row.GetString(0), Text = row.GetString(1), Tip = row.GetString(2) }, id);
        recipe.Photos = Query(connection, "SELECT id, is_primary FROM photo WHERE recipe_id = $1 ORDER BY position",
            row => new RecipePhoto { Id = row.GetInt64(0), Primary = row.GetBoolean(1) }, id);
        return recipe;
    });

    /// <summary>
    /// Inserts a new recipe or replaces the stored one as a whole. Photos missing from the list are deleted. After a success the
    /// recipe and its new photos carry their ids; after a failure neither the file nor the recipe has changed.
    /// </summary>
    public bool SaveRecipe(Recipe recipe, out string? error)
    {
        if (Invalid(recipe) is { } reason) { error = reason; return false; }
        DateTimeOffset now = DateTimeOffset.Now;
        DateTimeOffset created = recipe.Id == 0 ? now : recipe.Created;
        long id = recipe.Id;
        var photoIds = new long[recipe.Photos.Count];
        if (!Write(connection => id = WriteRecipe(connection, recipe, created, now, photoIds), out error)) return false;
        (recipe.Id, recipe.Created, recipe.Modified) = (id, created, now);
        for (int i = 0; i < photoIds.Length; i++) (recipe.Photos[i].Id, recipe.Photos[i].NewImage) = (photoIds[i], null);
        return true;
    }

    /// <summary>Adds new recipes without photos, all of them or none.</summary>
    public bool AddRecipes(IReadOnlyList<Recipe> recipes, out string? error)
    {
        if (recipes.Select(Invalid).FirstOrDefault(reason => reason is not null) is { } problem) { error = problem; return false; }
        DateTimeOffset now = DateTimeOffset.Now;
        return Write(connection =>
        {
            foreach (Recipe recipe in recipes) WriteRecipe(connection, recipe, now, now, []);
        }, out error);
    }

    private static long WriteRecipe(SqliteConnection connection, Recipe recipe, DateTimeOffset created, DateTimeOffset now, long[] photoIds)
    {
        long id = recipe.Id;
        object?[] fields = [recipe.Title.Trim(), recipe.Description, recipe.Servings, recipe.PrepMinutes, recipe.CookMinutes,
            recipe.PreparedWeight, (int)recipe.Status, recipe.Notes, Time(now)];
        if (id == 0)
            id = Insert(connection, """
                INSERT INTO recipe(title, description, servings, prep_minutes, cook_minutes, prepared_weight, status, notes, modified, created)
                VALUES($1, $2, $3, $4, $5, $6, $7, $8, $9, $10)
                """, [.. fields, Time(created)]);
        else
            Changed(Execute(connection, """
                UPDATE recipe SET title = $1, description = $2, servings = $3, prep_minutes = $4, cook_minutes = $5, prepared_weight = $6,
                  status = $7, notes = $8, modified = $9 WHERE id = $10
                """, [.. fields, id]), "Recept mezitím někdo smazal.");
        foreach (string table in new[] { "recipe_tag", "recipe_collection", "ingredient", "step" })
            Execute(connection, $"DELETE FROM {table} WHERE recipe_id = $1", id);
        string[] tags = CleanNames(recipe.Tags);
        for (int i = 0; i < tags.Length; i++) Execute(connection, "INSERT INTO recipe_tag VALUES($1, $2, $3)", id, i, tags[i]);
        // A collection deleted while the recipe was being edited is skipped.
        foreach (long collection in recipe.CollectionIds.Distinct())
            Execute(connection, "INSERT INTO recipe_collection SELECT $1, id FROM collection WHERE id = $2", id, collection);
        for (int i = 0; i < recipe.Ingredients.Count; i++)
        {
            Ingredient item = recipe.Ingredients[i];
            Execute(connection, """
                INSERT INTO ingredient(recipe_id, position, section, quantity, quantity_text, unit, name, note, source, food_id, basis,
                  calories, protein, carbs, sugars, fat, saturated_fat, fiber, salt)
                VALUES($1, $2, $3, $4, $5, $6, $7, $8, $9, (SELECT id FROM food WHERE id = $10), $11, $12, $13, $14, $15, $16, $17, $18, $19)
                """, [id, i, item.Section, item.Quantity, item.QuantityText, item.Unit, item.Name, item.Note, (int)item.Source,
                item.FoodId, (int)item.ManualBasis, .. item.ManualValues.ToArray()]);
        }
        for (int i = 0; i < recipe.Steps.Count; i++)
            Execute(connection, "INSERT INTO step VALUES($1, $2, $3, $4, $5)", id, i, recipe.Steps[i].Section, recipe.Steps[i].Text, recipe.Steps[i].Tip);
        SavePhotos(connection, id, recipe.Photos, photoIds);
        return id;
    }

    private static void SavePhotos(SqliteConnection connection, long recipe, List<RecipePhoto> photos, long[] ids)
    {
        var kept = photos.Where(photo => photo.Id != 0).Select(photo => photo.Id).ToHashSet();
        foreach (long old in Query(connection, "SELECT id FROM photo WHERE recipe_id = $1", row => row.GetInt64(0), recipe))
            if (!kept.Contains(old)) Execute(connection, "DELETE FROM photo WHERE id = $1", old);
        // Exactly one primary photo, the first one when none is chosen.
        int primary = Math.Max(0, photos.FindIndex(photo => photo.Primary));
        for (int i = 0; i < photos.Count; i++)
        {
            ids[i] = photos[i].Id;
            if (ids[i] != 0)
                Changed(Execute(connection, "UPDATE photo SET position = $1, is_primary = $2 WHERE id = $3 AND recipe_id = $4", i, i == primary ? 1 : 0, ids[i], recipe),
                    "Fotografie už v receptu není.");
            else if (photos[i].NewImage is { } image)
                ids[i] = Insert(connection, "INSERT INTO photo(recipe_id, position, is_primary, thumbnail, image) VALUES($1, $2, $3, $4, $5)",
                    recipe, i, i == primary ? 1 : 0, image.Thumbnail, image.Image);
            else throw new InvalidOperationException("A new photo has no image.");
        }
    }

    private static string? Invalid(Recipe recipe) =>
        string.IsNullOrWhiteSpace(recipe.Title) ? "Recept musí mít název."
        : recipe.Servings is < 0 or > Portions.Maximum ? "Počet porcí musí být od 1 do 99."
        : recipe.PrepMinutes < 0 || recipe.CookMinutes < 0 ? "Čas nesmí být záporný."
        : recipe.PreparedWeight is { } weight && !(weight > 0 && double.IsFinite(weight)) ? "Výsledná hmotnost musí být větší než nula."
        : recipe.Ingredients.Any(item => item.Quantity is { } quantity && !(quantity >= 0 && double.IsFinite(quantity))) ? "Množství suroviny není platné číslo."
        : recipe.Ingredients.Any(item => !Valid(item.ManualValues)) ? "Nutriční hodnoty nesmí být záporné."
        : null;

    public bool DeleteRecipe(long id, out string? error) =>
        Write(connection => Execute(connection, "DELETE FROM recipe WHERE id = $1", id), out error);

    /// <summary>The encoded photo or its small preview; null when it no longer exists.</summary>
    public byte[]? Photo(long id, bool thumbnail) => Read(connection =>
        Query(connection, $"SELECT {(thumbnail ? "thumbnail" : "image")} FROM photo WHERE id = $1", row => row.GetFieldValue<byte[]>(0), id).SingleOrDefault());

    // ---- Collections -----------------------------------------------------------------------------------------------

    /// <summary>Collections in the user's order.</summary>
    public IReadOnlyList<RecipeCollection> Collections() => Read(connection =>
        Query(connection, "SELECT id, name, description, icon, color FROM collection ORDER BY position, id", row => new RecipeCollection
        {
            Id = row.GetInt64(0), Name = row.GetString(1), Description = row.GetString(2), Icon = row.GetString(3), Color = row.GetString(4)
        }));

    /// <summary>Changes a collection, or adds a new one at the end.</summary>
    public bool SaveCollection(RecipeCollection collection, out string? error)
    {
        if (string.IsNullOrWhiteSpace(collection.Name)) { error = "Kolekce musí mít název."; return false; }
        long id = collection.Id;
        object?[] fields = [collection.Name.Trim(), collection.Description, collection.Icon, collection.Color];
        if (!Write(connection =>
        {
            if (id == 0)
                id = Insert(connection, """
                    INSERT INTO collection(name, description, icon, color, position)
                    VALUES($1, $2, $3, $4, (SELECT coalesce(max(position), -1) + 1 FROM collection))
                    """, fields);
            else
                Changed(Execute(connection, "UPDATE collection SET name = $1, description = $2, icon = $3, color = $4 WHERE id = $5", [.. fields, id]),
                    "Kolekci mezitím někdo smazal.");
        }, out error)) return false;
        collection.Id = id;
        return true;
    }

    /// <summary>Stores the order of all collections.</summary>
    public bool OrderCollections(IReadOnlyList<long> ids, out string? error) => Write(connection =>
    {
        for (int i = 0; i < ids.Count; i++) Execute(connection, "UPDATE collection SET position = $1 WHERE id = $2", i, ids[i]);
    }, out error);

    /// <summary>Deletes the collection; its recipes stay.</summary>
    public bool DeleteCollection(long id, out string? error) =>
        Write(connection => Execute(connection, "DELETE FROM collection WHERE id = $1", id), out error);

    // ---- Food items ------------------------------------------------------------------------------------------------

    /// <summary>All food items including the archived ones, in Czech alphabetical order.</summary>
    public IReadOnlyList<FoodItem> Foods() => Read(ReadFoods);

    private static List<FoodItem> ReadFoods(SqliteConnection connection)
    {
        ILookup<long, string> aliases = Query(connection, "SELECT food_id, name FROM food_alias ORDER BY food_id, position",
            row => (Id: row.GetInt64(0), Name: row.GetString(1))).ToLookup(item => item.Id, item => item.Name);
        // A backup of version 1 is read as it is.
        Dictionary<long, FoodWeights> weights = Scalar(connection, "PRAGMA user_version") < 2 ? [] :
            Query(connection, "SELECT food_id, cup, piece FROM food_weight", row => (Id: row.GetInt64(0), Weights: new FoodWeights(Number(row, 1), Number(row, 2))))
                .ToDictionary(item => item.Id, item => item.Weights);
        return Query(connection, """
            SELECT id, name, category, basis, note, archived, calories, protein, carbs, sugars, fat, saturated_fat, fiber, salt FROM food
            """, row => new FoodItem
            {
                Id = row.GetInt64(0), Name = row.GetString(1), Aliases = [.. aliases[row.GetInt64(0)]], Category = row.GetString(2),
                Basis = (NutritionBasis)row.GetInt32(3), Note = row.GetString(4), Archived = row.GetBoolean(5), Values = Values(row, 6),
                Weights = weights.GetValueOrDefault(row.GetInt64(0), FoodWeights.Unknown)
            }).OrderBy(food => food.Name, Order).ThenBy(food => food.Id).ToList();
    }

    public bool SaveFood(FoodItem food, out string? error)
    {
        if (string.IsNullOrWhiteSpace(food.Name)) { error = "Surovina musí mít název."; return false; }
        if (!Valid(food.Values)) { error = "Nutriční hodnoty nesmí být záporné."; return false; }
        if (new[] { food.Weights.Cup, food.Weights.Piece }.Any(weight => weight is { } grams && !(grams > 0 && double.IsFinite(grams))))
        {
            error = "Hmotnost hrnku a kusu musí být větší než nula.";
            return false;
        }
        long id = food.Id;
        if (!Write(connection => id = WriteFood(connection, food), out error)) return false;
        food.Id = id;
        return true;
    }

    private static long WriteFood(SqliteConnection connection, FoodItem food)
    {
        long id = food.Id;
        object?[] fields = [food.Name.Trim(), food.Category, (int)food.Basis, food.Note, food.Archived ? 1 : 0, .. food.Values.ToArray()];
        if (id == 0)
            id = Insert(connection, """
                INSERT INTO food(name, category, basis, note, archived, calories, protein, carbs, sugars, fat, saturated_fat, fiber, salt)
                VALUES($1, $2, $3, $4, $5, $6, $7, $8, $9, $10, $11, $12, $13)
                """, fields);
        else
            Changed(Execute(connection, """
                UPDATE food SET name = $1, category = $2, basis = $3, note = $4, archived = $5, calories = $6, protein = $7, carbs = $8,
                  sugars = $9, fat = $10, saturated_fat = $11, fiber = $12, salt = $13 WHERE id = $14
                """, [.. fields, id]), "Surovinu mezitím někdo smazal.");
        Execute(connection, "DELETE FROM food_alias WHERE food_id = $1", id);
        string[] aliases = CleanNames(food.Aliases);
        for (int i = 0; i < aliases.Length; i++) Execute(connection, "INSERT INTO food_alias VALUES($1, $2, $3)", id, i, aliases[i]);
        Execute(connection, "DELETE FROM food_weight WHERE food_id = $1", id);
        if (food.Weights != FoodWeights.Unknown) Execute(connection, "INSERT INTO food_weight VALUES($1, $2, $3)", id, food.Weights.Cup, food.Weights.Piece);
        return id;
    }

    /// <summary>The version of the starter foods in this cookbook, 0 before they were added.</summary>
    public int StarterFoodsVersion() => Read(connection => (int)Scalar(connection, "PRAGMA application_id"));

    /// <summary>Brings the starter foods to the version in the module. Without a newer version it changes nothing.</summary>
    public bool UpdateStarterFoods(out string? error) => UpdateStarterFoods(StarterFoods.Read(), out error);

    /// <summary>
    /// Adds the foods this cookbook has not had yet and updates the ones the user has not changed. What the user changed, deleted
    /// or has under the same name stays. The version is the application_id of the file.
    /// </summary>
    internal bool UpdateStarterFoods(StarterFoods starter, out string? error)
    {
        error = null;
        try
        {
            if (StarterFoodsVersion() >= starter.Version) return true;
        }
        catch (IOException exception) { error = exception.Message; return false; }
        return Write(connection =>
        {
            Dictionary<long, FoodItem> foods = ReadFoods(connection).ToDictionary(food => food.Id);
            var known = Query(connection, "SELECT number, food_id, content FROM starter_food",
                row => (Number: row.GetInt32(0), Food: row.IsDBNull(1) ? (long?)null : row.GetInt64(1), Content: row.GetString(2))).ToDictionary(item => item.Number);
            var names = new Dictionary<string, long>();
            foreach (FoodItem food in foods.Values)
                foreach (string name in food.Aliases.Prepend(food.Name)) names.TryAdd(RecipeSearch.Fold(name.Trim()), food.Id);
            foreach ((int number, FoodItem offered) in starter.Items)
            {
                FoodItem? current = null;
                if (known.TryGetValue(number, out var old) && (old.Food is not { } id || !foods.TryGetValue(id, out current) || Content(current) != old.Content)) continue;
                bool Taken(string name) => names.TryGetValue(RecipeSearch.Fold(name.Trim()), out long owner) && owner != current?.Id;
                long? stored = null;
                string content = "";
                if (current is not null || !Taken(offered.Name))
                {
                    var food = new FoodItem
                    {
                        Id = current?.Id ?? 0, Name = Taken(offered.Name) ? current!.Name : offered.Name, Aliases = [.. offered.Aliases.Where(alias => !Taken(alias))],
                        Category = offered.Category, Basis = offered.Basis, Values = offered.Values, Weights = offered.Weights, Note = offered.Note,
                        Archived = current?.Archived ?? false
                    };
                    content = Content(food);
                    if (current is not null && content == old.Content) continue;
                    stored = WriteFood(connection, food);
                    foreach (string name in food.Aliases.Prepend(food.Name)) names.TryAdd(RecipeSearch.Fold(name.Trim()), stored.Value);
                }
                Execute(connection, "INSERT OR REPLACE INTO starter_food VALUES($1, $2, $3)", number, stored, content);
            }
            Execute(connection, $"PRAGMA application_id = {starter.Version}");
        }, out error);
    }

    /// <summary>Everything the list sets in a food, to recognise a change by the user. Archiving is not a change of the food.</summary>
    private static string Content(FoodItem food) => string.Join('\u001f', [food.Name.Trim(), .. CleanNames(food.Aliases), "", food.Category, ((int)food.Basis).ToString(CultureInfo.InvariantCulture),
        food.Note, .. food.Values.ToArray().Append(food.Weights.Cup).Append(food.Weights.Piece).Select(value => value?.ToString("R", CultureInfo.InvariantCulture) ?? "")]);

    /// <summary>In how many recipes the item is used, for the question before deleting it.</summary>
    public int FoodUsage(long id) => Read(connection =>
        (int)Scalar(connection, "SELECT count(DISTINCT recipe_id) FROM ingredient WHERE food_id = $1", id));

    /// <summary>Deletes the item. Recipes keep the ingredient text and only lose its nutrition values.</summary>
    public bool DeleteFood(long id, out string? error) =>
        Write(connection => Execute(connection, "DELETE FROM food WHERE id = $1", id), out error);

    // ---- SQLite ----------------------------------------------------------------------------------------------------

    private static readonly StringComparer Order = StringComparer.Create(CultureInfo.GetCultureInfo("cs-CZ"), ignoreCase: true);

    /// <summary>A refusal inside a transaction, with a message for the user.</summary>
    private sealed class RefusedException(string message) : Exception(message);

    private T Read<T>(Func<SqliteConnection, T> read)
    {
        if (_blocked is not null) throw new IOException(_blocked);
        try
        {
            using SqliteConnection connection = Connect(SqliteOpenMode.ReadOnly);
            // One transaction, so a recipe is never read half before and half after a write.
            using SqliteTransaction transaction = connection.BeginTransaction(deferred: true);
            return read(connection);
        }
        catch (Exception exception) when (IsStorageError(exception)) { throw new IOException("Kuchařku se nepodařilo přečíst. " + exception.Message, exception); }
    }

    private bool Write(Action<SqliteConnection> write, out string? error)
    {
        if (_blocked is not null) { error = _blocked; return false; }
        IDisposable? lease;
        try { lease = _enterWriter?.Invoke(); }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            error = "Zápis kuchařky je zablokovaný probíhající nebo dokončenou obnovou dat. Změny se neuložily.";
            return false;
        }
        using (lease)
        {
            try
            {
                CreateFolders();
                using SqliteConnection connection = Connect(SqliteOpenMode.ReadWriteCreate);
                using SqliteTransaction transaction = connection.BeginTransaction();
                write(connection);
                if (FailNextWrite?.Invoke() is { } failure) { FailNextWrite = null; throw failure; }
                transaction.Commit();
                error = null;
                return true;
            }
            catch (RefusedException exception) { error = exception.Message; return false; }
            catch (Exception exception) when (IsStorageError(exception))
            {
                error = "Změny se nepodařilo uložit. " + exception.Message;
                return false;
            }
        }
    }

    private void CreateFolders()
    {
        string folder = Path.GetDirectoryName(FilePath)!;
        if (Directory.Exists(folder)) return;
        // Private from the beginning, because a restore cannot change the permissions of a folder that already exists.
        string parent = Path.GetDirectoryName(folder)!;
        if (!Directory.Exists(parent))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(parent)!);
            RestoreGate.EnsurePrivateRoot(parent);
        }
        Directory.CreateDirectory(folder);
    }

    private static bool IsStorageError(Exception exception) =>
        exception is SqliteException or IOException or UnauthorizedAccessException or System.Security.SecurityException;

    private SqliteConnection Connect(SqliteOpenMode mode)
    {
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = FilePath, Mode = mode, ForeignKeys = true, Pooling = false, DefaultTimeout = 5
        }.ToString());
        try
        {
            connection.Open();
            if (mode == SqliteOpenMode.ReadWriteCreate) Execute(connection, "PRAGMA journal_mode = DELETE");
            return connection;
        }
        catch { connection.Dispose(); throw; }
    }

    private static SqliteCommand Command(SqliteConnection connection, string sql, params object?[] values)
    {
        // CreateCommand also takes over the running transaction of the connection.
        SqliteCommand command = connection.CreateCommand();
        command.CommandText = sql;
        for (int i = 0; i < values.Length; i++) command.Parameters.AddWithValue("$" + (i + 1), values[i] ?? DBNull.Value);
        return command;
    }

    private static int Execute(SqliteConnection connection, string sql, params object?[] values)
    {
        using SqliteCommand command = Command(connection, sql, values);
        return command.ExecuteNonQuery();
    }

    private static long Scalar(SqliteConnection connection, string sql, params object?[] values)
    {
        using SqliteCommand command = Command(connection, sql, values);
        return Convert.ToInt64(command.ExecuteScalar(), CultureInfo.InvariantCulture);
    }

    private static long Insert(SqliteConnection connection, string sql, params object?[] values)
    {
        Execute(connection, sql, values);
        return Scalar(connection, "SELECT last_insert_rowid()");
    }

    private static List<T> Query<T>(SqliteConnection connection, string sql, Func<SqliteDataReader, T> map, params object?[] values)
    {
        using SqliteCommand command = Command(connection, sql, values);
        using SqliteDataReader reader = command.ExecuteReader();
        var rows = new List<T>();
        while (reader.Read()) rows.Add(map(reader));
        return rows;
    }

    private static void Changed(int rows, string message)
    {
        if (rows != 1) throw new RefusedException(message);
    }

    private static double? Number(SqliteDataReader row, int column) => row.IsDBNull(column) ? null : row.GetDouble(column);

    private static NutritionValues Values(SqliteDataReader row, int first) => new(Number(row, first), Number(row, first + 1), Number(row, first + 2),
        Number(row, first + 3), Number(row, first + 4), Number(row, first + 5), Number(row, first + 6), Number(row, first + 7));

    private static bool Valid(NutritionValues values) => values.ToArray().All(value => value is null || (value >= 0 && double.IsFinite(value.Value)));

    /// <summary>Trimmed names without empty ones and repetitions.</summary>
    private static string[] CleanNames(IEnumerable<string> names) =>
        [.. names.Select(name => name.Trim()).Where(name => name.Length > 0).Distinct(StringComparer.CurrentCultureIgnoreCase)];

    private static string Time(DateTimeOffset time) => time.ToString("O", CultureInfo.InvariantCulture);
    private static DateTimeOffset Time(string text) =>
        DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTimeOffset time) ? time : default;
}
