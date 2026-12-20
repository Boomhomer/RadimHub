using System.Diagnostics;
namespace RadimHub.ArchiveProcessing;

internal static class Targets
{
    internal static string Choose(string full, Conflict conflict, HashSet<string> reserved, out bool skip)
    {
        string parent = Path.GetDirectoryName(full)!;
        string stem = Path.GetFileNameWithoutExtension(full), ext = Path.GetExtension(full);
        var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in Directory.EnumerateFileSystemEntries(parent))
            taken.Add(p.Normalize());
        for (int i = 1; i < 100000; i++)
        {
            string target = i == 1 ? full : Absolute(Path.Combine(parent, $"{stem} ({i}){ext}"));
            string key = target.Normalize();
            skip = false;
            if (!taken.Contains(key) && reserved.Add(key)) return target;
            if (conflict == Conflict.Skip) { skip = true; return target; }
            Require(conflict == Conflict.Number, target, Problem.Conflict);
        }
        throw new ArchiveError(Problem.Limit, "Numbering exhausted.");
    }

    internal static void CheckNew(string path) => Choose(path,Conflict.Reject,new(StringComparer.OrdinalIgnoreCase),out _);
}

public sealed class Creation : IArchiveJob
{
    private sealed record Source(string Path, string Name, bool Directory, long Length, DateTime Time, Native.Identity Id);
    private readonly ImmutableArray<Source> files;
    private readonly Native.Identity parent;
    private readonly Limits limits;
    public string Target { get; }
    public bool Skip { get; }
    public CompressionLevel Level { get; }
    public ImmutableArray<string> SkippedLinks { get; }
    public int Count => files.Length;
    public long Bytes { get; }
    public IEnumerable<string> Names => files.Select(f => f.Name);

    private Creation(string target, bool skip, Native.Identity id, CompressionLevel level,
        Limits limits, ImmutableArray<Source> files, ImmutableArray<string> links)
    {
        Target = target;
        Skip = skip;
        parent = id;
        Level = level;
        this.limits = limits;
        this.files = files;
        SkippedLinks = links;
        Bytes = files.Sum(f => f.Length);
    }

    // For separate archives output is an existing directory, otherwise a .zip file.
    public static ImmutableArray<Creation> Plan(IEnumerable<string> inputs, string output,
        bool keepRoot = true, bool separate = false, CompressionLevel level = CompressionLevel.Optimal,
        Conflict conflict = Conflict.Reject, bool skipLinks = false, Limits? limits = null,
        CancellationToken token = default)
    {
        limits ??= new();
        token.ThrowIfCancellationRequested();
        Require(ZipSession.Levels.Contains(level), "Compression level.", Problem.Unsupported);
        string[] roots = inputs.Select(Absolute).ToArray();
        Require(roots.Length > 0, "Empty input.", Problem.Conflict);
        foreach (var root in roots)
            Require(roots.Count(p => Within(root.Normalize(),p.Normalize())) == 1,root,Problem.Conflict);
        var reserved = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = ImmutableArray.CreateBuilder<Creation>();
        foreach (string[] group in separate ? roots.Select(r => new[] { r }) : new[] { roots })
        {
            string path = Absolute(separate ? Path.Combine(output, Path.GetFileName(group[0]) + ".zip") : output);
            Require(path.EndsWith(".zip",StringComparison.OrdinalIgnoreCase), path, Problem.Unsupported);
            using var held = Native.HoldParent(path);
            Native.RequireInsensitive(held.Leaf);
            Require(!roots.Any(r => Within(path.Normalize(),r.Normalize())), path, Problem.Conflict);
            string target = Targets.Choose(path,conflict,reserved,out bool skip);
            Require(!roots.Any(r => Within(target.Normalize(),r.Normalize())),target,Problem.Conflict);
            var links = ImmutableArray.CreateBuilder<string>();
            var sources = ImmutableArray.CreateBuilder<Source>();
            var names = new Names();
            long total = 0, metadata = 22;
            void Visit(string item, string relative, int depth)
            {
                token.ThrowIfCancellationRequested();
                Budget(depth <= 128);
                using var chain = Native.HoldParent(item, requireNtfs: false);
                var attr = File.GetAttributes(item);
                if (attr.HasFlag(FileAttributes.ReparsePoint)) { links.Add(item); return; }
                bool dir = attr.HasFlag(FileAttributes.Directory);
                string name = dir ? relative : relative.Length == 0 ? Path.GetFileName(item) : relative;
                using var h = Native.Open(item,dir ? 0x81u : 0x80000000u,dir);
                var id = Native.Identify(h,item,dir);
                if (name.Length > 0)
                {
                    names.Add(name,dir);
                    long length = dir ? 0 : RandomAccess.GetLength(h);
                    metadata += 76 + 2L * Utf8.GetByteCount(name + (dir ? "/" : ""));
                    Budget(sources.Count < limits.Entries && metadata <= limits.Metadata && length <= limits.Entry &&
                        length <= limits.Total-total && length <= limits.Input-total);
                    total += length;
                    sources.Add(new(item,name,dir,length,File.GetLastWriteTimeUtc(h),id));
                }
                if (!dir) return;
                foreach (string child in Directory.EnumerateFileSystemEntries(item))
                    Visit(child, (name.Length == 0 ? "" : name + "/") + Path.GetFileName(child),depth+1);
            }
            foreach (var root in group) Visit(root,keepRoot ? Path.GetFileName(root) : "",0);
            Require(skipLinks || links.Count == 0, string.Join(Environment.NewLine,links),Problem.Unsupported);
            result.Add(new(target,skip,held.Id,level,limits,sources.ToImmutable(),links.ToImmutable()));
        }
        return result.ToImmutable();
    }

    public Result Run(Action<Update>? progress = null, CancellationToken token = default)
    {
        var clock = Stopwatch.StartNew();
        try
        {
            token.ThrowIfCancellationRequested();
            if (Skip) return new(Outcome.Skipped,Target,0,0,0,clock.Elapsed,Problem.Conflict);
            using var hold = Native.HoldParent(Target);
            Native.RequireInsensitive(hold.Leaf);
            Require(hold.Id == parent,Target,Problem.Conflict);
            Targets.CheckNew(Target);
            string temp = Path.Combine(Path.GetDirectoryName(Target)!, $".singularity-{Guid.NewGuid():N}.tmp");
            using var h = Native.CreateChild(hold.Leaf,temp,false,true);
            using var file = new FileStream(h,FileAccess.ReadWrite,65536);
            bool published = false;
            try
            {
                Write(file,progress,token);
                file.Flush(true);
                var session = new ZipSession(file,limits,null,token,temp);
                Require(session.Entries.Select(e => e.Name).SequenceEqual(Names), "Written names.");
                session.Verify(progress,token);
                long size = file.Length;
                progress?.Invoke(new(Phase.Publish,Bytes,Count));
                Targets.CheckNew(Target);
                Native.Identify(h,temp,false,true);
                token.ThrowIfCancellationRequested();
                Native.Rename(h,hold.Leaf,Target);
                published = true;
                return new(Outcome.Completed,Target,Bytes,size,Count,clock.Elapsed);
            }
            finally { if (!published) Native.Delete(h); }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or OperationCanceledException
            or InvalidDataException or ArgumentException) { return Failure(ex,Target,clock.Elapsed); }
    }

    private void Write(FileStream file, Action<Update>? progress, CancellationToken token)
    {
        using var zip = new ZipArchive(file,ZipArchiveMode.Create,true,Encoding.UTF8);
        byte[] buffer = new byte[65536];
        long total = 0;
        int done = 0;
        foreach (var source in files)
        {
            token.ThrowIfCancellationRequested();
            using var held = Native.HoldParent(source.Path);
            using var handle = Native.Open(source.Path,source.Directory ? 0x81u : 0x80000000u,source.Directory);
            void Stable() => Require(Native.Identify(handle,source.Path,source.Directory) == source.Id &&
                File.GetLastWriteTimeUtc(handle) == source.Time &&
                (source.Directory || RandomAccess.GetLength(handle) == source.Length),source.Path,Problem.Conflict);
            Stable();
            var entry = zip.CreateEntry(source.Name + (source.Directory ? "/" : ""),
                source.Length == 0 ? CompressionLevel.NoCompression : Level);
            DateTime local = source.Time.ToLocalTime();
            if (local.Year is >= 1980 and <= 2107) entry.LastWriteTime = new DateTimeOffset(local);
            if (source.Directory) entry.ExternalAttributes = 16;
            else
            {
                using var dest = entry.Open();
                long offset = 0;
                while (offset < source.Length)
                {
                    token.ThrowIfCancellationRequested();
                    int n = RandomAccess.Read(handle,buffer.AsSpan(0,(int)Math.Min(buffer.Length,source.Length-offset)),offset);
                    Require(n > 0,source.Path,Problem.Conflict);
                    Budget(n <= limits.Input-total && n <= limits.Total-total && n <= limits.Entry-offset);
                    dest.Write(buffer,0,n);
                    offset += n;
                    total += n;
                    progress?.Invoke(new(Phase.Create,total,done));
                }
            }
            Stable();
            done++;
            progress?.Invoke(new(Phase.Create,total,done));
        }
    }
}
