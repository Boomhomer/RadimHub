using System.ComponentModel;
using RadimHub.Controls;
using RadimHub.Modules.Cookbook.Data;

namespace RadimHub.Modules.Cookbook.UI;

/// <summary>
/// The window of Cookbook: filters, collections and the food database in the sidebar; a list, one recipe or a form on the main
/// area. Only an open form holds unsaved changes.
/// </summary>
internal sealed class CookbookWorkspace : UserControl
{
    private readonly CookbookStore _store;
    private readonly ModuleSidebarStack _navigation = new() { Name = "CookbookNavigation" };
    private readonly ModuleSidebar _sidebar;
    private readonly SidebarTitle _collectionsTitle = new("Kolekce", "Upravit kolekce") { Name = "CollectionsTitle", Height = 34, Margin = new(12, 4, 0, 4) };
    private int _starterFoods;
    private readonly Label _heading = new() { Name = "CookbookHeading", Font = new("Segoe UI", 16, FontStyle.Bold), UseMnemonic = false, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft };
    private readonly Label _message = new() { Name = "CookbookMessage", Font = new("Segoe UI", 9.5f), UseMnemonic = false, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft };
    private readonly Label _empty = new() { Name = "CookbookEmpty", Font = new("Segoe UI", 11), UseMnemonic = false, TextAlign = ContentAlignment.TopLeft };
    private readonly FluentTextBox _search = new() { Name = "CookbookSearch", AccessibleName = "Hledat recept", PlaceholderText = "Hledat název, popis nebo štítek", Font = new("Segoe UI", 10) };
    private readonly FluentComboBox _tag = new() { Name = "CookbookTag", AccessibleName = "Štítek", DropDownStyle = ComboBoxStyle.DropDownList, Font = new("Segoe UI", 10) };
    private readonly IconButton _new = new("ui-add", "Nový recept") { Name = "CookbookNew", Primary = true };
    private readonly IconButton _import = new("ui-import", "Import") { Name = "CookbookImport" };
    private readonly FluentButton _back = new() { Name = "CookbookBack", Text = "←  Recepty", AccessibleName = "Zpět na recepty", Font = new("Segoe UI", 9.5f) };
    private readonly IconButton _edit = new("ui-edit", "Upravit") { Name = "CookbookEdit" }, _delete = new("ui-delete", "Smazat") { Name = "CookbookDelete" },
        _save = new("ui-save", "Uložit") { Name = "CookbookSave", Primary = true }, _cancel = new("ui-close", "Zrušit") { Name = "CookbookCancel" };
    private readonly IconButton _cook = new("food-pot", "Vařit") { Name = "CookbookCook", Primary = true };
    private readonly RecipeGrid _grid = new();
    private readonly RecipeDocument _document = new();
    private readonly PageBody _detail;
    private readonly FoodPage _foodPage = new();
    private readonly CollectionList _collectionList = new();
    private readonly PageBody _collectionPage;
    private readonly CookingView _cooking = new() { Visible = false };
    private readonly PhotoCache _photos;
    private readonly List<(ModuleNavigationItem Item, Filter Filter)> _filters = [];
    private readonly Filter[] _views =
    [
        new("Všechny recepty", _ => true), new("Oblíbené", recipe => recipe.Status == RecipeStatus.Favorite),
        new("Ověřené", recipe => recipe.Status == RecipeStatus.Verified), new("Chci zkusit", recipe => recipe.Status == RecipeStatus.WantToTry)
    ];
    private readonly Filter _foodView = new("Databáze surovin", _ => false, Place: Place.Foods), _collectionView = new("Kolekce receptů", _ => false, Place: Place.Collections);
    private IReadOnlyList<RecipeSummary> _recipes = [];
    private IReadOnlyList<RecipeCollection> _collections = [];
    private CookbookLook _look = new(true);
    private IReadOnlyList<FoodItem> _foods = [];
    private FormPage? _editor;
    private Recipe? _recipe;
    private Filter _filter;
    private bool _filling, _isCooking;

    private enum Place { Recipes, Foods, Collections }

    /// <summary>One view in the sidebar.</summary>
    private sealed record Filter(string Title, Func<RecipeSummary, bool> Matches, long Collection = 0, Place Place = Place.Recipes);

    internal CookbookWorkspace(string dataDirectory, Func<IDisposable>? enterWriter, bool starterFoods)
    {
        Name = "CookbookWorkspace";
        AutoScaleMode = AutoScaleMode.None;
        Dock = DockStyle.Fill;
        _store = new CookbookStore(dataDirectory, enterWriter);
        _filter = _views[0];
        _photos = new PhotoCache(_store.Photo);
        _grid.Photo = _photos.Thumbnail;
        _sidebar = new ModuleSidebar(new ModuleBrandHeader(CookbookModule.Id, "Cookbook", "Moje kuchařka"), _navigation) { Dock = DockStyle.None };
        _detail = new PageBody(1180, _document) { Name = "RecipeDetail" };
        _collectionPage = new PageBody(760, _collectionList) { Name = "CollectionPage" };
        Controls.AddRange([_sidebar, _heading, _back, _search, _tag, _new, _import, _cook, _edit, _delete, _save, _cancel, _message, _empty, _grid, _detail, _foodPage, _collectionPage, _cooking]);
        int tab = 0;
        foreach (Control control in new Control[] { _sidebar, _back, _search, _tag, _import, _new, _delete, _edit, _cook, _cancel, _save, _grid, _detail, _foodPage, _collectionPage, _cooking }) control.TabIndex = tab++;

        _search.TextChanged += (_, _) => ShowRecipes();
        _tag.SelectedIndexChanged += (_, _) => { if (!_filling) ShowRecipes(); };
        _collectionsTitle.Edit.Click += (_, _) => Select(_collectionView);
        _new.Click += (_, _) =>
        {
            if (_filter.Place == Place.Foods) Edit(() => new FoodEditor(new FoodItem()));
            else if (_filter.Place == Place.Collections) Edit(() => new CollectionEditor(new RecipeCollection()));
            else EditRecipe(new Recipe { CollectionIds = _filter.Collection == 0 ? [] : [_filter.Collection] });
        };
        _import.Click += (_, _) =>
        {
            using var dialog = new OpenFileDialog { Title = "Import receptů", Filter = "Recepty ve vzoru CSV|*.csv|Všechny soubory|*.*" };
            if (dialog.ShowDialog(FindForm()) == DialogResult.OK) ImportFrom(dialog.FileName);
        };
        _grid.Opened += OpenRecipe;
        _back.Click += (_, _) => Back();
        _edit.Click += (_, _) => { if (_recipe is not null) EditRecipe(_recipe); };
        _delete.Click += (_, _) => Delete();
        _cook.Click += (_, _) => Cook(true);
        _cooking.Closed += () => Cook(false);
        _document.PhotoOpened += OpenPhotos;
        _foodPage.Opened += food => Edit(() => new FoodEditor(food));
        _collectionList.Opened += collection => Edit(() => new CollectionEditor(collection));
        _collectionList.Ordered += ids =>
        {
            bool stored = _store.OrderCollections(ids, out string? problem);
            LoadCollections();
            if (!stored) Say(problem, failure: true);
        };
        _save.Click += (_, _) => SaveEditor();
        _cancel.Click += (_, _) => Back();

        bool opened = _store.Open(out string? error);
        // A failure only postpones them to the next opening.
        if (opened && starterFoods) _store.UpdateStarterFoods(out _);
        LoadFoods();
        LoadRecipes();
        LoadCollections();
        if (!opened)
        {
            _empty.Text = error;
            _new.Enabled = _import.Enabled = _search.Enabled = _tag.Enabled = _navigation.Enabled = false;
        }
        ShowView();
    }

    /// <summary>Tests: the answer to a question instead of a message box.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<string, DialogResult>? AskOverride { get; set; }
    internal CookbookStore Store => _store;
    internal RecipeGrid Grid => _grid;
    internal RecipeDocument Document => _document;
    internal RecipeEditor? Editor => _editor as RecipeEditor;
    internal FormPage? Form => _editor;
    internal FoodPage FoodPage => _foodPage;
    internal PhotoCache Photos => _photos;
    internal CookingView Cooking => _cooking;
    internal string Message => _message.Text;

    internal static string IconOf(RecipeCollection collection) =>
        (CookbookCatalog.CollectionIcons.FirstOrDefault(icon => icon.Key == collection.Icon) ?? CookbookCatalog.CollectionIcons[0]).Icon;

    private DialogResult Ask(string text, MessageBoxButtons buttons) =>
        AskOverride?.Invoke(text) ?? MessageBox.Show(FindForm(), text, "Cookbook", buttons, MessageBoxIcon.Question);

    // ---- List ------------------------------------------------------------------------------------------------------

    private void BuildNavigation()
    {
        _navigation.SuspendLayout();
        Control[] old = [.. _filters.Select(item => item.Item)];
        _filters.Clear();
        _navigation.Controls.Clear();
        foreach (Control item in old) item.Dispose();
        void Add(string icon, Func<Color?> color, Filter filter)
        {
            var item = new ModuleNavigationItem(filter.Title, (g, box, ink) => _look.Icon(g, icon, box, color() ?? ink, _look.Tokens.Panel))
            { Name = "CookbookFilter" + _filters.Count };
            item.Click += (_, _) => Select(filter);
            item.ApplyTheme(CookbookModule.Id, _look.Dark);
            _filters.Add((item, filter));
            _navigation.Controls.Add(item);
        }
        Add("food-recipe", () => null, _views[0]);
        Add("prio-star", () => null, _views[1]);
        Add("status-check", () => null, _views[2]);
        Add("ui-bookmark", () => null, _views[3]);
        Add("food-vegetable", () => null, _foodView);
        _navigation.Controls.Add(_collectionsTitle);
        foreach (RecipeCollection collection in _collections)
            Add(IconOf(collection), () => _look.CollectionColor(collection.Color), new(collection.Name, recipe => recipe.CollectionIds.Contains(collection.Id), collection.Id));
        // The chosen collection may have a new name, or may be gone.
        if (_filter.Collection != 0) _filter = _filters.Select(item => item.Filter).FirstOrDefault(filter => filter.Collection == _filter.Collection) ?? _views[0];
        foreach ((ModuleNavigationItem item, Filter filter) in _filters) item.IsSelected = filter == _filter;
        _navigation.ResumeLayout(true);
    }

    private void Select(Filter filter)
    {
        if (!LeaveEditor()) return;
        _filter = filter;
        CloseRecipe();
        ShowRecipes();
        ShowView();
    }

    private void LoadCollections()
    {
        if (_store.BlockReason is null) Try(() => _collections = _store.Collections());
        BuildNavigation();
        _collectionList.Show(_collections, id => _recipes.Count(recipe => recipe.CollectionIds.Contains(id)));
        ShowRecipes();
    }

    private void LoadFoods()
    {
        if (_store.BlockReason is null) Try(() => (_foods, _starterFoods) = (_store.Foods(), _store.StarterFoodsVersion()));
        _foodPage.Show(_foods);
    }

    private void LoadRecipes()
    {
        if (_store.BlockReason is null) Try(() => _recipes = _store.Recipes());
        _filling = true;
        string selected = _tag.SelectedIndex > 0 ? (string)_tag.SelectedItem! : "";
        _tag.Items.Clear();
        _tag.Items.Add("Všechny štítky");
        foreach (string tag in _recipes.SelectMany(recipe => recipe.Tags).Distinct(StringComparer.CurrentCultureIgnoreCase).Order(StringComparer.CurrentCultureIgnoreCase)) _tag.Items.Add(tag);
        _tag.SelectedIndex = Math.Max(0, _tag.Items.IndexOf(selected));
        _filling = false;
        ShowRecipes();
    }

    private void ShowRecipes()
    {
        string? tag = _tag.SelectedIndex > 0 ? (string)_tag.SelectedItem! : null;
        RecipeSummary[] shown = [.. _recipes.Where(recipe => _filter.Matches(recipe) && RecipeSearch.Matches(recipe, _search.Text) &&
            (tag is null || recipe.Tags.Contains(tag, StringComparer.CurrentCultureIgnoreCase)))];
        _grid.Show(shown, recipe => _collections.FirstOrDefault(item => item.Id == _filter.Collection) ??
            _collections.FirstOrDefault(item => recipe.CollectionIds.Contains(item.Id)));
        if (_store.BlockReason is null)
            _empty.Text = shown.Length > 0 ? "" : _recipes.Count == 0 ? "Kuchařka je zatím prázdná. Začněte tlačítkem Nový recept, nebo recepty načtěte tlačítkem Import."
                : _search.Text.Trim().Length > 0 || tag is not null ? "Hledání neodpovídá žádný recept." : "V tomto výběru zatím žádný recept není.";
        foreach ((ModuleNavigationItem item, Filter filter) in _filters) item.IsSelected = filter == _filter;
        ShowView();
    }

    // ---- Recipe ----------------------------------------------------------------------------------------------------

    internal void OpenRecipe(long id)
    {
        Recipe? recipe = null;
        if (!Try(() => recipe = _store.Recipe(id))) return;
        if (recipe is null) { LoadRecipes(); return; }
        CloseRecipe();
        _recipe = recipe;
        long? photo = (recipe.Photos.FirstOrDefault(item => item.Primary) ?? recipe.Photos.FirstOrDefault())?.Id;
        _document.Show(recipe, _collections, _foods, photo is { } main ? _photos.Full(main) : null);
        ShowView();
        _detail.ScrollToTop();
        _back.Focus();
    }

    private void CloseRecipe()
    {
        _recipe = null;
        _isCooking = false;
    }

    /// <summary>The cooking mode covers the whole module; leaving it returns to the detail with the same servings.</summary>
    private void Cook(bool on)
    {
        if (on && _recipe is not { Steps.Count: > 0 }) return;
        _isCooking = on;
        if (on) _cooking.Show(_recipe!, _document.Portions);
        ShowView();
        if (on) _cooking.FocusFirst(); else _cook.Focus();
    }

    private void Back()
    {
        // From the editor of a stored recipe back to its detail, otherwise to the list where the recipe was.
        if (_editor is not null) LeaveEditor();
        else if (_recipe is { } recipe)
        {
            CloseRecipe();
            ShowView();
            _grid.FocusRecipe(recipe.Id);
        }
    }

    /// <summary>All photos, the main one first.</summary>
    private void OpenPhotos()
    {
        if (_recipe is not { Photos.Count: > 0 } recipe) return;
        using var viewer = new PhotoViewer(recipe.Title, [.. recipe.Photos.OrderByDescending(photo => photo.Primary).Select(photo => photo.Id)], _photos, _look);
        if (FindForm() is { } window) viewer.Size = new Size(window.Width * 9 / 10, window.Height * 9 / 10);
        viewer.ShowDialog(FindForm());
    }

    private void Delete()
    {
        switch (_editor)
        {
            case FoodEditor { Food: var food }:
                int used = 0;
                if (!Try(() => used = _store.FoodUsage(food.Id))) return;
                string effect = used == 0 ? "Nejde to vrátit." : $"Používá ji {Czech.Recipes(used)}. Text suroviny v nich zůstane, ale přijdou o její nutriční hodnoty. Nejde to vrátit.";
                if (Ask($"Opravdu smazat surovinu „{food.Name}“? {effect}", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
                if (!_store.DeleteFood(food.Id, out string? problem)) { Say(problem, failure: true); return; }
                CloseEditor();
                LoadFoods();
                ShowView();
                Say("Surovina je smazaná.");
                break;
            case CollectionEditor { Collection: var collection }:
                if (Ask($"Opravdu smazat kolekci „{collection.Name}“? Recepty v ní zůstanou v kuchařce.", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
                if (!_store.DeleteCollection(collection.Id, out problem)) { Say(problem, failure: true); return; }
                CloseEditor();
                LoadRecipes();
                LoadCollections();
                Say("Kolekce je smazaná.");
                break;
            case null: DeleteRecipe(); break;
        }
    }

    private void DeleteRecipe()
    {
        if (_recipe is not { } recipe || Ask($"Opravdu smazat recept „{recipe.Title}“? Nejde to vrátit.", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
        if (!_store.DeleteRecipe(recipe.Id, out string? error)) { Say(error, failure: true); return; }
        CloseRecipe();
        LoadRecipes();
        ShowView();
        Say("Recept je smazaný.");
    }

    // ---- Editor ----------------------------------------------------------------------------------------------------

    internal void EditRecipe(Recipe recipe) => Edit(() => new RecipeEditor(recipe, _collections, _foods, _photos));

    /// <summary>Shows what the file brings; the recipes are stored only by saving that page.</summary>
    internal void ImportFrom(string path) => Edit(() => new ImportPage(RecipeImport.Load(path, _foods, _collections), _recipes, _foods));

    private void Edit(Func<FormPage> create)
    {
        if (_store.BlockReason is not null || !LeaveEditor()) return;
        _editor = create();
        _editor.ApplyLook(_look);
        Controls.Add(_editor);
        ShowView();
        _editor.FocusFirst();
    }

    public bool HasUnsavedChanges => _editor is { Changed: true };

    /// <summary>Saves the open form and shows its result. The reason when it stays open.</summary>
    public string? SaveEditor()
    {
        if (_editor is not { } form) return null;
        if (form.Save(_store) is { } problem) { Say(problem, failure: true); return problem; }
        CloseEditor();
        switch (form)
        {
            case RecipeEditor { SavedId: var saved }: LoadRecipes(); OpenRecipe(saved); break;
            case ImportPage { Added: var added }: LoadRecipes(); Say("Přidáno: " + Czech.Recipes(added) + "."); return null;
            case FoodEditor: LoadFoods(); ShowView(); _foodPage.FocusList(); break;
            default: LoadCollections(); break;
        }
        Say("Uloženo.");
        return null;
    }

    public void DiscardEditor() => CloseEditor();

    /// <summary>Asks about unsaved changes. False keeps the editor open; true leaves nothing to lose.</summary>
    public bool LeaveEditor()
    {
        if (!HasUnsavedChanges) { CloseEditor(); return true; }
        switch (Ask(_editor!.Question, MessageBoxButtons.YesNoCancel))
        {
            case DialogResult.Yes: return SaveEditor() is null;
            case DialogResult.No: DiscardEditor(); return true;
            default: return false;
        }
    }

    private void CloseEditor()
    {
        if (_editor is not { } editor) return;
        bool focused = editor.ContainsFocus;
        _editor = null;
        ShowView();
        Controls.Remove(editor);
        editor.Dispose();
        if (focused && _foodPage.Visible) _foodPage.FocusList();
    }

    // ---- View ------------------------------------------------------------------------------------------------------

    private bool Try(Action read)
    {
        try { read(); return true; }
        catch (IOException exception) { Say(exception.Message, failure: true); return false; }
    }

    private void Say(string? text, bool failure = false)
    {
        _message.Text = text ?? "";
        _message.Tag = failure;
        _message.ForeColor = failure ? _look.Tokens.Error : _look.Tokens.Muted;
        _message.AccessibleRole = failure ? AccessibleRole.Alert : AccessibleRole.StaticText;
        PerformLayout();
    }

    private void ShowView()
    {
        bool editing = _editor is not null, cooking = !editing && _isCooking, reading = !editing && !cooking && _recipe is not null,
            idle = !editing && !reading && !cooking,
            listing = idle && _filter.Place == Place.Recipes, foods = idle && _filter.Place == Place.Foods, collections = idle && _filter.Place == Place.Collections;
        string count = foods && _foods.Count > 0 ? Czech.Foods(_foods.Count(food => !food.Archived)) + (_starterFoods > 0 ? "  ·  verze databáze " + _starterFoods : "") : listing && _grid.Cards.Count > 0 ? Czech.Recipes(_grid.Cards.Count) : "";
        _collectionsTitle.Edit.Marked = _filter == _collectionView;
        SuspendLayout();
        _message.Text = "";
        _heading.Text = editing ? _editor!.Heading : _filter.Title + (count.Length == 0 ? "" : "  ·  " + count);
        _new.Text = _new.AccessibleName = foods ? "Nová surovina" : collections ? "Nová kolekce" : "Nový recept";
        _heading.Visible = !reading && !cooking;
        _sidebar.Visible = !cooking;
        _cooking.Visible = cooking;
        _search.Visible = _tag.Visible = listing;
        _new.Visible = idle;
        _import.Visible = listing;
        _foodPage.Visible = foods;
        _collectionPage.Visible = collections;
        _grid.Visible = listing && _grid.Cards.Count > 0;
        _empty.Visible = listing && _grid.Cards.Count == 0;
        _back.Visible = _edit.Visible = _detail.Visible = reading;
        _cook.Visible = reading && _recipe!.Steps.Count > 0;
        _delete.Visible = reading || _editor is { CanDelete: true };
        _save.Visible = _cancel.Visible = editing;
        ResumeLayout(true);
    }

    public void ApplyTheme(bool dark)
    {
        _look = new CookbookLook(dark);
        BackColor = _heading.BackColor = _message.BackColor = _empty.BackColor = _look.Tokens.Canvas;
        _heading.ForeColor = _look.Tokens.Text;
        _empty.ForeColor = _look.Tokens.Muted;
        _message.ForeColor = _message.Tag is true ? _look.Tokens.Error : _look.Tokens.Muted;
        _sidebar.ApplyTheme(dark);
        _navigation.BackColor = _look.Tokens.Panel;
        _collectionsTitle.ApplyLook(_look);
        foreach ((ModuleNavigationItem item, _) in _filters) item.ApplyTheme(CookbookModule.Id, dark);
        foreach (Control control in new Control[] { _search, _tag, _new, _import, _back, _cook, _edit, _delete, _save, _cancel, _grid, _detail, _foodPage, _collectionPage, _cooking }) _look.Apply(control);
        _editor?.ApplyLook(_look);
        Invalidate(true);
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        if (_detail is null) return;
        int Px(int value) => LogicalToDeviceUnits(value);
        int sidebar = Px(ModuleLayoutTokens.SidebarWidth), side = Px(24), line = Px(ControlTokens.Height), gap = Px(8), top = Px(16);
        _sidebar.SetBounds(0, 0, sidebar, Height);
        _cooking.SetBounds(0, 0, Width, Height);
        int left = sidebar + side, right = Width - side, width = Math.Max(1, right - left);

        // The bar on top: the buttons of the view on the right, the heading or the way back on the left.
        int x = right;
        _edit.Compact = _delete.Compact = false;
        _edit.Compact = _delete.Compact = _back.Visible && Px(112) + 3 * gap + _cook.NaturalWidth + _edit.NaturalWidth + _delete.NaturalWidth > width;
        foreach (IconButton button in new[] { _new, _import, _save, _cancel, _cook, _edit, _delete })
        {
            if (!button.Visible) continue;
            x -= button.NaturalWidth;
            button.SetBounds(x, top, button.NaturalWidth, line);
            x -= gap;
        }
        _back.SetBounds(left, top, Math.Clamp(x - left, 1, Px(112)), line);
        _heading.SetBounds(left, top - Px(3), Math.Max(1, x - left), line + Px(6));
        int y = top + line + Px(12);
        if (_search.Visible)
        {
            int tag = Math.Min(Px(220), width * 2 / 5);
            _search.SetBounds(left, y, Math.Max(1, Math.Min(width - tag - gap, Px(560))), line);
            _tag.SetBounds(_search.Right + gap, y, tag, line);
            y += line + Px(12);
        }
        _message.Visible = _message.Text.Length > 0;
        if (_message.Visible)
        {
            int height = _message.GetPreferredSize(new Size(width, 0)).Height;
            _message.SetBounds(left, y, width, height);
            y += height + Px(8);
        }
        _empty.SetBounds(left, y + Px(12), width, Px(120));
        foreach (Control page in new Control?[] { _grid, _detail, _foodPage, _collectionPage, _editor }.OfType<Control>()) page.SetBounds(sidebar, y, Width - sidebar, Math.Max(1, Height - y));
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        switch (keyData)
        {
            case Keys.Control | Keys.F when _search.Visible: _search.Focus(); _search.SelectAll(); return true;
            case Keys.Control | Keys.F when _foodPage.Visible: _foodPage.Search.Focus(); _foodPage.Search.SelectAll(); return true;
            case Keys.Control | Keys.N when _new.Visible && _new.Enabled: _new.PerformClick(); return true;
            case Keys.Control | Keys.S when _editor is not null: SaveEditor(); return true;
            case Keys.Escape when _search.Focused && _search.Text.Length > 0: _search.Clear(); return true;
            case Keys.Escape when _foodPage.Visible && _foodPage.Search.ContainsFocus && _foodPage.Search.Text.Length > 0: _foodPage.Search.Clear(); return true;
            case Keys.Escape when (_editor is not null && !_editor.ContainsOpenList) || _recipe is not null: Back(); return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing) _photos.Dispose();
    }
}

/// <summary>A heading in the sidebar with a button for its management.</summary>
internal sealed class SidebarTitle : Panel, ICookbookSurface
{
    private readonly Label _title;

    public SidebarTitle(string title, string edit)
    {
        _title = new Label { Text = title, Font = new("Segoe UI", 9, FontStyle.Bold), TextAlign = ContentAlignment.MiddleLeft };
        Edit = new IconButton("ui-edit", edit, showText: false) { Name = "CollectionsEdit" };
        Controls.AddRange([_title, Edit]);
    }

    public IconButton Edit { get; }

    public void ApplyLook(CookbookLook look)
    {
        BackColor = _title.BackColor = look.Tokens.Panel;
        _title.ForeColor = look.Tokens.Muted;
        Edit.ApplyLook(look);
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        if (Edit is null) return;
        Edit.SetBounds(Width - Height - 1, 1, Height, Height - 2);
        _title.SetBounds(0, 0, Math.Max(1, Edit.Left - 4), Height);
    }
}
