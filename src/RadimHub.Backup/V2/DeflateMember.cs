using System.Buffers;
using System.Runtime.InteropServices;
using ICSharpCode.SharpZipLib;
using ICSharpCode.SharpZipLib.Zip.Compression;

namespace RadimHub.Backup.V2;

// A framing check around a library decoder. The bounded source owns no archive handle.
internal sealed class DeflateMember(EntryRange source) : Stream
{
    private readonly Inflater _inflater = new(noHeader: true);
    private readonly byte[] _encoded = ArrayPool<byte>.Shared.Rent(32 * 1024);

    public override bool CanRead => true;
    public override bool CanSeek => false;
    public override bool CanWrite => false;
    public override long Length => throw new NotSupportedException();
    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

    public override int Read(byte[] buffer, int offset, int count) =>
        throw new NotSupportedException("Deflate verification requires asynchronous reads.");

    // OBS-04: the base array overload would route through the synchronous Read above.
    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken token) =>
        ReadAsync(buffer.AsMemory(offset, count), token).AsTask();

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken token = default)
    {
        if (buffer.IsEmpty)
            return 0;
        if (!MemoryMarshal.TryGetArray((ReadOnlyMemory<byte>)buffer, out var output))
            throw new ArgumentException("Expected a managed transfer buffer.", nameof(buffer));

        while (true)
        {
            token.ThrowIfCancellationRequested();
            int decoded;
            try
            {
                decoded = _inflater.Inflate(output.Array!, output.Offset, output.Count);
            }
            catch (SharpZipBaseException)
            {
                throw new BackupReadException(BackupReadIssue.Integrity, "Invalid Deflate body.");
            }
            if (_inflater.IsFinished)
            {
                V2ReadRules.Require(_inflater.RemainingInput == 0 && source.Position == source.Length,
                    "Unexpected bytes after the Deflate stream.", BackupReadIssue.Integrity);
                return decoded;
            }
            if (decoded != 0)
                return decoded;

            V2ReadRules.Require(_inflater.IsNeedingInput, "Deflate stream made no progress.");
            int read = await source.ReadAsync(_encoded, token).ConfigureAwait(false);
            V2ReadRules.Require(read > 0, "Deflate stream ended before its final block.", BackupReadIssue.Integrity);
            _inflater.SetInput(_encoded, 0, read);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            ReturnBuffer();
        base.Dispose(disposing);
    }

    private bool _returned;
    private void ReturnBuffer()
    {
        if (_returned)
            return;
        _returned = true;
        ArrayPool<byte>.Shared.Return(_encoded);
    }

    public override void Flush() => throw new NotSupportedException();
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
}
