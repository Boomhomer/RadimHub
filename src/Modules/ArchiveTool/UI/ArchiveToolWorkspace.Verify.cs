using System.Diagnostics;
using RadimHub.ArchiveProcessing;
using RadimHub.Controls;
using RadimHub.Modules.ArchiveTool.Data;

namespace RadimHub.Modules.ArchiveTool.UI;

internal sealed partial class ArchiveToolWorkspace
{
    private readonly List<string> _verifyInputs = [];
    /// <summary>The last result of an archive in the list; an added archive waits.</summary>
    private readonly Dictionary<string, (bool Ok, string Summary)> _verified = new(StringComparer.OrdinalIgnoreCase);
    private readonly ArchiveTable _verifyTable = new("SingularityVerifyList", "Archivy k ověření", false, false,
        new("Archiv", 150, 3), new("Velikost", 100, Right: true, Tone: Tone.Muted), new("Stav", 136, State: true), new("Podrobnosti", 130, 5, Tone: Tone.Muted, Details: true))
    {
        PromptTitle = "Přetáhněte sem archivy ZIP",
        PromptNote = "Ověření nic nezapisuje na disk.",
        More = "Další archivy ZIP sem můžete přetáhnout.",
        PromptButtons = [new("SingularityVerAddFirst", "Přidat archivy…", ArchiveIcons.AddArchives)]
    };
    private readonly IconButton _verAdd = new("SingularityVerAdd", "Přidat", ArchiveIcons.AddArchives) { KeepCaption = true };
    private readonly IconButton _verRemove = new("SingularityVerRemove", "Odebrat", ArchiveIcons.Remove);
    private readonly IconButton _verClear = new("SingularityVerClear", "Vyprázdnit", ArchiveIcons.Clear);
    private const string VerifyNote = "Kontroluje strukturu, délky a CRC32 bez zápisu na disk. Nejde o důkaz pravosti archivu.";
    private const string VerifyTip = "Ověření kontroluje strukturu ZIP/ZIP64, rozbalené délky a CRC32 všech položek bez zápisu na disk. CRC32 není kryptografická autenticita ani striktní bitová validace read-ahead okna Deflate (.NET 10).";

    private void BuildVerifyPage()
    {
        _verifyPage = new ArchivePage("SingularityVer", "Ověřit", _verifyTable,
            new("SingularityVerifyRun", "Ověřit integritu", ArchiveIcons.Verify), [_verAdd, _verRemove, _verClear], null).Finish();

        _verAdd.Click += (_, _) => AddVerifyInputs(PickArchives("Vybrat ZIP archivy k ověření"));
        _verifyTable.PromptButtons[0].Click += (_, _) => AddVerifyInputs(PickArchives("Vybrat ZIP archivy k ověření"));
        _verifyTable.List.SelectedIndexChanged += (_, _) => UpdateActionButtons();
        _verRemove.Click += (_, _) => { RemoveSelected(_verifyTable, _verifyInputs); RefreshVerifyUi(); };
        _verClear.Click += (_, _) => { _verifyInputs.Clear(); _verified.Clear(); RefreshVerifyUi(); };
        _verifyPage.Main.Click += (_, _) => _ = RunVerifyAsync();
        AcceptDrop(_verifyPage, data =>
        {
            var (archives, rejected) = DroppedArchives(data);
            if (archives.Length > 0) AddVerifyInputs(archives);
            ShowRejected(_verifyPage.Card, rejected);
        });
    }

    internal void AddVerifyInputs(IEnumerable<string> paths)
    {
        AddPaths(_verifyInputs, paths);
        RefreshVerifyUi();
    }

    private void RefreshVerifyUi()
    {
        ShowVerifyRows();
        _verifyPage.Subtitle = _verifyInputs.Count == 0 ? "žádné archivy" : Czech.Archives(_verifyInputs.Count);
        UpdateActionButtons();
        _verifyPage.Card.Show(new(CardState.Idle, _verifyInputs.Count == 0 ? "Zatím není co ověřit" : $"K ověření {Czech.Archives(_verifyInputs.Count)}", VerifyNote, ArchiveIcons.Verify) { Tip = VerifyTip });
    }

    private void ShowVerifyRows() => _verifyTable.SetRows(_verifyInputs.Select(p =>
    {
        bool exists = File.Exists(p), known = _verified.TryGetValue(p, out var result);
        bool cancelled = known && !result.Ok && result.Summary.StartsWith("Zrušeno", StringComparison.OrdinalIgnoreCase);
        (string state, Tone tone, string icon) = known
            ? result.Ok ? ("Ověřeno", Tone.Done, ArchiveIcons.Done) : cancelled ? ("Zrušeno", Tone.Muted, ArchiveIcons.Cancelled) : ("Selhalo", Tone.Error, ArchiveIcons.Failed)
            : exists ? ("Čeká na ověření", Tone.Muted, ArchiveIcons.Unverified) : ("Chybí", Tone.Error, ArchiveIcons.Failed);
        string summary = !known ? "" : result.Ok ? result.Summary.Replace("OK · ", "") : result.Summary;
        return new ListViewItem([Path.GetFileName(p), exists ? ArchiveNaming.FormatBytes(new FileInfo(p).Length) : "—", state, summary])
        { ToolTipText = summary.Length == 0 ? p : $"{p}\n{summary}", Tag = new RowLook(ArchiveIcons.Archive, State: tone, StateIcon: icon) };
    }));

    internal async Task<List<(string Archive, bool Ok, string Summary)>> RunVerifyAsync()
    {
        var results = new List<(string Archive, bool Ok, string Summary)>();
        if (_running || _verifyInputs.Count == 0) return results;
        var targets = _verifyInputs.ToArray();

        var ran = await RunJobAsync("Ověření integrity ZIP", 0, (ct, report) =>
        {
            var list = new List<(string Archive, bool Ok, string Summary)>();
            for (int i = 0; i < targets.Length; i++)
            {
                string arch = targets[i];
                if (ct.IsCancellationRequested)
                {
                    list.Add((arch, false, "Zrušeno uživatelem."));
                    continue;
                }
                var sw = Stopwatch.StartNew();
                try
                {
                    PrepareDelayHook?.Invoke(arch, ct);
                    ct.ThrowIfCancellationRequested();
                    using var session = ZipSession.Open(arch, token: ct);
                    var v = session.Verify(u => report(u.Phase, u.Bytes, u.Entries, $"Archiv {i + 1}/{targets.Length}"), ct);
                    list.Add((arch, true, $"OK · {Czech.Items(v.Entries)} · {ArchiveNaming.FormatBytes(v.Bytes)} · {sw.Elapsed.TotalSeconds:0.##} s (CRC32 a délky ověřeny)"));
                }
                catch (ArchiveError ex)
                {
                    list.Add((arch, false, $"ODMÍTNUTO ({ArchiveNaming.ProblemLabel(ex.Reason)}): {ex.Message}"));
                }
                catch (OperationCanceledException)
                {
                    list.Add((arch, false, "Zrušeno uživatelem."));
                }
                catch (Exception ex)
                {
                    list.Add((arch, false, $"CHYBA I/O: {ex.Message}"));
                }
            }
            return list;
        }, ClassifyVerifyResults, owner: _verifyPage);

        if (ran == null) return results; // the card already says why
        results.AddRange(ran);
        foreach (var (arch, isOk, summary) in results) _verified[arch] = (isOk, summary);
        ShowVerifyRows();
        UpdateActionButtons();

        int ok = results.Count(r => r.Ok), cancelled = results.Count(r => !r.Ok && r.Summary.StartsWith("Zrušeno", StringComparison.OrdinalIgnoreCase));
        var state = ok == results.Count ? CardState.Done : cancelled == results.Count ? CardState.Cancelled : ok == 0 && cancelled == 0 ? CardState.Failed : CardState.Partial;
        _verifyPage.Card.Show(new(state, $"Ověřeno bez chyby: {ok} {Czech.From(results.Count)}", VerifyNote, ArchiveIcons.Verify)
        {
            Tip = VerifyTip,
            Lines = [.. results.Where(r => !r.Ok).Select(r => r.Summary.StartsWith("Zrušeno", StringComparison.OrdinalIgnoreCase)
                ? new CardLine($"{Path.GetFileName(r.Archive)}: {r.Summary}", ArchiveIcons.Cancelled)
                : new CardLine($"{Path.GetFileName(r.Archive)}: {r.Summary}", ArchiveIcons.Failed, Tone.Error))]
        });
        return results;
    }
}
