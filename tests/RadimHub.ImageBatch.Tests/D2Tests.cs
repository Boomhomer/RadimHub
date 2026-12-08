using System.Security.Cryptography;
using ImageMagick;
using RadimHub.ImageProcessing;
using static Program;

internal static class D2Tests
{
    internal static async Task Run(Func<string, Func<Task>, Task> test)
    {
        await test("D2a materialized nested files retain import roots and exclude removed/new siblings", async () =>
        {
            using var t = new TestDirectory(); string a = t.Image("root/sub/deep/kept.png");
            t.Image("root/sub/removed.png"); t.Image("root/new.png");
            string root = t.PathOf("root"); var original = SHA256.HashData(File.ReadAllBytes(a));
            var request = t.Request([new(a) { ImportRoot = root }], new() { OutputDirectory = t.PathOf("out"),
                OutputMode = BatchOutputMode.PreserveDirectoryTree, ValidateBeforeProcessing = true });
            var result = await new ImageBatchEngine().RunAsync(request);
            Check(result.Error is null && result.Items.Length == 1 && result.Items[0].Image?.OutputPath == Path.GetFullPath(t.PathOf("out/root/sub/deep/kept.jpg")), System.Text.Json.JsonSerializer.Serialize(result));
            Check(Directory.GetFiles(t.PathOf("out"), "*", SearchOption.AllDirectories).Length == 1);
            Check(original.AsSpan().SequenceEqual(SHA256.HashData(File.ReadAllBytes(a)))); t.CleanTemps();
            Evidence.Add(new { test = "materialized-tree", sourceBefore = Convert.ToHexString(original),
                sourceAfter = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(a))), result });
        });
        await test("D2a equal root names and several nested files preserve disambiguation", async () =>
        {
            using var t = new TestDirectory(); string a = t.Image("a/root/sub/one.png"), b = t.Image("a/root/two.png"), c = t.Image("b/root/three.png");
            var result = await new ImageBatchEngine().RunAsync(t.Request([new(a) { ImportRoot = t.PathOf("a/root") },
                new(b) { ImportRoot = t.PathOf("a/root") }, new(c) { ImportRoot = t.PathOf("b/root") }],
                new() { OutputDirectory = t.PathOf("out"), OutputMode = BatchOutputMode.PreserveDirectoryTree, ValidateBeforeProcessing = true }));
            Check(result.Items.All(i => i.State == BatchItemState.Completed));
            Check(File.Exists(t.PathOf("out/root/sub/one.jpg")) && File.Exists(t.PathOf("out/root/two.jpg")) && File.Exists(t.PathOf("out/root (2)/three.jpg")));
        });
        await test("D2a materialized file changed into directory is never expanded", async () =>
        {
            using var t = new TestDirectory(); string path = t.Image("source.png");
            var request = t.Request([new(path) { ImportRoot = t.Root }]);
            File.Delete(path); Directory.CreateDirectory(path); t.Image("source.png/hidden.png");
            var result = await new ImageBatchEngine().RunAsync(request);
            Check(result.Error?.Code == ImageErrorCode.InvalidOptions && result.Items.IsEmpty && !Directory.Exists(t.PathOf("out")));
        });
        await test("D2a root escape and recursive materialized input refused", async () =>
        {
            using var t = new TestDirectory(); string a = t.Image("one/a.png"); Directory.CreateDirectory(t.PathOf("other"));
            foreach (var input in new[] { new ImageBatchInput(a) { ImportRoot = t.PathOf("other") }, new(a, true) { ImportRoot = t.PathOf("one") } })
            { var r = await new ImageBatchEngine().RunAsync(t.Request([input])); Check(r.Error?.Code == ImageErrorCode.InvalidOptions && !Directory.Exists(t.PathOf("out"))); }
        });
        await test("D2a missing source rejects entire plan before first output", async () =>
        {
            using var t = new TestDirectory(); string a = t.Image("a.png"), b = t.Image("b.png");
            var request = t.Request([new(a) { ImportRoot = t.Root }, new(b) { ImportRoot = t.Root }], new() { OutputDirectory = t.PathOf("out"), ValidateBeforeProcessing = true });
            File.Delete(b); var r = await new ImageBatchEngine().RunAsync(request);
            Check(r.Error is not null && !Directory.Exists(t.PathOf("out")) && File.Exists(a));
        });
        await test("D2a changed bytes and format inspected from current pinned streams", async () =>
        {
            using var t = new TestDirectory(); string a = t.Image("a.png"), b = t.Image("b.png");
            var request = t.Request([new(a) { ImportRoot = t.Root }, new(b) { ImportRoot = t.Root }], new() { OutputDirectory = t.PathOf("out"), ValidateBeforeProcessing = true });
            using (var changed = new MagickImage(MagickColors.Red, 63, 37)) changed.Write(a, MagickFormat.Png);
            File.WriteAllText(b, "changed invalid input"); var hash = SHA256.HashData(File.ReadAllBytes(b));
            var result = await new ImageBatchEngine().RunAsync(request);
            Check(result.Items[0].Image is { Width: 63, Height: 37 } && result.Items[1].State == BatchItemState.Failed);
            Check(hash.AsSpan().SequenceEqual(SHA256.HashData(File.ReadAllBytes(b)))); t.CleanTemps();
        });
        await test("D2a file in output directory chain refused before output creation", async () =>
        {
            using var t = new TestDirectory(); string a = t.Image("a.png"), target = t.PathOf("blocked"); File.WriteAllText(target, "original");
            var r = await new ImageBatchEngine().RunAsync(t.Request([new(a)], new() { OutputDirectory = target + "/child", ValidateBeforeProcessing = true }));
            Check(r.Error?.Code == ImageErrorCode.InvalidOptions && File.ReadAllText(target) == "original"); t.CleanTemps();
        });
        await test("D2a unqualified remote output refused before creating directories", async () =>
        {
            using var t = new TestDirectory(); string a = t.Image("a.png"); string unc = "\\\\localhost\\" + t.Root[..1] + "$\\" + t.Root[3..] + "\\remote-out";
            var r = await new ImageBatchEngine().RunAsync(t.Request([new(a)], new() { OutputDirectory = unc, ValidateBeforeProcessing = true }));
            Check(r.Error is not null && !Directory.Exists(t.PathOf("remote-out"))); t.CleanTemps();
        });
        await test("D2a progress counters agree with real completed, skipped and failed results", async () =>
        {
            using var t = new TestDirectory(); string a = t.Image("a.png"), b = t.Image("b.png"), c = t.Image("c.png");
            File.WriteAllText(c, "invalid"); Directory.CreateDirectory(t.PathOf("out")); File.WriteAllText(t.PathOf("out/b.jpg"), "original target");
            var progress = new Capture(); var r = await new ImageBatchEngine().RunAsync(t.Request([new(a), new(b), new(c)],
                new() { OutputDirectory = t.PathOf("out"), ValidateBeforeProcessing = true }), progress);
            Check(r.Items[0].State == BatchItemState.Completed && r.Items[1].State == BatchItemState.Skipped && r.Items[2].State == BatchItemState.Failed);
            Check(progress.Last is { Total: 3, Finished: 3, Completed: 1, Skipped: 1, Failed: 1, Canceled: 0, Active: 0 });
            Check(File.ReadAllText(t.PathOf("out/b.jpg")) == "original target");
        });
        await test("D2a selected retry protects other originals including malformed images and hardlinks", async () =>
        {
            using var t = new TestDirectory(); string a = t.Image("a.png"), other = t.PathOf("original.jpg");
            File.WriteAllText(other, "malformed original must survive"); var hash = SHA256.HashData(File.ReadAllBytes(other));
            Directory.CreateDirectory(t.PathOf("out")); Check(C4Alternatives.Link(t.PathOf("out/a.jpg"), other));
            var request = new ImageBatchRequest([new(a) { ImportRoot = t.Root }], new() { OutputDirectory = t.PathOf("out"),
                CollisionPolicy = BatchCollisionPolicy.Overwrite, ValidateBeforeProcessing = true }, [a, other]);
            var result = await new ImageBatchEngine().RunAsync(request);
            Check(result.Items.Single().Error?.Code == ImageErrorCode.SourceDestinationConflict);
            Check(hash.AsSpan().SequenceEqual(SHA256.HashData(File.ReadAllBytes(other)))); t.CleanTemps();
        });
        await test("D2a missing protected original blocks retry before any output", async () =>
        {
            using var t = new TestDirectory(); string a = t.Image("a.png");
            var result = await new ImageBatchEngine().RunAsync(new([new(a)], new() { OutputDirectory = t.PathOf("out") }, [t.PathOf("missing.png")]));
            Check(result.Error is not null && !Directory.Exists(t.PathOf("out")));
        });
        await test("D2a import roots and protected inputs are immutable snapshots", () =>
        {
            using var t = new TestDirectory(); string a = t.Image("a.png"); var inputs = new List<ImageBatchInput> { new(a) { ImportRoot = t.Root } }; var protectedSources = new List<string> { a };
            var request = new ImageBatchRequest(inputs, new() { OutputDirectory = t.PathOf("out") }, protectedSources); inputs.Clear(); protectedSources.Clear();
            Check(request.Inputs.Single().ImportRoot == t.Root && request.ProtectedSources.Single() == a); return Task.CompletedTask;
        });
        await test("D2b CSV independent parser verifies UTF-8, semicolon, quotes, multiline and empty fields", async () =>
        {
            using var t = new TestDirectory(); string a = t.Image("Český; obrázek.png");
            var error = new ImageProcessingError(ImageErrorCode.InvalidImage, "Chyba; \"citace\"\r\nčeský řádek", "detail\nřádek");
            var row = CsvRow(a, error); string path = t.PathOf("report.csv");
            var result = await new ImageBatchCsvExporter().SaveAsync(path, [row]); Check(result.Succeeded, result.Error?.ToString() ?? "");
            byte[] bytes = File.ReadAllBytes(path); Check(bytes.AsSpan(0, 3).SequenceEqual(new byte[] { 239, 187, 191 }));
            using var parser = new Microsoft.VisualBasic.FileIO.TextFieldParser(path, System.Text.Encoding.UTF8) { HasFieldsEnclosedInQuotes = true, TrimWhiteSpace = false };
            parser.SetDelimiters(";"); var header = parser.ReadFields()!; var fields = parser.ReadFields()!;
            Check(header.Length == 40 && /* 35 + 5 target-size columns of IC-D */  fields.Length == header.Length && fields[0] == "Český; obrázek.png" && fields[15] == error.Message && fields[16] == error.Detail && fields[12] == "");
            Check(parser.EndOfData); t.CleanTemps();
        });
        await test("D2b CSV preserves existing reports, declared originals and hardlink aliases", async () =>
        {
            using var t = new TestDirectory(); string a = t.Image("original.csv"); var row = CsvRow(a); var hash = SHA256.HashData(File.ReadAllBytes(a));
            var exporter = new ImageBatchCsvExporter(); Check((await exporter.SaveAsync(a, [row])).Error?.Code == ImageErrorCode.SourceDestinationConflict);
            string alias = t.PathOf("alias.csv"); Check(C4Alternatives.Link(alias, a)); Check(!(await exporter.SaveAsync(alias, [row])).Succeeded);
            string existing = t.PathOf("report.csv"); File.WriteAllText(existing, "old report"); Check((await exporter.SaveAsync(existing, [row])).Error?.Code == ImageErrorCode.Collision);
            Check(File.ReadAllText(existing) == "old report" && hash.AsSpan().SequenceEqual(SHA256.HashData(File.ReadAllBytes(a)))); t.CleanTemps();
        });
        await test("D2b concurrent CSV publication has one winner and no unfinished report", async () =>
        {
            using var t = new TestDirectory(); string a = t.Image("a.png"); var exporter = new ImageBatchCsvExporter();
            var results = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => exporter.SaveAsync(t.PathOf("report.csv"), [CsvRow(a)])));
            Check(results.Count(r => r.Succeeded) == 1 && results.Count(r => r.Error?.Code == ImageErrorCode.Collision) == 7); t.CleanTemps();
        });
        await test("D2b canceled CSV cleans owned temp and never publishes partial content", async () =>
        {
            using var t = new TestDirectory(); string a = t.Image("a.png"); using var stop = new CancellationTokenSource();
            var row = CsvRow(a, new(ImageErrorCode.Io, new string('x', 200_000)));
            var task = new ImageBatchCsvExporter().SaveAsync(t.PathOf("report.csv"), Enumerable.Repeat(row, 1000), cancellationToken: stop.Token);
            Check(SpinWait.SpinUntil(() => Directory.GetFiles(t.Root, ".radimhub-*.tmp").Length > 0 || task.IsCompleted, 5000)); stop.Cancel();
            bool canceled = false; try { await task; } catch (OperationCanceledException) { canceled = true; }
            Check(canceled && !File.Exists(t.PathOf("report.csv"))); t.CleanTemps();
        });
        await test("D2b CSV rejects unqualified network publication", async () =>
        {
            using var t = new TestDirectory(); string a = t.Image("a.png"); string unc = "\\\\localhost\\" + t.Root[..1] + "$\\" + t.Root[3..] + "\\report.csv";
            var result = await new ImageBatchCsvExporter().SaveAsync(unc, [CsvRow(a)]); Check(!result.Succeeded && !File.Exists(t.PathOf("report.csv"))); t.CleanTemps();
        });
        await test("D2c preflight observer failure returns structured error and releases all sources", async () =>
        {
            using var t = new TestDirectory(); string a = t.Image("a.png");
            var result = await new ImageBatchEngine().RunAsync(t.Request([new(a)], new() { OutputDirectory = t.PathOf("out"), ValidateBeforeProcessing = true }),
                new InlineProgress(_ => throw new InvalidOperationException("Injected preflight observer fault")));
            Check(result.Error?.Code == ImageErrorCode.Io && !Directory.Exists(t.PathOf("out")));
            using var released = new FileStream(a, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        });
    }
    private static ImageBatchCsvRow CsvRow(string path, ImageProcessingError? error = null) => new(new(path, Path.GetDirectoryName(path)!, 10,
        new(ImageFileFormat.Png, 32, 24, 8, false, 1, "sRGB", false), null), new(0, path, "", BatchItemState.Failed, null, error), new());
    private sealed class Capture : IProgress<ImageBatchProgress>
    {
        internal ImageBatchProgress? Last;
        public void Report(ImageBatchProgress value)
        { Check(value.Finished == value.Completed + value.Skipped + value.Failed + value.Canceled && value.Finished <= value.Total); Last = value; }
    }
}
