using RadimHub.Controls;
using RadimHub.Modules.Cookbook.Data;

namespace RadimHub.Modules.Cookbook.UI;

/// <summary>What a CSV file brings, before anything is stored: the recipes to choose, what will be missing, or why it cannot be used.</summary>
internal sealed class ImportPage : FormPage
{
    private readonly RecipeImport _import;
    private readonly List<(FluentCheckBox Box, Recipe Recipe)> _choices = [];

    public ImportPage(RecipeImport import, IReadOnlyList<RecipeSummary> stored, IReadOnlyList<FoodItem> foods)
    {
        Name = "ImportPage";
        _import = import;
        if (import.Errors.Count > 0)
        {
            Show(new FormSection("Soubor nejde načíst", new TextLines("ImportErrors", import.Errors), new TextLines("ImportAdvice", ["Nic se neuložilo. Opravte soubor a načtěte ho znovu."])));
            return;
        }
        HashSet<string> titles = [.. stored.Select(recipe => RecipeSearch.Fold(recipe.Title.Trim()))];
        Dictionary<long, FoodItem> items = foods.ToDictionary(food => food.Id);
        var blocks = new List<Control>();
        foreach (Recipe recipe in import.Recipes)
        {
            bool exists = titles.Contains(RecipeSearch.Fold(recipe.Title));
            // A recipe that is already there is offered only as another new one; the stored one never changes.
            var box = new FluentCheckBox { Name = "ImportRecipe" + _choices.Count, Text = recipe.Title, Checked = !exists, UseMnemonic = false, AutoEllipsis = true, Font = new("Segoe UI", 10.5f, FontStyle.Bold) };
            _choices.Add((box, recipe));
            RecipeNutrition nutrition = NutritionCalculator.Calculate(recipe, items);
            string about = string.Join("  ·  ", new[]
            {
                recipe.Servings > 0 ? Czech.Servings(recipe.Servings) : "", Czech.Foods(recipe.Ingredients.Count), Czech.Steps(recipe.Steps.Count),
                nutrition.PerServing?.Calories is { } calories ? Portions.FormatNumber(Math.Round(calories)) + " kcal na porci" : "",
                $"započítáno {nutrition.IncludedCount} z {recipe.Ingredients.Count}"
            }.Where(part => part.Length > 0));
            blocks.Add(box);
            blocks.Add(new TextLines("ImportAbout" + (_choices.Count - 1), exists ? [about, "Recept s tímto názvem už v kuchařce je. Po zaškrtnutí se přidá jako další."] : [about]));
        }
        var sections = new List<Control> { new FormSection("Recepty k uložení", [.. blocks]) };
        if (import.Warnings.Count > 0) sections.Add(new FormSection("Na co se podívat", new TextLines("ImportWarnings", import.Warnings)));
        Show([.. sections]);
    }

    public override string Heading => "Import receptů";
    public override string Question => "";
    public int Added { get; private set; }
    protected override string State => "";
    public override void FocusFirst() => _choices.FirstOrDefault().Box?.Focus();

    public override string? Save(CookbookStore store)
    {
        if (_import.Errors.Count > 0) return "Soubor má chyby, recepty z něj nejde uložit.";
        Recipe[] chosen = [.. _choices.Where(choice => choice.Box.Checked).Select(choice => choice.Recipe)];
        if (chosen.Length == 0) return "Vyberte aspoň jeden recept.";
        if (!store.AddRecipes(chosen, out string? error)) return error;
        Added = chosen.Length;
        return null;
    }
}

/// <summary>Muted lines of text that wrap in the width of the page.</summary>
internal sealed class TextLines : Label, IPageBlock, ICookbookSurface
{
    public TextLines(string name, IReadOnlyList<string> lines)
    {
        Name = name;
        UseMnemonic = false;
        Font = new Font("Segoe UI", 9.5f);
        // A broken file can have an error on every line.
        Text = string.Join('\n', lines.Count <= 50 ? lines : [.. lines.Take(50), $"… a dalších {lines.Count - 50}"]);
    }

    public int HeightFor(int width) => GetPreferredSize(new Size(Math.Max(1, width), 0)).Height;

    public void ApplyLook(CookbookLook look)
    {
        BackColor = look.Tokens.Panel;
        ForeColor = look.Tokens.Muted;
    }
}
