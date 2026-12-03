using System.Globalization;
using RadimHub.Controls;
using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;
using static RadimHub.Modules.XmlFeedExplorer.MappingPresentation;

namespace RadimHub.Modules.XmlFeedExplorer;

internal sealed partial class MappingEditor
{
    private static MappingField DefaultBinding(SemanticField field, string selector) =>
        new(field.Id, field.Name, selector, field.Category, field.Required, Policy: field.Multiple ? Multiplicity.All : Multiplicity.First, Type: field.Type)
        { Overflow = field.Required ? OverflowPolicy.Stop : OverflowPolicy.Omit };

    private bool CanRecommendOverflow(MappingField field) =>
        field.Overflow == null && !field.Required && !_keys.Contains(field.FieldId);

    private bool HasImplicitOverflowDefaults() => CanEdit && _bindings.Values.Any(field =>
        field.Parameters is { } parameters ? parameters.Any(p => CanRecommendOverflow(p.Binding)) : CanRecommendOverflow(field));

    private void ApplyOverflowDefaults()
    {
        if (!HasImplicitOverflowDefaults()) return;
        foreach (var (id, field) in _bindings.ToArray())
        {
            if (field.Parameters is { } parameters)
                _bindings[id] = field with { Parameters = parameters.Select(p => p with { Binding = Recommend(p.Binding) }).ToArray() };
            else _bindings[id] = Recommend(field);
        }
        Changed();

        MappingField Recommend(MappingField field) => CanRecommendOverflow(field) ? field with { Overflow = OverflowPolicy.Omit } : field;
    }

    private string FieldName(Guid id) => _schema.Fields.FirstOrDefault(f => f.Id == id)?.Name ??
        _bindings.GetValueOrDefault(id)?.Name ?? _baseline?.Plan.Fields.FirstOrDefault(f => f.FieldId == id)?.Name ?? ShortId(id);

    private void UpdateTargets()
    {
        Guid? groupFilter = (_targetGroup.SelectedItem as Option<Guid?>)?.Value;
        var all = _schema.Fields.ToDictionary(f => f.Id);
        var groups = _schema.Groups.ToDictionary(g => g.Id, g => (g.Name, g.Order));
        var rows = _schema.Fields.Where(f => (!f.Archived || _bindings.ContainsKey(f.Id)) && (groupFilter == null || f.Group == groupFilter))
            .OrderBy(f => groups[f.Group].Order).ThenBy(f => f.Order)
            .Select(f =>
            {
                var bound = _bindings.GetValueOrDefault(f.Id);
                return new Target(f.Id, groups[f.Group].Name, f.Name, f, bound, BindingStatus(f, bound));
            });
        if (groupFilter == null)
            rows = rows.Concat(_bindings.Values.Where(f => !all.ContainsKey(f.FieldId))
                .Select(b => new Target(b.FieldId, "Historické vazby", b.Name, null, b, BindingStatus(null, b))));
        _targets.SetRows(rows.ToArray());
    }

    private string BindingStatus(SemanticField? field, MappingField? binding)
    {
        if (binding == null) return field?.Required == true ? "Povinné · chybí" : "Bez vazby";
        if (!MatchesMeaning(field, binding)) return "Nesoulad definice";
        if (_recordPath.Length == 0) return "Chybí záznam";
        try
        {
            var dependencies = MappingRules.Dependencies(new(_recordPath, _namespaces, [binding]))[binding.FieldId];
            if (_structure == null) return "Syntaxe platná";
            if (dependencies.Any(p => !_paths.ContainsKey(p)))
                return MappingRules.RequiresObservedPaths(binding, _keys) ? MissingRequiredPath : AbsentOptionalPath;
            if (binding.Parameters != null) return field?.Archived == true ? "Archivovaná kolekce" : "Namapováno";
            var observed = _paths[dependencies[0]];
            if (MappingRules.HasObservedCardinalityConflict(_recordPath, binding, observed)) return "Konflikt počtu";
            if (binding.Normalization==null && observed.Nonempty > 0 && (binding.Type switch
            {
                Interpretation.Number => observed.EstimatedType is not ("integer" or "decimal"),
                Interpretation.Boolean => observed.EstimatedType != "boolean",
                _ => false
            })) return "Kontrola typu";
            return field?.Archived == true ? "Archivované pole" : "Namapováno";
        }
        catch (Exception error) when (InvalidSyntax(error)) { return "Neplatný selektor"; }
    }

    internal const string MissingRequiredPath = "Chybí ve snapshotu";
    internal const string AbsentOptionalPath = "Není ve snapshotu";

    /// <summary>Vysvětlení stavu vazby v bublině nápovědy.</summary>
    private static string? StatusHint(string status) => status switch
    {
        MissingRequiredPath => "Povinné nebo klíčové pole se ve vybraném snapshotu nevyskytuje. Upravte selektor nebo vyberte jiný snapshot.",
        AbsentOptionalPath => "Volitelné pole se ve vybraném snapshotu nevyskytuje. Mapování lze ověřit a uložit; " +
            "hodnota se zaindexuje u produktů, které ji ve feedu uvádějí.",
        _ => null
    };

    private static bool InvalidSyntax(Exception error) =>
        error is XmlProcessingException or System.Xml.XmlException or ArgumentException;

    private static bool MatchesMeaning(SemanticField? field, MappingField binding) =>
        field == null || field.Accepts(binding);

    private List<string> ValidationErrors()
    {
        if (_bindings.Count == 0) return [];
        var errors = new List<string>();
        if (_recordPath.Length == 0) errors.Add("chybí záznamová cesta");
        else
        {
            try
            {
                var plan = Plan();
                var dependencies = MappingRules.Dependencies(plan);
                // Volitelná pole se ve vybraném snapshotu vyskytovat nemusí, ověření neblokují.
                if (_structure != null && !_paths.ContainsKey(_recordPath)) errors.Add("záznamová cesta chybí ve snapshotu");
                else if (_structure != null && plan.Fields.Any(f => MappingRules.RequiresObservedPaths(f, _keys) &&
                    dependencies[f.FieldId].Any(p => !_paths.ContainsKey(p)))) errors.Add("povinné pole chybí ve snapshotu");
                var selectors = MappingRules.FieldPaths(plan);
                var parameters = MappingRules.ParameterPaths(plan);
                if (_structure != null && MappingRules.ValueBindings(plan).Any(b => _paths.TryGetValue(
                    parameters.TryGetValue(b.FieldId,out var path)?path:selectors[b.FieldId], out var p) &&
                    MappingRules.HasObservedCardinalityConflict(_recordPath, b, p))) errors.Add("konflikt násobnosti");
            }
            catch (Exception error) when (InvalidSyntax(error)) { errors.Add("neplatný selektor nebo konfigurace"); }
        }
        if (!_readOnly && _schema.Fields.Any(f => !f.Archived && f.Required && !_bindings.ContainsKey(f.Id))) errors.Add("chybí povinná pole");
        if (_schema.Fields.Any(f => _bindings.TryGetValue(f.Id, out var b) && !MatchesMeaning(f, b))) errors.Add("nesoulad definic");
        if (_keys.Any(k => !_bindings.TryGetValue(k, out var b) || b.Parameters!=null ||
            (b.Policy == Multiplicity.All && b.Maximum != 1))) errors.Add("neplatný klíč");
        return errors;
    }

    private void SetBinding(MappingField field, Dictionary<string, string> namespaces)
    {
        _ = MappingRules.FieldPaths(new(_recordPath, namespaces, [field]));
        _bindings[field.FieldId] = field;
        _namespaces.Clear();
        foreach (var (alias, uri) in namespaces) _namespaces.Add(alias, uri);
        ShowRecord();
        ShowSuggestions();
        Changed();
        _targets.SelectId(field.FieldId);
    }

    private void EditSelectedBinding(bool openReadOnly)
    {
        if ((!CanEdit && !(_readOnly && openReadOnly)) || SelectedTarget() is not { } target || _recordPath.Length == 0) return;
        if (target.Binding == null && (_readOnly || _bindings.Count >= MappingRules.MaxFields)) return;
        if (IsParameterTarget(target) && (target.Binding==null || target.Binding.Parameters!=null))
        {
            EditParameters(target);
            return;
        }
        var binding = target.Binding ?? DefaultBinding(target.Field!, "");
        var namespaces = new Dictionary<string, string>(_namespaces);
        PathStatistics? observed = null;
        if (binding.Selector.Length > 0)
        {
            try
            {
                var path = MappingRules.FieldPaths(new(_recordPath, namespaces, [binding]))[binding.FieldId];
                observed = _paths.GetValueOrDefault(path);
            }
            catch (Exception ex) when (InvalidSyntax(ex)) { }
        }
        var edited = ChooseBinding(binding, target.Field, namespaces, observed, _readOnly);
        if (edited != null && CanEdit) SetBinding(edited, namespaces);
    }

    private void RemoveBinding()
    {
        if (!CanEdit || SelectedTarget()?.Binding is not { } binding) return;
        if (!Confirm(this, $"Odebrat vazbu pole „{FieldName(binding.FieldId)}“ z konceptu?", "Odebrat vazbu")) return;
        _bindings.Remove(binding.FieldId);
        _keys = _keys.Where(k => k != binding.FieldId).ToArray();
        ShowSuggestions();
        Changed();
    }

    private MappingField? ChooseBinding(MappingField binding, SemanticField? field, Dictionary<string, string> namespaces,
        PathStatistics? observed, bool readOnly, ParameterBindingSettings? parameter=null, Control? parent=null)
    {
        parent ??= this;
        using var dialog = ExplorerUi.Dialog(parent, "Mapovací vazba · " + (field?.Name ?? binding.Name), new(790, parameter == null ? 704 : 672));
        dialog.Name = "MappingBindingDialog";
        var selector = ExplorerUi.TextBox("BindingSelector", binding.Selector, 512);
        var type = Options("BindingType", "Výsledný typ", Enum.GetValues<Interpretation>(), binding.Type, Type);
        type.Enabled = field == null;
        var extraction = Options("BindingExtraction", "Extrakce", Enum.GetValues<TextMode>(), binding.Text,
            t => t == TextMode.Direct ? "Přímý text uzlu" : "Text včetně potomků");
        var culture = ExplorerUi.TextBox("BindingCulture", binding.Culture, 85);
        culture.PlaceholderText = "Invariantní, nebo např. cs-CZ";
        var required = Check("BindingRequired", "Vyžadovat alespoň jednu hodnotu", binding.Required);
        required.Enabled = field?.Required != true;
        var min = Numeric("BindingMinimum", binding.Minimum, 0, binding.CountLimit);
        var max = Numeric("BindingMaximum", binding.Maximum, 0, binding.CountLimit);
        var valueLimit = parameter == null
            ? Numeric("BindingValueLimit", binding.ValueLimit, 1, MappingRules.MaximumValueCharacters)
            : null;
        var policy = Options("BindingMultiplicity", "Výběr hodnot", Enum.GetValues<Multiplicity>(), binding.Policy, MultiplicityName);
        var separator = ExplorerUi.TextBox("BindingSeparator", binding.Separator, 64);
        separator.Enabled = binding.Policy == Multiplicity.Join;
        policy.SelectedIndexChanged += (_, _) => separator.Enabled = Value<Multiplicity>(policy) == Multiplicity.Join;
        var details = ExplorerUi.FormFields();
        var status = ExplorerUi.Label("Selektory podporují relativní XML cesty, atributy, podmínku na přímé dítě a [last()].");
        FluentTextBox? parameterName=null, parameterUnit=null, parameterKey=null;
        FluentCheckBox? skipEmpty=null;
        UnitNormalization? parameterNormalization=binding.Normalization;
        if(parameter!=null)
        {
            var configuration=parameter.Parameter;
            parameterName=ExplorerUi.TextBox("ParameterName",binding.Name,ProductParameterLimits.NameCharacters);
            parameterUnit=ExplorerUi.TextBox("ParameterUnit",configuration.Unit,ProductParameterLimits.UnitCharacters);
            parameterKey=ExplorerUi.TextBox("ParameterComparisonKey",configuration.ComparisonKey,64);
            parameterKey.PlaceholderText="Volitelné, pouze pro ověřený společný význam";
            skipEmpty=Check("ParameterSkipEmpty","Vynechat prázdné výsledky",configuration.SkipEmpty);
            required.Enabled=false;
            ExplorerUi.Field(details,"Název parametru",parameterName);
            ExplorerUi.Field(details,"Jednotka hodnoty",parameterUnit);
            ExplorerUi.Field(details,"Identita pro porovnání",parameterKey);
            ExplorerUi.Field(details,"Prázdné hodnoty",skipEmpty);
            var unitLabel=ExplorerUi.Label("");
            var unitActions=ExplorerUi.Actions();
            var edit=MappingButton("Normalizace…","MappingParameterNormalize",113);
            unitActions.Controls.AddRange([edit,unitLabel]);
            UnitTarget? TargetUnit()
            {
                var symbol=parameterUnit.Text.Trim();
                return Value<Interpretation>(type)==Interpretation.Number && PhysicalUnits.Resolve(symbol) is { } unit &&
                    unit.Symbol==symbol ? new(unit.Quantity,unit.Id) : null;
            }
            void ShowStatus()
            {
                var target=TargetUnit();
                edit.Enabled=target!=null;
                unitLabel.Text=parameterNormalization?.Target==target && parameterNormalization!=null ? "Nastavená" :
                    parameterUnit.Text.Trim().Length==0 ? "" : target==null ? "Jednotka bez normalizace" : "Vypnutá";
            }
            edit.Click+=(_,_) =>
            {
                if(TargetUnit() is not { } target) return;
                parameterNormalization=EditParameterUnits(dialog,target,
                    parameterNormalization?.Target==target?parameterNormalization:null,namespaces,readOnly);
                ShowStatus();
            };
            parameterUnit.TextChanged+=(_,_)=>ShowStatus();
            type.SelectedIndexChanged+=(_,_)=>ShowStatus();
            ExplorerUi.Field(details,"Převod jednotky",unitActions);
            ShowStatus();
        }
        ExplorerUi.Field(details, "Cílové pole", ExplorerUi.Label((field?.Name ?? binding.Name) +
            (field?.Unit is { Length: > 0 } unit ? $" · cílová jednotka {unit}" : "")));
        ExplorerUi.Field(details, "Relativní selektor", selector);
        var sourceType = ExplorerUi.Label(observed == null ? "Není doložený" : SourceType(observed.EstimatedType));
        selector.TextChanged += (_, _) =>
        {
            selector.InvalidInput = false;
            try
            {
                string path = MappingRules.FieldPaths(new(_recordPath, namespaces, [binding with { Selector = selector.Text.Trim() }]))[binding.FieldId];
                sourceType.Text = _paths.TryGetValue(path, out var source) ? SourceType(source.EstimatedType) : "Není doložený";
            }
            catch (Exception ex) when (InvalidSyntax(ex)) { sourceType.Text = "Selektor k ověření"; }
        };
        ExplorerUi.Field(details, "Odhad typu zdroje", sourceType);
        ExplorerUi.Field(details, "Způsob extrakce", extraction);
        ExplorerUi.Field(details, "Výsledný datový typ", type);
        ExplorerUi.Field(details, "Kultura hodnot", culture);
        ExplorerUi.Field(details, "Povinnost", required);
        ExplorerUi.Field(details, "Minimální počet hodnot", min);
        ExplorerUi.Field(details, "Maximální počet hodnot", max);
        using var measuring = new CancellationTokenSource();
        if (valueLimit != null)
        {
            valueLimit.AccessibleDescription = "Nejvyšší délka původní i výsledné hodnoty v jednotkách UTF-16. Například 😀 má dvě jednotky. Limit celého záznamu platí dál.";
            ExplorerUi.Field(details, "Limit hodnoty (UTF-16)", valueLimit);
            var lengthStatus = ExplorerUi.Label("");
            lengthStatus.Name = "BindingMeasuredLength";
            var suggest = MappingButton("Použít návrh", "BindingApplySuggestion", 105);
            var measure = MappingButton("Změřit délky", "BindingMeasureLengths", 105);
            // Text měření má vlastní řádek a zalamuje se do šířky sloupce; tlačítka jsou pod ním.
            var lengthButtons = ExplorerUi.Actions();
            lengthButtons.Margin = Padding.Empty;
            lengthButtons.Controls.AddRange([suggest, measure]);
            lengthStatus.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            var lengthActions = new TableLayoutPanel
            {
                AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 1, Name = "BindingLengthPanel"
            };
            lengthActions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            lengthActions.Controls.Add(lengthStatus, 0, 0);
            var lengthHelp = ExplorerUi.Label("Limit platí i po transformacích a pro spojenou hodnotu.");
            lengthHelp.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            lengthActions.Controls.Add(lengthHelp, 0, 1);
            lengthActions.Controls.Add(lengthButtons, 0, 2);
            int? suggestion = null;
            void ShowLength()
            {
                var length = BindingLength(selector.Text.Trim(), Value<TextMode>(extraction), namespaces, binding);
                suggestion = length.Maximum is long maximum ? ValueLength.Suggest(maximum) : null;
                lengthStatus.Text = length.Text(suggestion, (int)valueLimit.Value);
                suggest.Visible = suggestion != null;
                suggest.Enabled = !readOnly && suggestion != null && suggestion != (int)valueLimit.Value;
                measure.Visible = length.CanMeasure;
                lengthButtons.Visible = suggest.Visible || measure.Visible;
            }
            suggest.Click += (_, _) =>
            {
                if (suggestion is not int limit) return;
                // Návrh jen předvyplní koncept vazby. Platí až po „Použít vazbu“, uložení a potvrzení revize.
                valueLimit.Value = limit;
                status.Text = $"Navržený limit {limit:N0} je vyplněný v konceptu vazby. Aktivuje se až po použití vazby, uložení a potvrzení revize.";
            };
            dialog.FormClosed += (_, _) => measuring.Cancel();
            measure.Click += async (_, _) =>
            {
                if (SelectedSnapshot is not { } snapshot) return;
                measure.Enabled = false;
                status.Text = "Měřím délky hodnot ve vybraném snapshotu…";
                try
                {
                    var lengths = await Run("měření délek hodnot", (scheduler, ct) =>
                        scheduler.CreateMapping().MeasureValueLengthsAsync(_feed.Id, snapshot.Id, ct), measuring.Token);
                    if (measuring.IsCancellationRequested || SelectedSnapshot?.Id != snapshot.Id) return;
                    _lengths = lengths;
                    status.Text = "Délky hodnot jsou změřené.";
                    ShowLength();
                }
                catch (Exception error)
                {
                    if (!measuring.IsCancellationRequested) status.Text = Error(error);
                }
                finally { if (!measuring.IsCancellationRequested) measure.Enabled = true; }
            };
            selector.TextChanged += (_, _) => ShowLength();
            extraction.SelectedIndexChanged += (_, _) => ShowLength();
            valueLimit.ValueChanged += (_, _) => ShowLength();
            ExplorerUi.Field(details, "Délka zdroje", lengthActions);
            dialog.Shown += (_, _) => ShowLength();
        }
        var overflow = Options<OverflowPolicy?>("BindingOverflow", "Při překročení limitu",
            [null, OverflowPolicy.Stop, OverflowPolicy.Omit], binding.Overflow, mode => mode switch
            {
                OverflowPolicy.Omit => "Vynechat hodnotu a nahlásit",
                OverflowPolicy.Stop => "Zastavit indexaci",
                _ => "Zastavit indexaci (dosavadní chování)"
            });
        void SetOverflowOptions()
        {
            bool mustStop = required.Checked || _keys.Contains(binding.FieldId);
            if (mustStop && Value<OverflowPolicy?>(overflow) == OverflowPolicy.Omit) overflow.SelectedIndex = 1;
            overflow.Enabled = !mustStop && !readOnly;
        }
        required.CheckedChanged += (_, _) => SetOverflowOptions();
        SetOverflowOptions();
        ExplorerUi.Field(details, "Při překročení limitu", overflow);
        ExplorerUi.Field(details, "Zpracování více hodnot", policy);
        ExplorerUi.Field(details, "Oddělovač při spojení", separator);
        var transforms = (binding.Transforms ?? []).ToList();
        var tabs = MappingTabs("MappingBindingTabs", "Vazba a transformace");
        var detailsPanel = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
        detailsPanel.Controls.Add(details);
        tabs.TabPages.Add(ExplorerUi.Tab("Selektor a hodnoty", detailsPanel));
        tabs.TabPages.Add(ExplorerUi.Tab("Transformace", TransformView(dialog, transforms, readOnly)));
        UnitBindingPane? units=null;
        if(parameter==null && (field?.EffectiveTarget??binding.Normalization?.Target) is { } physical)
        {
            units=new UnitBindingPane(physical,binding.Normalization,_dark,readOnly,()=>
                _xmlTree.SelectedPath is { } path && CanAssign(path)?RelativeSelector(path,namespaces):null);
            tabs.TabPages.Add(ExplorerUi.Tab("Normalizace jednotek",units));
        }
        var actions = ExplorerUi.Actions();
        MappingField? result = null;
        if (!readOnly)
        {
            Action(actions, "Použít vazbu", "MappingBindingApply", 113, () =>
            {
                var draft = binding with
                {
                    Name = parameterName?.Text.Trim() ?? field?.Name ?? binding.Name, Selector = selector.Text.Trim(), Category = field?.Category ?? binding.Category,
                    Required = required.Checked, Minimum = (int)min.Value, Maximum = (int)max.Value,
                    Text = Value<TextMode>(extraction), Policy = Value<Multiplicity>(policy), Type = Value<Interpretation>(type),
                    ValueLimit = (int)(valueLimit?.Value ?? binding.ValueLimit),
                    Overflow = Value<OverflowPolicy?>(overflow),
                    Culture = culture.Text.Trim(), Transforms = transforms.ToArray(), Separator = separator.Text,
                    Normalization = parameter==null?units?.Read():parameterNormalization
                };
                try
                {
                    _ = MappingRules.FieldPaths(new(_recordPath, namespaces, [draft]));
                    if (!MatchesMeaning(field, draft)) throw new InvalidDataException("MappingSemanticMismatch");
                    if(parameter!=null)
                    {
                        var symbol=parameterUnit!.Text.Trim();
                        if(draft.Normalization is { } normalization &&
                            PhysicalUnits.Find(normalization.Target.UnitId)?.Symbol!=symbol)
                            throw new InvalidDataException("ProductParameterUnit");
                        parameter.Parameter=parameter.Parameter with
                        {
                            Unit=symbol,ComparisonKey=parameterKey!.Text.Trim(),SkipEmpty=skipEmpty!.Checked
                        };
                    }
                    result = draft;
                    dialog.DialogResult = DialogResult.OK;
                }
                catch (Exception error) { selector.InvalidInput = true; status.Text = Error(error); }
            }, primary: true);
        }
        else detailsPanel.Enabled = false;
        Action(actions, "Zavřít", "MappingBindingClose", 79, dialog.Close);
        dialog.Controls.Add(ExplorerUi.Rows((tabs, true), (status, false), (actions, false)));
        ExplorerUi.Theme(dialog, _dark);
        dialog.ShowDialog(parent);
        return result;
    }

    /// <summary>Naměřená délka zdroje vazby a text pro dialog vazby.</summary>
    private readonly record struct MeasuredLength(long? Maximum, string Reason, bool CanMeasure)
    {
        public string Text(int? suggestion, int limit)
        {
            if (Maximum is not long maximum || suggestion is not int proposed) return Reason;
            string text = $"Maximum před transformacemi (UTF-16): {maximum:N0}";
            if (maximum > ValueLength.MaximumSuggestion)
                return text + $" · přesahuje nejvyšší možný limit {ValueLength.MaximumSuggestion:N0}";
            text += $" · návrh limitu {proposed:N0}";
            return maximum > limit ? text + " · nastavený limit je nižší" : text;
        }
    }

    /// <summary>
    /// Největší délka zdrojové hodnoty pro selektor a způsob extrakce v jednotkách UTF-16.
    /// Text včetně potomků odpovídá extrakci <see cref="TextMode.StringValue"/>.
    /// </summary>
    private MeasuredLength BindingLength(string selector, TextMode mode, Dictionary<string, string> namespaces, MappingField binding)
    {
        if (_structure == null) return new(null, "Délky jsou k dispozici po analýze struktury.", false);
        if (selector.Length == 0) return new(null, "Zadejte selektor.", false);
        string path;
        try { path = MappingRules.FieldPaths(new(_recordPath, namespaces, [binding with { Selector = selector }]))[binding.FieldId]; }
        catch (Exception error) when (InvalidSyntax(error)) { return new(null, "Selektor k ověření.", false); }
        if (_lengths == null) return new(null, "Délky hodnot ve snapshotu zatím nebyly změřeny.", !_readOnly);
        if (!_lengths.TryGetValue(path, out var length)) return new(null, "Cesta se ve snapshotu nevyskytuje.", false);
        return new(mode == TextMode.StringValue ? length.Deep : length.Text, "", false);
    }

    private static NumericUpDown Numeric(string name, decimal value, decimal minimum, decimal maximum) =>
        new() { Name = name, Height = ControlTokens.Height, Minimum = minimum, Maximum = maximum, Value = value };

    private Control TransformView(Control parent, List<Transform> transforms, bool readOnly)
    {
        var table = new ListBox { Dock = DockStyle.Fill, Name = "MappingTransforms", AccessibleName = "Transformace v pořadí použití" };
        void Refresh(int selected)
        {
            table.Items.Clear();
            table.Items.AddRange(transforms.Select(TransformCaption).Cast<object>().ToArray());
            if (selected >= 0 && selected < table.Items.Count) table.SelectedIndex = selected;
        }
        void Edit(bool add)
        {
            int index = table.SelectedIndex;
            if (add ? transforms.Count >= 8 : index < 0) return;
            var edit = TransformDialog(parent, add ? new Transform(TransformKind.Trim) : transforms[index], _dark);
            if (edit == null) return;
            if (add) { index = transforms.Count; transforms.Add(edit); }
            else transforms[index] = edit;
            Refresh(index);
        }
        void Move(int delta)
        {
            int from = table.SelectedIndex, to = from + delta;
            if (from < 0 || to < 0 || to >= transforms.Count) return;
            (transforms[from], transforms[to]) = (transforms[to], transforms[from]);
            Refresh(to);
        }
        Refresh(-1);
        var actions = ExplorerUi.Actions();
        if (!readOnly)
        {
            Action(actions, "Přidat", "MappingAddTransform", 76, () => Edit(true));
            Action(actions, "Upravit", "MappingEditTransform", 76, () => Edit(false));
            Action(actions, "Odebrat", "MappingRemoveTransform", 79, () =>
            {
                int i = table.SelectedIndex;
                if (i >= 0) { transforms.RemoveAt(i); Refresh(Math.Min(i, transforms.Count - 1)); }
            });
            Action(actions, "↑", "MappingTransformUp", 34, () => Move(-1));
            Action(actions, "↓", "MappingTransformDown", 34, () => Move(1));
            table.DoubleClick += (_, _) => Edit(false);
        }
        return ExplorerUi.Rows((ExplorerUi.Label("Transformace se provádějí v uvedeném pořadí před interpretací typu."), false), (actions, false), (table, true));
    }

    private static string TransformName(TransformKind type) => type switch
    {
        TransformKind.Trim => "Odstranit mezery na okrajích", TransformKind.Upper => "Velká písmena",
        TransformKind.Lower => "Malá písmena", TransformKind.Replace => "Nahradit text",
        TransformKind.Prefix => "Přidat předponu", TransformKind.Suffix => "Přidat příponu",
        TransformKind.Number => "Normalizovat číslo", TransformKind.Boolean => "Normalizovat pravdivost",
        TransformKind.Unit => "Převést jednotku", _ => type.ToString()
    };

    private static string TransformCaption(Transform t) => TransformName(t.Kind) + (t.Kind switch
    {
        TransformKind.Replace => $" · „{t.Argument}“ → „{t.Replacement}“",
        TransformKind.Prefix or TransformKind.Suffix => $" · „{t.Argument}“",
        TransformKind.Unit => $" · {t.Argument} × {t.Factor:G} → {(t.Replacement.Length == 0 ? "číslo" : t.Replacement)}",
        TransformKind.Number => $" · {(t.Argument.Length == 0 ? "invariantní" : t.Argument)}",
        _ => ""
    });

    private static Transform? TransformDialog(Control parent, Transform current, bool dark)
    {
        using var dialog = ExplorerUi.Dialog(parent, "Transformace hodnoty", new(630, 405));
        dialog.Name = "MappingTransformDialog";
        var kind = Options("MappingTransformKind", "Transformace", Enum.GetValues<TransformKind>(), current.Kind, TransformName);
        var argument = ExplorerUi.TextBox("MappingTransformArgument", current.Argument, 128);
        var replacement = ExplorerUi.TextBox("MappingTransformReplacement", current.Replacement, 128);
        var factor = ExplorerUi.TextBox("MappingTransformFactor", current.Factor.ToString(CultureInfo.InvariantCulture), 64);
        var status = ExplorerUi.Label("");
        var fields = ExplorerUi.FormFields();
        void Describe()
        {
            var value = Value<TransformKind>(kind);
            argument.Enabled = value is TransformKind.Replace or TransformKind.Unit or TransformKind.Number or
                TransformKind.Prefix or TransformKind.Suffix;
            replacement.Enabled = value is TransformKind.Replace or TransformKind.Unit;
            factor.Enabled = value == TransformKind.Unit;
            status.Text = value switch
            {
                TransformKind.Replace => "Argument je hledaný text, výsledek je jeho náhrada.",
                TransformKind.Unit => "Argument je původní přípona. Faktor uvádějte s tečkou. Pro číselný výsledek ponechte příponu prázdnou.",
                TransformKind.Number => "Argument může obsahovat kód kultury pro vstupní číslo.",
                TransformKind.Prefix => "Text se přidá před každou neprázdnou hodnotu.",
                TransformKind.Suffix => "Text se přidá za každou neprázdnou hodnotu.",
                _ => "Tato transformace nemá volitelné argumenty."
            };
            status.MaximumSize = new(590, 0);
        }
        kind.SelectedIndexChanged += (_, _) => Describe();
        Describe();
        ExplorerUi.Field(fields, "Operace", kind);
        ExplorerUi.Field(fields, "Argument", argument);
        ExplorerUi.Field(fields, "Náhrada / přípona", replacement);
        ExplorerUi.Field(fields, "Převodní faktor", factor);
        Transform? result = null;
        bool Save()
        {
            var k = Value<TransformKind>(kind);
            decimal multiplier = 1;
            if (k is TransformKind.Replace or TransformKind.Unit or TransformKind.Prefix or TransformKind.Suffix &&
                argument.Text.Length == 0)
            {
                status.Text = "Doplňte textový argument.";
                return false;
            }
            if (k == TransformKind.Unit && !decimal.TryParse(factor.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out multiplier))
            {
                status.Text = "Doplňte argument a platný převodní faktor.";
                return false;
            }
            result = new(k, argument.Enabled ? argument.Text : "", replacement.Enabled ? replacement.Text : "", multiplier);
            return true;
        }
        return FinishDialog(dialog, fields, status, Save, dark) ? result : null;
    }

    private void EditNamespaces()
    {
        if (!CanEdit) return;
        using var dialog = ExplorerUi.Dialog(this, "Jmenné prostory selektorů", new(750, 440));
        var values = ExplorerUi.TextBox("MappingNamespaceBindings", string.Join(Environment.NewLine, _namespaces.Select(kv => $"{kv.Key}={kv.Value}")), 74000, 218);
        var form = ExplorerUi.FormFields();
        ExplorerUi.Field(form, "Jmenné prostory", values);
        var status = ExplorerUi.Label("Na každý řádek zapište prefix=URI. Automaticky vytvořené prefixy lze použít v ručním selektoru.");
        status.MaximumSize = new(700, 0);
        Dictionary<string, string>? result = null;
        bool Save()
        {
            try
            {
                var bindings = ExplorerUi.Lines(values.Text).Select(x => x.Split('=', 2)).ToDictionary(x => x[0].Trim(), x => x[1].Trim());
                _ = MappingRules.FieldPaths(Plan() with { RecordPath = _recordPath.Length > 0 ? _recordPath : "/Element:0:1:x", Namespaces = bindings });
                result = bindings;
                return true;
            }
            catch (Exception ex) when (ex is IndexOutOfRangeException or ArgumentException)
            {
                status.Text = "Použijte různé prefixy ve tvaru prefix=URI.";
                return false;
            }
            catch (Exception ex) { status.Text = Error(ex); return false; }
        }
        if (!FinishDialog(dialog, form, status, Save, _dark) || result == null) return;
        _namespaces.Clear();
        foreach (var (alias, uri) in result) _namespaces.Add(alias, uri);
        FillTreeAndCandidates();
        Changed();
    }

    private void EditKeys()
    {
        if ((!CanEdit && !_readOnly) || _bindings.Count == 0) return;
        using var dialog = ExplorerUi.Dialog(this, "Složený klíč záznamu", new(640, 475));
        dialog.Name = "MappingKeyDialog";
        var eligible = _bindings.Values.Where(f => f.Policy != Multiplicity.All || f.Maximum == 1).Select(f => f.FieldId).ToArray();
        var chosen = _keys.ToList();
        var list = new ListBox { Dock = DockStyle.Fill, Name = "MappingKeyList", AccessibleName = "Mapovaná pole klíče v pořadí" };
        var choice = Options("MappingKeyCandidate", "Namapované pole", eligible, eligible.FirstOrDefault(), FieldName);
        void Display(int index)
        {
            list.Items.Clear();
            list.Items.AddRange(chosen.Select(FieldName).Cast<object>().ToArray());
            if (index >= 0 && index < chosen.Count) list.SelectedIndex = index;
        }
        void Move(int delta)
        {
            int from = list.SelectedIndex, to = from + delta;
            if (from < 0 || to < 0 || to >= chosen.Count) return;
            (chosen[from], chosen[to]) = (chosen[to], chosen[from]);
            Display(to);
        }
        Display(-1);
        var edit = ExplorerUi.Actions();
        if (!_readOnly)
        {
            Action(edit, "Přidat do klíče", "MappingAddKey", 121, () =>
            {
                if (choice.SelectedIndex < 0 || chosen.Count >= 8) return;
                var id = Value<Guid>(choice);
                if (!chosen.Contains(id)) { chosen.Add(id); Display(chosen.Count - 1); }
            });
            Action(edit, "Odebrat", "MappingRemoveKey", 75, () =>
            {
                int index = list.SelectedIndex;
                if (index >= 0) { chosen.RemoveAt(index); Display(Math.Min(index, chosen.Count - 1)); }
            });
            Action(edit, "↑", "MappingKeyUp", 34, () => Move(-1));
            Action(edit, "↓", "MappingKeyDown", 34, () => Move(1));
            Action(edit, "Použít klíč", "MappingApplyKeys", 102, () => dialog.DialogResult = DialogResult.OK, primary: true);
        }
        Action(edit, "Zavřít", "MappingCloseKeys", 76, dialog.Close);
        var message = ExplorerUi.Label("Klíč používá jednu původní XML hodnotu z každého pole. Při překročení limitu klíčového pole se indexace zastaví. " +
            "Náhled zkontroluje násobnost a duplicity v ukázce.");
        message.MaximumSize = new(590, 0);
        dialog.Controls.Add(ExplorerUi.Rows((message, false), (choice, false), (list, true), (edit, false)));
        ExplorerUi.Theme(dialog, _dark);
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            _keys = chosen.ToArray();
            foreach (Guid key in _keys)
                if (_bindings.TryGetValue(key, out var binding) && binding.Overflow == OverflowPolicy.Omit)
                    _bindings[key] = binding with { Overflow = OverflowPolicy.Stop };
            Changed();
        }
    }
}
