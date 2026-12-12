using static RadimHub.Backup.AutomaticEvidence;

namespace RadimHub.Backup;

internal enum RetentionStatus { NotRequested, Satisfied, Ready, Blocked, Uncertain, Failed, NeedsDecision }
internal sealed record RetentionRow(ManagedArtifact Artifact, long? PolicyRevision, string Reason, bool Remove);
internal sealed record RetentionProposal(long Revision, RetentionStatus Status, long Before, long After, RetentionRow[] Rows);
internal static class ManagedRetention
{
    // HOTFIX-Q04: the one authority for age. Only reserved Sequence orders items; a wall-clock time never does. Items
    // without a number were reserved before numbering began, so they are older than every numbered item, but among
    // themselves their order is unknown and none of them is ever removed automatically.
    internal static IEnumerable<ManagedArtifact> Ordered(IEnumerable<ManagedArtifact> items) =>
        items.OrderBy(b => b.Sequence.HasValue).ThenBy(b => b.Sequence).ThenBy(b => b.Id);

    internal static HashSet<Guid> Held(ManagedIndex state) =>
        state.Open.Where(u => u.Kind == UnresolvedOperation.Removal).Select(u => u.Artifact!.Value).ToHashSet();

    // The newest complete in-scope item of a plan by reservation order. It is never replaced by an older item merely
    // because the older one has a qualification proof; without its own proof nothing of the plan is removed.
    internal static ManagedArtifact? Keep(ManagedIndex state, ManagedPlan policy, IReadOnlySet<Guid>? held = null)
    {
        held ??= Held(state);
        return state.Backups.Where(b => b.HistoricalRevision == null && b.Plan == policy.Id && b.Sequence != null && b.Scope == policy.Scope && b.Complete &&
            !held.Contains(b.Id)).MaxBy(b => b.Sequence);
    }

    // An item retention may remove once a newer qualified replacement exists (also used for Count rollover).
    internal static bool Replaceable(ManagedArtifact item, ManagedPlan policy, IReadOnlySet<Guid> held) =>
        item.HistoricalRevision == null && item.Sequence != null && !item.Pinned && !held.Contains(item.Id) && item.Scope == policy.Scope && item.Complete &&
        item.External is null or { State: MirrorState.Verified } or { Settled: true };

    internal static RetentionProposal Plan(ManagedIndex state, IReadOnlySet<Guid> verified)
    {
        Validate(state);
        var policies = state.Plans.ToDictionary(p => p.Policy.Id);
        long total = state.Backups.Sum(b => b.Size);
        var rows = new List<RetentionRow>();
        var reasons = new Dictionary<Guid, string>();
        bool pending = state.Capture != null || state.Deleting != null;
        // R13-C: items of an unresolved removal are never candidates nor the kept replacement. Until each such removal is
        // decided, retention as a whole waits for that decision.
        var held = Held(state);
        bool undecided = state.Open.Any(u => u.Kind == UnresolvedOperation.Removal && !u.Acknowledged);
        bool blocked = pending || undecided;
        var ordered = Ordered(state.Backups).ToArray();
        foreach (var group in ordered.Where(b => b.Plan.HasValue).GroupBy(b => b.Plan!.Value))
        {
            var progress = policies[group.Key];
            var policy = progress.Policy;
            string scope = policy.Scope;
            var items = group.ToArray();
            int count = items.Count(b => !b.Pinned);
            long bytes = items.Sum(b => b.Size);
            // A partial qualification must not silently shift the retention frontier backwards.
            var keep = Keep(state, policy, held);
            var candidates = new List<ManagedArtifact>();
            foreach (var item in items)
            {
                string reason = pending ? "pending" : held.Contains(item.Id) ? "unresolved" : item.Pinned ? "pin" : item.Sequence == null ? "unordered" :
                    item.HistoricalRevision != null ? "historical" : progress.NeedsDecision || !policy.Enabled ? "policy" :
                    item.Scope != scope ? "scope" : !item.Complete ? "incomplete" :
                    item.External is { State: not MirrorState.Verified, Settled: false } ? "external" :
                    !verified.Contains(item.Id) ? "unproven" : item == keep ? "last" :
                    item.Sequence < keep?.Sequence ? "within" : "newer";
                reasons.Add(item.Id, reason);
                if (reason == "within" && item.Sequence < keep?.Sequence) candidates.Add(item);
                if (item.Scope != scope) blocked = true;
            }
            if (keep == null || !verified.Contains(keep.Id))
            {
                foreach (var item in candidates) reasons[item.Id] = "unproven-replacement";
                candidates.Clear();
            }
            foreach (var item in candidates)
            {
                if (count <= policy.Count && bytes <= policy.Bytes) break;
                reasons[item.Id] = count > policy.Count ? "count" : "bytes";
                count--;
                bytes = checked(bytes - item.Size);
            }
            blocked |= count > policy.Count || bytes > policy.Bytes;
        }
        long after = total;
        foreach (var b in ordered)
            if (reasons.GetValueOrDefault(b.Id) is "count" or "bytes") after = checked(after - b.Size);
        foreach (var b in ordered)
        {
            if (after <= TotalBudget) break;
            if (reasons.GetValueOrDefault(b.Id) != "within") continue;
            reasons[b.Id] = "total";
            after = checked(after - b.Size);
        }
        blocked |= after > TotalBudget;
        foreach (var b in ordered)
        {
            string reason = reasons.GetValueOrDefault(b.Id) ?? "legacy";
            rows.Add(new(b, b.Plan is Guid id ? policies[id].Policy.Revision : null, reason,
                !blocked && reason is "count" or "bytes" or "total"));
        }
        return new(state.Revision, undecided ? RetentionStatus.NeedsDecision : blocked ? RetentionStatus.Blocked :
            after < total ? RetentionStatus.Ready :
            RetentionStatus.Satisfied, total, blocked ? total : after, [.. rows]);
    }
}
