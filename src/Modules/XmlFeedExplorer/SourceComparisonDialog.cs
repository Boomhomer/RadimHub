using RadimHub.XmlFeeds;

namespace RadimHub.Modules.XmlFeedExplorer;

internal static class SourceComparisonDialog
{
    internal static void Show(Control parent, ExplorerOperations operations, Guid feed, long? revision,
        SourceDraft primary, SourceDraft alternative, bool dark)
    {
        using var dialog = ExplorerUi.Dialog(parent, "Struktura alternativního zdroje", new(720, 435));
        dialog.Name = "SourceComparison";
        var description = ExplorerUi.Label($"Primární: {FeedText.ShortLocation(primary.Source)}   ·   Alternativní: {FeedText.ShortLocation(alternative.Source)}");
        var result = new TextBox { Name = "SourceComparisonResult", Dock = DockStyle.Fill, Multiline = true,
            ReadOnly = true, ScrollBars = ScrollBars.Vertical,
            Text = "Kontrola přečte potřebné zdroje do dočasné relace. Schválený snapshot primárního zdroje použije, pokud je dostupný." };
        var buttons = ExplorerUi.Actions();
        var start = ExplorerUi.Button("Porovnat strukturu", "RunSourceComparison", 157, primary: true);
        var close = ExplorerUi.Button("Zavřít", "CloseSourceComparison", 90);
        using var cancellation = new CancellationTokenSource();
        bool running = false;
        start.Click += async (_, _) =>
        {
            if (running) return;
            running = true;
            start.Enabled = false;
            close.Text = "Zrušit kontrolu";
            result.Text = "Ověřuji XML a porovnávám strukturu…";
            try
            {
                var report = await operations.Run("porovnání alternativního zdroje", (scheduler, token) =>
                    Task.Run(() => scheduler.CreateViewer().CompareAlternativeAsync(feed, revision, primary.Source, alternative.Source,
                        primary.Secret, alternative.Secret, token), token), cancellation.Token, error =>
                    error.Message == "DefinitionChanged" ? FeedText.Error(error) : ViewerSection.ViewerError(error));
                result.Text = report.SameContent ? "Shodný obsah · oba zdroje mají stejný hash XML." :
                    report.Changes.Count == 0 ? "Strukturálně kompatibilní · bez zjištěných rozdílů." :
                    $"Zjištěny strukturální rozdíly ({report.Changes.Count:N0}).\r\n" +
                    string.Join("\r\n", report.Changes.Take(12).Select(change =>
                        (change.Uncertain ? "Možný rozdíl" : "Rozdíl") + " · " +
                        MappingPresentation.CanonicalDisplay(change.Before ?? change.After ?? "", namespaced: true)));
                if (!report.SameContent) result.Text += "\r\n\r\nStruktura sama nedokládá shodu sortimentu ani významu dat.";
            }
            catch (OperationCanceledException) { result.Text = "Kontrola byla zrušena."; }
            catch (InvalidOperationException error) { result.Text = "Kontrola nebyla dokončena. " + error.Message; }
            finally { running = false; close.Text = "Zavřít"; }
        };
        close.Click += (_, _) => { if (running) cancellation.Cancel(); else dialog.Close(); };
        dialog.FormClosing += (_, e) => { if (running) { e.Cancel = true; cancellation.Cancel(); } };
        buttons.Controls.AddRange([start, close]);
        dialog.Controls.Add(ExplorerUi.Rows((description, false), (result, true), (buttons, false)));
        ExplorerUi.Theme(dialog, dark);
        dialog.ShowDialog(parent);
    }
}
