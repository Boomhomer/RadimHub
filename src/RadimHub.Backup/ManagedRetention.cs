using static RadimHub.Backup.AutomaticEvidence;

namespace RadimHub.Backup;

internal enum RetentionStatus { NotRequested, Satisfied, Ready, Blocked, Uncertain, Failed, NeedsDecision }
internal sealed record RetentionRow(ManagedArtifact Artifact, long? PolicyRevision, string Reason, bool Remove);
internal sealed record RetentionProposal(long Revision, RetentionStatus Status, long Before, long After, RetentionRow[] Rows);
internal static class ManagedRetention
{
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
        var held = state.Open.Where(u => u.Kind == UnresolvedOperation.Removal).Select(u => u.Artifact!.Value).ToHashSet();
        bool undecided = state.Open.Any(u => u.Kind == UnresolvedOperation.Removal && !u.Acknowledged);
        bool blocked = pending || undecided;
        var ordered = state.Backups.OrderBy(b => b.PublishedUtc).ThenBy(b => b.Id).ToArray();
        foreach (var group in ordered.Where(b => b.Plan.HasValue).GroupBy(b => b.Plan!.Value))
        {
            var progress = policies[group.Key];
            var policy = progress.Policy;
            string scope = policy.Scope;
            var items = group.ToArray();
            int count = items.Count(b => !b.Pinned);
            long bytes = items.Sum(b => b.Size);
            // A partial qualification must not silently shift the retention frontier backwards.
            var keep = items.LastOrDefault(b => b.Scope == scope && b.Complete && !held.Contains(b.Id));
            var candidates = new List<ManagedArtifact>();
            foreach (var item in items)
            {
                string reason = pending ? "pending" : held.Contains(item.Id) ? "unresolved" : item.Pinned ? "pin" :
                    progress.NeedsDecision || !policy.Enabled ? "policy" :
                    item.Scope != scope ? "scope" : !item.Complete ? "incomplete" :
                    item.External is { State: not MirrorState.Verified } ? "external" :
                    !verified.Contains(item.Id) ? "unproven" : item == keep ? "last" : "within";
                reasons.Add(item.Id, reason);
                if (reason == "within") candidates.Add(item);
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
