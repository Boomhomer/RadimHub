using System.Buffers.Binary;
using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace RadimHub.XmlProcessing;

public sealed record MappingFooter(string Hash,long Bytes,long Nodes,int Paths,MappingCounts Counts,long WorkerPeakBytes,
    double WritingMs=0,double SubtreeEvaluationMs=0)
{
    /// <summary>Jen v režimu <see cref="MappingMode.Structure"/>: největší délky hodnot ve stejném pořadí jako zprávy Path.</summary>
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public FooterValueLengths? ValueLengths {get;init;}
}

/// <summary>Největší délky hodnot podle <see cref="ValueLength"/>; prvek i odpovídá i-té zprávě Path.</summary>
public sealed record FooterValueLengths(string Algorithm,long[] Text,long[] Deep)
{
    public static FooterValueLengths Of(XmlAnalysis result)=>new(ValueLength.Algorithm,
        result.ValueLengths.Select(v=>v.Text).ToArray(),result.ValueLengths.Select(v=>v.Deep).ToArray());

    /// <summary>
    /// Ověří měření přijaté od workeru proti cestám ve stejném pořadí a vrátí je, nebo null při porušení protokolu.
    /// </summary>
    public IReadOnlyList<PathValueLength>? Verify(IReadOnlyList<NodePath> paths)
    {
        // JSON může poslat null i u pole, které typ nepřipouští.
        if (Algorithm!=ValueLength.Algorithm || Text is null || Deep is null || Text.Length!=paths.Count || Deep.Length!=paths.Count) return null;
        var result=new PathValueLength[paths.Count];
        for (int i=0;i<paths.Count;i++)
        {
            if (Text[i] is <0 or >16<<20 || Deep[i]<Text[i] || Deep[i]>2L<<30 ||
                paths[i].Kind!=NodeKind.Element && Deep[i]!=Text[i]) return null;
            result[i]=new(paths[i].Canonical,Text[i],Deep[i]);
        }
        return result;
    }
}

// Shared wire format. Readers check physical, logical and session lengths before retaining payloads.
public sealed class MappingWire(Stream pipe,long budget,long frameLimit = long.MaxValue, byte lastType = MappingWire.Failure)
{
    public MappingWire(Stream pipe,int budget) : this(pipe,(long)budget) { }
    public const int RequestLimit=128*1024;
    private const int Fragment=16384, MessageLimit=1024*1024;
    public const byte Record=1,Path=2,End=3,Progress=4,Failure=5,Statistics=6;
    private static readonly JsonSerializerOptions Json=new(){UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow};
    public long Transferred {get;private set;}
    public long Frames {get;private set;}
    private long writeTicks;
    public double WritingMs => writeTicks*1000d/Stopwatch.Frequency;
    private readonly byte[] header=new byte[6];
    public static T Decode<T>(ReadOnlySpan<byte> bytes) => JsonSerializer.Deserialize<T>(bytes,Json) ??
        throw new InvalidDataException("MappingProtocol");
    public static byte[] Encode<T>(T value)=>JsonSerializer.SerializeToUtf8Bytes(value,Json);
    private void Count(int n)
    {
        if (n<1 || n>Fragment || n+6>budget-Transferred) throw new InvalidDataException("OutputBudget");
        if (Frames>=frameLimit) throw new InvalidDataException("FrameBudget");
        Frames++;
        Transferred=checked(Transferred+n+6);
    }
    public void Write<T>(byte type,T value)
        => WritePayload(type, Encode(value));

    public void WritePayload(byte type, ReadOnlySpan<byte> payload)
    {
        long started=Stopwatch.GetTimestamp();
        if (payload.Length>MessageLimit) throw new InvalidDataException("FrameBudget");
        for(int pos=0;pos<payload.Length;)
        {
            int n=Math.Min(Fragment,payload.Length-pos);
            Count(n);
            header[0]=type;
            header[1]=(byte)(pos+n==payload.Length?1:0);
            BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(2),n);
            pipe.Write(header);
            pipe.Write(payload.Slice(pos,n));
            pos+=n;
        }
        writeTicks+=Stopwatch.GetTimestamp()-started;
    }
    public async Task<(byte Type,byte[] Payload)> ReadAsync(CancellationToken ct)
    {
        using var message=new MemoryStream();
        byte type=0;
        do
        {
            await pipe.ReadExactlyAsync(header,ct).ConfigureAwait(false);
            int n=BinaryPrimitives.ReadInt32LittleEndian(header.AsSpan(2));
            Count(n);
            if (header[0]<Record || header[0]>lastType || header[1]>1 || (type!=0 && header[0]!=type) ||
                n>MessageLimit-message.Length || (header[1]==0 && n!=Fragment)) throw new InvalidDataException("MappingProtocol");
            type=header[0];
            int offset=(int)message.Length;
            message.SetLength(offset+n);
            await pipe.ReadExactlyAsync(message.GetBuffer().AsMemory(offset,n),ct).ConfigureAwait(false);
        } while(header[1]==0);
        return (type,message.ToArray());
    }
}
