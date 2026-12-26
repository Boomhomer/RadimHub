using System.ComponentModel;
using RadimHub.Controls;
using RadimHub.Modules.Cookbook.Data;

namespace RadimHub.Modules.Cookbook.UI;

/// <summary>
/// The window of Cookbook: filters and collections in the sidebar; the recipe list, one recipe or its editor on the main area.
/// Only the editor holds unsaved changes.
/// </summary>
internal sealed class CookbookWorkspace : UserControl
{
    private readonly CookbookStore _store;
    private readonly ModuleSidebarStack _navigation = new() { Name = "CookbookNavigation" };
    private readonly ModuleSidebar _sidebar;
    private readonly Label _collectionsTitle = new() { Text = "Kolekce", Font = new("Segoe UI", 9, FontStyle.Bold), Height = 30, TextAlign = ContentAlignment.BottomLeft, Margin = new(12, 0, 0, 4) };
    private readonly Label _heading = new() { Name = "CookbookHeading", Font = new("Segoe UI", 16, FontStyle.Bold), UseMnemonic = false, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft };
    private readonly Label _message = new() { Name = "CookbookMessage", Font = new("Segoe UI", 9.5f), UseMnemonic = false, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft };
    private readonly Label _empty = new() { Name = "CookbookEmpty", Font = new("Segoe UI", 11), UseMnemonic = false, TextAlign = ContentAlignment.TopLeft };
    private readonly FluentTextBox _search = new() { Name = "CookbookSearch", AccessibleName = "Hledat recept", PlaceholderText = "Hledat název, popis nebo štítek", Font = new("Segoe UI", 10) };
    private readonly FluentComboBox _tag = new() { Name = "CookbookTag", AccessibleName = "Štítek", DropDownStyle = ComboBoxStyle.DropDownList, Font = new("Segoe UI", 10) };
    private readonly IconButton _new = new("ui-add", "Nový recept") { Name = "CookbookNew", Primary = true };
    private readonly FluentButton _back = new() { Name = "CookbookBack", Text = "←  Recepty", AccessibleName = "Zpět na recepty", Font = new("Segoe UI", 9.5f) };
    private readonly IconButton _edit = new("ui-edit", "Upravit") { Name = "CookbookEdit" }, _delete = new("ui-delete", "Smazat") { Name = "CookbookDelete" },
        _save = new("ui-save", "Uložit") { Name = "CookbookSave", Primary = true }, _cancel = new("ui-close", "Zrušit") { Name = "CookbookCancel" };
    private readonly RecipeGrid _grid = new();
    private readonly RecipeDocument _document = new();
    private readonly PageBody _detail;
    private readonly List<(ModuleNavigationItem Item, Filter Filter)> _filters = [];
    private IReadOnlyList<RecipeSummary> _recipes = [];
    private IReadOnlyList<RecipeCollection> _collections = [];
    private CookbookLook _look = new(true);
    private RecipeEditor? _editor;
    private Recipe? _recipe;
    private Filter _filter = new("Všechny recepty", _ => true);
    private bool _filling;

    /// <summary>One view of the list in the sidebar.</summary>
    private sealed record Filter(string Title, Func<RecipeSummary, bool> Matches, long Collection = 0);

    internal CookbookWorkspace(string dataDirectory, Func<IDisposable>? enterWriter)
    {
        Name = "CookbookWorkspace";
        AutoScaleMode = AutoScaleMode.None;
        Dock = DockStyle.Fill;
        _store = new CookbookStore(dataDirectory, enterWriter);
        _sidebar = new ModuleSidebar(new ModuleBrandHeader(CookbookModule.Id, "Cookbook", "Moje kuchařka"), _navigation) { Dock = DockStyle.None };
        _detail = new PageBody(1180, _document) { Name = "RecipeDetail" };
        Controls.AddRange([_sidebar, _heading, _back, _search, _tag, _new, _edit, _delete, _save, _cancel, _message, _empty, _grid, _detail]);
        int tab = 0;
        foreach (Control control in new Control[] { _sidebar, _back, _search, _tag, _new, _edit, _delete, _cancel, _save, _grid, _detail }) control.TabIndex = tab++;

        _search.TextChanged += (_, _) => ShowRecipes();
        _tag.SelectedIndexChanged += (_, _) => { if (!_filling) ShowRecipes(); };
        _new.Click += (_, _) => EditRecipe(new Recipe { CollectionIds = _filter.Collection == 0 ? [] : [_filter.Collection] });
        _grid.Opened += OpenRecipe;
        _back.Click += (_, _) => Back();
        _edit.Click += (_, _) => { if (_recipe is not null) EditRecipe(_recipe); };
        _delete.Click += (_, _) => DeleteRecipe();
        _save.Click += (_, _) => SaveEditor();
        _cancel.Click += (_, _) => Back();

        bool opened = _store.Open(out string? error);
        BuildNavigation();
        LoadRecipes();
        if (!opened)
        {
            _empty.Text = error;
            _new.Enabled = _search.Enabled = _tag.Enabled = false;
        }
        ShowView();
    }

    /// <summary>Tests: the answer to a question instead of a message box.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<string, DialogResult>? AskOverride { get; set; }
    internal CookbookStore Store => _store;
    internal RecipeGrid Grid => _grid;
    internal RecipeDocument Document => _document;
    internal RecipeEditor? Editor => _editor;
    internal string Message => _message.Text;

    internal static string IconOf(RecipeCollection collection) =>
        (CookbookCatalog.CollectionIcons.FirstOrDefault(icon => icon.Key == collection.Icon) ?? CookbookCatalog.CollectionIcons[0]).Icon;

    private DialogResult Ask(string text, MessageBoxButtons buttons) =>
        AskOverride?.Invoke(text) ?? MessageBox.Show(FindForm(), text, "Cookbook", buttons, MessageBoxIcon.Question);

    // ---- List ------------------------------------------------------------------------------------------------------

    private void BuildNavigation()
    {
        if (_store.BlockReason is null) Try(() => _collections = _store.Collections());
        _navigation.SuspendLayout();
        void Add(string icon, Func<Color?> color, Filter filter)
        {
            var item = new ModuleNavigationItem(filter.Title, (g, box, ink) => _look.Icon(g, icon, box, color() ?? ink, _look.Tokens.Panel))
            { Name = "CookbookFilter" + _filters.Count };
            item.Click += (_, _) => Select(filter);
            _filters.Add((item, filter));
            _navigation.Controls.Add(item);
        }
        Add("food-recipe", () => null, _filter);
        Add("prio-star", () => null, new("Oblíbené", recipe => recipe.Status == RecipeStatus.Favorite));
        Add("status-check", () => null, new("Ověřené", recipe => recipe.Status == RecipeStatus.Verified));
        Add("ui-bookmark", () => null, new("Chci zkusit", recipe => recipe.Status == RecipeStatus.WantToTry));
        if (_collections.Count > 0) _navigation.Controls.Add(_collectionsTitle);
        foreach (RecipeCollection collection in _collections)
            Add(IconOf(collection), () => _look.CollectionColor(collection.Color), new(collection.Name, recipe => recipe.CollectionIds.Contains(collection.Id), collection.Id));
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
            _empty.Text = shown.Length > 0 ? "" : _recipes.Count == 0 ? "Kuchařka je zatím prázdná. Začněte tlačítkem Nový recept."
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
        _recipe = recipe;
        _document.Show(recipe, _collections);
        ShowView();
        _detail.ScrollToTop();
        _back.Focus();
    }

    private void CloseRecipe() => _recipe = null;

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

    internal void EditRecipe(Recipe recipe)
    {
        if (_store.BlockReason is not null || !LeaveEditor()) return;
        CloseEditor();
        _editor = new RecipeEditor(recipe, _collections);
        _editor.ApplyLook(_look);
        Controls.Add(_editor);
        ShowView();
        _editor.FocusTitle();
    }

    public bool HasUnsavedChanges => _editor is { Changed: true };

    /// <summary>Saves the open recipe and shows it. The reason when it stays open.</summary>
    public string? SaveEditor()
    {
        if (_editor is null) return null;
        Recipe? recipe = _editor.TryRead(out string? problem);
        if (recipe is null || !_store.SaveRecipe(recipe, out problem)) { Say(problem, failure: true); return problem; }
        DiscardEditor();
        LoadRecipes();
        OpenRecipe(recipe.Id);
        Say("Uloženo.");
        return null;
    }

    public void DiscardEditor() => CloseEditor();

    /// <summary>Asks about unsaved changes. False keeps the editor open; true leaves nothing to lose.</summary>
    public bool LeaveEditor()
    {
        if (!HasUnsavedChanges) { CloseEditor(); return true; }
        switch (Ask("Recept má neuložené změny. Uložit je?", MessageBoxButtons.YesNoCancel))
        {
            case DialogResult.Yes: return SaveEditor() is null;
            case DialogResult.No: DiscardEditor(); return true;
            default: return false;
        }
    }

    private void CloseEditor()
    {
        if (_editor is not { } editor) return;
        _editor = null;
        ShowView();
        Controls.Remove(editor);
        editor.Dispose();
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
        bool editing = _editor is not null, reading = !editing && _recipe is not null, listing = !editing && !reading;
        SuspendLayout();
        _message.Text = "";
        _heading.Text = editing ? _editor!.IsNew ? "Nový recept" : "Úprava receptu" : _filter.Title + (_grid.Cards.Count == 0 ? "" : $"  ·  {Czech.Recipes(_grid.Cards.Count)}");
        _heading.Visible = !reading;
        _search.Visible = _tag.Visible = _new.Visible = listing;
        _grid.Visible = listing && _grid.Cards.Count > 0;
        _empty.Visible = listing && _grid.Cards.Count == 0;
        _back.Visible = _edit.Visible = _delete.Visible = _detail.Visible = reading;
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
        _navigation.BackColor = _collectionsTitle.BackColor = _look.Tokens.Panel;
        _collectionsTitle.ForeColor = _look.Tokens.Muted;
        foreach ((ModuleNavigationItem item, _) in _filters) item.ApplyTheme(CookbookModule.Id, dark);
        foreach (Control control in new Control[] { _search, _tag, _new, _back, _edit, _delete, _save, _cancel, _grid, _detail }) _look.Apply(control);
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
        int left = sidebar + side, right = Width - side, width = Math.Max(1, right - left);

        // The bar on top: the buttons of the view on the right, the heading or the way back on the left.
        int x = right;
        foreach (IconButton button in new[] { _new, _save, _cancel, _edit, _delete })
        {
            if (!button.Visible) continue;
            x -= button.NaturalWidth;
            button.SetBounds(x, top, button.NaturalWidth, line);
            x -= gap;
        }
        _back.SetBounds(left, top, Px(112), line);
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
        foreach (Control page in new Control?[] { _grid, _detail, _editor }.OfType<Control>()) page.SetBounds(sidebar, y, Width - sidebar, Math.Max(1, Height - y));
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        switch (keyData)
        {
            case Keys.Control | Keys.F when _search.Visible: _search.Focus(); _search.SelectAll(); return true;
            case Keys.Control | Keys.N when _new.Visible && _new.Enabled: _new.PerformClick(); return true;
            case Keys.Control | Keys.S when _editor is not null: SaveEditor(); return true;
            case Keys.Escape when _search.Focused && _search.Text.Length > 0: _search.Clear(); return true;
            case Keys.Escape when (_editor is not null && !_editor.ContainsOpenList) || _recipe is not null: Back(); return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }
}
