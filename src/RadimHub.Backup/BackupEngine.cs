namespace RadimHub.Backup;

public sealed record BackupArtifact(string FilePath, Guid BackupId, DateTimeOffset CreatedUtc, BackupKind Kind, string Sha256);

public sealed class BackupExportException(string componentId, Exception cause)
    : IOException($"Komponentu {componentId} se nepodařilo exportovat.", cause)
{
    public string ComponentId { get; } = componentId;
}

public sealed class BackupEngine(BackupRegistry registry, TimeProvider? timeProvider, Func<IDisposable>? enterLocalBackup)
{
    public BackupEngine(BackupRegistry registry, TimeProvider? timeProvider = null) : this(registry, timeProvider, null) { }

    private readonly BackupFormat _format = new(registry);
    internal TimeProvider Time { get; } = timeProvider ?? TimeProvider.System;
    internal BackupRegistry Registry => registry;

    // The host can keep a restore out from the first component read through local publication.
    internal IDisposable? EnterLocalBackup() => enterLocalBackup?.Invoke();

    // SPB-V2-CLEANUP: the global V1 document is no longer a public path; it stays internal for the shared restore projection,
    // the V1 restore journal and the qualification tests of the component adapters.
    internal BackupDocument Validate(ReadOnlyMemory<byte> bytes) => _format.Read(bytes);
    internal BackupDocument ValidateFile(string path) => Validate(BackupFiles.Read(path));

    internal Task<V2.VerifiedBackup> ReadInternalAsync(string path, string? selectPayload = null, CancellationToken token = default) =>
        new BackupContentReader(registry).ReadAsync(path, selectPayload, token);

    internal Task<V2.VerifiedBackup> ReadForPreviewAsync(Stream stableSource, V2.V2ReadSelection selection, CancellationToken token,
        Action<long>? progress = null) =>
        new V2.V2Reader(registry).VerifyAsync(stableSource, null, token, progress, selection: selection);

    internal async Task<V2BackupResult> ExportV2InternalAsync(string path, Guid operation, IReadOnlyCollection<string>? selection = null,
        string? externalPath = null, Guid? externalOperation = null, CancellationToken token = default,
        Action<V2PublicationPoint>? fault = null, bool removable = false)
    {
        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException("Internal backup publication requires Windows.");
        V2PublicationResult local;
        using (EnterLocalBackup())
            local = await BackupFiles.PublishV2Async(path, operation, registry,
                (output, ct) => WriteV2CandidateAsync(output, selection, ct), token, fault, removable: removable).ConfigureAwait(false);
        Guid mirrorId = externalOperation ?? Guid.NewGuid();
        var external = new V2PublicationResult(mirrorId,
            externalPath is null ? V2PublicationState.NotRequested : V2PublicationState.NotPerformed);
        if (externalPath is not null && local is { State: V2PublicationState.Verified, Receipt: { } seal })
            external = await BackupFiles.CopyV2Async(Path.GetDirectoryName(Path.GetFullPath(path))!, seal, externalPath,
                mirrorId, registry, token).ConfigureAwait(false);
        return new(local, external);
    }

    /// <summary>SPB-V2-ACTIVATE-RELEASE: a verified private copy of an existing archive (see <see cref="BackupFiles.ImportV2Async"/>).</summary>
    internal async Task<V2PublicationResult> ImportV2InternalAsync(string source, string path, Guid operation,
        CancellationToken token = default, bool removableSource = false)
    {
        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException("Internal backup publication requires Windows.");
        using (EnterLocalBackup())
            return await BackupFiles.ImportV2Async(source, path, operation, registry, token, removableSource).ConfigureAwait(false);
    }

    // The destination is exclusively owned by the internal caller. This produces a candidate, not an artifact.
    internal Task<V2.Manifest> WriteV2CandidateAsync(Stream output, IReadOnlyCollection<string>? selection,
        CancellationToken token, Action<long>? progress = null, Action? beforeArchiveCompletion = null, ManagedMode? scheduled = null)
    {
        var adapters = registry.Select(selection);
        return V2.V2Writer.WriteAsync(output, Guid.NewGuid(), Time.GetUtcNow(),
            adapters.Select(adapter => (Func<CancellationToken, ValueTask<V2.V2Capture>>)(ct => CaptureV2Async(adapter, ct))),
            token, progress, beforeArchiveCompletion: beforeArchiveCompletion, scheduled: scheduled);
    }

    private static async ValueTask<V2.V2Capture> CaptureV2Async(BackupAdapter adapter, CancellationToken token)
    {
        try
        {
            if (adapter.CaptureFiles is { } capture)
            {
                var snapshot = await capture(token).ConfigureAwait(false);
                try
                {
                    return new(adapter.Id, adapter.PayloadVersion, V2.V2Writer.Json(snapshot.Payload),
                        snapshot.Files, snapshot.Warnings, snapshot);
                }
                catch { snapshot.Dispose(); throw; }
            }
            var (payload, warnings) = await adapter.CaptureForV2Async(token).ConfigureAwait(false);
            return new(adapter.Id, adapter.PayloadVersion, V2.V2Writer.Json(payload), [], warnings);
        }
        catch (Exception error) when (error is IOException and not BackupReadException or UnauthorizedAccessException
            or InvalidDataException or System.Text.Json.JsonException or FormatException or OverflowException
            or ArgumentException and not ArgumentNullException)
        {
            throw new BackupExportException(adapter.Id, error);
        }
    }

    internal async Task<BackupArtifact> ExportManualAsync(string path, IReadOnlyCollection<string>? selection = null,
        CancellationToken cancellationToken = default)
    {
        path = Path.GetFullPath(path);
        cancellationToken.ThrowIfCancellationRequested();
        using var lease = EnterLocalBackup();
        var (bytes, document) = await CaptureAsync(Guid.NewGuid(), Time.GetUtcNow(), BackupKind.Manual, selection, cancellationToken)
            .ConfigureAwait(false);
        BackupFiles.PrepareLocalDirectory(Path.GetDirectoryName(path)!);
        return BackupFiles.PublishNew(path, bytes, document, identify: false).Artifact;
    }

    /// <summary>Copies an already completed backup. The destination directory must exist.</summary>
    internal string PublishCopy(BackupArtifact local, string externalDirectory)
    {
        byte[] bytes = BackupFiles.Read(local.FilePath);
        if (!BackupFiles.DigestMatches(bytes, local.Sha256))
            throw new InvalidDataException("Místní záloha se od ověření změnila.");
        var document = Validate(bytes);
        if (document.BackupId != local.BackupId || document.Kind != local.Kind || document.CreatedUtc != local.CreatedUtc)
            throw new InvalidDataException("Místní záloha neodpovídá očekávaným metadatům.");
        string target = Path.Combine(Path.GetFullPath(externalDirectory), Path.GetFileName(local.FilePath));
        return BackupFiles.PublishNew(target, bytes, document, identify: false).Artifact.FilePath;
    }

    internal async Task<(byte[] Bytes, BackupDocument Document)> CaptureAsync(Guid id, DateTimeOffset now, BackupKind kind,
        IReadOnlyCollection<string>? selection, CancellationToken token)
    {
        var adapters = registry.Select(selection);
        var entries = new List<BackupFormat.Entry>(adapters.Count);
        long payloadBytes = 0;
        foreach (var adapter in adapters)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                var payload = await adapter.Capture(token).ConfigureAwait(false);
                payloadBytes += BackupFormat.CheckPayload(payload);
                if (payloadBytes > BackupLimits.DocumentBytes) throw new InvalidDataException("Záloha překročila velikostní limit.");
                entries.Add(new(adapter.Id, adapter.PayloadVersion, payload));
            }
            catch (Exception error) when (error is not (OperationCanceledException or OutOfMemoryException))
            {
                throw new BackupExportException(adapter.Id, error);
            }
        }
        byte[] bytes = _format.Encode(id, now.ToUniversalTime(), kind, entries.ToArray());
        var document = Validate(bytes);
        token.ThrowIfCancellationRequested();
        return (bytes, document);
    }
}
