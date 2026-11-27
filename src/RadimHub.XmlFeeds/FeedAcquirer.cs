using System.Security.Cryptography;

namespace RadimHub.XmlFeeds;

public sealed class AcquisitionException(string code) : Exception(code);

public sealed class FeedAcquirer
{
    private readonly FeedCatalog catalog;
    private readonly WorkerClient worker;
    private readonly AcquisitionLimits limits;
    private readonly string staging, snapshots;

    public FeedAcquirer(FeedCatalog catalog, WorkerClient worker, AcquisitionLimits? limits = null)
    {
        this.catalog = catalog;
        this.worker = worker;
        this.limits = limits ?? new();
        this.limits.Validate();
        staging = Paths.DirectoryUnder(catalog.Root,"staging");
        snapshots = Paths.DirectoryUnder(catalog.Root,"snapshots");
    }

    private async Task<FileStream> Lock(CancellationToken ct)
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
        foreach (string path in Directory.EnumerateFiles(staging,"*.rhstage"))
        {
            ct.ThrowIfCancellationRequested();
            if (!Guid.TryParseExact(Path.GetFileNameWithoutExtension(path),"N",out _)) continue;
            Paths.CheckLinks(path);
            File.Delete(path);
        }
        foreach (string marker in Directory.EnumerateFiles(staging,"*.pending"))
        {
            ct.ThrowIfCancellationRequested();
            string hash = Path.GetFileNameWithoutExtension(marker);
            if (hash.Length!=64 || !hash.All(char.IsAsciiHexDigit)) continue;
            Paths.CheckLinks(marker);
            string target = Cache(hash);
            bool known = catalog.Use(s=>s.One("SELECT 1 FROM Snapshots WHERE hash=$p0",hash)!=null,false);
            if (!known && await Matches(target,hash,ct)) File.Delete(target);
            File.Delete(marker);
        }
    }
    public async Task<Acquisition> AcquireAsync(Guid feedId, Action<AcquisitionProgress>? progress = null,
        CancellationToken cancellation = default)
    {
        using var total = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        total.CancelAfter(limits.Total);
        var ct = total.Token;
        using var lease = await Lock(ct);
        await Recover(ct);
        var state = catalog.Load(feedId);
        if (!state.Definition.Enabled) throw new AcquisitionException("Inactive");
        catalog.Attempt(state,"Running");
        string? fallback = null;
        try
        {
            foreach (var source in state.Definition.Sources)
            {
                ct.ThrowIfCancellationRequested();
                try { return await AcquireSource(state,source,fallback,progress,ct); }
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
            catalog.Attempt(state,reason);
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

    private async Task<Acquisition> AcquireSource(FeedState state,Source source,string? fallback,
        Action<AcquisitionProgress>? progress,CancellationToken ct)
    {
        var validator = catalog.Validation(source.Id);
        if (validator != null && !await Matches(Cache(validator.Hash),validator.Hash,ct)) validator = null;
        var copy = new CopyPolicy(limits,progress);
        ISourceAdapter adapter = source.Kind == SourceKind.Http ? new HttpSource(limits,copy,new SecretVault(catalog)) : new FileSource(limits,copy);
        string Fresh() => Path.Combine(staging,Guid.NewGuid().ToString("N")+".rhstage");
        string raw = Fresh(), expanded = Fresh();
        async Task<VerifiedXml> Verify(Stream xml)
        {
            progress?.Invoke(new("Staged",xml.Length));
            var result = await worker.AnalyzeAsync(xml,limits,progress,ct);
            progress?.Invoke(new("Verified",result.Bytes));
            return result;
        }
        try
        {
            Transfer transfer;
            VerifiedXml result;
            string candidate = raw;
            using (var download = new FileStream(raw,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None,65536,true))
            {
                transfer = await adapter.Copy(source,download,validator,ct);
                download.Position = 0;
                if (transfer.Unchanged)
                {
                    using var cached = File.OpenRead(Cache(validator!.Hash));
                    result = await Verify(cached);
                    if (result.Hash != validator.Hash) throw new InvalidDataException("SnapshotCorrupt");
                }
                else if (source.Archive == ArchiveKind.None)
                {
                    download.Flush(true);
                    result = await Verify(download);
                }
                else
                {
                    candidate = expanded;
                    using var xml = new FileStream(expanded,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None,65536,true);
                    await Archives.Expand(source,download,xml,limits,ct);
                    xml.Flush(true);
                    xml.Position = 0;
                    result = await Verify(xml);
                }
            }
            string cache = Cache(result.Hash);
            string? marker = null;
            if (!transfer.Unchanged)
            {
                ct.ThrowIfCancellationRequested();
                if (File.Exists(cache))
                {
                    if (!await Matches(cache,result.Hash,ct)) File.Move(candidate,cache,overwrite:true);
                }
                else
                {
                    marker = Path.Combine(staging,result.Hash+".pending");
                    using (var pending = new FileStream(marker,FileMode.CreateNew,FileAccess.Write,FileShare.None)) pending.Flush(true);
                    File.Move(candidate,cache);
                }
            }
            ct.ThrowIfCancellationRequested();
            var success = new Acquisition(source.Id,result.Hash,result.Bytes,result.Nodes,result.Paths,DateTimeOffset.UtcNow,
                transfer.Modified,fallback,transfer.Unchanged);
            catalog.Success(state,success,transfer.Endpoint == null ? null : new(result.Hash,transfer.Endpoint,transfer.ETag,transfer.Modified));
            if (marker != null) Cleanup(marker);
            return success;
        }
        finally
        {
            Cleanup(raw);
            Cleanup(expanded);
        }
    }
    private static void Cleanup(string owned)
    {
        try { File.Delete(owned); }
        catch (IOException) { /* Recovery retries after the acquisition lease is released. */ }
        catch (UnauthorizedAccessException) { /* Do not misreport a committed acquisition. */ }
    }
}
