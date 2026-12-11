using static BackupV2.Container;

namespace BackupV2;

internal static class CandidateChecks
{
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 0, 0, 0, TimeSpan.Zero);
    private static readonly CancellationToken Token = CancellationToken.None;

    public static async Task RunAsync(string root)
    {
        Guid operation = Guid.NewGuid(), plan = Guid.NewGuid();
        using var candidate = await CandidateAsync(root, operation, plan, Token);
        string revision = "original";
        int preferencesReads = 0;
        var policies = new Dictionary<string, TargetPolicy>(StringComparer.OrdinalIgnoreCase)
        {
            ["notes"] = new("notes", false, [], () => revision),
            ["preferences"] = new("preferences", true, [], () =>
            {
                preferencesReads++;
                throw new UnauthorizedAccessException("Synthetic inaccessible preferences.");
            })
        };
        var requested = new PlanInput(operation, plan, "source-sha", ["Kalendar"], "replace", ["keep-local"],
            [new("notes", null), new("preferences", null)], false);
        Guid abandonedPlan = Guid.NewGuid();
        await RefuseAsync(() => Task.FromResult(RestoreModel.Prepare(requested with { Plan = abandonedPlan },
            policies, candidate.Seal with { Plan = abandonedPlan })));
        var omitPreferences = new[] { new TargetChoice("notes", null), new("preferences", "explicitly skipped") };
        await RefuseAsync(() => Task.FromResult(RestoreModel.Prepare(requested with { Targets = omitPreferences }, policies, candidate.Seal)));
        policies["notes"] = policies["notes"] with { Dependencies = ["preferences"] };
        await RefuseAsync(() => Task.FromResult(RestoreModel.Prepare(requested with
        { Targets = omitPreferences, UserConfirmedOmission = true }, policies, candidate.Seal)));
        policies["notes"] = policies["notes"] with { Dependencies = [] };
        await RefuseAsync(() => Task.FromResult(RestoreModel.Prepare(requested with
        { Targets = [new("notes", "skip"), new("preferences", "skip")], UserConfirmedOmission = true }, policies, candidate.Seal)));

        var draft = RestoreModel.Prepare(requested with { Targets = omitPreferences, UserConfirmedOmission = true },
            policies, candidate.Seal);
        Require(draft.Participants is [{ Id: "notes", Revision: "original" }] && preferencesReads == 1
            && draft.Input.Targets[1].OmissionReason is not null, "Omitted target was accessed or hidden.");
        string confirmation = RestoreModel.Confirm(draft);
        using (var verified = await ApplyAsync(draft))
            Require(verified.ReadByte() == 42, "Unexpected verified candidate contents.");

        var changes = new RestoreDraft[]
        {
            draft with { Input = draft.Input with { ContainerRevision = "other" } },
            draft with { Input = draft.Input with { Components = ["Other"] } },
            draft with { Input = draft.Input with { Plan = Guid.NewGuid() } },
            draft with { Input = draft.Input with { Mode = "merge" } },
            draft with { Input = draft.Input with { ConflictChoices = [] } },
            draft with { Input = draft.Input with { Targets = requested.Targets } },
            draft with { Input = draft.Input with { UserConfirmedOmission = false } },
            draft with { Candidate = draft.Candidate with { Sha256 = "other" } },
            draft with { Participants = [new("notes", "new", [])] },
            draft with { Participants = [new("notes", "original", ["other"])] }
        };
        foreach (var changed in changes)
            await RefuseAsync(() => ApplyAsync(changed));

        await RefuseAsync(() => ApplyAsync(draft, "changed-source"));
        revision = "changed";
        await RefuseAsync(() => ApplyAsync(draft));
        revision = "original";
        policies["notes"] = policies["notes"] with { Dependencies = ["preferences"] };
        await RefuseAsync(() => ApplyAsync(draft));
        policies["notes"] = policies["notes"] with { Dependencies = [] };
        policies["preferences"] = policies["preferences"] with { MayOmit = false };
        await RefuseAsync(() => ApplyAsync(draft));
        policies["preferences"] = policies["preferences"] with { MayOmit = true };
        Require(preferencesReads == 1, "An omitted target was read again.");
        await RefuseAsync(() => candidate.OpenVerifiedAsync(candidate.Seal, Now.AddMinutes(2), Token));

        using (var locked = new FileStream(candidate.TestPath, FileMode.Open, FileAccess.Read, FileShare.None))
            await RefuseAsync(() => ApplyAsync(draft));
        string displaced = candidate.TestPath + ".known";
        File.Move(candidate.TestPath, displaced);
        try
        {
            await RefuseAsync(() => ApplyAsync(draft));
            await File.WriteAllBytesAsync(candidate.TestPath, [42, 17]);
            try { await RefuseAsync(() => ApplyAsync(draft)); }
            finally { File.Delete(candidate.TestPath); }
        }
        finally { File.Move(displaced, candidate.TestPath); }
        await File.WriteAllBytesAsync(candidate.TestPath, [41, 17]);
        await RefuseAsync(() => ApplyAsync(draft));
        await File.WriteAllBytesAsync(candidate.TestPath, [42, 17]);

        using (var cancelled = new CancellationTokenSource())
        {
            cancelled.Cancel();
            await RefuseAsync(() => CandidateAsync(root, operation, plan, cancelled.Token));
            await RefuseAsync(() => candidate.OpenVerifiedAsync(candidate.Seal, Now, cancelled.Token));
        }
        await RefuseAsync(() => candidate.TransferToRecoveryAsync(candidate.Seal with { Plan = Guid.NewGuid() }, Now, Token));
        await candidate.TransferToRecoveryAsync(candidate.Seal, Now, Token);
        candidate.Dispose();
        Require(File.Exists(candidate.TestPath), "Plan cleanup deleted recovery evidence.");
        await RefuseAsync(() => candidate.TransferToRecoveryAsync(candidate.Seal, Now, Token));
        await RefuseAsync(() =>
        {
            candidate.CompleteRecovery(Guid.NewGuid());
            return Task.CompletedTask;
        });
        candidate.CompleteRecovery(operation);
        Require(!File.Exists(candidate.TestPath), "Recovery did not release its own evidence.");
        await RefuseAsync(() => ApplyAsync(draft));

        using (var released = await CandidateAsync(root, operation, plan, Token))
        {
            released.Dispose();
            await RefuseAsync(() => released.OpenVerifiedAsync(released.Seal, Now, Token));
        }

        VerifyCapacity();
        Console.WriteLine("PASS candidate lifecycle and identity, 10 confirmation changes, CAL-R09 opt-out and capacity");

        Task<FileStream> ApplyAsync(RestoreDraft value, string source = "source-sha") =>
            RestoreModel.OpenForApplyAsync(value, confirmation, source, policies, candidate, Now, Token);
    }

    private static Task<DiskCandidate> CandidateAsync(string root, Guid operation, Guid plan, CancellationToken token) =>
        DiskCandidate.CreateAsync(root, operation, plan, new MemoryStream(new byte[] { 42, 17 }), 1024, Now.AddMinutes(1), token);

    private static async Task RefuseAsync(Func<Task> action)
    {
        try { await action(); }
        catch (Exception error) when (error is IOException or InvalidOperationException or InvalidDataException
            or UnauthorizedAccessException or OperationCanceledException) { return; }
        throw new InvalidOperationException("Expected plan or candidate refusal.");
    }

    private static void VerifyCapacity()
    {
        long gi = Budgets.GiB;
        VolumeNeed[] needs = [new("A", 5 * gi, 5 * gi, 0, gi, 0), new("B", 0, 0, 5 * gi, 0, gi)];
        var caps = new Dictionary<string, (long, long)> { ["A"] = (7 * gi, gi), ["B"] = (7 * gi, gi) };
        Require(RestoreModel.Fits(needs, caps), "Exact capacity refused.");
        caps["B"] = (7 * gi - 1, gi);
        Require(!RestoreModel.Fits(needs, caps), "Insufficient volume capacity accepted.");
        Require(!RestoreModel.Fits([new("A", 0, long.MaxValue, 1, 0, 0)], caps), "Overflow capacity accepted.");
        Require(!RestoreModel.Fits([new("unknown", 0, 1, 0, 0, 0)], caps), "Unknown volume accepted.");
    }
}
