using System.ComponentModel;
using RadimHub.Controls;
using RadimHub.Modules.Cookbook.Data;

namespace RadimHub.Modules.Cookbook.UI;

/// <summary>The form of one recipe. It changes nothing until <see cref="TryRead"/> gives a valid recipe to save.</summary>
internal sealed class RecipeEditor : FormPage
{
    private readonly FluentTextBox _title = Box("RecipeTitle", "Název receptu", 200);
    private readonly TextArea _description = new("RecipeDescription", "Popis", 2), _notes = new("RecipeNotes", "Poznámky", 3);
    private readonly FluentTextBox _servings = Box("RecipeServings", "Počet porcí", 2), _prep = Box("RecipePrep", "Příprava v minutách", 4),
        _cook = Box("RecipeCook", "Vaření v minutách", 4), _weight = Box("RecipeWeight", "Hmotnost hotového jídla v gramech", 8), _tags = Box("RecipeTags", "Štítky", 500);
    private readonly FluentComboBox _status = Combo("RecipeStatus", "Stav");
    private readonly PhotoStrip _photos;
    private readonly CollectionChoice _collections;
    private readonly RowList _ingredients, _steps = new("Steps", () => new StepRow());
    private readonly Recipe _original;

    public RecipeEditor(Recipe recipe, IReadOnlyList<RecipeCollection> collections, IReadOnlyList<FoodItem> foods, PhotoCache photos)
    {
        Name = "RecipeEditor";
        _original = recipe;
        _photos = new PhotoStrip(recipe.Photos, photos);
        _ingredients = new("Ingredients", () => new IngredientRow(new Ingredient(), foods));
        _collections = new(collections, recipe.CollectionIds);
        foreach (RecipeStatus status in Enum.GetValues<RecipeStatus>()) _status.Items.Add(CookbookCatalog.StatusLabel(status));
        _tags.PlaceholderText = "Oddělené čárkou, například polévka, rychlé";

        _title.Text = recipe.Title;
        _description.Value = recipe.Description;
        _notes.Value = recipe.Notes;
        _servings.Text = recipe.Servings == 0 ? "" : recipe.Servings.ToString();
        _prep.Text = recipe.PrepMinutes == 0 ? "" : recipe.PrepMinutes.ToString();
        _cook.Text = recipe.CookMinutes == 0 ? "" : recipe.CookMinutes.ToString();
        _weight.Text = Portions.EditNumber(recipe.PreparedWeight);
        _tags.Text = string.Join(", ", recipe.Tags);
        _status.SelectedIndex = (int)recipe.Status;
        _ingredients.Fill(recipe.Ingredients.Select(item => (item.Section, (EditorRow)new IngredientRow(item, foods))));
        _steps.Fill(recipe.Steps.Select(step => (step.Section, (EditorRow)new StepRow(step))));

        Show(new FormSection("Základ", new Field("Název", _title), new Field("Popis", _description),
                new FieldGrid(130, new Field("Porce", _servings), new Field("Příprava (min)", _prep), new Field("Vaření (min)", _cook),
                    new Field("Hotové jídlo (g)", _weight), new Field("Stav", _status)),
                new Field("Štítky", _tags), new Field("Kolekce", _collections)),
            new FormSection("Fotografie", _photos),
            new FormSection("Suroviny", _ingredients, _ingredients.Actions("Přidat surovinu")),
            new FormSection("Postup", _steps, _steps.Actions("Přidat krok")),
            new FormSection("Poznámky", _notes));

        // Photos can be dropped anywhere on the form.
        AllowDrop = true;
        DragEnter += (_, e) => e.Effect = e.Data?.GetDataPresent(DataFormats.FileDrop) == true ? DragDropEffects.Copy : DragDropEffects.None;
        DragDrop += async (_, e) => { if (e.Data?.GetData(DataFormats.FileDrop) is string[] files) await _photos.AddFiles(files); };
    }

    public override string Heading => IsNew ? "Nový recept" : "Úprava receptu";
    public override string Question => "Recept má neuložené změny. Uložit je?";
    public override bool Changed => base.Changed || _photos.Reading;
    /// <summary>The stored recipe after a successful save.</summary>
    public long SavedId { get; private set; }

    protected override string State => string.Join('\u001f', new[] { _title.Text, _description.Value, _notes.Value, _servings.Text, _prep.Text, _cook.Text, _weight.Text,
        _tags.Text, _status.SelectedIndex.ToString(), _collections.State, _ingredients.State, _steps.State, _photos.State });

    public bool IsNew => _original.Id == 0;
    public override void FocusFirst() => _title.Focus();
    internal PhotoStrip Photos => _photos;

    public override string? Save(CookbookStore store)
    {
        Recipe? recipe = TryRead(out string? problem);
        if (recipe is null || !store.SaveRecipe(recipe, out problem)) return problem;
        SavedId = recipe.Id;
        return null;
    }

    /// <summary>The recipe of the form, or null with the first problem, whose input is marked and focused.</summary>
    private Recipe? TryRead(out string? problem)
    {
        string? found = null;
        void Fail(FluentTextBox box, string message)
        {
            box.InvalidInput = true;
            if (found is not null) return;
            found = message;
            box.Focus();
        }
        int Whole(FluentTextBox box, int minimum, int maximum, string message)
        {
            box.InvalidInput = false;
            string text = box.Text.Trim();
            if (text.Length == 0) return 0;
            if (int.TryParse(text, System.Globalization.NumberStyles.None, null, out int value) && value >= minimum && value <= maximum) return value;
            Fail(box, message);
            return 0;
        }

        _title.InvalidInput = false;
        if (_title.Text.Trim().Length == 0) Fail(_title, "Vyplňte název receptu.");
        int servings = Whole(_servings, Portions.Minimum, Portions.Maximum, "Porce musí být celé číslo od 1 do 99, nebo prázdné.");
        int prep = Whole(_prep, 0, 9999, "Čas přípravy musí být celý počet minut.");
        int cook = Whole(_cook, 0, 9999, "Čas vaření musí být celý počet minut.");
        double? weight = null;
        _weight.InvalidInput = false;
        if (_weight.Text.Trim().Length > 0)
        {
            if (Portions.TryParseNumber(_weight.Text, out double grams) && grams > 0) weight = grams;
            else Fail(_weight, "Hmotnost hotového jídla musí být číslo větší než nula.");
        }
        foreach ((_, IngredientRow row) in _ingredients.Read<IngredientRow>())
            if (row.FindInvalid() is { } wrong) Fail(wrong, wrong.AccessibleName + ": napište nezáporné číslo, nebo nechte prázdné.");
        if (_photos.Reading) found ??= "Fotografie se ještě zpracovávají, zkuste to za chvíli.";
        problem = found;
        if (found is not null) return null;
        return new Recipe
        {
            Id = _original.Id, Created = _original.Created, Photos = _photos.Photos,
            Title = _title.Text.Trim(), Description = _description.Value.Trim(), Notes = _notes.Value.Trim(),
            Servings = servings, PrepMinutes = prep, CookMinutes = cook, PreparedWeight = weight, Status = (RecipeStatus)_status.SelectedIndex,
            Tags = Names(_tags.Text),
            CollectionIds = _collections.Selected,
            Ingredients = [.. _ingredients.Read<IngredientRow>().Select(item => item.Row.Read(item.Section))],
            Steps = [.. _steps.Read<StepRow>().Select(item => item.Row.Read(item.Section))]
        };
    }
}

/// <summary>The collections of the recipe as check boxes in lines.</summary>
internal sealed class CollectionChoice : Panel, IPageBlock, ICookbookSurface
{
    private readonly Label _empty = new() { Text = "Žádná kolekce zatím není.", AutoSize = true, Font = new("Segoe UI", 9.5f) };

    public CollectionChoice(IReadOnlyList<RecipeCollection> collections, IReadOnlyList<long> selected)
    {
        Name = "RecipeCollections";
        foreach (RecipeCollection collection in collections)
            Controls.Add(new FluentCheckBox
            {
                Name = "RecipeCollection" + collection.Id, Text = collection.Name, Tag = collection.Id, Checked = selected.Contains(collection.Id),
                UseMnemonic = false, AutoEllipsis = true, Font = new("Segoe UI", 9.5f)
            });
        if (collections.Count == 0) Controls.Add(_empty);
    }

    private IEnumerable<FluentCheckBox> Boxes => Controls.OfType<FluentCheckBox>();
    public List<long> Selected => [.. Boxes.Where(box => box.Checked).Select(box => (long)box.Tag!)];
    public string State => string.Join(',', Selected);
    public int HeightFor(int width) => Arrange(width, place: false);

    public void ApplyLook(CookbookLook look)
    {
        BackColor = _empty.BackColor = look.Tokens.Panel;
        _empty.ForeColor = look.Tokens.Muted;
        foreach (FluentCheckBox box in Boxes) look.Apply(box);
    }

    protected override void OnLayout(LayoutEventArgs e) { base.OnLayout(e); Arrange(Width, place: true); }

    private int Arrange(int width, bool place)
    {
        int x = 0, y = 0, line = LogicalToDeviceUnits(30), gap = LogicalToDeviceUnits(14);
        foreach (FluentCheckBox box in Boxes)
        {
            int size = Math.Min(width, box.GetPreferredSize(Size.Empty).Width + LogicalToDeviceUnits(6));
            if (x > 0 && x + size > width) { x = 0; y += line + LogicalToDeviceUnits(2); }
            if (place) box.SetBounds(x, y, size, line);
            x += size + gap;
        }
        return y + line;
    }

    protected override void Dispose(bool disposing) { if (disposing) _empty.Dispose(); base.Dispose(disposing); }
}

/// <summary>One line of the ingredient or step list in the editor, with its order buttons and removal.</summary>
internal abstract class EditorRow : Panel, IPageBlock, ICookbookSurface
{
    private readonly IconButton _up = new("ui-up", "Posunout nahoru", showText: false), _down = new("ui-down", "Posunout dolů", showText: false),
        _remove = new("ui-close", "Odebrat", showText: false);

    protected EditorRow()
    {
        Controls.AddRange([_up, _down, _remove]);
        _up.Click += (_, _) => Moved?.Invoke(this, -1);
        _down.Click += (_, _) => Moved?.Invoke(this, 1);
        _remove.Click += (_, _) => Removed?.Invoke(this);
    }

    public event Action<EditorRow, int>? Moved;
    public event Action<EditorRow>? Removed;
    /// <summary>Enter in a single-line input: a new row below this one.</summary>
    public event Action<EditorRow>? Entered;

    /// <summary>The first input, focused in a new row.</summary>
    public abstract Control First { get; }
    /// <summary>Nothing is written in the row.</summary>
    public abstract bool Blank { get; }
    public abstract string State { get; }

    protected static FluentTextBox Input(string name, string label, int length) =>
        new() { Name = name, AccessibleName = label, PlaceholderText = label, MaxLength = length, Font = new("Segoe UI", 10) };

    /// <summary>Adds the inputs before the buttons, so Tab goes through them first.</summary>
    protected void AddInputs(params Control[] inputs)
    {
        for (int i = 0; i < inputs.Length; i++)
        {
            Controls.Add(inputs[i]);
            inputs[i].TabIndex = i;
            if (inputs[i] is FluentTextBox box)
                box.KeyDown += (_, e) =>
                {
                    if (e.KeyData != Keys.Enter) return;
                    e.SuppressKeyPress = true;
                    Entered?.Invoke(this);
                };
        }
        (_up.TabIndex, _down.TabIndex, _remove.TabIndex) = (inputs.Length, inputs.Length + 1, inputs.Length + 2);
    }

    public void Place(bool first, bool last) => (_up.Enabled, _down.Enabled) = (!first, !last);

    public int HeightFor(int width) => Arrange(width, place: false);
    protected override void OnLayout(LayoutEventArgs e) { base.OnLayout(e); if (_remove is not null) Arrange(Width, place: true); }

    protected int Px(int value) => LogicalToDeviceUnits(value);

    private int Arrange(int width, bool place)
    {
        int size = Px(ControlTokens.Height), gap = Px(6), buttons = 3 * size + 2 * Px(2);
        // A very narrow form has the buttons under the inputs.
        bool beside = width >= Px(340);
        int height = ArrangeInputs(beside ? width - buttons - gap : width, place), top = beside ? 0 : height + gap;
        if (place)
            for (int i = 0; i < 3; i++) new[] { _up, _down, _remove }[i].SetBounds(width - buttons + i * (size + Px(2)), top, size, size);
        return beside ? height : top + size;
    }

    /// <summary>Places the inputs into the width and returns their height.</summary>
    protected abstract int ArrangeInputs(int width, bool place);

    public virtual void ApplyLook(CookbookLook look)
    {
        BackColor = look.Tokens.Panel;
        foreach (Control child in Controls) look.Apply(child);
    }
}

/// <summary>The heading of a section; the rows below belong to it until the next heading. An empty heading ends the section.</summary>
internal sealed class SectionRow : EditorRow
{
    private readonly FluentTextBox _name = Input("SectionName", "Název sekce, prázdný sekci ukončí", 100);

    public SectionRow(string name = "")
    {
        _name.Text = name;
        _name.Font = new("Segoe UI", 10, FontStyle.Bold);
        AddInputs(_name);
    }

    public string Section => _name.Text.Trim();
    public override Control First => _name;
    public override bool Blank => Section.Length == 0;
    public override string State => "#" + _name.Text;
    protected override int ArrangeInputs(int width, bool place)
    {
        if (place) _name.SetBounds(0, 0, width, Px(ControlTokens.Height));
        return Px(ControlTokens.Height);
    }
}

/// <summary>An ingredient line. Its nutrition values open under it: from the food database or written by hand.</summary>
internal sealed class IngredientRow : EditorRow
{
    private readonly FluentTextBox _quantity = Input("IngredientQuantity", "Množství", 40), _unit = Input("IngredientUnit", "Jednotka", 30),
        _name = Input("IngredientName", "Surovina", 200), _note = Input("IngredientNote", "Poznámka", 200);
    private readonly IconButton _nutrition = new("food-scale", "Nutriční hodnoty suroviny", showText: false) { Name = "IngredientNutrition" };
    private readonly Ingredient _original;
    private readonly IReadOnlyList<FoodItem> _foods;
    // The nutrition part is created when it is opened for the first time.
    private FluentComboBox? _source, _food;
    private NutritionInputs? _values;
    private Label? _result;
    private bool _open, _filling;
    private CookbookLook _look = new(true);

    public IngredientRow(Ingredient ingredient, IReadOnlyList<FoodItem> foods)
    {
        (_original, _foods) = (ingredient, foods);
        _quantity.Text = ingredient.Amount is { } amount ? Portions.EditQuantity(amount, ingredient.Unit) : ingredient.QuantityText;
        _unit.Text = ingredient.Unit;
        _name.Text = ingredient.Name;
        _note.Text = ingredient.Note;
        _nutrition.Marked = ingredient.Source != NutritionSource.None;
        AddInputs(_quantity, _unit, _name, _note, _nutrition);
        _nutrition.Click += (_, _) => Toggle();
        _quantity.TextChanged += (_, _) => Explain();
        _unit.TextChanged += (_, _) => Explain();
    }

    public override Control First => _quantity;
    public override bool Blank => (_quantity.Text + _unit.Text + _name.Text + _note.Text).Trim().Length == 0;
    public override string State => string.Join('\u001e', _quantity.Text, _unit.Text, _name.Text, _note.Text, (int)Source, FoodId,
        _values?.State ?? NutritionInputs.StateOf(_original.ManualBasis, _original.ManualValues));

    private NutritionSource Source => _source is null ? _original.Source : (NutritionSource)_source.SelectedIndex;
    private long? FoodId => _food is null ? _original.FoodId : (_food.SelectedItem as FoodItem)?.Id;

    /// <summary>The first manual value that is not a number, or null.</summary>
    public FluentTextBox? FindInvalid()
    {
        if (Source != NutritionSource.Manual || _values?.FindInvalid() is not { } wrong) return null;
        if (!_open) Toggle();
        return wrong;
    }

    public Ingredient Read(string section)
    {
        bool number = Portions.TryParseQuantity(_quantity.Text, out double quantity);
        return new Ingredient
        {
            Section = section, Quantity = number ? quantity : null, QuantityText = number ? "" : _quantity.Text.Trim(), Unit = _unit.Text.Trim(),
            Name = _name.Text.Trim(), Note = _note.Text.Trim(), Source = Source, FoodId = Source == NutritionSource.Food ? FoodId : null,
            ManualBasis = Source != NutritionSource.Manual ? NutritionBasis.None : _values?.Basis ?? _original.ManualBasis,
            ManualValues = Source != NutritionSource.Manual ? NutritionValues.Empty : _values?.Values ?? _original.ManualValues
        };
    }

    // ---- Nutrition -------------------------------------------------------------------------------------------------

    private void Toggle()
    {
        if (_source is null) CreateNutrition();
        _open = !_open;
        _nutrition.AccessibleDescription = _open ? "Otevřeno" : "";
        ShowNutrition();
        if (_open) _source!.Focus();
    }

    private void CreateNutrition()
    {
        _source = FormPage.Combo("IngredientSource", "Zdroj nutričních hodnot");
        _source.Items.AddRange(["Bez hodnot", "Z databáze surovin", "Vlastní hodnoty"]);
        _food = FormPage.Combo("IngredientFood", "Surovina z databáze");
        _food.DisplayMember = nameof(FoodItem.Name);
        _food.MaxDropDownItems = 14;
        FillFoods();
        _food.SelectedItem = _foods.FirstOrDefault(food => food.Id == _original.FoodId);
        _values = new NutritionInputs(_original.ManualBasis, _original.ManualValues);
        _result = new Label { Name = "IngredientResult", UseMnemonic = false, Font = new("Segoe UI", 9.5f), TextAlign = ContentAlignment.MiddleLeft };
        _source.SelectedIndex = (int)_original.Source;
        Control[] parts = [_source, _food, _values, _result];
        Controls.AddRange(parts);
        for (int i = 0; i < parts.Length; i++) { parts[i].TabIndex = 20 + i; _look.Apply(parts[i]); }
        ApplyLook(_look);
        _source.SelectedIndexChanged += (_, _) =>
        {
            // The item with the name of the ingredient is the most likely choice.
            if (Source == NutritionSource.Food && _food.SelectedIndex < 0 && RecipeSearch.Find(_food.Items.Cast<FoodItem>(), _name.Text) is { } same) _food.SelectedItem = same;
            _nutrition.Marked = Source != NutritionSource.None;
            ShowNutrition();
        };
        _food.SelectedIndexChanged += (_, _) => { if (!_filling) Explain(); };
        _food.DropDown += (_, _) => FillFoods();
        _values.Changed += Explain;
    }

    /// <summary>Offers the foods nearest to the name of the ingredient first and keeps the chosen one.</summary>
    private void FillFoods()
    {
        // An archived item stays only where it is already used.
        FoodItem[] offered = [.. RecipeSearch.Nearest([.. _foods.Where(food => !food.Archived || food.Id == _original.FoodId)], _name.Text)];
        if (_food!.Items.Cast<FoodItem>().SequenceEqual(offered)) return;
        object? selected = _food.SelectedItem;
        _filling = true;
        _food.BeginUpdate();
        _food.Items.Clear();
        _food.Items.AddRange(offered);
        _food.SelectedItem = selected;
        _food.EndUpdate();
        _filling = false;
    }

    private void ShowNutrition()
    {
        _source!.Visible = _result!.Visible = _open;
        _food!.Visible = _open && Source == NutritionSource.Food;
        _values!.Visible = _open && Source == NutritionSource.Manual;
        Explain();
        PageBody.Relayout(this);
    }

    /// <summary>Says what the line adds to the recipe, or why it cannot be counted.</summary>
    private void Explain()
    {
        if (_result is null) return;
        IngredientNutrition counted = NutritionCalculator.Of(Read(""), _foods.ToDictionary(food => food.Id));
        _result.Text = Source switch
        {
            NutritionSource.None => "Do nutričních hodnot receptu se nezapočítá.",
            NutritionSource.Food when _food!.Items.Count == 0 => "Databáze surovin je zatím prázdná.",
            NutritionSource.Food when FoodId is null => "Vyberte surovinu.",
            _ when counted.Reason is { } reason => reason,
            _ => "Započítá se" + (counted.Converted is { } converted ? " jako " + converted + (counted.Values.Calories is null ? "" : ",") : "") + (counted.Values.Calories is { } calories ? " " + Portions.FormatNumber(Math.Round(calories)) + " kcal." : ".")
        };
    }

    public override void ApplyLook(CookbookLook look)
    {
        _look = look;
        base.ApplyLook(look);
        if (_result is null) return;
        _result.BackColor = look.Tokens.Panel;
        _result.ForeColor = look.Tokens.Muted;
    }

    protected override int ArrangeInputs(int width, bool place)
    {
        int line = Px(ControlTokens.Height), gap = Px(6), quantity = Px(104), unit = Px(92), left = quantity + unit + 2 * gap;
        int rest = width - left;
        // A narrow form has the note under the name.
        bool wide = rest - line - gap >= Px(280);
        int texts = wide ? rest - line - 2 * gap : rest, note = wide ? texts * 2 / 5 : rest - line - gap, name = wide ? texts - note : rest;
        if (rest < Px(130))
        {
            // The name does not fit beside the quantity either.
            if (place)
            {
                quantity = (width - gap) / 2;
                _quantity.SetBounds(0, 0, quantity, line);
                _unit.SetBounds(quantity + gap, 0, width - quantity - gap, line);
                _name.SetBounds(0, line + gap, width, line);
                _note.SetBounds(0, 2 * (line + gap), Math.Max(1, width - line - gap), line);
                _nutrition.SetBounds(width - line, 2 * (line + gap), line, line);
            }
            int three = 3 * line + 2 * gap;
            return _open ? three + gap + ArrangeNutrition(width, three + gap, place) : three;
        }
        if (place)
        {
            _quantity.SetBounds(0, 0, quantity, line);
            _unit.SetBounds(quantity + gap, 0, unit, line);
            _name.SetBounds(left, 0, Math.Max(1, name), line);
            _note.SetBounds(wide ? left + name + gap : left, wide ? 0 : line + gap, Math.Max(1, note), line);
            _nutrition.SetBounds(width - line, wide ? 0 : line + gap, line, line);
        }
        int height = wide ? line : 2 * line + gap;
        return _open ? height + gap + ArrangeNutrition(width, height + gap, place) : height;
    }

    private int ArrangeNutrition(int width, int top, bool place)
    {
        int line = Px(ControlTokens.Height), gap = Px(6), y = top, source = Math.Min(width, Px(190));
        if (place) _source!.SetBounds(0, y, source, line);
        // The food or the result beside the source, or under it.
        bool beside = width - source - gap >= Px(200);
        int x = beside ? source + gap : 0, rest = beside ? width - source - gap : width;
        if (Source == NutritionSource.Food)
        {
            if (!beside) y += line + gap;
            if (place) _food!.SetBounds(x, y, Math.Min(rest, Px(360)), line);
        }
        y += line + gap;
        if (Source == NutritionSource.Manual)
        {
            int height = _values!.HeightFor(width);
            if (place) _values.SetBounds(0, y, width, height);
            y += height + gap;
        }
        int text = _result!.GetPreferredSize(new Size(width, 0)).Height;
        if (place) _result.SetBounds(0, y, width, text);
        return y + text + Px(8) - top;
    }
}

internal sealed class StepRow : EditorRow
{
    private readonly TextArea _text = new("StepText", "Text kroku", 2);
    private readonly FluentTextBox _tip = Input("StepTip", "Tip (nepovinný)", 500);
    private readonly Label _number = new() { TextAlign = ContentAlignment.TopRight, Font = new("Segoe UI", 10.5f, FontStyle.Bold) };

    public StepRow() : this(new RecipeStep()) { }

    public StepRow(RecipeStep step)
    {
        _text.Value = step.Text;
        _tip.Text = step.Tip;
        AddInputs(_text, _tip);
        Controls.Add(_number);
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int Number { set { _number.Text = value + "."; _text.Box.AccessibleName = "Text kroku " + value; } }
    public override Control First => _text.Box;
    public override bool Blank => (_text.Value + _tip.Text).Trim().Length == 0;
    public override string State => _text.Value + '\u001e' + _tip.Text;
    public RecipeStep Read(string section) => new() { Section = section, Text = _text.Value.Trim(), Tip = _tip.Text.Trim() };

    public override void ApplyLook(CookbookLook look)
    {
        base.ApplyLook(look);
        _number.BackColor = look.Tokens.Panel;
        _number.ForeColor = look.Ink;
    }

    protected override int ArrangeInputs(int width, bool place)
    {
        int left = Px(36), gap = Px(6), text = _text.HeightFor(width - left), tip = Px(ControlTokens.Height);
        if (place)
        {
            _number.SetBounds(0, Px(8), left - Px(8), _number.Font.Height + Px(2));
            _text.SetBounds(left, 0, width - left, text);
            _tip.SetBounds(left, text + gap, width - left, tip);
        }
        return text + gap + tip;
    }
}

/// <summary>The ordered rows of ingredients or steps with section headings between them.</summary>
internal sealed class RowList : Panel, IPageBlock, ICookbookSurface
{
    private readonly List<EditorRow> _rows = [];
    private readonly Func<EditorRow> _create;
    private CookbookLook _look = new(true);

    public RowList(string name, Func<EditorRow> create)
    {
        Name = name;
        _create = create;
    }

    public IReadOnlyList<EditorRow> Rows => _rows;
    public string State => string.Join('\u001d', _rows.Select(row => row.State));

    public void Fill(IEnumerable<(string Section, EditorRow Row)> items)
    {
        string section = "";
        foreach ((string name, EditorRow row) in items)
        {
            if (name != section) Insert(_rows.Count, new SectionRow(name));
            section = name;
            Insert(_rows.Count, row);
        }
        // An empty list starts with one row to write into; it is not saved while it is blank.
        if (_rows.Count == 0) Insert(0, _create());
        Renumber();
    }

    /// <summary>The written rows with the section they belong to. Blank rows and headings without rows are left out.</summary>
    public IEnumerable<(string Section, T Row)> Read<T>() where T : EditorRow
    {
        string section = "";
        foreach (EditorRow row in _rows)
            if (row is SectionRow heading) section = heading.Section;
            else if (!row.Blank) yield return (section, (T)row);
    }

    /// <summary>The buttons under the list.</summary>
    public Control Actions(string add)
    {
        var item = new IconButton("ui-add", add) { Name = Name + "Add" };
        var heading = new IconButton("ui-add", "Přidat sekci") { Name = Name + "AddSection" };
        item.Click += (_, _) => Add(_rows.Count, _create());
        heading.Click += (_, _) => Add(_rows.Count, new SectionRow());
        return new ButtonLine(item, heading);
    }

    public void Add(int index, EditorRow row)
    {
        Insert(index, row);
        Renumber();
        PageBody.Relayout(this);
        row.First.Focus();
    }

    private void Insert(int index, EditorRow row)
    {
        row.Moved += Shift;
        row.Removed += Remove;
        row.Entered += origin => Add(_rows.IndexOf(origin) + 1, _create());
        row.ApplyLook(_look);
        _rows.Insert(index, row);
        Controls.Add(row);
    }

    private void Shift(EditorRow row, int step)
    {
        int index = _rows.IndexOf(row), target = index + step;
        if (target < 0 || target >= _rows.Count) return;
        Control? focused = row.Controls.Cast<Control>().FirstOrDefault(control => control.Focused);
        _rows.RemoveAt(index);
        _rows.Insert(target, row);
        Renumber();
        PageBody.Relayout(this);
        // The order button at the end of the list is disabled now; keep the focus in the row.
        (focused is { Enabled: true } ? focused : row.First).Focus();
    }

    private void Remove(EditorRow row)
    {
        int index = _rows.IndexOf(row);
        _rows.RemoveAt(index);
        if (_rows.Count == 0) Insert(0, _create());
        _rows[Math.Min(index, _rows.Count - 1)].First.Focus();
        Controls.Remove(row);
        Renumber();
        PageBody.Relayout(this);
        // The row's own button is still handling its click.
        if (IsHandleCreated) BeginInvoke(row.Dispose); else row.Dispose();
    }

    private void Renumber()
    {
        int number = 0;
        for (int i = 0; i < _rows.Count; i++)
        {
            _rows[i].TabIndex = i;
            _rows[i].Place(i == 0, i == _rows.Count - 1);
            if (_rows[i] is StepRow step) step.Number = ++number;
        }
        PerformLayout();
    }

    public int HeightFor(int width) => Arrange(width, place: false);
    protected override void OnLayout(LayoutEventArgs e) { base.OnLayout(e); if (_rows is not null) Arrange(Width, place: true); }

    private int Arrange(int width, bool place)
    {
        int y = 0, gap = LogicalToDeviceUnits(8);
        foreach (EditorRow row in _rows)
        {
            int height = row.HeightFor(width);
            if (place) row.SetBounds(0, y, width, height);
            y += height + gap;
        }
        return Math.Max(0, y - gap);
    }

    public void ApplyLook(CookbookLook look)
    {
        _look = look;
        BackColor = look.Tokens.Panel;
        foreach (EditorRow row in _rows) row.ApplyLook(look);
    }
}

/// <summary>Buttons in one line, each as wide as its text.</summary>
internal sealed class ButtonLine : Panel, IPageBlock, ICookbookSurface
{
    public ButtonLine(params IconButton[] buttons) => Controls.AddRange(buttons);

    public int HeightFor(int width) => Arrange(width, place: false);

    public void ApplyLook(CookbookLook look)
    {
        BackColor = look.Tokens.Panel;
        foreach (Control child in Controls) look.Apply(child);
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        Arrange(Width, place: true);
    }

    /// <summary>Buttons that do not fit continue on the next line.</summary>
    private int Arrange(int width, bool place)
    {
        int height = LogicalToDeviceUnits(ControlTokens.Height), gap = LogicalToDeviceUnits(8), x = 0, y = 0;
        foreach (IconButton button in Controls.OfType<IconButton>())
        {
            int wide = button.NaturalWidth;
            if (x > 0 && x + wide > width) { x = 0; y += height + gap; }
            if (place) button.SetBounds(x, y, wide, height);
            x += wide + gap;
        }
        return y + height;
    }
}
