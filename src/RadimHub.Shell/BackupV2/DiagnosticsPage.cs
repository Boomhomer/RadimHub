using RadimHub.Restore;
using RadimHub.Shell.UI;
using System.Text;

namespace RadimHub.Shell.BackupV2;

internal sealed partial class DiagnosticsPage : V2Page
{
    private readonly HubButton _refresh;
    private readonly V2Context.Reader _reader;
    private readonly RestorePage _restore;
    private readonly Label _status, _journal, _inventory, _space, _jobs;
    internal bool Reading { get; private set; }

    private readonly V2Context _lab;

    internal DiagnosticsPage(V2Context lab, RestorePage restore) : base(lab, "Přehled ochrany dat")
    {
        _lab = lab;
        _reader = new(lab);
        _restore = restore;
        Note("Pouze čtení v testovacím profilu. Samostatná pozorování se mohou lišit. Čas je uveden v UTC.");
        _refresh = Button("refresh", "Obnovit přehled", async () => await ReadAsync());
        _status = Note("Dosud nezjištěno.", "probe");
        _journal = Note("", "journal");
        _inventory = Note("", "inventory");
        _space = Note("", "space");
        _jobs = Note("", "jobs");
        Note("Ukázka neaktivní automatiky • další operace probíhá, přeskočený požadavek nic nezměnil " +
            "(úloha může být vedena jako selhání). Čekání na rozpočet nespouští opakování. " +
            "Nejistý výsledek vyžaduje rozhodnutí. Po žádosti o zrušení vyčkejte na skutečný výsledek.");
        Note("Při odkladu uvolněte doložený konflikt. Další posouzení patří do oprávněného prostředí. " +
            "Při blokaci zastavte zápisy, zachovejte důkazy a vyžádejte odborné posouzení.");
        Note("Dokončení ani ověřený archiv nedokládají současnou obnovitelnost. Pracovní název nedokládá vlastnictví. " +
            "Nezařazené položky mohou být zámky. Inventář neopravňuje k odstranění.");
    }

    internal override void LeavePage()
    {
        _journal.Text = _inventory.Text = _space.Text = _jobs.Text = "";
        _status.Text = "Údaje již nemusí platit. Obnovte přehled.";
    }

    internal async Task ReadAsync()
    {
        if (Reading || Context.Work.Busy || !Visible) return;
        Reading = true;
        bool focused = _refresh.Focused;
        _refresh.Enabled = false;
        LeavePage();
        _status.Text = "Čtu důkazy… Stav zatím nezjištěn.";
        Context.Work.Notify();
        try
        {
            await _restore.Released;
            if (IsDisposed) return;
            var text = await Task.Run(() =>
            {
                var report = _reader.Journal();
                var inventory = _reader.Inventory();
                return (report, inventory,
                    space: SpaceView.Describe(_reader.Index(), _reader.Space(), _reader.Volume(), _lab.SampleEvidence));
            });
            if (IsDisposed) return;
            _jobs.Text = _lab.Jobs();
            _space.Text = text.space;
            _journal.Text = $"Obnova  •  {RestorePage.Utc(text.report.At)}\n" + Describe(text.report.Value);
            _inventory.Text = $"Inventář  •  {RestorePage.Utc(text.inventory.At)}\n" +
                (text.inventory.Value is { } entries ? string.Join("\n", Enum.GetValues<RecoveryArtifactKind>()
                    .Select(k => Category(k) + "  ·  " + entries.Count(e => e == k))) : "Nezjištěno.");
            _status.Text = "Čtení skončilo. Údaje platí jen k okamžiku jednotlivých kontrol.";
        }
        catch (Exception)
        {
            if (!IsDisposed) _status.Text = "Sonda není dostupná. Stav dat nezjištěn.";
        }
        finally
        {
            Reading = false;
            if (!IsDisposed)
            {
                _refresh.Enabled = true;
                if (focused && Visible) _refresh.Focus();
                Context.Work.Notify();
            }
        }
    }

    private static string Category(RecoveryArtifactKind kind) => kind switch
    {
        RecoveryArtifactKind.ActiveEvidence => "Aktivní důkazy",
        RecoveryArtifactKind.Blocked => "Blokované",
        RecoveryArtifactKind.Completed => "Dokončené",
        RecoveryArtifactKind.VerifiedV2Archive => "Ověřené dochované důkazy V2",
        RecoveryArtifactKind.Staging => "Pracovní podle názvu",
        _ => "Nezařazené"
    };

    internal static string Describe(RecoveryReport? report)
    {
        if (report == null) return "Nezjištěno. Nelze bezpečně číst.";
        if (report is { Reason: "Clean", Advice: RecoveryAdvice.None, Operation: null, State: null })
            return "Bez čekající obnovy v této kontrole.";
        var text = new StringBuilder(report.Reason switch
        {
            "SharingViolation" => "Zámek • stav nelze potvrdit, posouzení odloženo.",
            "ArchivedMarker" => "Zůstal ukazatel ověřeného archivu. Nutná odborná kontrola.",
            "EvidenceConflict" => "Rozpor v důkazech • nutná odborná kontrola.",
            "VerifiedRecoveryRequired" => "Je nutné zotavení. Diagnostika je nespouští.",
            _ => "Žurnál nebo ukazatel nelze ověřit. Stav nezjištěn."
        });
        if (report.Operation is Guid id && report.State is JournalState state)
        {
            text.AppendLine().Append(state switch
            {
                JournalState.Committed => "Zapsáno",
                JournalState.RolledBack => "Vráceno zpět",
                JournalState.Blocked => "Blokováno",
                JournalState.RollingBack => "Probíhal návrat",
                _ => "Připraveno"
            }).Append($"  •  operace {id:N}");
        }
        foreach (var s in report.Steps)
            text.AppendLine().Append($"Krok {s.Index + 1}  •  záznam {Phase(s.Recorded)}, záměr {Phase(s.Intent)}, " +
                $"pozorování {Phase(s.Observed)}, ochrana {Proof(s.Protection)}, fyzický stav {Proof(s.Physical)}");
        return text.ToString();
    }

    private static string Proof(ProofStatus proof) => proof switch
    {
        ProofStatus.NotRequired => "nevyžaduje se", ProofStatus.Verified => "ověřeno",
        ProofStatus.Mismatch => "neshoda", _ => "nedoloženo"
    };

    private static string Phase(object? phase) => phase switch
    {
        StepState.Waiting => "čeká", StepState.ApplyIntent => "záměr zápisu", StepState.Applied => "zapsáno",
        StepState.RollbackIntent => "záměr návratu", StepState.Reverted => "vráceno", StepState.Unpublished => "nezveřejněno",
        SwapPhase.Ready => "připraveno", SwapPhase.ProtectIntent => "záměr ochrany", SwapPhase.Protected => "chráněno",
        SwapPhase.PublishIntent => "záměr zveřejnění", SwapPhase.Published => "zveřejněno",
        SwapPhase.WithdrawIntent => "záměr stažení", SwapPhase.Withdrawn => "staženo",
        SwapPhase.ReturnIntent => "záměr vrácení", SwapPhase.Returned => "vráceno", _ => "nedoloženo"
    };
}
