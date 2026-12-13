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
        _apply = Button("apply", "Obnovit testovací data podle plánu", async () => await ApplyPlan());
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

    internal static WorkResult Outcome(V2RestoreResult result)
    {
        var status = RestorePresentation.Outcome(result.Transaction);
        string text = result.Transaction.Outcome switch
        {
            RestoreOutcome.Committed when result.Incomplete => "Obnova potvrzena jako neúplná." +
                (result.Omitted.Count > 0 ? " Rozložení Calendaru zůstalo beze změny." : "") +
                string.Concat(result.Warnings.Select(w => Environment.NewLine + Warn(new(w.ComponentId, w.Code, w.TargetId)))),
            RestoreOutcome.Committed => "Obnova testovacích dat byla dokončena.",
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
        try
        {
            var result = await Context.Work.Run("Obnovuji testovací data", ct => Task.FromResult(Context.Apply(current, confirmed, ct)),
                Outcome, owner: RecoveryLifecycle.ControlOwnerId);
            text = Outcome(result).Detail;
        }
        catch (OperationCanceledException) { text = "Zrušení přijato. Dokončení obnovy není potvrzeno."; }
        catch (RestoreEditorsRefusedException e) { text = Error(e); }
        catch (Exception e) { text = Error(e) + " Dokončení obnovy není potvrzeno."; }
        if (IsDisposed) return;
        ClearArchive();
        if (Context.Work.Blocked)
        {
            Context.Work.Status = text;
            Context.Work.Notify();
        }
        Reveal(_message, text);
    }
}
