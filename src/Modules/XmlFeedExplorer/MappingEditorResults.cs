using System.Globalization;
using RadimHub.Controls;
using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;
using static RadimHub.Modules.XmlFeedExplorer.MappingPresentation;

namespace RadimHub.Modules.XmlFeedExplorer;

internal sealed partial class MappingEditor
{
    private readonly NumericUpDown _firstRecord = Numeric("MappingPreviewOrdinal", 1, 1, int.MaxValue);
    private readonly NumericUpDown _recordCount = Numeric("MappingPreviewCount", 3, 1, FeedMapping.EditorPreviewLimit);
    private readonly FluentButton _preview = MappingButton("Zobrazit vzorky", "MappingRunPreview", 125);
    private readonly Label _previewNote = ExplorerUi.Label("Vyberte záznamy pro omezený náhled skutečných hodnot.");
    private readonly FluentComboBox _comparisonSource = ExplorerUi.Choice("MappingHistoryBase", "Struktura k porovnání");
    private readonly Label _changesStatus = ExplorerUi.Label("Vyberte dřívější strukturu a porovnejte ji s otevřeným snapshotem.");
    private ExplorerGrid<PreviewRow> _previewRows = null!;
    private ExplorerGrid<ChangeRow> _changes = null!;
    private CancellationTokenSource? _previewCancellation;
    private long _previewVersion;
    private const string PreviewNote = "Náhled ověřuje vybrané záznamy a neprokazuje globální jedinečnost klíče.";

    private sealed record PreviewRow(Guid Id, long Ordinal, string Name, FieldValues Values, string Transformations,
        ProductParameterValue? Parameter=null);
    private sealed record ChangeRow(Guid Id, SchemaChange Change, string Path, string Affected);

    private Control PreviewView()
    {
        _previewRows = new("MappingPreviewRows", "Původní a namapované hodnoty", r => r.Id,
        [
            new("Záznam", 84, r => r.Ordinal.ToString(CultureInfo.CurrentCulture), r => r.Ordinal),
            new("Pole", 155, r => r.Name), new("Původní XML", 227, r => PreviewValue(r.Values.Original)),
            new("Výsledek", 183, r => UnitPreview(r.Values)+(r is { Parameter.Unit.Length: > 0, Values.UnitValues: null } &&
                r.Values.Interpreted.Length>0?" "+r.Parameter.Unit:"")),
            new("Transformace", 178, r => r.Transformations),
            new("Diagnostika / původ", 265, r => PreviewDiagnostics(r.Values)+
                (r.Parameter?.Issues.Contains("ParameterUnitUnverified")==true ? " · Jednotka bez normalizace" : ""))
        ]);
        _previewRows.MultiSelect = false;
        _previewRows.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex >= 0 && _previewRows.TryItemAt(e.RowIndex, out var row)) PreviewDetail(row);
        };
        _firstRecord.Width = 88;
        _recordCount.Width = 56;
        _preview.Click += (_, _) => Start(Preview);
        var actions = ExplorerUi.Actions();
        actions.Controls.AddRange([ExplorerUi.Label("Od záznamu"), _firstRecord, ExplorerUi.Label("Počet"), _recordCount, _preview]);
        Action(actions, "‹ Předchozí", "MappingPreviewPrevious", 89, () => NavigatePreview(-1));
        Action(actions, "Další ›", "MappingPreviewNext", 70, () => NavigatePreview(1));
        Action(actions, "Detail hodnot", "MappingPreviewDetail", 101, () =>
        {
            if (_previewRows.SelectedItems.FirstOrDefault() is { } row) PreviewDetail(row);
        });
        _firstRecord.ValueChanged += (_, _) => { ResetPreview(); UpdateControls(); };
        _recordCount.ValueChanged += (_, _) => { ResetPreview(); UpdateControls(); };
        return ExplorerUi.Rows((actions, false), (_previewRows, true), (_previewNote, false));
    }

    private void NavigatePreview(int direction)
    {
        if (!_preview.Enabled) return;
        long max = _paths.GetValueOrDefault(_recordPath)?.Occurrences ?? 1;
        var position = Math.Clamp(_firstRecord.Value + direction * _recordCount.Value, 1, Math.Min(max, _firstRecord.Maximum));
        if (position == _firstRecord.Value) return;
        _firstRecord.Value = position;
        Start(Preview);
    }

    private async Task Preview(CancellationToken request)
    {
        if (_structure is not { } profile || SelectedSnapshot is not { } snapshot || !_paths.TryGetValue(_recordPath, out var record) ||
            _firstRecord.Value > record.Occurrences || _bindings.Count == 0)
        {
            _status.Text = "Vyberte analyzovaný snapshot, platnou záznamovou cestu a pořadí záznamu. Přidejte alespoň jednu vazbu.";
            return;
        }
        ResetPreview();
        long version = _previewVersion;
        var plan = Plan();
        Guid[] keys = _keys;
        long first = (long)_firstRecord.Value;
        int count = (int)Math.Min(_recordCount.Value, record.Occurrences - first + 1);
        long[] positions = Enumerable.Range(0, count).Select(i => first + i).ToArray();
        var scheduler = _operations.Scheduler ?? throw new InvalidOperationException("CatalogNotReady");
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(request);
        _previewCancellation = cancellation;
        _status.Text = "Worker načítá požadované záznamy ze snapshotu…";
        _previewNote.Text = "Náhled se zpracovává.";
        try
        {
            var preview = await Task.Run(() => scheduler.CreateMapping().PreviewEditorAsync(_feed.Id, snapshot.Id, profile.Id, plan, keys, positions,
                cancellation.Token), cancellation.Token);
            cancellation.Token.ThrowIfCancellationRequested();
            if (version != _previewVersion) return;
            var bindings = plan.Fields.ToDictionary(b => b.FieldId);
            var parameterPaths=MappingRules.ParameterPaths(plan);
            var rows = new List<PreviewRow>();
            foreach (var sample in preview.Records)
            {
                foreach (var value in sample.Record.Fields)
                {
                    var field = bindings[value.FieldId];
                    if(field.Parameters is { } parameters && value.Parameters is { } mapped)
                    {
                        for(int i=0;i<parameters.Length;i++)
                        {
                            var parameter=parameters[i];
                            var data=ProductParameterLimits.Describe(parameter,parameterPaths[parameter.Binding.FieldId],mapped[i]);
                            rows.Add(new(Guid.NewGuid(),sample.Record.Occurrence,parameter.Binding.Name,mapped[i],
                                string.Join(" → ",(parameter.Binding.Transforms??[]).Select(t=>TransformName(t.Kind))),data));
                        }
                        continue;
                    }
                    var transforms = (field.Transforms ?? []).Select(t => TransformName(t.Kind)).ToArray();
                    rows.Add(new(Guid.NewGuid(), sample.Record.Occurrence, FieldName(field.FieldId), value,
                        field.Normalization!=null?"Normalizace jednotek":
                        transforms.Length > 0 ? string.Join(" → ", transforms) : "—"));
                }
            }
            _previewRows.SetRows(rows.ToArray());
            if (rows.Count > 0) _previewRows.SelectId(rows[0].Id);
            _verified = preview.Complete;
            _previewProof = preview.Proof;
            _previewNote.Text = !preview.Complete ? "Náhled je neúplný, některé požadované záznamy chybí." :
                preview.KeyIssues.Count > 0 ? string.Join(" · ", preview.KeyIssues.Take(2).Select(KeyIssueText)) :
                preview.Proof==null?"Některé hodnoty mají chybu interpretace. Opravte vazbu a spusťte nový náhled.":PreviewNote;
            var parameterIssues=rows.Where(r=>r.Parameter?.Issues.Length>0).ToArray();
            if(parameterIssues.Length!=0)
                _previewNote.Text += $" · Produktové parametry s diagnostikou: {parameterIssues.Length:N0} hodnot v {parameterIssues.Select(r=>r.Ordinal).Distinct().Count():N0} záznamech.";
            int omitted=preview.Records.Sum(record=>record.Record.Fields.Sum(IndexExtraction.CountOmittedValues));
            if (omitted>0) _previewNote.Text += $" · Překročení limitu, vynechané hodnoty: {omitted:N0}.";
            _status.Text = $"Náhled {preview.Records.Count} záznamů · snapshot {snapshot.Hash[..12]}";
            UpdateControls();
        }
        catch (OperationCanceledException) when (version != _previewVersion) { }
        catch (Exception) when (version != _previewVersion) { }
        catch
        {
            _previewNote.Text = "Náhled se nedokončil. Výsledky nebyly ověřeny.";
            throw;
        }
        finally { _previewCancellation = null; }
    }

    private static string KeyIssueText(PreviewKeyIssue issue) => issue.DuplicateOf is long first
        ? $"Duplicitní klíč v ukázce u záznamů {first} a {issue.Record}"
        : $"Záznam {issue.Record} · původní hodnota klíče chybí, je prázdná nebo vícehodnotová";

    private void ResetPreview()
    {
        _previewVersion++;
        _previewCancellation?.Cancel();
        _previewRows.SetRows([]);
        _verified = false;
        _previewProof = null;
        _previewNote.Text = "Spusťte náhled pro zvolený snapshot a aktuální vazby.";
    }

    private static string PreviewValue(string[] values)
    {
        if (values.Length == 0) return "— chybí";
        string shown = string.Join("  |  ", values.Take(3).Select(v => v.Length == 0 ? "(prázdná)" :
            v.Length > 110 ? v[..110] + "…" : v));
        return values.Length > 3 ? shown + $"  + {values.Length - 3}" : shown;
    }

    private static string UnitPreview(FieldValues values)
    {
        if(values.UnitValues is not {Length:>0} normalized) return PreviewValue(values.Interpreted);
        var output=normalized.Where(p=>p.ResultIndex!=null)
            .Select(p=>values.Interpreted[p.ResultIndex!.Value]+" "+UnitPresentation.Symbol(p.TargetUnit)).ToArray();
        return PreviewValue(output);
    }

    private static string PreviewDiagnostics(FieldValues values)
    {
        var proofs=values.UnitValues?.OrderBy(p=>p.ResultIndex.HasValue).Take(2).ToArray()??[];
        return string.Join(" · ",values.Issues.Where(i=>proofs.All(p=>p.Issue!=i)).Select(Diagnostic)
            .Concat(proofs.Select(UnitPresentation.Explain)));
    }

    private void PreviewDetail(PreviewRow row)
    {
        using var dialog = ExplorerUi.Dialog(this, $"Záznam {row.Ordinal} · {row.Name}", new(900, 470));
        dialog.Name = "MappingPreviewDetailDialog";
        string Full(string[] values) => values.Length == 0 ? "— chybí" :
            string.Join(Environment.NewLine, values.Select((x, i) => $"{i + 1}. {(x.Length == 0 ? "(prázdná)" : x)}"));
        var original = ValueBox("MappingOriginalValues", Full(row.Values.Original));
        var interpreted = ValueBox("MappingInterpretedValues",row.Values.UnitValues is {Length:>0} proofs
            ?string.Join(Environment.NewLine,proofs.Select(p=>$"{p.OriginalIndex+1}. "+
                (p.ResultIndex is int i?row.Values.Interpreted[i]+" "+UnitPresentation.Symbol(p.TargetUnit):"— bez výsledku")+
                Environment.NewLine+UnitPresentation.Explain(p)+Environment.NewLine))
            :Full(row.Values.Interpreted));
        var side = new SplitContainer { Dock = DockStyle.Fill, Size = new(866, 420), SplitterDistance = 430 };
        side.Panel1.Controls.Add(ExplorerUi.Rows((ExplorerUi.Label("Původní hodnoty XML"), false), (original, true)));
        side.Panel2.Controls.Add(ExplorerUi.Rows((ExplorerUi.Label("Výsledek mapování"), false), (interpreted, true)));
        var close = ExplorerUi.Actions();
        Action(close, "Zavřít", "MappingPreviewDetailClose", 78, dialog.Close);
        var explained = row.Values.UnitValues?.Select(p => p.Issue).ToHashSet() ?? [];
        string diagnostics = string.Join(" · ", row.Values.Issues.Where(i => !explained.Contains(i)).Select(Diagnostic));
        var operations = _bindings.GetValueOrDefault(row.Values.FieldId)?.Transforms ??
            _bindings.Values.SelectMany(b=>b.Parameters??[]).FirstOrDefault(p=>p.Binding.FieldId==row.Values.FieldId)?.Binding.Transforms ?? [];
        string operationLabel = row.Values.UnitValues!=null ? "Textové transformace" : "Transformace";
        var info = ExplorerUi.Label($"{operationLabel} · {(operations.Length > 0 ? string.Join(" → ", operations.Select(TransformCaption)) : "žádné")}" +
            (diagnostics.Length > 0 ? "\n" + diagnostics : "")+
            (row.Parameter is not { } parameter ? "" : "\n" + PrettyCanonical(parameter.Path) +
                (parameter.Unit.Length>0 ? " · " + parameter.Unit : "") +
                (parameter.Issues.Contains("ParameterUnitUnverified") ? " · Jednotka bez normalizace" : "")));
        info.MaximumSize = new(838, 0);
        dialog.Controls.Add(ExplorerUi.Rows((ExplorerUi.Label($"Záznam {row.Ordinal} · {row.Name}"), false), (info, false), (side, true), (close, false)));
        dialog.ActiveControl = close.Controls[0];
        ExplorerUi.Theme(dialog, _dark);
        dialog.ShowDialog(this);
    }

    private static TextBox ValueBox(string name, string value) => new()
    {
        Dock = DockStyle.Fill, Name = name, ReadOnly = true, Multiline = true, ScrollBars = ScrollBars.Both, Text = value
    };

    private Control HistoryView()
    {
        _changes = new("MappingStructuralChanges", "Změněné cesty a dotčené vazby", x => x.Id,
        [
            new("Nález", 196, r => Diagnostic(r.Change.Reason)),
            new("Závažnost", 165, r => SeverityName(r.Change.Severity)),
            new("Cesta", 306, r => r.Path),
            new("Násobnost", 141, r => r.Change.Cardinality is { } c ? $"{c.PreviousMinimum}–{c.PreviousMaximum} → {c.CurrentMinimum}–{c.CurrentMaximum}" : "—"),
            new("Dotčené vazby", 245, r => r.Affected)
        ]);
        _changes.MultiSelect = false;
        _comparisonSource.SelectedIndexChanged += (_, _) => ClearChanges();
        var actions = ExplorerUi.Actions();
        Action(actions, "Porovnat se snapshotem", "MappingCompareStructures", 175, () => Start(Compare), primary: true);
        Action(actions, "Detail změny", "MappingChangeDetail", 106, ShowChange);
        _changes.CellDoubleClick += (_, e) => { if (e.RowIndex >= 0) ShowChange(); };
        return ExplorerUi.Rows((_comparisonSource, false), (actions, false), (_changes, true), (_changesStatus, false));
    }

    private void SetHistory(MappingStructureEntry[] history)
    {
        Guid? selected = (_comparisonSource.SelectedItem as Option<Guid>)?.Value;
        var signed = (_readOnly ? _revision : _baseline ?? _revision)?.Evidence;
        var items = new List<Option<Guid>>();
        if (signed != null) items.Add(new(signed.StructureId, $"Struktura potvrzené revize · {signed.Hash[..12]}"));
        items.AddRange(history.Where(h => h.Id != signed?.StructureId).Select(h =>
            new Option<Guid>(h.Id, $"{FeedText.Date(h.Created)} · {h.Hash[..12]}")));
        _comparisonSource.Items.Clear();
        _comparisonSource.Items.AddRange(items.ToArray());
        if (items.Count > 0) _comparisonSource.SelectedIndex = Math.Max(0, items.FindIndex(o => o.Value == selected));
    }

    private void ClearChanges()
    {
        _changes.SetRows([]);
        _changesStatus.Text = "Vyberte výchozí strukturu a porovnejte ji s otevřeným snapshotem.";
    }

    private async Task Compare(CancellationToken token)
    {
        if (_structure is not { } current || _comparisonSource.SelectedItem is not Option<Guid> before)
        {
            _changesStatus.Text = "Porovnání vyžaduje analyzovaný snapshot a dříve zaznamenanou strukturu.";
            return;
        }
        var revision = _readOnly ? _revision : _baseline ?? _revision;
        _changesStatus.Text = "Porovnávám struktury…";
        var comparison = await _operations.Read(c =>
        {
            var previous = c.ReadMappingStructure(before.Value);
            return SchemaDiff.Compare(previous, current, revision);
        });
        token.ThrowIfCancellationRequested();
        if (!ReferenceEquals(current, _structure) || (_comparisonSource.SelectedItem as Option<Guid>)?.Value != before.Value) return;
        _changes.SetRows(comparison.Changes.OrderByDescending(c => c.Severity).Select(c =>
        {
            string path = DisplayPath(c.After ?? c.Before ?? "");
            if (c.After != null && c.Before != null && c.After != c.Before) path = $"{DisplayPath(c.Before)} → {path}";
            return new ChangeRow(Guid.NewGuid(), c, path, c.Fields.Length > 0 ? string.Join(", ", c.Fields.Select(FieldName)) : "—");
        }).ToArray());
        var severity = comparison.Changes.Length == 0 ? Severity.Information : comparison.Changes.Max(c => c.Severity);
        _changesStatus.Text = $"{comparison.Changes.Length:N0} strukturálních rozdílů · {SeverityName(severity)}" +
            (revision != null ? $" · vazby revize r{revision.Number}" : " · bez uložené mapovací revize");
    }

    private static string SeverityName(Severity value) => value switch
    {
        Severity.Incompatible => "Nekompatibilní", Severity.Review => "Vyžaduje kontrolu",
        Severity.Warning => "Upozornění", _ => "Informace"
    };

    private void ShowChange()
    {
        if (_changes.SelectedItems.FirstOrDefault() is not { } row) return;
        using var dialog = ExplorerUi.Dialog(this, Diagnostic(row.Change.Reason), new(815, 445));
        var form = ExplorerUi.FormFields();
        ExplorerUi.Field(form, "Dřívější cesta", ValueBox("MappingBeforePath", row.Change.Before ?? "—"));
        ExplorerUi.Field(form, "Aktuální cesta", ValueBox("MappingAfterPath", row.Change.After ?? "—"));
        ExplorerUi.Field(form, "Dotčené vazby", ValueBox("MappingAffectedBindings", row.Affected));
        var close = ExplorerUi.Actions();
        Action(close, "Zavřít", "MappingCloseChange", 81, dialog.Close);
        dialog.Controls.Add(ExplorerUi.Rows((form, true), (ExplorerUi.Label(row.Change.Uncertain
            ? "Zjištění má omezenou oporu ve strukturálních statistikách." : SeverityName(row.Change.Severity)), false), (close, false)));
        ExplorerUi.Theme(dialog, _dark);
        dialog.ShowDialog(this);
    }

    private void ThemeSourceAndResults(bool dark)
    {
        var colors = ControlTokens.For(dark);
        _xmlTree.UseTheme(dark);
        _status.ForeColor = colors.Muted;
        _dropHint.ForeColor = colors.Muted;
        _suggestions.UseTheme(dark);
        _previewRows.UseTheme(dark);
        _changes.UseTheme(dark);
    }
}
