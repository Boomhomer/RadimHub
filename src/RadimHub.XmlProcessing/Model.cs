namespace RadimHub.XmlProcessing;

/// <summary>All character budgets use UTF-16 code units. Byte and character ceilings apply independently.</summary>
public sealed record XmlLimits
{
    public long DocumentBytes { get; init; } = 2L << 30;
    public long DocumentCharacters { get; init; } = 2L << 30;
    public int Depth { get; init; } = 128;
    public int Attributes { get; init; } = 256;
    public int ValueCharacters { get; init; } = 16 << 20;
    public int NameCharacters { get; init; } = 4096;
    public int Names { get; init; } = 16384;
    public int InternedCharacters { get; init; } = 1 << 20;
    public int Paths { get; init; } = 8192;
    public int PathCharacters { get; init; } = 4 << 20;
    public long Events { get; init; } = 100_000_000;
    public int SampleCharacters { get; init; } = 80;
    public int SamplesPerPath { get; init; } = 3;

    internal void Validate()
    {
        if (DocumentBytes <= 0 || DocumentCharacters <= 0 || Depth <= 0 || Attributes < 0 ||
            ValueCharacters < 0 || NameCharacters <= 0 || Names <= 0 || InternedCharacters <= 0 ||
            Paths <= 0 || PathCharacters <= 0 || Events <= 0 || SampleCharacters is < 0 or > 4096 ||
            SamplesPerPath is < 0 or > 16)
            throw new ArgumentOutOfRangeException(nameof(XmlLimits));
    }
}

/// <summary>Safe diagnostic code; malformed XML includes line and column only.</summary>
public class XmlProcessingException(string code, int line = 0, int column = 0) : Exception(code)
{
    public string Code { get; } = code;
    public int Line => line;
    public int Column => column;
}

public enum NodeKind { Element, Attribute, Namespace, Text, Whitespace, CData, Comment, Instruction, Declaration }

/// <summary>Canonical is an ordinal, length-prefixed sequence of expanded names, independent of encounter order.</summary>
public sealed record NodePath(string Canonical, NodeKind Kind, string NamespaceUri, string LocalName);
public readonly record struct NodeAddress(NodePath Path, long Occurrence);
public sealed record NodeLocator(string Sha256, NodeAddress Address);
public sealed record PreviewNode(NodeAddress Address, string ValuePrefix, bool Truncated);
/// <summary>Offset counts matching nodes in opening order, starting at zero. Null selects all paths.</summary>
public sealed record PageRequest(long Offset = 0, int Count = 25, string? CanonicalPath = null,
    IReadOnlyList<long>? Occurrences = null);
public sealed record PathStatistics(NodePath Path, long Occurrences, long ParentCount, long ParentsContaining,
    long Minimum, long Maximum, long Empty, long WhitespaceOnly, long Nonempty, string EstimatedType,
    IReadOnlyList<string> Samples);
public sealed record XmlAnalysis(string Sha256, long Bytes, long Nodes, IReadOnlyList<PathStatistics> Structure,
    IReadOnlyList<NodePath> RecordCandidates, IReadOnlyList<PreviewNode> Page)
{
    /// <summary>Největší délky hodnot ve stejném pořadí jako <see cref="Structure"/>.</summary>
    public IReadOnlyList<PathValueLength> ValueLengths { get; init; } = [];
}

/// <summary>Synchronous callbacks in document order; data spans expire on return. Events are provisional until EOF.</summary>
public interface IXmlEventSink
{
    void Begin(NodeAddress node);
    void Characters(ReadOnlySpan<char> value);
    void End(NodeAddress node);
}
