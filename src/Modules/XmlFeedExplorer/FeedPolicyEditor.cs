using RadimHub.Controls;
using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;

namespace RadimHub.Modules.XmlFeedExplorer;

internal sealed class FeedPolicyEditor
{
    private sealed record RevisionChoice(MappingRevision Revision)
    {
        public override string ToString() => $"Revize {Revision.Number} · {FeedText.Date(Revision.Confirmed)} · {Revision.RevisionId.ToString()[..8]}";
    }

    private readonly UpdatePolicy _initial;
    private readonly FluentCheckBox _automatic, _open, _intervalTrigger, _files, _folders, _preferFull, _trigram;
    private readonly NumericUpDown _interval, _delay, _retries, _generations, _days, _cache;
    private readonly FluentComboBox _mode, _mapping;
    private readonly FluentTextBox _paths, _recordPath;
    private readonly Label _modeHint = ExplorerUi.Label("");
    private readonly Label _revisionPath = ExplorerUi.Label("");
    private TableLayoutPanel? _indexFields;

    public FeedPolicyEditor(UpdatePolicy initial, IEnumerable<MappingRevision> revisions)
    {
        _initial = initial;
        _automatic = Check("Povolit automatické aktualizace", initial.Automatic);
        _open = Check("Při prvním otevření modulu v relaci", initial.Triggers.HasFlag(UpdateTrigger.Open));
        _intervalTrigger = Check("V pravidelném intervalu", initial.Triggers.HasFlag(UpdateTrigger.Interval));
        _files = Check("Při změně místního souboru", initial.Triggers.HasFlag(UpdateTrigger.FileChanged));
        _folders = Check("Při změně souborů v místní složce", initial.Triggers.HasFlag(UpdateTrigger.FolderChanged));
        _preferFull = Check("Upřednostnit úplné sestavení před inkrementálním", initial.PreferFull);
        _interval = Number("UpdateInterval", 1, 525600, initial.IntervalMinutes);
        _delay = Number("UpdateDelay", 1, 86400, initial.MinimumSeconds);
        _retries = Number("UpdateRetries", 0, 8, initial.Retries);
        var retention = initial.Retention ?? new RetentionPolicy();
        _generations = Number("RetentionGenerations", 1, 1024, retention.Generations);
        _days = Number("RetentionDays", 1, 3650, retention.Days);
        _cache = Number("RetentionMiB", .0625m, 1 << 20, retention.CacheBytes / 1048576m);
        _cache.DecimalPlaces = 4;
        _mode = ExplorerUi.Choice("IndexMode", "Režim indexace");
        _mode.Items.AddRange(Enum.GetValues<IndexMode>().Cast<object>().ToArray());
        _mode.SelectedItem = initial.Definition.Mode;
        _mapping = ExplorerUi.Choice("MappingRevision", "Potvrzená revize mapování");
        foreach (var revision in revisions.Where(item => item.Confirmed.HasValue))
        {
            int index = _mapping.Items.Add(new RevisionChoice(revision));
            if (revision.RevisionId == initial.Definition.RevisionId) _mapping.SelectedIndex = index;
        }
        _paths = ExplorerUi.TextBox("SelectivePaths", string.Join(Environment.NewLine, initial.Definition.Paths ?? []),
            maxLength: 512 * 16385, height: 94);
        _recordPath = ExplorerUi.TextBox("RecordPath", initial.Definition.RecordPath, 16384);
        _trigram = Check("Trigramový index pro hledání podřetězců", initial.Definition.Trigram);
        _mode.SelectedIndexChanged += (_, _) => ModeChanged();
        _mapping.SelectedIndexChanged += (_, _) => ModeChanged();
        _automatic.CheckedChanged += (_, _) => ScheduleChanged();
        _intervalTrigger.CheckedChanged += (_, _) => ScheduleChanged();
        ModeChanged();
        ScheduleChanged();
    }

    public TabPage Updates()
    {
        var fields = ExplorerUi.FormFields();
        ExplorerUi.Field(fields, "Automatika", _automatic);
        ExplorerUi.Field(fields, "Spustit", _open);
        ExplorerUi.Field(fields, "", _intervalTrigger);
        ExplorerUi.Field(fields, "", _files);
        ExplorerUi.Field(fields, "", _folders);
        ExplorerUi.Field(fields, "Interval (minuty)", _interval);
        ExplorerUi.Field(fields, "Minimální prodleva (s)", _delay);
        ExplorerUi.Field(fields, "Opakování při selhání", _retries);
        ExplorerUi.Field(fields, "Strategie", _preferFull);
        var note = ExplorerUi.Label("Automatika běží po otevření XML Feed Exploreru po dobu spuštění RadimHubu. Ruční operace jsou dostupné v Knihovně.");
        note.MaximumSize = new(430, 0);
        ExplorerUi.Field(fields, "", note);
        return ExplorerUi.Tab("Aktualizace", fields, scroll: true);
    }

    public TabPage Indexing()
    {
        var fields = ExplorerUi.FormFields();
        _indexFields=fields;
        ExplorerUi.Field(fields, "Budoucí indexace", ExplorerUi.Label("Konfigurace příštího sestavení"));
        _modeHint.MaximumSize = new(425, 0);
        _revisionPath.MaximumSize = new(520, 0);
        ExplorerUi.Field(fields, "Režim indexace", _mode);
        ExplorerUi.Field(fields, "", _modeHint);
        ExplorerUi.Field(fields, "Kanonická cesta záznamu", _recordPath);
        ExplorerUi.Field(fields, "Cesty (jedna na řádek)", _paths);
        ExplorerUi.Field(fields, "Potvrzená revize", _mapping);
        ExplorerUi.Field(fields, "Cesta z revize", _revisionPath);
        ExplorerUi.Field(fields, "", _trigram);
        ModeChanged();
        return ExplorerUi.Tab("Indexace", fields, scroll: true);
    }

    public TabPage Storage()
    {
        var fields = ExplorerUi.FormFields();
        ExplorerUi.Field(fields, "Počet generací", _generations);
        ExplorerUi.Field(fields, "Stáří (dny)", _days);
        ExplorerUi.Field(fields, "Limit cache (MiB)", _cache);
        var note = ExplorerUi.Label("Limity řídí retenční úklid. Aktivní, připnuté a sdílené položky mají přednost před limity.");
        note.MaximumSize = new(425, 0);
        ExplorerUi.Field(fields, "", note);
        return ExplorerUi.Tab("Úložiště", fields, scroll: true);
    }

    public UpdatePolicy Read()
    {
        if (_mode.SelectedItem is not IndexMode mode) throw new InvalidOperationException("Vyberte režim indexace.");
        var revision = mode == IndexMode.Semantic ? (_mapping.SelectedItem as RevisionChoice)?.Revision : null;
        if (mode == IndexMode.Semantic && revision is null)
            throw new InvalidOperationException("Semantic vyžaduje potvrzenou revizi mapování tohoto feedu.");
        string[]? paths = mode == IndexMode.Selective ? ExplorerUi.Lines(_paths.Text) : null;
        if (paths is { Length: 0 }) throw new InvalidOperationException("Selective vyžaduje alespoň jednu kanonickou cestu.");
        string? record = revision?.Plan.RecordPath ?? (_recordPath.Text.Trim() is { Length: > 0 } path ? path : null);
        bool reuseFields = revision is not null && revision.RevisionId == _initial.Definition.RevisionId;
        var definition = new IndexDefinition(mode, record, paths, revision?.RevisionId, mode!=IndexMode.Structural && _trigram.Checked,
            reuseFields ? _initial.Definition.Fields : null, reuseFields ? _initial.Definition.KeyFields : null);
        var budgets = _initial.Budgets ?? new IndexBudgets();
        try
        {
            new IndexRequest(new string('A', 64), mode, record, paths ?? [], revision?.Plan, budgets.OutputBytes,
                budgets.Frames, budgets.Records, budgets.Values, definition.Fields).Validate();
        }
        catch (XmlProcessingException) { throw new InvalidOperationException("Zkontrolujte formát kanonických cest a nastavení indexace."); }
        UpdateTrigger flags = UpdateTrigger.Manual;
        if (_open.Checked) flags |= UpdateTrigger.Open;
        if (_intervalTrigger.Checked) flags |= UpdateTrigger.Interval;
        if (_files.Checked) flags |= UpdateTrigger.FileChanged;
        if (_folders.Checked) flags |= UpdateTrigger.FolderChanged;
        if (_automatic.Checked && flags == UpdateTrigger.Manual)
            throw new InvalidOperationException("Pro automatické aktualizace vyberte alespoň jeden spouštěč.");
        return _initial with
        {
            Definition = definition, Triggers = flags, Automatic = _automatic.Checked,
            IntervalMinutes = (int)_interval.Value, MinimumSeconds = (int)_delay.Value,
            Retries = (int)_retries.Value, PreferFull = _preferFull.Checked,
            Retention = new((int)_generations.Value, (int)_days.Value, (long)(_cache.Value * 1048576))
        };
    }

    private void ModeChanged()
    {
        if (_mode.SelectedItem is not IndexMode mode) return;
        _modeHint.Text = FeedText.ModeHint(mode);
        _revisionPath.Text = (_mapping.SelectedItem as RevisionChoice)?.Revision.Plan.RecordPath is string path
            ? MappingPresentation.CanonicalDisplay(path, namespaced:true)
            : "Vyberte potvrzenou revizi tohoto feedu.";
        _paths.Enabled = mode == IndexMode.Selective;
        _mapping.Enabled = mode == IndexMode.Semantic;
        _recordPath.Enabled = mode != IndexMode.Semantic;
        _trigram.Enabled = mode != IndexMode.Structural;
        if (_indexFields is not { } fields) return;
        SetVisible(_paths, _paths.Enabled);
        SetVisible(_mapping, _mapping.Enabled);
        SetVisible(_revisionPath, _mapping.Enabled);
        SetVisible(_recordPath, _recordPath.Enabled);
        SetVisible(_trigram, _trigram.Enabled);

        void SetVisible(Control control,bool shown)
        {
            control.Visible=shown;
            if(fields.GetControlFromPosition(0,fields.GetRow(control)) is { } label) label.Visible=shown;
        }
    }

    internal object Inputs() => new
    {
        Mode=_mode.SelectedItem, Revision=(_mapping.SelectedItem as RevisionChoice)?.Revision.RevisionId,
        Paths=_paths.Text, Record=_recordPath.Text, Trigram=_trigram.Checked,
        Automatic=_automatic.Checked, Open=_open.Checked, IntervalTrigger=_intervalTrigger.Checked, Files=_files.Checked,
        Folders=_folders.Checked, PreferFull=_preferFull.Checked, Interval=_interval.Value, Delay=_delay.Value, Retries=_retries.Value,
        Generations=_generations.Value, Days=_days.Value, Cache=_cache.Value
    };

    private void ScheduleChanged()
    {
        _open.Enabled = _intervalTrigger.Enabled = _files.Enabled = _folders.Enabled = _automatic.Checked;
        _interval.Enabled = _automatic.Checked && _intervalTrigger.Checked;
    }

    private static FluentCheckBox Check(string text, bool value) => new() { AutoSize = true, Text = text, Checked = value };
    private static NumericUpDown Number(string name, decimal min, decimal max, decimal value) => new()
    { Name = name, Minimum = min, Maximum = max, Value = Math.Clamp(value, min, max), Height = ControlTokens.Height };
}
