using RadimHub.XmlProcessing;

namespace RadimHub.XmlFeeds;

public sealed record RecordSample(string Hash,string RecordPath,MappedRecord Record);

/// <summary>Catalog-facing operations over the current verified acquisition of a feed.</summary>
public sealed class FeedMapping(FeedCatalog catalog,WorkerClient worker,AcquisitionLimits? limits=null)
{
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

    public async Task<StructureSnapshot> ProfileSnapshotAsync(Guid feed,Guid snapshotId,CancellationToken cancellation=default)
    {
        var receipt=catalog.MappingSnapshot(feed,snapshotId);
        var archived=catalog.MappingStructure(feed,receipt.Hash);
        if (archived!=null) return archived;
        using var snapshot=await snapshots.OpenSnapshotAsync(receipt.Hash,cancellation);
        await using var run=worker.Map(snapshot,new(receipt.Hash,MappingMode.Structure),limits,cancellation);
        var result=await run.Completion;
        cancellation.ThrowIfCancellationRequested();
        return catalog.RecordMappingStructure(feed,receipt,result);
    }

    public Task<IReadOnlyList<RecordSample>> PreviewAsync(Guid feed,MappingPlan plan,int count=5,CancellationToken cancellation=default,
        long[]? occurrences=null)
        => PreviewHashAsync(Current(feed).Hash,plan,count,cancellation,occurrences);

    public Task<IReadOnlyList<RecordSample>> PreviewSnapshotAsync(Guid feed,Guid snapshotId,MappingPlan plan,
        long[] occurrences,CancellationToken cancellation=default) =>
        PreviewHashAsync(catalog.MappingSnapshot(feed,snapshotId).Hash,plan,occurrences.Length,cancellation,occurrences);

    private async Task<IReadOnlyList<RecordSample>> PreviewHashAsync(string hash,MappingPlan plan,int count,
        CancellationToken cancellation,long[]? occurrences)
    {
        if (plan.Fields.Length==0) plan=plan with {Fields=[new(Guid.NewGuid(),"Text",".",Text:TextMode.StringValue)]};
        using var snapshot=await snapshots.OpenSnapshotAsync(hash,cancellation);
        await using var run=worker.Map(snapshot,new(hash,MappingMode.Preview,plan,count,PreviewOccurrences:occurrences),limits,cancellation);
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
            await using var run=worker.Map(snapshot,new(hash,MappingMode.Extract,revision.Plan),limits,cancellation);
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
