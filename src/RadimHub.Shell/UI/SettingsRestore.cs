using System.Security.Cryptography;
using RadimHub.Backup;
using RadimHub.Contracts;
using RadimHub.Controls;
using RadimHub.Core;
using RadimHub.Integration;
using RadimHub.Modules.XmlFeedExplorer;
using RadimHub.Restore;

namespace RadimHub.Shell.UI;

internal sealed class SettingsRestore : SettingsPage
{
    private readonly SettingsAdapters _adapters;
    private readonly SettingsWork _work;
    private readonly Func<string, string> _componentName;
    private readonly FluentTextBox _file, _from, _to, _decisionValue;
    private readonly FluentComboBox _mode, _conflicts, _choices;
    private readonly FlowLayoutPanel _components = new() { AutoSize = true, WrapContents = true, Margin = new(0, 0, 0, 8) };
    private readonly List<PathRule> _rules = [];
    private readonly Dictionary<ConflictKey, RestoreResolution> _decisions = [];
    private readonly Label _status, _mapping;
    private readonly FluentTextBox _preview;
    private readonly FluentCheckBox _confirmed = new() { Name = "RestoreConfirmed", Text = "Potvrzuji tento konkrétní plán", AutoSize = true };
    private readonly HubButton _verify, _planButton, _apply, _cancel, _resolve;
    private readonly List<Control> _inputs = [];
    private readonly Control[] _scope, _review, _resolution;
    private byte[]? _input;
    private RestorePlan? _plan;
    private bool _sync;

    internal SettingsRestore(SettingsAdapters adapters, SettingsWork work, Func<string, string> componentName) : base("Obnovení dat")
    {
        _adapters = adapters;
        _work = work;
        _componentName = componentName;
        _file = Field("RestoreFile", "Záložní soubor JSON");
        _verify = Action("RestoreVerify", "Ověřit zálohu", Verify);
        var browse = Action("RestoreBrowse", "Vybrat soubor…", () => _file.Text = SettingsFiles.Choose(this, false) ?? _file.Text);
        Actions(browse, _verify);
        _status = Note("Vyberte soubor a ověřte jeho integritu.", "RestoreStatus");
        int scopeStart = Rows.Controls.Count;
        Note("Komponenty k obnově");
        Add(_components);
        _mode = Choice("RestoreMode", "Režim obnovy");
        _mode.Items.AddRange(["Bezpečné sloučení", "Nahrazení"]);
        _mode.SelectedIndex = 0;
        Add(_mode);
        Note("Přemapování absolutních cest");
        _from = Field("RestoreFrom", "Původní prefix");
        _to = Field("RestoreTo", "Nový prefix");
        var add = Action("RestoreRule", "Přidat přemapování", AddRule);
        var clear = Action("RestoreClearRules", "Vymazat přemapování", () => { _rules.Clear(); MappingChanged(); });
        Actions(add, clear);
        _mapping = Note("Přemapování cest není zadané.");
        _planButton = Button("RestorePreview", "Připravit náhled", PreviewPlan);
        int reviewStart = Rows.Controls.Count;
        _preview = new FluentTextBox { Name = "RestoreChanges", AccessibleName = "Náhled změn", Multiline = true,
            ReadOnly = true, ScrollBars = ScrollBars.Vertical, Height = 108 };
        Add(_preview);
        int resolutionStart = Rows.Controls.Count;
        _conflicts = Choice("RestoreConflict", "Konflikt");
        _choices = Choice("RestoreChoice", "Řešení konfliktu");
        Note("Konflikt a jeho řešení"); Add(_conflicts); Add(_choices);
        _decisionValue = Field("RestoreDecisionValue", "Nový název, cesta nebo ID cíle podle zvoleného řešení");
        _resolve = Button("RestoreResolve", "Potvrdit řešení a přepočítat", Resolve);
        int resolutionEnd = Rows.Controls.Count;
        Add(_confirmed);
        _apply = Action("RestoreApply", "Provést obnovu", Apply);
        _cancel = Action("RestoreCancel", "Zrušit operaci", work.Cancel);
        Actions(_apply, _cancel);
        _scope = Rows.Controls.Cast<Control>().Skip(scopeStart).Take(reviewStart - scopeStart).ToArray();
        _review = Rows.Controls.Cast<Control>().Skip(reviewStart).Take(Rows.Controls.Count - reviewStart - 1).ToArray();
        _resolution = Rows.Controls.Cast<Control>().Skip(resolutionStart).Take(resolutionEnd - resolutionStart).ToArray();
        _inputs.AddRange([_file, browse, _mode, _from, _to, add, clear, _conflicts, _choices, _decisionValue]);
        _file.TextChanged += (_, _) =>
        {
            _input = null;
            foreach (Control control in _components.Controls.Cast<Control>().ToArray()) control.Dispose();
            _decisions.Clear();
            InvalidatePlan();
            _status.Text = "Ověřte vybraný soubor.";
        };
        _mode.SelectedIndexChanged += (_, _) => { _decisions.Clear(); InvalidatePlan(); };
        _from.TextChanged += (_, _) => { if (!_sync) InvalidatePlan(); };
        _to.TextChanged += (_, _) => { if (!_sync) InvalidatePlan(); };
        _conflicts.SelectedIndexChanged += (_, _) => SetChoices();
        _confirmed.CheckedChanged += (_, _) => RefreshControls();
        work.Changed += RefreshControls;
        RefreshControls();
    }

    private async void Verify()
    {
        string path = _file.Text;
        _input = null;
        _decisions.Clear();
        foreach (Control existing in _components.Controls.Cast<Control>().ToArray()) existing.Dispose();
        InvalidatePlan();
        _status.Text = "Ověřuji integritu souboru…";
        try
        {
            var result = await _work.Run("Ověření zálohy", token =>
            {
                token.ThrowIfCancellationRequested();
                byte[] bytes = SettingsFiles.ReadBounded(path, BackupLimits.DocumentBytes);
                var document = _adapters.Backup.Validate(bytes);
                token.ThrowIfCancellationRequested();
                return Task.FromResult((bytes, document));
            });
            _input = result.bytes;
            foreach (var component in result.document.Components)
            {
                bool supported = component.Status == BackupComponentStatus.Supported;
                string caption = _componentName(component.Id);
                string text = component.Status switch
                {
                    BackupComponentStatus.UnknownComponent => "Neznámá komponenta",
                    BackupComponentStatus.UnsupportedPayloadVersion => caption + " · nepodporované schéma",
                    _ => caption
                };
                var check = new FluentCheckBox { Name = "RestoreComponent" + component.Id, Tag = component,
                    Text = text, AccessibleName = text, AutoSize = true, Enabled = supported, Checked = supported };
                check.CheckedChanged += (_, _) => { _decisions.Clear(); InvalidatePlan(); };
                _components.Controls.Add(check);
                PaintTree(check, ShellPalette.For(BackColor.GetBrightness() < .5f ? RadimHub.Contracts.HubTheme.Dark : RadimHub.Contracts.HubTheme.Light));
            }
            _status.Text = "Integrita ověřena. Vyberte komponenty a režim obnovy.";
        }
        catch (OperationCanceledException) { _status.Text = "Ověřování bylo zrušeno."; }
        catch (Exception error) when (SettingsFiles.IsExpected(error)) { _status.Text = "Záloha je neplatná, nečitelná nebo nekompatibilní."; }
        RefreshControls();
    }

    private void AddRule()
    {
        try
        {
            var rule = new PathRule(new(_from.Text), new(_to.Text));
            _ = new PathRemapper([.._rules, rule]);
            _rules.Add(rule);
            _sync = true;
            try { _from.Clear(); _to.Clear(); }
            finally { _sync = false; }
            MappingChanged();
        }
        catch (ArgumentException) { _status.Text = "Zadejte dva platné absolutní prefixy bez duplicit."; }
    }

    private void MappingChanged()
    {
        _mapping.Text = _rules.Count == 0 ? "Přemapování cest není zadané." :
            string.Join(Environment.NewLine, _rules.Select(rule => $"{rule.From} → {rule.To}"));
        _decisions.Clear();
        InvalidatePlan();
    }

    private void InvalidatePlan()
    {
        _plan = null;
        _confirmed.Checked = false;
        _preview.Clear();
        _conflicts.Items.Clear();
        SetChoices();
        RefreshControls();
    }

    private string[] Selected() => _components.Controls.OfType<CheckBox>().Where(check => check.Checked &&
        check.Tag is BackupComponent { Status: BackupComponentStatus.Supported })
        .Select(check => ((BackupComponent)check.Tag!).Id).ToArray();

    private async void PreviewPlan() => await BuildPlan();

    private async Task BuildPlan()
    {
        if (_input is not { } input || _work.Busy || _work.Blocked) return;
        string[] selection = Selected();
        var mode = _mode.SelectedIndex == 1 ? RestoreMode.Replace : RestoreMode.Merge;
        var choices = _decisions.Values.ToArray();
        PathRule[] rules = _rules.ToArray();
        InvalidatePlan();
        // Drafts that can be saved are saved now, while writing is allowed, so the plan sees them (SPB-07E.4).
        if (await _adapters.Restore.PrepareAsync(selection) is { } guidance)
        {
            _status.Text = "Náhled nelze připravit. " + guidance;
            RefreshControls();
            return;
        }
        _status.Text = "Připravuji náhled…";
        try
        {
            _plan = await _work.Run("Náhled obnovy", token =>
            {
                token.ThrowIfCancellationRequested();
                var plan = _adapters.Planner.Preview(input, selection, mode, choices, rules);
                token.ThrowIfCancellationRequested();
                return Task.FromResult(plan);
            });
            _preview.Text = string.Join(Environment.NewLine, _plan.Preview.SelectMany(section => section.Changes.Select(change =>
                $"{_componentName(section.ComponentId)} · {ChangeName(change.Kind)} · {change.BeforeName ?? change.AfterName} · {change.ItemId:D}" +
                (change.BeforeName != change.AfterName && change.BeforeName is not null && change.AfterName is not null ? $" → {change.AfterName}" : ""))));
            // What a component's candidate does beyond its item changes (SPB-07D.5.4), one titled block per section.
            var sections = _plan.Preview.Where(section => section.Sections is not null).SelectMany(section => section.Sections!
                .Select(part => $"{_componentName(section.ComponentId)} · {part.Title}:" + Environment.NewLine +
                    string.Join(Environment.NewLine, part.Lines.Select(line => "  • " + line)))).ToArray();
            if (sections.Length > 0)
                _preview.Text = string.Join(Environment.NewLine + Environment.NewLine,
                    new[] { _preview.Text }.Where(text => text.Length > 0).Concat(sections));
            if (_preview.TextLength == 0) _preview.Text = "Výběr neobsahuje žádné položky.";
            _conflicts.Items.AddRange(_plan.Preview.SelectMany(section => section.Conflicts.Select(conflict =>
                new ConflictOption(conflict, _componentName(section.ComponentId)))).ToArray());
            if (_conflicts.Items.Count > 0) _conflicts.SelectedIndex = 0;
            _status.Text = _plan.CanApply ? "Zkontrolujte náhled a potvrďte plán." : "Před obnovou vyřešte všechny konflikty.";
        }
        catch (OperationCanceledException) { _status.Text = "Příprava náhledu byla zrušena."; }
        catch (Exception error) when (SettingsFiles.IsExpected(error)) { _status.Text = "Náhled nelze připravit. Zkontrolujte výběr a stav úložiště."; }
        RefreshControls();
    }

    private static string ChangeName(RestoreChangeKind kind) => kind switch
    {
        RestoreChangeKind.Added => "Přidat", RestoreChangeKind.Changed => "Změnit",
        RestoreChangeKind.Removed => "Odstranit", _ => "Zachovat"
    };

    private void SetChoices()
    {
        _choices.Items.Clear();
        ChoiceOption[] options = (_conflicts.SelectedItem as ConflictOption)?.Conflict.Key.Kind switch
        {
            RestoreConflictKind.Identity => [new("Ponechat místní", RestoreChoice.KeepLocal), new("Použít importované", RestoreChoice.UseIncoming), new("Vytvořit kopii", RestoreChoice.CopyIncoming)],
            RestoreConflictKind.Name when _mode.SelectedIndex == 0 => [new("Ponechat místní", RestoreChoice.KeepLocal), new("Přejmenovat importované", RestoreChoice.RenameIncoming)],
            RestoreConflictKind.Name => [new("Přejmenovat importované", RestoreChoice.RenameIncoming)],
            RestoreConflictKind.Reference => [new("Změnit cíl odkazu", RestoreChoice.RetargetReference)],
            RestoreConflictKind.Path => [new("Přemapovat tuto položku", RestoreChoice.RemapItemPath)],
            _ => []
        };
        _choices.Items.AddRange(options);
        if (options.Length > 0) _choices.SelectedIndex = 0;
    }

    private async void Resolve()
    {
        if (_conflicts.SelectedItem is not ConflictOption conflict || _choices.SelectedItem is not ChoiceOption choice) return;
        string value = _decisionValue.Text.Trim();
        if ((choice.Choice is RestoreChoice.CopyIncoming or RestoreChoice.RenameIncoming) && value.Length == 0)
        {
            _status.Text = "Zadejte nový název.";
            return;
        }
        try
        {
            var key = conflict.Conflict.Key;
            _decisions[key] = choice.Choice switch
            {
                RestoreChoice.CopyIncoming => new(key, choice.Choice, Name: value, Id: Guid.NewGuid()),
                RestoreChoice.RenameIncoming => new(key, choice.Choice, Name: value),
                RestoreChoice.RetargetReference => new(key, choice.Choice, Id: Guid.Parse(value)),
                RestoreChoice.RemapItemPath => new(key, choice.Choice, Path: new(value)),
                _ => new(key, choice.Choice)
            };
            await BuildPlan();
        }
        catch (Exception error) when (error is FormatException or ArgumentException) { _status.Text = "Zadejte platnou hodnotu řešení konfliktu."; }
    }

    private async void Apply()
    {
        if (_plan is not { CanApply: true } plan || !_confirmed.Checked || _work.Busy || _work.Blocked) return;
        string path = _file.Text;
        InvalidatePlan();
        _status.Text = "Probíhá obnova. Při zrušení vyčkám na bezpečné ukončení.";
        var runner = _adapters.Restore;
        // Drafts changed since the preview are saved now, before the restore closes the writers (SPB-07E). If that changes a
        // store of the plan, the restore refuses the plan instead of dropping the change.
        if (await runner.PrepareAsync(plan.Preview.Select(item => item.ComponentId).Distinct().ToArray()) is { } unsaved)
        {
            Report("Obnova se nezahájila, data zůstala beze změny. " + unsaved);
            return;
        }
        // One text for the wizard, the task and the diagnostics: the outcome and what follows from it in this session.
        WorkResult Present(RestoreResult result)
        {
            if (result.Failure is XmlRestoreCatalogMigrationRequiredException)
                return new(WorkState.Failed, "Obnovu modulu Synapse nelze zahájit. Nejdříve otevřete modul Synapse a počkejte, " +
                    "až dokončí migraci katalogu. Potom se vraťte do Nastavení a vytvořte nový náhled obnovy.");
            var presented = RestorePresentation.Outcome(result);
            if (result.Outcome == RestoreOutcome.Committed && runner.RestartsAfterCommit)
                return presented with { Detail = presented.Detail + " RadimNexus se restartuje, aby moduly načetly obnovená data." };
            if (!runner.RestartsAfterCommit) return presented;
            return result.Outcome switch
            {
                RestoreOutcome.Blocked => presented with { Detail = presented.Detail + " Zavřete RadimNexus a spusťte ho znovu, zotavení proběhne při startu." },
                RestoreOutcome.Deferred => presented with { Detail = presented.Detail + " Zavřete RadimNexus i ostatní programy, které mohou používat jeho data, a spusťte ho znovu." },
                _ => presented
            };
        }
        RestoreResult outcome;
        try
        {
            outcome = await _work.Run("Obnovení zálohy", async token =>
            {
                token.ThrowIfCancellationRequested();
                byte[] current = SettingsFiles.ReadBounded(path, BackupLimits.DocumentBytes);
                if (Convert.ToHexString(SHA256.HashData(current)) != plan.BackupHash)
                    throw new RestorePlanChangedException();
                try { return await runner.ApplyAsync(plan, token).ConfigureAwait(false); }
                catch (XmlRestoreCatalogMigrationRequiredException error) { return new(RestoreOutcome.Clean, Failure: error); }
            }, Present, result =>
            {
                // After a commit the restart follows; after a block or deferral this session writes nothing more.
                _work.Blocked = result.RequiresRecovery || result.Outcome == RestoreOutcome.Committed && runner.RestartsAfterCommit;
                if (result.RequiresRecovery) runner.Blocked();
                Report(Present(result).Detail);
            }, RestorePresentation.Canceled, RecoveryLifecycle.ControlOwnerId);
        }
        catch (RestorePlanChangedException) { _input = null; Report("Vstup nebo úložiště se změnilo. Ověřte soubor a vytvořte nový náhled."); return; }
        catch (RestoreEditorsRefusedException refused) { Report(refused.Message); return; }
        catch (OperationCanceledException) { Report(RestorePresentation.Canceled.Detail); return; }
        catch (Exception error) when (SettingsFiles.IsExpected(error)) { Report("Obnovu nebylo možné zahájit."); return; }
        // The control task has ended, so closing the Shell waits on nothing of its own. After a successful close the
        // page is gone and touches nothing.
        if (outcome.Outcome != RestoreOutcome.Committed || !runner.RestartsAfterCommit || await runner.RestartAsync()) return;
        Report("Committed · obnova dokončena, ale RadimNexus se nepodařilo bezpečně zavřít. Další zápisy zůstávají zablokované. " +
            "Zavřete RadimNexus a spusťte ho znovu.");
    }

    private void Report(string message)
    {
        _work.Status = message;
        _work.Notify();
        _status.Text = message;
    }

    private void RefreshControls()
    {
        bool available = !_work.Busy && !_work.Blocked;
        Rows.SuspendLayout();
        try
        {
            foreach (Control row in _scope) row.Visible = _input is not null;
            foreach (Control row in _review) row.Visible = _plan is not null && (!_resolution.Contains(row) || !_plan.CanApply);
        }
        finally { Rows.ResumeLayout(); }
        if (_work.Busy && _work.Status.StartsWith("Čekám", StringComparison.Ordinal)) _status.Text = _work.Status;
        foreach (Control input in _inputs) input.Enabled = available;
        foreach (var item in _components.Controls.OfType<CheckBox>())
            item.Enabled = available && _input is not null && item.Tag is BackupComponent { Status: BackupComponentStatus.Supported };
        _verify.Enabled = available && !string.IsNullOrWhiteSpace(_file.Text);
        _planButton.Enabled = available && _input is not null && Selected().Length > 0 && _from.TextLength == 0 && _to.TextLength == 0;
        _resolve.Enabled = available && _conflicts.Items.Count > 0;
        _confirmed.Enabled = available && _plan?.CanApply == true;
        _apply.Enabled = _confirmed.Enabled && _confirmed.Checked;
        _apply.Visible = _plan is not null;
        _cancel.Enabled = _work.Busy;
        _cancel.Visible = _work.Busy;
    }

    private sealed record ConflictOption(RestoreConflict Conflict, string ComponentName)
    { public override string ToString() => $"{ComponentName} · {Conflict.Description} · {Conflict.Key.ItemId:D}"; }
    private sealed record ChoiceOption(string Text, RestoreChoice Choice)
    { public override string ToString() => Text; }
}
