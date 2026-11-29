using System.Diagnostics;
using System.Text;

namespace RadimHub.XmlProcessing;

// A bounded binary event stream from the same parser that profiles the document.
public static class ViewerCapture
{
    public const byte Events = MappingWire.Record;
    public const int BlockBytes = 64 * 1024;
    public const int ValueCharacters = 4096;
    public const long WireBytes = 6L << 30;
    public const long NodeLimit = 50_000_000;

    public static void Run(Stream input, Stream output, long maximum)
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var wire = new MappingWire(output, WireBytes);
        using var sink = new Capture(wire);
        long last = 0;
        var result = XmlEngine.Analyze(input, new() { DocumentBytes = maximum, SamplesPerPath = 0 },
            new(Count: 0), sink, bytes =>
            {
                if (bytes - last < 8 << 20) return;
                wire.Write(MappingWire.Progress, bytes);
                last = bytes;
            });
        sink.Flush();
        foreach (var path in result.Structure) wire.Write(MappingWire.Path, path);
        using var process = Process.GetCurrentProcess();
        wire.Write(MappingWire.End, new ViewerFooter(result.Sha256, result.Bytes, result.Nodes,
            result.Structure.Count, process.PeakWorkingSet64));
    }

    private sealed class Capture(MappingWire wire) : IXmlEventSink, IDisposable
    {
        private readonly Dictionary<NodePath, int> _paths = new(ReferenceEqualityComparer.Instance);
        private readonly MemoryStream _block = new(BlockBytes + ValueCharacters * 4 + 16);
        private readonly char[] _text = new char[ValueCharacters];
        private readonly byte[] _utf8 = new byte[ValueCharacters * 4];
        private int _leaf, _length;
        private bool _limited;
        private long _nodes;

        public void Begin(NodeAddress node)
        {
            if (++_nodes > NodeLimit) throw new XmlProcessingException("ViewerNodes");
            if (!_paths.TryGetValue(node.Path, out int id))
            {
                Flush();
                _paths.Add(node.Path, id = _paths.Count + 1);
                wire.Write(MappingWire.Statistics, node.Path);
            }
            if (node.Path.Kind == NodeKind.Element) Write(id);
            else
            {
                _leaf = id;
                _length = 0;
                _limited = false;
            }
        }

        public void Characters(ReadOnlySpan<char> value)
        {
            int take = Math.Min(value.Length, _text.Length - _length);
            value[..take].CopyTo(_text.AsSpan(_length));
            _length += take;
            _limited |= take != value.Length;
        }

        public void End(NodeAddress node)
        {
            if (node.Path.Kind == NodeKind.Element) Write(-_paths[node.Path]);
            else
            {
                if (_length > 0 && char.IsHighSurrogate(_text[_length - 1])) { _length--; _limited = true; }
                int size = Encoding.UTF8.GetBytes(_text.AsSpan(0, _length), _utf8);
                Write(_leaf);
                Write(_limited ? ~size : size);
                _block.Write(_utf8, 0, size);
            }
            if (_block.Length >= BlockBytes) Flush();
        }

        private void Write(int value)
        {
            Span<byte> bytes = stackalloc byte[4];
            System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(bytes, value);
            _block.Write(bytes);
        }

        public void Flush()
        {
            if (_block.Length == 0) return;
            wire.WritePayload(Events, _block.GetBuffer().AsSpan(0, (int)_block.Length));
            _block.SetLength(0);
        }

        public void Dispose() => _block.Dispose();
    }
}

public sealed record ViewerFooter(string Hash, long Bytes, long Nodes, int Paths, long WorkerPeakBytes);
