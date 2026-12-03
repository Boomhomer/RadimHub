using RadimHub.Controls;
using RadimHub.VisualIdentity;
using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;
using static RadimHub.Modules.XmlFeedExplorer.MappingPresentation;

namespace RadimHub.Modules.XmlFeedExplorer;

internal sealed partial class MappingEditor
{
    private readonly XmlTreePane _xmlTree;
    private FluentTextBox _search => _xmlTree.Search;
    private readonly FluentButton _assignNode = MappingButton("Přiřadit uzel", "MappingAssignNode", 115);
    private ToolStripItem _useTreeRecord = null!;
    private readonly Label _suggestionStatus = ExplorerUi.Label("");
    private ViewerDocument? _sampleDocument;
    private readonly Label _dropHint = ExplorerUi.Label("Přetáhněte uzel na pole. Volná plocha vytvoří nové pole po potvrzení.");
    private ExplorerGrid<Suggestion> _suggestions = null!;
    private bool _fillingRecords;
    private int _dragRow = -1;

    private sealed record Suggestion(Guid Id, SemanticField Field, PathStatistics Source, string Selector, double Score, string Reason);

    private bool CanEdit => !_readOnly && !_mutation && !_stopping;

    private Control SourceView()
    {
        var sourceTabs = MappingTabs("MappingSourceTabs", "Zdroj a návrhy mapování");
        var tree = _xmlTree.Tree;
        _xmlTree.SelectionChanged += (_, _) => UpdateSourceActions();
        tree.ItemDrag += (_, e) =>
        {
            if (_xmlTree.StructuralPath(e.Item as TreeNode) is { } node && CanAssign(node))
                tree.DoDragDrop(node, DragDropEffects.Copy);
        };
        _useTreeRecord = tree.ContextMenuStrip!.Items.Add("Použít jako záznam", null, (_, _) =>
        {
            if (_xmlTree.SelectedPath is { Path.Kind: NodeKind.Element } node) ChooseRecord(node.Path.Canonical);
        });
        _assignNode.Click += (_, _) =>
        {
            if (_xmlTree.SelectedPath is not { } source || !CanAssign(source)) return;
            if (SelectedTarget() is { } target) Assign(source, target, false);
            else ChooseTarget(source);
        };
        var source = ExplorerUi.Tab("Strom XML", _xmlTree);
        source.Padding = new(0, 4, 0, 0);
        sourceTabs.TabPages.Add(source);

        _suggestions = new("MappingSuggestions", "Návrhy mapování a alternativy", s => s.Id,
        [
            new("Pole", 118, s => s.Field.Name), new("Zdrojový selektor", 168, s => s.Selector),
            new("Skóre", 63, s => s.Score.ToString("P0"), s => s.Score),
            new("Podklad", 150, s => s.Reason)
        ]);
        _suggestions.MultiSelect = false;
        var suggestionActions = ExplorerUi.Actions();
        _acceptConfident.Click += (_, _) => AcceptConfident();
        suggestionActions.Controls.Add(_acceptConfident);
        Action(suggestionActions, "Přijmout", "MappingAcceptSuggestion", 81, () => ApplySuggestion(false));
        Action(suggestionActions, "Upravit", "MappingEditSuggestion", 71, () => ApplySuggestion(true));
        Action(suggestionActions, "Skrýt návrh", "MappingRejectSuggestion", 93, () =>
        {
            if (_suggestions.SelectedItems.FirstOrDefault() is { } s) { _rejected.Add(s.Id); ShowSuggestions(); }
        });
        sourceTabs.TabPages.Add(ExplorerUi.Tab("Návrhy vazeb", ExplorerUi.Rows((suggestionActions, false), (_suggestionStatus, false), (_suggestions, true))));

        return sourceTabs;
    }

    private Control RecordView()
    {
        // Záznamová cesta má jedno místo: výběr s počtem záznamů. Ruční zadání a jmenné prostory
        // jsou méně častá nastavení, proto jsou v nabídce „Další možnosti“.
        _recordOptions.SelectedIndexChanged += (_, _) =>
        {
            if (!_fillingRecords && _recordOptions.SelectedItem is Option<string> option) ChooseRecord(option.Value);
        };
        var menu = new ContextMenuStrip { Name = "MappingRecordMenu" };
        menu.Items.Add(new ToolStripMenuItem("Zadat cestu ručně…", null, (_, _) => EnterRecordPath()) { Name = "MappingEnterRecordPath" });
        menu.Items.Add(new ToolStripMenuItem("Jmenné prostory…", null, (_, _) => EditNamespaces()) { Name = "MappingNamespaces" });
        var defaults = new ToolStripMenuItem("Nastavit doporučené politiky", null, (_, _) => ApplyOverflowDefaults())
            { Name = "MappingRecommendOverflow" };
        menu.Items.Add(defaults);
        menu.Opening += (_, _) => defaults.Enabled = HasImplicitOverflowDefaults();
        ExplorerUi.ThemeMenu(menu, _dark);
        _recordMore.ContextMenuStrip = menu;
        _recordMore.Click += (_, _) => menu.Show(_recordMore, new Point(0, _recordMore.Height));
        Disposed += (_, _) => menu.Dispose();
        var record = new TableLayoutPanel { ColumnCount = 3, RowCount = 1, AutoSize = true, Dock = DockStyle.Top, Margin = Padding.Empty };
        record.ColumnStyles.Add(new(SizeType.Absolute, 88));
        record.ColumnStyles.Add(new(SizeType.Percent, 100));
        record.ColumnStyles.Add(new(SizeType.AutoSize));
        record.Controls.Add(ExplorerUi.Label("Záznam"), 0, 0);
        record.Controls.Add(_recordOptions, 1, 0);
        record.Controls.Add(_recordMore, 2, 0);
        return record;
    }

    private readonly FluentButton _recordMore = MappingButton("Další možnosti ▾", "MappingRecordMore", 128);

    private void EnterRecordPath()
    {
        if (!CanEdit) return;
        using var dialog = ExplorerUi.Dialog(this, "Záznamová cesta", new(620, 210));
        dialog.Name = "MappingRecordPathDialog";
        var box = ExplorerUi.TextBox("MappingRecordPath", _paths.ContainsKey(_recordPath) ? DisplayPath(_recordPath) : _recordPath, 16384);
        box.PlaceholderText = "/katalog/produkt nebo kanonická cesta /Element:…";
        box.AccessibleName = "Záznamová cesta";
        box.Dock = DockStyle.Top;
        var hint = ExplorerUi.Label("Cesta k elementu, který se opakuje pro každý produkt.");
        hint.MaximumSize = new(570, 0);
        var actions = ExplorerUi.Actions();
        string? resolved = null;
        var apply = MappingButton("Použít", "MappingUseManual", 90, primary: true);
        apply.Click += (_, _) =>
        {
            resolved = ResolveRecordPath(box.Text.Trim(), out var problem);
            if (resolved != null) dialog.DialogResult = DialogResult.OK;
            else { box.InvalidInput = true; hint.Text = problem; }
        };
        Action(actions, "Zrušit", "MappingRecordPathCancel", 80, () => dialog.DialogResult = DialogResult.Cancel);
        actions.Controls.Add(apply);
        dialog.AcceptButton = apply;
        dialog.Controls.Add(ExplorerUi.Rows((box, false), (hint, false), (new Panel(), true), (actions, false)));
        ExplorerUi.Theme(dialog, _dark);
        dialog.ActiveControl = box;
        if (dialog.ShowDialog(this) == DialogResult.OK && resolved != null) ChooseRecord(resolved);
    }

    private string? ResolveRecordPath(string path, out string problem)
    {
        problem = "";
        if (!path.StartsWith("/Element:", StringComparison.Ordinal))
        {
            var matching = _paths.Values.Where(p => p.Path.Kind == NodeKind.Element &&
                DisplayPath(p.Path.Canonical) == path).Take(2).ToArray();
            if (matching.Length != 1)
            {
                problem = "Zadejte jednoznačnou cestu podle struktury nebo kanonickou cestu /Element:…";
                return null;
            }
            path = matching[0].Path.Canonical;
        }
        bool valid = _structure == null ? path.StartsWith("/Element:", StringComparison.Ordinal) :
            _paths.TryGetValue(path, out var row) && row.Path.Kind == NodeKind.Element;
        if (!valid) problem = "Záznamová cesta musí ukazovat na element vybraného snapshotu.";
        return valid ? path : null;
    }

    private Control TargetView(Control viewport)
    {
        var actions = ExplorerUi.Actions();
        Action(actions, "Upravit vazbu", "MappingEditBinding", 106, () => EditSelectedBinding(true));
        Action(actions, "Odebrat vazbu", "MappingRemoveBinding", 108, RemoveBinding);
        Action(actions, "Klíč záznamu", "MappingEditKeys", 107, EditKeys);
        _targetGroup.SelectedIndexChanged += (_, _) => UpdateTargets();
        _targets.CellDoubleClick += (_, e) => { if (e.RowIndex >= 0) EditSelectedBinding(true); };
        _targets.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Delete) RemoveBinding();
            if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; EditSelectedBinding(true); }
        };
        _dropHint.AutoSize = false;
        _dropHint.Name = "MappingNewFieldDropZone";
        _dropHint.Dock = DockStyle.Fill;
        _dropHint.Height = 25;
        AttachDrop(_targets);
        AttachDrop(_dropHint);
        _targets.CellFormatting += (_, e) =>
        {
            if (_dragRow >= 0 && e.RowIndex == _dragRow)
                e.CellStyle!.BackColor = e.CellStyle.SelectionBackColor = ControlTokens.For(_dark).Raised;
        };
        return ExplorerUi.Rows((_targetGroup, false), (actions, false), (viewport, true), (_dropHint, false));
    }

    private void RefreshMappedSources()
    {
        var sources = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        if (_structure != null && _paths.ContainsKey(_recordPath))
        {
            foreach (var binding in _bindings.Values)
            {
                var plan = new MappingPlan(_recordPath, _namespaces, [binding]);
                try
                {
                    if (binding.Parameters is { } parameters)
                    {
                        var paths = MappingRules.ParameterPaths(plan);
                        foreach (var parameter in parameters)
                            Add(paths[parameter.Binding.FieldId], $"{FieldName(binding.FieldId)} · {parameter.Binding.Name}");
                    }
                    else Add(MappingRules.FieldPaths(plan)[binding.FieldId], FieldName(binding.FieldId));
                }
                catch (Exception error) when (InvalidSyntax(error))
                {
                    // A draft selector can be unresolved while its record path or namespaces are being edited.
                }
            }
        }
        _xmlTree.SetMappedSources(sources);

        void Add(string path, string target)
        {
            if (!sources.TryGetValue(path, out var names)) sources.Add(path, names = []);
            names.Add(target);
        }
    }

    private void ReloadTargetGroups()
    {
        Guid? selected = (_targetGroup.SelectedItem as Option<Guid?>)?.Value;
        _targetGroup.Items.Clear();
        _targetGroup.Items.Add(new Option<Guid?>(null, "Všechny skupiny"));
        _targetGroup.Items.AddRange(_schema.Groups.Select(g => new Option<Guid?>(g.Id, g.Name)).ToArray());
        var index = Array.FindIndex(_schema.Groups, g => g.Id == selected);
        _targetGroup.SelectedIndex = index + 1;
    }

    private void FillTreeAndCandidates()
    {
        _rejected.Clear();
        _recordProposals = _structure == null ? [] : MappingRules.Propose(_structure.Paths).Take(70).Select(r => r.Path).ToArray();
        FillRecordOptions();
        _xmlTree.SetDocument(_structure == null ? new Dictionary<string, PathStatistics>() :
            _structure.Paths.ToDictionary(p => p.Path.Canonical, StringComparer.Ordinal),
            SelectedSnapshot is { } snapshot && _structure != null ?
                (path, ordinal, token) => ReadSample(snapshot.Hash, path, ordinal, token) : null,
            _paths.GetValueOrDefault(_recordPath));
        ShowRecord();
        ShowSuggestions();
    }

    private async Task<ViewerFragment?> ReadSample(string hash, string path, long ordinal, CancellationToken token)
    {
        if (_sampleDocument?.Profile.Hash != hash)
        {
            _sampleDocument?.Dispose();
            _sampleDocument = null;
            var scheduler = _operations.Scheduler ?? throw new InvalidOperationException("CatalogNotReady");
            // XmlTreePane serializes these reads and drains them before the editor releases the cache.
            _sampleDocument = await Task.Run(() =>
                scheduler.CreateViewer().OpenSnapshotAsync(_feed.Id, hash, cancellation: token), token);
        }
        token.ThrowIfCancellationRequested();
        var document = _sampleDocument;
        return await Task.Run(() => document.ReadPage(path, ordinal, 1, token).FirstOrDefault(), token);
    }

    private bool CanAssign(PathStatistics source) => CanEdit &&
        _paths.ContainsKey(source.Path.Canonical) && InsideRecord(source);

    private void UpdateSourceActions()
    {
        var source = _xmlTree.SelectedPath;
        _useTreeRecord.Enabled = CanEdit && source is { Path.Kind: NodeKind.Element } &&
            _paths.ContainsKey(source.Path.Canonical);
        _assignNode.Enabled = source != null && CanAssign(source);
        UpdateConfidentAction();
        _assignNode.AccessibleDescription = _assignNode.Enabled ? "Přiřadí uzel vybranému poli nebo nabídne výběr cíle." :
            "Vyberte element nebo atribut uvnitř záznamové cesty.";
    }

    private void ChooseTarget(PathStatistics source)
    {
        using var dialog = ExplorerUi.Dialog(this, "Přiřadit XML uzel", new(645, 510));
        dialog.Name = "MappingChooseTarget";
        var search = ExplorerUi.TextBox("MappingChooseTargetSearch", maxLength: 256);
        search.PlaceholderText = "Hledat pole nebo skupinu";
        search.AccessibleName = search.PlaceholderText;
        search.Dock = DockStyle.Top;
        var grid = new ExplorerGrid<Target>("MappingChooseTargetFields", "Cílová pole", t => t.Id,
            [new("Pole", 248, t => t.Name), new("Skupina", 185, t => t.Group), new("Stav", 120, t => t.Status)]);
        grid.MultiSelect = false;
        var actions = ExplorerUi.Actions();
        var apply = MappingButton("Přiřadit", "MappingChooseTargetApply", 95, primary: true);
        apply.Click += (_, _) => { if (grid.SelectedItems.Count > 0) dialog.DialogResult = DialogResult.OK; };
        grid.CellDoubleClick += (_, e) => { if (e.RowIndex >= 0) apply.PerformClick(); };
        grid.SelectionUpdated += (_, _) => apply.Enabled = grid.SelectedItems.Count > 0;
        actions.Controls.Add(apply);
        bool create = false;
        var newField = MappingButton("Nové pole…", "MappingChooseTargetCreate", 110);
        newField.Enabled = _schema.Groups.Length > 0 && _bindings.Count < MappingRules.MaxFields;
        newField.Click += (_, _) =>
        {
            create = true;
            dialog.DialogResult = DialogResult.OK;
        };
        actions.Controls.Add(newField);
        Action(actions, "Zrušit", "MappingChooseTargetCancel", 80, () => dialog.DialogResult = DialogResult.Cancel);
        var groups = _schema.Groups.ToDictionary(g => g.Id, g => g.Name);
        var targets = _schema.Fields.Where(f => !f.Archived && (_bindings.ContainsKey(f.Id) || _bindings.Count < MappingRules.MaxFields))
            .Select(f =>
            {
                var mapped = _bindings.GetValueOrDefault(f.Id);
                return new Target(f.Id, groups[f.Group], f.Name, f, mapped, mapped == null ? "Bez vazby" : "Namapováno");
            }).ToArray();
        void Filter()
        {
            string query = search.Text.Trim();
            grid.SetRows(targets.Where(t => t.Name.Contains(query, StringComparison.CurrentCultureIgnoreCase) ||
                t.Group.Contains(query, StringComparison.CurrentCultureIgnoreCase)).ToArray());
        }
        search.TextChanged += (_, _) => Filter();
        Filter();
        apply.Enabled = false;
        dialog.AcceptButton = apply;
        dialog.Controls.Add(ExplorerUi.Rows((ExplorerUi.Label(DisplayPath(source.Path.Canonical)), false), (search, false),
            (grid, true), (actions, false)));
        ExplorerUi.Theme(dialog, _dark);
        grid.UseTheme(_dark);
        dialog.ActiveControl = search;
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        if (create) Start(ct => NewDroppedField(source, ct), mutation: true);
        else if (grid.SelectedItems.FirstOrDefault() is { } target) Assign(source, target, false);
    }

    private string DisplayPath(string path)
    {
        if (!_paths.ContainsKey(path)) return PrettyCanonical(path);
        var parts = new Stack<string>();
        for (string current = path; _paths.TryGetValue(current, out var p); current = MappingRules.ParentPath(p.Path))
        {
            var prefix = _namespaces.FirstOrDefault(x => x.Value == p.Path.NamespaceUri).Key;
            parts.Push((p.Path.Kind == NodeKind.Attribute ? "@" : "") +
                (prefix == null ? "" : prefix + ":") + p.Path.LocalName);
        }
        return "/" + string.Join('/', parts);
    }

    private static string PrettyCanonical(string path)=>CanonicalDisplay(path);

    private string[] _recordProposals = [];

    /// <summary>Naplní výběr záznamové cesty; zvolená cesta mimo návrhy se v něm objeví také.</summary>
    private void FillRecordOptions()
    {
        _fillingRecords = true;
        _recordOptions.Items.Clear();
        var paths = _recordProposals.ToList();
        if (_recordPath.Length > 0 && !paths.Contains(_recordPath)) paths.Insert(0, _recordPath);
        var options = paths.Select(path => new Option<string>(path, _paths.TryGetValue(path, out var row)
            ? $"{DisplayPath(path)} · {row.Occurrences:N0} záznamů" : $"{DisplayPath(path)} · není ve snapshotu")).ToArray();
        _recordOptions.Items.AddRange(options);
        _recordOptions.SelectedIndex = Array.FindIndex(options, o => o.Value == _recordPath);
        _fillingRecords = false;
    }

    private void ShowRecord()
    {
        _recordInfo.Text = _paths.ContainsKey(_recordPath) ? "" :
            _recordPath.Length > 0 ? "Zvolená záznamová cesta v tomto snapshotu není." : "Zvolte element opakujícího se záznamu.";
        _recordInfo.Visible = _recordInfo.Text.Length > 0;
        _recordInfo.Tag = _recordPath;
        _xmlTree.SetRecord(_paths.GetValueOrDefault(_recordPath));
        UpdateSourceActions();
        if ((_recordOptions.SelectedItem as Option<string>)?.Value != _recordPath) FillRecordOptions();
    }

    private void ChooseRecord(string path)
    {
        if (!CanEdit) return;
        bool valid = _structure == null ? path.StartsWith("/Element:", StringComparison.Ordinal) :
            _paths.TryGetValue(path, out var row) && row.Path.Kind == NodeKind.Element;
        if (!valid) { _status.Text = "Záznamová cesta musí ukazovat na element vybraného snapshotu."; return; }
        if (_recordPath == path) return;
        _recordPath = path;
        ShowRecord();
        _rejected.Clear();
        ShowSuggestions();
        Changed();
        if (_bindings.Count > 0) _status.Text = "Záznamová cesta změněna. Zkontrolujte relativní selektory a spusťte nový náhled.";
    }

    private bool InsideRecord(PathStatistics node) => _recordPath.Length > 0 &&
        (node.Path.Canonical == _recordPath || node.Path.Canonical.StartsWith(_recordPath + "/", StringComparison.Ordinal));

    private string RelativeSelector(PathStatistics node, Dictionary<string, string> namespaces)
    {
        if (!InsideRecord(node)) throw new InvalidDataException("MappingPathsAbsent");
        var pieces = new Stack<string>();
        for (string position = node.Path.Canonical; position != _recordPath;)
        {
            var step = _paths[position].Path;
            string prefix = "";
            if (step.NamespaceUri.Length > 0)
            {
                var alias = namespaces.FirstOrDefault(kv => kv.Value == step.NamespaceUri).Key;
                if (alias == null)
                {
                    if (namespaces.Count >= MappingRules.MaxNamespaces) throw new XmlProcessingException("NamespaceBinding");
                    if (step.NamespaceUri == "http://www.w3.org/XML/1998/namespace") alias = "xml";
                    else
                    {
                        int n = 1;
                        do { alias = $"ns{n++}"; } while (namespaces.ContainsKey(alias));
                    }
                    namespaces.Add(alias, step.NamespaceUri);
                }
                prefix = alias + ":";
            }
            pieces.Push((step.Kind == NodeKind.Attribute ? "@" : "") + prefix + step.LocalName);
            position = MappingRules.ParentPath(step);
        }
        return pieces.Count > 0 ? string.Join('/', pieces) : ".";
    }

    private Target? SelectedTarget() => _targets.SelectedItems.FirstOrDefault();

    private void AttachDrop(Control control)
    {
        control.AllowDrop = !_readOnly;
        control.DragEnter += Hover;
        control.DragOver += Hover;
        control.DragLeave += (_, _) => DropFeedback(-1, "");
        control.DragDrop += (_, e) =>
        {
            var (source, target, blank, _) = DropTarget(control, e);
            DropFeedback(-1, "");
            if (source == null) return;
            if (target != null) Assign(source, target, false);
            else if (blank) Start(ct => NewDroppedField(source, ct), mutation: true);
        };

        void Hover(object? sender, DragEventArgs e)
        {
            var (source, target, blank, row) = DropTarget(control, e);
            e.Effect = source != null && (target != null || blank) ? DragDropEffects.Copy : DragDropEffects.None;
            DropFeedback(e.Effect == DragDropEffects.Copy ? row : -1,
                target != null ? IsParameterTarget(target) ? "Přidat pojmenovaný parametr" :
                    target.Binding == null ? $"Přiřadit k poli „{target.Name}“" : $"Upravit vazbu pole „{target.Name}“" :
                    blank ? "Vytvořit nové pole po potvrzení" : "Zde nelze vytvořit vazbu.");
        }
    }

    private (PathStatistics? Source, Target? Target, bool Blank, int Row) DropTarget(Control control, DragEventArgs e)
    {
        if (!CanEdit || e.Data?.GetData(typeof(PathStatistics)) is not PathStatistics source ||
            !_paths.TryGetValue(source.Path.Canonical, out var current) || !InsideRecord(current))
            return (null, null, false, -1);
        source = current;
        var point = control.PointToClient(new Point(e.X, e.Y));
        if (control == _dropHint) return (source, null, _schema.Groups.Length > 0 && _bindings.Count < MappingRules.MaxFields, -1);
        var hit = _targets.HitTest(point.X, point.Y);
        if (_targets.TryItemAt(hit.RowIndex, out var target) && hit.Type == DataGridViewHitTestType.Cell &&
            (target.Field?.Archived == false || target.Binding != null) && (target.Binding != null || _bindings.Count < MappingRules.MaxFields))
            return (source, target, false, hit.RowIndex);
        return (source, null, hit.Type == DataGridViewHitTestType.None && point.Y > _targets.ColumnHeadersHeight &&
            _schema.Groups.Length > 0 && _bindings.Count < MappingRules.MaxFields, -1);
    }

    private void DropFeedback(int row, string text)
    {
        if (_dragRow >= 0 && _dragRow < _targets.RowCount) _targets.InvalidateRow(_dragRow);
        _dragRow = row;
        if (row >= 0) _targets.InvalidateRow(row);
        _dropHint.Text = text.Length > 0 ? text : "Přetáhněte uzel na pole. Volná plocha vytvoří nové pole po potvrzení.";
        _dropHint.ForeColor = text.Length == 0 ? ControlTokens.For(_dark).Muted : ModuleIdentity.For(XmlFeedExplorerModule.Id).AccentFor(_dark);
    }

    private void Assign(PathStatistics source, Target target, bool configure)
    {
        if (!CanEdit || !InsideRecord(source)) return;
        if (target.Binding == null && _bindings.Count >= MappingRules.MaxFields)
        {
            _status.Text = $"Profil má maximálně {MappingRules.MaxFields} vazeb.";
            return;
        }
        if (IsParameterTarget(target))
        {
            EditParameters(target,source);
            return;
        }
        if (target.Binding != null && !configure && !Confirm(this,
            $"Nahradit selektor pole „{target.Name}“? Jeho transformace a nastavení hodnot zůstanou.",
            "Nahradit existující vazbu")) return;
        try
        {
            var bindings = new Dictionary<string, string>(_namespaces, StringComparer.Ordinal);
            var selector = RelativeSelector(source, bindings);
            var field = (target.Binding ?? DefaultBinding(target.Field!, selector)) with { Selector = selector };
            if (configure)
            {
                var edited = ChooseBinding(field, target.Field, bindings, source, false);
                if (edited == null) return;
                field = edited;
            }
            SetBinding(field, bindings);
        }
        catch (Exception error) { _status.Text = Error(error); }
    }

    private async Task NewDroppedField(PathStatistics source, CancellationToken token)
    {
        var group = _schema.Groups.FirstOrDefault(g => g.Id == (_targetGroup.SelectedItem as Option<Guid?>)?.Value)
            ?? _schema.Groups.FirstOrDefault();
        if (group == null || _bindings.Count >= MappingRules.MaxFields) return;
        var name = source.Path.LocalName;
        var key = new string(name.ToLowerInvariant().Select(ch => char.IsAsciiLetterOrDigit(ch) || ch is '_' or '-' ? ch : '_').Take(64).ToArray());
        var candidate = new SemanticField(Guid.NewGuid(), group.Id, key, name, "", "custom",
            Interpretation.Text, "", false, source.Maximum > 1, [name], 0);
        var namespaces = new Dictionary<string, string>(_namespaces);
        var selector = RelativeSelector(source, namespaces);
        var field = MappingSection.ChooseField(this, _schema, group, null, _dark, candidate);
        if (field == null) return;
        var binding = DefaultBinding(field, selector);
        _ = MappingRules.FieldPaths(new(_recordPath, namespaces, [binding]));
        var schema = await Run("vytvoření sémantického pole", (scheduler, _) =>
        {
            scheduler.Catalog.SaveSemanticField(field);
            return Task.FromResult(scheduler.Catalog.ReadSemanticSchema());
        }, token);
        token.ThrowIfCancellationRequested();
        _schema = schema;
        ReloadTargetGroups();
        SetBinding(binding, namespaces);
        _targets.SelectId(field.Id);
    }

    private void ApplySuggestion(bool configure)
    {
        if (_suggestions.SelectedItems.FirstOrDefault() is not { } suggestion) return;
        _bindings.TryGetValue(suggestion.Field.Id, out var binding);
        Assign(suggestion.Source, new(suggestion.Field.Id, "", suggestion.Field.Name, suggestion.Field, binding, ""), configure);
    }

    private void ShowSuggestions()
    {
        if (_structure == null || !_paths.ContainsKey(_recordPath))
        {
            _suggestionStatus.Text = "Pro návrhy vazeb vyberte záznamovou cestu v analyzovaném snapshotu.";
            _suggestions.SetRows([]);
            _shownSuggestions = [];
            UpdateConfidentAction();
            return;
        }
        var fields = _schema.Fields.Where(f => !f.Archived && f.Key!="parameters" && !_bindings.ContainsKey(f.Id)).ToArray();
        var byId = fields.ToDictionary(f => f.Id.ToString("N"));
        var categories = fields.Select(f => new SemanticCategory(f.Id.ToString("N"), f.Name, f.Aliases.Append(f.Key).ToArray()));
        var suggestions = SchemaDiff.Suggest(_paths.Values.Where(InsideRecord), categories)
            .Select(p =>
            {
                var field = byId[p.Category];
                var source = _paths[p.Path];
                var compatible = field.Type switch
                {
                    Interpretation.Number => source.EstimatedType is "integer" or "decimal",
                    Interpretation.Boolean => source.EstimatedType == "boolean",
                    _ => true
                };
                bool multiple = source.Maximum > 1;
                double score = Math.Clamp(p.Confidence + (compatible ? .08 : -.16) + (multiple == field.Multiple ? .06 : -.13)
                    + (source.Nonempty > 0 ? .02 : -.08), .05, .99);
                var bytes = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(p.Category + p.Path));
                try
                {
                    string selector = RelativeSelector(source, new(_namespaces));
                    return new Suggestion(new Guid(bytes.AsSpan(0, 16)), field, source, selector, score,
                        $"Alias · {SourceType(source.EstimatedType)} · {source.Minimum}–{source.Maximum}");
                }
                catch (XmlProcessingException) { return null; }
            }).OfType<Suggestion>()
            .Where(s => !_rejected.Contains(s.Id)).GroupBy(s => s.Field.Id)
            .SelectMany(g => g.OrderByDescending(s => s.Score).Take(5)).OrderByDescending(s => s.Score).Take(240).ToArray();
        _suggestionStatus.Text = suggestions.Length == 0 ? "Pro zbývající pole nejsou dostupné návrhy vazeb." : "";
        _suggestions.SetRows(suggestions);
        _shownSuggestions = suggestions;
        UpdateConfidentAction();
    }

    // Jistý návrh: vysoké skóre a žádná podobně silná alternativa pro stejné pole.
    private const double ConfidentScore = .85, ConfidentMargin = .1;
    private readonly FluentButton _acceptConfident = MappingButton("Přijmout jisté návrhy", "MappingAcceptConfident", 168);
    private Suggestion[] _shownSuggestions = [];

    private Suggestion[] ConfidentSuggestions() => _shownSuggestions.GroupBy(s => s.Field.Id)
        .Select(g => g.OrderByDescending(s => s.Score).ToArray())
        .Where(g => g[0].Score >= ConfidentScore && (g.Length == 1 || g[0].Score - g[1].Score >= ConfidentMargin))
        .Select(g => g[0]).Take(Math.Max(0, MappingRules.MaxFields - _bindings.Count)).ToArray();

    private void UpdateConfidentAction()
    {
        int count = ConfidentSuggestions().Length;
        _acceptConfident.Text = count == 0 ? "Přijmout jisté návrhy" : $"Přijmout jisté návrhy ({count})";
        _acceptConfident.AccessibleName = _acceptConfident.Text;
        _acceptConfident.Enabled = CanEdit && count > 0;
    }

    /// <summary>Přijme najednou všechny jisté návrhy. Nejisté zůstanou v seznamu k ručnímu posouzení.</summary>
    private void AcceptConfident()
    {
        if (!CanEdit) return;
        var picks = ConfidentSuggestions();
        if (picks.Length == 0) return;
        var namespaces = new Dictionary<string, string>(_namespaces, StringComparer.Ordinal);
        var accepted = new List<MappingField>();
        try
        {
            foreach (var suggestion in picks)
            {
                var binding = DefaultBinding(suggestion.Field, RelativeSelector(suggestion.Source, namespaces));
                _ = MappingRules.FieldPaths(new(_recordPath, namespaces, [binding]));
                accepted.Add(binding);
            }
        }
        catch (Exception error) when (InvalidSyntax(error)) { _status.Text = Error(error); return; }
        foreach (var binding in accepted) _bindings[binding.FieldId] = binding;
        _namespaces.Clear();
        foreach (var (alias, uri) in namespaces) _namespaces.Add(alias, uri);
        ShowRecord();
        ShowSuggestions();
        Changed();
        _status.Text = $"Přijato {accepted.Count} návrhů: {string.Join(", ", picks.Select(p => p.Field.Name))}. Ověřte je náhledem.";
    }

    private static string SourceType(string? type) => type switch
    {
        "integer" => "celé číslo", "decimal" => "desetinné číslo", "boolean" => "pravda / nepravda",
        "text" => "text", "mixed" => "smíšený", "container" => "kontejner", _ => "neurčen"
    };
}
