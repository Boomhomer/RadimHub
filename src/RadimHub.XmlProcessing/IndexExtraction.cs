using System.Diagnostics;
using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace RadimHub.XmlProcessing;

public enum IndexMode { Structural, Selective, Semantic, Full }
public sealed record IndexRequest(string Hash, IndexMode Mode, string? RecordPath, string[] Paths,
    MappingPlan? Plan, long OutputBytes, long Frames, long Records, long Values, Guid[]? Fields=null)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public Guid[]? KeyFields { get; init; }

    public void Validate()
    {
        MappingRules.Validate(new MappingRequest(Hash, Plan == null ? MappingMode.Structure : MappingMode.Extract, Plan)
            { KeyFields=KeyFields });
        MappingRules.Require(Enum.IsDefined(Mode) && (Mode == IndexMode.Semantic) == (Plan != null) &&
            (Plan == null || Plan.RecordPath == RecordPath) &&
            (Fields==null || Plan!=null && Fields.Length is >0 and <=MappingRules.MaxFields && Fields.Distinct().Count()==Fields.Length &&
                Fields.All(id=>Plan.Fields.Any(f=>f.FieldId==id))) &&
            (RecordPath == null || RecordPath.Length is > 0 and <= 16384 && RecordPath.StartsWith("/Element:",StringComparison.Ordinal)) &&
            Paths is {Length: <= 512} && Paths.All(p => p.Length is > 0 and <= 16384) &&
            (Paths.Length > 0) == (Mode == IndexMode.Selective) && OutputBytes is >= 1024 and <= (64L << 30) &&
            Frames is > 0 and <= 500_000_000 && Records is > 0 and <= 100_000_000 && Values is > 0 and <= 500_000_000,
            "IndexRequest");
    }
}

// Detail is an ordered outline, with expanded path identities and bounded text prefixes.
// A child of a node-level record can be followed by its own path and occurrence.
public sealed record DetailEvent(int Path, long Occurrence, bool Closing, string? Text)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool Truncated { get; init; }
}
public sealed record ScalarValue(int Path, string Text);
public sealed record ExtractedRecord(int Path,long Occurrence,DetailEvent[] Detail,bool Limited,
    ScalarValue[] Values,FieldValues[] Fields,string? ContentHash=null);
public sealed record IndexPath(int Id,NodePath Path);
public sealed class IndexMappingException(FieldIssue[] issues) : XmlProcessingException("IncompatibleMapping")
{
    public IReadOnlyList<FieldIssue> FieldIssues {get;}=Array.AsReadOnly(issues);
}

public sealed record IndexFooter(string Hash,long Bytes,long Nodes,int Paths,long Records,long Values,long WorkerPeakBytes,
    double ExtractionMs,double WritingMs)
{
    /// <summary>Největší délky hodnot ve stejném pořadí jako zprávy Statistics; host je ukládá ke snapshotu.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public FooterValueLengths? ValueLengths {get;init;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public OverflowSummary[]? Overflow {get;init;}
}

public sealed class IndexExtraction : IXmlEventSink
{
    private sealed class Record(int path,long occurrence)
    {
        internal readonly IncrementalHash Digest=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        internal long TextBytes;
        internal void Text(ReadOnlySpan<char> text)
        {
            var bytes=MemoryMarshal.AsBytes(text);
            Digest.AppendData(bytes);
            TextBytes+=bytes.Length;
        }
        // Fixed-size suffix makes each event unambiguous independent of parser chunk boundaries.
        internal void Event(byte kind,byte[] pathDigest)
        {
            Span<byte> suffix=stackalloc byte[9];
            BinaryPrimitives.WriteInt64LittleEndian(suffix,TextBytes);
            suffix[8]=kind;
            Digest.AppendData(pathDigest);
            Digest.AppendData(suffix);
            TextBytes=0;
        }
        internal readonly int Path=path;
        internal readonly long Occurrence=occurrence;
        internal readonly List<DetailEvent> Detail=[];
        internal readonly List<ScalarValue> Values=[];
        internal int DetailCost, ValueCost;
        internal bool Limited;
        internal void Note(int id,long n,bool close,string? value,bool truncated=false)
        {
            if (Limited) return;
            int remaining=8192-DetailCost-24;
            if (remaining<0) { Limited=true; return; }
            if (value?.Length>remaining)
            {
                if (remaining>0 && char.IsHighSurrogate(value[remaining-1])) remaining--;
                value=value[..remaining];
                truncated=true;
            }
            Detail.Add(new(id,n,close,value) {Truncated=truncated});
            Limited=truncated;
            DetailCost+=24+(value?.Length??0);
        }
    }

    private readonly IndexRequest request;
    private readonly MappingWire wire;
    private readonly Dictionary<string,int> paths=new(StringComparer.Ordinal);
    private readonly List<byte[]> pathDigests=[];
    private readonly HashSet<string> selected;
    private readonly HashSet<Guid>? enabledFields;
    private readonly byte[]? parameterConfiguration;
    private readonly Stack<(NodeAddress Node, Record? Owner,bool Root)> elements=new();
    private readonly MappingSink? mapping;
    private readonly OverflowTotals overflow=new();
    private readonly StringBuilder leaf=new();
    private FieldValues[] mapped=[];
    private bool indexLeaf,detailClipped;
    private int valuePath;
    private long records,values,omissions;

    public IndexExtraction(IndexRequest request,MappingWire wire)
    {
        request.Validate();
        this.request=request;
        enabledFields=request.Fields?.ToHashSet();
        if(request.Plan?.Fields.SingleOrDefault(f=>f.Parameters!=null) is { } collection &&
            (enabledFields==null || enabledFields.Contains(collection.FieldId)))
            parameterConfiguration=SHA256.HashData(MappingWire.Encode(new
            {
                collection.Parameters, Namespaces=request.Plan.Namespaces.OrderBy(n=>n.Key,StringComparer.Ordinal),
                UnitNormalization.InterpretationVersion
            }));
        this.wire=wire;
        selected=request.Paths.ToHashSet(StringComparer.Ordinal);
        if (request.Plan != null) mapping=new(new MappingRequest(request.Hash,MappingMode.Extract,request.Plan)
            { KeyFields=request.KeyFields },r=>mapped=r.Fields);
    }

    public void Begin(NodeAddress node)
    {
        mapping?.Begin(node);
        string key=node.Path.Canonical;
        if (!paths.TryGetValue(key,out int id))
        {
            paths.Add(key,id=paths.Count+1);
            pathDigests.Add(SHA256.HashData(Encoding.UTF8.GetBytes(key)));
            wire.Write(MappingWire.Path,new IndexPath(id,node.Path));
        }
        var parent=elements.TryPeek(out var top)?top.Owner:null;
        if (node.Path.Kind==NodeKind.Element)
        {
            bool boundary=key==request.RecordPath;
            bool inside=parent!=null && request.RecordPath!=null &&
                (top.Node.Path.Canonical==request.RecordPath || top.Node.Path.Canonical.StartsWith(request.RecordPath+"/",StringComparison.Ordinal));
            bool root=boundary || (!inside && request.Mode!=IndexMode.Semantic);
            if (root && parent!=null) {parent.Event(3,pathDigests[id-1]);parent.Note(id,node.Occurrence,false,null);}
            var owner=root?new Record(id,node.Occurrence):parent;
            elements.Push((node,owner,root));
            owner?.Event(1,pathDigests[id-1]);
            owner?.Note(id,node.Occurrence,false,null);
        }
        else
        {
            leaf.Clear();
            detailClipped=false;
            bool text=node.Path.Kind is NodeKind.Text or NodeKind.Whitespace or NodeKind.CData;
            valuePath=text && parent!=null && !selected.Contains(key)?paths[top.Node.Path.Canonical]:id;
            indexLeaf=parent!=null && (text || node.Path.Kind==NodeKind.Attribute) &&
                (request.Mode==IndexMode.Full || request.Mode==IndexMode.Selective &&
                 (selected.Contains(key) || text && selected.Contains(top.Node.Path.Canonical)));
        }
    }
    public void Characters(ReadOnlySpan<char> text)
    {
        mapping?.Characters(text);
        if(elements.TryPeek(out var current)) current.Owner?.Text(text);
        if (indexLeaf)
        {
            MappingRules.Require(text.Length<=65536-leaf.Length,"IndexValueLimit");
            leaf.Append(text);
        }
        else if (elements.TryPeek(out var e) && e.Owner is {Limited:false})
        {
            int n=Math.Min(text.Length,8192-leaf.Length);
            leaf.Append(text[..n]);
            detailClipped|=n<text.Length;
        }
    }
    public void End(NodeAddress node)
    {
        mapping?.End(node);
        if (!elements.TryPeek(out var frame) || frame.Owner==null)
        {
            if (node.Path.Kind==NodeKind.Element) elements.Pop();
            return;
        }
        var owner=frame.Owner;
        int id=paths[node.Path.Canonical];
        owner.Event(node.Path.Kind==NodeKind.Element?(byte)2:(byte)4,pathDigests[id-1]);
        if (node.Path.Kind!=NodeKind.Element)
        {
            if (detailClipped && leaf.Length>0 && char.IsHighSurrogate(leaf[^1])) leaf.Length--;
            string value=leaf.ToString();
            owner.Note(id,node.Occurrence,false,value,detailClipped);
            if (indexLeaf)
            {
                owner.ValueCost=checked(owner.ValueCost+value.Length+24);
                MappingRules.Require(owner.ValueCost<=131072 && owner.Values.Count<2048,"IndexRecordLimit");
                owner.Values.Add(new(valuePath,value));
                if (request.Mode==IndexMode.Selective && valuePath==id && id!=paths[frame.Node.Path.Canonical] &&
                    node.Path.Kind is NodeKind.Text or NodeKind.CData or NodeKind.Whitespace && selected.Contains(frame.Node.Path.Canonical))
                {
                    owner.ValueCost=checked(owner.ValueCost+value.Length+24);
                    MappingRules.Require(owner.ValueCost<=131072 && owner.Values.Count<2048,"IndexRecordLimit");
                    owner.Values.Add(new(paths[frame.Node.Path.Canonical],value));
                }
            }
            return;
        }
        elements.Pop();
        owner.Note(id,node.Occurrence,true,null);
        if (!frame.Root) return;
        if (mapped.Any(f=>f.Issues.Length!=0))
            throw new IndexMappingException(mapped.SelectMany(f=>f.Issues.Select(reason=>new FieldIssue(f.FieldId,reason,1))).ToArray());
        if (enabledFields!=null) mapped=mapped.Where(f=>enabledFields.Contains(f.FieldId)).ToArray();
        long count=owner.Values.Count+mapped.Sum(CountIndexValues);
        foreach (var field in mapped)
        {
            overflow.Add(field);
            omissions+=CountOmittedValues(field);
        }
        MappingRules.Require(records<request.Records && count<=request.Values-values-omissions,"IndexCountLimit");
        records++;
        values+=count;
        if(mapped.Length>0) owner.Digest.AppendData(MappingWire.Encode(mapped));
        if(parameterConfiguration!=null) owner.Digest.AppendData(parameterConfiguration);
        string digest=Convert.ToHexString(owner.Digest.GetHashAndReset());
        owner.Digest.Dispose();
        wire.Write(MappingWire.Record,new ExtractedRecord(owner.Path,owner.Occurrence,owner.Detail.ToArray(),
            owner.Limited,owner.Values.ToArray(),mapped,digest));
        mapped=[];
    }

    public static long CountIndexValues(FieldValues field)=>field.Parameters is { } parameters
        ? parameters.Sum(p=>p.Original.Length==0?0L:2L+p.Original.Length+p.Interpreted.Length)
        : (long)field.Original.Length+field.Interpreted.Length;

    public static int CountOmittedValues(FieldValues field)=>field.Parameters is { } parameters
        ? parameters.Sum(CountOmittedValues) : field.Omitted?.Length??0;

    public static void Run(Stream input,Stream output,long maximum,IndexRequest request)
    {
        var wire=new MappingWire(output,request.OutputBytes,request.Frames);
        var sink=new IndexExtraction(request,wire);
        var watch=Stopwatch.StartNew();
        long progress=0;
        try
        {
            var result=XmlEngine.Analyze(input,new(){DocumentBytes=maximum,SamplesPerPath=0},new(0,0),sink,bytes=>{
                if (bytes-progress>=8<<20) {wire.Write(MappingWire.Progress,bytes);progress=bytes;}
            });
            if (result.Sha256!=request.Hash) throw new XmlProcessingException("SnapshotMismatch");
            if (request.Plan!=null && sink.records==0) throw new XmlProcessingException("IncompatibleMapping");
            foreach (var path in result.Structure) wire.Write(MappingWire.Statistics,path);
            using var self=Process.GetCurrentProcess();
            wire.Write(MappingWire.End,new IndexFooter(result.Sha256,result.Bytes,result.Nodes,result.Structure.Count,
                sink.records,sink.values,self.PeakWorkingSet64,watch.Elapsed.TotalMilliseconds,wire.WritingMs)
            {
                ValueLengths=FooterValueLengths.Of(result), Overflow=sink.overflow.Summarize()
            });
        }
        catch(IndexMappingException e) {wire.Write(MappingWire.Failure,e.FieldIssues);throw;}
        catch(MappedValueOverflowException e) {wire.Write(MappingWire.Failure,e.Failure);throw;}
        catch(XmlProcessingException e) {wire.Write(MappingWire.Failure,e.Code);throw;}
        finally {output.Flush();}
    }
}
