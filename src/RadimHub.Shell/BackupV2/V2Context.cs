using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32.SafeHandles;
using RadimHub.Backup;
using RadimHub.Core;
using RadimHub.Integration;
using RadimHub.Modules.Kalendar.Data;
using RadimHub.Restore;
using RadimHub.Shell.UI;

namespace RadimHub.Shell.BackupV2;

/// <summary>
/// SPB-V2-07B-INT: the internal composition of Backup V2 over one new private synthetic profile (07A-1 LabProfile moved
/// out of the test host). It owns its roots, their identities, one TaskService, one SettingsWork, one RestoreGate with its
/// RecoveryLifecycle (startup recovery before any page), one BackupEngine, one planner and one coordinator. Every operation
/// re-checks the owned tree and the recovery state first. Nothing here reads HubPaths of the user or a caller-supplied path.
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed partial class V2Context : IDisposable
{
    private readonly Stack<IDisposable> _leases = new();
    private readonly Dictionary<string, LocalBackupIdentity> _owned = new(StringComparer.Ordinal);
    private readonly TaskService _tasks = new();
    private bool _disposed;

    internal V2Grant Grant { get; }
    internal string Root { get; }
    internal string Source { get; }
    internal string Target { get; }
    internal string Archives { get; }
    internal string Recovery { get; }
    internal string Stage { get; }
    /// <summary>The managed evidence of this profile (read-only in the pages; see INT-5).</summary>
    internal string Managed { get; }
    internal Guid ProfileId { get; } = Guid.NewGuid();
    /// <summary>True only when the test entry seeded invented evidence; the pages then label it as a sample.</summary>
    internal bool SampleEvidence { get; set; }
    internal string Calendar => CalendarTransfer.FilePath(new HubPaths(Source).ModuleDirectory(BackupComponentIds.Kalendar));
    internal string Notes => CalendarTransfer.FilePath(new HubPaths(Target).ModuleDirectory(BackupComponentIds.Kalendar));
    internal string Layout => Path.Combine(Path.GetDirectoryName(Notes)!, "workspace.json");
    internal string Xml => new HubPaths(Source).ModuleDirectory(BackupComponentIds.XmlFeedExplorer);
    internal SettingsWork Work { get; }
    internal TaskService Tasks => _tasks;
    internal BackupEngine Engine { get; }
    internal RestorePlanner Planner { get; }
    internal RestoreCoordinator Coordinator { get; }
    internal RestoreResult Startup { get; }
    internal string? Approval { get; set; }

    /// <summary>Creates a new private root under the grant, runs the startup recovery and refuses to continue unless clean.</summary>
    internal static V2Context Create(V2Grant grant) => new(grant ?? throw new ArgumentNullException(nameof(grant)));

    private V2Context(V2Grant grant)
    {
        Grant = grant;
        try
        {
            V2Grant.Validate(grant.Parent);
            _leases.Push(new PrivateBackupDirectory(grant.Parent));
            Root = Create(grant.Parent, "v2int-" + Guid.NewGuid().ToString("N"));
            Source = Create(Root, "source");
            Target = Create(Root, "target");
            Archives = Create(Root, "archives");
            Recovery = Create(Root, "recovery");
            Stage = Create(Root, "stage");
            Managed = Create(Root, "managed");
            Work = new(_tasks);
            var source = Register(Source);
            var target = Register(Target);
            var gate = new RestoreGate(Recovery);
            var lifecycle = new RecoveryLifecycle(gate, target, HubComponents.Required, _tasks);
            // Recovery runs before any page exists. A blocked or deferred result keeps every writing page closed.
            Startup = RecoveryStartup.Start(lifecycle, () => new object()).Result;
            if (Startup.Outcome != RestoreOutcome.Clean) throw new InvalidOperationException("Zotavení není ukončeno.");
            Engine = new(source.Backups, null, lifecycle.EnterWriter);
            Planner = lifecycle.Planner;
            Coordinator = new(gate, Planner);
            Check();
        }
        catch { Dispose(); throw; }
    }

    private ComponentRegistry Register(string root)
    {
        var paths = new HubPaths(root);
        Create(root, "Shell");
        var modules = Create(root, "Modules");
        foreach (var id in HubComponents.Required.Where(id => id != BackupComponentIds.Shell))
            Create(modules, id);
        return new(HubComponents.Providers(paths, Path.Combine(root, "links.json"), () => Approval));
    }

    private string Create(string parent, string name)
    {
        string path = Path.Combine(parent, name);
        RestoreGate.EnsurePrivateRoot(path, exclusive: true);
        var lease = LocalBackupFile.HoldDirectory(path);
        _leases.Push(lease);
        _owned.Add(path, LocalBackupFile.Identify(lease, path, true));
        return path;
    }

    internal void RequireOwned(string path)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (!_owned.TryGetValue(path, out var identity)) throw new InvalidDataException("Cizí adresář.");
        using var handle = LocalBackupFile.HoldDirectory(path);
        if (LocalBackupFile.Identify(handle, path, true) != identity) throw new InvalidDataException("Změněná identita.");
        RestoreGate.EnsurePrivateRoot(path, create: false);
    }

    /// <summary>Before every operation: no recovery block, the owned tree unchanged and no pending recovery.</summary>
    internal void Check(bool omitLayout = false)
    {
        if (Work.Blocked) throw new InvalidDataException("Nejprve je nutné zotavení.");
        InspectTree(omitLayout);
        RestoreGate.RequireNoPendingRecovery(Recovery);
    }

    internal void InspectTree(bool omitLayout)
    {
        foreach (string path in _owned.Keys) RequireOwned(path);
        Inspect(Root);

        void Inspect(string directory)
        {
            foreach (var entry in new DirectoryInfo(directory).EnumerateFileSystemInfos())
            {
                if (omitLayout && entry.FullName == Layout) continue;
                if ((entry.Attributes & (FileAttributes.ReparsePoint | FileAttributes.Offline)) != 0)
                    throw new InvalidDataException("Přesměrování nebo nedostupný soubor.");
                if (entry is DirectoryInfo)
                {
                    using var lease = LocalBackupFile.HoldDirectory(entry.FullName);
                    Inspect(entry.FullName);
                }
                else
                {
                    // Attribute-only handle. Do not consume a payload or pre-read an optional locked layout.
                    using var handle = CreateFileW(entry.FullName, 0, FileShare.ReadWrite | FileShare.Delete,
                        0, FileMode.Open, 0x00200000, 0);
                    _ = LocalBackupFile.Identify(handle, entry.FullName);
                }
            }
        }
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(string path, uint access, FileShare share,
        nint security, FileMode creation, uint flags, nint template);

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _tasks.Dispose();
        while (_leases.TryPop(out var lease)) lease.Dispose();
        // Keep evidence for inspection. No recursive cleanup or attribute changes.
    }
}
