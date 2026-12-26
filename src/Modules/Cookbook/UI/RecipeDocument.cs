using System.ComponentModel;
using RadimHub.Controls;
using RadimHub.Modules.Cookbook.Data;

namespace RadimHub.Modules.Cookbook.UI;

/// <summary>
/// The recipe to read: head, ingredients recalculated for the chosen servings, steps and notes. Wide pages have the ingredients
/// beside the steps, narrow ones above them. The text is drawn; its plain form is available to a screen reader.
/// </summary>
internal sealed class RecipeDocument : Control, IPageBlock, ICookbookSurface
{
    private const TextFormatFlags Flow = TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
    private readonly Font _title = new("Segoe UI", 20, FontStyle.Bold), _heading = new("Segoe UI", 13, FontStyle.Bold),
        _section = new("Segoe UI", 10.5f, FontStyle.Bold), _text = new("Segoe UI", 10.5f), _bold = new("Segoe UI", 10.5f, FontStyle.Bold),
        _small = new("Segoe UI", 9.5f);
    private readonly PortionStepper _portions = new();
    private readonly PhotoView _photo = new();
    private RecipeNutrition? _nutrition;
    private readonly List<Action<Graphics>> _drawing = [];
    private CookbookLook _look = new(true);
    private Recipe _recipe = new();
    private IReadOnlyList<RecipeCollection> _collections = [];
    private int _composedWidth = -1, _composedHeight;

    public RecipeDocument()
    {
        Name = "RecipeDocument";
        AccessibleRole = AccessibleRole.Document;
        SetStyle(ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
        SetStyle(ControlStyles.Selectable, false);
        Controls.AddRange([_photo, _portions]);
        _photo.Click += (_, _) => PhotoOpened?.Invoke();
        _portions.Changed += () => { Recompose(); PageBody.Relayout(this); };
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
        Recompose();
        PageBody.Relayout(this);
    }

    public void ApplyLook(CookbookLook look)
    {
        _look = look;
        BackColor = look.Tokens.Canvas;
        _portions.ApplyLook(look);
        _photo.ApplyLook(look);
        Recompose();
    }

    private void Recompose()
    {
        _composedWidth = -1;
        AccessibleName = _recipe.Title;
        AccessibleDescription = PlainText();
        if (Width > 0) HeightFor(Width);
        Invalidate();
    }

    /// <summary>The recipe as plain text in the chosen servings.</summary>
    internal string PlainText()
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

    protected override void OnFontChanged(EventArgs e) { base.OnFontChanged(e); _composedWidth = -1; }
    protected override void OnDpiChangedAfterParent(EventArgs e) { base.OnDpiChangedAfterParent(e); Recompose(); }

    public int HeightFor(int width)
    {
        if (width == _composedWidth) return _composedHeight;
        _drawing.Clear();
        _composedWidth = width;
        bool wide = width >= Px(780);
        int y = Head(width, wide) + Px(20);
        int gap = Px(18), left = wide ? Math.Clamp(width * 38 / 100, Px(300), Px(440)) : width;
        int ingredients = Card(new(0, y, left, 0), Ingredients);
        if (wide && _nutrition is not null) ingredients = Card(new(0, ingredients + gap, left, 0), Nutrients);
        var rest = wide ? new Rectangle(left + gap, y, width - left - gap, 0) : new Rectangle(0, ingredients + gap, width, 0);
        int steps = Card(rest, Steps);
        if (_recipe.Notes.Trim().Length > 0) steps = Card(rest with { Y = steps + gap }, Notes);
        if (!wide && _nutrition is not null) steps = Card(rest with { Y = steps + gap }, Nutrients);
        Invalidate();
        return _composedHeight = Math.Max(ingredients, steps) + 1;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(BackColor);
        if (_composedWidth != Width) HeightFor(Width);
        foreach (Action<Graphics> draw in _drawing) draw(e.Graphics);
    }

    // ---- Composition -----------------------------------------------------------------------------------------------

    private int Px(int value) => LogicalToDeviceUnits(value);

    /// <summary>Adds a wrapped text and returns its height.</summary>
    private int Write(string text, Font font, Color color, int x, int y, int width)
    {
        text = text.Trim();
        if (text.Length == 0) return 0;
        width = Math.Max(1, width);
        int height = TextRenderer.MeasureText(text, font, new Size(width, int.MaxValue), Flow).Height;
        _drawing.Add(g => TextRenderer.DrawText(g, text, font, new Rectangle(x, y, width, height), color, Flow));
        return height;
    }

    private static int Measure(string text, Font font) => TextRenderer.MeasureText(text, font, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Width;

    /// <summary>A rounded card around the content that <paramref name="fill"/> lays out from the given place; returns the bottom.</summary>
    private int Card(Rectangle place, Func<int, int, int, int> fill)
    {
        int at = _drawing.Count, pad = Px(20);
        int bottom = fill(place.X + pad, place.Y + Px(16), place.Width - 2 * pad) + Px(18);
        CookbookLook look = _look;
        _drawing.Insert(at, g => Paint2.Round(g, new(place.X + .5f, place.Y + .5f, place.Width - 2, bottom - place.Y - 1), Px(10), look.Tokens.Panel, look.Tokens.Border));
        return bottom;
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
            _drawing.Add(g =>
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

    /// <summary>The heading above a named section of ingredients or steps.</summary>
    private int SectionName(string name, ref string current, int x, int y, int width, bool first)
    {
        if (name == current) return 0;
        current = name;
        if (name.Length == 0) return 0;
        int top = first ? 0 : Px(8);
        return top + Write(name, _section, _look.Ink, x, y + top, width) + Px(6);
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

        string Amount(Ingredient item) => (Portions.FormatQuantity(item) + " " + item.Unit).Trim();
        int amount = Math.Min(width * 45 / 100, _recipe.Ingredients.Max(item => Measure(Amount(item), _bold))), gap = Px(14);
        string section = "";
        for (int i = 0; i < _recipe.Ingredients.Count; i++)
        {
            Ingredient item = _recipe.Ingredients[i];
            y += SectionName(item.Section, ref section, x, y, width, i == 0);
            int name = x + (amount == 0 ? 0 : amount + gap), rest = x + width - name;
            int height = Write(Amount(item), _bold, _look.Ink, x, y, amount), lines = Write(item.Name, _text, _look.Tokens.Text, name, y, rest);
            lines += Write(item.Note, _small, _look.Tokens.Muted, name, y + lines, rest);
            y += Math.Max(height, lines) + Px(7);
        }
        return y - Px(7);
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
            _drawing.Add(g =>
            {
                Paint2.Round(g, badge, circle / 2f, look.Tint, CookbookLook.Contrast ? look.Tokens.Border : null);
                TextRenderer.DrawText(g, number, _bold, badge, look.Ink, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            });
            int height = Px(4) + Write(step.Text, _text, _look.Tokens.Text, left, y + Px(4), rest);
            if (step.Tip.Trim().Length > 0)
            {
                int pad = Px(10), icon = Px(16), at = _drawing.Count, top = y + height + Px(7);
                int tip = Write(step.Tip, _small, _look.Tokens.Text, left + pad + icon + Px(8), top + Px(7), rest - 2 * pad - icon - Px(8)) + Px(14);
                var box = new Rectangle(left, top, rest, tip);
                _drawing.Insert(at, g =>
                {
                    Paint2.Round(g, box, Px(6), look.Tint, CookbookLook.Contrast ? look.Tokens.Border : null);
                    look.Icon(g, "idea-bulb", new(box.X + pad, box.Y + Px(8), icon, icon), look.Ink, look.Tint);
                });
                height += Px(7) + tip;
            }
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

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing) foreach (Font font in new[] { _title, _heading, _section, _text, _bold, _small }) font.Dispose();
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
