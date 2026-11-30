using RadimHub.Controls;
using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;
using static RadimHub.Modules.XmlFeedExplorer.MappingPresentation;

namespace RadimHub.Modules.XmlFeedExplorer;

internal sealed partial class MappingSection
{
    private ExplorerGrid<SemanticGroup> _groups = null!;
    private ExplorerGrid<SemanticField> _fields = null!;
    private ExplorerGrid<SemanticUse> _dependencies = null!;
    private readonly Label _usage = ExplorerUi.Label("Vyberte pole pro zobrazení závislostí.");
    private FlowLayoutPanel _offer = null!;
    private long _dependencyRequest;
    private bool _showingSchema;

    private Control SchemaView()
    {
        _groups = new("MappingSchemaGroups", "Skupiny společného schématu", g => g.Id,
            [new("Skupina", 185, g => g.Name), new("Polí", 49, g => _schema.Fields.Count(f => f.Group == g.Id && !f.Archived).ToString())]);
        _fields = new("MappingSchemaFields", "Sémantická pole", f => f.Id,
        [
            new("Pole", 176, f => f.Name), new("Strojový název", 137, f => f.Key),
            new("Kategorie", 104, f => f.Category), new("Typ", 85, f => Type(f.Type)),
            new("Jednotka", 84, f => f.Unit.Length == 0 ? "—" : f.Unit),
            new("Hodnoty", 85, f => f.Multiple ? "Více" : "Jedna"),
            new("Stav", 103, f => f.Archived ? "Archivováno" : f.Required ? "Povinné" : "Volitelné")
        ]);
        _groups.MultiSelect = _fields.MultiSelect = false;
        _dependencies = new("MappingSchemaDependencies", "Mapovací revize a aktivní generace", u => u.Profile,
        [
            new("Feed", 190, u => u.FeedName), new("Profil", 101, u => ShortId(u.Profile)),
            new("Revizí", 76, u => u.Revisions.ToString()),
            new("Aktivní index", 128, u => u.ActiveGeneration is Guid id ? ShortId(id) : "—")
        ]);
        _dependencies.MultiSelect = false;
        var groups = ExplorerUi.Actions();
        Action(groups, "Přidat", "MappingAddGroup", 71, () => Begin(() => EditGroup(null)), primary: true);
        Action(groups, "Upravit", "MappingEditGroup", 71, () => Begin(() => SelectedGroup() is { } g ? EditGroup(g) : Task.CompletedTask));
        Action(groups, "↑", "MappingGroupUp", 35, () => Begin(() => MoveItem(SelectedGroup()?.Id, true, -1)));
        Action(groups, "↓", "MappingGroupDown", 35, () => Begin(() => MoveItem(SelectedGroup()?.Id, true, 1)));

        var keys = ExplorerUi.Actions();
        Action(keys, "Přidat pole", "MappingAddField", 97, () => Begin(() => EditField(null)), primary: true);
        Action(keys, "Upravit", "MappingEditField", 72, () => Begin(() => SelectedField() is { } f ? EditField(f) : Task.CompletedTask));
        Action(keys, "Archivovat / odstranit", "MappingRemoveField", 156, () => Begin(RemoveField));
        Action(keys, "↑", "MappingFieldUp", 34, () => Begin(() => MoveItem(SelectedField()?.Id, false, -1)));
        Action(keys, "↓", "MappingFieldDown", 34, () => Begin(() => MoveItem(SelectedField()?.Id, false, 1)));
        _fields.CellDoubleClick += (_, e) => { if (e.RowIndex >= 0 && SelectedField() is { } f) Begin(() => EditField(f)); };
        _groups.SelectionUpdated += (_, _) => { if (!_showingSchema) ShowFields(); };
        _fields.SelectionUpdated += async (_, _) => { if (!_showingSchema) await ShowUses(); };

        _offer = ExplorerUi.Actions();
        Action(_offer, "Přidat výchozí produktová pole", "MappingSeedSchema", 208,
            () => Begin(() => Run("vytvoření produktového schématu", c => { c.SetProductSchema(true); return true; })));
        Action(_offer, "Začít s prázdným schématem", "MappingEmptySchema", 199,
            () => Begin(() => Run("nastavení schématu", c => { c.SetProductSchema(false); return true; })));
        var files = ExplorerUi.Actions();
        Action(files, "Import JSON", "MappingImportSchema", 107, () => Begin(ImportSchema));
        Action(files, "Export JSON", "MappingExportSchema", 103, () => Begin(ExportSchema));
        var divider = new SplitContainer { Dock = DockStyle.Fill, SplitterWidth = 6, Size = new(1000, 570), SplitterDistance = 250,
            Panel1MinSize = 138, Panel2MinSize = 300, FixedPanel = FixedPanel.Panel1 };
        var fields = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, SplitterWidth = 6,
            Size = new(758, 526), SplitterDistance = 344, Panel1MinSize = 138, Panel2MinSize = 88 };
        divider.Panel1.Controls.Add(ExplorerUi.Rows((groups, false), (_groups, true)));
        fields.Panel1.Controls.Add(ExplorerUi.Rows((keys, false), (_fields, true)));
        fields.Panel2.Controls.Add(ExplorerUi.Rows((_usage, false), (_dependencies, true)));
        divider.Panel2.Controls.Add(fields);
        return ExplorerUi.Rows((files, false), (_offer, false), (divider, true));
    }

    private SemanticGroup? SelectedGroup() => _groups.SelectedItems.FirstOrDefault();
    private SemanticField? SelectedField() => _fields.SelectedItems.FirstOrDefault();

    private void ShowSchema()
    {
        _showingSchema = true;
        _offer.Visible = !_schema.ProductOffered && _schema.Groups.Length == 0;
        var selected = SelectedGroup()?.Id;
        _groups.SetRows(_schema.Groups);
        if (selected == null && _schema.Groups.Length > 0) _groups.SelectId(_schema.Groups[0].Id);
        _showingSchema = false;
        ShowFields();
    }

    private void ShowFields()
    {
        _showingSchema = true;
        var group = SelectedGroup();
        _fields.SetRows(_schema.Fields.Where(f => f.Group == group?.Id).ToArray());
        _showingSchema = false;
        _ = ShowUses();
    }

    private async Task ShowUses()
    {
        long request = ++_dependencyRequest;
        _dependencies.SetRows([]);
        var selected = SelectedField();
        if (selected == null) { _usage.Text = "Vyberte pole pro zobrazení závislostí."; return; }
        _usage.Text = "Načítám závislosti pole…";
        try
        {
            var data = await _operations.Read(c => c.ReadSemanticUses(selected.Id));
            if (request != _dependencyRequest || _stopping || IsDisposed) return;
            _dependencies.SetRows(data);
            _usage.Text = $"Dotčené feedy {data.Select(u => u.Feed).Distinct().Count()}   ·   Revize {data.Sum(u => u.Revisions)}" +
                $"   ·   Aktivní indexy {data.Count(u => u.ActiveGeneration.HasValue)}   ·   ID {ShortId(selected.Id)}";
        }
        catch (OperationCanceledException) { }
        catch (Exception e) { if (request == _dependencyRequest && !_stopping && !IsDisposed) _usage.Text = e.Message; }
    }

    private void ApplySchemaTheme(bool dark)
    {
        _groups.UseTheme(dark);
        _fields.UseTheme(dark);
        _dependencies.UseTheme(dark);
        _usage.ForeColor = ControlTokens.For(dark).Muted;
    }

    private async Task EditGroup(SemanticGroup? group)
    {
        using var dialog = ExplorerUi.Dialog(this, group == null ? "Nová skupina" : "Upravit skupinu", new(550, 405));
        dialog.Name = "MappingSchemaGroupDialog";
        var name = ExplorerUi.TextBox("MappingGroupName", group?.Name, 128);
        var fields = ExplorerUi.FormFields();
        ExplorerUi.Field(fields, "Název", name);
        bool Existing() => group != null && _schema.Groups.Any(g => g.Id == group.Id);
        if (!FinishDialog(dialog, fields, ExplorerUi.Label(""), () => name.Text.Trim().Length > 0, _dark)) return;
        var changed = new SemanticGroup(group?.Id ?? Guid.NewGuid(), name.Text.Trim(),
            Existing() ? group!.Order : _schema.Groups.Select(g => g.Order).DefaultIfEmpty(-1).Max() + 1);
        await Run("uložení skupiny schématu", c => { c.SaveSemanticGroup(changed); return true; });
    }

    private async Task EditField(SemanticField? field)
    {
        if (_schema.Groups.Length == 0) { _status.Text = "Nejdřív vytvořte skupinu."; return; }
        var group = _schema.Groups.FirstOrDefault(g => g.Id == field?.Group) ?? SelectedGroup() ?? _schema.Groups[0];
        var uses = field != null ? await _operations.Read(c => c.ReadSemanticUses(field.Id)) : [];
        if (_stopping) return;
        var changed = ChooseField(this, _schema, group, field, _dark);
        if (changed == null) return;
        bool fork = field != null && !field.SameMeaning(changed) && uses.Length > 0;
        if (fork && (field!.Archived || !Confirm(this, $"Změna významu zasáhne {uses.Select(u => u.Feed).Distinct().Count()} feedů a " +
            $"{uses.Sum(u => u.Revisions)} revizí. Vytvořit novou definici a dosavadní archivovat? Uložené revize zachovají původní pole.",
            "Nová revize sémantického pole"))) return;
        await Run("uložení sémantického pole", c => c.SaveSemanticField(changed, fork));
    }

    internal static SemanticField? ChooseField(Control parent, SemanticSchema schema, SemanticGroup group, SemanticField? field, bool dark,
        SemanticField? defaults = null)
    {
        using var dialog = ExplorerUi.Dialog(parent, field == null ? "Nové sémantické pole" : "Definice sémantického pole", new(670, 675));
        dialog.Name = "MappingSemanticFieldDialog";
        var name = ExplorerUi.TextBox("SemanticDisplayName", field?.Name ?? defaults?.Name, 256);
        var key = ExplorerUi.TextBox("SemanticMachineKey", field?.Key ?? defaults?.Key, 64);
        var description = ExplorerUi.TextBox("SemanticDescription", field?.Description, 2048, 62);
        var target = Options("SemanticGroup", "Skupina", schema.Groups, group, g => g.Name);
        var category = ExplorerUi.TextBox("SemanticCategory", field?.Category ?? defaults?.Category, 64);
        var type = Options("SemanticType", "Datový typ", Enum.GetValues<Interpretation>(), field?.Type ?? Interpretation.Text, Type);
        var unit = ExplorerUi.TextBox("SemanticUnit", field?.Unit, 32);
        var existingTarget=field?.EffectiveTarget;
        var quantity=Options<PhysicalQuantity?>("SemanticQuantity","Fyzikální veličina",
            new PhysicalQuantity?[]{null}.Concat(Enum.GetValues<PhysicalQuantity>().Select(q=>(PhysicalQuantity?)q)),
            existingTarget?.Quantity,q=>q is PhysicalQuantity value?UnitPresentation.Quantity(value):"Bez registrované veličiny");
        var registered=ExplorerUi.Choice("SemanticTargetUnit","Cílová jednotka");
        var draftUnits=new Dictionary<PhysicalQuantity,string>();
        if(existingTarget!=null) draftUnits[existingTarget.Quantity]=existingTarget.UnitId;
        void LoadUnits()
        {
            registered.Items.Clear();
            var q=Value<PhysicalQuantity?>(quantity);
            bool typed=Value<Interpretation>(type)==Interpretation.Number && q.HasValue;
            unit.Enabled=!typed;
            quantity.Enabled=Value<Interpretation>(type)==Interpretation.Number && field?.Archived!=true;
            registered.Enabled=typed && field?.Archived!=true;
            if(!typed) return;
            var units=PhysicalUnits.All.Where(u=>u.Quantity==q).ToArray();
            registered.Items.AddRange(units.Select(u=>new Option<PhysicalUnit>(u,u.Symbol)).ToArray());
            string preferred=draftUnits.GetValueOrDefault(q!.Value)??(q==PhysicalQuantity.Length?"m":q==PhysicalQuantity.Mass?"kg":"");
            registered.SelectedIndex=Math.Max(0,Array.FindIndex(units,u=>u.Id==preferred));
        }
        registered.SelectedIndexChanged+=(_,_)=> { if(registered.SelectedItem is Option<PhysicalUnit> item) draftUnits[item.Value.Quantity]=item.Value.Id; };
        type.SelectedIndexChanged+=(_,_)=>LoadUnits();
        quantity.SelectedIndexChanged+=(_,_)=>LoadUnits();
        LoadUnits();
        var aliases = ExplorerUi.TextBox("SemanticAliases", string.Join(Environment.NewLine, field?.Aliases ?? defaults?.Aliases ?? []), 4096, 63);
        var required = Check("SemanticRequired", "Povinné pole", field?.Required ?? false);
        var multiple = Check("SemanticMultiple", "Povolit více hodnot", field?.Multiple ?? defaults?.Multiple ?? false);
        if (field is { Archived: true })
        {
            category.ReadOnly = unit.ReadOnly = true;
            type.Enabled = required.Enabled = multiple.Enabled = false;
        }
        var flags = ExplorerUi.Actions();
        flags.Controls.AddRange([required, multiple]);
        var fields = ExplorerUi.FormFields();
        ExplorerUi.Field(fields, "Zobrazovaný název", name);
        ExplorerUi.Field(fields, "Strojový název", key);
        ExplorerUi.Field(fields, "Popis", description);
        ExplorerUi.Field(fields, "Skupina", target);
        ExplorerUi.Field(fields, "Kategorie", category);
        ExplorerUi.Field(fields, "Datový typ", type);
        ExplorerUi.Field(fields, "Fyzikální veličina", quantity);
        ExplorerUi.Field(fields, "Cílová jednotka z registru", registered);
        ExplorerUi.Field(fields, "Volný popis jednotky", unit);
        ExplorerUi.Field(fields, "Alias na každém řádku", aliases);
        ExplorerUi.Field(fields, "Hodnoty", flags);
        if (field != null) ExplorerUi.Field(fields, "Identita pole", ExplorerUi.Label(field.Id.ToString()));
        var status = ExplorerUi.Label("Pro strojový název a kategorii použijte ASCII písmena, čísla, podtržítko nebo pomlčku.");
        SemanticField? result = null;
        bool Save()
        {
            static bool Machine(string value) => value.Length > 0 && value.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');
            string[] synonyms = ExplorerUi.Lines(aliases.Text).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            if (name.Text.Trim().Length == 0 || !Machine(key.Text.Trim()) || !Machine(category.Text.Trim()) ||
                synonyms.Length > 32 || synonyms.Any(x => x.Length > 128))
            {
                status.Text = "Doplňte název, strojový název a kategorii. Uveďte nejvýše 32 aliasů.";
                return false;
            }
            var newGroup = Value<SemanticGroup>(target).Id;
            int order = field?.Group == newGroup ? field.Order : schema.Fields.Where(f => f.Group == newGroup).Select(f => f.Order)
                .DefaultIfEmpty(-1).Max() + 1;
            var selectedUnit=registered.SelectedItem as Option<PhysicalUnit>;
            var meaning=selectedUnit==null?null:new UnitTarget(selectedUnit.Value.Quantity,selectedUnit.Value.Id);
            result = new(field?.Id ?? Guid.NewGuid(), newGroup, key.Text.Trim(), name.Text.Trim(), description.Text.Trim(), category.Text.Trim(),
                Value<Interpretation>(type), selectedUnit?.Value.Symbol??unit.Text.Trim(), required.Checked, multiple.Checked, synonyms,
                order, field?.Archived ?? false, field?.Previous, meaning);
            return true;
        }
        return FinishDialog(dialog, fields, status, Save, dark) ? result : null;
    }

    private async Task MoveItem(Guid? id, bool group, int delta)
    {
        if (id is Guid selected) await Run("změna pořadí schématu", c => { c.MoveSemanticItem(selected, group, delta); return true; });
    }

    private async Task RemoveField()
    {
        if (SelectedField() is not { } field) return;
        var uses = await _operations.Read(c => c.ReadSemanticUses(field.Id));
        if (_stopping) return;
        bool archive = uses.Length != 0 || _schema.Fields.Any(f => f.Previous == field.Id);
        if (archive && field.Archived) { _status.Text = "Archivované pole stále používají revize nebo navazující definice."; return; }
        string question = archive
            ? $"Archivovat „{field.Name}“? Pole zůstane součástí uložených revizí ({uses.Sum(u => u.Revisions)}) a navazujících definic."
            : $"Trvale odstranit nepoužívané pole „{field.Name}“?";
        if (Confirm(this, question, archive ? "Archivace pole" : "Odstranění pole"))
            await Run("úprava schématu", c => { c.ArchiveOrRemoveSemanticField(field.Id, archive); return true; });
    }

    private async Task ExportSchema()
    {
        if (ConfigurationFile(this, true, "semanticke-schema.json") is not { } path) return;
        await Run("export schématu", c => { File.WriteAllText(path, c.ExportSemanticSchema()); return true; });
        _status.Text = "Společné schéma bylo uloženo.";
    }

    private async Task ImportSchema()
    {
        if (ConfigurationFile(this, false) is not { } path) return;
        var json = await ReadConfigurationAsync(path, _lifetime);
        bool imported = await Run("import schématu", c =>
        {
            try { c.ImportSemanticSchema(json); return true; }
            catch (InvalidDataException e) when (e.Message == "SemanticPresentationConflict") { return false; }
        });
        if (!imported && !_stopping && Confirm(this, "Stejné identifikátory mají různé názvy nebo rozložení. Převzít zobrazované údaje ze souboru?",
            "Konflikt prezentace"))
            imported = await Run("import schématu", c => { c.ImportSemanticSchema(json, true); return true; });
        if (imported) _status.Text = "Společné schéma bylo importováno.";
    }
}
