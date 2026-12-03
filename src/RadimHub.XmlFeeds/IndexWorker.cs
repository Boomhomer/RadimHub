using System.Buffers.Binary;
using System.Threading.Channels;
using RadimHub.XmlProcessing;

namespace RadimHub.XmlFeeds;

internal sealed record IndexPacket(int Size,IndexPath? Path=null,ExtractedRecord? Record=null,PathStatistics? Statistics=null);
internal sealed record VerifiedIndex(IndexFooter Footer,long WireBytes,long Frames)
{
    /// <summary>Největší délky hodnot cest snapshotu ověřené při příjmu.</summary>
    public IReadOnlyList<PathValueLength> ValueLengths {get;init;}=[];
}

public sealed partial class WorkerClient
{
    // The consumer is internal and its SQLite busy waits and batch sizes are bounded.
    internal async Task<VerifiedIndex> IndexAsync(Stream input,IndexRequest request,IndexBudgets budgets,
        Func<ChannelReader<IndexPacket>,CancellationToken,Task> consume,CancellationToken ct)
    {
        ValidateInput(input);
        var exchange=new IndexExchange(request,budgets);
        using var stop=CancellationTokenSource.CreateLinkedTokenSource(ct);
        async Task Produce()
        {
            try
            {
                await ExchangeAsync(input,new(){XmlBytes=budgets.InputBytes,WorkerMiB=budgets.WorkerMiB,WorkerTime=budgets.Total},
                    new(),stop.Token,exchange).ConfigureAwait(false);
            }
            catch(Exception e)
            {
                exchange.Queue.Writer.TryComplete(e);
                await stop.CancelAsync().ConfigureAwait(false);
                throw;
            }
            finally { exchange.Queue.Writer.TryComplete(); }
        }
        var producer=Task.Run(Produce);
        try
        {
            await consume(exchange.Queue.Reader,stop.Token).ConfigureAwait(false);
            await producer.ConfigureAwait(false);
            return exchange.Result!;
        }
        catch(OperationCanceledException) when (!ct.IsCancellationRequested && stop.IsCancellationRequested)
        {
            await producer.ConfigureAwait(false);
            throw;
        }
        finally
        {
            await stop.CancelAsync().ConfigureAwait(false);
            try {await producer.ConfigureAwait(false);} catch { /* observed on the success path */ }
        }
    }

    private sealed class IndexExchange : WorkerExchange
    {
        internal override string Magic=>"RHI1";
        internal readonly Channel<IndexPacket> Queue=Channel.CreateBounded<IndexPacket>(new BoundedChannelOptions(8)
            {SingleReader=true,SingleWriter=true,FullMode=BoundedChannelFullMode.Wait});
        private readonly IndexRequest request;
        private readonly IndexBudgets budgets;
        internal VerifiedIndex? Result;
        internal IndexExchange(IndexRequest request,IndexBudgets budgets)
        {
            request.Validate();
            var bytes=MappingWire.Encode(request);
            Check(bytes.Length<=MappingWire.RequestLimit);
            RequestBytes=new byte[4+bytes.Length];
            BinaryPrimitives.WriteInt32LittleEndian(RequestBytes,bytes.Length);
            bytes.CopyTo(RequestBytes,4);
            this.request=request;
            this.budgets=budgets;
        }
        private static void Check(bool valid)
        {
            if (!valid) throw new InvalidDataException("IndexProtocol");
        }
        internal override async Task<VerifiedXml> Receive(Stream stream,byte[] header,long maximum,WorkerProgress live,CancellationToken ct)
        {
            try {return await ReceiveIndex(stream,header,maximum,live,ct).ConfigureAwait(false);}
            catch(OperationCanceledException) when (!ct.IsCancellationRequested) {throw new TimeoutException("IndexIdleOrConsumerTimeout");}
        }
        private async Task<VerifiedXml> ReceiveIndex(Stream stream,byte[] header,long maximum,WorkerProgress live,CancellationToken ct)
        {
            using var pipe=new BufferedStream(stream,65536);
            using var idle=CancellationTokenSource.CreateLinkedTokenSource(ct);
            idle.CancelAfter(budgets.Idle);
            byte[] identity=new byte[20];
            await pipe.ReadExactlyAsync(identity,idle.Token).ConfigureAwait(false);
            Check(identity.AsSpan().SequenceEqual(header.AsSpan(0,20)));
            var wire=new MappingWire(pipe,request.OutputBytes,request.Frames,MappingWire.Statistics);
            var paths=new List<NodePath>();
            var statistics=new List<NodePath>();
            var ids=new Dictionary<string,int>(StringComparer.Ordinal);
            var totals=new Dictionary<int,long>();
            var overflow=new OverflowTotals();
            var seen=new HashSet<int>();
            var selected=request.Paths.ToHashSet();
            long records=0,values=0,omissions=0,nodes=0,progress=0,pathBytes=0,expectedRecords=0;
            var fields=request.Plan?.Fields.Where(f=>request.Fields==null || request.Fields.Contains(f.FieldId)).ToArray()??[];
            while(true)
            {
                idle.CancelAfter(budgets.Idle);
                var (type,data)=await wire.ReadAsync(idle.Token).ConfigureAwait(false);
                IndexPacket packet;
                switch(type)
                {
                    case MappingWire.Path:
                        var path=MappingWire.Decode<IndexPath>(data);
                        pathBytes+=data.Length;
                        Check(seen.Count==0 && paths.Count<8192 && path.Id==paths.Count+1 && pathBytes<=32<<20 &&
                            Enum.IsDefined(path.Path.Kind) && path.Path.Canonical.Length is >0 and <=65536 &&
                            path.Path.NamespaceUri.Length<=4096 && path.Path.LocalName.Length<=4096 &&
                            ids.TryAdd(path.Path.Canonical,path.Id));
                        var parent=MappingRules.ParentPath(path.Path);
                        Check(parent.Length==0 || ids.ContainsKey(parent));
                        paths.Add(path.Path);
                        packet=new(data.Length,Path:path);
                        break;
                    case MappingWire.Record:
                        var row=MappingWire.Decode<ExtractedRecord>(data);
                        Check(seen.Count==0 && ++records<=request.Records && row.Path>0 && row.Path<=paths.Count &&
                            paths[row.Path-1].Kind==NodeKind.Element && row.Occurrence==totals.GetValueOrDefault(row.Path)+1 &&
                            row.ContentHash is { Length:64 } digest && digest.All(char.IsAsciiHexDigit) && row.Values.Length<=2048 && row.Fields.Length==fields.Length && row.Detail.Length is >0 and <=342 &&
                            row.Detail[0].Path==row.Path && row.Detail[0].Occurrence==row.Occurrence &&
                            row.Detail.All(d=>d.Path>0 && d.Path<=paths.Count && d.Occurrence>0 && d.Text?.Length is not >8192));
                        totals[row.Path]=row.Occurrence;
                        foreach(var v in row.Values)
                            Check(v.Path>0 && v.Path<=paths.Count && v.Text.Length<=65536 &&
                                (request.Mode==IndexMode.Full || request.Mode==IndexMode.Selective && selected.Contains(paths[v.Path-1].Canonical)));
                        values=checked(values+row.Values.Length);
                        for(int i=0;i<fields.Length;i++)
                        {
                            var f=row.Fields[i];
                            Check(f!=null && ValidMappedValue(fields[i],f) && f.Issues.Length==0);
                            overflow.Add(f!);
                            omissions+=IndexExtraction.CountOmittedValues(f!);
                            values=checked(values+IndexExtraction.CountIndexValues(f!));
                        }
                        Check(values<=request.Values-omissions);
                        packet=new(data.Length,Record:row);
                        break;
                    case MappingWire.Statistics:
                        var stats=MappingWire.Decode<PathStatistics>(data);
                        Check(ids.TryGetValue(stats.Path.Canonical,out int id) && stats.Path==paths[id-1] && seen.Add(id) &&
                            stats.Occurrences is >0 and <=100_000_000 && stats.ParentCount>0 && stats.ParentsContaining>0 &&
                            stats.ParentsContaining<=stats.ParentCount && stats.Minimum>=0 && stats.Maximum>=stats.Minimum &&
                            stats.Maximum<=stats.Occurrences && stats.EstimatedType is ("unknown" or "container" or "mixed" or "text" or "integer" or "decimal" or "boolean") && stats.Samples.Count==0 && stats.Empty>=0 &&
                            stats.WhitespaceOnly>=0 && stats.Nonempty>=0 && checked(stats.Empty+stats.WhitespaceOnly+stats.Nonempty)==stats.Occurrences);
                        bool recordPath=stats.Path.Kind==NodeKind.Element && (stats.Path.Canonical==request.RecordPath ||
                            request.Mode!=IndexMode.Semantic && (request.RecordPath==null ||
                            !stats.Path.Canonical.StartsWith(request.RecordPath+"/",StringComparison.Ordinal)));
                        Check(totals.GetValueOrDefault(id)==(recordPath?stats.Occurrences:0));
                        if (recordPath) expectedRecords+=stats.Occurrences;
                        nodes=checked(nodes+stats.Occurrences);
                        statistics.Add(stats.Path);
                        packet=new(data.Length,Statistics:stats);
                        break;
                    case MappingWire.Progress:
                        long next=MappingWire.Decode<long>(data);
                        Check(next>progress && next<=maximum && seen.Count==0);
                        live.ReportParsed(progress=next);
                        continue;
                    case MappingWire.Failure:
                        if (data.Length>0 && data[0]=='{')
                        {
                            var failure=MappingWire.Decode<OverflowFailure>(data);
                            Check(ValidOverflowFailure(request.Plan,failure,records+1));
                            throw new MappedValueOverflowException(failure);
                        }
                        if (data.Length>0 && data[0]=='[')
                        {
                            var issues=MappingWire.Decode<FieldIssue[]>(data);
                            Check(request.Plan!=null && issues.Length>0 && issues.Length<=MaxUnitIssues*request.Plan.Fields.Length &&
                                issues.Select(i=>(i.FieldId,i.Reason)).Distinct().Count()==issues.Length && issues.All(i=>
                                i.Records==1 && request.Plan!.Fields.Any(f=>f.FieldId==i.FieldId && MappingIssue(f,i.Reason))));
                            throw new IndexMappingException(issues);
                        }
                        var code=MappingWire.Decode<string>(data);
                        throw new XmlProcessingException(code is "SnapshotMismatch" or "IncompatibleMapping" or
                            "XmlRejected" or "IndexValueLimit" or "IndexRecordLimit" or "IndexCountLimit" or "SubtreeBudget" or
                            "MappedRecordLimit" or "MappedValueLimit" or "MappedFieldLimit" or "MappedAttributeLimit" ? code:"WorkerRejected");
                    case MappingWire.End:
                        var end=MappingWire.Decode<IndexFooter>(data);
                        Check(end.Hash==request.Hash && end.Bytes>=Math.Max(1,progress) && end.Bytes<=maximum &&
                            paths.Count>0 && end.Paths==paths.Count && seen.Count==paths.Count &&
                            end.Nodes==nodes && nodes<=100_000_000 && end.Records==records && records>0 &&
                            expectedRecords==records && end.Values==values && end.WorkerPeakBytes>0 && ValidOverflowTotals(overflow,end.Overflow) &&
                            await pipe.ReadAsync(identity.AsMemory(0,1),idle.Token).ConfigureAwait(false)==0);
                        var lengths=end.ValueLengths?.Verify(statistics);
                        Check(lengths!=null);
                        Result=new(end with {ValueLengths=null},wire.Transferred,wire.Frames){ValueLengths=lengths!};
                        return new(end.Hash,end.Bytes,nodes,end.Paths);
                    default: throw new InvalidDataException("IndexProtocol");
                }
                idle.CancelAfter(budgets.ConsumerWait);
                await Queue.Writer.WriteAsync(packet,idle.Token).ConfigureAwait(false);
            }
        }
    }
}
