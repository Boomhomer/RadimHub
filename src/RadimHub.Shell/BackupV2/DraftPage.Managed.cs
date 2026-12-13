using System.Text;
using RadimHub.Backup;
using RadimHub.Controls;
using RadimHub.Shell.UI;
using RadimHub.Restore;
using M = RadimHub.Shell.BackupV2.ManagedAction;

namespace RadimHub.Shell.BackupV2;

internal sealed partial class DraftPage
{
    internal sealed record Command(string Caption, ManagedRequest Request, string Impact)
    {
        public override string ToString() => Caption;
    }

    private FluentComboBox? _commands;
    private FluentCheckBox _active = null!, _simulate = null!, _consent = null!;
    private HubButton _execute = null!;
    private Label _impact = null!, _evidence = null!, _terminal = null!;
    private ManagedRequest? _pending;

    private void InitManaged()
    {
        _active = Option("enabledPlan", Context.Live ? "Povolit automatické spouštění plánu" : "Povolit návrh pro ručně spuštěný cyklus");
        _simulate = Option("simulate", "Požadovat další kopii uvnitř testovací složky");
        // Production keeps no extra managed copy: no plan may ask for one.
        _simulate.Visible = !Context.Live;
        Button("managedRefresh", "Načíst evidenci a možnosti", async () => await LoadManaged());
        _commands = Menu("command", "Akce pro aktuální revizi");
        _impact = Note("Nejdřív načtěte evidenci.", "impact");
        _consent = Option("authorize", Context.Live ? "Potvrzuji uvedený dopad" : "Potvrzuji uvedený dopad v testovacím profilu");
        _execute = Button("execute", "Provést vybranou akci", async () => await Execute());
        _terminal = Note("", "terminal");
        _evidence = Note("", "evidence");
        _active.CheckedChanged += (_, _) => InvalidateAction();
        _simulate.CheckedChanged += (_, _) => InvalidateAction();
        _consent.CheckedChanged += (_, _) =>
        {
            _execute.Enabled = _consent.Checked && _pending != null;
            if (_execute.Enabled) ((ScrollableControl)Rows.Parent!).ScrollControlIntoView(_execute);
        };
        _commands.SelectedIndexChanged += (_, _) => SelectCommand();
        InvalidateAction();
    }

    internal override void LeavePage() => InvalidateAction();

    private void InvalidateAction()
    {
        if (_commands == null) return;
        _commands.Items.Clear();
        _evidence.Text = "";
        _commands.Enabled = false;
        SelectCommand();
    }

    private void SelectCommand()
    {
        _pending = null;
        _consent.Checked = _execute.Enabled = _consent.Enabled = false;
        if (_commands?.SelectedItem is not Command command)
        {
            _impact.Text = "Načtěte evidenci a vyberte akci.";
            return;
        }
        var r = command.Request;
        _impact.Text = $"{command.Caption}  •  revize {r.Revision}\n{command.Impact}" +
            (r.Operation == default ? "" : $"\nOperace {r.Operation}") + (r.Id == default ? "" : $"\nID {r.Id}");
        _pending = r;
        _consent.Enabled = true;
        Reveal(_impact, _impact.Text);
    }

    internal async Task LoadManaged()
    {
        if (_commands == null || Context.Work.Busy || Context.Work.Blocked) return;
        InvalidateAction();
        _evidence.Text = _terminal.Text = "";
        try
        {
            var view = await Context.Work.Run("Čtu evidenci", ct => Task.FromResult(Context.ReadManaged(ct)));
            if (IsDisposed) return;
            Fill(view);
            _commands.Enabled = true;
            _commands.Focus();
            Reveal(_impact, "Vyberte akci. Po změně návrhu načtěte evidenci znovu.");
        }
        catch (Exception) { if (!IsDisposed) Reveal(_terminal, "Evidence není dostupná. Zkontrolujte diagnostiku."); }
    }

    internal async Task Execute()
    {
        if (_pending is not { } request || !_consent.Checked || Context.Work.Busy || Context.Work.Blocked) return;
        InvalidateAction();
        _evidence.Text = "";
        string message;
        try
        {
            var result = await Context.Work.Run("Správa záloh", ct => Context.ExecuteManaged(request, ct), r => r);
            message = result.Detail;
        }
        catch (RestorePlanChangedException) { message = "Výběr zastaral. Načtěte aktuální revizi."; }
        catch (ManagedBusyException) { message = "Profil používá jiná úloha."; }
        catch (ManagedSpaceException) { message = "Nedostatek místa pro rozpočet zálohy a rezervu 2 GiB. Záloha se nespustila, nic se nezměnilo."; }
        catch (OperationCanceledException) { message = "Přerušeno. Před opakováním zkontrolujte evidenci."; }
        catch (Exception) { message = "Výsledek není potvrzen. Ověřte místo, zámky a stav zotavení."; }
        if (!IsDisposed) Reveal(_terminal, message.TrimEnd('.') + ". Načtěte evidenci znovu.");
    }

    private void Fill(ManagedView view)
    {
        void Offer(M action, string label, string impact, Guid id = default, Guid op = default, ManagedPlan? draft = null) =>
            _commands!.Items.Add(new Command(label, new(action, view.Index?.Revision ?? 0, id, op, draft, _simulate.Checked, view.Seal), impact));

        if (view.Index is not { } state)
        {
            if (view.Files == 0 || Context is V2Context { Grant.Fixtures: true })
                Offer(M.Initialize, view.Files == 0 ? "Založit evidenci" : "Převést testovací evidenci",
                    $"Vstupních souborů {view.Files}. Původní záznamy zůstanou chráněné. Starší aplikace změnu nemusí načíst.");
            return;
        }
        var inventory = view.Inventory!;
        var text = new StringBuilder($"Revize {state.Revision}  •  volno {SpaceView.Bytes(inventory.Free)}\n" +
            $"Změřeno {SpaceView.Bytes(inventory.Measured)}  •  rezervace {SpaceView.Bytes(inventory.Reserved)}\n" +
            $"Nejistých položek {inventory.Entries.Count(e => !e.Proven)}  •  úklid není povolen\n");
        foreach (var group in inventory.Entries.GroupBy(e => e.Area + " / " + e.Role))
            text.AppendLine($"{group.Key}  •  {group.Count()}×  •  {SpaceView.Bytes(group.Sum(e => e.Bytes ?? 0))}");
        if ((state.Capture?.Operation ?? state.Deleting?.Operation) is Guid recovery)
        {
            Offer(M.Recover, "Zotavit přerušenou operaci", "Vyhodnotit uložené důkazy. Nejisté položky zůstanou chráněné.", op: recovery);
            _evidence.Text = text.ToString();
            return;
        }
        try
        {
            var draft = Draft(Context.Engine.Registry, (ManagedMode)_mode.SelectedIndex,
                _items.Where(i => i.Checked).Select(i => (string)i.Tag!).ToArray(), _hours.Text, _count.Text,
                _budget.Text, _incomplete.Checked) with { Enabled = _active.Checked };
            string detail = $"{string.Join(", ", draft.Components.Select(Caption))}  •  {draft.Hours} h  •  {draft.Count} nepřipnutých  •  " +
                $"{SpaceView.Bytes(draft.Bytes)}  •  {(draft.Enabled ? "povolen" : "vypnut")}  •  " +
                (_simulate.Checked ? "místní simulace kopie" : "bez další kopie") + (draft.AllowIncomplete ? "  •  výjimka Calendar" : "");
            Offer(M.Save, "Uložit nový plán", detail, draft.Id, draft: draft);
            foreach (var p in state.Plans.Select(p => p.Policy))
                Offer(M.Save, "Nahradit plán " + p.Id.ToString("N")[..8], detail + "\nPůvodní doklady pozbudou platnost.", p.Id,
                    draft: draft with { Id = p.Id, Revision = checked(p.Revision + 1) });
        }
        catch (Exception ex) when (ex is ArgumentException or FormatException or InvalidDataException or OverflowException)
        { text.AppendLine("Návrh nelze uložit."); }

        if (state.Plans.Length > 0) Offer(M.Cycle, "Spustit jeden cyklus", "Prověřit termíny a pořídit splatné zálohy bez mazání.");
        foreach (var progress in state.Plans)
        {
            var p = progress.Policy;
            string label = p.Id.ToString("N")[..8];
            string detail = $"{string.Join(", ", p.Components.Select(Caption))} • {p.Hours} h • limit {p.Count} • {SpaceView.Bytes(p.Bytes)}";
            text.AppendLine($"Plán {label} v{p.Revision} • {(p.Enabled ? "povolen" : "vypnut")} • {detail}");
            if (!p.Enabled) continue;
            if (AutomaticBackups.ClockAnomaly(progress, Context.Engine.Time.GetUtcNow()))
                Offer(M.Clock, "Zachytit při změně hodin • " + label, detail + "\nJednorázově, bez přepisu historie.", p.Id);
            else Offer(M.Now, "Zálohovat nyní • " + label, detail + "\nBez automatického odstranění.", p.Id);
        }
        foreach (var unresolved in state.Open)
        {
            string reason = $"Důvod {unresolved.Reason}  •  rezervace {SpaceView.Bytes(unresolved.Reserved)}";
            text.AppendLine(reason);
            Offer(M.Retain, "Ponechat chráněné", reason + "\nNic se nesmaže.", op: unresolved.Operation);
            if (unresolved.Kind is UnresolvedOperation.Capture or UnresolvedOperation.Removal)
                Offer(M.Reconcile, "Znovu ověřit publikaci", reason + "\nMůže potvrdit i neprovedení.", op: unresolved.Operation);
        }
        var proposal = view.Proposal!;
        text.AppendLine($"Retence • {proposal.Status} • {SpaceView.Bytes(proposal.Before)} → {SpaceView.Bytes(proposal.After)}");
        foreach (var row in proposal.Rows)
        {
            var b = row.Artifact;
            string label = $"#{b.Sequence?.ToString() ?? "?"} • {b.Id.ToString("N")[..8]}";
            string proof = view.Covered.Contains(b.Id) ? "obnova doložena" : "obnova nedoložena";
            string detail = $"{label} • {(b.Pinned ? "připnuto" : "nepřipnuto")} • {proof} • {Reason(row.Reason)}";
            text.AppendLine(detail);
            text.AppendLine($"Zachyceno {RestorePage.Utc(b.CapturedUtc)} • zveřejněno {RestorePage.Utc(b.PublishedUtc)}");
            Offer(b.Pinned ? M.Unpin : M.Pin, (b.Pinned ? "Odepnout " : "Připnout ") + label,
                detail + "\nPřipnuté se nezapočítají do počtu, místo zabírají dál.", b.Id);
            if (!Context.CanQualify) { }
            else if (b.Complete && b.HistoricalRevision == null && b.Sequence != null &&
                b.Payloads is [{ Id: BackupComponentIds.Shell, Version: 1 }])
                Offer(M.Qualify, "Ověřit obnovu " + label, detail + "\nIzolovaný Replace celého Shellu a kontrola výsledku.", b.Id);
            else text.AppendLine("Trvalý doklad vyžaduje úplnou samostatnou zálohu Shellu v1.");
            if (b.Qualification is { Revoked: false } q)
                Offer(M.Revoke, "Odvolat doklad " + label, detail + "\nZrušit oprávnění k retenci.", b.Id, q.Operation);
            if (b.External is not { } copy) continue;
            string mirror = "Kopie • " + SpaceView.Copy(copy.State) + " • důkaz " + (copy.Decision?.Proof ?? "bez rozhodnutí");
            text.AppendLine(mirror);
            if (copy.State == MirrorState.NeedsDecision)
            {
                Offer(M.Acknowledge, "Vzít na vědomí " + label, mirror + "\nOchrana zůstane.", b.Id, copy.Operation);
                Offer(M.LocalOnly, "Jen místní " + label, mirror + "\nUvolnit ochranu kopie jen při důkazu neprovedení.", b.Id, copy.Operation);
                Offer(M.Retry, "Opakovat kopii " + label, mirror + "\nPouze po vyhodnocení starého pokusu.", b.Id, copy.Operation);
            }
            else if (copy.State is not (MirrorState.Verified or MirrorState.LocalOnly))
                Offer(M.Mirror, "Provést kopii " + label, mirror + "\nPouze uvnitř testovacího profilu.", b.Id, copy.Operation);
        }
        if (proposal.Status == RetentionStatus.Ready)
            Offer(M.Remove, "Odstranit dle návrhu", "Nevratně odstranit pouze tyto archivy po opětovné kontrole dokladů\n" +
                string.Join("\n", proposal.Rows.Where(r => r.Remove).Select(r => $"{r.Artifact.Id} • {Reason(r.Reason)}")));
        _evidence.Text = text.ToString();
    }

    private static string Reason(string reason) => reason switch
    {
        "count" => "nad počet", "bytes" => "nad rozpočet", "total" => "nad limit profilu", "pin" => "připnuto",
        "unproven" or "unproven-replacement" => "chybí doklad obnovy", "last" => "poslední náhrada",
        "external" => "ochrana kopie", "within" => "v limitu", "legacy" or "historical" or "unordered" => "historická ochrana",
        _ => "chráněno • " + reason
    };
}
