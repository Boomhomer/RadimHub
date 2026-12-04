using System.Text.Json;
using System.Text.Json.Serialization;

namespace RadimHub.XmlFeeds;

public enum SourceKind { File, Folder, Http }
public enum ArchiveKind { None, Zip, Gzip }
public enum Authentication { None, Basic, Bearer }

public sealed record Source(Guid Id, SourceKind Kind, string Location, ArchiveKind Archive = ArchiveKind.None,
    string? Entry = null, string Pattern = "*.xml", bool OldestFirst = false, bool TrustNetwork = false,
    bool PublicHttp = false, string[]? RedirectOrigins = null, Authentication Auth = Authentication.None,
    bool PrivateQuery = false, Guid? SecretId = null, bool ApprovalRequired = false, string[]? TrustedAddresses = null);
public sealed record Feed(Guid Id, string Name, Source[] Sources, Guid[] Groups, string? Description = null,
    bool Enabled = true, bool Fallback = true, int? UpdateIntervalMinutes = null);
public sealed record FeedGroup(Guid Id, string Name);
public sealed record Configuration(int Version, FeedGroup[] Groups, Feed[] Feeds,MappingBackup? Mapping=null,[property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] PolicyEntry[]? Policies=null);
public sealed record Acquisition(Guid SourceId, string Hash, long Bytes, long Nodes, int Paths,
    DateTimeOffset At, DateTimeOffset? SourceModified, string? FallbackReason, bool NotModified, Guid? AcquisitionId=null);
public sealed record FeedState(Feed Definition, long Revision, Acquisition? LastSuccess, string? LastResult,
    DateTimeOffset? LastAttempt);
public sealed record AcquisitionProgress(string Stage, long Bytes, string? ProvisionalRoot = null);
public sealed record SourceSecret(string? User = null, string? Password = null, string? Token = null, string? Query = null, string? Path = null);
public sealed record AcquisitionLimits
{
    public long InputBytes { get; init; } = 2L << 30;
    public long XmlBytes { get; init; } = 2L << 30;
    public int Entries { get; init; } = 256;
    public int Ratio { get; init; } = 200;
    public TimeSpan Total { get; init; } = TimeSpan.FromMinutes(15);
    public TimeSpan Connect { get; init; } = TimeSpan.FromSeconds(15);
    public TimeSpan Idle { get; init; } = TimeSpan.FromSeconds(30);
    public TimeSpan WorkerTime { get; init; } = TimeSpan.FromMinutes(5);
    public int WorkerMiB { get; init; } = 256;
    internal void Validate()
    {
        if (InputBytes < 1 || XmlBytes is < 1 or > (2L << 30) || Entries < 1 || Ratio < 1 ||
            WorkerMiB is < 64 or > 2048 || new[] { Total, Connect, Idle, WorkerTime }.Any(t => t <= TimeSpan.Zero || t > TimeSpan.FromDays(1)))
            throw new ArgumentOutOfRangeException(nameof(AcquisitionLimits));
    }
}

internal static class Policy
{
    internal static readonly JsonSerializerOptions Json = new() { UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };
    internal static void Check([System.Diagnostics.CodeAnalysis.DoesNotReturnIf(false)] bool ok)
    { if (!ok) throw new InvalidDataException("InvalidConfiguration"); }
    internal static void Validate(Feed f, bool offline = false)
    {
        Check(f.Id != Guid.Empty && !string.IsNullOrWhiteSpace(f.Name) && f.Name.Length <= 256 &&
            f.Description?.Length is not > 4096 && f.Sources is { Length: > 0 and <= 64 } &&
            f.Groups is { Length: <= 1024 } && f.UpdateIntervalMinutes is not <= 0);
        Check(f.Sources.Select(s => s.Id).Distinct().Count() == f.Sources.Length &&
            f.Groups.Distinct().Count() == f.Groups.Length);
        foreach (var s in f.Sources)
        {
            Check(s.Id != Guid.Empty && Enum.IsDefined(s.Kind) && Enum.IsDefined(s.Archive) && Enum.IsDefined(s.Auth) &&
                s.Location is not null && s.Location.Length <= 8192 && s.Entry?.Length is not > 1024 &&
                s.Pattern.Length is > 0 and <= 255 && s.Pattern.IndexOfAny(['/', '\\', ':']) < 0 && s.Pattern != "..");
            // A redacted restore source has no address yet. It cannot be made usable by approving an empty address.
            if (s.Location.Length == 0)
            {
                Check(s.ApprovalRequired && !s.TrustNetwork && !s.PublicHttp && s.SecretId is null &&
                    s.TrustedAddresses is null && s.RedirectOrigins is null &&
                    (s.Kind == SourceKind.Http || s.Auth == Authentication.None && !s.PrivateQuery));
                continue;
            }
            Check(!string.IsNullOrWhiteSpace(s.Location));
            if (s.Kind == SourceKind.Http)
            {
                Check(s.TrustedAddresses == null || (s.TrustNetwork && s.TrustedAddresses.Length <= 32 &&
                    s.TrustedAddresses.All(address => System.Net.IPAddress.TryParse(address,out _))));
                var uri = new Uri(s.Location, UriKind.Absolute);
                Check(uri.UserInfo.Length == 0 && uri.Query.Length == 0 && uri.Fragment.Length == 0 &&
                    (uri.Scheme == "https" || (uri.Scheme == "http" && (s.PublicHttp || s.ApprovalRequired) &&
                        !s.PrivateQuery && s.Auth == Authentication.None && s.SecretId == null)));
                Check(s.RedirectOrigins is null || s.RedirectOrigins.Length <= 16);
                foreach (string origin in s.RedirectOrigins ?? [])
                {
                    var target = new Uri(origin, UriKind.Absolute);
                    Check(target.Scheme is "http" or "https" && target.GetLeftPart(UriPartial.Authority) == origin && target.UserInfo.Length == 0);
                }
            }
            else
            {
                Check(Path.IsPathFullyQualified(s.Location) && !s.Location.StartsWith(@"\\?\") &&
                    !s.Location.StartsWith(@"\\.\") && s.Auth == Authentication.None && !s.PrivateQuery && s.SecretId == null);
                var path = offline || s.ApprovalRequired ? Paths.LexicalPath(s.Location) : Path.GetFullPath(s.Location);
                Check(!path.StartsWith(@"\\?\") && !path.StartsWith(@"\\.\") &&
                    !path[(Path.GetPathRoot(path)!.Length)..].Contains(':'));
                if (path.StartsWith(@"\\"))
                {
                    var segments = path[2..].Split('\\');
                    Check(segments.Length >= 2 && !new[] {"pipe","mailslot","IPC$"}.Contains(segments[1],StringComparer.OrdinalIgnoreCase));
                }
                if (!offline && !s.ApprovalRequired && Paths.Network(path)) Check(s.TrustNetwork);
            }
        }
    }
}

internal static class Paths
{
    // GetFullPath on Windows can expand short names. Imports must never probe a drive or UNC share.
    internal static string LexicalPath(string path)
    {
        path = path.Replace('/','\\');
        Policy.Check(Path.IsPathFullyQualified(path));
        string root = Path.GetPathRoot(path)!;
        var parts = new List<string>();
        foreach (var part in path[root.Length..].Split('\\',StringSplitOptions.RemoveEmptyEntries))
        {
            if (part == ".") continue;
            if (part == "..") { if (parts.Count>0) parts.RemoveAt(parts.Count-1); }
            else parts.Add(part);
        }
        return Path.Combine(root,string.Join('\\',parts));
    }
    [System.Runtime.InteropServices.DllImport("mpr.dll", CharSet=System.Runtime.InteropServices.CharSet.Unicode, ExactSpelling=true)]
    private static extern int WNetGetConnectionW(string drive, System.Text.StringBuilder target, ref int length);

    internal static Source PinNetworkLocation(Source source)
    {
        if (source.Kind == SourceKind.Http) return source;
        string path = Path.GetFullPath(source.Location);
        if (path.StartsWith(@"\\") || !Network(path)) return source with { Location = path };
        Policy.Check(source.TrustNetwork && OperatingSystem.IsWindows());
        int size = 32768;
        var target = new System.Text.StringBuilder(size);
        if (WNetGetConnectionW(path[..2],target,ref size) != 0 || !target.ToString().StartsWith(@"\\"))
            throw new IOException("CannotPinNetworkShare");
        return source with { Location = Path.Combine(target.ToString(),path[3..]) };
    }
    internal static bool Network(string path) => path.StartsWith(@"\\") || new DriveInfo(Path.GetPathRoot(Path.GetFullPath(path))!).DriveType == DriveType.Network;
    internal static void CheckLinks(string path)
    {
        for (string? p = Path.GetFullPath(path); p != null; p = Path.GetDirectoryName(p))
        {
            try { if (File.GetAttributes(p).HasFlag(FileAttributes.ReparsePoint)) throw new IOException("RedirectedPath"); }
            catch (FileNotFoundException) { }
            catch (DirectoryNotFoundException) { }
        }
    }
    internal static string DirectoryUnder(string root, string name)
    {
        string path = Path.Combine(root, name);
        CheckLinks(path);
        Directory.CreateDirectory(path);
        return path;
    }
}
