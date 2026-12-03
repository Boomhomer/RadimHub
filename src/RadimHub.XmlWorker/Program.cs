using System.Buffers.Binary;
using System.Text;
using RadimHub.XmlProcessing;

// Protocol v1. Only a bounded root-name preview and a fixed-length summary leave the process.
try
{
    using var input = Console.OpenStandardInput();
    using var output = Console.OpenStandardOutput();
    byte[] header = new byte[28];
    input.ReadExactly(header);
    long maximum = BinaryPrimitives.ReadInt64LittleEndian(header.AsSpan(20));
    if (maximum is < 1 or > (2L << 30)) return 2;
    if (header.AsSpan(0,4).SequenceEqual("RHI1"u8))
    {
        var request=MappingWire.Decode<IndexRequest>(ReadRequest(input));
        request.Validate();
        using var buffered=new BufferedStream(output,65536);
        buffered.Write(header,0,20);
        buffered.Flush();
        IndexExtraction.Run(input,buffered,maximum,request);
        return 0;
    }
    if (header.AsSpan(0,4).SequenceEqual("RHM2"u8)) return Map(input,output,header,maximum);
    if (header.AsSpan(0,4).SequenceEqual("RHV1"u8))
    {
        using var buffered = new BufferedStream(output, 65536);
        buffered.Write(header, 0, 20);
        try { ViewerCapture.Run(input, buffered, maximum); }
        catch (XmlProcessingException error)
        {
            new MappingWire(buffered, 1024).Write(MappingWire.Failure, error.Code);
            return 78;
        }
        catch (InvalidDataException) { return 79; }
        return 0;
    }
    if (!header.AsSpan(0,4).SequenceEqual("RHB1"u8)) return 2;
    output.Write(header,0,20);
    var result = XmlEngine.Analyze(input,new() { DocumentBytes = maximum, SamplesPerPath = 0 },new(0,0),
        new Preview(output));
    byte[] summary = new byte[52];
    Convert.FromHexString(result.Sha256).CopyTo(summary,0);
    BinaryPrimitives.WriteInt64LittleEndian(summary.AsSpan(32),result.Bytes);
    BinaryPrimitives.WriteInt64LittleEndian(summary.AsSpan(40),result.Nodes);
    BinaryPrimitives.WriteInt32LittleEndian(summary.AsSpan(48),result.Structure.Count);
    output.Write(summary);
    output.Flush();
    return 0;
}
catch (OutOfMemoryException) { return 77; }
catch (Exception) { return 78; }

static byte[] ReadRequest(Stream input)
{
    Span<byte> size=stackalloc byte[4];
    input.ReadExactly(size);
    int length=BinaryPrimitives.ReadInt32LittleEndian(size);
    if (length is <1 or >MappingWire.RequestLimit) throw new InvalidDataException("RequestBudget");
    var data=new byte[length];
    input.ReadExactly(data);
    return data;
}

static int Map(Stream input,Stream output,byte[] header,long maximum)
{
    var request=MappingWire.Decode<MappingRequest>(ReadRequest(input));
    MappingRules.Validate(request);
    output.Write(header,0,20);
    var wire=new MappingWire(output,request.OutputBudget);
    try
    {
        var sink=request.Plan==null ? null : new MappingSink(request,r=>wire.Write(MappingWire.Record,r));
        long last=0;
        var result=XmlEngine.Analyze(input,new(){DocumentBytes=maximum,SamplesPerPath=request.Samples?3:0},
            new(0,0),sink,bytes=>{
                if (bytes-last>=8<<20) {wire.Write(MappingWire.Progress,bytes);last=bytes;}
            });
        if (result.Sha256!=request.Hash) throw new XmlProcessingException("SnapshotMismatch");
        foreach (var path in result.Structure) wire.Write(MappingWire.Path,path);
        using var self=System.Diagnostics.Process.GetCurrentProcess();
        wire.Write(MappingWire.End,new MappingFooter(result.Sha256,result.Bytes,result.Nodes,result.Structure.Count,
            sink?.Counts??new(0,0,[]),self.PeakWorkingSet64,wire.WritingMs,sink?.SubtreeEvaluationMs??0)
        {
            ValueLengths=request.Mode==MappingMode.Structure ? FooterValueLengths.Of(result) : null
        });
        output.Flush();
        return 0;
    }
    catch (MappedValueOverflowException e) {wire.Write(MappingWire.Failure,e.Failure); return 78;}
    catch (XmlProcessingException e) {wire.Write(MappingWire.Failure,e.Code); return 78;}
    catch (InvalidDataException) {return 79;}
}

internal sealed class Preview(Stream output) : IXmlEventSink
{
    private bool sent;
    public void Begin(NodeAddress node)
    {
        if (sent || node.Path.Kind != NodeKind.Element) return;
        sent = true;
        var name = node.Path.LocalName;
        int length = Math.Min(name.Length,64);
        if (char.IsHighSurrogate(name[length-1])) length--;
        byte[] bytes = Encoding.UTF8.GetBytes(name[..length]);
        output.WriteByte((byte)bytes.Length);
        output.Write(bytes);
        output.Flush();
    }
    public void End(NodeAddress node) { }
    public void Characters(ReadOnlySpan<char> value) { }
}
