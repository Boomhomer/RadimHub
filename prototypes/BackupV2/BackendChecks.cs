using System.IO.Compression;
using System.Text;
using static BackupV2.Container;

namespace BackupV2;

internal static class BackendChecks
{
    public static async Task RunAsync()
    {
        byte[] expected = Encoding.UTF8.GetBytes(string.Concat(Enumerable.Repeat("Syntetický text.\n", 2048)));
        using var encoded = new MemoryStream();
        using (var compressor = new DeflateStream(encoded, CompressionLevel.Fastest, leaveOpen: true))
            compressor.Write(expected);
        byte[] valid = encoded.ToArray();

        await ExpectValidAsync(valid, valid.Length, expected);
        await ExpectValidAsync(valid.Concat(new byte[] { 0x7f }).ToArray(), valid.Length, expected);
        byte[] suffix = [.. valid, 0x7f];
        using (var baseline = new DeflateStream(new MemoryStream(suffix), CompressionMode.Decompress))
        using (var result = new MemoryStream())
        {
            await baseline.CopyToAsync(result);
            Require(result.ToArray().SequenceEqual(expected), "Baseline Deflate behavior changed.");
        }
        await ExpectInvalidAsync(suffix, "after the Deflate");
        await ExpectInvalidAsync(valid[..^1], "before its final block");
        await ExpectInvalidAsync([0x07], "Invalid Deflate body");
        using (var empty = new DeflateMember(new EntryRange(new MemoryStream(new byte[] { 0x03, 0x00 }), 2)))
            Require(await empty.ReadAsync(new byte[1]) == 0, "Empty Deflate output.");
        Console.WriteLine("PASS Deflate valid/empty, bounded source, BCL suffix comparison, strict suffix/truncation/block rejection");
    }

    private static async Task ExpectValidAsync(byte[] bytes, int length, byte[] expected)
    {
        using var source = new MemoryStream(bytes);
        using var decoder = new DeflateMember(new EntryRange(source, length));
        using var result = new MemoryStream();
        await decoder.CopyToAsync(result);
        Require(result.ToArray().SequenceEqual(expected) && source.Position == length, "Deflate range or result mismatch.");
    }

    private static async Task ExpectInvalidAsync(byte[] bytes, string message)
    {
        using var decoder = new DeflateMember(new EntryRange(new MemoryStream(bytes), bytes.Length));
        try
        {
            await decoder.CopyToAsync(Stream.Null);
        }
        catch (InvalidDataException error) when (error.Message.Contains(message, StringComparison.Ordinal))
        {
            return;
        }
        throw new InvalidOperationException("Expected a Deflate rejection.");
    }
}
