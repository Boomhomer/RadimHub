global using System.Collections.Immutable;
global using System.IO.Compression;
global using System.Text;
global using static RadimHub.ArchiveProcessing.Policy;
namespace RadimHub.ArchiveProcessing;

public enum Problem { Corrupt, Unsupported, Encrypted, EncodingRequired, Conflict, Limit, Io, Cancelled }
public enum Outcome { Completed, Skipped, Rejected, Partial, Cancelled, Failed }
public enum Conflict { Reject, Skip, Number }
public enum Phase { Inspect, Create, Verify, Extract, Publish }
public sealed record Update(Phase Phase, long Bytes, int Entries);
public sealed record Result(Outcome Status, string Target, long InputBytes, long OutputBytes, int Entries,
    TimeSpan Elapsed, Problem? Reason = null, string? Detail = null)
{
    public string? CreatedPath => Status is Outcome.Completed or Outcome.Partial ? Target : null;
}
public sealed class ArchiveError(Problem reason, string message) : IOException(message)
{
    public Problem Reason { get; } = reason;
}
public sealed record Limits(int Entries = 250_000, long Metadata = 256L << 20,
    long Input = 2L << 40, long Entry = 1L << 40, long Total = 2L << 40, long PackedEntry = 2L << 40);
public sealed record Member(int Id, string Name, bool Directory, long Size, long Packed,
    int Method, uint Crc, DateTime? ModifiedUtc, long DataOffset);
public sealed record Verified(long Bytes, int Entries);

internal static class Policy
{
    internal static readonly UTF8Encoding Utf8 = new(false, true);
    internal static void Require(bool ok, string detail, Problem reason = Problem.Corrupt)
    {
        if (!ok) throw new ArchiveError(reason, detail);
    }
    internal static void Budget(bool ok) => Require(ok, "Archive budget exceeded.", Problem.Limit);

    internal static string Segment(string name)
    {
        Require(name.Length is > 0 and <= 255 && !name.EndsWith('.') && !name.EndsWith(' ')
            && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 && !name.Contains('\\')
            && !name.Contains('/'), name, Problem.Conflict);
        var stem = name.Split('.')[0].TrimEnd(' ').ToUpperInvariant();
        Require(stem is not ("CON" or "NUL" or "AUX" or "PRN" or "CONIN$" or "CONOUT$") &&
            !(stem.Length == 4 && stem[..3] is "COM" or "LPT" && "0123456789¹²³".Contains(stem[3])),
            name, Problem.Conflict);
        return name.Normalize();
    }

    internal static string Absolute(string path)
    {
        Require(!string.IsNullOrWhiteSpace(path) && !path.StartsWith(@"\\") && !path.Contains('/' + "/")
            && !path.Replace('\\','/').Split('/').Any(s => s is ".." || s.EndsWith(' ') || s.EndsWith('.')),
            path, Problem.Conflict);
        string full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        Require(full.Length is > 3 and < 32000 && full[1..3] == @":\" && char.IsAsciiLetter(full[0]),
            full, Problem.Unsupported);
        foreach (var part in full[3..].Split('\\')) Segment(part);
        return full;
    }

    internal static bool Within(string path, string root) =>
        path.Equals(root, StringComparison.OrdinalIgnoreCase) ||
        path.StartsWith(root + "\\", StringComparison.OrdinalIgnoreCase);

    internal static Result Failure(Exception error, string target, TimeSpan elapsed)
    {
        var problem = error switch
        {
            ArchiveError e => e.Reason,
            OperationCanceledException => Problem.Cancelled,
            _ => Problem.Io
        };
        return new(problem switch { Problem.Cancelled => Outcome.Cancelled, Problem.Io => Outcome.Failed,
            _ => Outcome.Rejected }, target, 0, 0, 0, elapsed, problem, error.Message);
    }
}

// Implicit parents also reserve their exact spelling.
internal sealed class Names
{
    private sealed class Node(string original, bool directory)
    {
        internal readonly string Original = original;
        internal readonly bool Directory = directory;
        internal bool Explicit;
        internal Dictionary<string,Node>? Children;
    }
    private readonly Node root = new("",true);
    private int nodes;

    internal void Add(string name, bool directory)
    {
        Budget(name.Length <= 4096);
        string[] parts = name.Split('/');
        Budget(parts.Length <= 128);
        Node current = root;
        for (int i = 0; i < parts.Length; i++)
        {
            bool last = i == parts.Length - 1;
            var key = Segment(parts[i]);
            current.Children ??= new(StringComparer.OrdinalIgnoreCase);
            if (!current.Children.TryGetValue(key,out var child))
            {
                Budget(++nodes <= 500000);
                child = new(parts[i],!last || directory);
                current.Children.Add(key,child);
            }
            Require(child.Original == parts[i] && child.Directory == (!last || directory)
                && (!last || !child.Explicit),name,Problem.Conflict);
            if (last) child.Explicit = true;
            current = child;
        }
    }
}
internal struct Checksum
{
    private static readonly uint[] Table = Enumerable.Range(0, 256).Select(n =>
    {
        uint c = (uint)n;
        for (int i = 0; i < 8; i++) c = (c >> 1) ^ ((c & 1) == 0 ? 0 : 0xedb88320u);
        return c;
    }).ToArray();
    internal uint Value { get; private set; }
    internal void Add(ReadOnlySpan<byte> bytes)
    {
        uint c = ~Value;
        foreach (byte b in bytes) c = Table[(byte)(c ^ b)] ^ (c >> 8);
        Value = ~c;
    }
    internal static uint Of(ReadOnlySpan<byte> bytes)
    {
        Checksum c = default;
        c.Add(bytes);
        return c.Value;
    }
}
