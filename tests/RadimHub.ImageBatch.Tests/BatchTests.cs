using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.AccessControl;
using System.Security.Principal;
using ImageMagick;
using RadimHub.Core;
using RadimHub.Contracts;
using RadimHub.Modules.ImageConverter;
using RadimHub.ImageProcessing;
using static Program;

internal static class BatchTests
{
    private static string Hash(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));
    private static void Good(ImageBatchResult result, int count) => Check(result.Error is null && !result.Canceled && result.Items.Length == count &&
        result.Items.All(i => i.State == BatchItemState.Completed), System.Text.Json.JsonSerializer.Serialize(result));
    private static ImageBatchSettings Settings(TestDirectory t, BatchCollisionPolicy policy = BatchCollisionPolicy.Skip) =>
        new() { OutputDirectory = t.PathOf("out"), CollisionPolicy = policy, Conversion = new() { Format = ImageFileFormat.Png } };
    /// <summary>Starts <paramref name="scenario"/> on a new STA thread and completes with it (its exceptions included).</summary>
    internal static Task Sta(Func<Task> scenario)
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try { scenario().GetAwaiter().GetResult(); done.SetResult(); }
            catch (Exception error) { done.SetException(error); }
        }) { IsBackground = true, Name = "C3 STA" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return done.Task;
    }

    internal static async Task Run(Func<string, Func<Task>, Task> test)
    {
        await test("C1 case-insensitive paths and real hardlink deduplication", async () =>
        {
            using var t = new TestDirectory(); string source = t.Image("input.png"); string alias = t.PathOf("alias.png");
            Check(CreateHardLinkW(alias, source, IntPtr.Zero)); string before = Hash(source);
            var r = await new ImageBatchEngine().RunAsync(t.Request([new(source), new(source.ToUpperInvariant()), new(alias)]));
            Good(r, 1); Check(r.Duplicates == 2 && before == Hash(source) && before == Hash(alias));
            Evidence.Add(new { test = "hardlink-dedup", r.Duplicates, before, after = Hash(source) }); t.CleanTemps();
        });
        await test("C1 real symlink and junction aliases, recursive junction cycle", async () =>
        {
            using var t = new TestDirectory(); string source = t.Image("src/input.png");
            string sym = t.PathOf("sym.png");
            Symlink(sym, source);
            Junction(t.PathOf("alias"), t.PathOf("src")); Junction(t.PathOf("src/loop"), t.PathOf("src"));
            var r = await new ImageBatchEngine().RunAsync(t.Request([new(source), new(sym), new(t.PathOf("alias"), true)]));
            Good(r, 1); Check(r.Duplicates == 2); t.CleanTemps();
            Evidence.Add(new { test = "symlink-junction-cycle", realSymlink = true, realJunction = true, r.Duplicates });
        });
        await test("C1 folder filtering and optional recursion", async () =>
        {
            using var t = new TestDirectory(); t.Image("src/top.PNG"); t.Image("src/sub/child.png"); File.WriteAllText(t.PathOf("src/ignored.txt"), "ignore");
            var engine = new ImageBatchEngine();
            Good(await engine.RunAsync(t.Request([new(t.PathOf("src"))])), 1);
            Good(await engine.RunAsync(t.Request([new(t.PathOf("src"), true)], Settings(t, BatchCollisionPolicy.Number))), 2); t.CleanTemps();
        });
        await test("C1 preserved tree with equal root names and nested paths", async () =>
        {
            using var t = new TestDirectory(); t.Image("a/photos/sub/x.png"); t.Image("b/photos/sub/x.png");
            var r = await new ImageBatchEngine().RunAsync(t.Request([new(t.PathOf("a/photos"), true), new(t.PathOf("b/photos"), true)],
                Settings(t) with { OutputMode = BatchOutputMode.PreserveDirectoryTree }));
            Good(r, 2); Check(File.Exists(t.PathOf("out/photos/sub/x.png")) && File.Exists(t.PathOf("out/photos (2)/sub/x.png"))); t.CleanTemps();
        });
        await test("C1 Converted beside each source and identical basenames", async () =>
        {
            using var t = new TestDirectory(); string a = t.Image("a/x.png"), b = t.Image("b/x.png");
            var r = await new ImageBatchEngine().RunAsync(t.Request([new(a), new(b)], Settings(t) with { OutputMode = BatchOutputMode.ConvertedBesideSource }));
            Good(r, 2); Check(File.Exists(t.PathOf("a/Converted/x.png")) && File.Exists(t.PathOf("b/Converted/x.png"))); t.CleanTemps();
        });
        foreach (BatchCollisionPolicy policy in Enum.GetValues<BatchCollisionPolicy>().Where(p => p != BatchCollisionPolicy.Ask))
        await test("C1 whole-batch source protection " + policy, async () =>
        {
            using var t = new TestDirectory(); string first = t.Image("input/x.png"), later = t.Image("out/x.png", "red");
            string before = Hash(later), firstBefore = Hash(first);
            var r = await new ImageBatchEngine().RunAsync(t.Request([new(first), new(later)], Settings(t, policy)));
            Check(r.Error is null && r.Items.Length == 2);
            if (policy == BatchCollisionPolicy.Number) { Good(r, 2); Check(r.Items.All(i => i.Image!.OutputPath != later)); }
            else Check(r.Items.All(i => i.Error?.Code == ImageErrorCode.SourceDestinationConflict));
            var beside = await new ImageBatchEngine().RunAsync(t.Request([new(first), new(later)],
                Settings(t, policy) with { OutputMode = BatchOutputMode.BesideSource }));
            if (policy == BatchCollisionPolicy.Number) Good(beside, 2);
            else Check(beside.Items.Length == 2 && beside.Items.All(i => i.Error?.Code == ImageErrorCode.SourceDestinationConflict));
            Check(Hash(later) == before && Hash(first) == firstBefore); t.CleanTemps();
            Evidence.Add(new { test = "whole-batch-source", policy = policy.ToString(), before, after = Hash(later), states = r.Items.Select(i => i.State.ToString()).ToArray() });
        });
        await test("C1 hardlink and junction destination aliases never overwrite a source", async () =>
        {
            using var t = new TestDirectory(); string source = t.Image("src/x.png"); Directory.CreateDirectory(t.PathOf("out"));
            Check(CreateHardLinkW(t.PathOf("out/x.png"), source, IntPtr.Zero)); string before = Hash(source);
            var engine = new ImageBatchEngine();
            var r = await engine.RunAsync(t.Request([new(source)], Settings(t, BatchCollisionPolicy.Overwrite)));
            Check(r.Items.Single().Error?.Code == ImageErrorCode.SourceDestinationConflict && Hash(source) == before);
            Junction(t.PathOf("junction"), t.PathOf("src"));
            r = await engine.RunAsync(t.Request([new(source)], Settings(t, BatchCollisionPolicy.Overwrite) with { OutputDirectory = t.PathOf("junction") }));
            Check(r.Items.Single().Error?.Code == ImageErrorCode.SourceDestinationConflict && Hash(source) == before); t.CleanTemps();
        });
        await test("C1 source symlink node is retained and output symlinks are refused", async () =>
        {
            using var t = new TestDirectory(); string source = t.Image("src/x.png"); Directory.CreateDirectory(t.PathOf("out"));
            string sym = t.PathOf("out/x.png"); Symlink(sym, source);
            string before = Hash(source);
            var r = await new ImageBatchEngine().RunAsync(t.Request([new(source), new(sym)], Settings(t, BatchCollisionPolicy.Overwrite)));
            Check(r.Items.Single().State != BatchItemState.Completed && Hash(source) == before && (File.GetAttributes(sym) & FileAttributes.ReparsePoint) != 0);
            t.CleanTemps();
        });
        await test("C1 invalid settings and incomplete enumeration never publish", async () =>
        {
            using var t = new TestDirectory(); string source = t.Image("x.png");
            foreach (var settings in new[] { Settings(t) with { Workers = 0 }, Settings(t) with { QueueCapacity = 0 }, Settings(t) with { MaxSources = 0 }, Settings(t) with { OutputDirectory = t.PathOf("NUL") } })
                Check((await new ImageBatchEngine().RunAsync(t.Request([new(source)], settings))).Error is not null);
            var r = await new ImageBatchEngine().RunAsync(t.Request([new(source), new(t.PathOf("missing.png"))]));
            Check(r.Error is not null && !Directory.Exists(t.PathOf("out"))); t.CleanTemps();
        });
        await test("C1 source and enumeration limits fail closed before outputs", async () =>
        {
            using var t = new TestDirectory(); string a = t.Image("a.png"), b = t.Image("b.png");
            var r = await new ImageBatchEngine().RunAsync(t.Request([new(a), new(b)], Settings(t) with { MaxSources = 1 }));
            Check(r.Error is not null && !Directory.Exists(t.PathOf("out")));
            using var canceled = new CancellationTokenSource(); canceled.Cancel();
            r = await new ImageBatchEngine().RunAsync(t.Request([new(a)]), cancellationToken: canceled.Token);
            Check(r.Canceled && r.Items.Length == 0 && !Directory.Exists(t.PathOf("out")));
        });
        await test("C2 output junction cannot be repointed or renamed during publication", async () =>
        {
            using var t = new TestDirectory(); string source = t.Image("src/x.png"); Directory.CreateDirectory(t.PathOf("real-output"));
            string junction = t.PathOf("junction"); Junction(junction, t.PathOf("real-output")); int checkedLocks = 0;
            var engine = new ImageBatchEngine { TestHooks = new() { BeforePublish = _ =>
            {
                try { using var mutate = WindowsFileSafety.Open(junction, WindowsFileSafety.Write, 7, 3, WindowsFileSafety.Backup | WindowsFileSafety.Reparse); throw new Exception("Reparse mutation handle admitted"); }
                catch (IOException) { checkedLocks++; }
                try { Directory.Move(junction, t.PathOf("moved-junction")); throw new Exception("Junction rename admitted"); }
                catch (IOException) { checkedLocks++; }
            } } };
            Good(await engine.RunAsync(t.Request([new(source)], Settings(t) with { OutputDirectory = junction })), 1);
            Check(checkedLocks == 2 && File.Exists(t.PathOf("real-output/x.png"))); t.CleanTemps();
            Evidence.Add(new { test = "junction-publication-lock", mutationAndRenameRefused = checkedLocks });
        });
        await test("C1 all source bytes and directory names stay pinned until batch exit", async () =>
        {
            using var t = new TestDirectory(); string a = t.Image("src/a.png"), b = t.Image("src/b.png"); int checkedLocks = 0;
            var engine = new ImageBatchEngine { TestHooks = new() { BeforePublish = _ =>
            {
                try { using var write = new FileStream(b, FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete); throw new Exception("Write admitted"); } catch (IOException) { }
                try { File.Move(b, t.PathOf("moved.png")); throw new Exception("Rename admitted"); } catch (IOException) { }
                try { Directory.Move(t.PathOf("src"), t.PathOf("moved")); throw new Exception("Directory rename admitted"); } catch (IOException) { }
                Interlocked.Increment(ref checkedLocks);
            } } };
            Good(await engine.RunAsync(t.Request([new(a), new(b)])), 2); Check(checkedLocks == 2);
            using var released = new FileStream(b, FileMode.Open, FileAccess.Write, FileShare.None); t.CleanTemps();
        });
        foreach (BatchCollisionPolicy policy in Enum.GetValues<BatchCollisionPolicy>().Where(p => p != BatchCollisionPolicy.Ask))
        await test("C2 12 concurrent batches targeting one name " + policy, async () =>
        {
            using var t = new TestDirectory(); string source = t.Image("src/x.png");
            string before = Hash(source);
            var engine = new ImageBatchEngine(); var request = t.Request([new(source)], Settings(t, policy));
            var results = await Task.WhenAll(Enumerable.Range(0, 12).Select(_ => engine.RunAsync(request)));
            int completed = results.Sum(r => r.Items.Count(i => i.State == BatchItemState.Completed));
            int skipped = results.Sum(r => r.Items.Count(i => i.State == BatchItemState.Skipped));
            Check(results.All(r => r.Error is null));
            Check(policy == BatchCollisionPolicy.Skip ? completed == 1 && skipped == 11 : completed == 12, System.Text.Json.JsonSerializer.Serialize(results));
            var outputs = Directory.GetFiles(t.PathOf("out"), "*.png");
            if (policy == BatchCollisionPolicy.Overwrite)
            {
                // IC-B5 P2-01: an authorized overwrite never takes a name reserved by another running batch; such a batch
                // numbers its output instead. How many batches overlap depends on timing, so the count of files is 1..12,
                // but every reported output exists and the files on disk are exactly the reported names.
                var reported = results.SelectMany(r => r.Items).Select(i => i.Image!.OutputPath!).ToHashSet(StringComparer.OrdinalIgnoreCase);
                Check(outputs.Length is >= 1 and <= 12 && reported.SetEquals(outputs.Select(Path.GetFullPath)),
                    System.Text.Json.JsonSerializer.Serialize(new { outputs, reported }));
            }
            else Check(outputs.Length == (policy == BatchCollisionPolicy.Number ? 12 : 1));
            foreach (string path in outputs) { using var image = new MagickImage(path); Check(image.Width == 32 && image.Height == 24); }
            Check(Hash(source) == before); t.CleanTemps();
            Evidence.Add(new { test = "concurrent-collisions", policy = policy.ToString(), batches = 12, completed, skipped, outputs = outputs.Length, sourceBefore = before, sourceAfter = Hash(source) });
        });
        // IC-F: the name is free when checked, but another operation reserves it before this batch does (the race of the
        // 12 concurrent batches above, made deterministic). Skip skips, Number and Overwrite number; nothing is replaced.
        foreach (BatchCollisionPolicy policy in Enum.GetValues<BatchCollisionPolicy>().Where(p => p != BatchCollisionPolicy.Ask))
        await test("C2 name reserved between check and reservation: " + policy, async () =>
        {
            using var t = new TestDirectory(); string source = t.Image("src/x.png");
            object other = new();
            var engine = new ImageBatchEngine { TestHooks = new() { BeforeReserve = path => OutputReservations.TryReserve(path, other) } };
            try
            {
                var result = await engine.RunAsync(t.Request([new(source)], Settings(t, policy)));
                var item = result.Items.Single();
                var outputs = Directory.Exists(t.PathOf("out")) ? Directory.GetFiles(t.PathOf("out")).Select(Path.GetFileName).ToArray() : [];
                if (policy == BatchCollisionPolicy.Skip)
                    Check(item.State == BatchItemState.Skipped && item.Error?.Code == ImageErrorCode.Collision && outputs.Length == 0,
                        System.Text.Json.JsonSerializer.Serialize(new { item, outputs }));
                else
                    Check(item.State == BatchItemState.Completed && outputs.SequenceEqual(["x (1).png"]), System.Text.Json.JsonSerializer.Serialize(new { item, outputs }));
                Evidence.Add(new { test = "reserved-between-check-and-reservation", policy = policy.ToString(), state = item.State.ToString(), outputs });
            }
            finally { OutputReservations.Release(other); }
            t.CleanTemps();
        });
        await test("C2 target guard blocks late external hardlink swap after identity check", async () =>
        {
            using var t = new TestDirectory(); string source = t.Image("src/x.png"); Directory.CreateDirectory(t.PathOf("out"));
            string target = t.PathOf("out/x.png"); File.WriteAllText(target, "old target"); string before = Hash(source);
            int raced = 0;
            var engine = new ImageBatchEngine { TestHooks = new() { BeforeRename = path =>
            {
                try { File.Delete(path); throw new Exception("Guard allowed target unlink"); } catch (IOException) { raced++; }
            } } };
            var r = await engine.RunAsync(t.Request([new(source)], Settings(t, BatchCollisionPolicy.Overwrite)));
            Check(raced == 1 && r.Items.Single().State == BatchItemState.Completed && Hash(source) == before,
                System.Text.Json.JsonSerializer.Serialize(new { raced, r, source = Hash(source), target = Hash(target), before }));
            Evidence.Add(new { test = "late-hardlink-swap-blocked", before, after = Hash(source), blockedUnlink = raced, state = r.Items.Single().State.ToString() }); t.CleanTemps();
        });
        await test("C2 late non-overwrite collision preserves the external winner", async () =>
        {
            using var t = new TestDirectory(); string source = t.Image("src/x.png");
            var engine = new ImageBatchEngine { TestHooks = new() { BeforeRename = path => File.WriteAllText(path, "external winner") } };
            var r = await engine.RunAsync(t.Request([new(source)], Settings(t)));
            Check(r.Items.Single().State == BatchItemState.Skipped && File.ReadAllText(t.PathOf("out/x.png")) == "external winner", System.Text.Json.JsonSerializer.Serialize(r)); t.CleanTemps();
        });
        await test("Late collisions ask for confirmation and a changed target is preserved", async () =>
        {
            using var t = new TestDirectory();
            string source = t.Image("src/x.png"), target = t.PathOf("out/x.png");
            string before = Hash(source);
            var engine = new ImageBatchEngine { TestHooks = new() { BeforeRename = path => File.WriteAllText(path, "external winner") } };
            int prompts = 0;
            var result = await engine.RunAsync(t.Request([new(source)], Settings(t, BatchCollisionPolicy.Overwrite)), null, default,
                (path, _) =>
                {
                    prompts++;
                    Check(string.Equals(path, Path.GetFullPath(target), StringComparison.OrdinalIgnoreCase) &&
                        File.ReadAllText(path) == "external winner");
                    File.Move(path, path + ".previous");
                    File.WriteAllText(path, "different file");
                    return Task.FromResult(true);
                });
            Check(prompts == 1 && result.Items.Single().State == BatchItemState.Skipped,
                System.Text.Json.JsonSerializer.Serialize(result));
            Check(File.ReadAllText(target) == "different file" && Hash(source) == before);
            t.CleanTemps();
        });
        foreach (string fault in new[] { "write", "disk-full", "flush", "cancel-before-publish" })
        await test("C2 incomplete output preserves old target: " + fault, async () =>
        {
            using var t = new TestDirectory(); string source = t.Image("src/x.png"); Directory.CreateDirectory(t.PathOf("out"));
            string target = t.PathOf("out/x.png"); File.WriteAllText(target, "previous complete target"); string before = Hash(target), origin = Hash(source);
            using var cancel = new CancellationTokenSource();
            var engine = new ImageBatchEngine { TestHooks = new()
            {
                Convert = fault is "write" or "disk-full" ? async (input, output, options, token) =>
                {
                    using var failing = new OutputFault(output, fault == "disk-full" ? 112 : 5);
                    return await new ImageProcessor().ConvertAsync(input, failing, options, token);
                } : null,
                BeforeFlush = fault == "flush" ? _ => throw WindowsFileSafety.Io(112) : null,
                BeforePublish = fault == "cancel-before-publish" ? _ => cancel.Cancel() : null
            } };
            var r = await engine.RunAsync(t.Request([new(source)], Settings(t, BatchCollisionPolicy.Overwrite)), cancellationToken: cancel.Token);
            Check(r.Items.Single().State is BatchItemState.Failed or BatchItemState.Canceled && Hash(target) == before && Hash(source) == origin);
            Evidence.Add(new { test = "failure-keeps-old-target", fault, before, after = Hash(target), simulatedDiskFull = fault == "disk-full" || fault == "flush" }); t.CleanTemps();
        });
        await test("C2 read-only target and real ACL denied directory fail without damage", async () =>
        {
            using var t = new TestDirectory(); string source = t.Image("src/x.png"); Directory.CreateDirectory(t.PathOf("out"));
            string target = t.PathOf("out/x.png"); File.WriteAllText(target, "old"); string before = Hash(target);
            File.SetAttributes(target, FileAttributes.ReadOnly);
            try
            {
                var r = await new ImageBatchEngine().RunAsync(t.Request([new(source)], Settings(t, BatchCollisionPolicy.Overwrite)));
                Check(r.Items.Single().State == BatchItemState.Failed && Hash(target) == before); t.CleanTemps();
            }
            finally { File.SetAttributes(target, FileAttributes.Normal); }
            var directory = new DirectoryInfo(t.PathOf("out")); var original = directory.GetAccessControl();
            var denied = directory.GetAccessControl();
            denied.AddAccessRule(new FileSystemAccessRule(WindowsIdentity.GetCurrent().User!, FileSystemRights.CreateFiles, AccessControlType.Deny));
            try
            {
                directory.SetAccessControl(denied);
                var failed = await new ImageBatchEngine().RunAsync(t.Request([new(source)], Settings(t, BatchCollisionPolicy.Overwrite)));
                Check(failed.Items.Single().State == BatchItemState.Failed && Hash(target) == before, System.Text.Json.JsonSerializer.Serialize(failed));
            }
            finally { directory.SetAccessControl(original); }
        });
        await test("C2 corrupt conversion never replaces a previous target", async () =>
        {
            using var t = new TestDirectory(); string source = t.PathOf("src.png"); File.WriteAllText(source, "not an image");
            Directory.CreateDirectory(t.PathOf("out")); string target = t.PathOf("out/src.png"); File.WriteAllText(target, "old"); string before = Hash(target);
            var r = await new ImageBatchEngine().RunAsync(t.Request([new(source)], Settings(t, BatchCollisionPolicy.Overwrite)));
            Check(r.Items.Single().State == BatchItemState.Failed && Hash(target) == before); t.CleanTemps();
        });
        await Lifecycle(test);
        await Stress(test);
    }

    internal static void Junction(string alias, string target)
    {
        var info = new ProcessStartInfo("cmd.exe") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        info.ArgumentList.Add("/c"); info.ArgumentList.Add("mklink"); info.ArgumentList.Add("/J"); info.ArgumentList.Add(Path.GetFullPath(alias)); info.ArgumentList.Add(Path.GetFullPath(target));
        using var process = Process.Start(info)!; string output = process.StandardOutput.ReadToEnd(); string error = process.StandardError.ReadToEnd(); process.WaitForExit();
        Check(process.ExitCode == 0, output + error);
    }
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)] private static extern bool CreateHardLinkW(string name, string existing, IntPtr security);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.U1)] private static extern bool CreateSymbolicLinkW(string name, string target, uint flags);
    /// <summary>
    /// A real file symbolic link (unprivileged flag 2). Without SeCreateSymbolicLinkPrivilege and developer mode Windows
    /// refuses it with 1314: the scenario then cannot run and is reported as NOT VERIFIED, never as passed.
    /// </summary>
    internal static void Symlink(string link, string target)
    {
        if (CreateSymbolicLinkW(link, target, 2)) return;
        int error = Marshal.GetLastWin32Error();
        if (error == 1314) throw new NotVerifiedException("symbolic links cannot be created here (1314: no SeCreateSymbolicLinkPrivilege, developer mode off)");
        throw new InvalidOperationException("CreateSymbolicLink: " + error);
    }

    private static async Task Lifecycle(Func<string, Func<Task>, Task> test)
    {
        foreach (bool encode in new[] { false, true })
        await test("C3 TaskService timeout waits for actual native " + (encode ? "encode callback" : "read callback"), async () =>
        {
            using var t = new TestDirectory(); string source = t.Image("src/x.png");
            if (encode) { using var large = new MagickImage(MagickColors.CornflowerBlue, 2400, 1600); large.Write(source, MagickFormat.Png); }
            string before = Hash(source);
            using var release = new ManualResetEventSlim();
            var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            bool timedOut = false;
            var processor = new ImageProcessor { EncodingProgressForTest = encode ? () =>
            { entered.TrySetResult(); if (!release.Wait(TimeSpan.FromSeconds(20))) timedOut = true; } : null };
            var engine = new ImageBatchEngine(processor) { TestHooks = !encode ? new()
            {
                Convert = async (input, output, options, token) =>
                { using var gate = new NativeReadGate(input, entered, release); return await processor.ConvertAsync(gate, output, options, token); }
            } : null };
            using var tasks = new TaskService(); var adapter = new ImageBatchTaskService(tasks, CancellationToken.None, engine);
            var work = adapter.Start(t.Request([new(source)], Settings(t) with { Conversion = new() { Format = encode ? ImageFileFormat.Avif : ImageFileFormat.Png } }));
            try
            {
                await entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
                Check(adapter.Cancel(work.Id));
                bool stopped = await tasks.StopAsync(TimeSpan.FromMilliseconds(40));
                Check(!stopped && !tasks.IsQuiescent && !adapter.IsQuiescent && !work.Completion.IsCompleted && tasks.Snapshot.Single().State == WorkState.Running);
                using var timeout = new CancellationTokenSource(30);
                try { await adapter.ShutdownAsync(timeout.Token); throw new Exception("Shutdown pretended to finish"); }
                catch (OperationCanceledException) { }
                Check(!work.Completion.IsCompleted && !adapter.IsQuiescent);
                Evidence.Add(new { test = "native-timeout", stage = encode ? "encode" : "decode", taskStateBeforeRelease = tasks.Snapshot.Single().State.ToString(), stopped, resourcesStillOwned = !adapter.IsQuiescent });
            }
            finally { release.Set(); }
            var result = await work.Completion.WaitAsync(TimeSpan.FromSeconds(10));
            await adapter.ShutdownAsync(); Check(await tasks.StopAsync(TimeSpan.FromSeconds(3)));
            Check(result.Canceled && result.Items.All(i => i.State == BatchItemState.Canceled) && tasks.Snapshot.Single().State == WorkState.Canceled && adapter.IsQuiescent && !timedOut);
            Check(Hash(source) == before && !Directory.EnumerateFiles(t.PathOf("out")).Any()); t.CleanTemps();
            using (var unlocked = new FileStream(source, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { }
            Evidence.Add(new { test = "native-return-finished", stage = encode ? "encode" : "decode", taskStateAfterRelease = tasks.Snapshot.Single().State.ToString(), serviceQuiescent = tasks.IsQuiescent, adapterQuiescent = adapter.IsQuiescent, sourceUnchanged = Hash(source) == before });
        });
        await test("C3 TaskService observes real output write cancellation and cleanup", async () =>
        {
            using var t = new TestDirectory(); string source = t.Image("x.png");
            var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var engine = new ImageBatchEngine { TestHooks = new() { Convert = async (input, output, options, token) =>
            { using var gated = new GatedOutput(output, entered, release.Task); return await new ImageProcessor().ConvertAsync(input, gated, options, token); } } };
            using var tasks = new TaskService(); var adapter = new ImageBatchTaskService(tasks, CancellationToken.None, engine);
            var work = adapter.Start(t.Request([new(source)], Settings(t)));
            try { await entered.Task.WaitAsync(TimeSpan.FromSeconds(10)); adapter.Cancel(work.Id); Check(!await tasks.StopAsync(TimeSpan.FromMilliseconds(30)) && !work.Completion.IsCompleted); }
            finally { release.TrySetResult(); }
            Check((await work.Completion).Canceled); await adapter.ShutdownAsync(); Check(await tasks.StopAsync(TimeSpan.FromSeconds(3))); t.CleanTemps();
        });
        foreach (bool cancel in new[] { false, true })
        await test("C3 transaction rollback after isolated rename before commit " + (cancel ? "cancel" : "I/O failure"), async () =>
        {
            using var t = new TestDirectory(); string source = t.Image("src/x.png"); Directory.CreateDirectory(t.PathOf("out"));
            string target = t.PathOf("out/x.png"); File.WriteAllText(target, "previous target"); string before = Hash(target);
            using var stop = new CancellationTokenSource(); int reached = 0;
            var engine = new ImageBatchEngine { TestHooks = new() { BeforeCommit = () =>
            {
                reached++;
                try { Check(Hash(target) == before, "Uncommitted output visible"); } catch (IOException) { /* TxF may deny a reader until commit/rollback. */ }
                if (cancel) stop.Cancel(); else throw WindowsFileSafety.Io(112);
            } } };
            var r = await engine.RunAsync(t.Request([new(source)], Settings(t, BatchCollisionPolicy.Overwrite)), cancellationToken: stop.Token);
            Check(reached == 1 && Hash(target) == before && r.Items.Single().State == (cancel ? BatchItemState.Canceled : BatchItemState.Failed), System.Text.Json.JsonSerializer.Serialize(new { reached, r, before, after = Hash(target) })); t.CleanTemps();
            Evidence.Add(new { test = "transaction-rollback-after-rename", cancel, before, after = Hash(target), unpublishedBeforeCommit = true });
        });
        await test("C3 lifetime cancellation is recorded as Canceled through TaskService", async () =>
        {
            using var t = new TestDirectory(); string source = t.Image("x.png");
            var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var engine = new ImageBatchEngine { TestHooks = new() { Convert = async (input, output, options, token) =>
            { entered.TrySetResult(); await release.Task; return await new ImageProcessor().ConvertAsync(input, output, options, token); } } };
            using var tasks = new TaskService(); using var life = new CancellationTokenSource();
            var adapter = new ImageBatchTaskService(tasks, life.Token, engine); var work = adapter.Start(t.Request([new(source)]));
            try { await entered.Task.WaitAsync(TimeSpan.FromSeconds(10)); await life.CancelAsync(); Check(!work.Completion.IsCompleted); }
            finally { release.TrySetResult(); }
            Check((await work.Completion).Canceled); await adapter.ShutdownAsync(); Check(await tasks.StopAsync(TimeSpan.FromSeconds(3)));
            Check(tasks.Snapshot.Single().State == WorkState.Canceled); t.CleanTemps();
        });
        await test("C3 batch item failure is visible in TaskService and result", async () =>
        {
            using var t = new TestDirectory(); string source = t.PathOf("x.png"); File.WriteAllText(source, "bad input");
            using var tasks = new TaskService(); var adapter = new ImageBatchTaskService(tasks, CancellationToken.None);
            var work = adapter.Start(t.Request([new(source)])); var result = await work.Completion; await adapter.ShutdownAsync();
            Check(await tasks.StopAsync(TimeSpan.FromSeconds(3)) && result.Items.Single().State == BatchItemState.Failed && tasks.Snapshot.Single().State == WorkState.Failed); t.CleanTemps();
        });
        // The module creates WinForms controls (drag and drop needs OLE), which requires an STA thread; Main of this test
        // program is async and therefore MTA. The scenario runs whole on its own STA thread, without a message pump.
        await test("C3 module navigation preserves batch, shutdown and Dispose guard", () => Sta(async () =>
        {
            using var t = new TestDirectory(); string seed = t.Image("seed.png");
            for (int i = 0; i < 200; i++) { Directory.CreateDirectory(t.PathOf("src")); File.Copy(seed, t.PathOf("src/x" + i + ".png")); }
            using var tasks = new TaskService(); using var module = new ImageConverterModule();
            using var host = new ModuleHost([module], new HubPaths(t.PathOf("data")), tasks);
            var screen = host.Open("ImageConverter");
            // This is a non-interactive lifecycle test; no WinForms message pump.
            SynchronizationContext.SetSynchronizationContext(null);
            var work = module.Batches.Start(t.Request([new(t.PathOf("src"))]));
            host.Home(); Check(ReferenceEquals(screen, host.Open("ImageConverter")) && !screen.IsDisposed);
            try { module.Dispose(); throw new Exception("Premature module dispose"); } catch (InvalidOperationException) { }
            Check(await host.ShutdownAsync(TimeSpan.FromSeconds(10))); Check(await tasks.StopAsync(TimeSpan.FromSeconds(3)));
            Check((await work.Completion).Canceled && host.CanDispose); host.Dispose(); Check(screen.IsDisposed); t.CleanTemps();
            try { module.Batches.Start(t.Request([new(seed)])); throw new Exception("Disposed adapter accepted work"); }
            catch (InvalidOperationException) { }
        }));
        await test("C3 producer and worker failures drain before returning", async () =>
        {
            using var t = new TestDirectory(); string a = t.Image("a.png"), b = t.Image("b.png"); int running = 0;
            var engine = new ImageBatchEngine { TestHooks = new() { Convert = async (_, _, _, _) =>
            { Interlocked.Increment(ref running); try { await Task.Delay(20); throw new InvalidOperationException("Injected worker fault"); } finally { Interlocked.Decrement(ref running); } } } };
            var result = await engine.RunAsync(t.Request([new(a), new(b)]), new InlineProgress(_ => { }));
            Check(result.Error is not null && running == 0); t.CleanTemps();
            result = await new ImageBatchEngine().RunAsync(t.Request([new(a), new(b)]), new InlineProgress(_ => throw new InvalidOperationException("Injected reporter fault")));
            Check(result.Error is not null); t.CleanTemps();
        });
    }
    private static async Task Stress(Func<string, Func<Task>, Task> test)
    {
        await test("C3 stress 2000 real sources, bounded queue and all origin hashes", async () =>
        {
            using var t = new TestDirectory(); string seed = t.Image("seed.png"); string hash = Hash(seed); Directory.CreateDirectory(t.PathOf("src"));
            for (int i = 0; i < 2000; i++) File.Copy(seed, t.PathOf("src/x" + i + ".png"));
            var p = Process.GetCurrentProcess(); p.Refresh(); int handlesBefore = p.HandleCount; long memoryBefore = p.WorkingSet64;
            var watch = Stopwatch.StartNew(); int observedActive = 0, observedQueued = 0;
            var result = await new ImageBatchEngine().RunAsync(t.Request([new(t.PathOf("src"))], Settings(t) with { QueueCapacity = 3 }), new InlineProgress(value =>
            { observedActive = Math.Max(observedActive, value.Active); observedQueued = Math.Max(observedQueued, value.Queued); }));
            Good(result, 2000); Check(result.PeakActive == 2 && result.PeakQueued <= 3 && observedActive <= 2 && observedQueued <= 3);
            foreach (string path in Directory.EnumerateFiles(t.PathOf("src"))) Check(Hash(path) == hash, "Origin modified: " + path);
            foreach (string path in Directory.EnumerateFiles(t.PathOf("out"))) { using var decoded = new MagickImage(path); Check(decoded.Width == 32 && decoded.Height == 24); }
            Check(Directory.GetFiles(t.PathOf("out")).Length == 2000); t.CleanTemps();
            Directory.Move(t.PathOf("src"), t.PathOf("sources-released"));
            Check(EngineRuntime.Budget.ActiveCount == 0 && EngineRuntime.Budget.ReservedRam == 0 && EngineRuntime.Budget.ReservedDisk == 0 && !Directory.EnumerateFiles(EngineRuntime.Root, "work-*").Any() && !Directory.EnumerateFiles(Path.Combine(EngineRuntime.Root, "cache")).Any());
            p.Refresh();
            Evidence.Add(new { test = "stress", sources = 2000, outputsDecoded = 2000, sourceSha256 = hash, allSourceHashesUnchanged = true,
                result.PeakActive, result.PeakQueued, observedActive, observedQueued, elapsedMilliseconds = watch.Elapsed.TotalMilliseconds, handlesBefore, handlesAfter = p.HandleCount,
                workingSetBefore = memoryBefore, workingSetAfter = p.WorkingSet64, peakWorkingSet = p.PeakWorkingSet64, sourceDirectoryReleased = true });
        });
        await test("C3 cancellation with blocked producer drains queued items and preserves prior completions", async () =>
        {
            using var t = new TestDirectory(); string seed = t.Image("seed.png"); Directory.CreateDirectory(t.PathOf("src"));
            for (int i = 0; i < 100; i++) File.Copy(seed, t.PathOf("src/x" + i + ".png"));
            using var stop = new CancellationTokenSource(); int started = 0;
            var engine = new ImageBatchEngine { TestHooks = new() { BeforePublish = _ => { if (Interlocked.Increment(ref started) == 3) stop.Cancel(); } } };
            var r = await engine.RunAsync(t.Request([new(t.PathOf("src"))], Settings(t) with { Workers = 1, QueueCapacity = 1 }), cancellationToken: stop.Token);
            Check(r.Canceled && r.Items.Count(i => i.State == BatchItemState.Completed) == 2 && r.Items.Count(i => i.State == BatchItemState.Canceled) == 98 && r.PeakQueued <= 1);
            Check(Directory.GetFiles(t.PathOf("out"), "*.png").Length == 2 && Directory.GetFiles(t.PathOf("src")).Length == 100); t.CleanTemps();
            Evidence.Add(new { test = "cancel-drains", completed = 2, canceled = 98, r.PeakQueued });
        });
    }
}

internal sealed class InlineProgress(Action<ImageBatchProgress> action) : IProgress<ImageBatchProgress>
{ public void Report(ImageBatchProgress value) => action(value); }

internal sealed class NativeReadGate(Stream inner, TaskCompletionSource entered, ManualResetEventSlim release) : Stream
{
    private int _starts;
    public override int Read(byte[] b, int o, int c) => Read(b.AsSpan(o, c));
    public override int Read(Span<byte> buffer)
    {
        if (inner.Position == 0 && Interlocked.Increment(ref _starts) == 2)
        { entered.TrySetResult(); if (!release.Wait(TimeSpan.FromSeconds(20))) throw new IOException("Native gate timed out"); }
        return inner.Read(buffer);
    }
    public override bool CanRead => true; public override bool CanWrite => false; public override bool CanSeek => true;
    public override long Length => inner.Length; public override long Position { get => inner.Position; set => inner.Position = value; }
    public override long Seek(long o, SeekOrigin s) => inner.Seek(o, s); public override void Flush() { }
    public override void Write(byte[] b, int o, int c) => throw new NotSupportedException(); public override void SetLength(long v) => throw new NotSupportedException();
}

internal sealed class GatedOutput(Stream inner, TaskCompletionSource entered, Task release) : Stream
{
    public override bool CanWrite => true; public override bool CanRead => false; public override bool CanSeek => false;
    public override async ValueTask WriteAsync(ReadOnlyMemory<byte> b, CancellationToken token = default)
    { await inner.WriteAsync(b[..Math.Min(7, b.Length)], token); entered.TrySetResult(); await release; token.ThrowIfCancellationRequested(); await inner.WriteAsync(b[Math.Min(7, b.Length)..], token); }
    public override void Write(byte[] b, int o, int c) => throw new NotSupportedException();
    public override void Flush() => inner.Flush(); public override long Length => throw new NotSupportedException();
    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
    public override int Read(byte[] b, int o, int c) => throw new NotSupportedException();
    public override long Seek(long o, SeekOrigin s) => throw new NotSupportedException(); public override void SetLength(long v) => throw new NotSupportedException();
}

internal sealed class OutputFault(Stream inner, int error) : Stream
{
    public override bool CanWrite => true; public override bool CanRead => false; public override bool CanSeek => false;
    public override void Write(byte[] buffer, int offset, int count)
    { inner.Write(buffer, offset, Math.Min(count, 7)); throw WindowsFileSafety.Io(error); }
    public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken token = default)
    { inner.Write(buffer.Span[..Math.Min(buffer.Length, 7)]); throw WindowsFileSafety.Io(error); }
    public override void Flush() => inner.Flush(); public override long Length => throw new NotSupportedException();
    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
    public override int Read(byte[] b, int o, int c) => throw new NotSupportedException();
    public override long Seek(long o, SeekOrigin s) => throw new NotSupportedException(); public override void SetLength(long v) => throw new NotSupportedException();
}
