using System.Diagnostics;
using System.Drawing.Imaging;
using RadimHub.Contracts;
using RadimHub.Controls;
using RadimHub.Core;
using RadimHub.Modules.Cookbook;
using RadimHub.Modules.Cookbook.Data;
using RadimHub.Modules.Cookbook.UI;
using RadimHub.Modules.Rozcestnik;
using RadimHub.Shell;
using RadimHub.Shell.UI;

/// <summary>CB-B: the Cookbook window in the Shell over an isolated profile.</summary>
internal static partial class CookbookTests
{
    private static void RegisterWindow(Action<string, Action> run, string? screenshots)
    {
        run("CB-B: Shell – active card in Katalogy a sbírky with its identity, a new cookbook opens empty, tab close and reopen", Registration);
        run("CB-B: a recipe written in the window is saved, shown, edited, survives a restart and is deleted", WriteRecipe);
        run("CB-B: list – sidebar filters, search without accents, tag and empty results", ListFilters);
        run("CB-B: detail – portions change the quantities only on the screen", DetailPortions);
        run("CB-B: editor – section headings, order, Enter, blank rows, exact numbers and invalid values", EditorRows);
        run("CB-B: unsaved recipe – leaving asks, a restore waits, a failed save keeps the form", UnsavedRecipe);
        run("CB-B: a damaged cookbook shows the reason and allows no change", DamagedWindow);
        run("CB-B: layout – nothing leaves its page at common and minimum size with long names", WindowLayout);
        RegisterContent(run);
        run("CB-D: cooking mode – steps, marks, chosen servings, keyboard and the return to the detail", CookingMode);
        run("CB-B: a change of the theme adds no horizontal scroll bar", ThemeScrollBars);
        run("CB-B: layout – the same at the scale of 150 %", () => AtScale(1.5f, WindowLayout));
        if (screenshots is null) return;
        run("CB-B: captures", () => Captures(screenshots));
        run("CB-B: captures at the scale of 150 %", () => AtScale(1.5f, () => Captures(screenshots)));
    }

    // ---- Session ---------------------------------------------------------------------------------------------------

    private static IEnumerable<Control> All(Control root) => root.Controls.Cast<Control>().SelectMany(child => All(child).Prepend(child));
    private static T Named<T>(Control root, string name) where T : Control =>
        All(root).OfType<T>().FirstOrDefault(control => control.Name == name) ?? throw new InvalidOperationException("Missing control " + name);
    private static void Click(Control root, string name) { Named<Button>(root, name).PerformClick(); Application.DoEvents(); }

    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern nint GetFocus();
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool PostMessageW(nint window, int message, nint key, nint data);

    /// <summary>
    /// Presses keys in the focused control of the tested window. SendKeys would write into the window in front of the whole
    /// system, which is another application when the tests run in the background.
    /// </summary>
    private static void Press(params Keys[] keys)
    {
        foreach (Keys key in keys)
        {
            nint focused = GetFocus();
            Check(focused != 0, "no focused control for " + key);
            PostMessageW(focused, 0x0100, (nint)key, 1);
            PostMessageW(focused, 0x0101, (nint)key, 1);
            Application.DoEvents();
        }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool PrintWindow(nint window, nint target, uint flags);

    /// <summary>The DPI of the system replaced in this process; the native text of the inputs keeps its size.</summary>
    private static void AtScale(float scale, Action test)
    {
        using var scaled = new RadimNexusTests.ScaledSystem(scale);
        test();
    }

    /// <summary>The smallest window. A replaced DPI does not run the automatic scaling of the Shell, so its minimum is scaled here.</summary>
    private static Size Smallest(Form form)
    {
        Size logical = new(840, 600), scaled = form.LogicalToDeviceUnits(logical);
        return form.MinimumSize == logical ? scaled : form.MinimumSize;
    }

    private static void Settle(int milliseconds = 60)
    {
        var watch = Stopwatch.StartNew();
        do { Application.DoEvents(); Thread.Sleep(5); } while (watch.ElapsedMilliseconds < milliseconds);
    }

    /// <summary>The Shell with Cookbook over a temporary data root.</summary>
    private sealed class Session : IDisposable
    {
        private readonly TaskService _tasks = new();
        private readonly RozcestnikModule _links;
        private readonly ModuleHost _host;
        internal CookbookModule Module { get; }
        internal MainForm Form { get; }
        internal CookbookWorkspace View => Module.Workspace!;

        internal Session(string root, Size? size = null, bool open = true, bool starterFoods = false)
        {
            Module = new() { StarterFoods = starterFoods };
            string links = Path.Combine(root, "links.json");
            if (!File.Exists(links)) RozcestnikIntegrationTests.CreateFile(links);
            _links = new RozcestnikModule(links);
            _host = new ModuleHost([_links, Module], new(root), _tasks);
            Form = new MainForm(_host, _tasks, new(Path.Combine(root, "shell"))) { StartPosition = FormStartPosition.Manual, Location = Point.Empty };
            Form.Show();
            Form.Size = size ?? new Size(1280, 860);
            Settle();
            if (open) { Form.OpenModule(CookbookModule.Id); Settle(); }
        }

        public void Dispose()
        {
            if (!Form.IsDisposed)
            {
                Module.DiscardForAppClose();
                Form.Close();
                var watch = Stopwatch.StartNew();
                while (!Form.IsDisposed && watch.ElapsedMilliseconds < 15000) Settle(20);
                Check(Form.IsDisposed, "the Shell did not close");
            }
            _host.Dispose();
            _links.Dispose();
            Module.Dispose();
            _tasks.Dispose();
        }
    }

    private static CookbookStore Seed(string root)
    {
        var store = new CookbookStore(Path.Combine(root, "Modules", CookbookModule.Id));
        Check(store.Open(out string? error), "seed: " + error);
        return store;
    }

    // ---- Tests -----------------------------------------------------------------------------------------------------

    private static void Registration()
    {
        using var folder = new Folder();
        using var session = new Session(folder.Root, open: false);
        HubHome home = All(session.Form).OfType<HubHome>().Single();
        ModuleCard card = home.Cards.Single(item => item.Module.Id == CookbookModule.Id);
        Same("Cookbook|Recepty, suroviny a režim vaření.", card.Module.Name + "|" + card.Module.Description, "card");
        Check(card.VisualProfile is { Icon: HubIcon.Cookbook, Artwork: ModuleArtwork.CookingPot } && card.VisualProfile.Accent == Color.FromArgb(0x46, 0xCF, 0x74) &&
            card.VisualProfile.LightAccent == Color.FromArgb(0x1B, 0x7F, 0x36), "identity");
        Check(home.PlannedCards.All(item => item.Module.Id is not ("Cookbook" or "MyCookbook")), "the placeholder is still there");
        Check(home.Controls.OfType<Label>().Any(label => label.Visible && label.Text == "Katalogy a sbírky"), "group on Home");

        card.PerformClick();
        Settle();
        Check(session.Form.ActiveModuleId == CookbookModule.Id, "the card did not open Cookbook");
        Check(Named<Label>(session.View, "CookbookEmpty") is { Visible: true } empty && empty.Text.Contains("Nový recept", StringComparison.Ordinal), "empty cookbook");
        Same(11, All(session.View).OfType<ModuleNavigationItem>().Count(), "four views, the food database and six collections in the sidebar");
        Task<bool> closing = session.Form.CloseModulesAsync([CookbookModule.Id]);
        while (!closing.IsCompleted) Settle(10);
        Check(closing.Result && session.Module.Workspace is null, "the tab did not close");
        session.Form.OpenModule(CookbookModule.Id);
        Settle();
        Same(0, session.View.Grid.Cards.Count, "reopened");
    }

    private static void Fill(RecipeEditor editor, string title)
    {
        Named<TextBox>(editor, "RecipeTitle").Text = title;
        Named<TextBox>(editor, "RecipeDescription").Text = "Rychlá večeře.";
        Named<TextBox>(editor, "RecipeServings").Text = "4";
        Named<TextBox>(editor, "RecipePrep").Text = "10";
        Named<TextBox>(editor, "RecipeCook").Text = "25";
        Named<TextBox>(editor, "RecipeWeight").Text = "1200,5";
        Named<TextBox>(editor, "RecipeTags").Text = "večeře, rychlé; Večeře";
        Named<ComboBox>(editor, "RecipeStatus").SelectedIndex = (int)RecipeStatus.Favorite;
        All(editor).OfType<FluentCheckBox>().First().Checked = true;
        Write(Named<RowList>(editor, "Ingredients").Rows[0], "250", "g", "rýže", "krátkozrnná");
        Named<TextBox>(Named<RowList>(editor, "Steps").Rows[0], "StepText").Text = "Rýži propláchnout.";
    }

    private static void Write(Control row, params string[] texts)
    {
        string[] names = ["IngredientQuantity", "IngredientUnit", "IngredientName", "IngredientNote"];
        for (int i = 0; i < texts.Length; i++) Named<TextBox>(row, names[i]).Text = texts[i];
    }

    private static void WriteRecipe()
    {
        using var folder = new Folder();
        using (var session = new Session(folder.Root))
        {
            Click(session.View, "CookbookNew");
            Check(session.View.Editor is { Changed: false } && !session.Module.HasUnsavedChanges, "a new form counts as changed");
            Fill(session.View.Editor!, "Rizoto");
            Check(session.Module.HasUnsavedChanges, "a written form does not count as changed");
            Click(session.View, "CookbookSave");
            Check(session.View.Editor is null && session.View.Document.Visible && session.View.Message == "Uloženo.", "saved recipe is not shown: " + session.View.Message);
            Check(session.View.Document.PlainText().Contains("250 g rýže, krátkozrnná", StringComparison.Ordinal), session.View.Document.PlainText());
        }
        using (var session = new Session(folder.Root))
        {
            RecipeCard card = session.View.Grid.Cards.Single();
            Same("Rizoto|večeře,rychlé|Favorite|35", $"{card.Recipe.Title}|{string.Join(',', card.Recipe.Tags)}|{card.Recipe.Status}|{card.Recipe.TotalMinutes}", "card after a restart");
            card.PerformClick();
            Settle();
            Recipe stored = session.View.Store.Recipe(card.Recipe.Id)!;
            Same("1200.5/1/1/1", string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{stored.PreparedWeight}/{stored.CollectionIds.Count}/{stored.Ingredients.Count}/{stored.Steps.Count}"), "stored recipe");
            Click(session.View, "CookbookEdit");
            Check(!session.Module.HasUnsavedChanges, "opening the form changed the recipe");
            Named<TextBox>(session.View.Editor!, "RecipeTitle").Text = "Rizoto s houbami";
            Click(session.View, "CookbookSave");
            Same("Rizoto s houbami", session.View.Document.AccessibleName, "title after an edit");

            session.View.AskOverride = _ => DialogResult.No;
            Click(session.View, "CookbookDelete");
            Same(1, session.View.Store.Recipes().Count, "a refused delete");
            string? question = null;
            session.View.AskOverride = text => { question = text; return DialogResult.Yes; };
            Click(session.View, "CookbookDelete");
            Check(question!.Contains("Rizoto s houbami", StringComparison.Ordinal) && session.View.Store.Recipes().Count == 0 && session.View.Grid.Cards.Count == 0, "delete");
        }
    }

    private static void ListFilters()
    {
        using var folder = new Folder();
        Fill(Seed(folder.Root), i => Image((byte)i));
        using var session = new Session(folder.Root);
        CookbookWorkspace view = session.View;
        Same(20, view.Grid.Cards.Count, "all");
        void Filter(string text) { All(view).OfType<ModuleNavigationItem>().Single(item => item.Text == text).PerformClick(); Settle(); }
        Filter("Oblíbené");
        Check(view.Grid.Cards.Count == 6 && view.Grid.Cards.All(card => card.Recipe.Status == RecipeStatus.Favorite), "favourites");
        Filter("Airfryer");
        Same(4, view.Grid.Cards.Count, "collection");
        Filter("Všechny recepty");
        var search = Named<TextBox>(view, "CookbookSearch");
        search.Text = "cockova POLEVKA";
        Same(4, view.Grid.Cards.Count, "search");
        var tag = Named<ComboBox>(view, "CookbookTag");
        Same("Všechny štítky|rychlé|víkend", string.Join('|', tag.Items.Cast<string>()), "tags");
        tag.SelectedIndex = 1;
        Same(2, view.Grid.Cards.Count, "search and tag");
        search.Text = "neexistuje";
        Check(view.Grid.Cards.Count == 0 && Named<Label>(view, "CookbookEmpty") is { Visible: true, Text: "Hledání neodpovídá žádný recept." }, "no result");
    }

    private static void DetailPortions()
    {
        using var folder = new Folder();
        CookbookStore store = Seed(folder.Root);
        Recipe recipe = SampleRecipe();
        Ok(store.SaveRecipe(recipe, out string? error), error);
        using var session = new Session(folder.Root);
        RecipeDocument document = session.View.Document;
        session.View.OpenRecipe(recipe.Id);
        Settle();
        Same("4 porce", Named<Label>(document, "PortionsValue").Text, "servings of the recipe");
        Click(document, "PortionsMore"); Click(document, "PortionsMore");
        string text = document.PlainText();
        Check(text.Contains("900 g kuřecí prsa, na kostky", StringComparison.Ordinal) && text.Contains("podle chuti sůl", StringComparison.Ordinal) &&
            text.Contains("3 ks vejce", StringComparison.Ordinal) && text.Contains("1. Maso osmahnout. Tip: Nepřeplnit pánev.", StringComparison.Ordinal), text);
        Same(600, store.Recipe(recipe.Id)!.Ingredients[0].Quantity, "the stored recipe changed");
        Same("Původně 4", Named<Button>(document, "PortionsReset").Text, "reset");
        Click(document, "PortionsReset");
        Check(document.PlainText().Contains("600 g kuřecí prsa", StringComparison.Ordinal) && !Named<Button>(document, "PortionsReset").Visible, "reset");
        for (int i = 0; i < 6; i++) Click(document, "PortionsLess");
        Same(1, document.Portions.Target, "lower limit");
    }

    private static void EditorRows()
    {
        using var folder = new Folder();
        CookbookStore store = Seed(folder.Root);
        Recipe recipe = SampleRecipe();
        recipe.Ingredients[0].Quantity = 0.3333;
        Ok(store.SaveRecipe(recipe, out string? error), error);
        using var session = new Session(folder.Root);
        CookbookWorkspace view = session.View;
        view.OpenRecipe(recipe.Id);
        Click(view, "CookbookEdit");
        var list = Named<RowList>(view.Editor!, "Ingredients");
        // Maso, 1 line, Omáčka, 2 lines, an empty heading that ends the section, 1 line.
        Same("SISIISI", string.Concat(list.Rows.Select(row => row is SectionRow ? "S" : "I")), "rows");
        Same("0,3333", Named<TextBox>(list.Rows[1], "IngredientQuantity").Text, "exact number");
        Click(list.Rows[1], ButtonOf(list.Rows[1], "Posunout dolů"));
        Check(list.Rows[1] is SectionRow && list.Rows[2] is IngredientRow, "move down");
        Click(list.Rows[2], ButtonOf(list.Rows[2], "Posunout nahoru"));
        Click(list.Rows[3], ButtonOf(list.Rows[3], "Odebrat"));
        Click(view.Editor!, "IngredientsAdd");
        Same(7, list.Rows.Count, "added row");
        Click(view, "CookbookSave");
        Recipe saved = store.Recipe(recipe.Id)!;
        Same("Maso:kuřecí prsa|Omáčka:hrst čerstvých bylinek|:vejce", string.Join('|', saved.Ingredients.Select(item => item.Section + ":" + item.Name)), "saved lines");
        Check(saved.Ingredients[0].Quantity == 0.3333 && saved.Ingredients[2] is { Source: NutritionSource.Manual, ManualValues.Calories: 75 }, "an edit lost the number or the nutrition");

        Click(view, "CookbookEdit");
        RecipeEditor editor = view.Editor!;
        foreach ((string box, string text) in new[] { ("RecipeTitle", " "), ("RecipeServings", "0"), ("RecipePrep", "půl hodiny"), ("RecipeWeight", "0") })
        {
            var input = Named<FluentTextBox>(editor, box);
            string before = input.Text;
            input.Text = text;
            Check(view.SaveEditor() is { Length: > 0 } problem && view.Message == problem && input.InvalidInput && view.Editor == editor, "accepted " + box);
            input.Text = before;
        }
        Check(view.SaveEditor() is null, "the corrected form was refused: " + view.Message);
    }

    /// <summary>The order buttons have no name of their own; gives the found one a name for the click.</summary>
    private static string ButtonOf(Control row, string label)
    {
        Button button = row.Controls.OfType<Button>().Single(item => item.AccessibleName == label);
        return button.Name = "Row" + label;
    }

    private static void UnsavedRecipe()
    {
        using var folder = new Folder();
        using var session = new Session(folder.Root);
        CookbookWorkspace view = session.View;
        Click(view, "CookbookNew");
        Fill(view.Editor!, "Rozepsaný");
        int asked = 0;
        DialogResult answer = DialogResult.Cancel;
        view.AskOverride = _ => { asked++; return answer; };
        Click(view, "CookbookCancel");
        Check(asked == 1 && view.Editor is not null, "cancel must keep the form");
        Check(session.Module.PrepareCloseAsync().Result is { Length: > 0 } && session.Module.TryFreezeForRestore() is null, "tab or restore ignored the unsaved recipe");

        view.Store.FailNextWrite = () => new IOException("plný disk");
        answer = DialogResult.Yes;
        Click(view, "CookbookCancel");
        Check(view.Editor is not null && view.Message.Contains("plný disk", StringComparison.Ordinal), "a failed save closed the form");
        Check(session.Module.SaveForAppClose() is null && view.Store.Recipes().Single().Title == "Rozepsaný", "save on exit");
        using (IDisposable? freeze = session.Module.TryFreezeForRestore()) Check(freeze is not null && !view.Enabled, "freeze");
        Check(view.Enabled, "thaw");

        Click(view, "CookbookEdit");
        Named<TextBox>(view.Editor!, "RecipeTitle").Text = "Zahozený";
        answer = DialogResult.No;
        Click(view, "CookbookCancel");
        Check(view.Editor is null && view.Document.Visible && view.Store.Recipes().Single().Title == "Rozepsaný", "discard must return to the recipe");
        Click(view, "CookbookBack");
        Check(view.Grid.Visible && view.Grid.Cards.Single().Focused, "back to the list");
    }

    private static void DamagedWindow()
    {
        using var folder = new Folder();
        string path = Seed(folder.Root).FilePath;
        File.WriteAllText(path, "This is not a database. " + new string('x', 5000));
        using var session = new Session(folder.Root);
        Check(Named<Label>(session.View, "CookbookEmpty") is { Visible: true } reason && reason.Text.Contains(path, StringComparison.Ordinal), "reason");
        Check(!Named<Button>(session.View, "CookbookNew").Enabled, "a damaged cookbook accepts a new recipe");
    }

    private static void CookingMode()
    {
        using var folder = new Folder();
        CookbookStore store = Seed(folder.Root);
        Recipe recipe = SampleRecipe(), plain = new() { Title = "Bez postupu" };
        recipe.Steps.Add(new() { Section = "Servírování", Text = "Ozdobit bylinkami." });
        Ok(store.SaveRecipe(recipe, out string? error) && store.SaveRecipe(plain, out error), error);
        using var session = new Session(folder.Root);
        CookbookWorkspace view = session.View;
        view.OpenRecipe(plain.Id);
        Settle();
        Check(!Named<Button>(view, "CookbookCook").Visible, "a recipe without steps must not offer cooking");

        view.OpenRecipe(recipe.Id);
        Settle();
        Click(view.Document, "PortionsMore"); // 4 -> 5
        Click(view, "CookbookCook");
        CookingView cooking = view.Cooking;
        Check(cooking.Visible && cooking.Bounds == view.ClientRectangle && !Named<Control>(view, "CookbookNavigation").Visible && !view.Document.Visible, "the mode does not cover the module");
        string Text(string name) => Named<DrawnPage>(cooking, name).PlainText();
        Check(Text("CookingIngredients").Contains("750 g kuřecí prsa", StringComparison.Ordinal) && Text("CookingIngredients").StartsWith("5 porcí", StringComparison.Ordinal), "servings: " + Text("CookingIngredients"));
        Check(Text("CookingStep").Contains("Maso osmahnout.", StringComparison.Ordinal) && Text("CookingStep").Contains("Nepřeplnit pánev.", StringComparison.Ordinal), "first step");
        Check(!Named<Button>(cooking, "CookingPrevious").Enabled && cooking.State == "Krok 1 z 3" && Named<Button>(cooking, "CookingDone").Focused, "start: " + cooking.State);

        // Forward without a mark, back by the keyboard, then finishing everything.
        Press(Keys.Right, Keys.Right);
        Settle();
        Check(cooking.Current == 2 && !Named<Button>(cooking, "CookingNext").Enabled && !cooking.Finished.Contains(true), "right arrow: " + cooking.Current);
        Press(Keys.Left);
        Settle();
        Same(1, cooking.Current, "left arrow");
        Click(cooking, "CookingDone");
        Check(cooking.Current == 2 && cooking.Finished[1] && cooking.State == "Krok 3 z 3  ·  hotovo 1", "done goes on: " + cooking.State);
        Click(cooking, "CookingDone");
        Same(0, cooking.Current, "after the last step the skipped one");

        // Leaving and coming back continues; other servings are taken over.
        Press(Keys.Escape);
        Settle();
        Check(!cooking.Visible && view.Document.Visible && Named<Button>(view, "CookbookCook").Focused && view.Document.Stepper.Value == 5, "back in the detail");
        Click(view.Document, "PortionsMore");
        Click(view, "CookbookCook");
        Check(cooking.Finished.SequenceEqual([false, true, true]) && Text("CookingIngredients").Contains("900 g kuřecí prsa", StringComparison.Ordinal), "the cooking did not continue");
        Click(cooking, "CookingDone");
        Check(cooking.State.StartsWith("Všechny kroky jsou hotové", StringComparison.Ordinal) && Named<Button>(cooking, "CookingDone").Text == "Vrátit krok", "all done: " + cooking.State);
        Click(cooking, "CookingDone");
        Check(cooking.Finished.SequenceEqual([false, true, true]) && cooking.Current == 0, "a mark can be taken back");
        Click(cooking, "CookingNext");
        Same(1, cooking.Current, "next");
        Click(cooking, "CookingClose");
        Recipe stored = store.Recipe(recipe.Id)!;
        Check(!session.Module.HasUnsavedChanges && stored.Servings == 4 && stored.Modified == recipe.Modified && view.Document.Visible, "cooking changed the recipe");

        view.OpenRecipe(recipe.Id);
        Settle();
        Click(view, "CookbookCook");
        Check(cooking.Current == 0 && !cooking.Finished.Contains(true), "a newly opened recipe starts again");
    }

    private const string LongName = "Pomalu pečená vepřová plec s kořenovou zeleninou, bramborovým pyré a omáčkou z tmavého piva podle babičky";

    private static void WindowLayout()
    {
        using var folder = new Folder();
        CookbookStore store = Seed(folder.Root);
        Fill(store, i => Image((byte)i));
        Recipe recipe = SampleRecipe();
        recipe.Title = LongName;
        recipe.Tags = [.. Enumerable.Range(1, 12).Select(i => "dlouhý štítek číslo " + i)];
        recipe.Steps.Insert(1, new() { Section = LongName, Text = string.Join(' ', Enumerable.Repeat(LongName, 12)), Tip = LongName });
        recipe.Ingredients.Add(new() { Quantity = 1234567.25, Unit = "polévkových lžic", Name = LongName, Note = LongName });
        Ok(store.SaveRecipe(recipe, out string? error), error);
        using var session = new Session(folder.Root);
        foreach (Size size in new[] { session.Form.LogicalToDeviceUnits(new Size(1600, 1000)), session.Form.LogicalToDeviceUnits(new Size(1280, 860)), Smallest(session.Form), session.Form.MinimumSize }.Distinct())
        {
            session.Form.Size = size;
            Settle();
            CookbookWorkspace view = session.View;
            void Inside(string state)
            {
                foreach (Control control in All(view).Where(control => control.Visible && control.Parent is not RecipeGrid && control.Parent!.Visible))
                    Check(control.Left >= 0 && control.Right <= control.Parent!.ClientSize.Width && control.Height > 0,
                        $"{control.GetType().Name} {control.Name} {control.Bounds} leaves {control.Parent!.GetType().Name} {control.Parent.ClientSize} ({state}, {size})");
                foreach (Control parent in new Control[] { view, view.Cooking })
                {
                    Control[] shown = [.. parent.Controls.Cast<Control>().Where(control => control.Visible)];
                    foreach ((Control a, Control b) in shown.SelectMany((a, i) => shown.Skip(i + 1).Select(b => (a, b))))
                        Check(!a.Bounds.IntersectsWith(b.Bounds), $"{a.Name} {a.Bounds} covers {b.Name} {b.Bounds} ({state}, {size})");
                }
                foreach (ComboBox box in All(view).OfType<ComboBox>().Where(box => box.Visible))
                    Check(box.Height == box.LogicalToDeviceUnits(ControlTokens.Height) && box.Bottom <= box.Parent!.ClientSize.Height, $"{box.Name} {box.Bounds} is cut ({state}, {size})");
                foreach (PageBody page in All(view).OfType<PageBody>().Where(page => page.Visible)) Check(!page.HorizontalScroll.Visible, "horizontal scroll bar, " + state);
            }
            RecipeCard[] cards = [.. view.Grid.Cards];
            Check(cards.All(card => card.Right <= view.Grid.ClientSize.Width && card.Width >= 200) && !view.Grid.HorizontalScroll.Visible, "cards at " + size);
            Check(cards.SelectMany((a, i) => cards.Skip(i + 1).Select(b => (a, b))).All(pair => !pair.a.Bounds.IntersectsWith(pair.b.Bounds)), "cards overlap at " + size);
            Inside("list");
            string csv = Path.Combine(folder.Root, "import.csv");
            File.WriteAllText(csv, ImportHeader + $"\n{LongName};recept;;;;;;;;;;;;;{LongName}\n;surovina;;1;g;x;;{LongName}");
            view.ImportFrom(csv);
            Settle();
            Inside("import");
            File.WriteAllText(csv, ImportHeader + $"\n{LongName};recept;;;;;;;;;;;{LongName};;");
            view.ImportFrom(csv);
            Settle();
            Inside("import with errors");
            Click(view, "CookbookCancel");
            FluentTextBox search = Named<FluentTextBox>(view, "CookbookSearch");
            Same(Math.Min(view.LogicalToDeviceUnits(220), (view.Width - view.LogicalToDeviceUnits(ModuleLayoutTokens.SidebarWidth + 48)) * 2 / 5), Named<ComboBox>(view, "CookbookTag").Width, "the tag box keeps an old width at " + size);
            Check(search.Height == Named<ComboBox>(view, "CookbookTag").Height, "search and tags have different heights");
            view.OpenRecipe(recipe.Id);
            Settle();
            Inside("detail");
            Check(view.Document.Height == view.Document.HeightFor(view.Document.Width), "the detail is cut");
            Click(view, "CookbookCook");
            for (int step = 0; step < recipe.Steps.Count; step++, Click(view.Cooking, "CookingNext")) Inside("cooking, step " + (step + 1));
            Click(view.Cooking, "CookingClose");
            Click(view, "CookbookEdit");
            Inside("editor");
            // Both kinds of nutrition values opened under their lines.
            IngredientRow[] rows = [.. Named<RowList>(view.Editor!, "Ingredients").Rows.OfType<IngredientRow>()];
            foreach ((IngredientRow row, NutritionSource source) in new[] { (rows[0], NutritionSource.Food), (rows[1], NutritionSource.Manual) })
            {
                Click(row, "IngredientNutrition");
                Named<ComboBox>(row, "IngredientSource").SelectedIndex = (int)source;
            }
            Settle();
            Inside("nutrition in the editor");
            Check(rows.All(row => Named<FluentTextBox>(row, "IngredientName").Width >= view.LogicalToDeviceUnits(120)), "no room for the ingredient name at " + size);
            view.AskOverride = _ => DialogResult.No;
            Click(view, "CookbookCancel");
            Click(view, "CookbookBack");
            Navigate(view, "Databáze surovin");
            Inside("foods");
            Click(view, "CookbookNew");
            Inside("food form");
            Click(view, "CookbookCancel");
            Click(view, "CollectionsEdit");
            Inside("collections");
            Click(view, "CookbookNew");
            Inside("collection form");
            Click(view, "CookbookCancel");
            Navigate(view, "Všechny recepty");
        }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern int GetWindowLongW(nint window, int index);

    private static void ThemeScrollBars()
    {
        using var folder = new Folder();
        CookbookStore store = Seed(folder.Root);
        Demo(store);
        using var session = new Session(folder.Root);
        CookbookWorkspace view = session.View;
        session.Form.Size = new Size(1280, 860);
        void None(string state)
        {
            Settle();
            // The native style: HorizontalScroll.Visible stays false even when Windows shows the bar.
            foreach (ScrollableControl page in All(view).OfType<ScrollableControl>().Where(page => page is PageBody or RecipeGrid && page.IsHandleCreated))
                Check((GetWindowLongW(page.Handle, -16) & 0x100000) == 0, $"horizontal scroll bar in {page.Name}, {state}");
        }
        foreach (HubTheme theme in new[] { HubTheme.Light, HubTheme.Dark })
        {
            session.Form.SetTheme(theme);
            None("list, " + theme);
            view.OpenRecipe(view.Grid.Cards[0].Recipe.Id);
            None("detail, " + theme);
            Click(view, "CookbookBack");
            None("back in the list, " + theme);
        }
    }

    // ---- Captures --------------------------------------------------------------------------------------------------

    /// <summary>Made-up recipes for the pictures.</summary>
    private static void Demo(CookbookStore store)
    {
        long[] c = [.. store.Collections().Select(item => item.Id)];
        void Add(string title, string description, int servings, int prep, int cook, RecipeStatus status, long collection, string tags, Ingredient[]? items = null, RecipeStep[]? steps = null, string notes = "") =>
            Ok(store.SaveRecipe(new Recipe
            {
                Title = title, Description = description, Servings = servings, PrepMinutes = prep, CookMinutes = cook, Status = status, CollectionIds = collection == 0 ? [] : [collection],
                Tags = [.. tags.Split(',')], Ingredients = [.. items ?? []], Steps = [.. steps ?? []], Notes = notes, PreparedWeight = items is null ? null : 1400
            }, out string? error), error);
        Ingredient I(string section, double? quantity, string unit, string name, string note = "", string text = "") => new() { Section = section, Quantity = quantity, QuantityText = text, Unit = unit, Name = name, Note = note };
        Add("Rizoto s houbami", "Krémové rizoto z rýžovaru, bez neustálého míchání.", 4, 15, 35, RecipeStatus.Favorite, c[0], "večeře,bezmasé",
        [
            I("", 320, "g", "rýže arborio"), I("", 1.2, "l", "zeleninový vývar", "horký"), I("", 2, "ks", "šalotka", "nadrobno"), I("", 2, "stroužky", "česnek"),
            I("Houby", 300, "g", "žampiony", "na plátky"), I("Houby", 20, "g", "sušené hřiby", "předem namočené"), I("Houby", 1.5, "lžíce", "olivový olej"),
            I("Na dokončení", 50, "g", "máslo"), I("Na dokončení", 80, "g", "parmazán", "najemno"), I("Na dokončení", null, "", "sůl a pepř", text: "podle chuti")
        ],
        [
            new() { Section = "Houby", Text = "Žampiony osmahněte na oleji dozlatova. Přidejte namočené hřiby a ještě 2 minuty restujte.", Tip = "Neplňte pánev najednou, houby by se dusily." },
            new() { Section = "Rizoto", Text = "V rýžovaru zpěňte šalotku s česnekem, vsypte rýži a minutu míchejte." },
            new() { Section = "Rizoto", Text = "Zalijte horkým vývarem, zavřete a vařte 25 minut. V polovině jednou promíchejte." },
            new() { Section = "Rizoto", Text = "Vmíchejte houby, máslo a parmazán. Dochuťte a nechte 3 minuty odpočinout.", Tip = "Je-li rizoto moc husté, přidejte naběračku vývaru." }
        ], "Druhý den je dobré jako arancini.");
        Add("Křupavé kuře z airfryeru", "Stehna s paprikovou kůrkou.", 2, 10, 25, RecipeStatus.Verified, c[1], "rychlé,večeře");
        Add("Hovězí ragú", "", 6, 25, 480, RecipeStatus.Favorite, c[2], "víkend,do mrazáku");
        Add("Čočkový salát s fetou", "", 3, 15, 20, RecipeStatus.Verified, c[3], "oběd,do krabičky");
        Add("Pečená treska s brokolicí", "", 2, 10, 18, RecipeStatus.WantToTry, c[4], "rychlé");
        Add("Tvarohové lívance", "", 2, 10, 15, RecipeStatus.Favorite, c[5], "snídaně");
        Add("Žitný chléb", "", 12, 30, 55, RecipeStatus.WantToTry, 0, "pečení,víkend");
        Add(LongName, "", 8, 40, 360, RecipeStatus.WantToTry, c[2], "víkend,tradiční,pro návštěvu,dlouhé vaření");
    }

    private static void Captures(string directory)
    {
        Directory.CreateDirectory(directory);
        using var folder = new Folder();
        CookbookStore store = Seed(folder.Root);
        Demo(store);
        DemoContent(store, folder.Root);
        using var session = new Session(folder.Root);
        string scale = session.Form.DeviceDpi == 96 ? "" : "-" + session.Form.DeviceDpi * 100 / 96;
        void Shot(string name)
        {
            session.Form.Activate();
            Settle(250);
            // The window draws itself, so a window of another application over it never gets into the picture.
            using var image = new Bitmap(session.Form.ClientSize.Width, session.Form.ClientSize.Height);
            using (Graphics g = Graphics.FromImage(image))
            {
                nint target = g.GetHdc();
                try { Check(PrintWindow(session.Form.Handle, target, 3), "the window was not drawn"); }
                finally { g.ReleaseHdc(target); }
            }
            image.Save(Path.Combine(directory, name + scale + ".png"), ImageFormat.Png);
        }
        foreach (HubTheme theme in new[] { HubTheme.Dark, HubTheme.Light })
        {
            session.Form.SetTheme(theme);
            foreach ((string size, Size window) in new[] { ("", session.Form.LogicalToDeviceUnits(new Size(1280, 860))), ("-small", Smallest(session.Form)) })
            {
                session.Form.Size = window;
                CookbookWorkspace view = session.View;
                string suffix = size + "-" + theme.ToString().ToLowerInvariant();
                if (size.Length == 0) { session.Form.ShowHome(); Shot("home" + suffix); session.Form.OpenModule(CookbookModule.Id); }
                Shot("list" + suffix);
                view.OpenRecipe(view.Grid.Cards.Single(card => card.Recipe.Title.StartsWith("Rizoto", StringComparison.Ordinal)).Recipe.Id);
                Settle();
                Click(view.Document, "PortionsMore"); Click(view.Document, "PortionsMore");
                Shot("detail" + suffix);
                All(view).OfType<PageBody>().Single(page => page.Name == "RecipeDetail").AutoScrollPosition = new Point(0, 5000);
                Shot("detail-end" + suffix);
                Click(view, "CookbookCook");
                Shot("cooking" + suffix);
                Click(view.Cooking, "CookingDone");
                Click(view.Cooking, "CookingDone");
                Shot("cooking-step" + suffix);
                Click(view.Cooking, "CookingClose");
                Click(view, "CookbookEdit");
                Shot("editor" + suffix);
                All(view.Editor!).OfType<PageBody>().Single().AutoScrollPosition = new Point(0, session.Form.LogicalToDeviceUnits(520));
                Shot("editor-rows" + suffix);
                IngredientRow[] rows = [.. Named<RowList>(view.Editor!, "Ingredients").Rows.OfType<IngredientRow>()];
                Click(rows[0], "IngredientNutrition");
                Click(rows[1], "IngredientNutrition");
                Shot("editor-nutrition" + suffix);
                Click(view, "CookbookCancel");
                Click(view, "CookbookBack");
                Navigate(view, "Databáze surovin");
                Shot("foods" + suffix);
                Click(view, "CookbookNew");
                Shot("food" + suffix);
                Click(view, "CookbookCancel");
                Click(view, "CollectionsEdit");
                Shot("collections" + suffix);
                Click(view, "CookbookNew");
                Shot("collection" + suffix);
                Click(view, "CookbookCancel");
                Navigate(view, "Všechny recepty");
            }
        }
        Click(session.View, "CookbookNew");
        Shot("editor-new");
    }
}
