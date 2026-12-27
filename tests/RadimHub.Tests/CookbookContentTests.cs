using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using RadimHub.Controls;
using RadimHub.Modules.Cookbook.Data;
using RadimHub.Modules.Cookbook.UI;

/// <summary>CB-C: photos, collections, food items and nutrition values in the Cookbook window.</summary>
internal static partial class CookbookTests
{
    private static void RegisterContent(Action<string, Action> run)
    {
        run("CB-C: photos – a reduced copy is stored, the original stays, unusable files are named, main photo, removal and viewer", WindowPhotos);
        run("CB-C: food items – form, search, category, archive, wrong values and delete with its use", WindowFoods);
        run("CB 0.2: starter foods – shown on the first opening and offered to an ingredient by its name", WindowStarterFoods);
        run("CB-C: collections – create, order, rename, icon and colour, delete keeps the recipes, nothing returns after a restart", WindowCollections);
        run("CB-C: nutrition – linking by name, own values, coverage and columns of the detail", WindowNutrition);
    }

    private static void Navigate(CookbookWorkspace view, string text)
    {
        All(view).OfType<ModuleNavigationItem>().Single(item => item.Text == text).PerformClick();
        Settle();
    }

    /// <summary>A made-up picture with a gradient, so the scaling has something to work with.</summary>
    private static string Picture(string folder, string name, int width, int height, Color a, Color b)
    {
        string path = Path.Combine(folder, name);
        using var image = new Bitmap(width, height, PixelFormat.Format24bppRgb);
        using (Graphics g = Graphics.FromImage(image))
        {
            using var back = new LinearGradientBrush(new Rectangle(0, 0, width, height), a, b, 45f);
            g.FillRectangle(back, 0, 0, width, height);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using var plate = new SolidBrush(Color.FromArgb(240, 240, 236));
            using var meal = new SolidBrush(b);
            int size = Math.Min(width, height);
            g.FillEllipse(plate, (width - size * .8f) / 2, (height - size * .8f) / 2, size * .8f, size * .8f);
            g.FillEllipse(meal, (width - size * .5f) / 2, (height - size * .5f) / 2, size * .5f, size * .5f);
        }
        image.Save(path, path.EndsWith(".png", StringComparison.Ordinal) ? ImageFormat.Png : ImageFormat.Jpeg);
        return path;
    }

    private static void Finish(Task task)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while (!task.IsCompleted && watch.ElapsedMilliseconds < 30000) Settle(10);
        Check(task.IsCompleted, "photos were not read in time");
        task.GetAwaiter().GetResult();
        Settle();
    }

    private static void WindowPhotos()
    {
        using var folder = new Folder();
        string large = Picture(folder.Root, "velká.png", 3000, 1500, Color.DarkOrange, Color.Firebrick), small = Picture(folder.Root, "malá.jpg", 640, 800, Color.SeaGreen, Color.Olive);
        string broken = Path.Combine(folder.Root, "text.jpg");
        File.WriteAllText(broken, "this is not a photo");
        byte[] original = File.ReadAllBytes(large);
        long id;
        using (var session = new Session(folder.Root))
        {
            CookbookWorkspace view = session.View;
            Click(view, "CookbookNew");
            Fill(view.Editor!, "Fotogenický");
            // The tests have no Application.Run, whose message loop would bring the continuation back to this thread.
            WindowsFormsSynchronizationContext.AutoInstall = false;
            SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
            Task reading = view.Editor!.Photos.AddFiles([large, broken, small, Path.Combine(folder.Root, "chybí.jpg")]);
            Check(!reading.IsCompleted && view.SaveEditor() is { Length: > 0 } && view.Editor is not null, "a save did not wait for the photos");
            Finish(reading);
            SynchronizationContext.SetSynchronizationContext(null);
            WindowsFormsSynchronizationContext.AutoInstall = true;
            string status = Named<Label>(view.Editor!, "PhotosStatus").Text;
            Check(status.Contains("text.jpg", StringComparison.Ordinal) && status.Contains("chybí.jpg", StringComparison.Ordinal) && !status.Contains("velká", StringComparison.Ordinal), "status: " + status);
            Same("+*,+", view.Editor!.Photos.State, "the first photo is the main one");
            Click(view, "CookbookSave");
            Check(view.Editor is null, view.Message);
            Recipe saved = view.Store.Recipe(view.Store.Recipes().Single().Id)!;
            id = saved.Id;
            Same(2, saved.Photos.Count, "stored photos");
            using (Bitmap image = view.Photos.Full(saved.Photos[0].Id)!) Same(new Size(2048, 1024), image.Size, "reduced photo");
            using (Bitmap image = view.Photos.Full(saved.Photos[1].Id)!) Same(new Size(640, 800), image.Size, "a small photo is not enlarged");
            Same(new Size(480, 240), view.Photos.Thumbnail(saved.Photos[0].Id)!.Size, "preview");
            byte[] stored = view.Store.Photo(saved.Photos[0].Id, thumbnail: false)!;
            Check(stored[0] == 0xFF && stored[1] == 0xD8 && File.ReadAllBytes(large).SequenceEqual(original), "JPEG copy and untouched original");
            Check(Named<PhotoView>(view, "RecipePhoto") is { Visible: true, Text: "1 / 2" }, "photo in the detail");

            using var viewer = new PhotoViewer("Fotogenický", [.. saved.Photos.Select(photo => photo.Id)], view.Photos, new CookbookLook(true)) { Size = new(800, 600) };
            viewer.Show();
            Settle();
            Click(viewer, "PhotoNext");
            Check(viewer.Index == 1 && viewer.Text.EndsWith("2 z 2", StringComparison.Ordinal), "next photo");
            Click(viewer, "PhotoNext");
            Same(0, viewer.Index, "around");
            viewer.Close();
        }
        using (var session = new Session(folder.Root))
        {
            CookbookWorkspace view = session.View;
            view.OpenRecipe(id);
            Click(view, "CookbookEdit");
            PhotoStrip strip = view.Editor!.Photos;
            All(strip).OfType<IconButton>().Where(button => button.Name == "PhotoPrimary").ElementAt(1).PerformClick();
            Check(session.Module.HasUnsavedChanges, "another main photo is a change");
            Click(view, "CookbookSave");
            Recipe saved = view.Store.Recipe(id)!;
            Same("False,True", string.Join(',', saved.Photos.Select(photo => photo.Primary)), "main photo");
            Same(saved.Photos[1].Id, view.Store.Recipes().Single().PhotoId, "photo of the card");

            Click(view, "CookbookEdit");
            All(view.Editor!.Photos).OfType<IconButton>().First(button => button.Name == "PhotoRemove").PerformClick();
            Settle();
            view.AskOverride = _ => DialogResult.No;
            Click(view, "CookbookCancel");
            Same(2, view.Store.Recipe(id)!.Photos.Count, "a cancelled removal");
            Click(view, "CookbookEdit");
            All(view.Editor!.Photos).OfType<IconButton>().First(button => button.Name == "PhotoRemove").PerformClick();
            Settle();
            Click(view, "CookbookSave");
            Same(saved.Photos[1].Id, view.Store.Recipe(id)!.Photos.Single().Id, "removed photo");
        }
    }

    private static void WindowFoods()
    {
        using var folder = new Folder();
        CookbookStore store = Seed(folder.Root);
        for (int i = 0; i < 40; i++)
        {
            FoodItem item = new() { Name = $"Surovina {i:00}", Category = CookbookCatalog.FoodCategories[i % 4].Key, Basis = NutritionBasis.Per100Grams, Values = new(100 + i), Archived = i == 39 };
            Ok(store.SaveFood(item, out string? error), error);
        }
        using var session = new Session(folder.Root);
        CookbookWorkspace view = session.View;
        Navigate(view, "Databáze surovin");
        Check(Named<Label>(view, "CookbookHeading").Text.EndsWith("39 surovin", StringComparison.Ordinal) && view.FoodPage.Shown.Count == 39, "list without the archived item");
        Named<CheckBox>(view, "FoodShowArchived").Checked = true;
        Same(40, view.FoodPage.Shown.Count, "with the archived item");

        Click(view, "CookbookNew");
        Check(view.SaveEditor() is { Length: > 0 }, "an item without a name");
        Named<TextBox>(view.Form!, "FoodName").Text = "Kuřecí prsa";
        Named<TextBox>(view.Form!, "FoodAliases").Text = "kuřecí řízek, prsíčka 1,5 kg";
        Named<ComboBox>(view.Form!, "FoodCategory").SelectedItem = "Drůbež";
        Named<TextBox>(view.Form!, "Nutrition0").Text = "sto";
        Check(view.SaveEditor() is { } wrong && wrong.Contains("Energie", StringComparison.Ordinal) && view.Form is not null, "a value that is not a number");
        Named<TextBox>(view.Form!, "Nutrition0").Text = "110";
        Named<TextBox>(view.Form!, "Nutrition1").Text = "23,1";
        Named<TextBox>(view.Form!, "FoodCup").Text = "0";
        Check(view.SaveEditor() is { } zero && zero.Contains("Hrnek", StringComparison.Ordinal) && view.Form is not null, "a cup without a weight");
        Named<TextBox>(view.Form!, "FoodCup").Text = "140";
        Named<TextBox>(view.Form!, "FoodPiece").Text = "150,5";
        Click(view, "CookbookSave");
        Check(view.Form is null, view.Message);
        FoodItem saved = store.Foods().Single(food => food.Name == "Kuřecí prsa");
        Check(saved is { Category: "poultry", Basis: NutritionBasis.Per100Grams, Values: { Calories: 110, Protein: 23.1, Carbs: null }, Weights: { Cup: 140, Piece: 150.5 } } && saved.Aliases.Count == 2, "stored item");
        Named<TextBox>(view, "FoodSearch").Text = "PRSICKA";
        Same("Kuřecí prsa", view.FoodPage.Shown.Single().Name, "search in the other names");
        Named<TextBox>(view, "FoodSearch").Clear();
        Named<ComboBox>(view, "FoodFilter").SelectedItem = "Drůbež";
        Same(11, view.FoodPage.Shown.Count, "category");

        Ok(store.SaveRecipe(SampleRecipe(saved.Id), out string? problem), problem);
        view.FoodPage.List.SelectedIndex = view.FoodPage.Shown.ToList().FindIndex(food => food.Id == saved.Id);
        view.FoodPage.List.Focus();
        Press(Keys.Enter);
        Settle(150);
        Check(view.Form is FoodEditor { Changed: false }, "Enter opens the item");
        string question = "";
        view.AskOverride = text => { question = text; return DialogResult.Yes; };
        Click(view, "CookbookDelete");
        Check(question.Contains("1 recept", StringComparison.Ordinal) && store.Foods().Count == 40 && view.FoodPage.Visible, "delete: " + question);
    }

    private static void WindowCollections()
    {
        using var folder = new Folder();
        CookbookStore store = Seed(folder.Root);
        using (var session = new Session(folder.Root))
        {
            CookbookWorkspace view = session.View;
            Click(view, "CollectionsEdit");
            Click(view, "CookbookNew");
            Named<TextBox>(view.Form!, "CollectionName").Text = "Na chatu";
            Named<RadioButton>(view.Form!, "CollectionIconsoup").Checked = true;
            Named<RadioButton>(view.Form!, "CollectionColorred").Checked = true;
            Click(view, "CookbookSave");
            Check(view.Form is null, view.Message);
            RecipeCollection added = store.Collections()[^1];
            Same("Na chatu/soup/red", $"{added.Name}/{added.Icon}/{added.Color}", "stored collection");
            Check(All(view).OfType<ModuleNavigationItem>().Any(item => item.Text == "Na chatu"), "sidebar");

            Click(Named<Panel>(view, "CollectionLine" + added.Id), "CollectionUp");
            Settle();
            Same("Na chatu|Protein overload", string.Join('|', store.Collections().TakeLast(2).Select(item => item.Name)), "order");
            Check(!Named<Button>(Named<Panel>(view, "CollectionLine" + store.Collections()[0].Id), "CollectionUp").Enabled, "the first one cannot go up");

            Recipe recipe = SampleRecipe();
            recipe.CollectionIds = [added.Id];
            Ok(store.SaveRecipe(recipe, out string? error), error);
            Click(Named<Panel>(view, "CollectionLine" + added.Id), "CollectionOpen");
            Named<TextBox>(view.Form!, "CollectionName").Text = "Na chalupu";
            Click(view, "CookbookSave");
            Same("Na chalupu", store.Collections().Single(item => item.Id == added.Id).Name, "rename");
            foreach (RecipeCollection collection in store.Collections())
            {
                Click(Named<Panel>(view, "CollectionLine" + collection.Id), "CollectionOpen");
                view.AskOverride = _ => DialogResult.Yes;
                Click(view, "CookbookDelete");
            }
            Check(store.Collections().Count == 0 && store.Recipes().Count == 1, "delete");
        }
        using (var session = new Session(folder.Root))
            Same(5, All(session.View).OfType<ModuleNavigationItem>().Count(), "deleted collections returned");
    }

    private static void WindowNutrition()
    {
        using var folder = new Folder();
        CookbookStore store = Seed(folder.Root);
        FoodItem rice = new() { Name = "Rýže arborio", Aliases = ["rýže"], Basis = NutritionBasis.Per100Grams, Values = new(350, 7, 78) };
        Ok(store.SaveFood(rice, out string? error), error);
        Recipe recipe = new()
        {
            Title = "Rizoto", Servings = 4, PreparedWeight = 1000,
            Ingredients = [new() { Quantity = 400, Unit = "g", Name = "RYZE" }, new() { Quantity = 2, Unit = "ks", Name = "vejce" }, new() { QuantityText = "podle chuti", Name = "sůl" }]
        };
        Ok(store.SaveRecipe(recipe, out error), error);
        using var session = new Session(folder.Root);
        CookbookWorkspace view = session.View;
        view.OpenRecipe(recipe.Id);
        Check(view.Document.Nutrition is null, "a recipe without values shows no table");
        Click(view, "CookbookEdit");
        IngredientRow[] rows = [.. Named<RowList>(view.Editor!, "Ingredients").Rows.OfType<IngredientRow>()];
        Click(rows[0], "IngredientNutrition");
        Check(!view.Editor!.Changed, "opening the values is not a change");
        Named<ComboBox>(rows[0], "IngredientSource").SelectedIndex = (int)NutritionSource.Food;
        Same("Rýže arborio", (Named<ComboBox>(rows[0], "IngredientFood").SelectedItem as FoodItem)?.Name, "offered by the other name");
        Same("Započítá se 1400 kcal.", Named<Label>(rows[0], "IngredientResult").Text, "result of the line");
        Named<TextBox>(rows[0], "IngredientUnit").Text = "hrnek";
        Check(Named<Label>(rows[0], "IngredientResult").Text.EndsWith("nemá hmotnost hrnku.", StringComparison.Ordinal), "unit");
        Named<TextBox>(rows[0], "IngredientUnit").Text = "g";
        Click(rows[1], "IngredientNutrition");
        Named<ComboBox>(rows[1], "IngredientSource").SelectedIndex = (int)NutritionSource.Manual;
        Named<ComboBox>(rows[1], "NutritionBasis").SelectedIndex = 2;
        Named<TextBox>(rows[1], "Nutrition0").Text = "x";
        Check(view.SaveEditor() is { Length: > 0 }, "a wrong value was saved");
        Named<TextBox>(rows[1], "Nutrition0").Text = "75";
        Click(view, "CookbookSave");
        Check(view.Editor is null, view.Message);

        RecipeNutrition nutrition = view.Document.Nutrition!;
        Same((1550.0, 387.5, 155.0, 2), (nutrition.Total.Calories!.Value, nutrition.PerServing!.Calories!.Value, nutrition.Per100Grams!.Calories!.Value, nutrition.IncludedCount), "values");
        string text = view.Document.PlainText();
        Check(text.Contains("Energie (kcal) 388", StringComparison.Ordinal) && text.Contains("Započítáno 2 z 3 surovin. Chybí: sůl.", StringComparison.Ordinal), text);
        Click(view, "CookbookEdit");
        Check(!view.Editor!.Changed, "the stored values opened as a change");
        Click(view, "CookbookCancel");
        Ok(store.DeleteFood(rice.Id, out error), error);
        view.OpenRecipe(recipe.Id);
        Same(1, view.Document.Nutrition!.IncludedCount, "after the food item is gone");
    }

    private static void WindowStarterFoods()
    {
        using var folder = new Folder();
        CookbookStore store = Seed(folder.Root);
        Recipe recipe = new() { Title = "Palačinky", Servings = 4, Ingredients = [new() { Quantity = 250, Unit = "g", Name = "hladké mouky" }, new() { Quantity = 2, Name = "vejce" }] };
        Ok(store.SaveRecipe(recipe, out string? error), error);
        using var session = new Session(folder.Root, starterFoods: true);
        CookbookWorkspace view = session.View;
        Navigate(view, "Databáze surovin");
        Same(543, view.FoodPage.Shown.Count, "food items");
        Check(Named<Label>(view, "CookbookHeading").Text.EndsWith("verze databáze 1", StringComparison.Ordinal), "version of the foods");
        view.OpenRecipe(recipe.Id);
        Click(view, "CookbookEdit");
        IngredientRow[] rows = [.. Named<RowList>(view.Editor!, "Ingredients").Rows.OfType<IngredientRow>()];
        foreach (IngredientRow row in rows)
        {
            Click(row, "IngredientNutrition");
            Named<ComboBox>(row, "IngredientSource").SelectedIndex = (int)NutritionSource.Food;
        }
        ComboBox flour = Named<ComboBox>(rows[0], "IngredientFood"), egg = Named<ComboBox>(rows[1], "IngredientFood");
        Check(flour.SelectedItem is null && flour.Items[0] is FoodItem { Name: "Hladká mouka" }, "the nearest food comes first");
        flour.SelectedIndex = 0;
        Named<TextBox>(rows[0], "IngredientName").Text = "polohrubé mouky";
        // Checked before the open list follows the mouse, which may lie over it.
        flour.DroppedDown = true;
        Check(flour.Items[0] is FoodItem { Name: "Polohrubá mouka" } && flour.SelectedItem is FoodItem { Name: "Hladká mouka" }, "a new order keeps the choice");
        flour.DroppedDown = false;
        Same("Vejce", (egg.SelectedItem as FoodItem)?.Name, "the same name is chosen");
        Same("Započítá se 136 kcal.", Named<Label>(rows[1], "IngredientResult").Text, "eggs by the piece");
        Named<TextBox>(rows[0], "IngredientQuantity").Text = "1 1/2";
        Named<TextBox>(rows[0], "IngredientUnit").Text = "hrnku";
        string result = Named<Label>(rows[0], "IngredientResult").Text;
        Check(result.StartsWith("Započítá se jako 188 g, ", StringComparison.Ordinal), "cups: " + result);
        Click(view, "CookbookSave");
        Check(store.Recipe(recipe.Id)!.Ingredients[0] is { Quantity: 1.5, Unit: "hrnku" }, "a fraction is stored as a number");
    }

    /// <summary>Made-up photos, food items and nutrition for the pictures.</summary>
    private static void DemoContent(CookbookStore store, string root)
    {
        FoodItem F(string name, string category, NutritionValues values, NutritionBasis basis = NutritionBasis.Per100Grams, string aliases = "", bool archived = false)
        {
            var food = new FoodItem { Name = name, Category = category, Values = values, Basis = basis, Aliases = [.. aliases.Split(',', StringSplitOptions.RemoveEmptyEntries)], Archived = archived };
            Ok(store.SaveFood(food, out string? error), error);
            return food;
        }
        FoodItem rice = F("Rýže arborio", "rice", new(349, 6.8, 78, .2, .6, .2, 1.4, .01), aliases: "rýže na rizoto"), butter = F("Máslo", "dairy", new(745, .7, .7, .7, 82, 55, 0, .02)),
            parmesan = F("Parmazán", "cheese", new(402, 32, 0, 0, 30, 20, 0, 1.6), aliases: "parmezán,Parmigiano Reggiano"), champignon = F("Žampiony", "mushroom", new(24, 2.7, .6, .4, .3, .1, 1.5, .01));
        F("Olivový olej", "oil", new(824, 0, 0, 0, 91.6, 13), NutritionBasis.Per100Milliliters);
        F("Kuřecí prsa", "poultry", new(110, 23, 0, 0, 1.8, .5, 0, .15), aliases: "kuřecí řízek");
        F("Vejce", "egg", new(75, 6.3, .4, .2, 5.3, 1.6, 0, .18), NutritionBasis.PerPiece);
        F("Červená čočka", "legume", new(345, 24, 56, 2, 1.5, .2, 11));
        F("Mrkev", "vegetable", new(35, .6, 6.8, 4.7, .3), archived: true);

        (string Title, Color A, Color B)[] photos = [("Rizoto s houbami", Color.FromArgb(94, 74, 52), Color.FromArgb(226, 193, 128)), ("Křupavé kuře z airfryeru", Color.FromArgb(60, 70, 66), Color.FromArgb(203, 110, 44)),
            ("Čočkový salát s fetou", Color.FromArgb(178, 192, 170), Color.FromArgb(96, 130, 66)), ("Tvarohové lívance", Color.FromArgb(120, 148, 176), Color.FromArgb(232, 190, 130))];
        foreach ((string title, Color a, Color b) in photos)
        {
            Recipe recipe = store.Recipe(store.Recipes().Single(item => item.Title == title).Id)!;
            for (int i = 0; i < (title.StartsWith("Rizoto", StringComparison.Ordinal) ? 3 : 1); i++)
            {
                (PhotoImage? image, string? problem) = Task.Run(() => PhotoImport.ReadAsync(Picture(root, $"demo{i}.jpg", 1600, 1100, i % 2 == 0 ? a : b, i % 2 == 0 ? b : a), CancellationToken.None)).GetAwaiter().GetResult();
                Check(image is not null, "demo photo: " + problem);
                recipe.Photos.Add(new RecipePhoto { NewImage = image });
            }
            if (title.StartsWith("Rizoto", StringComparison.Ordinal))
            {
                foreach ((string name, FoodItem food) in new[] { ("rýže arborio", rice), ("máslo", butter), ("parmazán", parmesan), ("žampiony", champignon) })
                {
                    Ingredient item = recipe.Ingredients.Single(line => line.Name == name);
                    (item.Source, item.FoodId) = (NutritionSource.Food, food.Id);
                }
                Ingredient broth = recipe.Ingredients[1];
                (broth.Source, broth.ManualBasis, broth.ManualValues) = (NutritionSource.Manual, NutritionBasis.Per100Milliliters, new(4, .2, .6, .3, .1, null, null, .8));
            }
            Ok(store.SaveRecipe(recipe, out string? error), error);
        }
    }
}
