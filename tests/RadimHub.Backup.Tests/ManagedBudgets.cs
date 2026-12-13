using System.Diagnostics;
using RadimHub.Backup;
using RadimHub.Backup.V2;
using static RadimHub.Backup.AutomaticEvidence;

internal static partial class ManagedTests
{
    internal static Task BudgetsAndScale(string root)
    {
        var policy = Policy with { Count = 2, Bytes = 2 * Budgets.GiB };
        var progress = new PlanProgress(policy, null, null, null, 0, false);
        // HOTFIX-Q04: fixtures carry their reservation order explicitly; the order is no longer taken from PublishedUtc.
        var empty = new ManagedIndex(2, Profile, new(1, 1), new(1, 2), Guid.NewGuid(), 1, null, [], [progress], null, null, null, 4096);
        string scope = policy.Scope;
        var time = DateTimeOffset.UtcNow;
        ManagedArtifact Make(int index, long length)
        {
            Guid operation = Guid.NewGuid(), id = Guid.NewGuid();
            var receipt = new V2Receipt(1, operation, id, ManagedArtifact.NameOf(operation), new(1, (ulong)index + 10),
                length, Hash(id.ToByteArray()), true);
            return new(id, 2, length, receipt.Sha256, receipt.Identity, false, PlanId, scope, time, receipt,
                [new("Fixture", 1, BackupComponentStatus.Supported)], [], null, index + 1L);
        }
        RetentionProposal Plan(params ManagedArtifact[] items) =>
            ManagedRetention.Plan(empty with { Backups = items }, items.Select(b => b.Id).ToHashSet());
        var a = Make(0, Budgets.GiB) with { PublishedUtc = time.AddSeconds(-1) };
        var original = a with { CapturedUtc = time.AddSeconds(-2) };
        var legacy = Pack(empty with { Backups = [original] });
        Require(!System.Text.Encoding.UTF8.GetString(legacy).Contains("qualification") && Pack(Unpack(legacy)).SequenceEqual(legacy));
        string env = Hash([1]);
        var proof = new RestoreProof(1, RestoreProof.Replace, Profile, empty.Root, 1, policy.Revision, Guid.NewGuid(),
            time, RestoreProof.Bind(original), env, Hash([2]), false);
        var recorded = empty with { Revision = 2, Backups = [original with { Qualification = proof }] };
        Require(Unpack(Pack(recorded)).Backups.Single().Qualification == proof);
        Require(proof.Applies(original, policy, env, time) && !proof.Applies(original, policy, Hash([3]), time) &&
            !proof.Applies(original, policy with { Versions = [2] }, env, time) &&
            !proof.Applies(original, policy, env, time.AddTicks(-1)) &&
            !(proof with { Revoked = true }).Applies(original, policy, env, time));
        foreach (var invalid in new[] { proof with { Version = 2 }, proof with { Profile = Guid.NewGuid() },
            proof with { Binding = Hash([7]) }, proof with { Revision = 2 }, proof with { VerifiedUtc = default } })
            Reject(() => Pack(recorded with { Backups = [original with { Qualification = invalid }] }));
        var b = Make(1, Budgets.GiB);
        var c = Make(2, Budgets.GiB + 1);
        Require(Plan().Before == 0 && Plan(a).After == a.Size && Plan(a, b).Status == RetentionStatus.Satisfied);
        Require(Plan(a, c).Rows.Single(r => r.Remove).Reason == "bytes");
        var partial = ManagedRetention.Plan(empty with { Backups = [a, b, c with { PublishedUtc = time.AddSeconds(1) }] },
            new HashSet<Guid> { a.Id, b.Id });
        Require(partial.Status == RetentionStatus.Blocked && partial.Rows.All(r => !r.Remove));
        Require(Plan(a, b, c).Rows.First().Reason == "count");
        Require(Plan(b, c).Rows.First().Artifact.Id == Plan(c, b).Rows.First().Artifact.Id);
        Require(Plan(a with { Pinned = true }, c).Status == RetentionStatus.Blocked);
        Require(Plan(a, c with { Scope = Hash([0]) }).Status == RetentionStatus.Blocked);
        Require(Plan(a, c with { Warnings = [new("Fixture", "unknown.code")] }).Status == RetentionStatus.Blocked);
        Require(Plan(a with { External = new(Guid.NewGuid(), MirrorState.Pending, 0, null, new(1, 99), null) }, c)
            .Status == RetentionStatus.Blocked);
        Reject(() => Plan(a with { Size = -1 }));
        Reject(() => Plan(a with { Size = long.MaxValue }));
        var large = Enumerable.Range(0, 4).Select(i => Make(i, 9 * Budgets.GiB)).ToArray();
        var second = policy with { Id = Guid.NewGuid(), Bytes = 30 * Budgets.GiB };
        var many = empty with
        {
            Plans = [progress with { Policy = policy with { Bytes = second.Bytes } }, progress with { Policy = second }],
            Backups = large.Select((v, i) => i < 2 ? v : v with { Plan = second.Id }).ToArray()
        };
        var total = ManagedRetention.Plan(many, large.Select(v => v.Id).ToHashSet());
        Require(total.Before == 36 * Budgets.GiB && total.After == 27 * Budgets.GiB &&
            total.Rows.Single(r => r.Remove).Reason == "total");
        Order(empty, Make, time);

        var synthetic = empty with { Backups = Enumerable.Range(0, 1024).Select(i => Make(i, 1 << 20)).ToArray() };
        string path = Path.Combine(root, "benchmark.json");
        var sw = Stopwatch.StartNew();
        long allocated = GC.GetTotalAllocatedBytes(true);
        var bytes = Pack(synthetic);
        File.WriteAllBytes(path, bytes);
        for (int i = 0; i < 5; i++)
        {
            var state = Unpack(File.ReadAllBytes(path));
            Require(ManagedRetention.Plan(state, state.Backups.Select(x => x.Id).ToHashSet()).Rows.Count(r => r.Remove) == 1022);
        }
        Console.WriteLine($"Index 1024 records, {bytes.Length} bytes x 1 write + 5 reads/hash/plans, {sw.ElapsedMilliseconds} ms, " +
            $"{GC.GetTotalAllocatedBytes(true) - allocated} allocated bytes, RSS {Environment.WorkingSet}");
        return Task.CompletedTask;
    }
}
