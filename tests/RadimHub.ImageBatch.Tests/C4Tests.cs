using System.Runtime.InteropServices;
using System.Security.Cryptography;
using ImageMagick;
using RadimHub.Contracts;
using RadimHub.Core;
using RadimHub.Modules.ImageConverter;
using RadimHub.ImageProcessing;
using static Program;

internal static class C4Tests
{
    internal static string Hash(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));
    internal static ImageBatchSettings Settings(TestDirectory t, BatchCollisionPolicy policy = BatchCollisionPolicy.Skip) =>
        new() { OutputDirectory = t.PathOf("out"), CollisionPolicy = policy, Conversion = new() { Format = ImageFileFormat.Png } };
    internal static void Good(ImageBatchResult r, int count = 1) => Check(r.Error is null && !r.Canceled && r.Items.Length == count &&
        r.Items.All(i => i.State == BatchItemState.Completed), System.Text.Json.JsonSerializer.Serialize(r));
    internal static async Task Run(Func<string, Func<Task>, Task> test)
    {
        await test("C4a normalized UNC paths retain server/share and device paths stay rejected", () =>
        {
            Check(WindowsFileSafety.NormalizeFinalName(@"\\?\UNC\server\share\žluťoučký.png") == @"\\server\share\žluťoučký.png");
            Check(WindowsFileSafety.NormalizeFinalName(@"\\?\D:\fotky\x.png") == @"D:\fotky\x.png");
            try { SafeFiles.FullPath(@"\\.\NUL"); throw new Exception("Device path accepted"); } catch (ProcessingFailure) { }
            return Task.CompletedTask;
        });
        await test("C4a physical local domain and identity survive hardlink names", () =>
        {
            using var t = new TestDirectory(); string source = t.Image("x.png"), alias = t.PathOf("alias.png");
            Check(CreateHardLinkW(alias, source, IntPtr.Zero));
            using var a = File.OpenRead(source); using var b = File.OpenRead(alias);
            var fa = WindowsFileSafety.Describe(a.SafeFileHandle); var fb = WindowsFileSafety.Describe(b.SafeFileHandle);
            Check(!fa.Remote && fa.Domain.StartsWith("local:", StringComparison.Ordinal) && fa.Identity(a.SafeFileHandle) == fb.Identity(b.SafeFileHandle));
            Evidence.Add(new { test = "scoped-local-hardlink", fa.Domain, identity = fa.Identity(a.SafeFileHandle) });
            return Task.CompletedTask;
        });
        await test("C4a actual case-sensitive source can be read; distinct case IDs are never discarded", async () =>
        {
            using var t = new TestDirectory(); string directory = t.PathOf("case-source"); Directory.CreateDirectory(directory);
            SetCaseSensitive(directory, true);
            string a = t.Image("case-source/x.png"), b = t.Image("case-source/X.png", "red"); string ha = Hash(a), hb = Hash(b);
            Check(ha != hb); Good(await new ImageBatchEngine().RunAsync(t.Request([new(a)], Settings(t))));
            var r = await new ImageBatchEngine().RunAsync(t.Request([new(a), new(b)], Settings(t, BatchCollisionPolicy.Number)));
            Check(r.Error?.Code == ImageErrorCode.UnsupportedFeature && Hash(a) == ha && Hash(b) == hb); t.CleanTemps();
        });
        await test("C4a source capability does not grant unsafe case-sensitive publication", async () =>
        {
            using var t = new TestDirectory(); string source = t.Image("src.png"); Directory.CreateDirectory(t.PathOf("out")); SetCaseSensitive(t.PathOf("out"), true);
            var r = await new ImageBatchEngine().RunAsync(t.Request([new(source)], Settings(t)));
            Check(r.Items.Single().Error?.Code == ImageErrorCode.UnsupportedFeature && !Directory.EnumerateFiles(t.PathOf("out")).Any()); t.CleanTemps();
        });
        await test("C4a distinct case-sensitive directory roots are not silently merged", async () =>
        {
            using var t = new TestDirectory(); Directory.CreateDirectory(t.PathOf("case-roots")); SetCaseSensitive(t.PathOf("case-roots"), true);
            string a = t.Image("case-roots/A/x.png"), b = t.Image("case-roots/a/y.png", "red");
            string beforeA = Hash(a), beforeB = Hash(b);
            var r = await new ImageBatchEngine().RunAsync(t.Request([new(Path.GetDirectoryName(a)!), new(Path.GetDirectoryName(b)!)], Settings(t)));
            Check(r.Error?.Code == ImageErrorCode.UnsupportedFeature && !Directory.Exists(t.PathOf("out")) && Hash(a) == beforeA && Hash(b) == beforeB);
        });
        foreach (var policy in Enum.GetValues<BatchCollisionPolicy>().Where(p => p != BatchCollisionPolicy.Ask))
        await test("C4c no TxF for new target: " + policy, async () =>
        {
            using var t = new TestDirectory(); string source = t.Image("src.png"); string before = Hash(source); int transactions = 0;
            var engine = new ImageBatchEngine { TestHooks = new() { BeforeTransaction = () =>
            { Interlocked.Increment(ref transactions); throw new ProcessingFailure(ImageErrorCode.UnsupportedFeature, "Injected unavailable TxF"); } } };
            var r = await engine.RunAsync(t.Request([new(source)], Settings(t, policy))); Good(r);
            Check(transactions == 0 && before == Hash(source)); t.CleanTemps();
            Evidence.Add(new { test = "no-txf-new-output", policy = policy.ToString(), transactions, sourceBefore = before, sourceAfter = Hash(source) });
        });
        await test("C4c unavailable TxF rejects only existing overwrite and preserves both files", async () =>
        {
            using var t = new TestDirectory(); string source = t.Image("src.png"); Directory.CreateDirectory(t.PathOf("out"));
            string target = t.PathOf("out/src.png"); File.WriteAllText(target, "old complete target"); string before = Hash(target), origin = Hash(source); int transactions = 0;
            var engine = new ImageBatchEngine { TestHooks = new() { BeforeTransaction = () =>
            { transactions++; throw new ProcessingFailure(ImageErrorCode.UnsupportedFeature, "Injected unavailable TxF"); } } };
            var r = await engine.RunAsync(t.Request([new(source)], Settings(t, BatchCollisionPolicy.Overwrite)));
            Check(r.Items.Single().Error?.Code == ImageErrorCode.UnsupportedFeature && transactions == 1 && Hash(target) == before && Hash(source) == origin); t.CleanTemps();
        });
        await test("C4c existing local overwrite copies encoded bytes without re-encoding", async () =>
        {
            using var t = new TestDirectory(); string source = t.Image("src.png"); Directory.CreateDirectory(t.PathOf("out")); File.WriteAllText(t.PathOf("out/src.png"), "old");
            int conversions = 0, transactions = 0;
            var engine = new ImageBatchEngine { TestHooks = new()
            {
                Convert = (input, output, options, token) => { Interlocked.Increment(ref conversions); return new ImageProcessor().ConvertAsync(input, output, options, token); },
                BeforeTransaction = () => Interlocked.Increment(ref transactions)
            } };
            Good(await engine.RunAsync(t.Request([new(source)], Settings(t, BatchCollisionPolicy.Overwrite))));
            Check(conversions == 1 && transactions == 1); using var decoded = new MagickImage(t.PathOf("out/src.png")); Check(decoded.Width == 32); t.CleanTemps();
        });
        await test("C4c late source hardlink under new-target Overwrite cannot activate TxF", async () =>
        {
            using var t = new TestDirectory(); string source = t.Image("src.png"); string before = Hash(source); int transactions = 0;
            var engine = new ImageBatchEngine { TestHooks = new()
            {
                BeforeTransaction = () => transactions++,
                BeforeRename = path => Check(CreateHardLinkW(path, source, IntPtr.Zero))
            } };
            var r = await engine.RunAsync(t.Request([new(source)], Settings(t, BatchCollisionPolicy.Overwrite)));
            Check(r.Items.Single().State == BatchItemState.Skipped && transactions == 0 && Hash(source) == before && Hash(t.PathOf("out/src.png")) == before); t.CleanTemps();
            Evidence.Add(new { test = "late-source-alias-new-overwrite", transactions, before, after = Hash(source), outputAlias = Hash(t.PathOf("out/src.png")) });
        });
        foreach (var policy in Enum.GetValues<BatchCollisionPolicy>().Where(p => p != BatchCollisionPolicy.Ask))
        await test("C4b injected lost reply after real local rename: no deletion or retry " + policy, async () =>
        {
            using var t = new TestDirectory(); string source = t.Image("src.png"); string before = Hash(source); int attempts = 0;
            var engine = new ImageBatchEngine { TestHooks = new() { SimulateLostRenameReply = true, BeforeRename = _ => attempts++ } };
            var r = await engine.RunAsync(t.Request([new(source)], Settings(t, policy)));
            Check(r.Items.Single().Error?.Code == ImageErrorCode.PublicationUncertain && r.Items.Single().State == BatchItemState.Failed && attempts == 1);
            Check(Hash(source) == before && Directory.GetFiles(t.PathOf("out")).Length == 1);
            using var decoded = new MagickImage(t.PathOf("out/src.png")); Check(decoded.Width == 32); t.CleanTemps();
            Evidence.Add(new { test = "injected-lost-reply-after-local-rename", realSmbFailure = false, policy = policy.ToString(), attempts, outputRetained = true, error = r.Items.Single().Error });
        });
        await test("C4b injected ambiguous failure retains owned temp and publishes nothing", async () =>
        {
            using var t = new TestDirectory(); string source = t.Image("src.png"); int attempts = 0;
            var engine = new ImageBatchEngine { TestHooks = new() { SimulateRenameError = 64, BeforeRename = _ => attempts++ } };
            var r = await engine.RunAsync(t.Request([new(source)], Settings(t, BatchCollisionPolicy.Number)));
            Check(r.Items.Single().Error?.Code == ImageErrorCode.PublicationUncertain && !File.Exists(t.PathOf("out/src.png")) && attempts == 1);
            var leftovers = Directory.GetFiles(t.PathOf("out"), ".radimhub-batch-*.tmp");
            Check(leftovers.Length == 1 && r.Items.Single().Error!.Detail!.Contains(leftovers[0], StringComparison.Ordinal));
            Evidence.Add(new { test = "injected-uncertain-owned-temp", realSmbFailure = false, attempts, retainedTemps = leftovers.Length, diagnosis = r.Items.Single().Error });
            // Fixture owner removes its whole private tree AFTER the operation/report.
        });
        await test("C4b uncertain publication takes precedence over cancel in TaskService", async () =>
        {
            using var t = new TestDirectory(); string source = t.Image("src.png"); using var tasks = new TaskService(); Guid id = default;
            var assigned = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var engine = new ImageBatchEngine { TestHooks = new()
            {
                Convert = async (input, output, options, token) => { await assigned.Task; return await new ImageProcessor().ConvertAsync(input, output, options, token); },
                BeforeRename = _ => tasks.Cancel(id), SimulateLostRenameReply = true
            } };
            using var adapter = new ImageBatchTaskService(tasks, CancellationToken.None, engine);
            var work = adapter.Start(t.Request([new(source)], Settings(t))); id = work.Id; assigned.SetResult();
            var r = await work.Completion; await adapter.ShutdownAsync(); Check(await tasks.StopAsync(TimeSpan.FromSeconds(3)));
            Check(r.Items.Single().Error?.Code == ImageErrorCode.PublicationUncertain && tasks.Snapshot.Single().State == WorkState.Failed); t.CleanTemps();
        });
        await C4Alternatives.Run(test);
        await SmbLabTests.Run(test);
    }
    private static void SetCaseSensitive(string directory, bool enabled)
    {
        using var handle = WindowsFileSafety.Open(directory, 0x100, 7, 3, WindowsFileSafety.Backup);
        uint flags = enabled ? 1u : 0;
        Check(SetFileInformationByHandle(handle, 23, ref flags, 4), "Case flag: " + Marshal.GetLastWin32Error());
    }
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)] private static extern bool SetFileInformationByHandle(Microsoft.Win32.SafeHandles.SafeFileHandle file, int kind, ref uint info, uint size);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)] private static extern bool CreateHardLinkW(string name, string existing, IntPtr attributes);
}
