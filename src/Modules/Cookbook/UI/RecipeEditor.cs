using System.ComponentModel;
using RadimHub.Controls;
using RadimHub.Modules.Cookbook.Data;

namespace RadimHub.Modules.Cookbook.UI;

/// <summary>The form of one recipe. It changes nothing until <see cref="TryRead"/> gives a valid recipe to save.</summary>
internal sealed class RecipeEditor : Panel, ICookbookSurface
{
    private readonly FluentTextBox _title = Box("RecipeTitle", "Název receptu", 200);
    private readonly TextArea _description = new("RecipeDescription", "Popis", 2), _notes = new("RecipeNotes", "Poznámky", 3);
    private readonly FluentTextBox _servings = Box("RecipeServings", "Počet porcí", 2), _prep = Box("RecipePrep", "Příprava v minutách", 4),
        _cook = Box("RecipeCook", "Vaření v minutách", 4), _weight = Box("RecipeWeight", "Hmotnost hotového jídla v gramech", 8), _tags = Box("RecipeTags", "Štítky", 500);
    private readonly FluentComboBox _status = new() { Name = "RecipeStatus", AccessibleName = "Stav", DropDownStyle = ComboBoxStyle.DropDownList, Font = new("Segoe UI", 10) };
    private readonly CollectionChoice _collections;
    private readonly RowList _ingredients = new("Ingredients", () => new IngredientRow()), _steps = new("Steps", () => new StepRow());
    private readonly PageBody _page;
    private readonly Recipe _original;
    private readonly string _opened;

    public RecipeEditor(Recipe recipe, IReadOnlyList<RecipeCollection> collections)
    {
        Name = "RecipeEditor";
        _original = recipe;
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
        _ingredients.Fill(recipe.Ingredients.Select(item => (item.Section, (EditorRow)new IngredientRow(item))));
        _steps.Fill(recipe.Steps.Select(step => (step.Section, (EditorRow)new StepRow(step))));

        _page = new PageBody(920,
            new FormSection("Základ", new Field("Název", _title), new Field("Popis", _description),
                new FieldGrid(130, new Field("Porce", _servings), new Field("Příprava (min)", _prep), new Field("Vaření (min)", _cook),
                    new Field("Hotové jídlo (g)", _weight), new Field("Stav", _status)),
                new Field("Štítky", _tags), new Field("Kolekce", _collections)),
            new FormSection("Suroviny", _ingredients, _ingredients.Actions("Přidat surovinu")),
            new FormSection("Postup", _steps, _steps.Actions("Přidat krok")),
            new FormSection("Poznámky", _notes))
        { Dock = DockStyle.Fill };
        Controls.Add(_page);
        _opened = State();
    }

    private static FluentTextBox Box(string name, string label, int length) =>
        new() { Name = name, AccessibleName = label, MaxLength = length, Font = new("Segoe UI", 10) };

    /// <summary>Something in the form differs from the opened recipe.</summary>
    public bool Changed => State() != _opened;

    private string State() => string.Join('\u001f', new[] { _title.Text, _description.Value, _notes.Value, _servings.Text, _prep.Text, _cook.Text, _weight.Text,
        _tags.Text, _status.SelectedIndex.ToString(), _collections.State, _ingredients.State, _steps.State });

    public bool IsNew => _original.Id == 0;
    /// <summary>Esc closes the open list of the status first.</summary>
    public bool ContainsOpenList => _status.DroppedDown;

    public void FocusTitle() => _title.Focus();

    /// <summary>The recipe of the form, or null with the first problem, whose input is marked and focused.</summary>
    public Recipe? TryRead(out string? problem)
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
        problem = found;
        if (found is not null) return null;
        return new Recipe
        {
            Id = _original.Id, Created = _original.Created, Photos = _original.Photos,
            Title = _title.Text.Trim(), Description = _description.Value.Trim(), Notes = _notes.Value.Trim(),
            Servings = servings, PrepMinutes = prep, CookMinutes = cook, PreparedWeight = weight, Status = (RecipeStatus)_status.SelectedIndex,
            Tags = [.. _tags.Text.Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)],
            CollectionIds = _collections.Selected,
            Ingredients = [.. _ingredients.Read<IngredientRow>().Select(item => item.Row.Read(item.Section))],
            Steps = [.. _steps.Read<StepRow>().Select(item => item.Row.Read(item.Section))]
        };
    }

    public void ApplyLook(CookbookLook look)
    {
        BackColor = look.Tokens.Canvas;
        look.Apply(_page);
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
        int height = ArrangeInputs(Math.Max(1, width - buttons - gap), place);
        if (place)
            for (int i = 0; i < 3; i++) new[] { _up, _down, _remove }[i].SetBounds(width - buttons + i * (size + Px(2)), 0, size, size);
        return height;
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

internal sealed class IngredientRow : EditorRow
{
    private readonly FluentTextBox _quantity = Input("IngredientQuantity", "Množství", 40), _unit = Input("IngredientUnit", "Jednotka", 30),
        _name = Input("IngredientName", "Surovina", 200), _note = Input("IngredientNote", "Poznámka", 200);
    private readonly Ingredient _original;

    public IngredientRow() : this(new Ingredient()) { }

    public IngredientRow(Ingredient ingredient)
    {
        _original = ingredient;
        _quantity.Text = ingredient.Quantity is { } quantity ? Portions.EditNumber(quantity) : ingredient.QuantityText;
        _unit.Text = ingredient.Unit;
        _name.Text = ingredient.Name;
        _note.Text = ingredient.Note;
        AddInputs(_quantity, _unit, _name, _note);
    }

    public override Control First => _quantity;
    public override bool Blank => (_quantity.Text + _unit.Text + _name.Text + _note.Text).Trim().Length == 0;
    public override string State => string.Join('\u001e', _quantity.Text, _unit.Text, _name.Text, _note.Text);

    public Ingredient Read(string section)
    {
        bool number = Portions.TryParseNumber(_quantity.Text, out double quantity);
        return new Ingredient
        {
            Section = section, Quantity = number ? quantity : null, QuantityText = number ? "" : _quantity.Text.Trim(), Unit = _unit.Text.Trim(),
            Name = _name.Text.Trim(), Note = _note.Text.Trim(), Source = _original.Source, FoodId = _original.FoodId,
            ManualBasis = _original.ManualBasis, ManualValues = _original.ManualValues
        };
    }

    protected override int ArrangeInputs(int width, bool place)
    {
        int line = Px(ControlTokens.Height), gap = Px(6), quantity = Px(104), unit = Px(92), rest = width - quantity - unit - 2 * gap;
        // A narrow form has the note under the name.
        bool wide = rest >= Px(300);
        int note = wide ? rest * 2 / 5 : rest, name = wide ? rest - note - gap : rest;
        if (place)
        {
            _quantity.SetBounds(0, 0, quantity, line);
            _unit.SetBounds(quantity + gap, 0, unit, line);
            _name.SetBounds(quantity + unit + 2 * gap, 0, name, line);
            _note.SetBounds(wide ? width - note : quantity + unit + 2 * gap, wide ? 0 : line + gap, note, line);
        }
        return wide ? line : 2 * line + gap;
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
