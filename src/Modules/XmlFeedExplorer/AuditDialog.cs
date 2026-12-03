using RadimHub.XmlFeeds;

namespace RadimHub.Modules.XmlFeedExplorer;

internal static class AuditDialog
{
    public static void Attempt(Control owner, bool dark, UpdateAttempt attempt)
    {
        var lines = new Dictionary<string, string?>
        {
            ["Feed"] = attempt.Feed.ToString(),
            ["Pokus"] = attempt.Id.ToString(),
            ["Požadavek"] = attempt.RequestId?.ToString(),
            ["Operace"] = FeedText.Operation(attempt.Operation),
            ["Výsledek"] = FeedText.AttemptState(attempt),
            ["Diagnostika"] = FeedText.Diagnostic(attempt.Diagnostic),
            ["Diagnostický kód"] = UpdateDiagnostics.SafeCode(attempt.Diagnostic),
            ["Fáze chyby"] = FeedText.Phase(attempt.FailurePhase ?? UpdateDiagnostics.Phase(attempt.Diagnostic)),
            ["Typ výjimky"] = UpdateDiagnostics.SafeExceptionType(attempt.ExceptionType),
            ["Zahájení"] = FeedText.Date(attempt.Started),
            ["Dokončení"] = FeedText.Date(attempt.Ended),
            ["Kontrola zdroje"] = FeedText.Date(attempt.CheckedAt),
            ["Zdroj"] = attempt.Source?.ToString(),
            ["Velikost XML"] = attempt.Hash is null ? null : FeedText.Bytes(attempt.Bytes),
            ["SHA-256"] = Hash(attempt.Hash),
            ["Akvizice"] = attempt.Acquisition?.ToString(),
            ["Předchozí generace"] = attempt.Previous?.ToString(),
            ["Kandidátní generace"] = attempt.Candidate?.ToString(),
            ["Výsledná generace"] = attempt.ResultGeneration?.ToString(),
            ["Revize mapování"] = attempt.Mapping?.ToString(),
            ["Strategie"] = attempt.Strategy switch { UpdateStrategy.Skip => "Bez vytvoření indexu", UpdateStrategy.Incremental => "Přírůstková", UpdateStrategy.Full => "Úplná", _ => null },
            ["Záznamy"] = attempt.Changes is { } changes
                ? $"Beze změny {changes.Unchanged:N0}, změněno {changes.Modified:N0}, přidáno {changes.Added:N0}, odebráno {changes.Removed:N0}, přesunuto {changes.Moved:N0}"
                : null,
            ["Problematická pole"] = attempt.Fields?.Length.ToString("N0"),
            ["Překročení limitu (UTF-16)"] = attempt.Overflow is {Length:>0} overflow
                ? string.Join(Environment.NewLine, overflow.Select(item => $"{item.FieldId} · {item.Count:N0} · limit {item.Limit:N0} · délka {(item.First?.Partial==true?"nejméně ":"")}{item.Maximum:N0}"))
                : null,
            ["Úklid"] = FeedText.Diagnostic(attempt.Cleanup),
            ["Kód úklidu"] = UpdateDiagnostics.SafeCode(attempt.Cleanup)
        };
        Show(owner, dark, "Podrobnosti aktualizace", lines,"UpdateAttemptDetails");
    }

    public static string? Hash(string? hash) => hash is { Length: 64 } && hash.All(Uri.IsHexDigit) ? hash : null;

    public static void Show(Control owner, bool dark, string title, IReadOnlyDictionary<string, string?> lines,string? name=null)
    {
        using var dialog = ExplorerUi.Dialog(owner, title, new(710, 494));
        if(name!=null) dialog.Name=name;
        var fields = ExplorerUi.FormFields();
        var report = lines.Where(item => item.Value is not null).ToArray();
        foreach (var item in report)
        {
            var label=ExplorerUi.Label(item.Value!);
            fields.SizeChanged+=(_,_)=>label.MaximumSize=new(Math.Max(100,fields.ClientSize.Width-fields.LogicalToDeviceUnits(200)),0);
            ExplorerUi.Field(fields,item.Key,label);
        }
        var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
        scroll.Controls.Add(fields);
        var actions = ExplorerUi.Actions();
        var copy = ExplorerUi.Button("Kopírovat diagnostiku", "CopyDiagnostics", 165, primary: true);
        var close = ExplorerUi.Button("Zavřít", "CloseDiagnostics", 84);
        close.DialogResult = DialogResult.Cancel;
        copy.Click += (_, _) =>
        {
            try { Clipboard.SetText(string.Join(Environment.NewLine, report.Select(item => $"{item.Key}\t{item.Value}"))); }
            catch (System.Runtime.InteropServices.ExternalException)
            { MessageBox.Show(dialog, "Schránku právě používá jiná aplikace.", title, MessageBoxButtons.OK, MessageBoxIcon.Information); }
        };
        actions.Controls.AddRange([copy, close]);
        dialog.Controls.Add(ExplorerUi.Rows((scroll, true), (actions, false)));
        dialog.CancelButton = close;
        ExplorerUi.Theme(dialog, dark);
        dialog.ShowDialog(owner);
    }
}
