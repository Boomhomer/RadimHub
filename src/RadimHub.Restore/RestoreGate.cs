using System.Collections.Immutable;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;

namespace RadimHub.Restore;

/// <summary>
/// The recovery root exists but its permissions are not private (owner and SYSTEM only), typically after the data folder
/// was copied or restored from an outside backup. The gate never rewrites them (SPB-09).
/// </summary>
public sealed class RecoveryRootPermissionsException()
    : IOException("Adresář bodu návratu nemá požadovaná soukromá oprávnění.");

/// <summary>
/// Host-supplied, non-synchronized local recovery directory. All participating writers
/// must hold this gate for their whole operation. Recovery runs before opening live editors.
/// </summary>
/// <remarks>
/// SPB-07E.2: writers of one process share one hold of <c>restore.lock</c>, so writers of different components and a
/// long catalog migration no longer refuse each other. The coordinator, the startup recovery and the artifact inventory
/// enter exclusively: they wait a bounded time for the shared writers to finish, and writers that arrive meanwhile wait a
/// bounded time for the exclusive phase to end. A flow that already holds the gate enters again without waiting and
/// cannot enter exclusively, so a controller never waits for itself. Between processes the lock stays exclusive.
/// </remarks>
[SupportedOSPlatform("windows")]
public sealed class RestoreGate
{
    /// <summary>Process-wide state of one recovery root, shared by every gate instance over that root.</summary>
    private sealed class Hold
    {
        internal FileStream? Handle;
        internal int Writers;
        internal int ExclusiveWaiting;
        internal bool Exclusive;
    }

    private static readonly Dictionary<string, Hold> Holds = new(StringComparer.OrdinalIgnoreCase);
    private static readonly AsyncLocal<ImmutableHashSet<string>?> Held = new();

    internal string Root { get; }
    internal string Pending => Path.Combine(Root, "pending");
    internal string Active => Path.Combine(Root, "active");

    /// <summary>How long a writer waits for an exclusive phase (inventory, validation, recovery, apply) to end.</summary>
    public TimeSpan WriterWait { get; init; } = TimeSpan.FromSeconds(5);

    /// <summary>How long an exclusive entry waits for the shared writers to finish their publication.</summary>
    public TimeSpan ExclusiveWait { get; init; } = TimeSpan.FromSeconds(30);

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

    /// <summary>
    /// Shared writer lease. Refuses while recovery evidence exists, after <see cref="WriterWait"/> during an exclusive
    /// phase and when another process holds the lock.
    /// </summary>
    public IDisposable EnterWriter()
    {
        var hold = HoldOf(Root);
        lock (hold)
        {
            // A child flow may inherit the mark from a parent that has released the gate since, so only a live hold counts.
            bool nested = Held.Value?.Contains(Root) == true && hold.Writers > 0;
            // A new flow lets a waiting exclusive entry go first; a nested entry of a flow that holds the gate never waits.
            if (!nested)
            {
                long deadline = Environment.TickCount64 + (long)WriterWait.TotalMilliseconds;
                while (hold.Exclusive || hold.ExclusiveWaiting > 0)
                {
                    int remaining = (int)Math.Max(0, deadline - Environment.TickCount64);
                    if (remaining == 0 || !Monitor.Wait(hold, remaining))
                        if (hold.Exclusive || hold.ExclusiveWaiting > 0)
                            throw new IOException("Zápisy jsou dočasně zablokované obnovou dat.");
                }
            }
            if (hold.Writers == 0)
            {
                var handle = Acquire();
                try { RequireNoEvidence(); }
                catch { handle.Dispose(); throw; }
                hold.Handle = handle;
            }
            else RequireNoEvidence();
            hold.Writers++;
            return new WriterLease(this, hold, nested);
        }
    }

    /// <summary>
    /// Exclusive entry of the coordinator, startup recovery and artifact inventory. Waits <see cref="ExclusiveWait"/> for
    /// the shared writers of this process; a flow that holds a writer lease is refused at once.
    /// </summary>
    internal IDisposable EnterExclusive(bool waitForSharing = false)
    {
        if (Held.Value?.Contains(Root) == true)
            throw new InvalidOperationException("RestoreGateSelfWait");
        var hold = HoldOf(Root);
        lock (hold)
        {
            hold.ExclusiveWaiting++;
            try
            {
                long deadline = Environment.TickCount64 + (long)ExclusiveWait.TotalMilliseconds;
                while (hold.Exclusive || hold.Writers > 0)
                {
                    int remaining = (int)Math.Max(0, deadline - Environment.TickCount64);
                    if (remaining == 0 || !Monitor.Wait(hold, remaining))
                        if (hold.Exclusive || hold.Writers > 0)
                            throw new IOException("Obnova nemohla začít, protože jiný zápis RadimNexusu stále probíhá.");
                }
                hold.Handle = Acquire(waitForSharing);
                hold.Exclusive = true;
            }
            finally
            {
                hold.ExclusiveWaiting--;
                Monitor.PulseAll(hold);
            }
        }
        return new ExclusiveLease(hold);
    }

    internal void RequireNoEvidence()
    {
        if (Exists(Pending) || Exists(Active)) throw new IOException("Zápisy jsou zablokované do vyřešení obnovy.");
    }

    private static Hold HoldOf(string root)
    {
        lock (Holds)
        {
            if (!Holds.TryGetValue(root, out var hold)) Holds.Add(root, hold = new());
            return hold;
        }
    }

    private sealed class WriterLease : IDisposable
    {
        private readonly Hold _hold;
        private readonly string? _root;
        private int _disposed;

        internal WriterLease(RestoreGate gate, Hold hold, bool nested)
        {
            _hold = hold;
            if (nested) return;
            _root = gate.Root;
            Held.Value = (Held.Value ?? ImmutableHashSet.Create<string>(StringComparer.OrdinalIgnoreCase)).Add(gate.Root);
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
            if (_root is not null && Held.Value is { } held) Held.Value = held.Remove(_root);
            lock (_hold)
            {
                if (--_hold.Writers == 0)
                {
                    _hold.Handle?.Dispose();
                    _hold.Handle = null;
                }
                Monitor.PulseAll(_hold);
            }
        }
    }

    private sealed class ExclusiveLease(Hold hold) : IDisposable
    {
        private int _disposed;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
            lock (hold)
            {
                hold.Handle?.Dispose();
                hold.Handle = null;
                hold.Exclusive = false;
                Monitor.PulseAll(hold);
            }
        }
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

    private FileStream Acquire(bool waitForSharing = false)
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

    internal static void EnsurePrivateRoot(string path, bool create = true, bool exclusive = false)
    {
        using var user = WindowsIdentity.GetCurrent();
        SecurityIdentifier owner = user.User ?? throw new IOException("Chybí identita vlastníka obnovy.");
        var system = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
        var directory = new DirectoryInfo(path);
        const InheritanceFlags inherit = InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit;
        if (exclusive || !Exists(path))
        {
            if (!create) throw new DirectoryNotFoundException("Chybí úložiště obnovy.");
            var security = new DirectorySecurity();
            SetPrivateSecurity(security, owner, system, inherit);
            if (exclusive)
            {
                ClaimStaging.CreateNewDirectory(path);
                directory.SetAccessControl(security);
            }
            else directory.Create(security);
        }

        var current = directory.GetAccessControl(AccessControlSections.Access | AccessControlSections.Owner);
        var rules = current.GetAccessRules(includeExplicit: true, includeInherited: true, typeof(SecurityIdentifier))
            .Cast<FileSystemAccessRule>().Where(rule => rule.AccessControlType == AccessControlType.Allow).ToArray();
        if (!owner.Equals(current.GetOwner(typeof(SecurityIdentifier))) || !current.AreAccessRulesProtected ||
            rules.Any(rule => !owner.Equals(rule.IdentityReference) && !system.Equals(rule.IdentityReference)) ||
            !rules.Any(rule => owner.Equals(rule.IdentityReference) && (rule.FileSystemRights & FileSystemRights.FullControl) == FileSystemRights.FullControl &&
                (rule.InheritanceFlags & inherit) == inherit && rule.PropagationFlags == PropagationFlags.None))
            throw new RecoveryRootPermissionsException();
    }
}
