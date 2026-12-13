using static BackupV2.Container;

namespace BackupV2;

internal static class PublicationChecks
{
    private const long Limit = 1024 * 1024;

    public static async Task RunAsync(string root)
    {
        int scenarios = 0;
        foreach (var point in new[] { PublishPoint.Created, PublishPoint.BeforeFlush, PublishPoint.Flushed,
            PublishPoint.BeforeVerify, PublishPoint.Verified, PublishPoint.BeforeRename })
        {
            await RunFailureAsync((source, target) => Publish(source, target, fault: (actual, _) =>
            {
                if (actual == point)
                    throw new IOException("Injected " + point);
            }));
            scenarios++;
        }

        await RunFailureAsync((source, target) => Publish(source, target, write: async (stream, token) =>
        {
            await stream.WriteAsync(new byte[8], token);
            throw new IOException("Injected mid-write failure.");
        }));
        await RunFailureAsync((source, target) => Publish(source, target, fault: (point, file) =>
        {
            if (point == PublishPoint.BeforeVerify)
            {
                file.Position = 0;
                file.WriteByte(0);
                file.Flush();
            }
        }));
        // Both caps are smaller than the fixture. The second permits payload data but rejects final ZIP metadata.
        await RunFailureAsync((source, target) => Publish(source, target, limit: 32));
        await RunFailureAsync((source, target) => Publish(source, target, limit: 400));
        await RunFailureAsync(async (source, target) =>
        {
            using var cancel = new CancellationTokenSource();
            await Publish(source, target, write: async (stream, token) =>
            {
                await stream.WriteAsync(new byte[8], token);
                cancel.Cancel();
                token.ThrowIfCancellationRequested();
            }, token: cancel.Token);
        });
        await RunFailureAsync((source, target) => Publish(source, target, fault: (point, _) =>
        {
            if (point == PublishPoint.BeforeRename)
                throw new UnauthorizedAccessException("Injected destination access denial.");
        }));
        scenarios += 6;

        using (var stage = new OwnedStage(root))
        using (var local = new OwnedStage(root))
        using (var mirror = new OwnedStage(root))
        {
            var uncertain = await Publish(stage, local, fault: (point, _) =>
            {
                if (point == PublishPoint.Renamed)
                    throw new IOException("Injected loss of publish acknowledgement.");
            });
            Require(!uncertain.Confirmed && await Publication.ReconcileAsync(uncertain.Seal, CancellationToken.None),
                "Lost local acknowledgement did not reconcile.");
            using (var retry = new OwnedStage(root))
                await MustFailAsync(() => Publish(retry, local), "Publish without replacement");
            string target = uncertain.Seal.Path;
            using (var locked = new FileStream(target, FileMode.Open, FileAccess.Read, FileShare.None))
                Require(!await Publication.ReconcileAsync(uncertain.Seal, CancellationToken.None), "Locked evidence was certified.");
            Require(await Publication.ReconcileAsync(uncertain.Seal, CancellationToken.None), "Retry affected existing publication.");
            scenarios += 3;

            using (var interrupted = new OwnedStage(root))
                await MustFailAsync(() => Publish(interrupted, mirror, write: async (output, token) =>
                {
                    await output.WriteAsync("{}"u8.ToArray(), token);
                    throw new IOException("External transfer interruption.");
                }), "External transfer interruption");
            Require(await Publication.ReconcileAsync(uncertain.Seal, CancellationToken.None), "External failure invalidated local result.");

            using (var copyStage = new OwnedStage(root))
            {
                var copy = await Publish(copyStage, mirror, write: (output, token) => Publication.CopyAsync(uncertain.Seal, output, token),
                    fault: (point, _) =>
                    {
                        if (point == PublishPoint.Confirmed)
                            throw new IOException("Injected loss of external acknowledgement.");
                    });
                Require(!copy.Confirmed && copy.Seal.Sha256 == uncertain.Seal.Sha256
                    && await Publication.ReconcileAsync(copy.Seal, CancellationToken.None), "External receipt did not reconcile.");
            }
            scenarios += 2;
        }

        using (var stage = new OwnedStage(root))
        using (var target = new OwnedStage(root))
        {
            FileStream? competitor = null;
            try
            {
                await MustFailAsync(() => Publish(stage, target, fault: (point, _) =>
                {
                    if (point != PublishPoint.BeforeRename)
                        return;
                    competitor = target.Create(Publication.PublishedName);
                    competitor.WriteByte(42);
                    competitor.Flush();
                }), "Publish without replacement");
            }
            finally { competitor?.Dispose(); }
            Require(File.ReadAllBytes(Path.Combine(target.DirectoryPath, Publication.PublishedName)).SequenceEqual(new byte[] { 42 }),
                "Publication replaced a locked competing target.");
            scenarios++;
        }

        using (var first = new OwnedStage(root))
        using (var second = new OwnedStage(root))
        using (var target = new OwnedStage(root))
        {
            var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            int writers = 0;
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            PublicationResult?[] results = await Task.WhenAll(ContestAsync(first), ContestAsync(second));
            var winner = results.OfType<PublicationResult>().Single();
            Require(winner.Confirmed && await Publication.ReconcileAsync(winner.Seal, CancellationToken.None),
                "Concurrent publishers did not produce exactly one surviving result.");
            scenarios++;

            async Task<PublicationResult?> ContestAsync(OwnedStage stage)
            {
                try
                {
                    return await Publish(stage, target, token: timeout.Token, write: async (stream, token) =>
                    {
                        if (Interlocked.Increment(ref writers) == 2)
                            ready.SetResult();
                        await ready.Task.WaitAsync(token);
                        await WriteFixtureAsync(stream, token);
                    });
                }
                catch (IOException error) when (error.Message == "Publish without replacement") { return null; }
            }
        }

        using (var stage = new OwnedStage(root))
        using (var target = new OwnedStage(root))
        using (var adjacent = new OwnedStage(root))
        {
            string sentinel = Path.Combine(adjacent.DirectoryPath, "sentinel.bin");
            using (var file = adjacent.Create("sentinel.bin"))
                file.WriteByte(42);
            string link = Path.Combine(target.DirectoryPath, Publication.PublishedName);
            File.CreateSymbolicLink(link, sentinel);
            try
            {
                await MustFailAsync(() => Publish(stage, target), "Publish without replacement");
                Require(File.ReadAllBytes(sentinel).SequenceEqual(new byte[] { 42 }), "Link target was modified.");
            }
            finally { File.Delete(link); }
            scenarios++;
        }

        Console.WriteLine($"PASS publication, fault isolation, no-overwrite and external reconciliation cases={scenarios}");

        async Task RunFailureAsync(Func<OwnedStage, OwnedStage, Task> operation)
        {
            string pendingRoot;
            using (var source = new OwnedStage(root))
            using (var target = new OwnedStage(root))
            {
                pendingRoot = source.DirectoryPath;
                await using (var unrelated = target.Create("sentinel.bin"))
                    unrelated.WriteByte(12);
                await MustFailAsync(() => operation(source, target));
                Require(!File.Exists(Path.Combine(target.DirectoryPath, Publication.PublishedName))
                    && File.ReadAllBytes(Path.Combine(target.DirectoryPath, "sentinel.bin")).SequenceEqual(new byte[] { 12 }),
                    "A failed publication wrote to the target or affected its sentinel.");
            }
            Require(!Directory.Exists(pendingRoot), "Own staging survived a failed test.");
        }
    }

    private static Task<PublicationResult> Publish(OwnedStage staging, OwnedStage target, long limit = Limit,
        Func<Stream, CancellationToken, Task>? write = null, Action<PublishPoint, FileStream>? fault = null,
        CancellationToken token = default) =>
        Publication.PublishAsync(staging, target, write ?? WriteFixtureAsync, limit, fault, token);

    private static Task WriteFixtureAsync(Stream stream, CancellationToken token) =>
        WriteAsync(stream, [new("Synthetic", 1, new(2, () => new MemoryStream("{}"u8.ToArray()), true), [])], [], token);

    private static async Task MustFailAsync(Func<Task> action, string? message = null)
    {
        try { await action(); }
        catch (Exception error) when ((error is IOException or InvalidDataException or OperationCanceledException or UnauthorizedAccessException)
            && (message is null || error.Message.Contains(message, StringComparison.Ordinal)))
        { return; }
        throw new InvalidOperationException("Expected a failed publication.");
    }
}
