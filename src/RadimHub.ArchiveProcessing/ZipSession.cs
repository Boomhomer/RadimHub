namespace RadimHub.ArchiveProcessing;

// One open handle owns the index and all subsequent reads. IDs are local to this session.
public sealed class ZipSession : IDisposable
{
    private readonly FileStream input;
    private readonly Limits limits;
    private int busy;
    public string Path => Location;
    public ImmutableArray<Member> Entries { get; }
    public long ArchiveBytes { get; }
    public static ImmutableArray<CompressionLevel> Levels { get; } =
        [CompressionLevel.NoCompression, CompressionLevel.Fastest, CompressionLevel.Optimal, CompressionLevel.SmallestSize];

    public static ZipSession Open(string path, Limits? limits = null, int? codePage = null,
        CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        string full = Absolute(path);
        using var parent = Native.HoldParent(full, requireNtfs: false);
        var stream = Native.OpenRead(full);
        try { return new(stream, limits ?? new(), codePage, token, full); }
        catch { stream.Dispose(); throw; }
    }

    internal string Location { get; }
    internal ZipSession(FileStream file, Limits budget, int? page, CancellationToken token, string location)
    {
        Location = location;
        input = file;
        limits = budget;
        ArchiveBytes = file.Length;
        Entries = new Preflight(file, budget, page, token).Read();
        token.ThrowIfCancellationRequested();
    }

    public Verified Verify(Action<Update>? progress = null, CancellationToken token = default) =>
        Read(Entries, _ => Stream.Null, Phase.Verify, progress, token);

    // Bytes in the callback are provisional until this call returns. No publication by the engine.
    public Verified ReadEntry(int id, Action<ReadOnlyMemory<byte>> consume, CancellationToken token = default)
    {
        Require((uint)id < Entries.Length, "Invalid ID.", Problem.Conflict);
        return Read([Entries[id]], _ => new Callback(consume), Phase.Verify, null, token);
    }

    internal Verified Read(ImmutableArray<Member> selection, Func<Member,Stream> create,
        Phase phase, Action<Update>? progress, CancellationToken token)
    {
        Require(Interlocked.Exchange(ref busy,1) == 0, "Session busy.", Problem.Conflict);
        try
        {
            token.ThrowIfCancellationRequested();
            long total = 0;
            int done = 0;
            byte[] buffer = new byte[65536];
            foreach (var e in selection)
            {
                token.ThrowIfCancellationRequested();
                Require(ReferenceEquals(Entries[e.Id], e), "Foreign member.", Problem.Conflict);
                input.Position = e.DataOffset;
                using var range = new RangeStream(input, e.Packed, e.Method == 8, token);
                using var inflate = e.Method == 8 ? new DeflateStream(range, CompressionMode.Decompress, true) : null;
                Stream source = inflate ?? (Stream)range;
                using var dest = create(e);
                Checksum crc = default;
                long bytes = 0;
                for (;;)
                {
                    token.ThrowIfCancellationRequested();
                    int request = (int)Math.Min(buffer.Length - 1L, e.Size-bytes)+1;
                    int n;
                    try { n = source.Read(buffer,0,request); }
                    catch (InvalidDataException ex) { throw new ArchiveError(Problem.Corrupt, ex.Message); }
                    if (n == 0) break;
                    Budget(n <= limits.Total-total && n <= limits.Entry-bytes);
                    Require(n <= e.Size-bytes, "Expanded beyond declaration.");
                    crc.Add(buffer.AsSpan(0,n));
                    dest.Write(buffer,0,n);
                    total += n;
                    bytes += n;
                    progress?.Invoke(new(phase,total,done));
                }
                Require(bytes == e.Size && range.Remaining == 0, "Incomplete stream.");
                Require(crc.Value == e.Crc, "Content CRC.");
                done++;
                progress?.Invoke(new(phase,total,done));
            }
            token.ThrowIfCancellationRequested();
            Require(input.Length == ArchiveBytes, "Archive changed.", Problem.Conflict);
            return new(total,done);
        }
        finally { Volatile.Write(ref busy,0); }
    }

    public void Dispose() => input.Dispose();

    private abstract class Pipe : Stream
    {
        public override bool CanSeek => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
    }

    private sealed class Callback(Action<ReadOnlyMemory<byte>> consume) : Pipe
    {
        public override bool CanWrite => true;
        public override bool CanRead => false;
        public override void Write(byte[] buffer,int offset,int count) => consume(buffer.AsMemory(offset,count));
        public override int Read(byte[] buffer,int offset,int count) => throw new NotSupportedException();
    }

    // DeflateStream may treat premature EOF as success. A decoder asking for more at
    // the boundary has not seen the final block, even if the output CRC happens to match.
    private sealed class RangeStream(Stream file, long size, bool compressed, CancellationToken token) : Pipe
    {
        internal long Remaining { get; private set; } = size;
        public override bool CanWrite => false;
        public override bool CanRead => true;
        public override void Write(byte[] buffer,int offset,int count) => throw new NotSupportedException();
        public override int Read(byte[] buffer,int offset,int count) => Read(buffer.AsSpan(offset,count));
        public override int Read(Span<byte> dest)
        {
            token.ThrowIfCancellationRequested();
            if (dest.IsEmpty) return 0;
            if (Remaining == 0)
            {
                Require(!compressed, "Truncated Deflate.");
                return 0;
            }
            int n = file.Read(dest[..(int)Math.Min(dest.Length, Remaining)]);
            Require(n > 0, "Unexpected end.");
            Remaining -= n;
            return n;
        }
    }
}
