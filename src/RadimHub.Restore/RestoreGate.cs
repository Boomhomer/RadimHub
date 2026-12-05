using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;

namespace RadimHub.Restore;

/// <summary>
/// Host-supplied, non-synchronized local recovery directory. All participating writers
/// must hold this gate for their whole operation. Recovery runs before opening live editors.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class RestoreGate
{
    internal string Root { get; }
    internal string Pending => Path.Combine(Root, "pending");
    internal string Active => Path.Combine(Root, "active");

    public RestoreGate(string privateLocalDirectory)
    {
        Root = Path.GetFullPath(privateLocalDirectory);
        var drive = new DriveInfo(Path.GetPathRoot(Root)!);
        if (drive.DriveType != DriveType.Fixed || !drive.DriveFormat.Equals("NTFS", StringComparison.OrdinalIgnoreCase))
            throw new IOException("Obnova vyžaduje místní pevný svazek NTFS.");
        CheckAncestors(Root);
        var parent = Path.GetDirectoryName(Root) ?? throw new ArgumentException("Chybí nadřazený adresář.", nameof(privateLocalDirectory));
        if (!Directory.Exists(parent)) throw new DirectoryNotFoundException("Chybí místní kořen pro obnovu.");
        EnsurePrivateRoot(Root);
        CheckAncestors(Root);
    }

    public IDisposable EnterWriter()
    {
        var lease = Acquire();
        try
        {
            if (!Exists(Pending) && !Exists(Active)) return lease;
            throw new IOException("Zápisy jsou zablokované do vyřešení obnovy.");
        }
        catch { lease.Dispose(); throw; }
    }

    /// <summary>Fail closed on existing recovery evidence without creating a recovery root.</summary>
    public static void RequireNoPendingRecovery(string privateLocalDirectory)
    {
        string root = Path.GetFullPath(privateLocalDirectory);
        CheckAncestors(root);
        if (!Exists(root)) return;
        var gate = new RestoreGate(root);
        using var lease = gate.EnterWriter();
    }

    internal FileStream Acquire(bool waitForSharing = false)
    {
        ValidateRoot();
        string path = Path.Combine(Root, "restore.lock");
        Exists(path);
        for (int attempt = 0; ; attempt++)
        {
            try { return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
            catch (IOException error) when (waitForSharing && attempt < 40 && (error.HResult & 0xFFFF) is 32 or 33)
            {
                Thread.Sleep(50);
            }
        }
    }

    internal void ValidateRoot()
    {
        CheckAncestors(Root);
        EnsurePrivateRoot(Root, create: false);
    }

    /// <summary>Creates a new owner/SYSTEM-only file whose protection survives a same-volume rename.</summary>
    public static FileStream CreatePrivateFile(string path)
    {
        LocalStoragePath.Require(path);
        using var user = WindowsIdentity.GetCurrent();
        SecurityIdentifier owner = user.User ?? throw new IOException("Chybí identita vlastníka obnovy.");
        var security = new FileSecurity();
        SetPrivateSecurity(security, owner, new(WellKnownSidType.LocalSystemSid, null), InheritanceFlags.None);
        return new FileInfo(path).Create(FileMode.CreateNew, FileSystemRights.Write, FileShare.None, 4096, FileOptions.None, security);
    }

    private static void SetPrivateSecurity(FileSystemSecurity security, SecurityIdentifier owner, SecurityIdentifier system, InheritanceFlags inherit)
    {
        security.SetOwner(owner);
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        security.AddAccessRule(new FileSystemAccessRule(owner, FileSystemRights.FullControl, inherit, PropagationFlags.None, AccessControlType.Allow));
        if (!system.Equals(owner))
            security.AddAccessRule(new FileSystemAccessRule(system, FileSystemRights.FullControl, inherit, PropagationFlags.None, AccessControlType.Allow));
    }

    internal static bool Exists(string path)
    {
        try
        {
            var attributes = File.GetAttributes(path);
            if ((attributes & (FileAttributes.ReparsePoint | FileAttributes.Offline)) != 0)
                throw new IOException("Úložiště obnovy obsahuje přesměrovanou nebo offline cestu.");
            return true;
        }
        catch (FileNotFoundException) { return false; }
        catch (DirectoryNotFoundException) { return false; }
    }

    private static void CheckAncestors(string path)
    {
        for (DirectoryInfo? directory = new(path); directory is not null; directory = directory.Parent)
            Exists(directory.FullName);
    }

    private static void EnsurePrivateRoot(string path, bool create = true)
    {
        using var user = WindowsIdentity.GetCurrent();
        SecurityIdentifier owner = user.User ?? throw new IOException("Chybí identita vlastníka obnovy.");
        var system = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
        var directory = new DirectoryInfo(path);
        const InheritanceFlags inherit = InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit;
        if (!Exists(path))
        {
            if (!create) throw new DirectoryNotFoundException("Chybí úložiště obnovy.");
            var security = new DirectorySecurity();
            SetPrivateSecurity(security, owner, system, inherit);
            directory.Create(security);
        }

        var current = directory.GetAccessControl(AccessControlSections.Access | AccessControlSections.Owner);
        var rules = current.GetAccessRules(includeExplicit: true, includeInherited: true, typeof(SecurityIdentifier))
            .Cast<FileSystemAccessRule>().Where(rule => rule.AccessControlType == AccessControlType.Allow).ToArray();
        if (!owner.Equals(current.GetOwner(typeof(SecurityIdentifier))) || !current.AreAccessRulesProtected ||
            rules.Any(rule => !owner.Equals(rule.IdentityReference) && !system.Equals(rule.IdentityReference)) ||
            !rules.Any(rule => owner.Equals(rule.IdentityReference) && (rule.FileSystemRights & FileSystemRights.FullControl) == FileSystemRights.FullControl &&
                (rule.InheritanceFlags & inherit) == inherit && rule.PropagationFlags == PropagationFlags.None))
            throw new IOException("Adresář bodu návratu nemá požadovaná soukromá oprávnění.");
    }
}
