namespace RadimHub.ImageProcessing;

internal sealed class TemporaryFile : IDisposable
{
    internal string Path { get; }
    internal FileStream Stream { get; }
    internal TemporaryFile()
    {
        Path = System.IO.Path.Combine(EngineRuntime.Root, "work-" + Guid.NewGuid().ToString("N") + ".tmp");
        Stream = new FileStream(Path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None,
            65536, FileOptions.Asynchronous | FileOptions.DeleteOnClose);
    }
    public void Dispose()
    {
        Stream.Dispose();
        try { if (File.Exists(Path)) File.Delete(Path); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}

internal sealed class DestinationTemporary : IDisposable
{
    internal string Path { get; }
    internal bool Created { get; set; }
    internal bool Published { get; set; }
    internal DestinationTemporary(string directory) => Path = System.IO.Path.Combine(directory,
        ".radimhub-image-" + Guid.NewGuid().ToString("N") + ".tmp");
    public void Dispose() { if (Created && !Published) File.Delete(Path); }
}

internal sealed class InputLease : IDisposable
{
    private readonly TemporaryFile? _owned;
    internal Stream Stream { get; }
    private InputLease(Stream stream, TemporaryFile? owned) { Stream = stream; _owned = owned; }
    internal static async Task<InputLease> OpenAsync(Stream source, ImageProcessingLimits limits, CancellationToken token)
    {
        Validation.Require(source.CanRead, ImageErrorCode.InvalidStream, "Vstupní stream nelze číst.");
        if (source.CanSeek)
        {
            long start = source.Position, remaining = source.Length - start;
            Validation.Require(start >= 0 && remaining >= 0, ImageErrorCode.InvalidStream, "Neplatná pozice vstupního streamu.");
            Validation.Require(remaining <= limits.MaxInputBytes, ImageErrorCode.ResourceLimit,
                $"Vstupní soubor má {Validation.FormatBytes(remaining)}, což překračuje limit {Validation.FormatBytes(limits.MaxInputBytes)}. Zmenšete soubor nebo zvolte menší zdroj.");
            return new(new WindowStream(source, start, remaining, token), null);
        }
        var temp = new TemporaryFile();
        try
        {
            byte[] buffer = new byte[65536]; long total = 0; int read;
            while ((read = await source.ReadAsync(buffer, token).ConfigureAwait(false)) > 0)
            {
                token.ThrowIfCancellationRequested(); total += read;
                Validation.Require(total <= limits.MaxInputBytes, ImageErrorCode.ResourceLimit,
                    $"Vstupní stream překročil velikostní limit {Validation.FormatBytes(limits.MaxInputBytes)}. Zmenšete soubor nebo zvolte menší zdroj.");
                await temp.Stream.WriteAsync(buffer.AsMemory(0, read), token).ConfigureAwait(false);
            }
            temp.Stream.Position = 0;
            return new(new WindowStream(temp.Stream, 0, total, token), temp);
        }
        catch { temp.Dispose(); throw; }
    }
    public void Dispose() { Stream.Dispose(); _owned?.Dispose(); }
}

/// <summary>Relative, bounded view. Dispose never closes the caller's underlying stream.</summary>
internal sealed class WindowStream(Stream inner, long start, long length, CancellationToken token) : Stream
{
    private long _position;
    internal ImageProcessingError? Failure { get; private set; }
    public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));
    public override int Read(Span<byte> buffer)
    {
        token.ThrowIfCancellationRequested();
        int count = (int)Math.Min(buffer.Length, length - _position);
        int read;
        try { inner.Position = start + _position; read = inner.Read(buffer[..count]); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        { Failure ??= new(ImageErrorCode.Io, "Čtení obrazových dat selhalo.", e.Message); throw; }
        _position += read;
        token.ThrowIfCancellationRequested(); return read;
    }
    public override long Seek(long offset, SeekOrigin origin)
    {
        token.ThrowIfCancellationRequested();
        long value = checked((origin switch { SeekOrigin.Begin => 0, SeekOrigin.Current => _position,
            SeekOrigin.End => length, _ => throw new ArgumentOutOfRangeException(nameof(origin)) }) + offset);
        if (value < 0 || value > length) throw new IOException("Offset leží mimo vstupní obraz.");
        _position = value; return value;
    }
    public override bool CanRead => true;
    public override bool CanSeek => true;
    public override bool CanWrite => false;
    public override long Length => length;
    public override long Position { get => _position; set => Seek(value, SeekOrigin.Begin); }
    public override void Flush() { }
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
}

/// <summary>Limits native encoder writes/seeks to our own seekable spool, not to caller data.</summary>
internal sealed class LimitedOutput(Stream inner, long limit, CancellationToken token) : Stream
{
    internal ImageProcessingError? Failure { get; private set; }
    private void Range(bool valid)
    {
        if (valid) return;
        Failure ??= new(ImageErrorCode.ResourceLimit,
            $"Výstupní soubor překročil velikostní limit {Validation.FormatBytes(limit)}. Snižte kvalitu, zvolte ztrátovou kompresi nebo zmenšete rozměry.");
        throw new ProcessingFailure(Failure.Code, Failure.Message);
    }
    public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));
    public override void Write(ReadOnlySpan<byte> buffer)
    {
        token.ThrowIfCancellationRequested();
        Range(buffer.Length <= limit - inner.Position);
        try { inner.Write(buffer); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        { Failure ??= new(ImageErrorCode.Io, "Zápis dočasných obrazových dat selhal.", e.Message); throw; }
        token.ThrowIfCancellationRequested();
    }
    public override int Read(byte[] buffer, int offset, int count) { token.ThrowIfCancellationRequested(); return inner.Read(buffer, offset, count); }
    public override int Read(Span<byte> buffer) { token.ThrowIfCancellationRequested(); return inner.Read(buffer); }
    public override long Seek(long offset, SeekOrigin origin)
    {
        token.ThrowIfCancellationRequested();
        long value = checked((origin switch { SeekOrigin.Begin => 0, SeekOrigin.Current => inner.Position,
            SeekOrigin.End => inner.Length, _ => throw new ArgumentOutOfRangeException(nameof(origin)) }) + offset);
        Range(value >= 0 && value <= limit);
        return inner.Seek(value, SeekOrigin.Begin);
    }
    public override void SetLength(long value)
    {
        token.ThrowIfCancellationRequested();
        Range(value >= 0 && value <= limit);
        inner.SetLength(value);
    }
    public override bool CanRead => true;
    public override bool CanSeek => true;
    public override bool CanWrite => true;
    public override long Length => inner.Length;
    public override long Position { get => inner.Position; set => Seek(value, SeekOrigin.Begin); }
    public override void Flush() { token.ThrowIfCancellationRequested(); inner.Flush(); }
}
