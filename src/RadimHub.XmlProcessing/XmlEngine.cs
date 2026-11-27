using System.Xml;

namespace RadimHub.XmlProcessing;

public static class XmlEngine
{
    /// <summary>Validates to EOF, profiles and hashes the bytes read from the current stream position.
    /// The caller owns the stream on success, cancellation and failure. Run off the UI thread.
    /// Progress reports consumed bytes. A returned page has at most 1024 nodes.</summary>
    public static XmlAnalysis Analyze(Stream input, XmlLimits? limits = null, PageRequest? page = null,
        IXmlEventSink? sink = null, Action<long>? progress = null, CancellationToken cancellation = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        limits ??= new();
        limits.Validate();
        page ??= new();
        if (page.Offset < 0 || page.Count is < 0 or > 1024) throw new ArgumentOutOfRangeException(nameof(page));
        if (page.Occurrences is { } selected && (selected.Count > 1024 || page.Offset != 0 ||
            page.CanonicalPath == null || selected.Any(n => n < 1)))
            throw new ArgumentOutOfRangeException(nameof(page));
        cancellation.ThrowIfCancellationRequested();
        using var stream = new DigestInput(input, limits.DocumentBytes, cancellation, progress);
        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, NameTable = new BudgetNames(limits),
            MaxCharactersInDocument = limits.DocumentCharacters, MaxCharactersFromEntities = 4096
        };
        var profile = new StructureBuilder(limits, page, sink);
        char[] chunk = new char[4096];
        try
        {
            using var reader = XmlReader.Create(stream, settings);
            void Leaf(NodeKind kind)
            {
                cancellation.ThrowIfCancellationRequested();
                profile.Begin(kind, reader.NamespaceURI, reader.LocalName);
                int n;
                while ((n = reader.ReadValueChunk(chunk, 0, chunk.Length)) > 0)
                {
                    cancellation.ThrowIfCancellationRequested();
                    profile.Value(chunk.AsSpan(0, n));
                }
                profile.End();
            }

            while (reader.Read())
            {
                cancellation.ThrowIfCancellationRequested();
                switch (reader.NodeType)
                {
                    case XmlNodeType.Element:
                        if (reader.Depth >= limits.Depth) throw new XmlProcessingException("Depth");
                        if (reader.AttributeCount > limits.Attributes) throw new XmlProcessingException("Attributes");
                        profile.Begin(NodeKind.Element, reader.NamespaceURI, reader.LocalName);
                        if (reader.MoveToFirstAttribute())
                        {
                            do { Leaf(reader.NamespaceURI == "http://www.w3.org/2000/xmlns/" ? NodeKind.Namespace : NodeKind.Attribute); }
                            while (reader.MoveToNextAttribute());
                            reader.MoveToElement();
                        }
                        if (reader.IsEmptyElement) profile.End();
                        break;
                    case XmlNodeType.EndElement: profile.End(); break;
                    case XmlNodeType.Text: Leaf(NodeKind.Text); break;
                    case XmlNodeType.SignificantWhitespace:
                    case XmlNodeType.Whitespace: Leaf(NodeKind.Whitespace); break;
                    case XmlNodeType.CDATA: Leaf(NodeKind.CData); break;
                    case XmlNodeType.Comment: Leaf(NodeKind.Comment); break;
                    case XmlNodeType.ProcessingInstruction: Leaf(NodeKind.Instruction); break;
                    case XmlNodeType.XmlDeclaration: Leaf(NodeKind.Declaration); break;
                }
            }
        }
        catch (XmlException error)
        {
            // Parser messages can embed source values and system identifiers.
            throw new XmlProcessingException("XmlRejected", error.LineNumber, error.LinePosition);
        }
        cancellation.ThrowIfCancellationRequested();
        return profile.Finish(stream.Finish(), stream.Bytes);
    }
}

public static class XmlNavigation
{
    /// <summary>Replays a borrowed stream from its current position. Validates snapshot identity before returning.</summary>
    public static PreviewNode Resolve(Stream input, NodeLocator locator, XmlLimits? limits = null,
        CancellationToken cancellation = default)
    {
        if (locator.Address.Occurrence < 1) throw new ArgumentOutOfRangeException(nameof(locator));
        var result = XmlEngine.Analyze(input, limits,
            new(locator.Address.Occurrence - 1, 1, locator.Address.Path.Canonical), cancellation: cancellation);
        if (result.Sha256 != locator.Sha256) throw new XmlProcessingException("SnapshotMismatch");
        return FindCached(result, locator) ?? throw new XmlProcessingException("NodeMissing");
    }

    /// <summary>Searches a bounded, previously validated page in memory. A miss returns null.</summary>
    public static PreviewNode? FindCached(XmlAnalysis analysis, NodeLocator locator)
    {
        if (analysis.Sha256 != locator.Sha256) throw new XmlProcessingException("SnapshotMismatch");
        for (int i = 0; i < analysis.Page.Count; i++)
            if (analysis.Page[i].Address == locator.Address) return analysis.Page[i];
        return null;
    }
}
