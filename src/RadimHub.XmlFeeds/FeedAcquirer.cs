using System.Security.Cryptography;
using Microsoft.Data.Sqlite;

namespace RadimHub.XmlFeeds;

public sealed class AcquisitionException(string code) : Exception(code);

public sealed class FeedAcquirer
{
    private readonly FeedCatalog catalog;
    private readonly WorkerClient worker;
    private readonly AcquisitionLimits limits;
    private readonly string staging, snapshots;
    private readonly WorkJournal journal;

    public FeedAcquirer(FeedCatalog catalog, WorkerClient worker, AcquisitionLimits? limits = null)
    {
        this.catalog = catalog;
        this.worker = worker;
        this.limits = limits ?? new();
        this.limits.Validate();
        staging = Paths.DirectoryUnder(catalog.Root,"staging");
        snapshots = Paths.DirectoryUnder(catalog.Root,"snapshots");
        journal = new(catalog,staging,snapshots);
    }
    public async Task<IReadOnlyList<RecoveryFinding>> RecoveryFindingsAsync(CancellationToken cancellation = default)
    {
        using var lease = await Lock(cancellation);
        return await journal.Findings(cancellation);
    }

    internal async Task<FileStream> Lock(CancellationToken ct)
    {
        string path = Path.Combine(staging,"acquisition.lock");
        Paths.CheckLinks(path);
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            try { return new(path,FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None); }
            catch (IOException e) when ((e.HResult & 65535) is 32 or 33) { await Task.Delay(50,ct); }
        }
    }
    private string Cache(string hash)
    {
        if (hash.Length != 64 || !hash.All(char.IsAsciiHexDigit)) throw new InvalidDataException("SnapshotId");
        var path = Path.Combine(snapshots,hash+".xml");
        Paths.CheckLinks(path);
        return path;
    }
    private static async Task<bool> Matches(string path,string hash,CancellationToken ct)
    {
        try
        {
            using var stream = File.OpenRead(path);
            return Convert.ToHexString(await SHA256.HashDataAsync(stream,ct)) == hash;
        }
        catch (FileNotFoundException) { return false; }
    }
    /// <summary>Rechecks the catalogued snapshot and returns its read-only handle at position zero. Caller disposes it.</summary>
    public async Task<Stream> OpenSnapshotAsync(string hash,CancellationToken cancellation = default)
    {
        var path = Cache(hash);
        var length = catalog.Use(s=>s.One("SELECT bytes FROM Snapshots WHERE hash=$p0",hash),false);
        if (length is not long bytes) throw new KeyNotFoundException("UnknownSnapshot");
        var stream = new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read,65536,true);
        try
        {
            if (stream.Length!=bytes || Convert.ToHexString(await SHA256.HashDataAsync(stream,cancellation))!=hash)
                throw new InvalidDataException("SnapshotCorrupt");
            stream.Position=0;
            return stream;
        }
        catch { stream.Dispose(); throw; }
    }
    public async Task RecoverAsync(CancellationToken cancellation = default)
    {
        using var lease = await Lock(cancellation);
        await Recover(cancellation);
    }
    private async Task Recover(CancellationToken ct)
    {
        catalog.RecoverAttempts();
        foreach (string stage in catalog.Use(s=>s.Strings("SELECT stage FROM WorkFiles"),false))
        {
            ct.ThrowIfCancellationRequested();
            await journal.Recover(stage,ct);
        }
    }
    public Task<Acquisition> AcquireAsync(Guid feedId, Action<AcquisitionProgress>? progress = null,
        CancellationToken cancellation = default, WorkerProgress? live = null,bool force=false,Action<Guid>? onSource=null) =>
        Acquire(feedId,progress,cancellation,live,force,onSource,null);

    internal async Task<Acquisition> Acquire(Guid feedId,Action<AcquisitionProgress>? progress,
        CancellationToken cancellation,WorkerProgress? live,bool force,Action<Guid>? onSource,Func<Source,long>? stagingBudget)
    {
        using var total = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        total.CancelAfter(limits.Total);
        var ct = total.Token;
        using var lease = await Lock(ct);
        await Recover(ct);
        var state = catalog.Load(feedId);
        if (!state.Definition.Enabled) throw new AcquisitionException("Inactive");
        // A suspended feed is not touched at all; Success checks again before it publishes (SPB-07D.4.4.1).
        if (catalog.IsFeedSuspended(feedId)) throw new AcquisitionException("RestoreSuspended");
        try {catalog.Attempt(state,"Running");}
        catch(InvalidOperationException e) when(e.Message=="RestoreSuspended") {throw new AcquisitionException(e.Message);}
        catch(SqliteException e) when(e.SqliteErrorCode==13) {throw new AcquisitionException("AuditStorageFull");}
        string? fallback = null;
        try
        {
            foreach (var source in state.Definition.Sources)
            {
                ct.ThrowIfCancellationRequested();
                if(catalog.IsFeedSuspended(feedId)) throw new AcquisitionException("RestoreSuspended");
                onSource?.Invoke(source.Id);
                if (source.ApprovalRequired)
                {
                    if (!state.Definition.Fallback || source == state.Definition.Sources[^1])
                        throw new AcquisitionException("ApprovalRequired");
                    fallback ??= "ApprovalRequired";
                    continue;
                }
                try { return await AcquireSource(state,source,fallback,progress,ct,live,force,stagingBudget); }
                catch (Exception ex) when (!ct.IsCancellationRequested && IsSourceFailure(ex))
                {
                    string reason = Reason(ex);
                    if (reason == "StorageFull" || !state.Definition.Fallback || source == state.Definition.Sources[^1]) throw new AcquisitionException(reason);
                    fallback ??= reason;
                }
            }
            throw new AcquisitionException("NoSource");
        }
        catch (Exception ex)
        {
            string reason = cancellation.IsCancellationRequested ? "Canceled" : ct.IsCancellationRequested ? "Timeout" : Reason(ex);
            try {catalog.Attempt(state,reason);}
            catch(SqliteException e) when(e.SqliteErrorCode==13) {throw new AcquisitionException("AuditStorageFull");}
            cancellation.ThrowIfCancellationRequested();
            if (ct.IsCancellationRequested) throw new TimeoutException("AcquisitionTimeout");
            throw new AcquisitionException(reason);
        }
    }

    private static bool IsSourceFailure(Exception e) => e is IOException or InvalidDataException or
        HttpRequestException or TimeoutException or UnauthorizedAccessException or CryptographicException or ICSharpCode.SharpZipLib.SharpZipBaseException;
    private static string Reason(Exception e) => e switch
    {
        AcquisitionException a => a.Message,
        InvalidOperationException { Message: "RestoreSuspended" } => "RestoreSuspended",
        HttpRequestException h when h.StatusCode != null => "HTTP"+(int)h.StatusCode,
        HttpRequestException => "HttpUnavailable",
        FileNotFoundException or DirectoryNotFoundException => "SourceMissing",
        TimeoutException => "Timeout",
        UnauthorizedAccessException => "AccessDenied",
        CryptographicException => "SecretUnavailable",
        EndOfStreamException => "Incomplete",
        InvalidDataException or ICSharpCode.SharpZipLib.SharpZipBaseException => "InvalidData",
        IOException io when (io.HResult & 65535) is 39 or 112 => "StorageFull",
        Microsoft.Data.Sqlite.SqliteException { SqliteErrorCode: 13 } => "StorageFull",
        IOException => "IO",
        _ => "Failed"
    };

    private async Task<Stream?> TryValidationSnapshot(string hash,CancellationToken ct)
    {
        try {return await OpenSnapshotAsync(hash,ct).ConfigureAwait(false);}
        catch(FileNotFoundException){return null;}
        catch(InvalidDataException e) when(e.Message=="SnapshotCorrupt"){return null;}
    }

    private async Task<Acquisition> AcquireSource(FeedState state,Source source,string? fallback,
        Action<AcquisitionProgress>? progress,CancellationToken ct, WorkerProgress? live,bool force,Func<Source,long>? stagingBudget)
    {
        var validator = force?null:catalog.Validation(source.Id);
        using var validated = validator==null?null:await TryValidationSnapshot(validator.Hash,ct);
        if(validated==null) validator=null;
        var copy = new CopyPolicy(limits,progress);
        ISourceAdapter adapter = source.Kind == SourceKind.Http ? new HttpSource(limits,copy,new SecretVault(catalog)) : new FileSource(limits,copy);
        string Fresh() => Path.Combine(staging,Guid.NewGuid().ToString("N")+".rhstage");
        string raw = Fresh(), expanded = Fresh();
        async Task<VerifiedXml> Verify(Stream xml)
        {
            progress?.Invoke(new("Staged",xml.Length));
            var result = await worker.AnalyzeAsync(xml,limits,progress,ct,live);
            progress?.Invoke(new("Verified",result.Bytes));
            return result;
        }
        try
        {
            Transfer transfer;
            VerifiedXml result;
            string candidate = raw;
            FileStream? download = null;
            long maximum = limits.InputBytes;
            try
            {
                transfer = await adapter.Copy(source,length=>{
                    maximum = Math.Min(limits.InputBytes,stagingBudget?.Invoke(source)??limits.InputBytes);
                    if(maximum<1 || length>maximum) throw new AcquisitionException("TransferDiskBudget");
                    download=journal.Create(raw);
                    return (download,maximum);
                },validator,ct);
                if(download!=null) download.Position=0;
                if (transfer.Unchanged)
                {
                    if(validated==null || validator==null) throw new InvalidDataException("UnverifiedNotModified");
                    result = state.LastSuccess is {} known && known.Hash==validator.Hash && known.Bytes==validated.Length
                        ? new(known.Hash,known.Bytes,known.Nodes,known.Paths) : await Verify(validated);
                    if (result.Hash != validator.Hash) throw new InvalidDataException("SnapshotCorrupt");
                }
                else if (source.Archive == ArchiveKind.None)
                {
                    download!.Flush(true);
                    result = await Verify(download);
                }
                else
                {
                    candidate = expanded;
                    using var xml = journal.Create(expanded);
                    await Archives.Expand(source,download!,xml,limits,ct,stagingBudget==null?null:maximum);
                    xml.Flush(true);
                    xml.Position = 0;
                    result = await Verify(xml);
                }
            }
            finally {download?.Dispose();}
            string cache = Cache(result.Hash);
            string? publishedStage = null;
            if (!transfer.Unchanged)
            {
                ct.ThrowIfCancellationRequested();
                if (File.Exists(cache))
                {
                    if (!catalog.Use(s=>s.One("SELECT 1 FROM Snapshots WHERE hash=$p0",result.Hash)!=null,false))
                        throw new IOException("UnclaimedTarget");
                    if (!await Matches(cache,result.Hash,ct))
                    {
                        string backup = Path.Combine(Paths.DirectoryUnder(staging,"quarantine"),
                            result.Hash+"-"+Guid.NewGuid().ToString("N")+".replaced");
                        journal.Publishing(candidate,result.Hash);
                        File.Replace(candidate,cache,backup);
                        publishedStage=Path.GetFileName(candidate);
                    }
                }
                else
                {
                    journal.Publishing(candidate,result.Hash);
                    File.Move(candidate,cache);
                    publishedStage = Path.GetFileName(candidate);
                }
            }
            ct.ThrowIfCancellationRequested();
            var success = new Acquisition(source.Id,result.Hash,result.Bytes,result.Nodes,result.Paths,DateTimeOffset.UtcNow,
                transfer.Modified,fallback,transfer.Unchanged);
            using var published=File.OpenRead(cache);
            try
            {
                return catalog.Success(state,success,transfer.Endpoint == null ? null :
                    new(result.Hash,transfer.Endpoint,transfer.ETag,transfer.Modified),publishedStage,WorkJournal.Identity(published));
            }
            catch(SqliteException e) when(e.SqliteErrorCode==13) {throw new AcquisitionException("AuditStorageFull");}
        }
        finally
        {
            await Cleanup(raw);
            await Cleanup(expanded);
        }
    }
    private async Task Cleanup(string owned)
    {
        try { await journal.Recover(Path.GetFileName(owned),CancellationToken.None); }
        catch (IOException) { /* Recovery retries after the acquisition lease is released. */ }
        catch (UnauthorizedAccessException) { /* Do not misreport a committed acquisition. */ }
    }
}
