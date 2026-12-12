using System.Runtime.Versioning;
using Microsoft.Win32.SafeHandles;
using RadimHub.Backup;

namespace RadimHub.Restore;

// R13-E: the only place where a managed archive may be restored for qualification. The workspace is a directory this
// object has just created exclusively with an owner/SYSTEM-only ACL and whose identity it holds for its lifetime. Every
// root and every target of a qualifying restore must lie inside it, below directories whose final path is exactly
// their path (no junction, symlink or mount point on the way). A caller flag, a name or a substring proves nothing.
// Protected locations (live data, the managed backup profile, ...) may neither contain the workspace nor lie inside it.
[SupportedOSPlatform("windows")]
internal sealed class QualificationWorkspace : IDisposable
{
    private readonly SafeFileHandle _anchor;
    private readonly LocalBackupIdentity _identity;
    private bool _disposed;

    internal string Root { get; }
    internal string Recovery => Path.Combine(Root, "recovery");
    internal string Staging => Path.Combine(Root, "staging");
    internal string Targets => Path.Combine(Root, "targets");

    private QualificationWorkspace(string root, SafeFileHandle anchor, LocalBackupIdentity identity)
    {
        Root = root;
        _anchor = anchor;
        _identity = identity;
    }

    internal static QualificationWorkspace Create(string parent, IEnumerable<string> forbidden)
    {
        string root = Path.Combine(Normalize(parent), "rh-qualification-" + Guid.NewGuid().ToString("N"));
        if (forbidden.Any(other => Overlaps(root, Normalize(other))))
            throw new InvalidDataException("A qualification workspace must not overlap a protected location.");
        using (LocalBackupFile.HoldDirectory(Normalize(parent))) { }
        // A fresh random name that must not exist yet; creation applies the owner/SYSTEM-only ACL, which is then verified.
        if (RestoreGate.Exists(root)) throw new IOException("Qualification workspace already exists.");
        RestoreGate.EnsurePrivateRoot(root);
        var anchor = LocalBackupFile.HoldDirectory(root);
        try
        {
            var workspace = new QualificationWorkspace(root, anchor, LocalBackupFile.Identify(anchor, root, directory: true));
            foreach (string child in new[] { workspace.Recovery, workspace.Staging, workspace.Targets })
            {
                if (RestoreGate.Exists(child)) throw new IOException("Qualification workspace is not new.");
                RestoreGate.EnsurePrivateRoot(child);
            }
            return workspace;
        }
        catch
        {
            anchor.Dispose();
            throw;
        }
    }

    // A recovery or staging root must be exactly that workspace child; a target must lie strictly inside Targets.
    internal void RequireRoot(string path, string child)
    {
        Check();
        if (!Same(Normalize(path), child)) throw new InvalidDataException("Qualification root lies outside its workspace.");
        using (LocalBackupFile.HoldDirectory(child)) { }
    }

    internal void RequireTarget(string path)
    {
        Check();
        if (!Path.IsPathFullyQualified(path) || !Inside(Normalize(path), Targets))
            throw new InvalidDataException("Qualification target lies outside its isolated workspace.");
        string? existing = Path.GetDirectoryName(Normalize(path));
        while (existing != null && !Directory.Exists(existing)) existing = Path.GetDirectoryName(existing);
        if (existing == null || !(Same(existing, Targets) || Inside(existing, Targets)))
            throw new InvalidDataException("Qualification target lies outside its isolated workspace.");
        using (LocalBackupFile.HoldDirectory(existing)) { }
        try
        {
            if ((File.GetAttributes(path) & (FileAttributes.ReparsePoint | FileAttributes.Offline)) != 0)
                throw new InvalidDataException("Qualification target is redirected.");
        }
        catch (FileNotFoundException) { }
        catch (DirectoryNotFoundException) { }
    }

    private void Check()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (LocalBackupFile.Identify(_anchor, Root, directory: true) != _identity)
            throw new InvalidDataException("Qualification workspace identity changed.");
    }

    internal static bool Overlaps(string a, string b) => Same(a, b) || Inside(a, b) || Inside(b, a);
    private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
    private static bool Inside(string path, string root) =>
        path.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    private static string Normalize(string path) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));

    // Bottom-up; a reparse point (junction, symlink, mount point) is removed as the link itself, never entered.
    private static void Empty(DirectoryInfo directory)
    {
        foreach (var entry in directory.EnumerateFileSystemInfos())
        {
            if (entry is DirectoryInfo child && (entry.Attributes & FileAttributes.ReparsePoint) == 0)
            {
                Empty(child);
                child.Delete();
            }
            else if (entry is DirectoryInfo link) Directory.Delete(link.FullName);
            else
            {
                entry.Attributes &= ~FileAttributes.ReadOnly;
                entry.Delete();
            }
        }
    }

    // Removes only the workspace this object created, after checking it is still that directory. Links are removed
    // as links, never followed.
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        bool emptied = false;
        try
        {
            if (LocalBackupFile.Identify(_anchor, Root, directory: true) == _identity)
            {
                Empty(new DirectoryInfo(Root));
                emptied = true;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        finally { _anchor.Dispose(); }
        if (!emptied) return;
        try
        {
            using var handle = LocalBackupFile.OpenForRename(Root, true);
            LocalBackupFile.DeleteOwned(handle, Root, _identity, directory: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
