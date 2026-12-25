using System.Drawing.Drawing2D;
using RadimHub.Controls;
using RadimHub.VisualIdentity;

namespace RadimHub.Mastermind;

internal sealed partial class Workspace
{
    private Library library = Library.Empty;
    private readonly Panel libraryHeader = new() { Dock = DockStyle.Top, Height = 86, Padding = new(12, 10, 10, 8) };
    private readonly Panel libraryFilterPanel = new() { Dock = DockStyle.Top, Height = 74, Padding = new(10, 4, 10, 6) };
    private readonly FluentTextBox librarySearch = new()
    {
        Dock = DockStyle.Top, PlaceholderText = "Filtrovat mapy…", AccessibleName = "Filtr knihovny map", Height = 30
    };
    private readonly FluentComboBox libraryGroupFilter = new()
    {
        Dock = DockStyle.Top, DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "Skupina v knihovně", Height = 30
    };
    private readonly ListBox recent = new()
    {
        Dock = DockStyle.Fill, BorderStyle = BorderStyle.None, DrawMode = DrawMode.OwnerDrawFixed,
        ItemHeight = 38, IntegralHeight = false, AccessibleName = "Oblíbené a nedávné mapy"
    };
    private readonly Panel libraryFooter = new() { Dock = DockStyle.Bottom, Height = 46, Padding = new(10, 6, 10, 8) };
    private readonly Label docSubtitle = new() { Dock = DockStyle.Bottom, Height = 18, AutoEllipsis = true, Font = new Font("Segoe UI", 8.5f) };
    private string[] sidebarGroupNames = [];

    private void BuildLibrary(Panel host)
    {
        host.Controls.Clear();
        host.Paint += (_, e) =>
        {
            var t = ControlTokens.For(darkTheme);
            using var pen = new Pen(t.Border);
            e.Graphics.DrawLine(pen, host.Width - 1, 0, host.Width - 1, host.Height);
        };

        // Compact header with Mastermind compact artwork + active document title
        var brandRow = new Panel { Dock = DockStyle.Top, Height = 30 };
        var mark = new PictureBox { Dock = DockStyle.Left, Width = 28, AccessibleName = "Značka Mastermind", AccessibleRole = AccessibleRole.Graphic };
        mark.Paint += (_, e) =>
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            int s = Math.Min(mark.Width, mark.Height) - 4;
            var identity = ModuleIdentity.For("Mastermind");
            ModuleArtworkDrawing.Draw(e.Graphics, new RectangleF(1, (mark.Height - s) / 2f, s, s),
                identity.Motif, darkTheme ? identity.Highlight : identity.LightInk, identity.AccentFor(darkTheme), ArtworkMode.Compact);
        };
        var brandTitle = new Label
        {
            Text = "Mastermind", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft,
            Font = new Font("Segoe UI", 10.5f, FontStyle.Bold), Padding = new(4, 0, 0, 0)
        };
        var hideBtn = new ToolActionButton(UiIcon.Close, "", "Skrýt panel knihovny") { Dock = DockStyle.Right, Width = 28, Height = 28 };
        tips.SetToolTip(hideBtn, "Skrýt knihovnu (Ctrl+B)");
        hideBtn.MouseDown += (_, _) => suppressFinishOnLostFocus = true;
        hideBtn.Click += (_, _) =>
        {
            var activeEditor = editing;
            try
            {
                ToggleLibraryPanel();
                if (activeEditor != null && !activeEditor.IsDisposed) activeEditor.Focus();
            }
            finally { suppressFinishOnLostFocus = false; }
        };
        brandRow.Controls.AddRange([brandTitle, mark, hideBtn]);

        title.Dock = DockStyle.Top;
        title.Height = 22;
        title.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
        title.Padding = new(0, 2, 0, 0);

        libraryHeader.Controls.AddRange([docSubtitle, title, brandRow]);
        libraryHeader.Paint += (_, e) =>
        {
            var t = ControlTokens.For(darkTheme);
            using var pen = new Pen(t.Border);
            e.Graphics.DrawLine(pen, 10, libraryHeader.Height - 1, libraryHeader.Width - 10, libraryHeader.Height - 1);
        };

        // Quick search & group filter
        var spacer = new Panel { Dock = DockStyle.Top, Height = 6 };
        libraryFilterPanel.Controls.AddRange([libraryGroupFilter, spacer, librarySearch]);
        librarySearch.TextChanged += (_, _) => RefreshRecent();
        libraryGroupFilter.SelectedIndexChanged += (_, _) => RefreshRecent();

        // Owner-drawn borderless map list
        recent.DrawItem += DrawLibraryItem;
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

        // Footer button
        var open = new FluentButton { Dock = DockStyle.Fill, Text = "Správa knihovny…", Height = 32 };
        open.Click += (_, _) => ShowLibrary();
        libraryFooter.Controls.Add(open);

        var listWrap = new Panel { Dock = DockStyle.Fill, Padding = new(8, 2, 8, 4) };
        listWrap.Controls.Add(recent);

        host.Controls.AddRange([listWrap, libraryFooter, libraryFilterPanel, libraryHeader]);

        try
        {
            if (!frozen) managed.MigrateLegacyStorageIfNeeded(enterWriter);
            library = managed.ReadLibrary();
        }
        catch (Exception e) when (MapFile.Expected(e)) { notice = "Knihovnu nelze načíst"; }
        RefreshSidebarGroups();
    }

    private void DrawLibraryItem(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= recent.Items.Count) return;
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var tokens = ControlTokens.For(darkTheme);
        var accent = ModuleIdentity.For("Mastermind").AccentFor(darkTheme);
        bool selectedRow = (e.State & DrawItemState.Selected) != 0;

        using (var bg = new SolidBrush(tokens.Panel)) g.FillRectangle(bg, e.Bounds);
        if (selectedRow)
        {
            var card = Rectangle.Inflate(e.Bounds, -2, -2);
            using var sel = new SolidBrush(UiChrome.Blend(tokens.Raised, accent, 22));
            g.FillRoundedRectangle(sel, card, new Size(8, 8));
            using var bar = new SolidBrush(accent);
            g.FillRectangle(bar, card.Left + 2, card.Top + 6, 3, Math.Max(4, card.Height - 12));
        }

        if (recent.Items[e.Index] is LibraryEntry entry)
        {
            string head = (entry.Favorite ? "★ " : "") + entry.Name;
            string sub = (ManagedMaps.ValidName(entry.Path) ? "Spravovaná" : "Mimo zálohu") +
                (entry.Group.Length > 0 ? $"  ·  {entry.Group}" : "");
            int padL = e.Bounds.Left + 11;
            var titleRect = new Rectangle(padL, e.Bounds.Top + 4, Math.Max(1, e.Bounds.Width - 18), 18);
            var subRect = new Rectangle(padL, e.Bounds.Top + 21, Math.Max(1, e.Bounds.Width - 18), 15);
            TextRenderer.DrawText(g, head, Font, titleRect, tokens.Text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            using var small = new Font("Segoe UI", 8f);
            TextRenderer.DrawText(g, sub, small, subRect, tokens.Muted,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }

    private void RefreshSidebarGroups()
    {
        string? prev = libraryGroupFilter.SelectedItem as string;
        sidebarGroupNames = library.Maps.Select(m => m.Group).Where(n => n.Length > 0)
            .Distinct(StringComparer.CurrentCultureIgnoreCase).Order().ToArray();
        libraryGroupFilter.Items.Clear();
        libraryGroupFilter.Items.AddRange(["Všechny mapy", "Oblíbené", .. sidebarGroupNames.Select(n => $"Skupina · {n}")]);
        libraryGroupFilter.SelectedIndex = prev == null ? 0 : Math.Max(0, libraryGroupFilter.Items.IndexOf(prev));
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
            RefreshSidebarGroups();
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
        string q = librarySearch.Text.Trim();
        int f = libraryGroupFilter.SelectedIndex;
        var items = library.Find(q).Where(m => f switch
        {
            1 => m.Favorite,
            >= 2 when f - 2 < sidebarGroupNames.Length =>
                string.Equals(m.Group, sidebarGroupNames[f - 2], StringComparison.CurrentCultureIgnoreCase),
            _ => true
        }).Take(40).ToArray();
        recent.Items.AddRange(items);
    }

    private void ApplyLibraryTheme(ControlTokens tokens)
    {
        left.BackColor = tokens.Panel;
        libraryHeader.BackColor = tokens.Panel;
        libraryFilterPanel.BackColor = tokens.Panel;
        libraryFooter.BackColor = tokens.Panel;
        docSubtitle.ForeColor = tokens.Muted;
        recent.BackColor = tokens.Panel;
        recent.ForeColor = tokens.Text;
        recent.Invalidate();
        libraryHeader.Invalidate();
        left.Invalidate();
    }

    private void ShowLibrary()
    {
        Finish();
        CommitInspectorContent();
        using var dialog = Dialog("Knihovna map", new(675, 430));
        var grid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Padding = new(10) };
        grid.RowStyles.Add(new(SizeType.AutoSize));
        grid.RowStyles.Add(new(SizeType.AutoSize));
        grid.RowStyles.Add(new(SizeType.Percent, 100));
        grid.RowStyles.Add(new(SizeType.AutoSize));
        grid.RowStyles.Add(new(SizeType.AutoSize));
        var query = new FluentTextBox { Dock = DockStyle.Top, PlaceholderText = "Hledat podle názvu mapy",
            AccessibleName = "Název mapy" };
        var groups = new FluentComboBox { Dock = DockStyle.Top, DropDownStyle = ComboBoxStyle.DropDownList,
            AccessibleName = "Skupina map" };
        var results = new ListBox { Dock = DockStyle.Fill, BorderStyle = BorderStyle.FixedSingle, AccessibleName = "Mapy v knihovně" };
        var details = new Label { Dock = DockStyle.Fill, Height = 44, AutoEllipsis = true };
        var open = new FluentButton { Text = "Otevřít", AutoSize = true, Primary = true, DialogResult = DialogResult.OK };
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
            using var picker = Dialog("Skupina mapy", new(410, 120));
            var panel = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Padding = new(10) };
            var name = new FluentComboBox { Dock = DockStyle.Top, Text = entry.Group, MaxLength = 80, AccessibleName = "Skupina" };
            name.Items.AddRange(names);
            var ok = new FluentButton { Text = "Použít", AutoSize = true, Primary = true, DialogResult = DialogResult.OK };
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
}
