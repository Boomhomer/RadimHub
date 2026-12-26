using RadimHub.Controls;
using RadimHub.VisualIdentity;

namespace RadimHub.Mastermind;

/// <summary>Správa knihovny: pohledy a skupiny vlevo, mapy nebo nálezy vpravo. Změny provádí Workspace.</summary>
internal sealed class LibraryDialog : Form
{
    private enum View { All, Recent, Favorites, Group, Archive, Trash }
    private sealed record NavItem(View View, string Label, int Count, int Depth = 0, string? Group = null)
    {
        public override string ToString() => $"{Label} ({Count})";
    }

    private const int RecentCount = 20;
    private static bool tiles;

    private readonly Workspace host;
    private readonly bool dark;
    private readonly ControlTokens tokens;
    private readonly Color accent;
    private readonly LibraryReader reader = new();
    private readonly CancellationTokenSource closing = new();
    private readonly System.Windows.Forms.Timer delay = new() { Interval = 250 };
    private CancellationTokenSource? work;
    private readonly ListBox nav = new() { Dock = DockStyle.Fill, BorderStyle = BorderStyle.None, IntegralHeight = false,
        DrawMode = DrawMode.OwnerDrawFixed, AccessibleName = "Pohledy a skupiny" };
    private readonly FluentTextBox query = new() { Dock = DockStyle.Fill, AccessibleName = "Hledat v knihovně",
        PlaceholderText = "Hledat v názvech, štítcích a obsahu všech map" };
    private readonly ToolActionButton listMode = new(UiIcon.File, "Seznam", "Zobrazit jako seznam");
    private readonly ToolActionButton tileMode = new(UiIcon.Grid, "Dlaždice", "Zobrazit jako dlaždice");
    private readonly MapBrowser maps = new() { Dock = DockStyle.Fill, Margin = new(0, 6, 0, 6) };
    private readonly Label status = new() { Dock = DockStyle.Fill, AutoEllipsis = true, Height = 20, UseMnemonic = false };
    private readonly Label details = new() { Dock = DockStyle.Fill, AutoEllipsis = true, Height = 40, UseMnemonic = false };
    private readonly FluentButton open = new() { Text = "Otevřít", AutoSize = true, Primary = true };
    private readonly FluentButton actions = new() { Text = "Akce s mapou ▾", AutoSize = true };
    private readonly FluentButton add = new() { Text = "Přidat ▾", AutoSize = true };
    private readonly FluentButton groupActions = new() { Text = "Skupiny ▾", Dock = DockStyle.Bottom };
    private readonly ContextMenuStrip menu = new();
    private bool refreshing;

    public LibraryHit? Chosen { get; private set; }

    public LibraryDialog(Workspace host, bool dark, string initialQuery = "")
    {
        this.host = host;
        this.dark = dark;
        tokens = ControlTokens.For(dark);
        accent = ModuleIdentity.For("Mastermind").AccentFor(dark);
        Text = "Knihovna map";
        Font = host.Font;
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new(LogicalToDeviceUnits(960), LogicalToDeviceUnits(600));
        MinimumSize = new(LogicalToDeviceUnits(780), LogicalToDeviceUnits(440));
        StartPosition = FormStartPosition.CenterParent;
        MinimizeBox = ShowInTaskbar = false;
        BuildLayout();
        Bind();
        ApplyTheme();
        maps.Tiles = tiles;
        SyncMode();
        RefreshNav(View.All, null);
        if (initialQuery.Length > 0) query.Text = initialQuery; else ShowMaps();
    }

    private Library Library => host.CurrentLibrary;
    private LibraryEntry? Current => maps.Selected is { } card ? Library.ById(card.Item.Target.Entry) : null;
    /// <summary>Vybraný pohled; při hledání, které prochází celou knihovnu, poslední vybraný.</summary>
    private NavItem? Place { get; set; }

    private void BuildLayout()
    {
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Padding = new(LogicalToDeviceUnits(12)) };
        root.ColumnStyles.Add(new(SizeType.Absolute, LogicalToDeviceUnits(216)));
        root.ColumnStyles.Add(new(SizeType.Percent, 100));
        nav.ItemHeight = LogicalToDeviceUnits(30);
        groupActions.Height = LogicalToDeviceUnits(34);
        var side = new Panel { Dock = DockStyle.Fill, Margin = new(0, 0, LogicalToDeviceUnits(12), 0) };
        side.Controls.AddRange([nav, groupActions]);

        var main = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5, Margin = Padding.Empty };
        main.ColumnStyles.Add(new(SizeType.Percent, 100));
        main.RowStyles.Add(new(SizeType.AutoSize));
        main.RowStyles.Add(new(SizeType.Absolute, LogicalToDeviceUnits(24)));
        main.RowStyles.Add(new(SizeType.Percent, 100));
        main.RowStyles.Add(new(SizeType.Absolute, LogicalToDeviceUnits(44)));
        main.RowStyles.Add(new(SizeType.AutoSize));
        var top = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, AutoSize = true, Margin = Padding.Empty };
        top.ColumnStyles.Add(new(SizeType.Percent, 100));
        top.ColumnStyles.Add(new(SizeType.AutoSize));
        top.ColumnStyles.Add(new(SizeType.AutoSize));
        top.Controls.AddRange([query, listMode, tileMode]);
        var buttons = Workspace.Actions(this, open, actions, add);
        main.Controls.AddRange([top, status, maps, details, buttons]);
        root.Controls.AddRange([side, main]);
        Controls.Add(root);
        AcceptButton = open;
    }

    private void ApplyTheme()
    {
        BackColor = tokens.Panel;
        ForeColor = tokens.Text;
        void Paint(Control control)
        {
            control.BackColor = control is TextBoxBase ? tokens.Raised : tokens.Panel;
            control.ForeColor = tokens.Text;
            if (control is IAccentControl styled) styled.Accent = accent;
            foreach (Control child in control.Controls) Paint(child);
        }
        Paint(this);
        open.ForeColor = accent.GetBrightness() > .6f ? Color.Black : Color.White;
        maps.Accent = accent;
        status.ForeColor = details.ForeColor = tokens.Muted;
        PanelScroll.ApplyTheme(maps, dark);
        UiChrome.ThemeScrollBars(nav, dark);
        menu.Renderer = new FluentMenuRenderer(dark, accent);
        menu.BackColor = tokens.Panel;
        menu.ForeColor = tokens.Text;
        menu.ShowImageMargin = false;
    }

    private void Bind()
    {
        nav.DrawItem += DrawNav;
        nav.SelectedIndexChanged += (_, _) =>
        {
            if (nav.SelectedItem is NavItem item) Place = item;
            if (refreshing || nav.SelectedIndex < 0) return;
            if (query.Text.Length > 0) query.Text = "";
            ShowMaps();
        };
        nav.MouseUp += (_, e) =>
        {
            int index = nav.IndexFromPoint(e.Location);
            if (e.Button != MouseButtons.Right || index < 0) return;
            nav.SelectedIndex = index;
            ShowGroupMenu(nav.PointToScreen(e.Location));
        };
        // Enter musí fungovat i z prázdného pohledu, kde není co otevřít.
        query.TextChanged += (_, _) => { delay.Stop(); delay.Start(); open.Enabled = true; };
        delay.Tick += (_, _) => { delay.Stop(); ShowMaps(); };
        listMode.Click += (_, _) => SetTiles(false);
        tileMode.Click += (_, _) => SetTiles(true);
        maps.SelectionChanged += SyncSelection;
        maps.Opened += Open;
        maps.MenuRequested += ShowMapMenu;
        maps.ThumbnailNeeded += LoadThumbnail;
        open.Click += (_, _) => Confirm();
        actions.Click += (_, _) => ShowMapMenu(actions.PointToScreen(new(0, actions.Height)));
        groupActions.Click += (_, _) => ShowGroupMenu(groupActions.PointToScreen(new(0, groupActions.Height)));
        add.Click += (_, _) => ShowAddMenu();
        Shown += (_, _) => query.Focus();
    }

    private void SetTiles(bool value)
    {
        maps.Tiles = tiles = value;
        SyncMode();
    }

    private void SyncMode()
    {
        listMode.Active = !maps.Tiles;
        tileMode.Active = maps.Tiles;
    }

    private void DrawNav(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0 || nav.Items[e.Index] is not NavItem item) return;
        bool selected = (e.State & DrawItemState.Selected) != 0, contrast = SystemInformation.HighContrast;
        using (var back = new SolidBrush(contrast ? selected ? SystemColors.Highlight : SystemColors.Window : tokens.Panel))
            e.Graphics.FillRectangle(back, e.Bounds);
        e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        if (selected && !contrast)
        {
            int curve = LogicalToDeviceUnits(8);
            using var fill = new SolidBrush(UiChrome.Blend(tokens.Raised, accent, 22));
            e.Graphics.FillRoundedRectangle(fill, Rectangle.Inflate(e.Bounds, -1, -1), new Size(curve, curve));
        }
        Color ink = contrast ? selected ? SystemColors.HighlightText : SystemColors.WindowText : tokens.Text;
        int count = LogicalToDeviceUnits(34), left = LogicalToDeviceUnits(10 + 14 * item.Depth);
        TextRenderer.DrawText(e.Graphics, item.Label, Font, new Rectangle(e.Bounds.X + left, e.Bounds.Y, Math.Max(1, e.Bounds.Width - left - count), e.Bounds.Height),
            ink, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        TextRenderer.DrawText(e.Graphics, item.Count.ToString(), Font, new Rectangle(e.Bounds.Right - count, e.Bounds.Y, count - LogicalToDeviceUnits(8), e.Bounds.Height),
            contrast ? ink : tokens.Muted, TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
        if (item.View == View.Group && e.Index > 0 && nav.Items[e.Index - 1] is NavItem { View: not View.Group })
        {
            using var line = new Pen(contrast ? SystemColors.WindowText : tokens.Border);
            e.Graphics.DrawLine(line, e.Bounds.X + LogicalToDeviceUnits(8), e.Bounds.Y, e.Bounds.Right - LogicalToDeviceUnits(8), e.Bounds.Y);
        }
        if ((e.State & (DrawItemState.Focus | DrawItemState.NoFocusRect)) == DrawItemState.Focus) e.DrawFocusRectangle();
    }

    private IEnumerable<LibraryEntry> In(View view, string? group)
    {
        var active = Library.Maps.Where(m => m.State == EntryState.Active);
        var within = view == View.Group ? Library.Within(group!) : null;
        return view switch
        {
            View.Recent => active.OrderByDescending(m => m.Opened).Take(RecentCount),
            View.Favorites => ByName(active.Where(m => m.Favorite)),
            View.Group => ByName(active.Where(m => m.GroupId != null && within!.Contains(m.GroupId))),
            View.Archive => ByName(Library.Maps.Where(m => m.State == EntryState.Archived)),
            View.Trash => ByName(Library.Maps.Where(m => m.State == EntryState.Trashed)),
            _ => ByName(active)
        };
        static IEnumerable<LibraryEntry> ByName(IEnumerable<LibraryEntry> items) => items.OrderBy(m => m.Name, StringComparer.CurrentCultureIgnoreCase);
    }

    private void RefreshNav(View view, string? group)
    {
        NavItem Item(View v, string label, int depth = 0, string? id = null) => new(v, label, In(v, id).Count(), depth, id);
        refreshing = true;
        nav.BeginUpdate();
        nav.Items.Clear();
        nav.Items.AddRange([Item(View.All, "Všechny mapy"), Item(View.Recent, "Naposledy otevřené"), Item(View.Favorites, "Oblíbené"),
            Item(View.Archive, "Archiv"), Item(View.Trash, "Koš")]);
        foreach (var (g, depth) in Library.GroupTree()) nav.Items.Add(Item(View.Group, g.Name, depth, g.Id));
        var items = nav.Items.Cast<NavItem>().ToList();
        nav.SelectedIndex = Math.Max(0, items.FindIndex(i => i.View == view && i.Group == group));
        nav.EndUpdate();
        refreshing = false;
    }

    /// <summary>Hledání není omezené na pohled, proto se jeho označení na tu dobu zruší.</summary>
    private void MarkPlace(bool shown)
    {
        refreshing = true;
        nav.SelectedIndex = shown ? Math.Max(0, nav.Items.Cast<NavItem>().ToList().FindIndex(i => i.View == Place?.View && i.Group == Place.Group)) : -1;
        refreshing = false;
    }

    private void Reload()
    {
        var place = Place;
        RefreshNav(place?.View ?? View.All, place?.Group);
        ShowMaps();
    }

    private string Where(LibraryEntry entry) => string.Join("  ·  ", new[]
    {
        entry.State switch { EntryState.Archived => "Archiv", EntryState.Trashed => "Koš", _ => "" },
        entry.Managed ? "" : "Mimo zálohu", Library.GroupPath(entry.GroupId), string.Join(" ", entry.Tags.Select(t => "#" + t))
    }.Where(t => t.Length > 0));

    private MapCardItem Card(LibraryEntry entry) => new(entry.Id, entry.Name,
        Where(entry) is { Length: > 0 } where ? where : $"Otevřeno {entry.Opened.LocalDateTime:d}",
        new(entry.Id, null, null, entry.Name, ""), host.Store.Resolve(entry.Path), entry.Favorite);

    private void ShowMaps()
    {
        work?.Cancel();
        work = CancellationTokenSource.CreateLinkedTokenSource(closing.Token);
        string text = query.Text.Trim();
        MarkPlace(text.Length == 0);
        if (text.Length > 0) { Search(text, work.Token); return; }
        var place = Place ?? new(View.All, "", 0);
        var entries = In(place.View, place.Group).ToArray();
        maps.Placeholder = place.View switch
        {
            View.Trash => "Koš je prázdný.",
            View.Archive => "V archivu nic není.",
            View.Favorites => "Zatím nemáte oblíbené mapy.",
            View.Group => "Ve skupině zatím nejsou mapy. Zařadíte je v nabídce Akce s mapou.",
            _ => "Knihovna je prázdná. Mapu přidáte uložením nebo tlačítkem Přidat."
        };
        maps.Tiles = tiles;
        maps.Show(entries.Select(Card).ToArray());
        status.Text = place.View == View.Trash && entries.Length > 0 ? "Mapy v koši zůstávají na disku i v záloze, dokud je trvale nesmažete." : "";
        CheckStates(entries, work.Token);
    }

    private async void CheckStates(LibraryEntry[] entries, CancellationToken token)
    {
        try
        {
            foreach (var entry in entries.OrderBy(e => e.Managed ? 0 : 1))
            {
                var state = await reader.StateAsync(host.Store.Resolve(entry.Path), token);
                if (token.IsCancellationRequested) return;
                if (state == MapState.Missing) Mark(entry.Id, state);
            }
        }
        catch (OperationCanceledException) { }
    }

    private void Mark(string id, MapState state)
    {
        foreach (var card in maps.Cards.Where(c => c.Item.Target.Entry == id)) card.State = state;
        if (maps.Selected?.Item.Target.Entry == id) SyncSelection();
    }

    private async void LoadThumbnail(MapCard card)
    {
        if (work is not { } current || card.Item.Path is not { } path) return;
        var token = current.Token;
        try
        {
            var (image, state) = await reader.ThumbnailAsync(path, card.PictureBounds.Size, token);
            if (!token.IsCancellationRequested && !card.IsDisposed) card.SetThumbnail(image, state);
        }
        catch (OperationCanceledException) { if (!card.IsDisposed) card.Requested = false; }
    }

    private async void Search(string text, CancellationToken token)
    {
        maps.Tiles = false;
        maps.Placeholder = "Hledám…";
        maps.Show([]);
        status.Text = "Hledám…";
        int hits = 0;
        var broken = new List<string>();
        var ui = this;
        void OnUi(Action action)
        {
            if (token.IsCancellationRequested || !ui.IsHandleCreated) return;
            try { ui.BeginInvoke(() => { if (!token.IsCancellationRequested && !ui.IsDisposed) action(); }); }
            catch (InvalidOperationException) { /* Dialog se právě zavřel. */ }
        }
        string Summary(bool done) => (hits == 0 ? done ? "Nic nenalezeno." : "Hledám…"
            : hits >= LibraryReader.MaxHits ? $"Prvních {LibraryReader.MaxHits} nálezů. Upřesněte hledání." : $"Nálezů: {hits}")
            + (broken.Count > 0 ? $"  Nešlo prohledat: {string.Join(", ", broken)}." : "");
        try
        {
            var library = Library;
            var entries = library.Maps.Where(m => m.State != EntryState.Trashed).ToArray();
            await reader.SearchAsync(entries, e => host.Store.Resolve(e.Path), text, host.OpenDocuments(),
                found => OnUi(() =>
                {
                    hits += found.Length;
                    maps.Append(found.Select((h, i) => new MapCardItem($"{h.Entry}/{h.Sheet}/{h.Node}/{hits}/{i}", h.Text,
                        h.Node == null && h.Sheet == null ? h.Detail : $"{library.ById(h.Entry)?.Name}  ·  {h.Detail}", h)).ToArray());
                    status.Text = Summary(false);
                }),
                (entry, _) => OnUi(() => { broken.Add(entry.Name); status.Text = Summary(false); }), token);
            OnUi(() =>
            {
                maps.Placeholder = "Nic nenalezeno. Koš a obsah příloh se neprohledávají.";
                maps.Invalidate();
                status.Text = Summary(true);
            });
        }
        catch (OperationCanceledException) { }
    }

    private void SyncSelection()
    {
        var entry = Current;
        open.Enabled = actions.Enabled = entry != null;
        open.Text = entry?.State == EntryState.Trashed ? "Obnovit a otevřít" : "Otevřít";
        string problem = maps.Selected?.State switch
        {
            MapState.Missing => "  ·  Soubor není dostupný", MapState.Damaged => "  ·  Soubor nelze přečíst", _ => ""
        };
        details.Text = entry == null ? "" : $"{(entry.Managed ? "Spravovaná mapa" : "Mapa mimo zálohu")}  ·  otevřeno {entry.Opened.LocalDateTime:g}{problem}"
            + $"\n{host.Store.Resolve(entry.Path)}";
    }

    /// <summary>
    /// Enter hned po psaní nesmí otevřít mapu z předchozího výpisu. Otevře tu, jejíž název nebo štítek odpovídá,
    /// a když žádná není, jen spustí hledání.
    /// </summary>
    private void Confirm()
    {
        if (!delay.Enabled) { Open(); return; }
        delay.Stop();
        string text = query.Text.Trim();
        if (text.Length == 0 || Library.Find(text).FirstOrDefault() is not { } entry) { ShowMaps(); return; }
        Chosen = new(entry.Id, null, null, entry.Name, "");
        DialogResult = DialogResult.OK;
    }

    private void Open()
    {
        if (maps.Selected is not { } card) return;
        Chosen = card.Item.Target;
        DialogResult = DialogResult.OK;
    }

    private ToolStripMenuItem Command(string text, Action action, bool enabled = true)
    {
        var item = new ToolStripMenuItem(text.Replace("&", "&&")) { Enabled = enabled, ForeColor = tokens.Text };
        item.Click += (_, _) => action();
        return item;
    }

    private void Popup(Point at, params ToolStripItem[] items)
    {
        while (menu.Items.Count > 0) menu.Items[0].Dispose();
        menu.Items.AddRange(items);
        menu.Show(at);
    }

    /// <summary>Provede změnu a obnoví seznam i po neúspěchu, protože mapu mohl uživatel mezitím zavřít.</summary>
    private void Do(Func<bool> change) { change(); Reload(); }

    private void ShowMapMenu(Point at)
    {
        if (Current is not { } entry) return;
        string id = entry.Id;
        var items = new List<ToolStripItem> { Command(open.Text, Open) };
        if (entry.State == EntryState.Trashed)
        {
            items.Add(Command("Obnovit", () => Do(() => host.RestoreEntry(id))));
            items.Add(new ToolStripSeparator());
            items.Add(Command("Trvale smazat…", () => Do(() => host.DeleteEntry(id))));
            Popup(at, [.. items]);
            return;
        }
        items.Add(Command(entry.Favorite ? "Odebrat z oblíbených" : "Přidat k oblíbeným",
            () => Do(() => host.ChangeLibrary(l => l.Edit(id, m => m with { Favorite = !entry.Favorite })))));
        items.Add(new ToolStripSeparator());
        items.Add(Command("Přejmenovat…", () => Rename(entry)));
        items.Add(Command("Zařadit do skupiny…", () => AssignGroup(entry)));
        items.Add(Command("Štítky…", () => EditTags(entry)));
        items.Add(Command("Duplikovat", () => Do(() => host.DuplicateEntry(id) != null)));
        if (!entry.Managed)
            items.Add(Command("Uložit kopii mezi spravované mapy", () => Do(() => host.AddCopy(entry.Path) != null)));
        items.Add(new ToolStripSeparator());
        items.Add(entry.State == EntryState.Archived
            ? Command("Vrátit z archivu", () => Do(() => host.RestoreEntry(id)))
            : Command("Archivovat", () => Do(() => host.ArchiveEntry(id))));
        items.Add(entry.Managed ? Command("Přesunout do koše", () => Do(() => host.TrashEntry(id)))
            : Command("Odebrat odkaz z knihovny…", () => Do(() => host.RemoveLink(id))));
        Popup(at, [.. items]);
    }

    private void Rename(LibraryEntry entry)
    {
        if (host.AskName("Přejmenovat mapu", "Název v knihovně. Soubor na disku se nepřejmenuje.", entry.Name, this, Library.MaxTitle) is { } name)
            Do(() => host.RenameEntry(entry.Id, name));
    }

    private void EditTags(LibraryEntry entry)
    {
        if (host.AskName("Štítky mapy", "Štítky oddělené čárkou", string.Join(", ", entry.Tags), this, 900, allowEmpty: true) is { } text)
            Do(() => host.ChangeLibrary(l => l.Edit(entry.Id, m => m with { Tags = Library.ParseTags(text) })));
    }

    private sealed record GroupChoice(string? Id, string Label)
    {
        public override string ToString() => Label;
    }

    /// <summary>Vybere skupinu; vrací false, když uživatel výběr zrušil.</summary>
    private bool PickGroup(string caption, string none, string? current, HashSet<string> excluded, out string? group)
    {
        using var dialog = host.Dialog(caption, new(400, 340));
        var grid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Padding = new(10) };
        grid.RowStyles.Add(new(SizeType.Percent, 100));
        grid.RowStyles.Add(new(SizeType.AutoSize));
        var list = new ListBox { Dock = DockStyle.Fill, IntegralHeight = false, AccessibleName = "Skupina" };
        list.Items.Add(new GroupChoice(null, none));
        foreach (var (g, _) in Library.GroupTree())
            if (!excluded.Contains(g.Id)) list.Items.Add(new GroupChoice(g.Id, Library.GroupPath(g.Id)));
        list.SelectedIndex = Math.Max(0, list.Items.Cast<GroupChoice>().ToList().FindIndex(c => c.Id == current));
        var ok = new FluentButton { Text = "Použít", AutoSize = true, Primary = true, DialogResult = DialogResult.OK };
        list.DoubleClick += (_, _) => ok.PerformClick();
        grid.Controls.Add(list);
        grid.Controls.Add(Workspace.Actions(dialog, ok));
        dialog.Controls.Add(grid);
        dialog.AcceptButton = ok;
        bool accepted = dialog.ShowDialog(this) == DialogResult.OK;
        group = (list.SelectedItem as GroupChoice)?.Id;
        return accepted;
    }

    private void AssignGroup(LibraryEntry entry)
    {
        if (Library.Groups.Length == 0) { NewGroup(null, entry.Id); return; }
        if (PickGroup("Zařadit do skupiny", "Bez skupiny", entry.GroupId, [], out var group))
            Do(() => host.ChangeLibrary(l => l.Assign(entry.Id, group)));
    }

    private void NewGroup(string? parent, string? assign = null)
    {
        string label = parent == null ? "Název skupiny" : $"Název podskupiny v „{Library.GroupPath(parent)}“";
        if (host.AskName(parent == null ? "Nová skupina" : "Nová podskupina", label, "", this) is not { } name) return;
        string id = "";
        if (host.ChangeLibrary(l =>
        {
            var next = l.AddGroup(name, parent, out id);
            return assign == null ? next : next.Assign(assign, id);
        })) RefreshNav(View.Group, id);
        Reload();
    }

    private void ShowGroupMenu(Point at)
    {
        string? id = Place?.Group;
        var items = new List<ToolStripItem> { Command("Nová skupina…", () => NewGroup(null)) };
        if (id != null)
        {
            items.Add(Command("Nová podskupina…", () => NewGroup(id)));
            items.Add(new ToolStripSeparator());
            items.Add(Command("Přejmenovat skupinu…", () =>
            {
                if (host.AskName("Přejmenovat skupinu", "Název skupiny", Library.Group(id).Name, this) is { } name)
                    Do(() => host.ChangeLibrary(l => l.RenameGroup(id, name)));
            }));
            items.Add(Command("Přesunout skupinu…", () =>
            {
                if (PickGroup("Přesunout skupinu pod", "Nejvyšší úroveň", Library.Group(id).ParentId, Library.Within(id), out var parent))
                    Do(() => host.ChangeLibrary(l => l.MoveGroup(id, parent)));
            }));
            items.Add(Command("Odstranit skupinu…", () =>
            {
                if (host.Ask($"Odstranit skupinu „{Library.Group(id).Name}“?\n\nMapy ani podskupiny se nesmažou, přejdou o úroveň výš.",
                    MessageBoxButtons.YesNo) == DialogResult.Yes) Do(() => host.ChangeLibrary(l => l.RemoveGroup(id)));
            }));
        }
        Popup(at, [.. items]);
    }

    private void ShowAddMenu()
    {
        string[] unlisted;
        try { unlisted = host.Store.Unlisted(Library); }
        catch (Exception e) when (MapFile.Expected(e)) { unlisted = []; }
        var items = new List<ToolStripItem>
        {
            Command("Kopii souboru mezi spravované mapy…", () => AddFile(true)),
            Command("Odkaz na soubor mimo zálohu…", () => AddFile(false))
        };
        if (unlisted.Length > 0)
        {
            items.Add(new ToolStripSeparator());
            items.Add(Command($"Vrátit soubory bez položky v knihovně ({unlisted.Length})",
                () => Do(() => host.ChangeLibrary(l => unlisted.Aggregate(l, (next, name) => next.Remember(name))))));
        }
        Popup(add.PointToScreen(new(0, add.Height)), [.. items]);
    }

    private void AddFile(bool copy)
    {
        using var picker = new OpenFileDialog { Filter = Workspace.Filter, Title = copy ? "Přidat kopii mapy" : "Přidat odkaz na mapu" };
        if (picker.ShowDialog(this) != DialogResult.OK) return;
        string? id = copy ? host.AddCopy(picker.FileName) : host.AddLink(picker.FileName);
        if (id != null) RefreshNav(View.All, null);
        Reload();
        if (id != null) maps.Select(maps.Cards.FirstOrDefault(c => c.Item.Key == id));
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            closing.Cancel();
            delay.Dispose();
            menu.Dispose();
            reader.Dispose();
        }
        base.Dispose(disposing);
    }
}
