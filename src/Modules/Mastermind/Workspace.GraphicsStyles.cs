using RadimHub.Controls;
using SkiaSharp;

namespace RadimHub.Mastermind;

internal enum StyleEditScope { Node, Branch, Level, Map }

internal sealed partial class Workspace
{
    private FloatingPalette? floatingPalette;
    private readonly ContextMenuStrip floatingPresetMenu = new();
    private StyleEditScope styleScope = StyleEditScope.Node;
    private Style? copiedNodeStyle;

    // Inspector MM-GS controls
    private FluentComboBox canvasPaletteCombo = null!;
    private FluentButton nodeIconButton = null!;
    private FluentComboBox nodePresetCombo = null!;
    private FluentComboBox styleScopeCombo = null!;
    private FluentButton resetInheritedBtn = null!;
    private FluentButton copyFormatBtn = null!;
    private FluentButton pasteFormatBtn = null!;
    private Label mixedStyleHint = null!;
    private FluentComboBox relationPresetCombo = null!;

    private void BuildFloatingPalette()
    {
        floatingPalette = new FloatingPalette();
        floatingPalette.FillPicked += rgb => ApplyStyleOverrideToSelection(new StyleOverride
        {
            Fill = rgb,
            Ink = Renderer.IsDarkColor(rgb) ? 0xffffff : 0x1e293b
        });
        floatingPalette.CustomFillRequested += () =>
        {
            if (selected.Count == 0 || !scene.Boxes.TryGetValue(Primary, out var b)) return;
            using var picker = new ColorDialog { Color = Color.FromArgb(255, Color.FromArgb(b.ResolvedStyle.Fill)), FullOpen = true };
            if (picker.ShowDialog(this) == DialogResult.OK)
                ApplyStyleOverrideToSelection(new StyleOverride { Fill = picker.Color.ToArgb() & 0xffffff });
        };
        floatingPalette.InkColorRequested += () =>
        {
            if (selected.Count == 0 || !scene.Boxes.TryGetValue(Primary, out var b)) return;
            using var picker = new ColorDialog { Color = Color.FromArgb(255, Color.FromArgb(b.ResolvedStyle.Ink)), FullOpen = true };
            if (picker.ShowDialog(this) == DialogResult.OK)
                ApplyStyleOverrideToSelection(new StyleOverride { Ink = picker.Color.ToArgb() & 0xffffff });
        };
        floatingPalette.BoldToggled += () =>
        {
            if (selected.Count == 0 || !scene.Boxes.TryGetValue(Primary, out var b)) return;
            ApplyStyleOverrideToSelection(new StyleOverride { Bold = !b.ResolvedStyle.Bold });
        };
        floatingPalette.ShapeCycled += () =>
        {
            if (selected.Count == 0 || !scene.Boxes.TryGetValue(Primary, out var b)) return;
            var next = (Shape)(((int)b.ResolvedStyle.Shape + 1) % NodeShapes.All.Length);
            ApplyStyleOverrideToSelection(new StyleOverride { Shape = next });
        };
        floatingPalette.PresetMenuRequested += loc =>
        {
            floatingPresetMenu.Items.Clear();
            foreach (var p in AllNodePresets())
            {
                var preset = p;
                floatingPresetMenu.Items.Add(preset.Name.Replace("&", "&&"), null, (_, _) => ApplyNodePreset(preset));
            }
            floatingPresetMenu.Show(floatingPalette, loc);
        };
        floatingPalette.IconGalleryRequested += OpenIconGallery;

        canvas.Controls.Add(floatingPalette);
        floatingPalette.BringToFront();
    }

    private void UpdateFloatingPalette()
    {
        if (floatingPalette == null) return;
        bool shouldShow = !frozen
            && editing == null
            && !dragging
            && !draggingCallout
            && !marquee
            && !pan
            && selected.Count > 0
            && selectedRelation == null
            && selectedGraphic == null
            && scene.Boxes.TryGetValue(Primary, out var primaryBox)
            && canvas.ClientSize.Width >= LogicalToDeviceUnits(420)
            && canvas.ClientSize.Height >= LogicalToDeviceUnits(240);

        if (!shouldShow)
        {
            floatingPalette.Visible = false;
            return;
        }

        var box = scene.Boxes[Primary];
        var screenRect = RectangleF.FromLTRB(
            box.Bounds.Left * view.Scale + view.Origin.X,
            box.Bounds.Top * view.Scale + view.Origin.Y,
            box.Bounds.Right * view.Scale + view.Origin.X,
            box.Bounds.Bottom * view.Scale + view.Origin.Y);

        if (screenRect.Right < 0 || screenRect.Bottom < 0
            || screenRect.Left > canvas.ClientSize.Width || screenRect.Top > canvas.ClientSize.Height)
        {
            floatingPalette.Visible = false;
            return;
        }

        floatingPalette.SyncState(box.ResolvedStyle);
        Rectangle? mmBounds = minimap is { Visible: true } ? minimap.Bounds : null;
        floatingPalette.PositionNear(screenRect, canvas.ClientSize, mmBounds);
        floatingPalette.Visible = true;
        floatingPalette.BringToFront();
    }

    private void HideFloatingPalette()
    {
        if (floatingPalette != null) floatingPalette.Visible = false;
    }

    private IEnumerable<StylePreset> AllNodePresets() =>
        StylePreset.BuiltInNodePresets.Concat((library.Presets ?? []).Where(p => p.Target == PresetTarget.Node));

    private IEnumerable<StylePreset> AllRelationPresets() =>
        StylePreset.BuiltInRelationPresets.Concat((library.Presets ?? []).Where(p => p.Target == PresetTarget.Relation));

    private IEnumerable<BranchPalette> AllPalettes() =>
        BranchPalette.BuiltIn.Concat(library.Palettes ?? []);

    internal void ApplyThemeToDocument(MapTheme theme, bool clearLocalOverrides = false)
    {
        if (clearLocalOverrides)
        {
            if (MessageBox.Show(this,
                "Použít motiv a odstranit všechny lokální úpravy formátování uzlů na tomto listu?",
                "Mastermind", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                return;
        }
        Apply(theme.ApplyWithPairedPalette(Document, preserveLocalOverrides: !clearLocalOverrides), true);
    }

    internal void OpenThemeEditor()
    {
        Finish();
        CommitInspectorContent();
        using var dlg = new ThemeEditorDialog(
            () => library,
            change => ChangeLibrary(change),
            Document,
            darkTheme,
            ModuleIdentityForMastermind());
        var result = dlg.ShowDialog(this);
        RefreshThemeGalleries();
        SyncInspector();
        if (result == DialogResult.OK && dlg.AppliedTheme != null)
            ApplyThemeToDocument(dlg.AppliedTheme);
    }

    internal void ClearAllLocalOverridesWithConfirm()
    {
        bool anyLocal = Document.Nodes.Any(n => n.LocalStyle is { IsEmpty: false } || !n.InheritStyle);
        if (!anyLocal)
        {
            notice = "Všechny uzly již dědí styl";
            UpdateStatus();
            return;
        }
        if (MessageBox.Show(this,
            "Odstranit individuální formátování všech uzlů na aktuálním listu a obnovit děděný styl motivu?",
            "Mastermind", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
            return;
        var theme = Document.Theme ?? MapTheme.Blue;
        Apply(theme.Apply(Document, preserveLocalOverrides: false), true);
    }

    internal bool ImportCustomIconFromFile(string sourcePath)
    {
        byte[] bytes = ManagedMaps.ReadValidatedIconFileBytes(sourcePath);
        string baseName = Path.GetFileNameWithoutExtension(sourcePath);
        library = managed.ImportCustomIconTransactional(bytes, baseName, enterWriter, out _, out _);
        RefreshSidebarGroups();
        return true;
    }

    internal bool DeleteCustomIconFromLibrary(string sha256)
    {
        try
        {
            library = managed.DeleteCustomIconTransactional(sha256, enterWriter);
            RefreshSidebarGroups();
            return true;
        }
        catch (Exception ex) when (MapFile.Expected(ex))
        {
            Warn($"Vlastní ikonu nelze odstranit.\n{ex.Message}");
            return false;
        }
    }

    internal bool DeleteCustomTemplateFromLibrary(string id, string fileName)
    {
        try
        {
            library = managed.DeleteCustomTemplateTransactional(id, fileName, enterWriter);
            RefreshSidebarGroups();
            return true;
        }
        catch (Exception ex) when (MapFile.Expected(ex))
        {
            Warn($"Vlastní šablonu nelze odstranit.\n{ex.Message}");
            return false;
        }
    }

    internal void OpenIconGallery()
    {
        if (selected.Count == 0) return;
        Finish();
        CommitInspectorContent();
        var current = scene.Boxes.TryGetValue(Primary, out var b) ? b.Node.GraphicIcon : null;
        var accent = ModuleIdentityForMastermind();
        using var dlg = new IconGalleryDialog(
            managed,
            () => library,
            change => ChangeLibrary(change),
            ImportCustomIconFromFile,
            DeleteCustomIconFromLibrary,
            current,
            darkTheme,
            accent);
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        if (dlg.RemoveRequested)
            Apply(Document.Change(selected, n => n with { GraphicIcon = null, Icon = Symbol.None }));
        else if (dlg.SelectedIcon != null)
            Apply(Document.Change(selected, n => n with { GraphicIcon = dlg.SelectedIcon, Icon = Symbol.None }));
    }

    internal void ApplyStyleOverrideToSelection(StyleOverride ov)
    {
        if (selected.Count == 0 || ov.IsEmpty) return;
        if (styleScope == StyleEditScope.Node)
        {
            Apply(Document.Change(selected, n =>
            {
                if (n.InheritStyle)
                    return n with { LocalStyle = (n.LocalStyle ?? new StyleOverride()).Merge(ov) };
                return n with { Style = ov.ApplyTo(n.Style) };
            }));
            return;
        }

        if (styleScope == StyleEditScope.Branch)
        {
            var tops = Document.Tops(selected);
            var branchIds = Document.Branches(tops);
            var topSet = tops.ToHashSet();
            var migrated = StyleResolver.MigrateLegacyNodes(Document, branchIds);
            Apply(migrated.Change(branchIds, n =>
            {
                if (topSet.Contains(n.Id))
                {
                    return n with
                    {
                        InheritStyle = true,
                        BranchStyle = (n.BranchStyle ?? new StyleOverride()).Merge(ov)
                    };
                }
                return n;
            }));
            return;
        }

        if (styleScope == StyleEditScope.Level)
        {
            var depths = selected.Select(id => NodeDepth(Document, id)).Distinct().ToHashSet();
            var existing = (Document.StyleRules?.Levels ?? []).ToDictionary(l => l.Depth, l => l.Style);
            foreach (int d in depths)
            {
                if (d is < 0 or > 16) continue;
                existing[d] = existing.TryGetValue(d, out var cur) ? cur.Merge(ov) : ov;
            }
            var rules = new SheetStyleRules(
                existing.OrderBy(kv => kv.Key).Select(kv => new LevelStyleRule(kv.Key, kv.Value)).ToArray(),
                Document.StyleRules?.Palette);
            var affected = Document.Nodes.Where(n => depths.Contains(NodeDepth(Document, n.Id))).Select(n => n.Id).ToArray();
            var migrated = StyleResolver.MigrateLegacyNodes(Document, affected);
            Apply(migrated with { StyleRules = rules });
            return;
        }

        if (styleScope == StyleEditScope.Map)
        {
            var migrated = StyleResolver.MigrateLegacyNodes(Document);
            var curTheme = migrated.Theme ?? MapTheme.Blue;
            var updatedTheme = curTheme with
            {
                Root = ov.ApplyTo(curTheme.Root),
                Main = ov.ApplyTo(curTheme.Main),
                Topic = ov.ApplyTo(curTheme.Topic)
            };
            Apply(migrated with { Theme = updatedTheme });
        }
    }

    internal static int NodeDepth(Map map, Guid nodeId)
    {
        var byId = map.Nodes.ToDictionary(n => n.Id);
        if (!byId.TryGetValue(nodeId, out var cur)) return 0;
        int depth = 0;
        while (cur.ParentId is Guid pid && byId.TryGetValue(pid, out var p) && depth < 260)
        {
            depth++;
            cur = p;
        }
        return depth;
    }

    internal void ResetInheritedStyle()
    {
        if (selected.Count == 0) return;
        Apply(Document.Change(selected, n => n with
        {
            InheritStyle = true,
            LocalStyle = null,
            BranchStyle = styleScope == StyleEditScope.Branch ? null : n.BranchStyle
        }));
    }

    internal void CopyNodeFormatting()
    {
        if (selected.Count == 0 || !scene.Boxes.TryGetValue(Primary, out var box)) return;
        copiedNodeStyle = box.ResolvedStyle;
        notice = "Formátování zkopírováno";
        UpdateStatus();
        SyncInspector();
    }

    internal void PasteNodeFormatting()
    {
        if (copiedNodeStyle == null || selected.Count == 0) return;
        var ov = StyleOverride.FromFullStyle(copiedNodeStyle);
        Apply(Document.Change(selected, n => n.InheritStyle
            ? n with { LocalStyle = ov }
            : n with { Style = copiedNodeStyle }));
    }

    internal void ApplyBranchPalette(BranchPalette? palette)
    {
        var rules = new SheetStyleRules(Document.StyleRules?.Levels ?? [], palette);
        var migrated = StyleResolver.MigrateLegacyNodes(Document);
        var next = migrated with { StyleRules = rules.IsEmpty ? null : rules };
        Apply(next);
    }

    internal void ApplyNodePreset(StylePreset preset)
    {
        if (preset.Target != PresetTarget.Node || preset.NodeStyle == null || selected.Count == 0) return;
        ApplyStyleOverrideToSelection(preset.NodeStyle);
    }

    internal void SaveSelectionAsPreset()
    {
        if (selected.Count == 0 || !scene.Boxes.TryGetValue(Primary, out var box)) return;
        if (AskName("Vlastní preset uzlu", "Název presetu") is not { } name) return;
        if (StylePreset.BuiltInNodePresets.Concat(StylePreset.BuiltInRelationPresets)
            .Any(p => p.Name.Equals(name, StringComparison.CurrentCultureIgnoreCase)))
        {
            Warn($"Název „{name}“ patří továrnímu presetu a nelze jej přepsat.");
            return;
        }
        var baseStyle = (Document.Theme ?? MapTheme.Blue).Topic;
        var diff = StyleOverride.Diff(baseStyle, box.ResolvedStyle);
        if (diff.IsEmpty) diff = StyleOverride.FromFullStyle(box.ResolvedStyle);
        var preset = new StylePreset(name, PresetTarget.Node, diff);
        bool Same(StylePreset p) => p.Name.Equals(name, StringComparison.CurrentCultureIgnoreCase);
        if ((library.Presets ?? []).Any(Same) && MessageBox.Show(this, $"Nahradit preset „{name}“?", "Mastermind",
            MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
        ChangeLibrary(l => l with { Presets = [.. (l.Presets ?? []).Where(p => !Same(p)), preset] });
        SyncInspector();
    }

    internal void SaveRelationAsPreset()
    {
        if (selectedRelation is not { } rel) return;
        if (AskName("Vlastní preset vztahu", "Název presetu") is not { } name) return;
        if (StylePreset.BuiltInNodePresets.Concat(StylePreset.BuiltInRelationPresets)
            .Any(p => p.Name.Equals(name, StringComparison.CurrentCultureIgnoreCase)))
        {
            Warn($"Název „{name}“ patří továrnímu presetu a nelze jej přepsat.");
            return;
        }
        var preset = new StylePreset(name, PresetTarget.Relation,
            RelationColor: rel.Color, RelationThickness: rel.Thickness, RelationStroke: rel.Stroke, RelationArrows: rel.Arrows);
        bool Same(StylePreset p) => p.Name.Equals(name, StringComparison.CurrentCultureIgnoreCase);
        if ((library.Presets ?? []).Any(Same) && MessageBox.Show(this, $"Nahradit preset „{name}“?", "Mastermind",
            MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
        ChangeLibrary(l => l with { Presets = [.. (l.Presets ?? []).Where(p => !Same(p)), preset] });
        SyncInspector();
    }

    internal void ManageCustomPalettes()
    {
        Finish();
        CommitInspectorContent();
        using var dlg = new PaletteManagerDialog(() => library, change => ChangeLibrary(change), darkTheme);
        dlg.ShowDialog(this);
        SyncInspector();
    }

    internal void ManageCustomPresets()
    {
        Finish();
        CommitInspectorContent();
        using var dlg = new PresetManagerDialog(() => library, change => ChangeLibrary(change), darkTheme);
        dlg.ShowDialog(this);
        SyncInspector();
    }

    internal void ExportStylePackage()
    {
        Finish();
        CommitInspectorContent();
        var pkg = new StylePackage(
            StylePackage.CurrentVersion,
            library.Themes,
            library.Palettes ?? [],
            library.Presets ?? []);
        if (pkg.Themes.Length == 0 && pkg.Palettes.Length == 0 && pkg.Presets.Length == 0)
        {
            MessageBox.Show(this, "Knihovna zatím neobsahuje žádné vlastní motivy, palety ani presety k exportu.", "Mastermind",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        using var save = new SaveFileDialog
        {
            Title = "Exportovat balíček stylů",
            Filter = "Balíček stylů Mastermind (*.mmstyle.json)|*.mmstyle.json",
            FileName = "mastermind-styly.mmstyle.json"
        };
        if (save.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            byte[] bytes = pkg.Serialize();
            File.WriteAllBytes(save.FileName, bytes);
            notice = "Balíček stylů exportován";
            UpdateStatus();
        }
        catch (Exception ex) when (MapFile.Expected(ex))
        {
            Warn($"Balíček stylů nelze exportovat.\n{ex.Message}");
        }
    }

    internal void ImportStylePackage()
    {
        Finish();
        CommitInspectorContent();
        using var open = new OpenFileDialog
        {
            Title = "Importovat balíček stylů",
            Filter = "Balíček stylů Mastermind (*.mmstyle.json)|*.mmstyle.json",
            CheckFileExists = true
        };
        if (open.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            var pkg = StylePackage.Deserialize(File.ReadAllBytes(open.FileName));
            var conflicts = new List<string>();
            foreach (var t in pkg.Themes)
                if (library.Themes.Any(e => e.Name.Equals(t.Name, StringComparison.CurrentCultureIgnoreCase)))
                    conflicts.Add($"Motiv: {t.Name}");
            foreach (var p in pkg.Palettes)
                if ((library.Palettes ?? []).Any(e => e.Name.Equals(p.Name, StringComparison.CurrentCultureIgnoreCase)))
                    conflicts.Add($"Paleta: {p.Name}");
            foreach (var pr in pkg.Presets)
                if ((library.Presets ?? []).Any(e => e.Name.Equals(pr.Name, StringComparison.CurrentCultureIgnoreCase)))
                    conflicts.Add($"Preset: {pr.Name}");

            bool overwrite = false;
            if (conflicts.Count > 0)
            {
                var answer = MessageBox.Show(this,
                    $"Balíček obsahuje {pkg.Themes.Length} motivů, {pkg.Palettes.Length} palet a {pkg.Presets.Length} presetů.\n" +
                    $"Nalezeny konflikty názvů ({conflicts.Count}): {string.Join(", ", conflicts.Take(5))}\n\n" +
                    "Ano = nahradit konfliktní položky\nNe = přeskočit konfliktní položky\nStorno = zrušit import",
                    "Import balíčku stylů", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
                if (answer == DialogResult.Cancel) return;
                overwrite = answer == DialogResult.Yes;
            }

            if (ChangeLibrary(l =>
            {
                var themes = l.Themes.ToList();
                foreach (var t in pkg.Themes)
                {
                    int i = themes.FindIndex(e => e.Name.Equals(t.Name, StringComparison.CurrentCultureIgnoreCase));
                    if (i < 0) themes.Add(t);
                    else if (overwrite) themes[i] = t;
                }
                var palettes = (l.Palettes ?? []).ToList();
                foreach (var p in pkg.Palettes)
                {
                    int i = palettes.FindIndex(e => e.Name.Equals(p.Name, StringComparison.CurrentCultureIgnoreCase));
                    if (i < 0) palettes.Add(p);
                    else if (overwrite) palettes[i] = p;
                }
                var presets = (l.Presets ?? []).ToList();
                foreach (var pr in pkg.Presets)
                {
                    int i = presets.FindIndex(e => e.Name.Equals(pr.Name, StringComparison.CurrentCultureIgnoreCase));
                    if (i < 0) presets.Add(pr);
                    else if (overwrite) presets[i] = pr;
                }
                return l with { Themes = themes.ToArray(), Palettes = palettes.ToArray(), Presets = presets.ToArray() };
            }))
            {
                RefreshThemeGalleries();
                SyncInspector();
                notice = "Balíček stylů importován";
                UpdateStatus();
            }
        }
        catch (Exception ex) when (MapFile.Expected(ex))
        {
            Warn($"Balíček stylů nelze importovat.\n{ex.Message}");
        }
    }

    internal void ShowTemplateGallery()
    {
        Finish();
        CommitInspectorContent();
        using var dlg = new TemplateGalleryDialog(
            managed,
            () => library,
            DeleteCustomTemplateFromLibrary,
            darkTheme,
            ModuleIdentityForMastermind());
        if (dlg.ShowDialog(this) != DialogResult.OK || dlg.CreatedMap == null) return;
        var created = dlg.CreatedMap;
        NewTemplate(() => created);
    }

    internal void SaveCurrentAsTemplate()
    {
        Finish();
        CommitInspectorContent();
        using var dlg = new SaveTemplateDialog(Document, darkTheme);
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            var templateMap = MapTemplates.CreateTemplateFromMap(Document, dlg.Options);
            library = managed.SaveCustomTemplateTransactional(templateMap, dlg.TemplateName, dlg.TemplateCategory, enterWriter, out _);
            RefreshSidebarGroups();
            notice = $"Šablona „{dlg.TemplateName}“ uložena";
            UpdateStatus();
        }
        catch (Exception ex) when (MapFile.Expected(ex))
        {
            Warn($"Šablonu nelze uložit.\n{ex.Message}");
        }
    }

    internal void ApplyForTest(Map map) => Apply(map);
    internal void SelectNodesForTest(params Guid[] ids) => SelectNodes(ids);
    internal void UndoForTest() => Travel(false);
}
