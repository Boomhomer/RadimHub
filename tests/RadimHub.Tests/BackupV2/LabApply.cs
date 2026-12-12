using RadimHub.Backup;
using RadimHub.Contracts;
using RadimHub.Controls;
using RadimHub.Core;
using RadimHub.Integration;
using RadimHub.Restore;
using RadimHub.Shell.UI;

internal sealed partial class LabProfile
{
    internal void RequireTarget(string file)
    {
        if (!Path.IsPathFullyQualified(file) || !file.StartsWith(Target + Path.DirectorySeparatorChar, StringComparison.Ordinal) ||
            file != Path.GetFullPath(file) || file.AsSpan(2).Contains(':'))
            throw new InvalidDataException("Cizí cíl.");
        // Registered targets may create a missing library folder. Every existing ancestor
        // down to the registered module root must resolve to its exact, unredirected path.
        var parent = Path.GetDirectoryName(file)!;
        while (!_owned.ContainsKey(parent))
        {
            if (RestoreGate.Exists(parent))
            {
                using var lease = LocalBackupFile.HoldDirectory(parent);
            }
            parent = Path.GetDirectoryName(parent) ?? throw new InvalidDataException();
        }
        RequireOwned(parent);
        if (RestoreGate.Exists(file))
        {
            using var stable = BackupContentReader.OpenStableFile(file);
        }
    }

    internal V2RestoreResult Apply(V2RestorePreview plan, string confirmed, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        RequireSource(plan);
        plan.RequireConfirmation(confirmed);
        Check(plan.Omitted.Count > 0);
        ValidateTargets(plan);
        return Commit(plan, confirmed, token);
    }

    internal void ValidateTargets(V2RestorePreview plan)
    {
        foreach (var step in plan.LegacyProjection.Steps)
            RequireTarget(step.Target switch
            {
                DocumentRestoreTarget document => document.FilePath,
                IReadOnlyPreviewCapacity { LivePath: { } path } => path,
                IRestoreCapacity => step.Target.StorageIdentity,
                _ => throw new InvalidDataException()
            });
        foreach (var step in plan.Disk)
            RequireTarget(step.Target is IDiskTransactionTarget target ? target.LivePath : throw new InvalidDataException());
    }

    private V2RestoreResult Commit(V2RestorePreview plan, string confirmed, CancellationToken token)
    {
        try
        {
            var result = Coordinator.ApplyV2(plan, confirmed, token);
            Observe(result.Transaction);
            return result;
        }
        catch
        {
            // Do not infer the result from a thrown callback, especially around journal publication.
            try { RestoreGate.RequireNoPendingRecovery(Recovery); }
            catch { Work.Blocked = true; }
            throw;
        }
    }

    internal void Observe(RestoreResult result)
    {
        if (result.RequiresRecovery) Work.Blocked = true;
    }
}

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
        _confirm.Visible = _apply.Visible = enabled && !Lab.Work.Blocked;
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
            !_apply.Visible || !_apply.Enabled || Lab.Work.Busy || Lab.Work.Blocked) return;
        EnableApply(false);
        _expiry.Stop();
        string text;
        try
        {
            var result = await Lab.Work.Run("Obnovuji testovací data", ct => Task.FromResult(Lab.Apply(current, confirmed, ct)),
                Outcome, owner: RecoveryLifecycle.ControlOwnerId);
            text = Outcome(result).Detail;
        }
        catch (OperationCanceledException) { text = "Zrušení přijato. Dokončení obnovy není potvrzeno."; }
        catch (Exception e) { text = Error(e) + " Dokončení obnovy není potvrzeno."; }
        if (IsDisposed) return;
        ClearArchive();
        if (Lab.Work.Blocked)
        {
            Lab.Work.Status = text;
            Lab.Work.Notify();
        }
        Reveal(_message, text);
    }
}
