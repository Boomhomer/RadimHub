using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32.SafeHandles;

namespace RadimHub.XmlFeeds;

/// <summary>Ad-hoc documents use the feed adapters, with disposable staging and no catalogue registration.</summary>
public sealed partial class ViewerWorkspace(FeedCatalog catalog, WorkerClient worker)
{
    private const long SpaceReserve = 256L << 20;
    private readonly AcquisitionLimits _limits = new() { WorkerTime = TimeSpan.FromMinutes(10) };

    internal static long Headroom(string location) => new DriveInfo(Path.GetPathRoot(location)!).AvailableFreeSpace - SpaceReserve;

    public static bool NeedsApproval(Source source)
    {
        if (source.Kind == SourceKind.Http)
            return source.ApprovalRequired || source.PublicHttp || source.TrustNetwork ||
                source.Auth != Authentication.None || source.PrivateQuery || source.RedirectOrigins is { Length: > 0 };
        string path = Paths.LexicalPath(source.Location);
        return source.ApprovalRequired || source.TrustNetwork || path.StartsWith(@"\", StringComparison.Ordinal) ||
            new DriveInfo(Path.GetPathRoot(path)!).DriveType == DriveType.Network;
    }

    public async Task<ViewerDocument> OpenSourceAsync(Source source, bool approved, SourceSecret? secret = null,
        Action<AcquisitionProgress>? progress = null, WorkerProgress? parsing = null, CancellationToken cancellation = default)
    {
        Policy.Validate(new(Guid.NewGuid(), "XML", [source], []), offline: true);
        bool confirm = NeedsApproval(source);
        if (confirm && !approved) throw new AcquisitionException("ApprovalRequired");
        if (confirm && source.Kind != SourceKind.Http) source = source with { TrustNetwork = true };
        source = Paths.PinNetworkLocation(source with { ApprovalRequired = false });
        Policy.Validate(new(Guid.NewGuid(), "XML", [source], []));
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        timeout.CancelAfter(_limits.Total);
        try
        {
            Stream staged = await Stage(source, secret, progress, timeout.Token).ConfigureAwait(false);
            return await Capture(staged, progress, parsing, timeout.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
        { throw new TimeoutException("AcquisitionTimeout"); }
    }

    public async Task<ViewerDocument> OpenSnapshotAsync(Guid feed, string hash, Action<AcquisitionProgress>? progress = null,
        WorkerProgress? parsing = null, CancellationToken cancellation = default)
    {
        var feedId = feed.ToString();
        bool known = catalog.Use(s => s.One("""
            SELECT 1 FROM Feeds WHERE id=$p0 AND (snapshot=$p1 OR EXISTS(
                SELECT 1 FROM FeedAcquisitions WHERE feed=$p0 AND hash=$p1))
            """, feedId, hash) is not null, false);
        if (!known) throw new KeyNotFoundException("UnknownSnapshot");
        progress?.Invoke(new("Snapshot", 0));
        var source = await new FeedAcquirer(catalog, worker, _limits).OpenSnapshotAsync(hash, cancellation).ConfigureAwait(false);
        return await Capture(source, progress, parsing, cancellation).ConfigureAwait(false);
    }

    private async Task<Stream> Stage(Source source, SourceSecret? secret, Action<AcquisitionProgress>? progress, CancellationToken ct)
    {
        if (source is { Kind: SourceKind.File, Archive: ArchiveKind.None } && !Paths.Network(source.Location))
            return ViewerFiles.OpenLocal(source.Location);

        string directory = Paths.DirectoryUnder(catalog.Root, "viewer");
        var policy = new CopyPolicy(_limits, progress);
        ISourceAdapter adapter = source.Kind == SourceKind.Http
            ? new HttpSource(_limits, policy, new SecretVault(catalog), sessionSecret: secret)
            : new FileSource(_limits, policy);
        FileStream? raw = null, expanded = null;
        try
        {
            await adapter.Copy(source, length =>
            {
                long maximum = Math.Min(_limits.InputBytes, Headroom(directory));
                if (maximum < 1 || length > maximum) throw new AcquisitionException("TransferDiskBudget");
                raw = Temporary(directory);
                return (raw, maximum);
            }, null, ct).ConfigureAwait(false);
            if (raw is null) throw new InvalidDataException("Incomplete");
            raw.Position = 0;
            if (source.Archive == ArchiveKind.None)
            {
                Stream result = raw;
                raw = null;
                return result;
            }
            progress?.Invoke(new("Archive", 0));
            expanded = Temporary(directory);
            await Archives.Expand(source, raw, expanded, _limits, ct, Headroom(directory)).ConfigureAwait(false);
            Stream xml = expanded;
            expanded = null;
            return xml;
        }
        finally
        {
            raw?.Dispose();
            expanded?.Dispose();
        }
    }

    private async Task<ViewerDocument> Capture(Stream source, Action<AcquisitionProgress>? progress,
        WorkerProgress? parsing, CancellationToken cancellation)
    {
        FileStream? events = null, offsets = null;
        ViewerTape? tape = null;
        try
        {
            long length = source.Length;
            if (length < 1 || length > _limits.XmlBytes) throw new InvalidDataException("XmlBytes");
            string directory = Paths.DirectoryUnder(catalog.Root, "viewer");
            long budget = Math.Min(7L << 30, Headroom(directory));
            if (budget < 1 << 20) throw new InvalidDataException("ViewerStorageBudget");
            events = Temporary(directory);
            offsets = Temporary(directory);
            tape = new ViewerTape(events, offsets, budget, directory);
            events = offsets = null;
            byte[] prefix = new byte[(int)Math.Min(length, 48 << 10)];
            await source.ReadExactlyAsync(prefix, cancellation).ConfigureAwait(false);
            source.Position = 0;
            progress?.Invoke(new("Analyze", length));
            var watch = Stopwatch.StartNew();
            var profile = await worker.CaptureViewerAsync(source, tape, _limits, parsing ?? new(), cancellation).ConfigureAwait(false);
            if (profile.Bytes != length || source.Length != length) throw new IOException("SourceChanged");
            var (encoding, text) = DecodePrefix(prefix, length > prefix.Length);
            var document = new ViewerDocument(source, tape, profile, encoding, text, length > prefix.Length, watch.Elapsed);
            tape = null;
            source = Stream.Null;
            return document;
        }
        finally
        {
            tape?.Dispose();
            events?.Dispose();
            offsets?.Dispose();
            source.Dispose();
        }
    }

    private static FileStream Temporary(string directory) => new(Path.Combine(directory, Guid.NewGuid() + ".tmp"),
        FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 65536, FileOptions.DeleteOnClose);

    private static (string Encoding, string Text) DecodePrefix(byte[] bytes, bool limited)
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var signature = bytes.AsSpan();
        Encoding decoder;
        int start = 0;
        if (signature.StartsWith(new byte[] { 0, 0, 0xFE, 0xFF })) { decoder = new UTF32Encoding(true, false); start = 4; }
        else if (signature.StartsWith(new byte[] { 0xFF, 0xFE, 0, 0 })) { decoder = Encoding.UTF32; start = 4; }
        else if (signature.StartsWith(Encoding.UTF8.Preamble)) { decoder = Encoding.UTF8; start = 3; }
        else if (signature.StartsWith(Encoding.BigEndianUnicode.Preamble)) { decoder = Encoding.BigEndianUnicode; start = 2; }
        else if (signature.StartsWith(Encoding.Unicode.Preamble)) { decoder = Encoding.Unicode; start = 2; }
        else if (signature.StartsWith(new byte[] { 0, 0, 0, 60 })) decoder = new UTF32Encoding(true, false);
        else if (signature.StartsWith(new byte[] { 60, 0, 0, 0 })) decoder = Encoding.UTF32;
        else if (signature.StartsWith(new byte[] { 0, 60 })) decoder = Encoding.BigEndianUnicode;
        else if (signature.StartsWith(new byte[] { 60, 0 })) decoder = Encoding.Unicode;
        else
        {
            string head = Encoding.ASCII.GetString(signature[..Math.Min(signature.Length, 4096)]);
            var match = Regex.Match(head, """\A<\?xml\s+[^?>]*?\bencoding\s*=\s*["']([a-zA-Z0-9._-]{1,40})["']""",
                RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));
            decoder = match.Success ? Encoding.GetEncoding(match.Groups[1].Value) : Encoding.UTF8;
        }
        char[] chars = new char[decoder.GetMaxCharCount(bytes.Length - start)];
        int length = decoder.GetDecoder().GetChars(signature[start..], chars, flush: !limited);
        return (decoder.WebName + (start == 0 ? "" : " · BOM"), new string(chars, 0, length));
    }
}

internal static class ViewerFiles
{
    // Local-only explicit opens may use resident Cloud Files placeholders. All other reparse tags
    // stay forbidden. The source adapter rules for network transfers and archives are unchanged.
    internal static FileStream OpenLocal(string path)
    {
        if (!Path.IsPathFullyQualified(path) || new DriveInfo(Path.GetPathRoot(path)!).DriveType != DriveType.Fixed)
            throw new IOException("LocalFixedVolumeRequired");
        bool cloud = false;
        for (string? current = path; current is not null; current = Path.GetDirectoryName(current))
        {
            FileAttributes attributes = File.GetAttributes(current);
            if (!attributes.HasFlag(FileAttributes.ReparsePoint)) continue;
            using var metadata = Open(current, 0, FileShare.ReadWrite | FileShare.Delete, 0x02200000);
            if (!GetFileInformationByHandleEx(metadata, 9, out TagInfo info, 8) ||
                (info.Tag & 0xFFFF0FFF) != 0x9000001A || (info.Attributes & 0x441000) != 0 ||
                (current == path && (info.Attributes & 0x80000) == 0))
                throw new IOException("RedirectedPath");
            cloud = true;
        }
        if (!cloud) return new(path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, true);
        return new(Open(path, 0x80000000, FileShare.Read, 0x00100000), FileAccess.Read, 65536);
    }

    private static SafeFileHandle Open(string path, uint access, FileShare share, uint flags)
    {
        var handle = CreateFileW(path, access, share, 0, FileMode.Open, flags, 0);
        if (!handle.IsInvalid) return handle;
        handle.Dispose();
        throw new IOException("SourceMissing");
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct TagInfo { public uint Attributes, Tag; }
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern SafeFileHandle CreateFileW(string path, uint access, FileShare share, nint security,
        FileMode mode, uint flags, nint template);
    [DllImport("kernel32.dll")]
    private static extern bool GetFileInformationByHandleEx(SafeFileHandle file, int kind, out TagInfo info, uint size);
}

public sealed partial class FeedCatalog
{
    public IReadOnlyList<FeedAcquisitionEntry> ViewerSnapshots(Guid feed, int offset, int limit)
    {
        if (offset < 0 || limit is < 1 or > 256) throw new ArgumentOutOfRangeException(nameof(limit));
        return Use(s =>
        {
            using var query = s.Command("""
                SELECT a.id,a.hash,a.acquired,n.bytes
                FROM FeedAcquisitions a JOIN Snapshots n ON n.hash=a.hash
                JOIN SnapshotFiles b ON b.hash=a.hash AND b.state='Available'
                WHERE a.feed=$p0 ORDER BY a.sequence DESC LIMIT $p1 OFFSET $p2
                """, feed.ToString(), limit, offset);
            using var rows = query.ExecuteReader();
            var result = new List<FeedAcquisitionEntry>();
            while (rows.Read()) result.Add(new(rows.GetGuid(0), rows.GetString(1), rows.GetDateTimeOffset(2),
                rows.GetInt64(3), "Available"));
            return result;
        }, false);
    }
}
