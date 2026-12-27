using RadimHub.Controls;
using RadimHub.Modules.Cookbook.Data;

namespace RadimHub.Modules.Cookbook.UI;

/// <summary>What a set of nutrition values applies to, and the eight values.</summary>
internal sealed class NutritionInputs : Panel, IPageBlock, ICookbookSurface
{
    public static readonly string[] Labels = ["Energie (kcal)", "Bílkoviny (g)", "Sacharidy (g)", "z toho cukry (g)", "Tuky (g)", "z toho nasycené (g)", "Vláknina (g)", "Sůl (g)"];
    private readonly FluentComboBox _basis = FormPage.Combo("NutritionBasis", "Hodnoty platí pro");
    private readonly FluentTextBox[] _values;
    private readonly FieldGrid _grid;

    public NutritionInputs(NutritionBasis basis, NutritionValues values)
    {
        _basis.Items.AddRange(["100 g", "100 ml", "1 kus"]);
        _basis.SelectedIndex = Index(basis);
        double?[] numbers = values.ToArray();
        _values = [.. Labels.Select((label, i) => new FluentTextBox { Name = "Nutrition" + i, AccessibleName = label, MaxLength = 12, Font = new("Segoe UI", 10), Text = Portions.EditNumber(numbers[i]) })];
        _grid = new FieldGrid(126, [new Field("Hodnoty platí pro", _basis), .. _values.Select((box, i) => new Field(Labels[i], box))]) { Dock = DockStyle.Fill };
        Controls.Add(_grid);
        _basis.SelectedIndexChanged += (_, _) => Changed?.Invoke();
        foreach (FluentTextBox box in _values) box.TextChanged += (_, _) => { box.InvalidInput = false; Changed?.Invoke(); };
    }

    public event Action? Changed;

    // A new item starts with the most common basis, 100 g.
    private static int Index(NutritionBasis basis) => Math.Max(0, (int)basis - 1);
    public string State => _basis.SelectedIndex + "|" + string.Join('|', _values.Select(box => box.Text));
    /// <summary>The state of the inputs filled with the values and not touched.</summary>
    public static string StateOf(NutritionBasis basis, NutritionValues values) => Index(basis) + "|" + string.Join('|', values.ToArray().Select(Portions.EditNumber));

    public NutritionBasis Basis => (NutritionBasis)(_basis.SelectedIndex + 1);

    /// <summary>The written values; a text that is not a number is left out.</summary>
    public NutritionValues Values
    {
        get
        {
            double?[] n = [.. _values.Select(box => Portions.TryParseNumber(box.Text, out double value) ? value : (double?)null)];
            return new(n[0], n[1], n[2], n[3], n[4], n[5], n[6], n[7]);
        }
    }

    /// <summary>The first box with a text that is not a number, already marked, or null.</summary>
    public FluentTextBox? FindInvalid()
    {
        FluentTextBox[] wrong = [.. _values.Where(box => box.Text.Trim().Length > 0 && !Portions.TryParseNumber(box.Text, out _))];
        foreach (FluentTextBox box in wrong) box.InvalidInput = true;
        return wrong.FirstOrDefault();
    }

    public int HeightFor(int width) => _grid.HeightFor(width);
    public void ApplyLook(CookbookLook look) { BackColor = look.Tokens.Panel; _grid.ApplyLook(look); }
}

/// <summary>The form of one food item.</summary>
internal sealed class FoodEditor : FormPage
{
    private readonly FoodItem _original;
    private readonly FluentTextBox _name = Box("FoodName", "Název suroviny", 200), _aliases = Box("FoodAliases", "Jiné názvy", 500);
    private readonly FluentComboBox _category = Combo("FoodCategory", "Kategorie");
    private readonly TextArea _note = new("FoodNote", "Poznámka", 2);
    private readonly NutritionInputs _nutrition;
    private readonly FluentTextBox _cup = Box("FoodCup", "Hrnek 240 ml váží (g)", 12), _piece = Box("FoodPiece", "Jeden kus váží (g)", 12);
    private readonly FluentCheckBox _archived = new() { Name = "FoodArchived", Text = "Archivovat, nenabízet do nových receptů", UseMnemonic = false, AutoEllipsis = true, Font = new("Segoe UI", 9.5f) };

    public FoodEditor(FoodItem food)
    {
        Name = "FoodEditor";
        _original = food;
        _nutrition = new NutritionInputs(food.Basis, food.Values);
        _category.Items.Add("Bez kategorie");
        foreach (CookbookCatalog.Choice choice in CookbookCatalog.FoodCategories) _category.Items.Add(choice.Label);
        _category.MaxDropDownItems = 16;
        _category.SelectedIndex = 1 + CookbookCatalog.FoodCategories.ToList().FindIndex(choice => choice.Key == food.Category);
        _aliases.PlaceholderText = "Oddělené čárkou";
        _name.Text = food.Name;
        _aliases.Text = string.Join(", ", food.Aliases);
        _note.Value = food.Note;
        _archived.Checked = food.Archived;
        _cup.Text = Portions.EditNumber(food.Weights.Cup);
        _piece.Text = Portions.EditNumber(food.Weights.Piece);
        foreach (FluentTextBox box in new[] { _cup, _piece }) box.TextChanged += (_, _) => box.InvalidInput = false;
        Show(new FormSection("Základ", new Field("Název", _name), new FieldGrid(240, new Field("Kategorie", _category), new Field("Jiné názvy", _aliases)),
                new Field("Poznámka", _note), _archived),
            new FormSection("Nutriční hodnoty", _nutrition),
            new FormSection("Přepočet hrnků, lžic a kusů", new FieldGrid(240, new Field(_cup.AccessibleName!, _cup), new Field(_piece.AccessibleName!, _piece))));
    }

    public override string Heading => _original.Id == 0 ? "Nová surovina" : "Úprava suroviny";
    public override string Question => "Surovina má neuložené změny. Uložit je?";
    public override bool CanDelete => _original.Id != 0;
    public FoodItem Food => _original;
    protected override string State => string.Join('\u001f', _name.Text, _aliases.Text, _category.SelectedIndex, _note.Value, _archived.Checked, _nutrition.State, _cup.Text, _piece.Text);
    public override void FocusFirst() => _name.Focus();

    public override string? Save(CookbookStore store)
    {
        _name.InvalidInput = false;
        if (_name.Text.Trim().Length == 0)
        {
            _name.InvalidInput = true;
            _name.Focus();
            return "Vyplňte název suroviny.";
        }
        if (_nutrition.FindInvalid() is { } wrong)
        {
            wrong.Focus();
            return wrong.AccessibleName + ": napište nezáporné číslo, nebo nechte prázdné.";
        }
        double? cup = Weight(_cup), piece = Weight(_piece);
        if (new[] { _cup, _piece }.FirstOrDefault(box => box.InvalidInput) is { } weight)
        {
            weight.Focus();
            return weight.AccessibleName + ": napište číslo větší než nula, nebo nechte prázdné.";
        }
        var food = new FoodItem
        {
            Id = _original.Id, Name = _name.Text.Trim(), Aliases = Names(_aliases.Text), Note = _note.Value.Trim(), Archived = _archived.Checked,
            Category = _category.SelectedIndex == 0 ? "" : CookbookCatalog.FoodCategories[_category.SelectedIndex - 1].Key,
            Basis = _nutrition.Basis, Values = _nutrition.Values, Weights = new(cup, piece)
        };
        return store.SaveFood(food, out string? error) ? null : error;
    }

    private static double? Weight(FluentTextBox box)
    {
        if (Portions.TryParseNumber(box.Text, out double grams) && grams > 0) return grams;
        box.InvalidInput = box.Text.Trim().Length > 0;
        return null;
    }
}

/// <summary>The food items with their search. The list draws only the visible lines, so it stays quick with hundreds of items.</summary>
internal sealed class FoodPage : Panel, ICookbookSurface
{
    private readonly FluentTextBox _search = new() { Name = "FoodSearch", AccessibleName = "Hledat surovinu", PlaceholderText = "Hledat surovinu", Font = new("Segoe UI", 10) };
    private readonly FluentComboBox _category = FormPage.Combo("FoodFilter", "Kategorie");
    private readonly FluentCheckBox _archived = new() { Name = "FoodShowArchived", Text = "Zobrazit archivované", UseMnemonic = false, AutoEllipsis = true, Font = new("Segoe UI", 9.5f) };
    private readonly Label _empty = new() { Name = "FoodEmpty", Font = new("Segoe UI", 11), UseMnemonic = false };
    private readonly FoodList _list = new();
    private IReadOnlyList<FoodItem> _foods = [];
    private bool _filling;

    public FoodPage()
    {
        Name = "FoodPage";
        _category.MaxDropDownItems = 16;
        Controls.AddRange([_search, _category, _archived, _list, _empty]);
        _search.TextChanged += (_, _) => Refill();
        _category.SelectedIndexChanged += (_, _) => { if (!_filling) Refill(); };
        _archived.CheckedChanged += (_, _) => Refill();
        _list.Opened += food => Opened?.Invoke(food);
    }

    public event Action<FoodItem>? Opened;
    public FluentTextBox Search => _search;
    internal IReadOnlyList<FoodItem> Shown => [.. _list.Items.Cast<FoodItem>()];
    internal FoodList List => _list;

    public void Show(IReadOnlyList<FoodItem> foods)
    {
        _foods = foods;
        _filling = true;
        string selected = _category.SelectedIndex > 0 ? (string)_category.SelectedItem! : "";
        _category.Items.Clear();
        _category.Items.Add("Všechny kategorie");
        foreach (CookbookCatalog.Choice choice in CookbookCatalog.FoodCategories.Where(choice => foods.Any(food => food.Category == choice.Key))) _category.Items.Add(choice.Label);
        _category.SelectedIndex = Math.Max(0, _category.Items.IndexOf(selected));
        _filling = false;
        Refill();
    }

    private void Refill()
    {
        string? key = _category.SelectedIndex > 0 ? CookbookCatalog.FoodCategories.First(choice => choice.Label == (string)_category.SelectedItem!).Key : null;
        FoodItem[] shown = [.. _foods.Where(food => (_archived.Checked || !food.Archived) && (key is null || food.Category == key) && RecipeSearch.Matches(food, _search.Text))];
        long selected = (_list.SelectedItem as FoodItem)?.Id ?? 0;
        _list.BeginUpdate();
        _list.Items.Clear();
        _list.Items.AddRange(shown);
        _list.SelectedIndex = Math.Max(shown.Length > 0 ? 0 : -1, Array.FindIndex(shown, food => food.Id == selected));
        _list.EndUpdate();
        _empty.Text = _foods.Count == 0 ? "Databáze surovin je zatím prázdná. Přidejte suroviny s nutričními hodnotami a recepty z nich spočítají hodnoty jídla."
            : "Výběru neodpovídá žádná surovina.";
        _empty.Visible = shown.Length == 0;
        _list.Visible = shown.Length > 0;
    }

    public void FocusList() { if (_list.Visible) _list.Focus(); else _search.Focus(); }

    public void ApplyLook(CookbookLook look)
    {
        BackColor = _empty.BackColor = look.Tokens.Canvas;
        _empty.ForeColor = look.Tokens.Muted;
        foreach (Control control in new Control[] { _search, _category, _archived, _list }) look.Apply(control);
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        if (_list is null) return;
        int Px(int value) => LogicalToDeviceUnits(value);
        int left = Px(24), gap = Px(8), line = Px(ControlTokens.Height), width = Math.Max(1, Width - 2 * left), y = 0;
        int category = Math.Min(Px(200), width * 2 / 5), check = Math.Min(width, _archived.GetPreferredSize(Size.Empty).Width + Px(6));
        bool one = width >= Px(260) + category + check + 2 * gap;
        int search = Math.Min(Px(460), width - category - gap - (one ? check + gap : 0));
        _search.SetBounds(left, y, Math.Max(1, search), line);
        _category.SetBounds(_search.Right + gap, y, category, line);
        if (!one) y += line + Px(4);
        _archived.SetBounds(one ? _category.Right + Px(14) : left, y, one ? Math.Min(check, left + width - _category.Right - Px(14)) : check, line);
        y += line + Px(12);
        _list.SetBounds(left, y, Math.Min(width, Px(1180)), Math.Max(1, Height - y - Px(16)));
        _empty.SetBounds(left, y + Px(12), Math.Min(width, Px(620)), Px(120));
    }
}

/// <summary>One line for a food item: category icon, name, category with other names, and energy.</summary>
internal sealed class FoodList : ListBox, ICookbookSurface
{
    private readonly Font _name = new("Segoe UI", 10.5f, FontStyle.Bold), _small = new("Segoe UI", 9);
    private CookbookLook _look = new(true);

    public FoodList()
    {
        Name = "FoodList";
        AccessibleName = "Suroviny";
        DrawMode = DrawMode.OwnerDrawFixed;
        BorderStyle = BorderStyle.None;
        IntegralHeight = false;
        DisplayMember = nameof(FoodItem.Name);
    }

    public event Action<FoodItem>? Opened;

    public void ApplyLook(CookbookLook look)
    {
        _look = look;
        BackColor = look.Tokens.Canvas;
        ForeColor = look.Tokens.Text;
        look.ScrollBars(this);
        Invalidate();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        ItemHeight = Math.Min(255, _name.Height + _small.Height + LogicalToDeviceUnits(18));
        _look.ScrollBars(this);
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        if (e.Button == MouseButtons.Left && IndexFromPoint(e.Location) is var index && index >= 0 && index < Items.Count) Opened?.Invoke((FoodItem)Items[index]);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData != Keys.Enter || SelectedItem is not FoodItem food) return base.ProcessCmdKey(ref msg, keyData);
        Opened?.Invoke(food);
        return true;
    }

    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

    internal static string Energy(FoodItem food) => food.Values.Calories is not { } calories ? "Bez energie" :
        Portions.FormatNumber(Math.Round(calories)) + " kcal / " + food.Basis switch { NutritionBasis.Per100Milliliters => "100 ml", NutritionBasis.PerPiece => "kus", _ => "100 g" };

    protected override void OnDrawItem(DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= Items.Count || e.Bounds.Width < 1) return;
        var food = (FoodItem)Items[e.Index];
        Graphics g = e.Graphics;
        int Px(int value) => LogicalToDeviceUnits(value);
        using (var back = new SolidBrush(BackColor)) g.FillRectangle(back, e.Bounds);
        bool selected = Focused && (e.State & DrawItemState.Selected) != 0;
        var card = new RectangleF(e.Bounds.X + 1, e.Bounds.Y + 1, e.Bounds.Width - 3, e.Bounds.Height - Px(5));
        Paint2.Round(g, card, Px(8), _look.Tokens.Panel, selected ? _look.Accent : _look.Tokens.Border, selected ? Px(2) : 1);
        CookbookCatalog.Choice? category = CookbookCatalog.FoodCategories.FirstOrDefault(choice => choice.Key == food.Category);
        int icon = Px(22), pad = Px(12), middle = (int)(card.Y + card.Height / 2);
        _look.Icon(g, category?.Icon ?? "food-recipe", new(card.X + pad, middle - icon / 2f, icon, icon), food.Archived ? _look.Tokens.Muted : _look.Ink, _look.Tokens.Panel);
        const TextFormatFlags flags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter;
        string energy = Energy(food);
        int right = (int)card.Right - pad, amount = Math.Min((int)card.Width / 3, TextRenderer.MeasureText(g, energy, _small, Size.Empty, TextFormatFlags.NoPadding).Width);
        TextRenderer.DrawText(g, energy, _small, new Rectangle(right - amount, (int)card.Y, amount, (int)card.Height), _look.Tokens.Muted, flags | TextFormatFlags.Right);
        int left = (int)card.X + pad + icon + pad, width = right - amount - pad - left, top = middle - (_name.Height + _small.Height) / 2;
        TextRenderer.DrawText(g, food.Name, _name, new Rectangle(left, top, width, _name.Height), food.Archived ? _look.Tokens.Muted : _look.Tokens.Text, flags);
        string about = string.Join(" · ", new[] { food.Archived ? "Archivováno" : "", category?.Label ?? "Bez kategorie", string.Join(", ", food.Aliases) }.Where(part => part.Length > 0));
        TextRenderer.DrawText(g, about, _small, new Rectangle(left, top + _name.Height, width, _small.Height), _look.Tokens.Muted, flags);
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing) { _name.Dispose(); _small.Dispose(); }
    }
}
