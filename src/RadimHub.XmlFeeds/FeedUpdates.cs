using System.Diagnostics;
using Microsoft.Data.Sqlite;
using RadimHub.XmlProcessing;

namespace RadimHub.XmlFeeds;

public sealed record UpdateProgress(Guid Feed,Guid Attempt,string Stage,long Bytes=0);

internal sealed class UpdateRunner(FeedCatalog catalog,WorkerClient worker)
{
    internal const long AuditReserveBytes=64<<10;
    internal async Task<UpdateAttempt> Run(Guid id,Guid request,Guid feed,UpdateOperation operation,Action<UpdateProgress> progress,CancellationToken ct)
    {
        var state=catalog.Load(feed);
        var policy=catalog.GetUpdatePolicy(feed);
        var initial=catalog.ActiveGeneration(feed);
        var a=new UpdateAttempt(id,feed,operation,DateTimeOffset.UtcNow,state.Revision,initial){RequestId=request};
        MappingRevision? revision=null;
        var phase=UpdateFailurePhase.Preparation;
        void Stage(string name,long bytes=0)=>progress(new(feed,id,name,bytes));
        try
        {
            var drive=new DriveInfo(Path.GetPathRoot(catalog.Root)!);
            if(drive.AvailableFreeSpace<AuditReserveBytes) return NoAuditSpace(a);
            try {catalog.StoreAttempt(a);}
            catch(SqliteException e) when(e.SqliteErrorCode==13){return NoAuditSpace(a);}
            var budget=policy.Budgets??new();
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(budget.Total);
            var token=timeout.Token;
            if(operation==UpdateOperation.Automatic && (!policy.Automatic || !state.Definition.Enabled))
                throw new InvalidOperationException("AutomaticDisabled");
            // Every operation of a suspended feed is refused; the publishing transactions check it again (SPB-07D.4.4.1).
            if(catalog.IsFeedSuspended(feed)) throw new InvalidOperationException("RestoreSuspended");
            long ExternalBytes()=>new[]{"snapshots","staging"}.Sum(name=>new DirectoryInfo(Paths.DirectoryUnder(catalog.Root,name))
                .EnumerateFiles("*",new EnumerationOptions{RecurseSubdirectories=true,AttributesToSkip=FileAttributes.ReparsePoint,IgnoreInaccessible=false}).Sum(f=>f.Length));
            long StagingBudget(Source source)
            {
                long library=new DirectoryInfo(Paths.DirectoryUnder(catalog.Root,"library")).EnumerateFiles().Sum(f=>f.Length);
                long headroom=Math.Min(policy.WorkspaceBytes-ExternalBytes()-library,drive.AvailableFreeSpace-budget.FreeReserve);
                return (headroom-AuditReserveBytes)/(source.Archive==ArchiveKind.None?1:2);
            }
            var acquirer=new FeedAcquirer(catalog,worker,new(){XmlBytes=budget.InputBytes,InputBytes=budget.InputBytes,
                WorkerMiB=budget.WorkerMiB,WorkerTime=budget.Total,Total=budget.Total});
            var clock=Stopwatch.StartNew();
            var receipt=state.LastSuccess;
            if(receipt==null && operation is (UpdateOperation.Reindex or UpdateOperation.Full))
                return catalog.Finish(a with {State=UpdateState.PendingIndex,Diagnostic="NoSnapshot"},null,token);
            if(operation is not (UpdateOperation.Reindex or UpdateOperation.Full))
            {
                phase=UpdateFailurePhase.Source;
                Stage("SourceCheck");
                receipt=await acquirer.Acquire(feed,p=>{
                    if(p.Stage=="Staged") phase=UpdateFailurePhase.Xml;
                    Stage("Acquisition",p.Bytes);
                },token,null,operation==UpdateOperation.Fetch,source=>{
                    phase=UpdateFailurePhase.Source;
                    a=a with {Source=source};
                },StagingBudget).ConfigureAwait(false);
                a=a with {CheckedAt=receipt.At};
            }
            if(receipt==null) throw new InvalidOperationException("NoSnapshot");
            a=a with {Acquisition=receipt.AcquisitionId,Source=receipt.SourceId,Hash=receipt.Hash,Bytes=receipt.Bytes,AcquireMs=clock.Elapsed.TotalMilliseconds};
            catalog.StoreAttempt(a);
            phase=UpdateFailurePhase.Index;
            var active=catalog.ActiveIndex(feed,token);
            phase=UpdateFailurePhase.Mapping;
            revision=policy.Definition.RevisionId is Guid r?catalog.LoadRevision(r):null;
            a=a with {Mapping=revision?.RevisionId};
            var definition=FeedIndex.Normalize(policy.Definition,revision);
            phase=UpdateFailurePhase.Index;
            // A protected (invalidated) generation is never the current state of the new configuration nor a reuse basis.
            bool usableActive=active is {} b && b.Valid && !catalog.IsGenerationProtected(b.Identity.GenerationId);
            bool compatible=usableActive && active!.Value.Algorithm is 1 or 2 &&
                FeedCatalog.Pack(FeedIndex.Normalize(active.Value.Definition,revision))==FeedCatalog.Pack(definition);
            bool same=compatible && active!.Value.Identity.Hash==receipt.Hash;
            if(operation==UpdateOperation.Check && !same)
                return catalog.Finish(a with {State=UpdateState.PendingIndex},null,token);
            if(same && operation is not (UpdateOperation.Full or UpdateOperation.Reindex))
            {
                using(var verified=await acquirer.OpenSnapshotAsync(receipt.Hash,token))
                {
                    phase=UpdateFailurePhase.Analysis;
                    var profile=catalog.ObserveUpdateGeneration(active!.Value.Identity.GenerationId);
                    var warnings=catalog.ReadValueOverflow(active.Value.Identity.GenerationId);
                    a=catalog.Finish(a with {State=UpdateState.Unchanged,Strategy=UpdateStrategy.Skip,Profile=profile.Profile.Id,
                        Compatible=profile.Compatibility?.Compatible,Overflow=warnings.Count==0?null:warnings.ToArray()},null,token);
                }
                return operation==UpdateOperation.Check?a:await Maintain(a,policy,acquirer,progress,token);
            }
            bool incremental=compatible && active!.Value.Algorithm==2 && operation!=UpdateOperation.Full && !policy.PreferFull && catalog.PreferReuse(feed,definition,budget);
            a=a with {Strategy=incremental?UpdateStrategy.Incremental:UpdateStrategy.Full};
            catalog.StoreAttempt(a);
            Stage("Index");
            clock.Restart();
            long libraryLimit=Math.Min(budget.DiskBytes,policy.WorkspaceBytes-ExternalBytes());
            if(libraryLimit<AuditReserveBytes) throw new InvalidDataException("IndexDiskBudget");
            budget=budget with {DiskBytes=libraryLimit,FreeReserve=Math.Max(budget.FreeReserve,AuditReserveBytes)};
            GenerationReport built;
            try
            {
                built=await new FeedIndex(catalog,worker).Build(feed,definition,budget,token,incremental?initial:null,id).ConfigureAwait(false);
            }
            catch(IndexMappingException error) when(receipt.AcquisitionId!=null && !token.IsCancellationRequested)
            {
                // The verified acquisition is still usable for structural profiling when semantic extraction rejects it.
                try
                {
                    Stage("Analysis");
                    var profiled=await new FeedMapping(catalog,worker,new(){XmlBytes=budget.InputBytes,InputBytes=budget.InputBytes,
                        WorkerMiB=budget.WorkerMiB,WorkerTime=budget.Total,Total=budget.Total})
                        .ProfileUpdateSnapshotAsync(feed,receipt.AcquisitionId.Value,token).ConfigureAwait(false);
                    a=a with {Profile=profiled.Id};
                }
                catch(Exception profiling) {error.Data["StructureObservation"]=Reason(profiling);}
                throw;
            }
            a=a with {Candidate=built.Identity.GenerationId,Changes=built.Changes,WireBytes=built.WireBytes,
                BuildMs=clock.Elapsed.TotalMilliseconds,Overflow=built.Overflow};
            if(built.Identity.Hash!=receipt.Hash || built.Identity.AcquisitionId!=receipt.AcquisitionId)
                throw new InvalidOperationException("UpdateConflict");
            Stage("Analysis");
            phase=UpdateFailurePhase.Analysis;
            clock.Restart();
            var observation=catalog.ObserveUpdateGeneration(built.Identity.GenerationId);
            var comparison=initial is Guid before && usableActive && !catalog.IsGenerationProtected(before)?SchemaDiff.Compare(
                catalog.ObserveUpdateGeneration(before).Profile,observation.Profile,revision):null;
            var severity=comparison?.Changes.Select(x=>x.Severity).Concat(observation.Compatibility?.Issues.Select(i=>i.Severity)??[])
                .DefaultIfEmpty(Severity.Information).Max()??observation.Compatibility?.Issues.Select(i=>i.Severity).DefaultIfEmpty().Max();
            a=a with {Profile=observation.Profile.Id,Difference=severity,Compatible=observation.Compatibility?.Compatible,
                AnalyzeMs=clock.Elapsed.TotalMilliseconds};
            if(severity>=Severity.Review)
                return catalog.Finish(a with {State=UpdateState.Review,Diagnostic=severity.ToString()},null,token);
            Stage("Activation");
            phase=UpdateFailurePhase.Activation;
            using(var verified=await acquirer.OpenSnapshotAsync(receipt.Hash,token))
                a=catalog.Finish(a with {State=UpdateState.Current,Diagnostic=built.Overflow==null?null:FeedCatalog.ValuesOmitted},built.Identity,token);
            return await Maintain(a,policy,acquirer,progress,token);
        }
        catch(Exception ex)
        {
            var result=ex switch {
                OperationCanceledException when ct.IsCancellationRequested=>UpdateState.Canceled,
                XmlProcessingException {Code:"IncompatibleMapping"}=>UpdateState.Review,
                AcquisitionException e when e.Message is "SourceMissing" or "HttpUnavailable" or "IO" or "Timeout" or "HTTP429" || e.Message.StartsWith("HTTP5",StringComparison.Ordinal)=>UpdateState.Unavailable,
                InvalidOperationException {Message:"UpdateConflict" or "ActivationConflict" or "BaseChanged" or "DefinitionChanged"}=>UpdateState.Stale,
                _=>UpdateState.Failed};
            string code=Reason(ex);
            a=a with {State=result,Ended=DateTimeOffset.UtcNow,ResultGeneration=initial,
                Diagnostic=code,FailurePhase=UpdateDiagnostics.Phase(code)??phase,
                ExceptionType=UpdateDiagnostics.SafeExceptionType(ex.GetType().Name),
                Cleanup=UpdateDiagnostics.SafeCode(ex.Data["CleanupFailure"] as string),
                Compatible=ex is IndexMappingException or MappedValueOverflowException?false:a.Compatible,
                Fields=(ex as IndexMappingException)?.FieldIssues.ToArray(),
                Overflow=ex is MappedValueOverflowException overflow && revision!=null
                    ? [FeedCatalog.DescribeValueOverflow(revision.Plan,overflow.Failure)] : a.Overflow};
            try {return catalog.StoreAttempt(a);}
            catch(SqliteException e) when(e.SqliteErrorCode==13) {return NoAuditSpace(a) with {Cleanup=a.Cleanup??"AuditPending"};}
            catch(SqliteException) {return a with {Cleanup=a.Cleanup??"AuditPending"};}
        }
    }
    private static UpdateAttempt NoAuditSpace(UpdateAttempt a)=>a with {
        State=UpdateState.Failed,Ended=DateTimeOffset.UtcNow,ResultGeneration=a.Previous,
        Diagnostic="AuditStorageFull",Cleanup="AuditPending",FailurePhase=a.FailurePhase??UpdateFailurePhase.Preparation};

    private async Task<UpdateAttempt> Maintain(UpdateAttempt a,UpdatePolicy policy,FeedAcquirer acquirer,
        Action<UpdateProgress> progress,CancellationToken token)
    {
        var watch=Stopwatch.StartNew();
        try
        {
            progress(new(a.Feed,a.Id,"Maintenance"));
            await catalog.MaintainAsync(a.Feed,policy.Retention??new(),acquirer,token,
                ()=>progress(new(a.Feed,a.Id,"MaintenanceBatch"))).ConfigureAwait(false);
        }
        catch(Exception ex){a=a with {Cleanup=Reason(ex)};}
        a=a with {MaintenanceMs=watch.Elapsed.TotalMilliseconds};
        try {catalog.StoreAttempt(a);} catch(SqliteException) { /* activation is already durable */ }
        return a;
    }

    internal static string Reason(Exception ex)=>UpdateDiagnostics.SafeCode(ex switch {
        SqliteException e=>$"Sqlite{e.SqliteErrorCode}",
        XmlProcessingException e=>e.Code,
        AcquisitionException e=>e.Message,
        OperationCanceledException=>"CanceledOrDeadline",TimeoutException=>"Timeout",
        IOException e when (e.HResult&65535) is 32 or 33=>"WriterBusy",
        IOException=>"IO",
        InvalidDataException or InvalidOperationException or KeyNotFoundException=>ex.Message,
        ArgumentException {Message:"InvalidRecordKey"}=>"InvalidRecordKey",
        _=>null})??"Unexpected";
}
