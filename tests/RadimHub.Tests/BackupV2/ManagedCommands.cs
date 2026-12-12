using RadimHub.Shell.BackupV2;
using RadimHub.Backup;
using RadimHub.Contracts;
using RadimHub.Restore;
using static RadimHub.Shell.BackupV2.ManagedAction;

internal static partial class BackupLab
{
    private sealed class ManagedClock : TimeProvider
    {
        internal DateTimeOffset NowUtc = DateTimeOffset.UtcNow;
        public override DateTimeOffset GetUtcNow() => NowUtc;
    }

    private static async Task ManagedCommands()
    {
        var clock = new ManagedClock();
        using var lab = V2Context.Create(Lab.Grant, clock);
        var view = lab.ReadManaged(default);
        var draft = DraftPage.Draft(lab.Engine.Registry, ManagedMode.Custom, [BackupComponentIds.Shell], "24", "1", "32", false);
        var plan = draft with { Enabled = true };
        async Task Run(ManagedAction action, Guid id = default, Guid op = default, ManagedPlan? save = null,
            bool copy = false, WorkState expected = WorkState.Completed)
        {
            var request = new ManagedRequest(action, view.Index?.Revision ?? 0, id, op, save, copy, view.Seal);
            var outcome = await lab.Work.Run("Test", ct => lab.ExecuteManaged(request, ct), r => r);
            Require(outcome.State == expected, action + " " + outcome.Detail);
            Console.WriteLine(action + " " + outcome.Detail);
            view = lab.ReadManaged(default);
        }
        await Run(Initialize);
        var stale = new ManagedRequest(Save, view.Index!.Revision, Draft: plan);
        await Run(Save, save: plan);
        try { await lab.ExecuteManaged(stale, default); throw new Exception("stale"); } catch (RestorePlanChangedException) { }
        await Run(Cycle);
        Guid first = view.Index!.Backups.Single().Id;
        await Run(ManagedAction.Now, plan.Id, expected: WorkState.Failed);
        await Run(Pin, first);
        await Run(ManagedAction.Now, plan.Id);
        Guid second = view.Index!.Backups.Single(a => a.Id != first).Id;
        await Run(Unpin, first);
        Require(view.Proposal!.Status == RetentionStatus.Blocked, "unqualified");
        try { await Run(Remove); throw new Exception("unqualified"); } catch (RestorePlanChangedException) { }
        await Run(Qualify, first);
        await Run(Qualify, second);
        Require(view.Proposal!.Status == RetentionStatus.Ready, "proposal");
        await Run(Remove);
        Require(view.Index!.Backups.Single().Id == second, "kept replacement");
        await Run(Revoke, second, view.Index.Backups.Single().Qualification!.Operation);
        Require(view.Covered.Count == 0, "revocation");
        plan = plan with { Revision = 2, Count = 3 };
        await Run(Save, save: plan, copy: true);
        clock.NowUtc += TimeSpan.FromDays(2);
        await Run(Cycle);
        var b = view.Index!.Backups.Single(a => a.External != null);
        await Run(Save, save: plan with { Revision = 3, Enabled = false });
        await Run(ManagedAction.Mirror, b.Id, b.External!.Operation, expected: WorkState.Failed);
        await Run(Acknowledge, b.Id, b.External.Operation, expected: WorkState.Failed);
        await Run(LocalOnly, b.Id, b.External.Operation);
        Require(view.Index!.Backups.Single(a => a.Id == b.Id).External!.Settled, "settled");
        Require(view.Inventory is { Candidates: 0, Measured: > 0 }, "sidecars");
        lab.Work.Blocked = true;
        Reject(() => lab.ReadManaged(default));
    }
}
