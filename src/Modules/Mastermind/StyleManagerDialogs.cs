using RadimHub.Controls;

namespace RadimHub.Mastermind;

internal sealed class PaletteManagerDialog : Form
{
    private readonly Func<Library> readLibrary;
    private readonly Func<Func<Library, Library>, bool> updateLibrary;
    private readonly bool dark;

    private readonly ListBox paletteList = new() { Dock = DockStyle.Fill, BorderStyle = BorderStyle.FixedSingle, IntegralHeight = false };
    private readonly FluentTextBox nameBox = new() { Dock = DockStyle.Top, MaxLength = 80, Height = 30, PlaceholderText = "Název palety" };
    private readonly ListBox colorList = new() { Dock = DockStyle.Fill, BorderStyle = BorderStyle.FixedSingle, DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = 26, IntegralHeight = false };
    private readonly CheckBox colorMainCheck = new() { Text = "Obarvit hlavní větve", AutoSize = true, Checked = true };
    private readonly CheckBox tintSubCheck = new() { Text = "Tónovat spojnice a obrysy podtémat", AutoSize = true, Checked = true };
    private readonly Label infoLabel = new() { Dock = DockStyle.Bottom, Height = 22 };
    private readonly FluentButton saveBtn = new() { Text = "Uložit paletu", AutoSize = true, Primary = true, Height = 30 };
    private readonly FluentButton deleteBtn = new() { Text = "Odstranit", AutoSize = true, Height = 30 };
    private readonly FluentButton copyBtn = new() { Text = "Odvodit kopii", AutoSize = true, Height = 30 };
    private readonly FluentButton newBtn = new() { Text = "Nová", AutoSize = true, Height = 30 };

    private readonly List<int> editingColors = [];
    private string? originalCustomName;

    private sealed record PaletteEntry(BranchPalette Palette, bool IsBuiltIn)
    {
        public override string ToString() => IsBuiltIn ? $"[Tovární] {Palette.Name}" : Palette.Name;
    }

    public PaletteManagerDialog(Func<Library> readLibrary, Func<Func<Library, Library>, bool> updateLibrary, bool dark)
    {
        this.readLibrary = readLibrary;
        this.updateLibrary = updateLibrary;
        this.dark = dark;

        Text = "Správa palet větví";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(640, 440);

        var t = ControlTokens.For(dark);
        BackColor = t.Panel;
        ForeColor = t.Text;

        paletteList.BackColor = t.Raised;
        paletteList.ForeColor = t.Text;
        colorList.BackColor = t.Raised;
        colorList.ForeColor = t.Text;
        infoLabel.ForeColor = t.Muted;

        colorList.DrawItem += (_, e) =>
        {
            if (e.Index < 0 || e.Index >= editingColors.Count) return;
            int rgb = editingColors[e.Index];
            bool sel = (e.State & DrawItemState.Selected) != 0;
            using var bg = new SolidBrush(sel ? UiChrome.Blend(t.Raised, SystemColors.Highlight, 28) : t.Raised);
            e.Graphics.FillRectangle(bg, e.Bounds);
            var sw = new Rectangle(e.Bounds.Left + 6, e.Bounds.Top + 4, 24, e.Bounds.Height - 8);
            using var swBrush = new SolidBrush(Color.FromArgb(255, Color.FromArgb(rgb)));
            e.Graphics.FillRectangle(swBrush, sw);
            using var swPen = new Pen(t.Border);
            e.Graphics.DrawRectangle(swPen, sw);
            var txtRect = new Rectangle(sw.Right + 8, e.Bounds.Top, e.Bounds.Width - sw.Width - 18, e.Bounds.Height);
            TextRenderer.DrawText(e.Graphics, $"#{rgb:X6}", Font, txtRect, t.Text, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
        };

        var split = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Padding = new(12) };
        split.ColumnStyles.Add(new(SizeType.Percent, 42));
        split.ColumnStyles.Add(new(SizeType.Percent, 58));

        // Left column: palette list + actions
        var leftPanel = new Panel { Dock = DockStyle.Fill, Padding = new(0, 0, 8, 0) };
        var leftBtns = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 38, Padding = new(0, 6, 0, 0), WrapContents = false };
        leftBtns.Controls.AddRange([newBtn, copyBtn, deleteBtn]);
        leftPanel.Controls.AddRange([paletteList, leftBtns]);

        // Right column: editor
        var rightPanel = new Panel { Dock = DockStyle.Fill, Padding = new(8, 0, 0, 0) };
        var colorBtns = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 36, Padding = new(0, 4, 0, 0), WrapContents = false };
        var addCol = new FluentButton { Text = "+ Barva", AutoSize = true, Height = 28 };
        var editCol = new FluentButton { Text = "Změnit…", AutoSize = true, Height = 28 };
        var remCol = new FluentButton { Text = "Odebrat", AutoSize = true, Height = 28 };
        var upCol = new FluentButton { Text = "↑", Width = 30, Height = 28 };
        var dnCol = new FluentButton { Text = "↓", Width = 30, Height = 28 };
        colorBtns.Controls.AddRange([addCol, editCol, remCol, upCol, dnCol]);

        var checks = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 54, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new(0, 4, 0, 0) };
        checks.Controls.AddRange([colorMainCheck, tintSubCheck]);

        var spacer = new Panel { Dock = DockStyle.Top, Height = 8 };
        var nameLbl = new Label { Text = "Název palety:", Dock = DockStyle.Top, Height = 20 };
        var colLbl = new Label { Text = "Barvy větví (2–12 barev, v pořadí použití):", Dock = DockStyle.Top, Height = 22 };
        rightPanel.Controls.AddRange([colorList, colLbl, spacer, nameBox, nameLbl, colorBtns, checks, infoLabel]);

        split.Controls.Add(leftPanel, 0, 0);
        split.Controls.Add(rightPanel, 1, 0);

        var footer = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 46, FlowDirection = FlowDirection.RightToLeft, Padding = new(12, 6, 12, 8) };
        var closeBtn = new FluentButton { Text = "Zavřít", AutoSize = true, Height = 30, DialogResult = DialogResult.Cancel };
        footer.Controls.AddRange([closeBtn, saveBtn]);
        CancelButton = closeBtn;

        Controls.AddRange([split, footer]);

        paletteList.SelectedIndexChanged += (_, _) => LoadSelectedPalette();
        newBtn.Click += (_, _) => StartNewPalette("Nová paleta", [0x2563eb, 0x0f766e, 0xd97706, 0x7c3aed], true, true);
        copyBtn.Click += (_, _) =>
        {
            if (paletteList.SelectedItem is PaletteEntry e)
                StartNewPalette(e.Palette.Name + " (kopie)", e.Palette.Colors, e.Palette.ColorMainBranches, e.Palette.TintSubtopics);
        };
        deleteBtn.Click += (_, _) => DeleteSelectedPalette();
        saveBtn.Click += (_, _) => SaveCurrentPalette();

        addCol.Click += (_, _) =>
        {
            if (editingColors.Count >= 12) return;
            using var cd = new ColorDialog { Color = Color.RoyalBlue, FullOpen = true };
            if (cd.ShowDialog(this) != DialogResult.OK) return;
            editingColors.Add(cd.Color.ToArgb() & 0xffffff);
            RefreshColorList(editingColors.Count - 1);
        };
        editCol.Click += (_, _) =>
        {
            int idx = colorList.SelectedIndex;
            if (idx < 0 || idx >= editingColors.Count) return;
            using var cd = new ColorDialog { Color = Color.FromArgb(255, Color.FromArgb(editingColors[idx])), FullOpen = true };
            if (cd.ShowDialog(this) != DialogResult.OK) return;
            editingColors[idx] = cd.Color.ToArgb() & 0xffffff;
            RefreshColorList(idx);
        };
        remCol.Click += (_, _) =>
        {
            int idx = colorList.SelectedIndex;
            if (idx < 0 || idx >= editingColors.Count || editingColors.Count <= 2) return;
            editingColors.RemoveAt(idx);
            RefreshColorList(Math.Min(idx, editingColors.Count - 1));
        };
        upCol.Click += (_, _) =>
        {
            int idx = colorList.SelectedIndex;
            if (idx <= 0 || idx >= editingColors.Count) return;
            (editingColors[idx - 1], editingColors[idx]) = (editingColors[idx], editingColors[idx - 1]);
            RefreshColorList(idx - 1);
        };
        dnCol.Click += (_, _) =>
        {
            int idx = colorList.SelectedIndex;
            if (idx < 0 || idx >= editingColors.Count - 1) return;
            (editingColors[idx + 1], editingColors[idx]) = (editingColors[idx], editingColors[idx + 1]);
            RefreshColorList(idx + 1);
        };

        RebuildPaletteList();
    }

    private void RebuildPaletteList(string? selectName = null)
    {
        paletteList.Items.Clear();
        foreach (var p in BranchPalette.BuiltIn) paletteList.Items.Add(new PaletteEntry(p, true));
        foreach (var p in readLibrary().Palettes ?? []) paletteList.Items.Add(new PaletteEntry(p, false));
        int idx = selectName == null ? 0 : paletteList.Items.Cast<PaletteEntry>().ToList()
            .FindIndex(e => e.Palette.Name.Equals(selectName, StringComparison.CurrentCultureIgnoreCase));
        if (paletteList.Items.Count > 0) paletteList.SelectedIndex = Math.Max(0, idx);
    }

    private void LoadSelectedPalette()
    {
        if (paletteList.SelectedItem is not PaletteEntry e) return;
        originalCustomName = e.IsBuiltIn ? null : e.Palette.Name;
        nameBox.Text = e.IsBuiltIn ? e.Palette.Name + " (kopie)" : e.Palette.Name;
        colorMainCheck.Checked = e.Palette.ColorMainBranches;
        tintSubCheck.Checked = e.Palette.TintSubtopics;
        editingColors.Clear();
        editingColors.AddRange(e.Palette.Colors);
        RefreshColorList(0);
        deleteBtn.Enabled = !e.IsBuiltIn;
        infoLabel.Text = e.IsBuiltIn
            ? "Tovární paletu nelze přepsat — uložení vytvoří vlastní kopii."
            : "Úprava vlastní palety nezmění dříve uložené mapy.";
    }

    private void StartNewPalette(string name, int[] colors, bool mainBranches, bool tintSub)
    {
        originalCustomName = null;
        nameBox.Text = name;
        colorMainCheck.Checked = mainBranches;
        tintSubCheck.Checked = tintSub;
        editingColors.Clear();
        editingColors.AddRange(colors);
        RefreshColorList(0);
        infoLabel.Text = "Nová vlastní paleta (vyžaduje 2 až 12 barev).";
        nameBox.Focus();
        nameBox.SelectAll();
    }

    private void RefreshColorList(int selectIdx)
    {
        colorList.Items.Clear();
        for (int i = 0; i < editingColors.Count; i++) colorList.Items.Add(editingColors[i]);
        if (colorList.Items.Count > 0) colorList.SelectedIndex = Math.Clamp(selectIdx, 0, colorList.Items.Count - 1);
    }

    private void SaveCurrentPalette()
    {
        string name = nameBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(name) || name.Length > 80 || name.Any(char.IsControl))
        {
            MessageBox.Show(this, "Zadejte platný název palety (1–80 znaků).", "Mastermind", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        if (BranchPalette.BuiltIn.Any(p => p.Name.Equals(name, StringComparison.CurrentCultureIgnoreCase)))
        {
            MessageBox.Show(this, $"Název „{name}“ patří tovární paletě a nelze jej přepsat. Zvolte jiný název.", "Mastermind", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        if (editingColors.Count is < 2 or > 12)
        {
            MessageBox.Show(this, "Paleta musí obsahovat 2 až 12 barev.", "Mastermind", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        var lib = readLibrary();
        bool exists = (lib.Palettes ?? []).Any(p => p.Name.Equals(name, StringComparison.CurrentCultureIgnoreCase));
        if (exists && !string.Equals(originalCustomName, name, StringComparison.CurrentCultureIgnoreCase))
        {
            if (MessageBox.Show(this, $"Nahradit existující vlastní paletu „{name}“?", "Mastermind",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                return;
        }

        var created = new BranchPalette(name, editingColors.ToArray(), colorMainCheck.Checked, tintSubCheck.Checked);
        if (updateLibrary(l =>
        {
            var filtered = (l.Palettes ?? []).Where(p =>
                !p.Name.Equals(name, StringComparison.CurrentCultureIgnoreCase) &&
                (originalCustomName == null || !p.Name.Equals(originalCustomName, StringComparison.CurrentCultureIgnoreCase))).ToArray();
            if (filtered.Length >= 64)
                throw new InvalidDataException("Knihovna pojme nejvýše 64 vlastních palet.");
            return l with { Palettes = [.. filtered, created] };
        }))
        {
            originalCustomName = name;
            RebuildPaletteList(name);
        }
    }

    private void DeleteSelectedPalette()
    {
        if (paletteList.SelectedItem is not PaletteEntry { IsBuiltIn: false } e) return;
        if (MessageBox.Show(this,
            $"Odstranit vlastní paletu „{e.Palette.Name}“?\nDříve uložené mapy zůstanou nezměněny.",
            "Mastermind", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
            return;
        if (updateLibrary(l => l with
        {
            Palettes = (l.Palettes ?? []).Where(p => !p.Name.Equals(e.Palette.Name, StringComparison.CurrentCultureIgnoreCase)).ToArray()
        }))
        {
            RebuildPaletteList();
        }
    }
}

internal sealed class PresetManagerDialog : Form
{
    private readonly Func<Library> readLibrary;
    private readonly Func<Func<Library, Library>, bool> updateLibrary;

    private readonly ListBox list = new() { Dock = DockStyle.Fill, BorderStyle = BorderStyle.FixedSingle, IntegralHeight = false };
    private readonly FluentTextBox renameBox = new() { Dock = DockStyle.Fill, MaxLength = 80, Height = 30 };
    private readonly FluentButton renameBtn = new() { Text = "Přejmenovat", AutoSize = true, Height = 30 };
    private readonly FluentButton deleteBtn = new() { Text = "Odstranit", AutoSize = true, Height = 30 };
    private readonly Label infoLabel = new() { Dock = DockStyle.Bottom, Height = 24 };

    private sealed record PresetItem(StylePreset Preset, bool IsBuiltIn)
    {
        public override string ToString()
        {
            string kind = Preset.Target == PresetTarget.Node ? "Uzel" : "Vztah";
            return IsBuiltIn ? $"[Tovární · {kind}] {Preset.Name}" : $"[Vlastní · {kind}] {Preset.Name}";
        }
    }

    public PresetManagerDialog(Func<Library> readLibrary, Func<Func<Library, Library>, bool> updateLibrary, bool dark)
    {
        this.readLibrary = readLibrary;
        this.updateLibrary = updateLibrary;

        Text = "Správa presetů uzlů a vztahů";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(500, 400);

        var t = ControlTokens.For(dark);
        BackColor = t.Panel;
        ForeColor = t.Text;
        list.BackColor = t.Raised;
        list.ForeColor = t.Text;
        infoLabel.ForeColor = t.Muted;

        var editRow = new TableLayoutPanel { Dock = DockStyle.Bottom, Height = 40, ColumnCount = 3, Padding = new(0, 6, 0, 0) };
        editRow.ColumnStyles.Add(new(SizeType.Percent, 100));
        editRow.ColumnStyles.Add(new(SizeType.AutoSize));
        editRow.ColumnStyles.Add(new(SizeType.AutoSize));
        editRow.Controls.Add(renameBox, 0, 0);
        editRow.Controls.Add(renameBtn, 1, 0);
        editRow.Controls.Add(deleteBtn, 2, 0);

        var host = new Panel { Dock = DockStyle.Fill, Padding = new(12) };
        host.Controls.AddRange([list, editRow, infoLabel]);

        var footer = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 44, FlowDirection = FlowDirection.RightToLeft, Padding = new(12, 6, 12, 8) };
        var closeBtn = new FluentButton { Text = "Zavřít", AutoSize = true, Height = 30, DialogResult = DialogResult.Cancel };
        footer.Controls.Add(closeBtn);
        CancelButton = closeBtn;

        Controls.AddRange([host, footer]);

        list.SelectedIndexChanged += (_, _) => SyncSelection();
        renameBtn.Click += (_, _) => RenameSelected();
        deleteBtn.Click += (_, _) => DeleteSelected();

        RebuildList();
    }

    private void RebuildList(string? selectName = null)
    {
        list.Items.Clear();
        foreach (var p in StylePreset.BuiltInNodePresets) list.Items.Add(new PresetItem(p, true));
        foreach (var p in StylePreset.BuiltInRelationPresets) list.Items.Add(new PresetItem(p, true));
        foreach (var p in readLibrary().Presets ?? []) list.Items.Add(new PresetItem(p, false));
        int idx = selectName == null ? 0 : list.Items.Cast<PresetItem>().ToList()
            .FindIndex(i => !i.IsBuiltIn && i.Preset.Name.Equals(selectName, StringComparison.CurrentCultureIgnoreCase));
        if (list.Items.Count > 0) list.SelectedIndex = Math.Max(0, idx);
        SyncSelection();
    }

    private void SyncSelection()
    {
        var item = list.SelectedItem as PresetItem;
        bool editable = item is { IsBuiltIn: false };
        renameBox.Enabled = renameBtn.Enabled = deleteBtn.Enabled = editable;
        renameBox.Text = item?.Preset.Name ?? "";
        infoLabel.Text = item == null
            ? ""
            : item.IsBuiltIn
                ? "Tovární preset je chráněn před úpravou a odstraněním."
                : "Přejmenování nebo odstranění nezmění již uložené mapy.";
    }

    private void RenameSelected()
    {
        if (list.SelectedItem is not PresetItem { IsBuiltIn: false } item) return;
        string newName = renameBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(newName) || newName.Length > 80 || newName.Any(char.IsControl))
        {
            MessageBox.Show(this, "Zadejte platný název presetu (1–80 znaků).", "Mastermind", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        bool isBuiltInConflict = StylePreset.BuiltInNodePresets.Concat(StylePreset.BuiltInRelationPresets)
            .Any(p => p.Name.Equals(newName, StringComparison.CurrentCultureIgnoreCase));
        if (isBuiltInConflict)
        {
            MessageBox.Show(this, $"Název „{newName}“ patří továrnímu presetu. Zvolte jiný název.", "Mastermind", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        var lib = readLibrary();
        if ((lib.Presets ?? []).Any(p => !p.Name.Equals(item.Preset.Name, StringComparison.CurrentCultureIgnoreCase)
            && p.Name.Equals(newName, StringComparison.CurrentCultureIgnoreCase)))
        {
            MessageBox.Show(this, $"Vlastní preset s názvem „{newName}“ již existuje.", "Mastermind", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        if (updateLibrary(l => l with
        {
            Presets = (l.Presets ?? []).Select(p =>
                p.Name.Equals(item.Preset.Name, StringComparison.CurrentCultureIgnoreCase) ? p with { Name = newName } : p).ToArray()
        }))
        {
            RebuildList(newName);
        }
    }

    private void DeleteSelected()
    {
        if (list.SelectedItem is not PresetItem { IsBuiltIn: false } item) return;
        if (MessageBox.Show(this,
            $"Odstranit vlastní preset „{item.Preset.Name}“?\nJiž uložené mapy zůstanou nezměněny.",
            "Mastermind", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
            return;
        if (updateLibrary(l => l with
        {
            Presets = (l.Presets ?? []).Where(p => !p.Name.Equals(item.Preset.Name, StringComparison.CurrentCultureIgnoreCase)).ToArray()
        }))
        {
            RebuildList();
        }
    }
}
