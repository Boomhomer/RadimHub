using System.ComponentModel;
using RadimHub.Controls;
using RadimHub.Modules.Cookbook.Data;

namespace RadimHub.Modules.Cookbook.UI;

/// <summary>
/// The recipe to read: head, ingredients recalculated for the chosen servings, steps and notes. Wide pages have the ingredients
/// beside the steps, narrow ones above them. The text is drawn; its plain form is available to a screen reader.
/// </summary>
internal sealed class RecipeDocument : DrawnPage
{
    private readonly PortionStepper _portions = new();
    private readonly PhotoView _photo = new();
    private RecipeNutrition? _nutrition;
    private Recipe _recipe = new();
    private IReadOnlyList<RecipeCollection> _collections = [];

    public RecipeDocument()
    {
        Name = "RecipeDocument";
        Controls.AddRange([_photo, _portions]);
        _photo.Click += (_, _) => PhotoOpened?.Invoke();
        _portions.Changed += () => Recompose();
    }

    /// <summary>The servings chosen in the detail; only the view changes, never the recipe.</summary>
    public Portions Portions => new(_recipe.Servings, _portions.Value);
    internal PortionStepper Stepper => _portions;

    /// <summary>The photo was clicked.</summary>
    public event Action? PhotoOpened;
    internal RecipeNutrition? Nutrition => _nutrition;

    /// <param name="photo">The main photo, taken over by the detail.</param>
    public void Show(Recipe recipe, IReadOnlyList<RecipeCollection> collections, IReadOnlyList<FoodItem> foods, Bitmap? photo)
    {
        (_recipe, _collections) = (recipe, collections);
        // A recipe where nothing has nutrition values shows no table of dashes.
        _nutrition = recipe.Ingredients.Any(item => item.Source != NutritionSource.None) ? NutritionCalculator.Calculate(recipe, foods.ToDictionary(food => food.Id)) : null;
        _photo.Show(photo, recipe.Photos.Count);
        _photo.Visible = recipe.Photos.Count > 0;
        _portions.Reset(recipe.Servings);
        AccessibleName = recipe.Title;
        Recompose();
    }

    public override void ApplyLook(CookbookLook look)
    {
        _portions.ApplyLook(look);
        _photo.ApplyLook(look);
        base.ApplyLook(look);
    }

    /// <summary>The recipe as plain text in the chosen servings.</summary>
    protected internal override string PlainText()
    {
        var lines = new List<string> { _recipe.Title, _recipe.Description };
        string section = "";
        void Section(string name) { if (name != section && name.Length > 0) lines.Add(name + ":"); section = name; }
        foreach (Ingredient item in _recipe.Ingredients) { Section(item.Section); lines.Add(Portions.Format(item)); }
        section = "";
        for (int i = 0; i < _recipe.Steps.Count; i++)
        {
            RecipeStep step = _recipe.Steps[i];
            Section(step.Section);
            lines.Add($"{i + 1}. {step.Text}" + (step.Tip.Length > 0 ? " Tip: " + step.Tip : ""));
        }
        lines.Add(_recipe.Notes);
        if (_nutrition is { } nutrition)
        {
            (string title, NutritionValues values) = Columns(nutrition)[0];
            lines.Add($"Nutriční hodnoty, {title}: " + string.Join(", ", NutritionInputs.Labels.Zip(values.ToArray(), (label, value) => label + " " + Amount(value))));
            lines.Add(Coverage(nutrition));
        }
        return string.Join(Environment.NewLine, lines.Where(line => line.Length > 0));
    }

    protected override int Compose(int width)
    {
        bool wide = width >= Px(780);
        int y = Head(width, wide) + Px(20);
        int gap = Px(18), left = wide ? Math.Clamp(width * 38 / 100, Px(300), Px(440)) : width;
        int ingredients = Card(new(0, y, left, 0), Ingredients);
        if (wide && _nutrition is not null) ingredients = Card(new(0, ingredients + gap, left, 0), Nutrients);
        var rest = wide ? new Rectangle(left + gap, y, width - left - gap, 0) : new Rectangle(0, ingredients + gap, width, 0);
        int steps = Card(rest, Steps);
        if (_recipe.Notes.Trim().Length > 0) steps = Card(rest with { Y = steps + gap }, Notes);
        if (!wide && _nutrition is not null) steps = Card(rest with { Y = steps + gap }, Nutrients);
        return Math.Max(ingredients, steps) + 1;
    }

    /// <summary>The title with the facts, and the photo beside them or under them.</summary>
    private int Head(int width, bool wide)
    {
        if (_recipe.Photos.Count == 0) return HeadText(width);
        if (!wide)
        {
            int text = HeadText(width);
            _photo.SetBounds(0, text + Px(14), width, Math.Min(width * 9 / 16, Px(220)));
            return _photo.Bottom;
        }
        int photo = Math.Clamp(width * 34 / 100, Px(240), Px(400)), height = photo * 2 / 3;
        _photo.SetBounds(width - photo, 0, photo, height);
        return Math.Max(height, HeadText(width - photo - Px(22)));
    }

    private int HeadText(int width)
    {
        int y = Px(2);
        y += Write(_recipe.Title, _title, _look.Tokens.Text, 0, y, width);
        int description = Write(_recipe.Description, _text, _look.Tokens.Muted, 0, y + Px(6), Math.Min(width, Px(820)));
        if (description > 0) y += Px(6) + description;
        y += Px(12);

        var facts = new List<(string Icon, string Text, Color Ink)>
        {
            (_recipe.Status switch { RecipeStatus.Favorite => "prio-star", RecipeStatus.Verified => "status-check", _ => "ui-bookmark" },
                CookbookCatalog.StatusLabel(_recipe.Status), _look.Ink)
        };
        if (_recipe.PrepMinutes > 0) facts.Add(("food-vegetable", "Příprava " + Czech.Minutes(_recipe.PrepMinutes), _look.Tokens.Muted));
        if (_recipe.CookMinutes > 0) facts.Add(("food-pot", "Vaření " + Czech.Minutes(_recipe.CookMinutes), _look.Tokens.Muted));
        if (_recipe is { PrepMinutes: > 0, CookMinutes: > 0 }) facts.Add(("plan-clock", "Celkem " + Czech.Minutes(_recipe.PrepMinutes + _recipe.CookMinutes), _look.Tokens.Muted));
        if (_recipe.PreparedWeight is { } weight) facts.Add(("food-scale", "Hotové jídlo " + Portions.FormatNumber(weight) + " g", _look.Tokens.Muted));
        foreach (RecipeCollection collection in _collections.Where(item => _recipe.CollectionIds.Contains(item.Id)))
            facts.Add((CookbookWorkspace.IconOf(collection), collection.Name, _look.CollectionColor(collection.Color)));
        foreach (string tag in _recipe.Tags) facts.Add(("ui-tag", tag, _look.Tokens.Muted));

        int x = 0, height = _small.Height + Px(12), icon = Px(15);
        CookbookLook look = _look;
        foreach ((string id, string text, Color ink) in facts)
        {
            int chip = Math.Min(width, Measure(text, _small) + icon + Px(29));
            if (x > 0 && x + chip > width) { x = 0; y += height + Px(8); }
            var box = new Rectangle(x, y, chip, height);
            Draw(g =>
            {
                Paint2.Round(g, new(box.X + .5f, box.Y + .5f, box.Width - 1, box.Height - 1), height / 2f, look.Tokens.Panel, look.Tokens.Border);
                look.Icon(g, id, new(box.X + Px(11), box.Y + (box.Height - icon) / 2f, icon, icon), ink, look.Tokens.Panel);
                TextRenderer.DrawText(g, text, _small, Rectangle.FromLTRB(box.X + Px(11) + icon + Px(6), box.Y, box.Right - Px(8), box.Bottom), look.Tokens.Text,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            });
            x += chip + Px(8);
        }
        return y + height;
    }

    private int Ingredients(int x, int y, int width)
    {
        y += Write("Suroviny", _heading, _look.Tokens.Text, x, y, width) + Px(12);
        _portions.Visible = Portions.CanScale;
        if (Portions.CanScale)
        {
            _portions.SetBounds(x, y, width, Px(ControlTokens.Height));
            y += _portions.Height + Px(14);
        }
        if (_recipe.Ingredients.Count == 0) return y + Write("Suroviny zatím nejsou vyplněné.", _text, _look.Tokens.Muted, x, y, width);
        return IngredientLines(_recipe.Ingredients, Portions, x, y, width);
    }

    private int Steps(int x, int y, int width)
    {
        y += Write("Postup", _heading, _look.Tokens.Text, x, y, width) + Px(12);
        if (_recipe.Steps.Count == 0) return y + Write("Postup zatím není vyplněný.", _text, _look.Tokens.Muted, x, y, width);
        int circle = _bold.Height + Px(8), left = x + circle + Px(14), rest = width - circle - Px(14);
        string section = "";
        CookbookLook look = _look;
        for (int i = 0; i < _recipe.Steps.Count; i++)
        {
            RecipeStep step = _recipe.Steps[i];
            y += SectionName(step.Section, ref section, x, y, width, i == 0);
            var badge = new Rectangle(x, y, circle, circle);
            string number = (i + 1).ToString();
            Draw(g =>
            {
                Paint2.Round(g, badge, circle / 2f, look.Tint, CookbookLook.Contrast ? look.Tokens.Border : null);
                TextRenderer.DrawText(g, number, _bold, badge, look.Ink, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            });
            int height = Px(4) + Write(step.Text, _text, _look.Tokens.Text, left, y + Px(4), rest);
            height += Tip(step.Tip, _small, left, y + height + Px(7), rest) is > 0 and var tip ? Px(7) + tip : 0;
            y += Math.Max(circle, height) + Px(14);
        }
        return y - Px(14);
    }

    /// <summary>The most useful column first; the total follows the chosen servings.</summary>
    private List<(string Title, NutritionValues Values)> Columns(RecipeNutrition nutrition)
    {
        var columns = new List<(string, NutritionValues)>();
        if (nutrition.PerServing is { } serving) columns.Add(("Porce", serving));
        if (nutrition.Per100Grams is { } hundred) columns.Add(("100 g", hundred));
        columns.Add(("Celkem", nutrition.Total.Scale(Portions.Factor)));
        return columns;
    }

    private static string Amount(double? value) => value is not { } number ? "–" : Portions.FormatNumber(Math.Abs(number) >= 100 ? Math.Round(number) : Math.Round(number, 1));

    private static string Coverage(RecipeNutrition nutrition) => nutrition.Complete ? "Započítané jsou všechny suroviny."
        : $"Započítáno {nutrition.IncludedCount} z {nutrition.Ingredients.Count} surovin. Chybí: {string.Join(", ", nutrition.MissingNames)}.";

    private int Nutrients(int x, int y, int width)
    {
        RecipeNutrition nutrition = _nutrition!;
        y += Write("Nutriční hodnoty", _heading, _look.Tokens.Text, x, y, width) + Px(10);
        if (nutrition.IncludedCount > 0)
        {
            List<(string Title, NutritionValues Values)> columns = Columns(nutrition);
            double?[][] values = [.. columns.Select(column => column.Values.ToArray())];
            int[] right = new int[columns.Count];
            for (int c = columns.Count - 1, edge = x + width; c >= 0; c--)
            {
                right[c] = edge;
                edge -= Math.Max(Measure(columns[c].Title, _small), values[c].Max(value => Measure(Amount(value), _bold))) + Px(14);
            }
            void Cell(string text, Font font, Color color, int c, int top) => Write(text, font, color, right[c] - Measure(text, font), top, Measure(text, font) + 1);
            for (int c = 0; c < columns.Count; c++) Cell(columns[c].Title, _small, _look.Tokens.Muted, c, y);
            y += _small.Height + Px(4);
            int label = right[0] - (columns.Count > 0 ? values[0].Max(value => Measure(Amount(value), _bold)) : 0) - x - Px(8);
            for (int row = 0; row < NutritionInputs.Labels.Length; row++)
            {
                // The lines with "z toho" are a part of the line above.
                bool part = NutritionInputs.Labels[row].StartsWith("z toho", StringComparison.Ordinal), main = row == 0;
                int indent = part ? Px(12) : 0;
                int height = Write(NutritionInputs.Labels[row], main ? _bold : part ? _small : _text, part ? _look.Tokens.Muted : _look.Tokens.Text, x + indent, y, label - indent);
                for (int c = 0; c < columns.Count; c++) Cell(Amount(values[c][row]), main ? _bold : part ? _small : _text, main ? _look.Ink : part ? _look.Tokens.Muted : _look.Tokens.Text, c, y);
                y += Math.Max(height, _text.Height) + Px(4);
            }
            y += Px(6);
        }
        return y + Write(Coverage(nutrition), _small, _look.Tokens.Muted, x, y, width);
    }

    private int Notes(int x, int y, int width)
    {
        y += Write("Poznámky", _heading, _look.Tokens.Text, x, y, width) + Px(8);
        return y + Write(_recipe.Notes, _text, _look.Tokens.Text, x, y, width);
    }
}

/// <summary>The servings of the detail: fewer, more and back to the recipe.</summary>
internal sealed class PortionStepper : Panel, ICookbookSurface
{
    private readonly FluentButton _less = new() { Name = "PortionsLess", Text = "−", AccessibleName = "Méně porcí", Font = new("Segoe UI", 12) };
    private readonly FluentButton _more = new() { Name = "PortionsMore", Text = "+", AccessibleName = "Více porcí", Font = new("Segoe UI", 12) };
    private readonly Label _value = new() { Name = "PortionsValue", TextAlign = ContentAlignment.MiddleCenter, Font = new("Segoe UI", 10.5f, FontStyle.Bold) };
    private readonly FluentButton _reset = new() { Name = "PortionsReset", Font = new("Segoe UI", 9.5f) };
    private int _original;

    public PortionStepper()
    {
        Controls.AddRange([_less, _value, _more, _reset]);
        _less.Click += (_, _) => Set(Value - 1);
        _more.Click += (_, _) => Set(Value + 1);
        _reset.Click += (_, _) => { Set(_original); _more.Focus(); };
    }

    public event Action? Changed;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int Value { get; private set; }

    public void Reset(int servings)
    {
        _original = Value = servings;
        _reset.Text = "Původně " + servings;
        _reset.AccessibleName = "Vrátit původní počet, " + Czech.Servings(servings);
        Refill();
    }

    private void Set(int value)
    {
        value = Math.Clamp(value, Portions.Minimum, Portions.Maximum);
        if (value == Value) return;
        Value = value;
        Refill();
        Changed?.Invoke();
    }

    private void Refill()
    {
        _value.Text = Czech.Servings(Value);
        _less.Enabled = Value > Portions.Minimum;
        _more.Enabled = Value < Portions.Maximum;
        _reset.Visible = Value != _original;
    }

    public void ApplyLook(CookbookLook look)
    {
        BackColor = _value.BackColor = look.Tokens.Panel;
        _value.ForeColor = look.Tokens.Text;
        foreach (Control button in new Control[] { _less, _more, _reset }) look.Apply(button);
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        if (_reset is null) return;
        int button = Height, value = LogicalToDeviceUnits(92);
        _less.SetBounds(0, 0, button, Height);
        _value.SetBounds(button, 0, value, Height);
        _more.SetBounds(button + value, 0, button, Height);
        int left = 2 * button + value + LogicalToDeviceUnits(10);
        _reset.SetBounds(left, 0, Math.Clamp(Width - left, 0, LogicalToDeviceUnits(116)), Height);
    }
}
