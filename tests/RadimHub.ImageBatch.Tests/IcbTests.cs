using System.Collections.Immutable;
using System.Security.Cryptography;
using RadimHub.Contracts;
using RadimHub.Core;
using RadimHub.ImageProcessing;
using RadimHub.Modules.ImageConverter;
using static Program;

/// <summary>IC-B B1: output planning, reservations and decisions outside the publication lock (F-01, F-02, F-03).</summary>
internal static class IcbTests
{
    private static string Full(TestDirectory t, string name) => Path.GetFullPath(t.PathOf(name));
    private static string Hash(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));
    private static ImageBatchSettings Settings(TestDirectory t, BatchCollisionPolicy policy) =>
        new() { OutputDirectory = t.PathOf("out"), CollisionPolicy = policy, Conversion = new() { Format = ImageFileFormat.Png } };

    private sealed class Resolver(Func<IReadOnlyList<BatchConflict>, CancellationToken, Task<IReadOnlyList<BatchConflictChoice>>> answer) : IBatchConflictResolver
    {
        internal readonly List<IReadOnlyList<BatchConflict>> Calls = [];
        public Task<IReadOnlyList<BatchConflictChoice>> ResolveAsync(IReadOnlyList<BatchConflict> conflicts, CancellationToken token)
        { lock (Calls) Calls.Add(conflicts); return answer(conflicts, token); }
    }

    internal static async Task Run(Func<string, Func<Task>, Task> test)
    {
        foreach (var policy in new[] { BatchCollisionPolicy.Overwrite, BatchCollisionPolicy.Number, BatchCollisionPolicy.Skip })
        await test("IC-B F-01 same output name of two inputs is planned deterministically: " + policy, async () =>
        {
            using var t = new TestDirectory();
            string a = t.Image("a/same.png", "#102030"), b = t.Image("b/same.png", "#c04020");
            var seen = new List<string>();
            for (int round = 0; round < 6; round++)
            {
                if (Directory.Exists(t.PathOf("out"))) Directory.Delete(t.PathOf("out"), true);
                var r = await new ImageBatchEngine().RunAsync(t.Request([new(a), new(b)], Settings(t, policy) with { Workers = 2 }));
                Check(r.Error is null && r.Items.Length == 2, System.Text.Json.JsonSerializer.Serialize(r));
                Check(r.Items[0].State == BatchItemState.Completed && r.Items[0].Image!.OutputPath == Full(t, "out/same.png"), System.Text.Json.JsonSerializer.Serialize(r.Items.Select(i => new { i.State, i.Image?.OutputPath, i.Error })));
                if (policy == BatchCollisionPolicy.Skip)
                    Check(r.Items[1].State == BatchItemState.Skipped && r.Items[1].Error!.Message.Contains("položka č. 1"), r.Items[1].Error?.Message ?? "");
                else Check(r.Items[1].State == BatchItemState.Completed && r.Items[1].Image!.OutputPath == Full(t, "out/same (1).png"));
                // Every completed result exists on disk with its own content; nothing of the batch was overwritten.
                var completed = r.Items.Where(i => i.State == BatchItemState.Completed).ToArray();
                Check(completed.Select(i => i.Image!.OutputPath).Distinct(StringComparer.OrdinalIgnoreCase).Count() == completed.Length);
                using (var first = new ImageMagick.MagickImage(t.PathOf("out/same.png")))
                    Check(first.GetPixels().GetPixel(0, 0).ToColor()!.R == 0x10, "First input's result was replaced by the second input");
                seen.Add(string.Join("|", r.Items.Select(i => i.State + ":" + i.Image?.OutputPath)));
                Check(OutputReservations.CountForTest == 0, "Reservations leaked");
            }
            Check(seen.Distinct().Count() == 1, "Planning depends on worker order: " + string.Join(" / ", seen.Distinct()));
            Evidence.Add(new { test = "icb-f01-batch-duplicate", policy = policy.ToString(), rounds = seen.Count, outcome = seen[0] });
            t.CleanTemps();
        });

        await test("IC-B F-01 Ask: all conflicts are decided once before any conversion", async () =>
        {
            using var t = new TestDirectory();
            string a = t.Image("a/x.png"), b = t.Image("b/x.png"), c = t.Image("c/y.png"), d = t.Image("out/z.png", "red");
            string existing = Full(t, "out/y.png"); File.WriteAllText(existing, "existing y");
            string zBefore = Hash(d);
            var settings = Settings(t, BatchCollisionPolicy.Ask);
            int filesAtDecision = -1;
            var resolver = new Resolver((conflicts, _) =>
            {
                filesAtDecision = Directory.GetFiles(t.PathOf("out")).Length;
                return Task.FromResult<IReadOnlyList<BatchConflictChoice>>(conflicts.Select(c => c.Kind switch
                {
                    BatchConflictKind.ExistingTarget => BatchConflictChoice.Overwrite,
                    BatchConflictKind.BatchDuplicate => BatchConflictChoice.Number,
                    _ => BatchConflictChoice.Number
                }).ToArray());
            });
            var r = await new ImageBatchEngine().RunAsync(t.Request([new(a), new(b), new(c), new(d)], settings), resolver);
            Check(r.Error is null, r.Error?.ToString() ?? "");
            Check(resolver.Calls.Count == 1, "Resolver calls: " + resolver.Calls.Count);
            var kinds = resolver.Calls[0].Select(c => (c.Index, c.Kind)).ToArray();
            Check(kinds.SequenceEqual([(1, BatchConflictKind.BatchDuplicate), (2, BatchConflictKind.ExistingTarget), (3, BatchConflictKind.SourceTarget)]),
                string.Join(",", kinds));
            Check(resolver.Calls[0][0].OtherIndex == 0 && !resolver.Calls[0][2].Allowed.Contains(BatchConflictChoice.Overwrite));
            Check(filesAtDecision == 2, "Outputs existed before the decision: " + filesAtDecision);
            Check(r.Items.All(i => i.State == BatchItemState.Completed), System.Text.Json.JsonSerializer.Serialize(r));
            Check(r.Items[1].Image!.OutputPath == Full(t, "out/x (1).png") && r.Items[2].Image!.OutputPath == existing &&
                r.Items[3].Image!.OutputPath == Full(t, "out/z (1).png"));
            Check(File.ReadAllText(existing) != "existing y" && Hash(d) == zBefore, "Approved overwrite or original protection failed");
            t.CleanTemps();
        });

        await test("IC-B F-01 Ask: keeping the first of duplicates records the others truthfully", async () =>
        {
            using var t = new TestDirectory();
            string a = t.Image("a/x.png"), b = t.Image("b/x.png"), c = t.Image("c/x.png");
            var resolver = new Resolver((conflicts, _) => Task.FromResult<IReadOnlyList<BatchConflictChoice>>(conflicts.Select(_ => BatchConflictChoice.Skip).ToArray()));
            var r = await new ImageBatchEngine().RunAsync(t.Request([new(a), new(b), new(c)], Settings(t, BatchCollisionPolicy.Ask)), resolver);
            Check(r.Items[0].State == BatchItemState.Completed && r.Items.Skip(1).All(i => i.State == BatchItemState.Skipped &&
                i.Error!.Message.Contains("položka č. 1") && i.Image is null));
            Check(Directory.GetFiles(t.PathOf("out")).Length == 1); t.CleanTemps();
        });

        await test("IC-B F-03 Ask without a resolver is refused before anything is written", async () =>
        {
            using var t = new TestDirectory(); string a = t.Image("a/x.png");
            Directory.CreateDirectory(t.PathOf("out")); File.WriteAllText(t.PathOf("out/x.png"), "keep");
            var r = await new ImageBatchEngine().RunAsync(t.Request([new(a)], Settings(t, BatchCollisionPolicy.Ask)));
            Check(r.Error?.Code == ImageErrorCode.InvalidOptions && r.Items.IsEmpty && File.ReadAllText(t.PathOf("out/x.png")) == "keep");
            using var tasks = new TaskService();
            using var lifetime = new CancellationTokenSource();
            using var service = new ImageBatchTaskService(tasks, lifetime.Token);
            var work = service.Start(t.Request([new(a)], Settings(t, BatchCollisionPolicy.Ask)));
            var result = await work.Completion;
            Check(result.Error?.Code == ImageErrorCode.InvalidOptions && File.ReadAllText(t.PathOf("out/x.png")) == "keep");
            await service.ShutdownAsync();
        });

        await test("IC-B F-02 a pending decision does not block publication of other operations", async () =>
        {
            using var t = new TestDirectory();
            string a = t.Image("a/x.png"), other = t.Image("b/other.png");
            var asked = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var release = new TaskCompletionSource<BatchConflictChoice>(TaskCreationOptions.RunContinuationsAsynchronously);
            var resolver = new Resolver(async (conflicts, token) =>
            {
                asked.TrySetResult();
                return [await release.Task.WaitAsync(token)];
            });
            var engine = new ImageBatchEngine { TestHooks = new() { BeforeRename = path =>
            {
                if (path.EndsWith("x.png", StringComparison.OrdinalIgnoreCase) && !File.Exists(path)) File.WriteAllText(path, "late file");
            } } };
            var pending = engine.RunAsync(t.Request([new(a)], Settings(t, BatchCollisionPolicy.Ask)), resolver);
            await asked.Task.WaitAsync(TimeSpan.FromSeconds(30));
            Check(resolver.Calls.Single().Single().Late, "Late conflict was not marked");
            var free = await new ImageBatchEngine().RunAsync(t.Request([new(other)], Settings(t, BatchCollisionPolicy.Skip) with { OutputDirectory = t.PathOf("out2") }))
                .WaitAsync(TimeSpan.FromSeconds(30));
            Check(free.Items.Single().State == BatchItemState.Completed, "Unrelated publication waited for the user decision");
            release.SetResult(BatchConflictChoice.Number);
            var r = await pending;
            Check(r.Items.Single().State == BatchItemState.Completed && r.Items.Single().Image!.OutputPath == Full(t, "out/x (1).png") &&
                File.ReadAllText(t.PathOf("out/x.png")) == "late file", System.Text.Json.JsonSerializer.Serialize(r));
            t.CleanTemps();
        });

        await test("IC-B F-02 an approved file that changes before publication is not replaced", async () =>
        {
            using var t = new TestDirectory(); string a = t.Image("a/x.png");
            Directory.CreateDirectory(t.PathOf("out")); string target = Full(t, "out/x.png"); File.WriteAllText(target, "approved");
            var resolver = new Resolver((conflicts, _) =>
            {
                File.Move(target, target + ".old"); File.WriteAllText(target, "swapped after the decision");
                return Task.FromResult<IReadOnlyList<BatchConflictChoice>>([BatchConflictChoice.Overwrite]);
            });
            var r = await new ImageBatchEngine().RunAsync(t.Request([new(a)], Settings(t, BatchCollisionPolicy.Ask)), resolver);
            Check(r.Items.Single().State == BatchItemState.Skipped && r.Items.Single().Error!.Message.Contains("změnil") &&
                File.ReadAllText(target) == "swapped after the decision", System.Text.Json.JsonSerializer.Serialize(r));
            t.CleanTemps();
        });

        await test("IC-B F-02 an approved file that changes after planning is revalidated at publication", async () =>
        {
            using var t = new TestDirectory(); string a = t.Image("a/x.png");
            Directory.CreateDirectory(t.PathOf("out")); string target = Full(t, "out/x.png"); File.WriteAllText(target, "approved");
            var resolver = new Resolver((conflicts, _) => Task.FromResult<IReadOnlyList<BatchConflictChoice>>([BatchConflictChoice.Overwrite]));
            var engine = new ImageBatchEngine { TestHooks = new() { BeforePublish = _ =>
            {
                if (File.ReadAllText(target) == "approved") { File.Move(target, target + ".old"); File.WriteAllText(target, "swapped after planning"); }
            } } };
            var r = await engine.RunAsync(t.Request([new(a)], Settings(t, BatchCollisionPolicy.Ask)), resolver);
            Check(r.Items.Single().State == BatchItemState.Skipped && r.Items.Single().Error!.Message.Contains("změnil") &&
                File.ReadAllText(target) == "swapped after planning", System.Text.Json.JsonSerializer.Serialize(r));
            t.CleanTemps();
        });

        await test("IC-B F-05 a rescan reuses only inspections of unchanged files", async () =>
        {
            using var t = new TestDirectory(); string a = t.Image("in/a.png"), b = t.Image("in/b.png");
            var catalog = new ImageSourceCatalog();
            var first = await catalog.ScanAsync([new(t.PathOf("in"))]);
            Check(first.Error is null && first.Items.Length == 2 && first.Items.All(i => i.Image is { Width: 32, Height: 24 }));
            using (var bigger = new ImageMagick.MagickImage(new ImageMagick.MagickColor("#ffffff"), 64, 48)) bigger.Write(b, ImageMagick.MagickFormat.Png);
            File.SetLastWriteTimeUtc(b, File.GetLastWriteTimeUtc(b).AddMinutes(1));
            string c = t.Image("more/c.png");
            var next = await catalog.ScanAsync(first.Items.Select(i => new ImageBatchInput(i.Path)).Append(new(c)), known: first.Items);
            var byPath = next.Items.ToDictionary(i => i.Path, StringComparer.OrdinalIgnoreCase);
            Check(next.Error is null && next.Items.Length == 3, next.Error?.Message ?? "count");
            Check(byPath[Path.GetFullPath(a)].Image is { Width: 32 } && byPath[Path.GetFullPath(b)].Image is { Width: 64, Height: 48 } &&
                byPath[Path.GetFullPath(c)].Image is { Width: 32 }, "Changed file kept its old inspection");
            // Items without a stamp of this library (for example built by a host) are never trusted.
            var foreign = first.Items.Select(i => new ImageSourceItem(i.Path, i.Root, i.Bytes, i.Image! with { Width = 999 }, null)).ToArray();
            var again = await catalog.ScanAsync(foreign.Select(i => new ImageBatchInput(i.Path)), known: foreign);
            Check(again.Items.All(i => i.Image!.Width != 999), "Unstamped item was reused");
        });

        await test("IC-B F-01 reservations of a running batch are respected by another batch", async () =>
        {
            using var t = new TestDirectory(); string a = t.Image("a/x.png"), b = t.Image("b/x.png");
            var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var slow = new ImageBatchEngine { TestHooks = new() { BeforePublish = _ => { entered.TrySetResult(); gate.Task.Wait(); } } };
            var first = Task.Run(() => slow.RunAsync(t.Request([new(a)], Settings(t, BatchCollisionPolicy.Skip))));
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(30));
            var second = await new ImageBatchEngine().RunAsync(t.Request([new(b)], Settings(t, BatchCollisionPolicy.Number)));
            gate.SetResult();
            var r = await first;
            Check(r.Items.Single().Image!.OutputPath == Full(t, "out/x.png") && second.Items.Single().Image!.OutputPath == Full(t, "out/x (1).png"),
                System.Text.Json.JsonSerializer.Serialize(new { r, second }));
            Check(OutputReservations.CountForTest == 0); t.CleanTemps();
        });

        // IC-B5 P2-01: an authorized overwrite never takes a name reserved by another running operation.
        foreach (bool existing in new[] { true, false })
        await test("IC-B5 P2-01 authorized overwrite respects a running batch's reservation, target " + (existing ? "exists" : "absent"), async () =>
        {
            using var t = new TestDirectory(); string a = t.Image("a/x.png"), b = t.Image("b/x.png");
            Directory.CreateDirectory(t.PathOf("out"));
            if (existing) File.WriteAllText(t.PathOf("out/x.png"), "old");
            var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var slow = new ImageBatchEngine { TestHooks = new() { BeforePublish = _ => { entered.TrySetResult(); gate.Task.Wait(); } } };
            var first = Task.Run(() => slow.RunAsync(t.Request([new(a)], Settings(t, BatchCollisionPolicy.Overwrite))));
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(30));
            string? secondHash = null;
            var second = await new ImageBatchEngine { TestHooks = new() { BeforePublish = _ => { } } }
                .RunAsync(t.Request([new(b)], Settings(t, BatchCollisionPolicy.Overwrite))).WaitAsync(TimeSpan.FromSeconds(30));
            if (second.Items.Single().Image?.OutputPath is { } secondPath) secondHash = Hash(secondPath);
            bool untouched = existing ? File.ReadAllText(t.PathOf("out/x.png")) == "old" : !File.Exists(t.PathOf("out/x.png"));
            gate.SetResult();
            var r = await first.WaitAsync(TimeSpan.FromSeconds(30));
            var report = System.Text.Json.JsonSerializer.Serialize(new { r, second });
            Check(untouched, "Reserved name was taken by the other operation: " + report);
            Check(r.Items.Single().State == BatchItemState.Completed && r.Items.Single().Image!.OutputPath == Full(t, "out/x.png"), report);
            Check(second.Items.Single().State == BatchItemState.Completed && second.Items.Single().Image!.OutputPath == Full(t, "out/x (1).png") &&
                Hash(t.PathOf("out/x (1).png")) == secondHash, report);
            Check(Directory.GetFiles(t.PathOf("out")).Length == 2 && OutputReservations.CountForTest == 0, report); t.CleanTemps();
        });

        foreach (var policy in new[] { BatchCollisionPolicy.Overwrite, BatchCollisionPolicy.Ask, BatchCollisionPolicy.Skip, BatchCollisionPolicy.Number })
        await test("IC-B5 P2-01 a reserved existing name is never replaced: " + policy, async () =>
        {
            using var t = new TestDirectory(); string a = t.Image("a/x.png");
            Directory.CreateDirectory(t.PathOf("out"));
            File.WriteAllText(t.PathOf("out/x.png"), "old");
            var foreign = new object();
            Check(OutputReservations.TryReserve(Full(t, "out/x.png"), foreign));
            try
            {
                var resolver = new Resolver((conflicts, _) => Task.FromResult<IReadOnlyList<BatchConflictChoice>>(
                    conflicts.Select(c => c.Allowed.Contains(BatchConflictChoice.Overwrite) ? BatchConflictChoice.Overwrite : BatchConflictChoice.Number).ToArray()));
                var r = await new ImageBatchEngine().RunAsync(t.Request([new(a)], Settings(t, policy)), policy == BatchCollisionPolicy.Ask ? resolver : null)
                    .WaitAsync(TimeSpan.FromSeconds(30));
                var report = System.Text.Json.JsonSerializer.Serialize(new { r, calls = resolver.Calls });
                Check(File.ReadAllText(t.PathOf("out/x.png")) == "old", "Reserved file replaced: " + report);
                var item = r.Items.Single();
                if (policy == BatchCollisionPolicy.Skip)
                    Check(item.State == BatchItemState.Skipped && item.Error?.Code == ImageErrorCode.Collision, report);
                else
                    Check(item.State == BatchItemState.Completed && item.Image!.OutputPath == Full(t, "out/x (1).png"), report);
                if (policy == BatchCollisionPolicy.Ask)
                    Check(resolver.Calls.Single().Single() is { Kind: BatchConflictKind.ReservedByOtherOperation } c &&
                        !c.Allowed.Contains(BatchConflictChoice.Overwrite), "Reserved name offered for replacement: " + report);
            }
            finally { OutputReservations.Release(foreign); }
            Check(OutputReservations.CountForTest == 0); t.CleanTemps();
        });
    }
}
