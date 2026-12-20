using Microsoft.Win32.SafeHandles;
namespace RadimHub.ArchiveProcessing;

// Keep outside the staging tree. Only replay receipts from a trusted operation log.
public sealed record StageReceipt(Guid Operation, string Root, string Relative, bool Directory,
    uint Volume, ulong Index);

internal sealed class Stage(string target, SafeFileHandle parent, Action<StageReceipt>? record)
{
    private sealed record Node(string Path, SafeFileHandle Handle, StageReceipt Receipt)
    {
        internal DateTime? Time;
    }

    private readonly Guid operation = Guid.NewGuid();
    private readonly Dictionary<string,Node> nodes = new(StringComparer.Ordinal);
    private readonly List<Node> order = [];
    internal Guid Operation => operation;
    internal bool Published { get; private set; }
    internal ImmutableArray<StageReceipt> SnapshotReceipts() => [.. order.Select(n => n.Receipt)];
    internal string Root => Path.Combine(Path.GetDirectoryName(target)!, $".singularity-{operation:N}.stage");
    internal void Start() => Add("",true);

    private Node Add(string relative, bool directory)
    {
        string path = relative.Length == 0 ? Root : Path.Combine(Root,relative);
        var owner = relative.Length == 0 ? parent : nodes[Path.GetDirectoryName(relative) ?? ""].Handle;
        var h = Native.CreateChild(owner,path,directory,relative.Length == 0);
        try
        {
            var id = Native.Identify(h,path,directory,!directory);
            var receipt = new StageReceipt(operation,Root,relative,directory,id.Volume,id.Index);
            var node = new Node(path,h,receipt);
            nodes.Add(relative,node);
            order.Add(node);
            if (directory) Native.RequireInsensitive(h);
            record?.Invoke(receipt);
            return node;
        }
        catch
        {
            if (!nodes.ContainsKey(relative))
            {
                try { Native.Delete(h); }
                finally { h.Dispose(); }
            }
            throw;
        }
    }

    internal Stream Open(Member member)
    {
        string key = member.Name.Replace('/','\\');
        int p = 0;
        while ((p = key.IndexOf('\\',p)) >= 0)
        {
            string prefix = key[..p++];
            if (!nodes.ContainsKey(prefix)) Add(prefix,true);
        }
        var node = nodes.TryGetValue(key,out var existing) ? existing : Add(key,member.Directory);
        Require(node.Receipt.Directory == member.Directory,key,Problem.Conflict);
        node.Time = member.ModifiedUtc;
        if (member.Directory) return Stream.Null;
        // The owning handle stays locked until verification and publication.
        return new FileStream(new SafeFileHandle(node.Handle.DangerousGetHandle(),false),FileAccess.Write,65536);
    }

    private static void Match(SafeFileHandle h, string path, StageReceipt receipt)
    {
        var actual = Native.Identify(h,path,receipt.Directory,!receipt.Directory);
        Require(actual == new Native.Identity(receipt.Volume,receipt.Index),path,Problem.Conflict);
    }

    internal void Publish(CancellationToken token, Action ready, Action? beforeRename = null, Action? afterRename = null)
    {
        // Deny new writes, additions and deletes while NTFS requires us to close
        // all descendants. Existing creation handles retain their granted rights.
        foreach (var node in order)
        {
            token.ThrowIfCancellationRequested();
            Native.Protect(node.Handle,true);
        }
        ready();
        foreach (var node in order)
        {
            token.ThrowIfCancellationRequested();
            Match(node.Handle,node.Path,node.Receipt);
            if (node.Receipt.Directory)
            {
                foreach (var child in Directory.EnumerateFileSystemEntries(node.Path))
                {
                    token.ThrowIfCancellationRequested();
                    Require(nodes.ContainsKey(Path.GetRelativePath(Root,child)),child,Problem.Conflict);
                }
            }
        }
        Targets.CheckNew(target);
        token.ThrowIfCancellationRequested();
        beforeRename?.Invoke();
        // NTFS will not rename a directory with open children. No callbacks or
        // pathname writes between closing them and renaming the still-pinned root.
        for (int i = order.Count-1; i > 0; i--)
        {
            var n = order[i];
            if (n.Time is DateTime time) File.SetLastWriteTimeUtc(n.Handle,time);
            n.Handle.Dispose();
        }
        token.ThrowIfCancellationRequested();
        Native.Rename(order[0].Handle,parent,target);
        Published = true;
        afterRename?.Invoke();
        // Restore only the private owner ACL, never permissions from the ZIP.
        // Parents remain sealed while descendants are reopened and matched.
        for (int i = order.Count-1; i > 0; i--)
        {
            var n = order[i];
            string final = Path.Combine(target,n.Receipt.Relative);
            using var h = Native.Open(final,0x40081,n.Receipt.Directory);
            Match(h,final,n.Receipt);
            Native.Protect(h,false);
        }
        Native.Protect(order[0].Handle,false);
    }

    internal void Finish()
    {
        List<string> errors = [];
        for (int i = order.Count-1; i >= 0; i--)
        {
            var n = order[i];
            try
            {
                if (Published) continue;
                if (n.Handle.IsClosed) Remove(n.Receipt);
                else
                {
                    Match(n.Handle,n.Path,n.Receipt);
                    Native.Protect(n.Handle,false);
                    Native.Delete(n.Handle);
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { errors.Add(e.Message); }
            finally { n.Handle.Dispose(); }
        }
        if (errors.Count != 0) throw new IOException($"Cleanup {Root}: {string.Join(", ",errors)}");
    }

    private static void Remove(StageReceipt receipt)
    {
        string path = receipt.Relative == "" ? receipt.Root : Path.Combine(receipt.Root,receipt.Relative);
        using (var acl = Native.Open(path,0x40081,receipt.Directory))
        {
            Match(acl,path,receipt);
            Native.Protect(acl,false);
        }
        using var h = Native.Open(path,0x80010000,receipt.Directory);
        Match(h,path,receipt);
        Native.Delete(h);
    }

    // Explicit recovery only. No recursive deletion, no trusting names as proof of ownership.
    internal static void Recover(IEnumerable<StageReceipt> receipts)
    {
        var entries = receipts.ToArray();
        Require(entries.Length > 0, "Missing receipt.", Problem.Conflict);
        var first = entries[0];
        Require(first.Relative == "" && first.Directory && Absolute(first.Root) == first.Root &&
            Path.GetFileName(first.Root) == $".singularity-{first.Operation:N}.stage",first.Root,Problem.Conflict);
        using var parent = Native.HoldParent(first.Root);
        var held = new Dictionary<string,SafeFileHandle>(StringComparer.Ordinal);
        try
        {
            foreach (var r in entries)
            {
                Require(r.Root == first.Root && r.Operation == first.Operation && !held.ContainsKey(r.Relative),
                    r.Root,Problem.Conflict);
                if (r.Relative != "")
                {
                    foreach (var part in r.Relative.Split('\\')) Segment(part);
                    Require(held.ContainsKey(Path.GetDirectoryName(r.Relative) ?? ""),r.Relative,Problem.Conflict);
                }
                string path = r.Relative == "" ? first.Root : Path.Combine(first.Root,r.Relative);
                var h = Native.Open(path,0x40081,r.Directory);
                held.Add(r.Relative,h);
                Match(h,path,r);
            }
            foreach (var entry in entries.Reverse())
            {
                held[entry.Relative].Dispose();
                Remove(entry);
            }
        }
        finally { foreach (var h in held.Values) h.Dispose(); }
    }
}
