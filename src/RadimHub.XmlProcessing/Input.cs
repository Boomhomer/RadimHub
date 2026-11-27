using System.Security.Cryptography;
using System.Xml;

namespace RadimHub.XmlProcessing;

internal sealed class BudgetNames(XmlLimits limits) : XmlNameTable
{
    private readonly NameTable names = new();
    private int count, characters;

    private void Length(int length)
    {
        if (length > limits.NameCharacters) throw new XmlProcessingException("NameLength");
    }

    private void Reserve(int length)
    {
        if (++count > limits.Names || length > limits.InternedCharacters - characters)
            throw new XmlProcessingException("NameTable");
        characters += length;
    }

    public override string? Get(string value) { Length(value.Length); return names.Get(value); }
    public override string? Get(char[] buffer, int start, int length)
    { Length(length); return names.Get(buffer, start, length); }

    public override string Add(string value)
    {
        var existing = Get(value);
        if (existing != null) return existing;
        Reserve(value.Length);
        return names.Add(value);
    }
    public override string Add(char[] buffer, int start, int length)
    {
        var existing = Get(buffer, start, length);
        if (existing != null) return existing;
        Reserve(length);
        return names.Add(buffer, start, length);
    }
}

// Borrows the source. Read-ahead contributes to the byte digest, never to a node locator.
internal sealed class DigestInput(Stream source, long maximum, CancellationToken token, Action<long>? progress) : Stream
{
    private readonly IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
    private long reported;
    public long Bytes { get; private set; }
    public string Finish() => Convert.ToHexString(hash.GetHashAndReset());
    public override int Read(byte[] buffer, int offset, int count)
    {
        token.ThrowIfCancellationRequested();
        int size = (int)Math.Min(count, maximum - Bytes);
        if (size == 0 && count > 0) size = 1;
        int n = token.CanBeCanceled
            ? source.ReadAsync(buffer.AsMemory(offset, size), token).AsTask().GetAwaiter().GetResult()
            : source.Read(buffer, offset, size);
        token.ThrowIfCancellationRequested();
        if (n > maximum - Bytes) throw new XmlProcessingException("DocumentBytes");
        Bytes += n;
        hash.AppendData(buffer, offset, n);
        if (Bytes - reported >= 65536 || n == 0)
        {
            reported = Bytes;
            progress?.Invoke(Bytes);
        }
        return n;
    }
    protected override void Dispose(bool disposing) { if (disposing) hash.Dispose(); base.Dispose(disposing); }
    public override bool CanRead => true;
    public override bool CanSeek => false;
    public override bool CanWrite => false;
    public override long Length => throw new NotSupportedException();
    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
    public override void Flush() { }
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
}
