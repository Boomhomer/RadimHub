using RadimHub.XmlProcessing;

namespace RadimHub.XmlFeeds;

public sealed record RecordSample(string Hash,string RecordPath,MappedRecord Record);

public sealed record PreviewKeyIssue(long Record, long? DuplicateOf = null);
public sealed record MappingEditorPreview(IReadOnlyList<RecordSample> Records, bool Complete,
    IReadOnlyList<PreviewKeyIssue> KeyIssues, MappingPreviewProof? Proof);

internal sealed record MappingPreviewContext(FeedCatalog Catalog, Guid FeedId, Guid SnapshotId,
    string Hash, Guid StructureId, string Configuration);

/// <summary>In-process evidence issued only after a verified worker preview.</summary>
public sealed class MappingPreviewProof
{
    internal MappingPreviewProof(MappingPreviewContext context, long[] ordinals)
    {
        Context = context;
        Ordinals = Array.AsReadOnly(ordinals);
    }

    internal MappingPreviewContext Context { get; }
    public IReadOnlyList<long> Ordinals { get; }
}

/// <summary>Catalog-facing operations over the current verified acquisition of a feed.</summary>
public sealed class FeedMapping(FeedCatalog catalog,WorkerClient worker,AcquisitionLimits? limits=null)
{
    public const int EditorPreviewLimit = 8;
    private readonly FeedAcquirer snapshots=new(catalog,worker,limits);
    private Acquisition Current(Guid feed)=>catalog.Load(feed).LastSuccess ?? throw new InvalidOperationException("NoSnapshot");

    public async Task<StructureSnapshot> ProfileAsync(Guid feed,bool samples=false,CancellationToken cancellation=default)
    {
        var acquisition=Current(feed);
        string hash=acquisition.Hash;
        using var snapshot=await snapshots.OpenSnapshotAsync(hash,cancellation);
        await using var run=worker.Map(snapshot,new(hash,MappingMode.Structure,Samples:samples),limits,cancellation);
        return catalog.Observe(feed,acquisition,await run.Completion,null);
    }

    public Task<StructureSnapshot> ProfileSnapshotAsync(Guid feed,Guid snapshotId,CancellationToken cancellation=default)=>
        ProfileSnapshot(feed,snapshotId,cancellation,forUpdate:false);

    internal Task<StructureSnapshot> ProfileUpdateSnapshotAsync(Guid feed,Guid snapshotId,CancellationToken cancellation)=>
        ProfileSnapshot(feed,snapshotId,cancellation,forUpdate:true);

    private async Task<StructureSnapshot> ProfileSnapshot(Guid feed,Guid snapshotId,CancellationToken cancellation,bool forUpdate)
    {
        if(forUpdate && catalog.IsFeedSuspended(feed)) throw new InvalidOperationException("RestoreSuspended");
        var receipt=catalog.MappingSnapshot(feed,snapshotId);
        var archived=catalog.MappingStructure(feed,receipt.Hash);
        if (archived!=null)
        {
            cancellation.ThrowIfCancellationRequested();
            return catalog.ObserveCachedMappingStructure(feed,receipt,archived.Id,forUpdate);
        }
        using var snapshot=await snapshots.OpenSnapshotAsync(receipt.Hash,cancellation);
        await using var run=worker.Map(snapshot,new(receipt.Hash,MappingMode.Structure),limits,cancellation);
        var result=await run.Completion;
        cancellation.ThrowIfCancellationRequested();
        return catalog.RecordMappingStructure(feed,receipt,result,forUpdate);
    }

    /// <summary>
    /// Vrátí největší délky hodnot snapshotu. Chybí-li měření současným algoritmem, změří je samostatným
    /// průchodem. Struktura a její historie zůstanou beze změny.
    /// </summary>
    public async Task<IReadOnlyDictionary<string,PathValueLength>> MeasureValueLengthsAsync(Guid feed,Guid snapshotId,
        CancellationToken cancellation=default)
    {
        cancellation.ThrowIfCancellationRequested();
        var receipt=catalog.MappingSnapshot(feed,snapshotId);
        if (catalog.ReadValueLengths(receipt.Hash) is {} known) return known;
        using var snapshot=await snapshots.OpenSnapshotAsync(receipt.Hash,cancellation);
        await using var run=worker.Map(snapshot,new(receipt.Hash,MappingMode.Structure),limits,cancellation);
        var result=await run.Completion;
        cancellation.ThrowIfCancellationRequested();
        catalog.RecordValueLengths(receipt.Hash,result);
        return catalog.ReadValueLengths(receipt.Hash) ?? throw new InvalidOperationException("NoSnapshot");
    }

    public Task<IReadOnlyList<RecordSample>> PreviewAsync(Guid feed,MappingPlan plan,int count=5,CancellationToken cancellation=default,
        long[]? occurrences=null)
        => PreviewHashAsync(Current(feed).Hash,plan,count,cancellation,occurrences);

    public Task<IReadOnlyList<RecordSample>> PreviewSnapshotAsync(Guid feed,Guid snapshotId,MappingPlan plan,
        long[] occurrences,CancellationToken cancellation=default) =>
        PreviewHashAsync(catalog.MappingSnapshot(feed,snapshotId).Hash,plan,occurrences.Length,cancellation,occurrences);

    public async Task<MappingEditorPreview> PreviewEditorAsync(Guid feed, Guid snapshotId, Guid structureId,
        MappingPlan plan, Guid[] keys, long[] occurrences, CancellationToken cancellation = default)
    {
        cancellation.ThrowIfCancellationRequested();
        if (occurrences.Length is < 1 or > EditorPreviewLimit || keys.Length > 8 || plan.Fields.Length == 0)
            throw new InvalidDataException("InvalidConfiguration");
        _ = MappingRules.FieldPaths(plan);
        // Snapshot the mutable request before any await. The worker and proof use the same configuration.
        plan = MappingWire.Decode<MappingPlan>(MappingWire.Encode(plan));
        keys = keys.ToArray();
        var positions = occurrences.ToArray();
        var context = catalog.PrepareEditorPreview(feed, snapshotId, structureId, plan, keys);
        var rows = await PreviewHashAsync(context.Hash, plan, positions.Length, cancellation, positions, keys).ConfigureAwait(false);
        var actual = rows.Select(r => r.Record.Occurrence).ToArray();
        bool complete = positions.SequenceEqual(actual);
        var keyIssues = ValidatePreviewKeys(rows, keys);
        cancellation.ThrowIfCancellationRequested();
        var proof = complete && keyIssues.Count == 0 && rows.All(r => r.Record.Fields.All(f => f.Issues.Length == 0))
            ? new MappingPreviewProof(context, actual) : null;
        return new(rows, complete, keyIssues, proof);
    }

    private static List<PreviewKeyIssue> ValidatePreviewKeys(IReadOnlyList<RecordSample> rows, Guid[] keys)
    {
        var issues = new List<PreviewKeyIssue>();
        if (keys.Length == 0) return issues;
        var seen = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (var sample in rows)
        {
            var fields = sample.Record.Fields.ToDictionary(f => f.FieldId);
            var hash = FeedIndex.FingerprintRecordKey(keys.Select(id => fields[id].Original).ToArray());
            long ordinal = sample.Record.Occurrence;
            if (hash == null) issues.Add(new(ordinal));
            else if (!seen.TryAdd(hash, ordinal)) issues.Add(new(ordinal, seen[hash]));
        }
        return issues;
    }

    private async Task<IReadOnlyList<RecordSample>> PreviewHashAsync(string hash,MappingPlan plan,int count,
        CancellationToken cancellation,long[]? occurrences,Guid[]? keys=null)
    {
        if (plan.Fields.Length==0) plan=plan with {Fields=[new(Guid.NewGuid(),"Text",".",Text:TextMode.StringValue)]};
        using var snapshot=await snapshots.OpenSnapshotAsync(hash,cancellation);
        await using var run=worker.Map(snapshot,new MappingRequest(hash,MappingMode.Preview,plan,count,PreviewOccurrences:occurrences)
            {KeyFields=keys is {Length:>0}?keys:null},limits,cancellation);
        var rows=new List<RecordSample>();
        await foreach(var row in run.Records.ReadAllAsync(cancellation)) rows.Add(new(hash,plan.RecordPath,row));
        await run.Completion;
        return rows;
    }

    public async Task<CompatibilityReport> CompatibilityAsync(Guid revisionId,CancellationToken cancellation=default)
    {
        var revision=catalog.LoadRevision(revisionId);
        if (revision.Confirmed==null) throw new InvalidOperationException("DraftMapping");
        var acquisition=Current(revision.FeedId);
        string hash=acquisition.Hash;
        using var snapshot=await snapshots.OpenSnapshotAsync(hash,cancellation);
        var issues=new List<CompatibilityIssue>();
        try
        {
            var keys=catalog.ReadMappingKeys(revision.RevisionId);
            await using var run=worker.Map(snapshot,new MappingRequest(hash,MappingMode.Extract,revision.Plan)
                {KeyFields=keys.Length>0?keys:null},limits,cancellation);
            await foreach(var _ in run.Records.ReadAllAsync(cancellation)) { }
            var result=await run.Completion;
            if(result.Footer.Counts.Records==0) issues.Add(new("RecordPathAbsent",Severity.Incompatible,null,0));
            foreach(var issue in result.Footer.Counts.Issues)
                issues.Add(new(issue.Reason,Severity.Incompatible,issue.FieldId,issue.Records));
            var uris=result.Structure.Select(p=>p.Path.NamespaceUri).ToHashSet();
            foreach(var uri in revision.Plan.Namespaces.Values.Distinct().Where(uri=>!uris.Contains(uri)))
                issues.Add(new("NamespaceNotObserved",Severity.Review,null,1));
            catalog.Observe(revision.FeedId,acquisition,result,revision);
        }
        catch(XmlProcessingException ex) {issues.Add(new(ex.Code,Severity.Incompatible,null,1));}
        catch(InvalidDataException ex) when(ex.Message is "WorkerMemory" or "OutputBudget" or "WorkerRejected")
        {issues.Add(new(ex.Message,Severity.Incompatible,null,1));}
        catch(TimeoutException) {issues.Add(new("WorkerTimeout",Severity.Incompatible,null,1));}
        return new(revision.FeedId,hash,revisionId,issues.All(i=>i.Severity!=Severity.Incompatible),issues.ToArray());
    }
}
