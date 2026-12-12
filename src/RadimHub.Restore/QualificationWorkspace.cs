using System.Runtime.Versioning;
using Microsoft.Win32.SafeHandles;
using RadimHub.Backup;

namespace RadimHub.Restore;

// Synthetic composition only. No live workspace factory exists. The managed directory is a direct
// child of the synthetic data root. A qualification workspace is always a new sibling of that root.
[SupportedOSPlatform("windows")]
internal sealed class QualificationWorkspace : IDisposable
{
    private readonly Dictionary<string, (SafeFileHandle Handle, LocalBackupIdentity Id)> _anchors =
        new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, LocalBackupIdentity> _owned = new(StringComparer.OrdinalIgnoreCase);
    private readonly AutomaticBackups _owner;
    private readonly Guid _profile;
    private bool _disposed;
    internal bool Residue { get; private set; }
    internal string Root { get; }
    internal string Recovery => Path.Combine(Root, "recovery");
    internal string Staging => Path.Combine(Root, "staging");
    internal string Targets => Path.Combine(Root, "targets");

    private QualificationWorkspace(string root, AutomaticBackups owner, Guid profile)
    {
        Root = root;
        _owner = owner;
        _profile = profile;
    }

    internal static QualificationWorkspace CreateSynthetic(AutomaticBackups owner, Guid profile, RestoreGate gate,
        string parent, params string[] additional)
    {
        string managed = Canonical(owner.ManagedDirectory);
        string data = Path.GetDirectoryName(managed) ?? throw new InvalidDataException();
        parent = Canonical(parent);
        if (!Same(parent, Path.GetDirectoryName(data)) || !Same(Path.GetFileName(managed), "managed"))
            throw new InvalidDataException("Unknown synthetic profile layout.");
        string root = Path.Combine(parent, "rh-qualification-" + Guid.NewGuid().ToString("N"));
        var workspace = new QualificationWorkspace(root, owner, profile);
        try
        {
            workspace.Anchor(parent);
            foreach (string path in new[] { data, managed, gate.Root }.Concat(additional))
            {
                string location = Canonical(path);
                if (Overlaps(root, location)) throw new InvalidDataException("Protected location.");
                workspace.Anchor(location);
            }
            if (owner.InspectManaged(profile).Root != workspace._anchors[managed].Id)
                throw new InvalidDataException("Managed directory changed.");
            foreach (string path in new[] { root, workspace.Recovery, workspace.Staging, workspace.Targets })
            {
                RestoreGate.EnsurePrivateRoot(path, exclusive: true);
                workspace.Anchor(path);
                workspace._owned.Add(path, workspace._anchors[path].Id);
            }
            return workspace;
        }
        catch
        {
            workspace.Dispose();
            throw;
        }
    }

    private static string Canonical(string path)
    {
        if (!Path.IsPathFullyQualified(path) || path.StartsWith(@"\\", StringComparison.Ordinal) ||
            path.AsSpan(2).Contains(':') || !Same(path, Path.GetFullPath(path)) ||
            path.Split('\\').Any(part => part.EndsWith(' ') || part.EndsWith('.')))
            throw new InvalidDataException("Expected a canonical local path.");
        var drive = new DriveInfo(Path.GetPathRoot(path)!);
        if (drive.DriveType != DriveType.Fixed || drive.DriveFormat != "NTFS")
            throw new InvalidDataException("Local NTFS required.");
        return path;
    }

    private void Anchor(string path)
    {
        if (_anchors.ContainsKey(path)) return;
        CheckAttributes(path);
        var handle = LocalBackupFile.HoldQualificationDirectory(path);
        try
        {
            var id = LocalBackupFile.Identify(handle, path, directory: true);
            if (_anchors.Values.Any(a => a.Id == id)) throw new InvalidDataException("Aliased root.");
            _anchors.Add(path, (handle, id));
        }
        catch { handle.Dispose(); throw; }
    }

    internal void RequireSource(V2SourceSeal seal)
    {
        Check();
        var state = _owner.InspectManaged(_profile);
        if (state.Root != _anchors[_owner.ManagedDirectory].Id ||
            !state.Backups.Any(b => b.Complete && b.Id == seal.BackupId && b.Identity == seal.Identity &&
                b.Size == seal.Length && b.Sha256 == seal.Sha256))
            throw new InvalidDataException("Source is not a complete archive of this profile.");
    }

    internal void RequireRoot(string path, string child)
    {
        Check();
        if ((!Same(child, Recovery) && !Same(child, Staging)) || !Same(Canonical(path), child))
            throw new InvalidDataException("Unexpected qualification root.");
    }

    private static void CheckAttributes(string path)
    {
        if ((File.GetAttributes(path) & (FileAttributes.ReparsePoint | FileAttributes.Offline)) != 0)
            throw new InvalidDataException("Redirected or offline object.");
    }

    internal void RequireTarget(string path)
    {
        Check();
        if (!Inside(Canonical(path), Targets)) throw new InvalidDataException("Target outside workspace.");
        // Refuse missing intermediate directories. Never resolve a child through a redirect.
        var parent = Path.GetDirectoryName(path)!;
        Anchor(parent);
        try { CheckAttributes(path); }
        catch (FileNotFoundException) { return; }
        using var stable = BackupContentReader.OpenStableFile(path);
        if (!_owned.TryGetValue(path, out var expected) ||
            LocalBackupFile.Identify(stable.SafeFileHandle, path) != expected)
            throw new InvalidDataException("Unowned qualification target.");
    }

    internal void SeedTarget(string path, ReadOnlySpan<byte> content)
    {
        RequireTarget(path);
        using var file = LocalBackupFile.CreateOwned(path);
        _owned.Add(path, LocalBackupFile.Identify(file.SafeFileHandle, path));
        file.Write(content);
        file.Flush(true);
    }

    private void Check()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        foreach (var (path, anchor) in _anchors)
        {
            CheckAttributes(path);
            if (LocalBackupFile.Identify(anchor.Handle, path, directory: true) != anchor.Id)
                throw new InvalidDataException("Workspace identity changed.");
        }
    }

    private static bool Overlaps(string a, string b) => Same(a, b) || Inside(a, b) || Inside(b, a);
    private static bool Same(string a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
    private static bool Inside(string path, string root) =>
        path.StartsWith(Path.TrimEndingDirectorySeparator(root) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    // Delete only objects created here. Transaction outputs and unknown children stay for inspection.
    // The parent remains anchored. Reopen the object for deletion and compare identity on that same handle.
    public void Dispose()
    {
        if (_disposed) return;
        try
        {
            try { Check(); }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                Residue = true;
                return;
            }
            foreach (var (path, id) in _owned.Reverse())
            {
                bool directory = _anchors.TryGetValue(path, out var anchor);
                if (directory) anchor.Handle.Dispose();
                try
                {
                    CheckAttributes(path);
                    using var handle = LocalBackupFile.OpenForRename(path, directory);
                    LocalBackupFile.DeleteOwned(handle, path, id, directory);
                }
                catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
                {
                    Residue = true;
                }
            }
        }
        finally
        {
            _disposed = true;
            foreach (var anchor in _anchors.Values) anchor.Handle.Dispose();
        }
    }
}
