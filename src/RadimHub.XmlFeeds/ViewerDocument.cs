using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Text;
using RadimHub.XmlProcessing;

namespace RadimHub.XmlFeeds;

public sealed record ViewerValue(NodePath Path, int Parent, string? Text, bool Limited)
{
    public bool BoundaryLimited { get; init; }
}
public sealed record ViewerFragment(long Ordinal, IReadOnlyList<ViewerValue> Values, bool Limited)
{
    public bool BoundaryLimited { get; init; }
}

/// <summary>A verified document and its disposable navigation cache.</summary>
public sealed class ViewerDocument : IDisposable
{
    public const int PageSize = 25;
    private readonly Stream _source;
    private readonly ViewerTape _tape;
    private readonly object _gate = new();
    private bool _disposed;

    internal ViewerDocument(Stream source, ViewerTape tape, ViewerFooter footer, string encoding, string prefix,
        bool prefixLimited, TimeSpan duration)
    {
        _source = source;
        _tape = tape;
        (Profile, Encoding, SourcePrefix, SourceLimited, Duration) = (footer, encoding, prefix, prefixLimited, duration);
        Structure = Array.AsReadOnly(tape.Paths.Select(item => item.Statistics!).ToArray());
    }

    public ViewerFooter Profile { get; }
    public IReadOnlyList<PathStatistics> Structure { get; }
    public string Encoding { get; }
    public string SourcePrefix { get; }
    public bool SourceLimited { get; }
    public TimeSpan Duration { get; }
    public long CacheBytes => _tape.Bytes;

    public ViewerFragment[] ReadPage(string path, long first, int take, CancellationToken cancellation = default)
    {
        if (first < 1 || take is < 1 or > PageSize) throw new ArgumentOutOfRangeException(nameof(first));
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            cancellation.ThrowIfCancellationRequested();
            var target = _tape.PathsByKey[path];
            var results = new List<ViewerFragment>(take);
            for (long ordinal = first; ordinal <= target.Count && results.Count < take; ordinal++)
                results.Add(_tape.Read(target, ordinal, cancellation));
            return results.ToArray();
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            try { _tape.Dispose(); }
            finally { _source.Dispose(); }
        }
    }
}

internal sealed class ViewerTape(FileStream events, FileStream offsets, long budget, string workspace) : IDisposable
{
    internal sealed class PathIndex(NodePath path, int parent)
    {
        private const int Block = 256;
        private readonly long[] _pending = new long[Block];
        private readonly List<long> _pages = [];
        internal NodePath Path { get; } = path;
        internal int Parent { get; } = parent;
        internal long Count { get; private set; }
        internal PathStatistics? Statistics { get; set; }

        internal void Add(long position, FileStream offsets)
        {
            int index = (int)(Count++ % Block);
            _pending[index] = position;
            if (index != Block - 1) return;
            _pages.Add(offsets.Position);
            offsets.Write(MemoryMarshal.AsBytes(_pending.AsSpan()));
        }

        internal long Offset(long ordinal, FileStream offsets)
        {
            int page = checked((int)((ordinal - 1) / Block));
            int index = (int)((ordinal - 1) % Block);
            if (page == _pages.Count) return _pending[index];
            offsets.Position = _pages[page] + index * sizeof(long);
            Span<byte> bytes = stackalloc byte[sizeof(long)];
            offsets.ReadExactly(bytes);
            return BinaryPrimitives.ReadInt64LittleEndian(bytes);
        }
    }

    internal List<PathIndex> Paths { get; } = [];
    internal Dictionary<string, PathIndex> PathsByKey { get; } = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _ids = new(StringComparer.Ordinal);
    private readonly Stack<int> _elements = new();
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);
    private long _nodes, _lastDiskCheck, _bytes;
    internal long Bytes => _bytes;

    internal void AddPath(NodePath path)
    {
        Check(Paths.Count < 8192 && Enum.IsDefined(path.Kind) && path.Canonical.Length <= 1 << 20 &&
            path.LocalName.Length + path.NamespaceUri.Length <= 8192 && !PathsByKey.ContainsKey(path.Canonical));
        var parentKey = MappingRules.ParentPath(path);
        int parent = parentKey.Length == 0 ? 0 : _ids.GetValueOrDefault(parentKey);
        Check(parentKey.Length == 0 || parent > 0 && Paths[parent - 1].Path.Kind == NodeKind.Element);
        var index = new PathIndex(path, parent);
        Paths.Add(index);
        PathsByKey.Add(path.Canonical, index);
        _ids.Add(path.Canonical, Paths.Count);
    }

    internal void Append(byte[] block, CancellationToken cancellation)
    {
        Check(block.Length is > 0 and <= ViewerCapture.BlockBytes + ViewerCapture.ValueCharacters * 4 + 16);
        long start = events.Position;
        if (start + block.Length + offsets.Position + 3L * block.Length > budget)
            throw new InvalidDataException("ViewerStorageBudget");
        if (start - _lastDiskCheck >= 8 << 20)
        {
            if (ViewerWorkspace.Headroom(workspace) < 8 << 20) throw new InvalidDataException("ViewerStorageBudget");
            _lastDiskCheck = start;
        }
        int pos = 0;
        while (pos < block.Length)
        {
            int at = pos;
            int id = Number(block, ref pos);
            Check(id != 0 && id >= -Paths.Count && id <= Paths.Count);
            if (id < 0)
            {
                Check(_elements.TryPop(out int active) && active == -id);
                continue;
            }
            PathIndex path = Paths[id - 1];
            Check(path.Parent == (_elements.TryPeek(out int parent) ? parent : 0) && ++_nodes <= ViewerCapture.NodeLimit);
            path.Add(start + at, offsets);
            if (path.Path.Kind == NodeKind.Element)
            {
                Check(_elements.Count < 128);
                _elements.Push(id);
            }
            else
            {
                int size = Number(block, ref pos);
                if (size < 0) size = ~size;
                Check(size <= ViewerCapture.ValueCharacters * 4 && size <= block.Length - pos);
                pos += size;
            }
        }
        cancellation.ThrowIfCancellationRequested();
        events.Write(block);
    }

    private static int Number(byte[] bytes, ref int at)
    {
        Check(at <= bytes.Length - sizeof(int));
        int value = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(at));
        at += sizeof(int);
        return value;
    }

    internal void Verify(ViewerFooter footer, long maximum)
    {
        Check(footer.Bytes is > 0 && footer.Bytes <= maximum && footer.Hash.Length == 64 &&
            footer.Hash.All(char.IsAsciiHexDigit) && footer.Paths == Paths.Count && footer.WorkerPeakBytes > 0 &&
            footer.Nodes == _nodes && _nodes > 0 && _elements.Count == 0 &&
            Paths.All(path => path.Statistics is not null) &&
            Paths.Count(path => path.Parent == 0 && path.Path.Kind == NodeKind.Element && path.Count == 1) == 1);
        events.Flush();
        offsets.Flush();
        _bytes = events.Length + offsets.Length;
    }

    internal void AddStatistics(PathStatistics stats)
    {
        Check(PathsByKey.TryGetValue(stats.Path.Canonical, out var path) && path.Path == stats.Path &&
            path.Statistics is null && stats.Occurrences == path.Count && stats.Occurrences > 0 &&
            stats.Samples.Count == 0 && stats.ParentCount == (path.Parent == 0 ? 1 : Paths[path.Parent - 1].Count) &&
            stats.ParentsContaining is > 0 && stats.ParentsContaining <= stats.ParentCount &&
            stats.Minimum >= 0 && stats.Maximum >= stats.Minimum && stats.Maximum <= stats.Occurrences &&
            stats.EstimatedType is "unknown" or "container" or "mixed" or "text" or "integer" or "decimal" or "boolean");
        path!.Statistics = stats;
    }

    internal ViewerFragment Read(PathIndex path, long ordinal, CancellationToken cancellation)
    {
        const int byteLimit = 64 * 1024, nodeLimit = 512;
        events.Position = path.Offset(ordinal, offsets);
        long end = Math.Min(events.Length, events.Position + byteLimit);
        using var read = new BinaryReader(events, StrictUtf8, leaveOpen: true);
        var values = new List<ViewerValue>();
        var parents = new Stack<int>();
        bool limited = false;
        while (events.Position <= end - sizeof(int) && values.Count < nodeLimit)
        {
            cancellation.ThrowIfCancellationRequested();
            int id = read.ReadInt32();
            if (id < 0)
            {
                parents.Pop();
                if (parents.Count == 0) return new(ordinal, values, limited);
                continue;
            }
            NodePath node = Paths[id - 1].Path;
            int parent = parents.TryPeek(out int index) ? index : -1;
            if (node.Kind == NodeKind.Element)
            {
                parents.Push(values.Count);
                values.Add(new(node, parent, null, false));
            }
            else
            {
                if (events.Position > end - sizeof(int)) break;
                int size = read.ReadInt32();
                bool clipped = size < 0;
                if (clipped) size = ~size;
                if (events.Position + size > end) break;
                values.Add(new(node, parent, StrictUtf8.GetString(read.ReadBytes(size)), clipped));
                if (parent < 0) return new(ordinal, values, clipped);
                limited |= clipped;
            }
        }
        // Only elements still open at the cut can have missing children or text.
        foreach (int index in parents) values[index] = values[index] with { BoundaryLimited = true };
        return new(ordinal, values, true) { BoundaryLimited = true };
    }

    private static void Check(bool valid)
    {
        if (!valid) throw new InvalidDataException("ViewerProtocol");
    }

    public void Dispose()
    {
        try { events.Dispose(); }
        finally { offsets.Dispose(); }
    }
}
