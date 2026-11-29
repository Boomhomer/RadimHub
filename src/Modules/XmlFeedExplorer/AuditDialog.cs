using RadimHub.XmlFeeds;

namespace RadimHub.Modules.XmlFeedExplorer;

internal static class AuditDialog
{
    public static void Attempt(Control owner, bool dark, string feedName, UpdateAttempt attempt, IReadOnlyList<Source>? sources = null)
    {
        var used = sources?.FirstOrDefault(source => source.Id == attempt.Source);
        var lines = new Dictionary<string, string?>
        {
            ["Feed"] = feedName,
            ["Pokus"] = attempt.Id.ToString(),
            ["Operace"] = FeedText.Operation(attempt.Operation),
            ["Výsledek"] = FeedText.State(attempt.State),
            ["Zahájení"] = FeedText.Date(attempt.Started),
            ["Dokončení"] = FeedText.Date(attempt.Ended),
            ["Kontrola zdroje"] = FeedText.Date(attempt.CheckedAt),
            ["Zdroj"] = used is null ? attempt.Source?.ToString() : FeedText.Location(used),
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
            ["Diagnostika"] = FeedText.Diagnostic(attempt.Diagnostic),
            ["Problematická pole"] = attempt.Fields?.Length.ToString("N0"),
            ["Úklid"] = FeedText.Diagnostic(attempt.Cleanup)
        };
        Show(owner, dark, "Podrobnosti aktualizace", lines);
    }

    public static string? Hash(string? hash) => hash is { Length: 64 } && hash.All(Uri.IsHexDigit) ? hash : null;

    public static void Show(Control owner, bool dark, string title, IReadOnlyDictionary<string, string?> lines)
    {
        using var dialog = ExplorerUi.Dialog(owner, title, new(710, 494));
        var fields = ExplorerUi.FormFields();
        var report = lines.Where(item => item.Value is not null).ToArray();
        foreach (var item in report) ExplorerUi.Field(fields, item.Key, ExplorerUi.Label(item.Value!));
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
