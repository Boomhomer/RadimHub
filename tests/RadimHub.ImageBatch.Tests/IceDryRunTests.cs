using RadimHub.ImageProcessing;
using static Program;

/// <summary>
/// IC-E4 (RH-042): the batch preview runs the planning of the batch without converting, creating files or folders and
/// without reserving a name. Its planned paths, collisions, sizes and refusals match what the batch then does on the same
/// disk; values known only after the conversion are reported as unknown.
/// </summary>
internal static class IceDryRunTests
{
    private static ImageBatchSettings Settings(TestDirectory t, BatchCollisionPolicy policy) => new()
    {
        OutputDirectory = t.PathOf("out"), CollisionPolicy = policy,
        Conversion = new() { Format = ImageFileFormat.Png, Resize = new() { Mode = ImageResizeMode.Fit, Width = 20, Height = 20 } }
    };

    private static string[] Tree(TestDirectory t) => Directory.GetFileSystemEntries(t.Root, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal).ToArray();

    internal static async Task Run(Func<string, Func<Task>, Task> test)
    {
        await test("IC-E4 preview matches the batch: names, numbering, duplicates, sizes; nothing written or reserved", async () =>
        {
            using var t = new TestDirectory();
            string a = Path.GetFullPath(t.Image("one/a.png")), b = Path.GetFullPath(t.Image("two/a.png")), c = Path.GetFullPath(t.Image("one/c.png"));
            Directory.CreateDirectory(t.PathOf("out")); File.WriteAllText(t.PathOf("out/c.png"), "existing");
            File.WriteAllText(t.PathOf("one/broken.png"), "not an image");
            var settings = Settings(t, BatchCollisionPolicy.Number);
            var inputs = new ImageBatchInput[] { new(a), new(b), new(c), new(t.PathOf("one/broken.png")) };
            var before = Tree(t);
            var preview = await new ImageBatchEngine().PreviewAsync(new(inputs, settings));
            Check(preview.Error is null && preview.Items.Length == 4 && preview.Policy == BatchCollisionPolicy.Number, "preview " + preview.Error?.Message);
            Check(Tree(t).SequenceEqual(before) && OutputReservations.CountForTest == 0, "preview wrote or reserved");
            var byPath = preview.Items.ToDictionary(i => i.SourcePath);
            Check(byPath[a] is { Outcome: BatchPreviewOutcome.Convert, Conflict: null, PredictedWidth: 20, PredictedHeight: 15 } pa && pa.PlannedOutputPath == Path.GetFullPath(t.PathOf("out/a.png")), "a");
            Check(byPath[b] is { Outcome: BatchPreviewOutcome.Number, Conflict: BatchConflictKind.BatchDuplicate } pb && pb.PlannedOutputPath == Path.GetFullPath(t.PathOf("out/a (1).png")), "b");
            Check(byPath[c] is { Outcome: BatchPreviewOutcome.Number, Conflict: BatchConflictKind.ExistingTarget } pc && pc.PlannedOutputPath == Path.GetFullPath(t.PathOf("out/c (1).png")), "c");
            Check(byPath[Path.GetFullPath(t.PathOf("one/broken.png"))] is { Outcome: BatchPreviewOutcome.Fail, PlannedOutputPath: null, Problem: not null }, "broken");

            var result = await new ImageBatchEngine().RunAsync(new(inputs, settings));
            foreach (var item in result.Items.Where(i => i.State == BatchItemState.Completed))
            {
                var planned = byPath[item.SourcePath];
                Check(item.Image!.OutputPath == planned.PlannedOutputPath && item.Image.Width == planned.PredictedWidth && item.Image.Height == planned.PredictedHeight,
                    $"batch differs: {item.Image.OutputPath} / {planned.PlannedOutputPath}");
            }
            Check(result.Items.Count(i => i.State == BatchItemState.Completed) == 3 && result.Items.Single(i => i.SourcePath.EndsWith("broken.png")).State == BatchItemState.Failed, "batch");
        });

        await test("IC-E4 preview by policy: skip, overwrite, ask, source target; unknown sizes; refused settings and sources", async () =>
        {
            using var t = new TestDirectory();
            string a = Path.GetFullPath(t.Image("src/a.png")), b = Path.GetFullPath(t.Image("src/b.png"));
            Directory.CreateDirectory(t.PathOf("out")); File.WriteAllText(t.PathOf("out/a.png"), "existing");
            var engine = new ImageBatchEngine();
            async Task<ImageBatchPreviewItem> One(ImageBatchSettings settings, string path) =>
                (await engine.PreviewAsync(new([new(a), new(b)], settings))).Items.Single(i => i.SourcePath == path);
            Check(await One(Settings(t, BatchCollisionPolicy.Skip), a) is { Outcome: BatchPreviewOutcome.Skip, PlannedOutputPath: null, Problem: not null }, "skip");
            Check(await One(Settings(t, BatchCollisionPolicy.Overwrite), a) is { Outcome: BatchPreviewOutcome.Overwrite } o && o.PlannedOutputPath == Path.GetFullPath(t.PathOf("out/a.png")), "overwrite");
            Check(await One(Settings(t, BatchCollisionPolicy.Ask), a) is { Outcome: BatchPreviewOutcome.Ask, Conflict: BatchConflictKind.ExistingTarget } q &&
                q.PlannedOutputPath == Path.GetFullPath(t.PathOf("out/a.png")), "ask");
            Check(await One(Settings(t, BatchCollisionPolicy.Ask), b) is { Outcome: BatchPreviewOutcome.Convert }, "ask without a conflict");
            Check(File.ReadAllText(t.PathOf("out/a.png")) == "existing", "existing file changed");

            // Beside the source in the same format: the output is the source itself and is never replaced.
            var beside = Settings(t, BatchCollisionPolicy.Overwrite) with { OutputMode = BatchOutputMode.BesideSource, OutputDirectory = null };
            Check(await One(beside, a) is { Outcome: BatchPreviewOutcome.Fail or BatchPreviewOutcome.Skip, Conflict: BatchConflictKind.SourceTarget }, "source target");

            var trim = Settings(t, BatchCollisionPolicy.Number) with { Conversion = Settings(t, BatchCollisionPolicy.Number).Conversion with { WhiteBorderTrim = new() { Enabled = true } } };
            Check(await One(trim, b) is { PredictedWidth: null, SizeNote: not null, Outcome: BatchPreviewOutcome.Convert }, "size after trim is unknown");
            var jpeg = new ImageBatchSettings { OutputDirectory = t.PathOf("out"), Conversion = new() { Format = ImageFileFormat.Jpeg },
                TargetSize = new() { MaxBytes = 5_000, AllowDownscale = true } };
            Check(await One(jpeg, b) is { PredictedWidth: 32, SizeNote: not null }, "downscale note");

            var invalid = await engine.PreviewAsync(new([new(a)], Settings(t, BatchCollisionPolicy.Number) with { Conversion = new() { Quality = 0 } }));
            Check(invalid.Error is not null && invalid.Items.IsEmpty, "invalid settings");
            var missing = await engine.PreviewAsync(new([new(t.PathOf("src/none.png"))], Settings(t, BatchCollisionPolicy.Number)));
            Check(missing.Error is not null, "missing source");
            var named = await engine.PreviewAsync(new([new(a), new(b)], Settings(t, BatchCollisionPolicy.Number) with { Naming = new() { Template = "{Name}-{Width}x{Height}" } }));
            Check(named.Items.Select(i => Path.GetFileName(i.PlannedOutputPath)).SequenceEqual(["a-20x15.png", "b-20x15.png"]), "template names");
            Check(!Directory.Exists(t.PathOf("out/sub")) && OutputReservations.CountForTest == 0, "reserved");

            using var cancel = new CancellationTokenSource(); cancel.Cancel();
            bool canceled = false;
            try { await engine.PreviewAsync(new([new(a)], Settings(t, BatchCollisionPolicy.Number)), cancel.Token); }
            catch (OperationCanceledException) { canceled = true; }
            Check(canceled, "cancellation");
        });
    }
}
