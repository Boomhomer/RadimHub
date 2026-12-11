using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using Microsoft.Win32.SafeHandles;

namespace RadimHub.Backup;

// The internal NTFS profile holds every directory against rename/delete until publication is resolved.
[SupportedOSPlatform("windows")]
internal sealed class PrivateBackupDirectory : IDisposable
{
    private readonly List<SafeFileHandle> _anchors = [];
    internal string Path { get; }

    internal PrivateBackupDirectory(string path)
    {
        Path = System.IO.Path.TrimEndingDirectorySeparator(System.IO.Path.GetFullPath(path));
        var drive = new DriveInfo(System.IO.Path.GetPathRoot(Path)!);
        if (drive.DriveType != DriveType.Fixed || drive.DriveFormat != "NTFS")
            throw new IOException("V2 local publication requires a fixed NTFS volume.");

        var parents = new Stack<string>();
        for (DirectoryInfo? info = new(Path); info is not null; info = info.Parent)
            parents.Push(info.FullName);
        try
        {
            foreach (string parent in parents)
                _anchors.Add(LocalBackupFile.HoldDirectory(parent));
            CheckAcl();
        }
        catch { Dispose(); throw; }
    }

    private void CheckAcl()
    {
        using var identity = WindowsIdentity.GetCurrent();
        var user = identity.User ?? throw new UnauthorizedAccessException("Current user has no SID.");
        var acl = new DirectoryInfo(Path).GetAccessControl(AccessControlSections.Access | AccessControlSections.Owner);
        var owner = (SecurityIdentifier?)acl.GetOwner(typeof(SecurityIdentifier));
        if (!acl.AreAccessRulesProtected || owner != user)
            throw new UnauthorizedAccessException("V2 staging requires an owned directory with a protected ACL.");
        foreach (FileSystemAccessRule rule in acl.GetAccessRules(true, true, typeof(SecurityIdentifier)))
        {
            if (rule.AccessControlType != AccessControlType.Allow)
                continue;
            var sid = (SecurityIdentifier)rule.IdentityReference;
            if (sid != user && !sid.IsWellKnown(WellKnownSidType.LocalSystemSid) &&
                !sid.IsWellKnown(WellKnownSidType.BuiltinAdministratorsSid))
                throw new UnauthorizedAccessException("V2 staging is shared with another principal.");
        }
    }

    public void Dispose()
    {
        for (int i = _anchors.Count - 1; i >= 0; i--)
            _anchors[i].Dispose();
    }
}
