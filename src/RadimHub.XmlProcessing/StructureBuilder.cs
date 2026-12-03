using System.Globalization;
using System.Text;

namespace RadimHub.XmlProcessing;

internal sealed class StructureBuilder(XmlLimits limits, PageRequest page, IXmlEventSink? sink)
{
    internal sealed class Entry(NodePath path, Entry? parent)
    {
        internal readonly NodePath Path = path;
        internal readonly Entry? Parent = parent;
        internal long Total, Parents, Min = long.MaxValue, Max, Empty, Spaces, Nonempty;
        /// <summary>Největší délka přímé hodnoty a hodnoty včetně potomků podle <see cref="ValueLength"/>.</summary>
        internal long MaxText, MaxDeep;
        internal string Type = "unknown";
        internal readonly List<string> Samples = [];
    }

    private sealed class Frame
    {
        internal Entry? Entry;
        internal NodeAddress Address;
        internal readonly Dictionary<Entry, long> Children = [];
        internal readonly StringBuilder Prefix = new();
        internal long Length;
        /// <summary>Délka přímé hodnoty ve znacích Unicode a délka textu potomků uzavřených prvků.</summary>
        internal long Points, Deep;
        internal bool NonWhitespace, HasElement;
        internal int PageSlot;
    }

    private readonly Dictionary<(Entry?, NodeKind, string, string), Entry> paths = [];
    private readonly List<Frame> frames = [new()];
    private readonly List<PreviewNode> preview = [];
    private readonly HashSet<long>? selected = page.Occurrences?.ToHashSet();
    private int depth, pathChars;
    private long matched;
    internal long Nodes { get; private set; }
    private long events;

    private void CountEvent()
    {
        if (++events > limits.Events) throw new XmlProcessingException("Events");
    }

    internal void Begin(NodeKind kind, string uri, string name)
    {
        CountEvent();
        Nodes++;
        Frame parent = frames[depth];
        var key = (parent.Entry, kind, uri, name);
        if (!paths.TryGetValue(key, out var entry))
        {
            if (paths.Count >= limits.Paths) throw new XmlProcessingException("Paths");
            string segment = FormattableString.Invariant($"/{kind}:{uri.Length}:{uri}{name.Length}:{name}");
            string prefix = parent.Entry?.Path.Canonical ?? "";
            if ((long)prefix.Length + segment.Length > limits.PathCharacters - pathChars)
                throw new XmlProcessingException("PathCharacters");
            string canonical = prefix + segment;
            pathChars += canonical.Length;
            paths.Add(key, entry = new(new(canonical, kind, uri, name), parent.Entry));
        }
        parent.Children.TryGetValue(entry, out long count);
        parent.Children[entry] = count + 1;
        parent.HasElement |= kind == NodeKind.Element;

        if (++depth == frames.Count) frames.Add(new());
        var frame = frames[depth];
        frame.Entry = entry;
        frame.Address = new(entry.Path, ++entry.Total);
        frame.PageSlot = -1;
        if ((page.CanonicalPath == null || page.CanonicalPath == entry.Path.Canonical)
            && ++matched > page.Offset && preview.Count < page.Count &&
            (selected == null || selected.Contains(frame.Address.Occurrence)))
        {
            frame.PageSlot = preview.Count;
            preview.Add(null!); // Completed at End, retained in opening order.
        }
        sink?.Begin(frame.Address);
    }

    internal void Value(ReadOnlySpan<char> value)
    {
        CountEvent();
        Frame frame = frames[depth];
        Append(frame, value);
        if (frame.Address.Path.Kind is NodeKind.Text or NodeKind.Whitespace or NodeKind.CData)
            Append(frames[depth - 1], value);
        sink?.Characters(value);
    }

    private void Append(Frame frame, ReadOnlySpan<char> value)
    {
        if (value.Length > limits.ValueCharacters - frame.Length) throw new XmlProcessingException("ValueLength");
        frame.Length += value.Length;
        frame.Points += ValueLength.OfChunk(value);
        if (!frame.NonWhitespace && value.IndexOfAnyExcept(" \t\r\n") >= 0) frame.NonWhitespace = true;
        frame.Prefix.Append(value[..Math.Min(value.Length, limits.SampleCharacters - frame.Prefix.Length)]);
    }

    private static void FinishChildren(Frame frame)
    {
        foreach (var (child, count) in frame.Children)
        {
            child.Parents++;
            child.Min = Math.Min(child.Min, count);
            child.Max = Math.Max(child.Max, count);
        }
        frame.Children.Clear();
    }

    internal void End()
    {
        CountEvent();
        var frame = frames[depth--];
        FinishChildren(frame);
        var entry = frame.Entry!;
        // A bounded UTF-16 prefix must still be valid text for a viewer or JSON consumer.
        if (frame.Length > frame.Prefix.Length && frame.Prefix.Length > 0 &&
            char.IsHighSurrogate(frame.Prefix[frame.Prefix.Length - 1]))
            frame.Prefix.Length--;
        string prefix = frame.Prefix.ToString();
        bool truncated = frame.Length > prefix.Length;
        if (frame.HasElement || frame.NonWhitespace) entry.Nonempty++;
        else if (frame.Length > 0) entry.Spaces++;
        else entry.Empty++;
        if (entry.Samples.Count < limits.SamplesPerPath && !entry.Samples.Contains(prefix))
            entry.Samples.Add(prefix);
        if (frame.NonWhitespace || frame.HasElement)
        {
            string hint = frame.HasElement ? "container" : truncated ? "text" : Guess(prefix);
            if (entry.Type == "unknown") entry.Type = hint;
            else if (entry.Type != hint) entry.Type = "mixed";
        }
        if (frame.PageSlot >= 0) preview[frame.PageSlot] = new(frame.Address, prefix, truncated);
        // Text prvku včetně potomků vzniká jen z textových uzlů; atributy ani komentáře se nepřičítají.
        long deep = frame.Points + frame.Deep;
        entry.MaxText = Math.Max(entry.MaxText, frame.Points);
        entry.MaxDeep = Math.Max(entry.MaxDeep, deep);
        if (entry.Path.Kind == NodeKind.Element) frames[depth].Deep += deep;
        sink?.End(frame.Address);
        frame.Prefix.Clear();
        frame.Length = frame.Points = frame.Deep = 0;
        frame.HasElement = frame.NonWhitespace = false;
    }

    private static string Guess(string value)
    {
        if (long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out _)) return "integer";
        if (decimal.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out _)) return "decimal";
        return bool.TryParse(value, out _) ? "boolean" : "text";
    }

    internal XmlAnalysis Finish(string hash, long bytes)
    {
        FinishChildren(frames[0]);
        var stats = paths.Values.Select(e =>
        {
            long parents = e.Parent?.Total ?? 1;
            return new PathStatistics(e.Path, e.Total, parents, e.Parents, e.Parents < parents ? 0 : e.Min,
                e.Max, e.Empty, e.Spaces, e.Nonempty, e.Type, e.Samples.AsReadOnly());
        }).ToArray();
        return new(hash, bytes, Nodes, stats, stats.Where(s => s.Path.Kind == NodeKind.Element && s.Maximum > 1)
            .Select(s => s.Path).ToArray(), preview.AsReadOnly())
        {
            ValueLengths = paths.Values.Select(e => new PathValueLength(e.Path.Canonical, e.MaxText, e.MaxDeep)).ToArray()
        };
    }
}
