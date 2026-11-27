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
    if (!header.AsSpan(0,4).SequenceEqual("RHB1"u8) || maximum is < 1 or > (2L << 30)) return 2;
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
