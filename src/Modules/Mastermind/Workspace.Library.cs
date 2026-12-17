using RadimHub.Controls;

namespace RadimHub.Mastermind;

internal sealed partial class Workspace
{
    private Library library = Library.Empty;
    private readonly ListBox recent = new() { Dock = DockStyle.Fill, AccessibleName = "Oblíbené a nedávné mapy" };

    private void BuildLibrary(Panel body)
    {
        var open = new FluentButton { Dock = DockStyle.Bottom, Text = "Knihovna…", Height = 32 };
        open.Click += (_, _) => ShowLibrary();
        recent.DoubleClick += (_, _) =>
        {
            if (recent.SelectedItem is LibraryEntry entry) OpenMap(managed.Resolve(entry.Path));
        };
        recent.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Enter || recent.SelectedItem is not LibraryEntry entry) return;
            e.SuppressKeyPress = true;
            OpenMap(managed.Resolve(entry.Path));
        };
        body.Controls.Add(recent);
        body.Controls.Add(open);
        body.Controls.Add(title);
        try { library = managed.ReadLibrary(); }
        catch (Exception e) when (MapFile.Expected(e)) { notice = "Knihovnu nelze načíst"; }
        RefreshRecent();
    }

    private bool ChangeLibrary(Func<Library, Library> change, bool notify = true)
    {
        try
        {
            using var writes = enterWriter?.Invoke();
            var next = change(managed.ReadLibrary());
            managed.WriteLibrary(next);
            library = next;
            RefreshRecent();
            return true;
        }
        catch (Exception e) when (MapFile.Expected(e))
        {
            notice = "Knihovnu nelze uložit";
            UpdateStatus();
            if (notify) Warn($"Knihovnu nelze uložit.\n{e.Message}");
            return false;
        }
    }

    private void RefreshRecent()
    {
        recent.Items.Clear();
        recent.Items.AddRange(library.Find("").Take(20).ToArray());
    }

    private void ShowLibrary()
    {
        Finish();
        using var dialog = Dialog("Knihovna map", new(675, 420));
        var grid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Padding = new(8) };
        grid.RowStyles.Add(new(SizeType.AutoSize));
        grid.RowStyles.Add(new(SizeType.AutoSize));
        grid.RowStyles.Add(new(SizeType.Percent, 100));
        grid.RowStyles.Add(new(SizeType.AutoSize));
        grid.RowStyles.Add(new(SizeType.AutoSize));
        var query = new TextBox { Dock = DockStyle.Top, PlaceholderText = "Hledat podle názvu mapy",
            AccessibleName = "Název mapy" };
        var groups = new ComboBox { Dock = DockStyle.Top, DropDownStyle = ComboBoxStyle.DropDownList,
            AccessibleName = "Skupina map" };
        var results = new ListBox { Dock = DockStyle.Fill, AccessibleName = "Mapy v knihovně" };
        var details = new Label { Dock = DockStyle.Fill, Height = 44, AutoEllipsis = true };
        var open = new FluentButton { Text = "Otevřít", AutoSize = true, DialogResult = DialogResult.OK };
        var favorite = new FluentButton { Text = "Oblíbená", AutoSize = true };
        var group = new FluentButton { Text = "Skupina…", AutoSize = true };
        var remove = new FluentButton { Text = "Odebrat z knihovny", AutoSize = true };
        string[] names = [];
        void Filter()
        {
            var current = (results.SelectedItem as LibraryEntry)?.Path;
            results.Items.Clear();
            int filter = groups.SelectedIndex;
            results.Items.AddRange(library.Find(query.Text.Trim()).Where(m => filter switch
            {
                1 => m.Favorite,
                >= 2 => string.Equals(m.Group, names[filter - 2], StringComparison.CurrentCultureIgnoreCase),
                _ => true
            }).ToArray());
            if (results.Items.Count > 0) results.SelectedIndex = Math.Max(0, results.Items.Cast<LibraryEntry>()
                .ToList().FindIndex(m => m.Path == current));
            var entry = results.SelectedItem as LibraryEntry;
            open.Enabled = favorite.Enabled = group.Enabled = remove.Enabled = entry != null;
        }
        void UpdateGroups()
        {
            string? old = groups.SelectedItem as string;
            names = library.Maps.Select(m => m.Group).Where(n => n.Length > 0)
                .Distinct(StringComparer.CurrentCultureIgnoreCase).Order().ToArray();
            groups.Items.Clear();
            groups.Items.AddRange(["Všechny a nedávné", "Oblíbené", .. names.Select(n => $"Skupina · {n}")]);
            groups.SelectedIndex = old == null ? 0 : Math.Max(0, groups.Items.IndexOf(old));
        }
        query.TextChanged += (_, _) => Filter();
        groups.SelectedIndexChanged += (_, _) => Filter();
        results.SelectedIndexChanged += (_, _) =>
        {
            var entry = results.SelectedItem as LibraryEntry;
            open.Enabled = favorite.Enabled = group.Enabled = remove.Enabled = entry != null;
            var location = entry != null && ManagedMaps.ValidName(entry.Path) ? "Spravovaná mapa" : "Mapa mimo zálohu";
            details.Text = entry == null ? "" :
                $"{managed.Resolve(entry.Path)}\n{location}  ·  {entry.Group}  ·  {entry.Opened.LocalDateTime:g}";
            favorite.Text = entry?.Favorite == true ? "Odebrat hvězdu" : "Označit hvězdou";
        };
        results.DoubleClick += (_, _) => open.PerformClick();
        favorite.Click += (_, _) =>
        {
            if (results.SelectedItem is LibraryEntry entry
                && ChangeLibrary(l => l.Change(entry with { Favorite = !entry.Favorite }))) Filter();
        };
        group.Click += (_, _) =>
        {
            if (results.SelectedItem is not LibraryEntry entry) return;
            using var picker = Dialog("Skupina mapy", new(410, 107));
            var panel = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Padding = new(8) };
            var name = new ComboBox { Dock = DockStyle.Top, Text = entry.Group, MaxLength = 80, AccessibleName = "Skupina" };
            name.Items.AddRange(names);
            var ok = new FluentButton { Text = "Použít", AutoSize = true, DialogResult = DialogResult.OK };
            panel.Controls.Add(new Label { Text = "Zadejte nebo vyberte skupinu. Prázdná volba ji odebere.", AutoSize = true });
            panel.Controls.Add(name);
            panel.Controls.Add(Actions(picker, ok));
            picker.Controls.Add(panel);
            picker.AcceptButton = ok;
            if (picker.ShowDialog(dialog) == DialogResult.OK
                && ChangeLibrary(l => l.Change(entry with { Group = name.Text.Trim() }))) UpdateGroups();
        };
        remove.Click += (_, _) =>
        {
            if (results.SelectedItem is LibraryEntry entry
                && ChangeLibrary(l => l with { Maps = l.Maps.Where(m => m.Path != entry.Path).ToArray() }))
                UpdateGroups();
        };
        grid.Controls.Add(query);
        grid.Controls.Add(groups);
        grid.Controls.Add(results);
        grid.Controls.Add(details);
        grid.Controls.Add(Actions(dialog, open, favorite, group, remove));
        dialog.Controls.Add(grid);
        dialog.AcceptButton = open;
        UpdateGroups();
        if (dialog.ShowDialog(this) == DialogResult.OK && results.SelectedItem is LibraryEntry selectedMap)
            OpenMap(managed.Resolve(selectedMap.Path));
    }

    private void BuildThemeMenu()
    {
        var themes = new ToolStripDropDownButton("Motiv") { AccessibleName = "Motivy listu" };
        tools.Items.Add(themes);
        themes.DropDownOpening += (_, _) =>
        {
            Finish();
            while (themes.DropDownItems.Count > 0) themes.DropDownItems[0].Dispose();
            void Add(string name, MapTheme theme) => themes.DropDownItems.Add(name.Replace("&", "&&"),
                null, (_, _) => Apply(theme.Apply(Document), true));
            Add("Modrý", MapTheme.Blue);
            Add("Lesní", MapTheme.Forest);
            Add("Noční", MapTheme.Night);
            themes.DropDownItems.Add(new ToolStripSeparator());
            foreach (var item in library.Themes) Add(item.Name, item.Theme);
            themes.DropDownItems.Add("Uložit vlastní motiv…", null, (_, _) =>
            {
                if (AskName("Vlastní motiv", "Název motivu") is not { } name) return;
                bool Same(NamedTheme t) => t.Name.Equals(name, StringComparison.CurrentCultureIgnoreCase);
                if (library.Themes.Any(Same) && MessageBox.Show(this, $"Nahradit motiv „{name}“?", "Mastermind",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
                ChangeLibrary(l => l with { Themes = [.. l.Themes.Where(t => !Same(t)), new(name, MapTheme.From(Document))] });
            });
        };
    }
}
