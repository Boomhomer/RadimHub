using RadimHub.XmlProcessing;

namespace RadimHub.XmlFeeds;

[Flags]
public enum UpdateTrigger { Manual=0, Open=1, Interval=2, FileChanged=4, FolderChanged=8 }
public enum UpdateOperation { Check, IfChanged, Fetch, Reindex, Full, Automatic }
public enum UpdateStrategy { Skip, Incremental, Full }
public enum UpdateState { Queued, Running, Current, Unchanged, PendingIndex, Review, Stale, Unavailable, Failed, Canceled }
public enum UpdateFailurePhase { Preparation, Source, Xml, Mapping, Index, Analysis, Activation }
public sealed record RetentionPolicy(int Generations=3,int Days=30,long CacheBytes=8L<<30);
public sealed record UpdatePolicy(IndexDefinition Definition,UpdateTrigger Triggers=UpdateTrigger.Manual,
    bool Automatic=false,int IntervalMinutes=60,int MinimumSeconds=30,int Retries=2,bool PreferFull=false,
    IndexBudgets? Budgets=null,RetentionPolicy? Retention=null,long WorkspaceBytes=48L<<30);
public sealed record PolicyEntry(Guid Feed,UpdatePolicy Policy);
public sealed record UpdateAttempt(Guid Id,Guid Feed,UpdateOperation Operation,DateTimeOffset Started,long Revision,Guid? Previous)
{
    public Guid? RequestId {get;init;}
    public DateTimeOffset? CheckedAt {get;init;}
    public DateTimeOffset? Ended {get;init;}
    public UpdateState State {get;init;}=UpdateState.Running;
    public UpdateStrategy? Strategy {get;init;}
    public Guid? Source {get;init;}
    public Guid? Acquisition {get;init;}
    public Guid? Candidate {get;init;}
    public Guid? ResultGeneration {get;init;}
    public Guid? Profile {get;init;}
    public Guid? Mapping {get;init;}
    public string? Hash {get;init;}
    public RecordChanges? Changes {get;init;}
    public long Bytes {get;init;}
    public long WireBytes {get;init;}
    public double AcquireMs {get;init;}
    public double BuildMs {get;init;}
    public double AnalyzeMs {get;init;}
    public double ActivateMs {get;init;}
    public double MaintenanceMs {get;init;}
    public string? Diagnostic {get;init;}
    public UpdateFailurePhase? FailurePhase {get;init;}
    public string? ExceptionType {get;init;}
    public string? Cleanup {get;init;}
    public FieldIssue[]? Fields {get;init;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public ValueOverflowDiagnostic[]? Overflow {get;init;}
    public Severity? Difference {get;init;}
    public bool? Compatible {get;init;}
}

public sealed record FeedUpdateStatus(UpdateState State,UpdateAttempt? LastAttempt,Acquisition? LastAcquisition,
    DateTimeOffset? LastChecked,Guid? ActiveGeneration,DateTimeOffset? LastActivated);
public sealed partial class FeedCatalog
{
    public UpdatePolicy GetUpdatePolicy(Guid feed)=>Use(s=>ReadPolicy(s,feed),false);
    private static UpdatePolicy ReadPolicy(Session s,Guid feed)=>s.One("SELECT policy FROM UpdatePolicies WHERE feed=$p0",feed.ToString()) is string json
        ? Decode<UpdatePolicy>(json):new(new(IndexMode.Structural));
    public void SaveUpdatePolicy(Guid feed,UpdatePolicy policy)=>Use(s=>{StorePolicy(s,feed,policy);return true;});
    public void SaveUpdatePolicy(Guid feed,UpdatePolicy policy,long expectedRevision)=>Use(s=>
    {
        if (!Equals(s.One("SELECT revision FROM Feeds WHERE id=$p0",feed.ToString()),expectedRevision))
            throw new InvalidOperationException("DefinitionChanged");
        StorePolicy(s,feed,policy);
        return true;
    });
    private static void StorePolicy(Session s,Guid feed,UpdatePolicy p)
    {
        var def=ValidatePolicy(s,feed,p);
        s.Exec("INSERT OR REPLACE INTO UpdatePolicies VALUES($p0,$p1)",feed.ToString(),Pack(p with {Definition=def}));
        s.Exec("UPDATE Feeds SET revision=revision+1 WHERE id=$p0",feed.ToString());
    }

    private static IndexDefinition ValidatePolicy(Session s,Guid feed,UpdatePolicy p)
    {
        var def=p.Definition;
        var budgets=p.Budgets??new();
        budgets.Validate();
        var retention=p.Retention??new();
        Policy.Check((p.Triggers & ~(UpdateTrigger.Open|UpdateTrigger.Interval|UpdateTrigger.FileChanged|UpdateTrigger.FolderChanged))==0 &&
            p.IntervalMinutes is >=1 and <=525600 && p.MinimumSeconds is >=1 and <=86400 && p.Retries is >=0 and <=8 &&
            retention.Generations is >=1 and <=1024 && retention.Days is >=1 and <=3650 && retention.CacheBytes>=65536 &&
            retention.CacheBytes<=1L<<40 && p.WorkspaceBytes is >=65536 and <=(1L<<40));
        var revision=def.RevisionId is Guid id?Revision(s,id):null;
        Policy.Check(revision==null || revision.FeedId==feed);
        def=FeedIndex.Normalize(def,revision);
        (new IndexRequest(new string('A',64),def.Mode,def.RecordPath,def.Paths??[],revision?.Plan,budgets.OutputBytes,
            budgets.Frames,budgets.Records,budgets.Values,def.Fields) {KeyFields=def.KeyFields}).Validate();
        Policy.Check(def.KeyFields==null || def.KeyFields.Length is >0 and <=8 &&
            def.KeyFields.Distinct().Count()==def.KeyFields.Length && def.KeyFields.All(k=>
                revision?.Plan.Fields.Any(f=>f.FieldId==k)==true && (def.Fields==null || def.Fields.Contains(k))));
        return def;
    }
    internal static void SaveAttempt(Session s,UpdateAttempt a)=>s.Exec("""
        INSERT INTO UpdateAttempts VALUES($p0,$p1,$p2,$p3,$p4,$p5) ON CONFLICT(id) DO UPDATE SET
        ended=excluded.ended,result=excluded.result,report=excluded.report
        """,a.Id.ToString(),a.Feed.ToString(),a.Started.ToString("O"),a.Ended?.ToString("O"),a.State.ToString(),Pack(a));
    internal UpdateAttempt StoreAttempt(UpdateAttempt a)=>Use(s=>
    {
        // An incompatible mapping can publish a review without reaching Finish.
        if(a.State==UpdateState.Review && IsSuspended(s,a.Feed))
            a=a with {State=UpdateState.Failed,Diagnostic="RestoreSuspended"};
        SaveAttempt(s,a);
        return a;
    });
    public IReadOnlyList<UpdateAttempt> UpdateHistory(Guid feed,int limit=50)
    {
        if(limit is <1 or >1000) throw new ArgumentOutOfRangeException(nameof(limit));
        return Use(s=>s.Strings("SELECT report FROM UpdateAttempts WHERE feed=$p0 ORDER BY started DESC,id DESC LIMIT $p1",feed.ToString(),limit)
            .Select(Decode<UpdateAttempt>).ToArray(),false);
    }
    public IReadOnlyList<UpdateAttempt> UpdateHistory(Guid feed,DateTimeOffset before,Guid beforeId,int limit)
    {
        if(limit is <1 or >1000) throw new ArgumentOutOfRangeException(nameof(limit));
        return Use(s=>s.Strings("""
            SELECT report FROM UpdateAttempts WHERE feed=$p0 AND (started,id)<($p1,$p2)
            ORDER BY started DESC,id DESC LIMIT $p3
            """,feed.ToString(),before.ToString("O"),beforeId.ToString(),limit).Select(Decode<UpdateAttempt>).ToArray(),false);
    }
    public FeedUpdateStatus UpdateStatus(Guid feed)=>Use(s=>{
        var state=Read(s,feed);
        string[] last=s.Strings("SELECT report FROM UpdateAttempts WHERE feed=$p0 ORDER BY started DESC LIMIT 1",feed.ToString()).ToArray();
        var attempt=last.Length==0?null:Decode<UpdateAttempt>(last[0]);
        string? checkedAt=s.One("""
            SELECT json_extract(report,'$.CheckedAt') FROM UpdateAttempts WHERE feed=$p0 AND json_extract(report,'$.CheckedAt') IS NOT NULL
            ORDER BY started DESC LIMIT 1
            """,feed.ToString()) as string;
        using var c=s.Command("SELECT id,activated,hash FROM FeedGenerations WHERE feed=$p0 AND state='Active'",feed.ToString());
        using var r=c.ExecuteReader();
        bool active=r.Read();
        var result=EffectiveUpdateState(attempt?.State??UpdateState.PendingIndex,
            active ? r.GetString(2) : null,state.LastSuccess?.Hash,state.Revision,attempt?.Revision);
        return new FeedUpdateStatus(result,attempt,state.LastSuccess,checkedAt==null?null:DateTimeOffset.Parse(checkedAt),
            active?r.GetGuid(0):null,active?r.GetDateTimeOffset(1):null);
    },false);
    private static UpdateState EffectiveUpdateState(UpdateState result,string? activeHash,string? latestHash,
        long revision,long? attemptRevision) =>
        result is UpdateState.Current or UpdateState.Unchanged &&
        (activeHash==null || revision!=attemptRevision || activeHash!=latestHash) ? UpdateState.Stale : result;
    internal void RecoverUpdates()=>Use(s=>{
        foreach(string json in s.Strings("SELECT report FROM UpdateAttempts WHERE result IN ('Running','Queued')"))
            SaveAttempt(s,Decode<UpdateAttempt>(json) with {State=UpdateState.Failed,Ended=DateTimeOffset.UtcNow,Diagnostic="Interrupted"});
        return true;
    });
    internal (GenerationIdentity Identity,IndexDefinition Definition,int Algorithm,bool Valid)? ActiveIndex(Guid feed,CancellationToken cancellation)=>Use<(GenerationIdentity,IndexDefinition,int,bool)?>(s=>{
        using var c=s.Command("SELECT g,id,acquisition,hash,revision,definition,algorithm FROM FeedGenerations WHERE feed=$p0 AND state='Active'",feed.ToString());
        using var r=c.ExecuteReader();
        if(!r.Read()) return null;
        long g=r.GetInt64(0);
        var identity=new GenerationIdentity(feed,r.GetGuid(1),r.IsDBNull(2)?null:r.GetGuid(2),r.GetString(3),r.IsDBNull(4)?null:r.GetGuid(4));
        var def=Decode<IndexDefinition>(r.GetString(5));
        int algorithm=r.GetInt32(6);
        r.Close();
        return (identity,def,algorithm,HasIndex(s,g,cancellation));
    },false);

    public async Task<UpdateAttempt> AcceptReviewAsync(Guid attempt,WorkerClient worker,CancellationToken cancellation=default)
    {
        var a=Use(s=>ReadReview(s,attempt),false);
        if(a.Candidate is not Guid candidate || a.Difference!=Severity.Review || a.Compatible==false)
            throw new InvalidOperationException("IncompatibleCandidate");
        var observed=ObserveUpdateGeneration(candidate);
        using var held=await new FeedAcquirer(this,worker).OpenSnapshotAsync(observed.Identity.Hash,cancellation);
        return Finish(a with {State=UpdateState.Current,Diagnostic="ReviewAccepted"},observed.Identity,cancellation,reviewed:true);
    }

    public void RejectReview(Guid attempt) => Use(s =>
    {
        var review = ReadReview(s, attempt);
        SaveAttempt(s, review with { State = UpdateState.Stale, Diagnostic = "ReviewRejected" });
        return true;
    });

    private static UpdateAttempt ReadReview(Session s, Guid attempt) =>
        Decode<UpdateAttempt>(s.One("SELECT report FROM UpdateAttempts WHERE id=$p0 AND result='Review'", attempt.ToString()) as string
            ?? throw new InvalidOperationException("ReviewRequired"));

    internal UpdateAttempt Finish(UpdateAttempt a,GenerationIdentity? activate,CancellationToken ct,bool reviewed=false)=>Use(s=>{
        if (reviewed) _ = ReadReview(s, a.Id);
        // The result of an update is never published for a suspended feed, even when it started before the suspension.
        RequireActive(s,a.Feed);
        var evidence=a.State==UpdateState.Unchanged?a.Previous:a.Candidate;
        if(evidence is Guid generation && IsProtected(s,generation)) throw new InvalidOperationException("GenerationProtected");
        var state=Read(s,a.Feed);
        if(state.Revision!=a.Revision || state.LastSuccess?.AcquisitionId!=a.Acquisition ||
            !Equals(s.One("SELECT id FROM FeedGenerations WHERE feed=$p0 AND state='Active'",a.Feed.ToString()),a.Previous?.ToString()))
            throw new InvalidOperationException("UpdateConflict");
        if(activate!=null)
        {
            var clock=System.Diagnostics.Stopwatch.StartNew();
            long g=(long)(s.One("SELECT g FROM FeedGenerations WHERE id=$p0",activate.GenerationId.ToString())??throw new InvalidOperationException("CandidateMissing"));
            if(!HasIndex(s,g,ct)) throw new InvalidDataException("IndexIntegrity");
            Activate(s,activate,a.Previous,ct,reviewed,a.Id);
            a=a with {ActivateMs=clock.Elapsed.TotalMilliseconds};
        }
        else if(a.State==UpdateState.Unchanged && a.Profile is Guid profile && a.Acquisition is Guid receipt)
            ObserveAcquisition(s,receipt,Snapshot(s,profile),a.Mapping);
        ct.ThrowIfCancellationRequested();
        a=a with {Ended=DateTimeOffset.UtcNow,ResultGeneration=activate?.GenerationId??a.Previous};
        SaveAttempt(s,a);
        return a;
    });
}
