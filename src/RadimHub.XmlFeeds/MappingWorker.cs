using System.Buffers.Binary;
using System.Threading.Channels;
using RadimHub.XmlProcessing;

namespace RadimHub.XmlFeeds;

public sealed record MappingResult(MappingFooter Footer,IReadOnlyList<PathStatistics> Structure,long WireBytes)
{
    /// <summary>Největší délky hodnot cest ověřené při příjmu; jen u analýzy struktury, jinak prázdné.</summary>
    public IReadOnlyList<PathValueLength> ValueLengths {get;init;}=[];
}

/// <summary>Drain provisional records, then await Completion before committing any consumer transaction.</summary>
public sealed class MappingRun : IAsyncDisposable
{
    private readonly CancellationTokenSource stop;
    public ChannelReader<MappedRecord> Records {get;}
    public Task<MappingResult> Completion {get;}
    internal MappingRun(ChannelReader<MappedRecord> reader,Task<MappingResult> completion,CancellationTokenSource stop)
        => (Records,Completion,this.stop)=(reader,completion,stop);
    public async ValueTask DisposeAsync()
    {
        try
        {
            await stop.CancelAsync();
            try {await Completion.ConfigureAwait(false);} catch (OperationCanceledException) when(stop.IsCancellationRequested) {}
        }
        finally {stop.Dispose();}
    }
}

public sealed partial class WorkerClient
{
    public MappingRun Map(Stream snapshot,MappingRequest request,AcquisitionLimits? limits=null,
        CancellationToken cancellation=default,WorkerProgress? live=null)
    {
        ValidateInput(snapshot);
        var exchange=new MappingExchange(request);
        var stop=CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        var state=live??new();
        state.BeginAttempt();
        async Task<MappingResult> Run()
        {
            try
            {
                await ExchangeAsync(snapshot,limits??new(),state,stop.Token,exchange).ConfigureAwait(false);
                stop.Token.ThrowIfCancellationRequested();
                return exchange.Result!;
            }
            finally {exchange.Queue.Writer.TryComplete();}
        }
        return new(exchange.Queue.Reader,Run(),stop);
    }

    private abstract class WorkerExchange
    {
        internal abstract string Magic {get;}
        internal byte[] RequestBytes=[];
        internal abstract Task<VerifiedXml> Receive(Stream pipe,byte[] header,long maximum,WorkerProgress live,CancellationToken ct);
    }

    private const int MaxUnitIssues=19;

    private static bool MappingIssue(MappingField field,string code) =>
        code is "RequiredMissing" or "Cardinality" or "TransformFailed" || field.Normalization!=null && code is
            ("UnitMissing" or "UnitEmpty" or "UnitUnknown" or "UnitIncompatible" or "UnitConflict" or "UnitAmbiguous" or
            "UnitContextOutsideRecord" or "UnitNumberEmpty" or "UnitNumberPrecision" or "UnitNumberInvalid" or "UnitNegative" or
            "UnitOverflow" or "UnitPrecision" or "UnitDimensionCount" or "UnitDimensionSharing" or "UnitDeclarationTransformed");

    private static bool ValidMappedValue(MappingField field,FieldValues value)
    {
        if(value.FieldId!=field.FieldId || value.Original==null || value.Interpreted==null || value.Issues==null) return false;
        if(field.Parameters is { } parameters)
            return value.Original.Length==0 && value.Interpreted.Length==0 && value.Issues.Length==0 &&
                value.UnitValues==null && value.Omitted==null && value.Parameters is { } values && values.Length==parameters.Length &&
                parameters.Select((p,i)=>values[i]!=null && ValidMappedValue(p.Binding,values[i])).All(valid=>valid);
        return value.Parameters==null && value.Original.Length<=field.CountLimit && value.Interpreted.Length<=field.CountLimit &&
            value.Issues.Length<=(field.Normalization==null?3:MaxUnitIssues) &&
            value.Issues.Distinct(StringComparer.Ordinal).Count()==value.Issues.Length &&
            value.Issues.All(code=>MappingIssue(field,code)) &&
            value.Original.Concat(value.Interpreted).All(v=>v!=null && v.Length<=field.ValueLimit) &&
            ValidOmissions(field,value) && UnitEvidence(field,value);
    }

    private static bool ValidOmissions(MappingField field,FieldValues value)
    {
        if (value.Omitted is not { } omitted) return true;
        if (field.Overflow!=OverflowPolicy.Omit || omitted.Length==0 || omitted.Length>field.CountLimit+1 || omitted.Any(o=>o==null)) return false;
        int sourceCount=value.Original.Length+omitted.Count(o=>o.Stage!=OverflowStage.Join);
        int previous=-1;
        bool joined=false;
        if (sourceCount>field.CountLimit || value.Interpreted.Length>value.Original.Length) return false;
        foreach (var item in omitted)
        {
            if (!Enum.IsDefined(item.Stage) || item.Length<=field.ValueLimit || item.Length>2L<<30) return false;
            if (item.Stage==OverflowStage.Join)
            {
                if (joined || field.Policy!=Multiplicity.Join || item.Ordinal!=0 || value.Interpreted.Length!=0 || value.Original.Length==0)
                    return false;
                joined=true;
            }
            else
            {
                if (joined || item.Ordinal<=previous || item.Ordinal>=sourceCount) return false;
                if (item.Stage==OverflowStage.Interpreted && (field.Policy switch
                    { Multiplicity.First=>item.Ordinal!=0, Multiplicity.Last=>item.Ordinal!=sourceCount-1,
                        Multiplicity.ExactlyOne=>sourceCount!=1, _=>false })) return false;
                previous=item.Ordinal;
            }
        }
        return true;
    }

    private static bool ValidOverflowFailure(MappingPlan? plan,OverflowFailure failure,long expectedRecord)
    {
        var field=plan==null?null:MappingRules.ValueBindings(plan).FirstOrDefault(f=>f.FieldId==failure.FieldId);
        return field!=null && field.Overflow!=OverflowPolicy.Omit && failure.Record==expectedRecord &&
            failure.Ordinal>=0 && failure.Ordinal<field.CountLimit && failure.Length>field.ValueLimit && failure.Length<=2L<<30 &&
            Enum.IsDefined(failure.Stage) && (!failure.Partial || failure.Stage==OverflowStage.Source) &&
            (failure.Stage!=OverflowStage.Join || field.Policy==Multiplicity.Join && failure.Ordinal==0);
    }

    private static bool ValidOverflowTotals(OverflowTotals observed,OverflowSummary[]? reported) =>
        observed.Summarize() is { } expected ? reported!=null && expected.SequenceEqual(reported) : reported==null;

    private static bool UnitEvidence(MappingField field,FieldValues value)
    {
        if(field.Normalization is not { } units) return value.UnitValues==null;
        if(value.UnitValues is not { } proofs || proofs.Length>value.Original.Length) return false;
        int raw=-1,result=0;
        foreach(var proof in proofs)
        {
            if(proof==null || proof.OriginalIndex<=raw || proof.OriginalIndex>=value.Original.Length ||
                proof.TargetUnit!=units.Target.UnitId || proof.InterpretationVersion!=UnitNormalization.InterpretationVersion ||
                !Enum.IsDefined(proof.Origin) ||
                proof.DeclarationSource is { } source && !Enum.IsDefined(source) ||
                proof.SourceUnit!=null && PhysicalUnits.Find(proof.SourceUnit)?.Quantity!=units.Target.Quantity ||
                proof.Declared is not {Length:<=8} || proof.Declared.Any(s=>s==null || s.Length>96) ||
                proof.Component?.Length>128 || proof.Issue!=null && !MappingIssue(field,proof.Issue) ||
                proof.RecognizedUnit!=null && PhysicalUnits.Find(proof.RecognizedUnit)==null ||
                proof.InlineChange is { } change && (change.Original?.Length>96 || change.Transformed?.Length>96) ||
                proof.ComponentAxis is { } axis && units.Split?.Order.Contains(axis)!=true ||
                proof.IssueAxis is { } issueAxis && (proof.Issue==null || units.Split?.Order.Contains(issueAxis)!=true)) return false;
            raw=proof.OriginalIndex;
            if(proof.ResultIndex is { } ordinal)
            {
                if(ordinal!=result++ || proof.SourceUnit==null || proof.Origin==UnitOrigin.Undetermined) return false;
            }
            else if(proof.Issue==null || !value.Issues.Contains(proof.Issue,StringComparer.Ordinal)) return false;
        }
        return result==value.Interpreted.Length;
    }

    private sealed class MappingExchange : WorkerExchange
    {
        internal readonly Channel<MappedRecord> Queue=Channel.CreateBounded<MappedRecord>(new BoundedChannelOptions(4)
            {SingleReader=true,SingleWriter=true,AllowSynchronousContinuations=false,FullMode=BoundedChannelFullMode.Wait});
        internal override string Magic => "RHM2";
        private readonly MappingRequest request;
        internal MappingResult? Result;
        internal MappingExchange(MappingRequest original)
        {
            MappingRules.Validate(original);
            var data=MappingWire.Encode(original);
            if (data.Length>MappingWire.RequestLimit) throw new InvalidDataException("RequestBudget");
            request=MappingWire.Decode<MappingRequest>(data);
            RequestBytes=new byte[data.Length+4];
            BinaryPrimitives.WriteInt32LittleEndian(RequestBytes,data.Length);
            data.CopyTo(RequestBytes,4);
        }
        private static void Check(bool ok)
        {
            if (!ok) throw new InvalidDataException("MappingProtocol");
        }
        internal override async Task<VerifiedXml> Receive(Stream pipe,byte[] header,long maximum,WorkerProgress live,CancellationToken ct)
        {
            byte[] identity=new byte[20];
            await pipe.ReadExactlyAsync(identity,ct).ConfigureAwait(false);
            Check(identity.AsSpan().SequenceEqual(header.AsSpan(0,20)));
            var wire=new MappingWire(pipe,request.OutputBudget);
            var paths=new List<PathStatistics>();
            var keys=new HashSet<string>(StringComparer.Ordinal);
            var errors=new Dictionary<(Guid,string),long>();
            var parameterErrors=new Dictionary<(Guid,string),long>();
            var overflow=new OverflowTotals();
            long emitted=0,progress=0,structureBytes=0,nodes=0;
            var fields=request.Plan?.Fields??[];
            while (true)
            {
                var (type,data)=await wire.ReadAsync(ct).ConfigureAwait(false);
                switch(type)
                {
                    case MappingWire.Record:
                        var row=MappingWire.Decode<MappedRecord>(data);
                        Check(request.Plan!=null && paths.Count==0 && row.Fields.Length==fields.Length &&
                            (request.Mode!=MappingMode.Preview || emitted<request.PreviewCount));
                        if (request.PreviewOccurrences is {} positions)
                            Check(emitted<positions.Length && row.Occurrence==positions[emitted]);
                        else Check(row.Occurrence==emitted+1);
                        emitted++;
                        for(int i=0;i<fields.Length;i++)
                        {
                            var f=fields[i];
                            var value=row.Fields[i];
                            Check(value!=null && ValidMappedValue(f,value));
                            overflow.Add(value!);
                            foreach (var code in value!.Issues)
                            {
                                Check(MappingIssue(f,code));
                                var key=(f.FieldId,code);
                                errors[key]=errors.GetValueOrDefault(key)+1;
                            }
                            if(f.Parameters is {} parameters)
                                for(int j=0;j<parameters.Length;j++)
                                {
                                    var parameter=parameters[j];
                                    foreach (var code in ProductParameterLimits.DiagnosticIssues(parameter,value.Parameters![j]))
                                    {
                                        var key=(parameter.Binding.FieldId,code);
                                        parameterErrors[key]=parameterErrors.GetValueOrDefault(key)+1;
                                    }
                                }
                        }
                        await Queue.Writer.WriteAsync(row,ct).ConfigureAwait(false);
                        break;
                    case MappingWire.Path:
                        structureBytes+=data.Length;
                        Check(paths.Count<8192 && structureBytes<=16<<20);
                        var p=MappingWire.Decode<PathStatistics>(data);
                        Check(p.Path.Canonical.Length is >0 and <=65536 && keys.Add(p.Path.Canonical) && Enum.IsDefined(p.Path.Kind) &&
                            p.Path.LocalName.Length<=4096 && p.Path.NamespaceUri.Length<=4096 && p.Occurrences is >0 and <=100_000_000 &&
                            p.ParentCount>0 && p.ParentsContaining>0 && p.ParentsContaining<=p.ParentCount &&
                            p.Minimum>=0 && p.Maximum>=p.Minimum && p.Maximum<=p.Occurrences &&
                            p.Empty>=0 && p.Nonempty>=0 && p.WhitespaceOnly>=0 &&
                            p.EstimatedType is ("unknown" or "container" or "mixed" or "text" or "integer" or "decimal" or "boolean") &&
                            checked(p.Empty+p.Nonempty+p.WhitespaceOnly)==p.Occurrences &&
                            p.Samples.Count<=(request.Samples?3:0) && p.Samples.All(v=>v.Length<=80));
                        nodes+=p.Occurrences;
                        paths.Add(p);
                        break;
                    case MappingWire.Progress:
                        long next=MappingWire.Decode<long>(data);
                        Check(paths.Count==0 && next>progress && next<=maximum);
                        progress=next;
                        live.ReportParsed(next);
                        break;
                    case MappingWire.Failure:
                        if (data.Length>0 && data[0]=='{')
                        {
                            var failure=MappingWire.Decode<OverflowFailure>(data);
                            long expected=request.PreviewOccurrences is { } preview && emitted<preview.Length
                                ? preview[emitted] : emitted+1;
                            Check(ValidOverflowFailure(request.Plan,failure,expected));
                            throw new MappedValueOverflowException(failure);
                        }
                        var reason=MappingWire.Decode<string>(data);
                        throw new XmlProcessingException(reason is "SubtreeBudget" or "MappedRecordLimit" or "MappedValueLimit" or
                            "MappedFieldLimit" or "MappedAttributeLimit" or "SnapshotMismatch" or "XmlRejected" or "Depth" or
                            "Attributes" or "Paths" or "PathCharacters" or "ValueLength" or "Events" or
                            "NameLength" or "NameTable" or "DocumentBytes" ? reason : "WorkerRejected");
                    case MappingWire.End:
                        var end=MappingWire.Decode<MappingFooter>(data);
                        long records=request.Plan==null?0:paths.FirstOrDefault(p=>p.Path.Canonical==request.Plan.RecordPath &&
                            p.Path.Kind==NodeKind.Element)?.Occurrences??0;
                        Check(end.Hash==request.Hash && end.Bytes>=1 && end.Bytes<=maximum && end.Bytes>=progress &&
                            paths.Count>0 && end.Paths==paths.Count && end.Nodes==nodes && nodes<=100_000_000 &&
                            end.Counts.Records==records && end.Counts.Emitted==emitted &&
                            emitted==(request.PreviewOccurrences?.LongCount(n=>n<=records) ??
                                (request.Mode==MappingMode.Preview?Math.Min(records,request.PreviewCount):records)) &&
                            end.Counts.Issues.Length==errors.Count && ValidOverflowTotals(overflow,end.Counts.Overflow));
                        foreach(var issue in end.Counts.Issues)
                            Check(errors.Remove((issue.FieldId,issue.Reason),out var count) && count==issue.Records);
                        if(end.Counts.ParameterIssues is {} nested)
                        {
                            Check(nested.Length==parameterErrors.Count);
                            foreach(var issue in nested)
                                Check(parameterErrors.Remove((issue.FieldId,issue.Reason),out var count) && count==issue.Records);
                        }
                        else if(parameterErrors.Count!=0)
                            end=end with {Counts=end.Counts with {ParameterIssues=parameterErrors.Select(p=>
                                new FieldIssue(p.Key.Item1,p.Key.Item2,p.Value)).ToArray()}};
                        foreach(var entry in paths)
                        {
                            string parent=MappingRules.ParentPath(entry.Path);
                            Check(parent.Length==0 || keys.Contains(parent));
                        }
                        IReadOnlyList<PathValueLength>? lengths=[];
                        if(request.Mode==MappingMode.Structure)
                        {
                            lengths=end.ValueLengths?.Verify(paths.Select(p=>p.Path).ToArray());
                            Check(lengths!=null);
                        }
                        else Check(end.ValueLengths==null);
                        Check(await pipe.ReadAsync(identity.AsMemory(0,1),ct).ConfigureAwait(false)==0);
                        live.ReportParsed(end.Bytes);
                        Result=new(end with {ValueLengths=null},paths.AsReadOnly(),wire.Transferred){ValueLengths=lengths!};
                        return new(end.Hash,end.Bytes,end.Nodes,end.Paths);
                    default: throw new InvalidDataException("MappingProtocol");
                }
            }
        }
    }
}
