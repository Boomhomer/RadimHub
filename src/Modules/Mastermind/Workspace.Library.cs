using System.Drawing.Drawing2D;
using RadimHub.Controls;
using RadimHub.VisualIdentity;

namespace RadimHub.Mastermind;

internal sealed partial class Workspace
{
    private Library library = Library.Empty;
    private readonly Panel libraryHeader = new() { Dock = DockStyle.Top, Height = 86, Padding = new(12, 10, 10, 8) };
    private readonly Panel libraryFilterPanel = new() { Dock = DockStyle.Top, AutoSize = true, Padding = new(10, 4, 10, 6) };
    private readonly FluentTextBox librarySearch = new()
    {
        Dock = DockStyle.Top, PlaceholderText = "Filtr map, Enter: i obsah", AccessibleName = "Filtr knihovny map", Height = 30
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
    private string[] sidebarGroups = [];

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
        librarySearch.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Enter || librarySearch.Text.Trim().Length == 0) return;
            e.SuppressKeyPress = true;
            ShowLibrary(librarySearch.Text.Trim());
        };
        libraryGroupFilter.SelectedIndexChanged += (_, _) => RefreshRecent();

        // Owner-drawn borderless map list
        void FitRows() => recent.ItemHeight = recent.LogicalToDeviceUnits(38);
        recent.HandleCreated += (_, _) => FitRows();
        recent.DpiChangedAfterParent += (_, _) => FitRows();
        recent.DrawItem += DrawLibraryItem;
        recent.DoubleClick += (_, _) =>
        {
            if (recent.SelectedItem is LibraryEntry entry) OpenEntry(entry.Id);
        };
        recent.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Enter || recent.SelectedItem is not LibraryEntry entry) return;
            e.SuppressKeyPress = true;
            OpenEntry(entry.Id);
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
                (entry.GroupId != null ? $"  ·  {library.GroupPath(entry.GroupId)}" : "")
                + string.Concat(entry.Tags.Select(t => $"  #{t}"));
            int padL = e.Bounds.Left + LogicalToDeviceUnits(11), width = Math.Max(1, e.Bounds.Width - LogicalToDeviceUnits(18));
            var titleRect = new Rectangle(padL, e.Bounds.Top + LogicalToDeviceUnits(4), width, LogicalToDeviceUnits(18));
            var subRect = new Rectangle(padL, e.Bounds.Top + LogicalToDeviceUnits(21), width, LogicalToDeviceUnits(15));
            TextRenderer.DrawText(g, head, Font, titleRect, tokens.Text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            using var small = new Font("Segoe UI", 8f);
            TextRenderer.DrawText(g, sub, small, subRect, tokens.Muted,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }

    private void RefreshSidebarGroups()
    {
        string? previous = libraryGroupFilter.SelectedIndex is >= 2 and var index && index - 2 < sidebarGroups.Length
            ? sidebarGroups[index - 2] : null;
        int plain = Math.Clamp(libraryGroupFilter.SelectedIndex, 0, 1);
        var tree = library.GroupTree().ToArray();
        sidebarGroups = tree.Select(g => g.Group.Id).ToArray();
        int kept = previous == null ? -1 : Array.IndexOf(sidebarGroups, previous);
        Fill(libraryGroupFilter, ["Všechny mapy", "Oblíbené", .. tree.Select(g => $"Skupina · {library.GroupPath(g.Group.Id)}")],
            kept >= 0 ? kept + 2 : previous == null ? plain : 0);
        RefreshRecent();
    }

    private void RefreshRecent()
    {
        recent.Items.Clear();
        string q = librarySearch.Text.Trim();
        int f = libraryGroupFilter.SelectedIndex;
        var group = f >= 2 && f - 2 < sidebarGroups.Length ? library.Within(sidebarGroups[f - 2]) : null;
        var items = library.Find(q).Where(m => (f != 1 || m.Favorite)
            && (group == null || m.GroupId != null && group.Contains(m.GroupId))).Take(40).ToArray();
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
        UiChrome.ThemeScrollBars(recent, darkTheme);
        recent.ForeColor = tokens.Text;
        recent.Invalidate();
        libraryHeader.Invalidate();
        left.Invalidate();
    }

    private void ShowLibrary() => ShowLibrary("");

    private void ShowLibrary(string query)
    {
        Finish();
        CommitInspectorContent();
        using var dialog = new LibraryDialog(this, darkTheme, query);
        if (dialog.ShowDialog(this) == DialogResult.OK && dialog.Chosen is { } hit) OpenEntry(hit.Entry, hit.Sheet, hit.Node);
        canvas.Focus();
    }
}
