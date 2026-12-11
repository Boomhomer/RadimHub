using System.Security.Cryptography;
using System.Text.Json;

namespace BackupV2;

internal sealed record TargetPolicy(string Id, bool MayOmit, string[] Dependencies, Func<string> ReadRevision);
internal sealed record TargetChoice(string Id, string? OmissionReason);
internal sealed record ParticipatingTarget(string Id, string Revision, string[] Dependencies);
internal sealed record PlanInput(Guid Operation, Guid Plan, string ContainerRevision, string[] Components, string Mode,
    string[] ConflictChoices, TargetChoice[] Targets, bool UserConfirmedOmission);
internal sealed record RestoreDraft(PlanInput Input, ParticipatingTarget[] Participants, CandidateSeal Candidate);
internal sealed record VolumeNeed(string Volume, long Original, long Candidate, long Protection, long Stage, long Temporary);

internal static class RestoreModel
{
    public static RestoreDraft Prepare(PlanInput input, IReadOnlyDictionary<string, TargetPolicy> policies, CandidateSeal candidate)
    {
        Container.Require(candidate.Operation == input.Operation && candidate.Plan == input.Plan, "Wrong plan candidate.");
        Container.Require(input.Mode is "merge" or "replace", "Unknown restore mode.");
        var selected = input.Targets.ToDictionary(choice => choice.Id, StringComparer.OrdinalIgnoreCase);
        Container.Require(policies.Count == selected.Count && policies.Keys.All(selected.ContainsKey), "Incomplete target decision.");
        foreach (var choice in input.Targets)
        {
            var policy = policies[choice.Id];
            if (choice.OmissionReason is not null)
                Container.Require(input.UserConfirmedOmission && policy.MayOmit, "Opt-out requires a domain policy and user decision.");
            else
                Container.Require(policy.Dependencies.All(id => selected.TryGetValue(id, out var dependency)
                    && dependency.OmissionReason is null), "A target depends on an omitted target.");
        }

        return new(input, input.Targets.Where(t => t.OmissionReason is null).Select(choice =>
        {
            var policy = policies[choice.Id];
            return new ParticipatingTarget(policy.Id, policy.ReadRevision(), policy.Dependencies.ToArray());
        }).ToArray(), candidate);
    }

    public static string Confirm(RestoreDraft draft) => Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(draft)));

    public static Task<FileStream> OpenForApplyAsync(RestoreDraft draft, string confirmation, string sourceRevision,
        IReadOnlyDictionary<string, TargetPolicy> policies, DiskCandidate candidate, DateTimeOffset now, CancellationToken token)
    {
        Container.Require(confirmation == Confirm(draft) && draft.Input.ContainerRevision == sourceRevision,
            "Confirmed plan or source revision changed.");
        foreach (var target in draft.Input.Targets.Where(choice => choice.OmissionReason is not null))
            Container.Require(draft.Input.UserConfirmedOmission && policies[target.Id].MayOmit, "Opt-out policy changed.");
        foreach (var participant in draft.Participants)
        {
            var live = policies[participant.Id];
            Container.Require(live.Dependencies.SequenceEqual(participant.Dependencies)
                && live.ReadRevision() == participant.Revision, "Target revision or dependency changed.");
        }
        return candidate.OpenVerifiedAsync(draft.Candidate, now, token);
    }

    public static bool Fits(IEnumerable<VolumeNeed> needs, IReadOnlyDictionary<string, (long Free, long Reserve)> volumeSpace)
    {
        var totals = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        foreach (var need in needs)
        {
            Container.Require(need.Original >= 0 && need.Candidate >= 0 && need.Protection >= 0 && need.Stage >= 0 && need.Temporary >= 0,
                "Negative capacity value.");
            try
            {
                // Original bytes already exist on disk. Include every incremental allocation only once.
                totals[need.Volume] = checked(totals.GetValueOrDefault(need.Volume) + need.Candidate
                    + need.Protection + need.Stage + need.Temporary);
            }
            catch (OverflowException) { return false; }
        }
        foreach (var (volume, total) in totals)
        {
            if (!volumeSpace.TryGetValue(volume, out var space) || space.Reserve < 0 || space.Free < space.Reserve
                || total > space.Free - space.Reserve)
                return false;
        }
        return true;
    }
}
