namespace RadimHub.Backup.V2;

// A seekable write-through ceiling ensures a writer cannot exceed its byte budget.
internal sealed class BoundedArchive(Stream output, long limit) : Stream
{
    public override bool CanRead => false;
    public override bool CanSeek => true;
    public override bool CanWrite => true;
    public override long Length => output.Length;

    public override long Position
    {
        get => output.Position;
        set => output.Position = value;
    }

    public override void Flush() => output.Flush();
    public override long Seek(long offset, SeekOrigin origin) => output.Seek(offset, origin);
    public override void SetLength(long value) => throw new NotSupportedException();
    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));

    public override void Write(ReadOnlySpan<byte> buffer)
    {
        Check(buffer.Length);
        output.Write(buffer);
    }

    public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
    {
        Check(buffer.Length);
        return output.WriteAsync(buffer, cancellationToken);
    }

    private void Check(int count) =>
        V2ReadRules.Require(count <= limit - output.Position, "Output byte budget exceeded.", BackupReadIssue.Limit);
}
