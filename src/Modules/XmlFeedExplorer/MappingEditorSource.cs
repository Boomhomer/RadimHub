using RadimHub.Controls;
using RadimHub.VisualIdentity;
using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;
using static RadimHub.Modules.XmlFeedExplorer.MappingPresentation;

namespace RadimHub.Modules.XmlFeedExplorer;

internal sealed partial class MappingEditor
{
    private readonly TreeView _tree = new()
    {
        Name = "MappingSourceTree", AccessibleName = "Struktura XML, elementy a atributy",
        Dock = DockStyle.Fill, HideSelection = false, ShowNodeToolTips = true
    };
    private readonly FluentTextBox _search = ExplorerUi.TextBox("MappingSourceSearch", maxLength: 150);
    private readonly Label _sourceHint = ExplorerUi.Label("");
    private readonly Label _dropHint = ExplorerUi.Label("Přetáhněte uzel na pole. Volná plocha vytvoří nové pole po potvrzení.");
    private readonly Dictionary<string, PathStatistics[]> _children = new(StringComparer.Ordinal);
    private ExplorerGrid<Suggestion> _suggestions = null!;
    private bool _fillingRecords;
    private int _dragRow = -1;
    private const int TreePage = 160;

    private sealed record Suggestion(Guid Id, SemanticField Field, PathStatistics Source, string Selector, double Score, string Reason);
    private sealed record MoreNodes(string Parent, int Offset);

    private bool CanEdit => !_readOnly && !_mutation && !_stopping;

    private Control SourceView()
    {
        var sourceTabs = MappingTabs("MappingSourceTabs", "Zdroj a návrhy mapování");
        _search.PlaceholderText = "Hledat cestu nebo jméno uzlu";
        _search.Dock = DockStyle.Fill;
        _sourceHint.Visible = false;
        _search.TextChanged += (_, _) => FillTree();
        _tree.BeforeExpand += (_, e) =>
        {
            if (e.Node is { Tag: PathStatistics path } node && node.Nodes.Count == 1 && node.Nodes[0].Tag == null)
            {
                node.Nodes.Clear();
                AddChildren(node.Nodes, path.Path.Canonical, 0);
            }
        };
        _tree.NodeMouseDoubleClick += (_, e) =>
        {
            if (e.Node?.Tag is MoreNodes more)
            {
                var collection = e.Node.Parent?.Nodes ?? _tree.Nodes;
                e.Node.Remove();
                AddChildren(collection, more.Parent, more.Offset);
            }
        };
        _tree.AfterSelect += (_, e) =>
        {
            if (e.Node?.Tag is PathStatistics node)
            {
                _sourceHint.Visible = true;
                _sourceHint.Text = $"{DisplayPath(node.Path.Canonical)} · {node.Occurrences:N0}× · {SourceType(node.EstimatedType)}";
            }
        };
        _tree.ItemDrag += (_, e) =>
        {
            if (CanEdit && e.Item is TreeNode { Tag: PathStatistics node } && InsideRecord(node))
                _tree.DoDragDrop(node, DragDropEffects.Copy);
        };
        var treeActions = ExplorerUi.Actions();
        Action(treeActions, "Použít jako záznam", "MappingUseTreeRecord", 145, () =>
        {
            if (_tree.SelectedNode?.Tag is PathStatistics { Path.Kind: NodeKind.Element } node) ChooseRecord(node.Path.Canonical);
        });
        Action(treeActions, "Přiřadit uzel", "MappingAssignNode", 115, () =>
        {
            if (_tree.SelectedNode?.Tag is PathStatistics node && SelectedTarget() is { } target)
                Assign(node, target, false);
        });
        sourceTabs.TabPages.Add(ExplorerUi.Tab("Strom XML", ExplorerUi.Rows((_search, false), (treeActions, false), (_tree, true), (_sourceHint, false))));

        _suggestions = new("MappingSuggestions", "Návrhy mapování a alternativy", s => s.Id,
        [
            new("Pole", 118, s => s.Field.Name), new("Zdrojový selektor", 168, s => s.Selector),
            new("Skóre", 63, s => s.Score.ToString("P0"), s => s.Score),
            new("Podklad", 150, s => s.Reason)
        ]);
        _suggestions.MultiSelect = false;
        var suggestionActions = ExplorerUi.Actions();
        Action(suggestionActions, "Přijmout", "MappingAcceptSuggestion", 81, () => ApplySuggestion(false));
        Action(suggestionActions, "Upravit", "MappingEditSuggestion", 71, () => ApplySuggestion(true));
        Action(suggestionActions, "Skrýt návrh", "MappingRejectSuggestion", 93, () =>
        {
            if (_suggestions.SelectedItems.FirstOrDefault() is { } s) { _rejected.Add(s.Id); ShowSuggestions(); }
        });
        sourceTabs.TabPages.Add(ExplorerUi.Tab("Návrhy vazeb", ExplorerUi.Rows((suggestionActions, false), (_suggestions, true))));

        var apply = MappingButton("Použít cestu", "MappingUseManual", 108);
        apply.Click += (_, _) => UseManualPath();
        var namespaces = MappingButton("Jmenné prostory", "MappingNamespaces", 124);
        namespaces.Click += (_, _) => EditNamespaces();
        var pathRow = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Dock = DockStyle.Fill, Margin = Padding.Empty };
        pathRow.ColumnStyles.Add(new(SizeType.Percent, 100));
        pathRow.ColumnStyles.Add(new(SizeType.AutoSize));
        pathRow.Controls.Add(_manualPath, 0, 0);
        pathRow.Controls.Add(apply, 1, 0);
        var recordRow = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Dock = DockStyle.Fill, Margin = Padding.Empty };
        recordRow.ColumnStyles.Add(new(SizeType.Percent, 100));
        recordRow.ColumnStyles.Add(new(SizeType.AutoSize));
        recordRow.Controls.Add(_recordInfo, 0, 0);
        recordRow.Controls.Add(namespaces, 1, 0);
        _manualPath.Dock = DockStyle.Fill;
        _manualPath.PlaceholderText = "Kanonická cesta nebo /prefix:kořen/prefix:záznam";
        _manualPath.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Enter) return;
            e.SuppressKeyPress = true;
            UseManualPath();
        };
        _recordOptions.SelectedIndexChanged += (_, _) =>
        {
            if (!_fillingRecords && _recordOptions.SelectedItem is Option<RecordProposal> option) ChooseRecord(option.Value.Path);
        };
        return ExplorerUi.Rows((ExplorerUi.Label("Záznamová cesta"), false), (_recordOptions, false), (pathRow, false),
            (recordRow, false), (sourceTabs, true));
    }

    private Control TargetView()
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
        return ExplorerUi.Rows((_targetGroup, false), (actions, false), (_targets, true), (_dropHint, false));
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
        _children.Clear();
        foreach (var group in _paths.Values.GroupBy(p => MappingRules.ParentPath(p.Path)))
            _children.Add(group.Key, group.OrderBy(p => p.Path.Kind).ThenBy(p => p.Path.LocalName, StringComparer.CurrentCultureIgnoreCase).ToArray());
        _rejected.Clear();
        _fillingRecords = true;
        _recordOptions.Items.Clear();
        if (_structure != null)
        {
            var options = MappingRules.Propose(_structure.Paths).Take(70).Select(r =>
                new Option<RecordProposal>(r, $"{DisplayPath(r.Path)} · {_paths[r.Path].Occurrences:N0}× · {r.Confidence:P0}")).ToArray();
            _recordOptions.Items.AddRange(options);
            _recordOptions.SelectedIndex = Array.FindIndex(options, r => r.Value.Path == _recordPath);
        }
        _fillingRecords = false;
        FillTree();
        ShowRecord();
        ShowSuggestions();
    }

    private void FillTree()
    {
        _sourceHint.Visible = false;
        _tree.BeginUpdate();
        _tree.Nodes.Clear();
        try
        {
            var query = _search.Text.Trim();
            if (query.Length == 0)
            {
                AddChildren(_tree.Nodes, "", 0);
                return;
            }
            var hits = _paths.Values.Where(p => p.Path.LocalName.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                p.Path.Canonical.Contains(query, StringComparison.OrdinalIgnoreCase)).Take(TreePage + 1).ToArray();
            foreach (var path in hits.Take(TreePage))
                _tree.Nodes.Add(new TreeNode(DisplayPath(path.Path.Canonical)) { Tag = path, ToolTipText = path.Path.Canonical });
            if (hits.Length > TreePage) _tree.Nodes.Add("Zpřesněte hledání pro další cesty.");
        }
        finally { _tree.EndUpdate(); }
    }

    private void AddChildren(TreeNodeCollection nodes, string parent, int offset)
    {
        if (!_children.TryGetValue(parent, out var children)) return;
        foreach (var child in children.Skip(offset).Take(TreePage))
        {
            var node = new TreeNode(ViewerPresentation.ExpandedName(child.Path)) { Tag = child, ToolTipText = DisplayPath(child.Path.Canonical) };
            if (_children.ContainsKey(child.Path.Canonical)) node.Nodes.Add("Načíst…");
            nodes.Add(node);
        }
        if (offset + TreePage < children.Length)
            nodes.Add(new TreeNode("Další uzly… (dvojklik)") { Tag = new MoreNodes(parent, offset + TreePage) });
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

    private static string PrettyCanonical(string path)
    {
        var pieces = new List<string>();
        int offset = 0;
        while (offset < path.Length)
        {
            int kindEnd = path.IndexOf(':', offset);
            if (kindEnd < 0 || !ReadLength(kindEnd + 1, out int uriStart, out int uriLength) ||
                !ReadLength(uriStart + uriLength, out int nameStart, out int nameLength)) return path;
            string prefix = path.AsSpan(offset, kindEnd - offset).SequenceEqual("/Attribute") ? "@" : "";
            pieces.Add(prefix + path.Substring(nameStart, nameLength));
            offset = nameStart + nameLength;
        }
        return "/" + string.Join('/', pieces);

        bool ReadLength(int start, out int data, out int length)
        {
            int colon = path.IndexOf(':', start);
            data = colon + 1;
            length = 0;
            return colon >= start && int.TryParse(path.AsSpan(start, colon - start), out length) &&
                length >= 0 && length <= path.Length - data;
        }
    }

    private void ShowRecord()
    {
        _recordInfo.Text = _paths.TryGetValue(_recordPath, out var row)
            ? $"{DisplayPath(_recordPath)} · {row.Occurrences:N0} záznamů"
            : _recordPath.Length > 0 ? "Zvolená cesta v této struktuře není doložena." : "Zvolte element opakujícího se záznamu.";
        _recordInfo.Tag = _recordPath;
        if (!_manualPath.Focused && _paths.ContainsKey(_recordPath)) _manualPath.Text = DisplayPath(_recordPath);
    }

    private void UseManualPath()
    {
        if (!CanEdit) return;
        string path = _manualPath.Text.Trim();
        if (!path.StartsWith("/Element:", StringComparison.Ordinal))
        {
            var matching = _paths.Values.Where(p => p.Path.Kind == NodeKind.Element &&
                DisplayPath(p.Path.Canonical) == path).Take(2).ToArray();
            if (matching.Length != 1)
            {
                _manualPath.InvalidInput = true;
                _status.Text = "Zadejte jednoznačnou cestu podle struktury nebo kanonickou cestu /Element:…";
                return;
            }
            path = matching[0].Path.Canonical;
        }
        ChooseRecord(path);
    }

    private void ChooseRecord(string path)
    {
        if (!CanEdit) return;
        bool valid = _structure == null ? path.StartsWith("/Element:", StringComparison.Ordinal) :
            _paths.TryGetValue(path, out var row) && row.Path.Kind == NodeKind.Element;
        _manualPath.InvalidInput = !valid;
        if (!valid) { _status.Text = "Záznamová cesta musí ukazovat na element vybraného snapshotu."; return; }
        if (_recordPath == path) return;
        _recordPath = path;
        _manualPath.Text = path;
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
                target != null ? target.Binding == null ? $"Přiřadit k poli „{target.Name}“" : $"Upravit vazbu pole „{target.Name}“" :
                    blank ? "Vytvořit nové pole po potvrzení" : "Zde nelze vytvořit vazbu.");
        }
    }

    private (PathStatistics? Source, Target? Target, bool Blank, int Row) DropTarget(Control control, DragEventArgs e)
    {
        if (!CanEdit || e.Data?.GetData(typeof(PathStatistics)) is not PathStatistics source ||
            !_paths.TryGetValue(source.Path.Canonical, out var current) || !ReferenceEquals(current, source) || !InsideRecord(source))
            return (null, null, false, -1);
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
            _suggestions.SetRows([]);
            return;
        }
        var fields = _schema.Fields.Where(f => !f.Archived && !_bindings.ContainsKey(f.Id)).ToArray();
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
        _suggestions.SetRows(suggestions);
    }

    private static string SourceType(string? type) => type switch
    {
        "integer" => "celé číslo", "decimal" => "desetinné číslo", "boolean" => "pravda / nepravda",
        "text" => "text", "mixed" => "smíšený", "container" => "kontejner", _ => "neurčen"
    };
}
