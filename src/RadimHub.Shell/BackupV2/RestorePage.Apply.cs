using RadimHub.Backup;
using RadimHub.Contracts;
using RadimHub.Controls;
using RadimHub.Core;
using RadimHub.Integration;
using RadimHub.Restore;
using RadimHub.Shell.UI;

namespace RadimHub.Shell.BackupV2;


internal sealed partial class RestorePage
{
    private FluentCheckBox _confirm = null!;
    private HubButton _apply = null!;
    private string? _confirmation;

    partial void InitApply()
    {
        _confirm = Option("confirm", "Potvrzuji uvedený plán včetně odstranění, voleb a upozornění");
        _apply = Button("apply", Context.Live ? "Obnovit data podle plánu" : "Obnovit testovací data podle plánu", async () => await ApplyPlan());
        _confirm.CheckedChanged += (_, _) =>
        {
            _confirmation = _confirm.Visible && _confirm.Checked && _plan != null ? _plan.ConfirmationHash : null;
            _apply.Enabled = _confirmation != null;
        };
    }

    partial void EnableApply(bool enabled)
    {
        _confirmation = null;
        _confirm.Checked = false;
        _apply.Enabled = false;
        _confirm.Visible = _apply.Visible = enabled && !Context.Work.Blocked;
    }

    internal static WorkResult Outcome(V2RestoreResult result) => Outcome(result, false);

    internal static WorkResult Outcome(V2RestoreResult result, bool live)
    {
        var status = RestorePresentation.Outcome(result.Transaction);
        string text = result.Transaction.Outcome switch
        {
            RestoreOutcome.Committed when result.Incomplete => "Obnova potvrzena jako neúplná." +
                (result.Omitted.Count > 0 ? " Rozložení Calendaru zůstalo beze změny." : "") +
                string.Concat(result.Warnings.Select(w => Environment.NewLine + Warn(new(w.ComponentId, w.Code, w.TargetId)))),
            RestoreOutcome.Committed => live ? "Obnova dat byla dokončena." : "Obnova testovacích dat byla dokončena.",
            RestoreOutcome.Deferred => "Zotavení je odloženo. Další zápisy jsou zablokované. Zachovejte důkazy.",
            RestoreOutcome.Blocked => "Zotavení je blokované. Další zápisy nejsou povoleny. Zachovejte důkazy.",
            _ => status.Detail
        };
        return new(status.State, text);
    }

    internal async Task ApplyPlan()
    {
        if (_plan is not { } current || _confirmation is not string confirmed ||
            !_apply.Visible || !_apply.Enabled || Context.Work.Busy || Context.Work.Blocked) return;
        EnableApply(false);
        _expiry.Stop();
        string text;
        bool committed = false;
        try
        {
            // Drafts changed since the preview are saved now, before the restore closes the writers (as V1). If that changes a
            // store of the plan, the transaction refuses the plan instead of dropping the change.
            if (await Context.PrepareAsync(current.SelectedComponents.ToArray()) is { } unsaved)
            {
                if (IsDisposed) return;
                ClearArchive();
                Reveal(_message, "Obnova se nezahájila, data zůstala beze změny. " + unsaved);
                return;
            }
            bool live = Context.Live;
            var result = await Context.Work.Run(live ? "Obnova dat V2" : "Obnovuji testovací data",
                ct => Context.ApplyAsync(current, confirmed, ct), r => Restarting(Outcome(r, live), r, live),
                owner: RecoveryLifecycle.ControlOwnerId);
            committed = result.Transaction.Outcome == RestoreOutcome.Committed;
            text = Restarting(Outcome(result, live), result, live).Detail;
        }
        catch (OperationCanceledException) { text = "Zrušení přijato. Dokončení obnovy není potvrzeno."; }
        catch (Exception e) when (e is RestoreEditorsRefusedException or RadimHub.Archivist.PendingRenameException) { text = Error(e); } // refused before the first change
        catch (Exception e) { text = Error(e) + " Dokončení obnovy není potvrzeno."; }
        if (IsDisposed) return;
        ClearArchive();
        if (Context.Work.Blocked)
        {
            Context.Work.Status = text;
            Context.Work.Notify();
        }
        Reveal(_message, text);
        // Production: the controlled restart after a commit; the old editors stay frozen and save nothing more.
        if (!committed || !Context.Live || await Context.RestartAsync() || IsDisposed) return;
        text = "Committed · obnova dokončena, ale RadimNexus se nepodařilo bezpečně zavřít. Další zápisy zůstávají zablokované. " +
            "Zavřete RadimNexus a spusťte ho znovu.";
        Context.Work.Status = text;
        Context.Work.Notify();
        Reveal(_message, text);
    }

    private static WorkResult Restarting(WorkResult presented, V2RestoreResult result, bool live) =>
        live && result.Transaction.Outcome == RestoreOutcome.Committed
            ? presented with { Detail = presented.Detail + " RadimNexus se restartuje, aby moduly načetly obnovená data." }
            : live && result.Transaction.RequiresRecovery
                ? presented with { Detail = presented.Detail + " Zavřete RadimNexus a spusťte ho znovu, zotavení proběhne při startu." }
                : presented;
}
