// Adapted from Boomhomer/Rozcestnik d37e013; isolated temporary data.
using System.Collections;
using System.Reflection;
using Rozcestnik;

internal static class FolderMetadataRegressionTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);
    private static readonly FolderMetadata Result = new(2, 3, 42, true, false);

    public static void Register(Action<string, Action> run)
    {
        Add("Metadata: parallel normalized requests share one running scan", Parallel);
        Add("Metadata: long running scan never expires and TTL starts on completion", CompletionTtl);
        Add("Metadata: completed cache is limited to 256 paths", Capacity);
        Add("Metadata: requests for other paths prune all expired entries", ExpiredEntries);
        Add("Metadata: canceling one waiter does not cancel another", CancelOne);
        Add("Metadata: abandoned UI waits do not poison the shared result", AbandonedWait);
        Add("Metadata: failed and canceled scans allow retry", RetryFailure);
        Add("Metadata: disposal stops waits but keeps blocked scan resources alive", Shutdown);
        Add("Metadata: two network requests cannot occupy both global slots", NetworkFairness);
        Add("Metadata: total active scans never exceed two", TotalConcurrency);
        Add("Metadata: unavailable, empty and nested real folders", RealFolders);
        return;

        void Add(string name, Func<Task> test) =>
            run(name, () => Task.Run(test).WaitAsync(Timeout).GetAwaiter().GetResult());
    }

    private static void Check(bool condition, string message = "Metadata assertion failed")
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static async Task Canceled(Task task)
    {
        try { await task.WaitAsync(Timeout); throw new InvalidOperationException("Wait was not canceled"); }
        catch (OperationCanceledException) { }
    }

    private static int CacheCount(FolderMetadataProvider provider) =>
        ((IDictionary)typeof(FolderMetadataProvider).GetField("_cache", BindingFlags.Instance | BindingFlags.NonPublic)!
            .GetValue(provider)!).Count;

    private static async Task Parallel()
    {
        using var scan = new BlockingScan();
        using var provider = new FolderMetadataProvider(scan.Scan, new Clock(), _ => false);
        string path = Path.GetFullPath("shared-folder");
        Task<FolderMetadata>[] requests = Enumerable.Range(0, 64).Select(index =>
            Task.Run(async () => await provider.GetAsync(
                index % 2 == 0 ? path : Path.Combine(path.ToUpperInvariant(), "."),
                CancellationToken.None))).ToArray();
        await scan.Started.Task.WaitAsync(Timeout);
        scan.Release(64);
        FolderMetadata[] results = await Task.WhenAll(requests);
        Check(scan.Calls == 1, "Parallel requests launched duplicate scans");
        Check(results.All(result => ReferenceEquals(result, Result)));
    }

    private static async Task CompletionTtl()
    {
        var clock = new Clock();
        using var scan = new BlockingScan();
        using var provider = new FolderMetadataProvider(scan.Scan, clock, _ => false);
        Task<FolderMetadata> first = provider.GetAsync("long-scan", CancellationToken.None);
        await scan.Started.Task.WaitAsync(Timeout);
        clock.Advance(TimeSpan.FromMinutes(20));
        Task<FolderMetadata> second = provider.GetAsync("long-scan", CancellationToken.None);
        scan.Release(2);
        await Task.WhenAll(first, second);
        Check(scan.Calls == 1, "Running scan expired");
        clock.Advance(TimeSpan.FromMinutes(4) + TimeSpan.FromSeconds(59));
        await provider.GetAsync("long-scan", CancellationToken.None);
        Check(scan.Calls == 1, "Result expired before five minutes after completion");
        clock.Advance(TimeSpan.FromSeconds(1));
        await provider.GetAsync("long-scan", CancellationToken.None);
        Check(scan.Calls == 2, "Completed result did not expire");
    }

    private static async Task Capacity()
    {
        var clock = new Clock();
        int calls = 0;
        using var provider = new FolderMetadataProvider((_, _) =>
        {
            Interlocked.Increment(ref calls);
            return Result;
        }, clock, _ => false);
        for (int index = 0; index < 257; index++)
        {
            await provider.GetAsync("capacity-" + index, CancellationToken.None);
            clock.Advance(TimeSpan.FromTicks(1));
        }
        Check(CacheCount(provider) == 256);
        await provider.GetAsync("capacity-256", CancellationToken.None);
        Check(calls == 257);
        await provider.GetAsync("capacity-0", CancellationToken.None);
        Check(calls == 258 && CacheCount(provider) == 256, "Oldest completion was not evicted");
    }

    private static async Task ExpiredEntries()
    {
        var clock = new Clock();
        using var provider = new FolderMetadataProvider((_, _) => Result, clock, _ => false);
        for (int index = 0; index < 3; index++)
            await provider.GetAsync("expired-" + index, CancellationToken.None);
        Check(CacheCount(provider) == 3);
        clock.Advance(TimeSpan.FromMinutes(5));
        await provider.GetAsync("fresh", CancellationToken.None);
        Check(CacheCount(provider) == 1, "Unrequested stale paths remain cached");
    }

    private static async Task CancelOne()
    {
        using var scan = new BlockingScan();
        using var provider = new FolderMetadataProvider(scan.Scan, new Clock(), _ => false);
        using var firstToken = new CancellationTokenSource();
        Task<FolderMetadata> first = provider.GetAsync("cancel-one", firstToken.Token);
        Task<FolderMetadata> other = provider.GetAsync("cancel-one", CancellationToken.None);
        await scan.Started.Task.WaitAsync(Timeout);
        firstToken.Cancel();
        await Canceled(first);
        Check(!other.IsCompleted && !scan.ScanToken.IsCancellationRequested);
        scan.Release();
        Check(await other == Result && scan.Calls == 1);
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        await Canceled(Task.Run(() => provider.GetAsync("not-started", canceled.Token)));
        Check(scan.Calls == 1, "Pre-canceled request started a scan");
    }

    private static async Task AbandonedWait()
    {
        using var scan = new BlockingScan();
        using var provider = new FolderMetadataProvider(scan.Scan, new Clock(), _ => false);
        using var oldGeneration = new CancellationTokenSource();
        Task<FolderMetadata> old = provider.GetAsync("generation", oldGeneration.Token);
        await scan.Started.Task.WaitAsync(Timeout);
        oldGeneration.Cancel();
        await Canceled(old);
        Task<FolderMetadata> current = provider.GetAsync("generation", CancellationToken.None);
        scan.Release();
        Check(await current == Result && scan.Calls == 1, "New generation did not share the existing scan");
    }

    private static async Task RetryFailure()
    {
        foreach (bool cancellation in new[] { false, true })
        {
            int calls = 0;
            using var provider = new FolderMetadataProvider((_, _) =>
            {
                if (Interlocked.Increment(ref calls) == 1)
                {
                    if (cancellation) throw new OperationCanceledException();
                    throw new IOException("Simulated scan failure");
                }
                return Result;
            }, new Clock(), _ => false);
            try
            {
                await provider.GetAsync("retry", CancellationToken.None);
                throw new InvalidOperationException("Scan failure was not delivered");
            }
            catch (Exception exception) when (exception is IOException or OperationCanceledException) { }
            Check(await provider.GetAsync("retry", CancellationToken.None) == Result && calls == 2);
        }
    }

    private static async Task Shutdown()
    {
        using var release = new ManualResetEventSlim();
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var provider = new FolderMetadataProvider((_, _) =>
        {
            started.SetResult();
            release.Wait(); // Model a synchronous system call that ignores cancellation.
            return Result;
        }, new Clock(), _ => false);
        Task<FolderMetadata> request = provider.GetAsync("blocked", CancellationToken.None);
        await started.Task.WaitAsync(Timeout);
        try
        {
            provider.Dispose();
            await Canceled(request);
            Check(!provider.DisposalCompletion.IsCompleted, "Resources disposed before physical scan ended");
            try
            {
                _ = provider.GetAsync("after-dispose", CancellationToken.None);
                throw new InvalidOperationException("Disposed provider accepted a request");
            }
            catch (ObjectDisposedException) { }
        }
        finally { release.Set(); }
        await provider.DisposalCompletion.WaitAsync(Timeout);
        Check(CacheCount(provider) == 0);
        provider.Dispose();
    }

    private static async Task NetworkFairness()
    {
        using var releaseNetwork = new ManualResetEventSlim();
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int networkCalls = 0;
        using var provider = new FolderMetadataProvider((path, token) =>
        {
            if (path.Contains("network-"))
            {
                Interlocked.Increment(ref networkCalls);
                started.TrySetResult();
                releaseNetwork.Wait(token);
            }
            return Result;
        }, new Clock(), path => path.Contains("network-"));
        Task<FolderMetadata> first = provider.GetAsync("network-a", CancellationToken.None);
        await started.Task.WaitAsync(Timeout);
        Task<FolderMetadata> second = provider.GetAsync("network-b", CancellationToken.None);
        try
        {
            Check(await provider.GetAsync("local", CancellationToken.None).WaitAsync(Timeout) == Result);
            Check(networkCalls == 1, "Second network scan occupied the reserved local capacity");
        }
        finally { releaseNetwork.Set(); }
        await Task.WhenAll(first, second);
        Check(networkCalls == 2);
        MethodInfo classify = typeof(FolderMetadataProvider).GetMethod("IsNetworkPath", BindingFlags.Static | BindingFlags.NonPublic)!;
        Check((bool)classify.Invoke(null, [@"\\server\share"])!);
        Check((bool)classify.Invoke(null, [@"\\?\UNC\server\share"])!);
        Check(!(bool)classify.Invoke(null, [Environment.GetFolderPath(Environment.SpecialFolder.Windows)])!);
        string? absentDrive = Enumerable.Range('A', 26).Select(letter => $"{(char)letter}:\\")
            .FirstOrDefault(root => !DriveInfo.GetDrives().Any(drive =>
                drive.Name.Equals(root, StringComparison.OrdinalIgnoreCase)));
        if (absentDrive is not null)
            Check((bool)classify.Invoke(null, [absentDrive])!, "Uncertain drive consumed local capacity");
    }

    private static async Task TotalConcurrency()
    {
        using var release = new ManualResetEventSlim();
        using var bothStarted = new CountdownEvent(2);
        var peakLock = new object();
        int active = 0, maximum = 0;
        using var provider = new FolderMetadataProvider((_, token) =>
        {
            int current = Interlocked.Increment(ref active);
            lock (peakLock) maximum = Math.Max(maximum, current);
            if (bothStarted.CurrentCount > 0) bothStarted.Signal();
            try { release.Wait(token); }
            finally { Interlocked.Decrement(ref active); }
            return Result;
        }, new Clock(), _ => false);
        Task<FolderMetadata>[] tasks = Enumerable.Range(0, 16)
            .Select(index => provider.GetAsync("concurrency-" + index, CancellationToken.None)).ToArray();
        try { Check(bothStarted.Wait(Timeout), "Two scan slots were not available"); }
        finally { release.Set(); }
        await Task.WhenAll(tasks);
        Check(maximum == 2, "Global concurrency exceeded two scans");
    }

    private static async Task RealFolders()
    {
        string root = Path.Combine(Path.GetTempPath(), "Rozcestnik-folder-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            using var provider = new FolderMetadataProvider();
            FolderMetadata empty = await provider.GetAsync(root, CancellationToken.None);
            Check(empty.IsAvailable && !empty.IsPartial && empty.FileCount == 0 && empty.TotalBytes == 0);
            FolderMetadata missing = await provider.GetAsync(Path.Combine(root, "missing"), CancellationToken.None);
            Check(!missing.IsAvailable);
            Check(!((await provider.GetAsync("", CancellationToken.None)).IsAvailable));
            string nested = Path.Combine(root, "nested");
            Directory.CreateDirectory(nested);
            Directory.CreateDirectory(Path.Combine(nested, "child"));
            File.WriteAllBytes(Path.Combine(nested, "one"), [1, 2, 3]);
            File.WriteAllBytes(Path.Combine(nested, "child", "two"), [4, 5]);
            FolderMetadata actual = await provider.GetAsync(nested, CancellationToken.None);
            Check(actual.IsAvailable && !actual.IsPartial && actual.FolderCount == 1 &&
                actual.FileCount == 2 && actual.TotalBytes == 5);
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    private sealed class Clock : TimeProvider
    {
        private long _ticks;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => Interlocked.Read(ref _ticks);
        public void Advance(TimeSpan elapsed) => Interlocked.Add(ref _ticks, elapsed.Ticks);
    }

    private sealed class BlockingScan : IDisposable
    {
        private readonly SemaphoreSlim _release = new(0);
        private int _calls;
        public int Calls => Volatile.Read(ref _calls);
        public CancellationToken ScanToken { get; private set; }
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public FolderMetadata Scan(string path, CancellationToken token)
        {
            Interlocked.Increment(ref _calls);
            ScanToken = token;
            Started.TrySetResult();
            _release.Wait(token);
            return Result;
        }
        public void Release(int count = 1) => _release.Release(count);
        public void Dispose() => _release.Dispose();
    }
}
