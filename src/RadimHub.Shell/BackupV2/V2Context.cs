using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32.SafeHandles;
using RadimHub.Backup;
using RadimHub.Core;
using RadimHub.Integration;
using RadimHub.Modules.Kalendar.Data;
using RadimHub.Modules.Rozcestnik;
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
internal sealed partial class V2Context : V2Session, IDisposable
{
    private readonly Stack<IDisposable> _leases = new();
    private readonly Dictionary<string, LocalBackupIdentity> _owned = new(StringComparer.Ordinal);
    private readonly TaskService _tasks = new();
    private readonly object _release = new();
    private readonly bool _resume;
    private Dictionary<string, LocalBackupIdentity>? _expected;
    private LocalBackupIdentity _parent;
    private bool _disposed;

    /// <summary>
    /// The marker that binds a root to the identities created with it (INT-4) and, since FIN-1 (version 2), to the identity
    /// of the granted parent. It proves ownership on restart; a root moved below another granted parent is refused. A version
    /// 1 marker has no parent binding and is refused (fail closed); such roots existed only in INT test runs.
    /// </summary>
    internal const string MarkerName = "v2int.identity.json";
    private const int MarkerLimit = 64 * 1024;
    private const int MarkerVersion = 2;
    private sealed record MarkerEntry(string Path, uint Volume, ulong FileIndex);
    private sealed record Marker(int Version, Guid Profile, MarkerEntry? Parent, MarkerEntry[] Entries);

    internal V2Grant Grant { get; }
    internal string Root { get; }
    internal string Source { get; }
    internal string Target { get; }
    internal string Archives { get; }
    internal string Recovery { get; }
    internal string Stage { get; }
    /// <summary>The managed evidence of this profile (read-only in the pages; see INT-5).</summary>
    internal override string Managed { get; }
    private Guid _profile = Guid.NewGuid();
    internal override Guid ProfileId => _profile;
    /// <summary>True only when the test entry seeded invented evidence; the pages then label it as a sample.</summary>
    internal bool SampleEvidence { get; set; }
    internal string Calendar => CalendarTransfer.FilePath(new HubPaths(Source).ModuleDirectory(BackupComponentIds.Kalendar));
    internal string Notes => CalendarTransfer.FilePath(new HubPaths(Target).ModuleDirectory(BackupComponentIds.Kalendar));
    internal string Layout => Path.Combine(Path.GetDirectoryName(Notes)!, "workspace.json");
    internal string Xml => new HubPaths(Source).ModuleDirectory(BackupComponentIds.XmlFeedExplorer);
    internal override SettingsWork Work { get; }
    internal TaskService Tasks => _tasks;
    internal override BackupEngine Engine { get; }
    internal RestorePlanner Planner { get; }
    internal RestoreCoordinator Coordinator { get; }
    internal RestoreResult Startup { get; }
    internal string? Approval { get; set; }

    /// <summary>Creates a new private root under the grant and runs the startup recovery before anything else.</summary>
    internal static V2Context Create(V2Grant grant) => new(grant ?? throw new ArgumentNullException(nameof(grant)), null);

    /// <summary>
    /// INT-4: reopens a root this composition created earlier, after a restart or a crash. Every directory must still be the
    /// very object recorded in the root's identity marker (volume and file index), private, unredirected and owned; a root
    /// recreated under the same name, a moved marker or an alias is refused before recovery or any other side effect. The
    /// startup recovery then runs first; Blocked or Deferred leaves only the read-only diagnostics open.
    /// </summary>
    internal static V2Context Resume(V2Grant grant, string rootName)
    {
        ArgumentNullException.ThrowIfNull(grant);
        if (rootName is null || rootName.Length != "v2int-".Length + 32 || !rootName.StartsWith("v2int-", StringComparison.Ordinal) ||
            !Guid.TryParseExact(rootName["v2int-".Length..], "N", out var id) || id.ToString("N") != rootName["v2int-".Length..])
            throw new InvalidDataException("Neplatný název kořene.");
        return new(grant, rootName);
    }

    internal static V2Context Create(V2Grant grant, TimeProvider clock) => new(grant, null, clock);

    private V2Context(V2Grant grant, string? resume, TimeProvider? clock = null)
    {
        Grant = grant;
        _resume = resume != null;
        try
        {
            V2Grant.Validate(grant.Parent);
            _leases.Push(new PrivateBackupDirectory(grant.Parent));
            var parent = LocalBackupFile.HoldDirectory(grant.Parent);
            _leases.Push(parent);
            _parent = LocalBackupFile.Identify(parent, grant.Parent, true);
            Root = Create(grant.Parent, resume ?? "v2int-" + Guid.NewGuid().ToString("N"));
            if (_resume) ReadMarker();
            Source = Create(Root, "source");
            Target = Create(Root, "target");
            Archives = Create(Root, "archives");
            Recovery = Create(Root, "recovery");
            Stage = Create(Root, "stage");
            Managed = Create(Root, "managed");
            // A resumed composition never reuses an archive name. Earlier archives stay on disk but are no restore source:
            // their publication receipts lived only in the earlier session.
            if (_resume) _number = Directory.EnumerateFiles(Archives, "zkouska-*.rhbackup")
                .Select(f => int.TryParse(Path.GetFileNameWithoutExtension(f)["zkouska-".Length..], System.Globalization.NumberStyles.None,
                    System.Globalization.CultureInfo.InvariantCulture, out int n) ? n : 0).DefaultIfEmpty(0).Max();
            SampleEvidence = RestoreGate.Exists(Path.Combine(Root, "sample-evidence"));
            Work = new(_tasks);
            var source = Register(Source);
            var target = Register(Target, located: true);
            if (_resume && _expected!.Count != _owned.Count) throw new InvalidDataException("Neúplný kořen.");
            if (!_resume) WriteMarker();
            var gate = new RestoreGate(Recovery);
            var lifecycle = new RecoveryLifecycle(gate, target, HubComponents.Required, _tasks);
            // SPB-V2-07B-CLOSE (FIN-6): the four participants of the target's own Prism set (blob collection, manifest,
            // profiles, workspace) join the one planner of this composition before its startup recovery. Previews,
            // transactions and the recovery of their journal therefore use the same registration, before any page or
            // editor exists. The existing Prism adapter keeps every other Prism preview (older payloads, Merge, mixed).
            RequireOwned(Target);
            lifecycle.Planner.AddPrismSet(RadimHub.Modules.ImageConverter.ImageConverterTransfer.RestoreSet(
                new HubPaths(Target).ModuleDirectory(BackupComponentIds.ImageConverter)));
            // Recovery runs before any page exists. A blocked or deferred result keeps every writing page closed and
            // leaves only the read-only diagnostics; nothing here forces, repairs or unlocks.
            Startup = RecoveryStartup.Start(lifecycle, () => new object()).Result;
            Engine = new(source.Backups, clock, lifecycle.EnterWriter);
            Planner = lifecycle.Planner;
            Coordinator = new(gate, Planner);
            Observe(Startup);
            if (!Work.Blocked) Check();
            else InspectTree(false);
        }
        catch { Dispose(); throw; }
    }

    // INT-6: the target profile restores Pathfinder through its located target; the source keeps the production provider.
    private ComponentRegistry Register(string root, bool located = false)
    {
        var paths = new HubPaths(root);
        Create(root, "Shell");
        var modules = Create(root, "Modules");
        foreach (var id in HubComponents.Required.Where(id => id != BackupComponentIds.Shell))
            Create(modules, id);
        string links = Path.Combine(root, "links.json");
        return new(HubComponents.Providers(paths, links, () => Approval).Select(p =>
            located && p.ComponentId == BackupComponentIds.Rozcestnik ? new LocatedPathfinderProvider(this) : p));
    }

    private sealed class LocatedPathfinderProvider(V2Context context) : IComponentDataProvider
    {
        public string ComponentId => BackupComponentIds.Rozcestnik;

        public void Register(ComponentData registration)
        {
            context.RequireOwned(context.Target);
            string dataFile = Path.Combine(context.Target, "links.json");
            registration.AddSettings(new ComponentSettings<RozcestnikPortable>(() => RozcestnikTransfer.Read(dataFile),
                RozcestnikTransfer.Validate));
            registration.AddBackup(RozcestnikTransfer.Backup(dataFile));
            registration.AddRestore(RozcestnikTransfer.LocatedRestore(dataFile));
        }
    }

    // A new composition creates each directory exclusively; a resumed one opens it and requires the recorded identity.
    private string Create(string parent, string name)
    {
        string path = Path.Combine(parent, name);
        if (_resume) RestoreGate.EnsurePrivateRoot(path, create: false);
        else RestoreGate.EnsurePrivateRoot(path, exclusive: true);
        var lease = LocalBackupFile.HoldDirectory(path);
        _leases.Push(lease);
        var identity = LocalBackupFile.Identify(lease, path, true);
        if (_resume && _expected != null && (!_expected.TryGetValue(Relative(path), out var recorded) || recorded != identity))
            throw new InvalidDataException("Změněná identita.");
        _owned.Add(path, identity);
        return path;
    }

    private string Relative(string path) => path == Root ? "." : Path.GetRelativePath(Root, path);

    private void WriteMarker()
    {
        var marker = new Marker(MarkerVersion, ProfileId, new("..", _parent.Volume, _parent.FileIndex),
            _owned.Select(o => new MarkerEntry(Relative(o.Key), o.Value.Volume, o.Value.FileIndex)).ToArray());
        using var file = LocalBackupFile.CreateOwned(Path.Combine(Root, MarkerName));
        file.Write(System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(marker));
        file.Flush(true);
    }

    private void ReadMarker()
    {
        string path = Path.Combine(Root, MarkerName);
        using var file = BackupContentReader.OpenStableFile(path);
        if (file.Length is <= 0 or > MarkerLimit) throw new InvalidDataException("Neplatná značka kořene.");
        var bytes = new byte[file.Length];
        file.ReadExactly(bytes);
        var marker = System.Text.Json.JsonSerializer.Deserialize<Marker>(bytes) ?? throw new InvalidDataException();
        if (marker is not { Version: MarkerVersion } || marker.Profile == Guid.Empty || marker.Entries is null ||
            marker.Parent is not { Path: ".." })
            throw new InvalidDataException("Neplatná značka kořene.");
        // FIN-1: the root belongs to the parent it was created under, not to whichever parent a later grant names.
        if (new LocalBackupIdentity(marker.Parent.Volume, marker.Parent.FileIndex) != _parent)
            throw new InvalidDataException("Kořen patří jinému rodiči.");
        _expected = new(StringComparer.Ordinal);
        foreach (var e in marker.Entries)
            if (e?.Path is null || !_expected.TryAdd(e.Path, new(e.Volume, e.FileIndex))) throw new InvalidDataException("Neplatná značka kořene.");
        // The root itself was opened before the marker could be read; check it now.
        if (!_expected.TryGetValue(".", out var root) || root != _owned[Root]) throw new InvalidDataException("Změněná identita.");
        _profile = marker.Profile;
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

    /// <summary>
    /// Completes when every task accepted before <see cref="Dispose"/> has finished and the leases are released. Disposing
    /// cancels running work but never releases the protected tree under it: the leases stay held until the drain ends.
    /// </summary>
    internal Task Drained { get; private set; } = Task.CompletedTask;

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        var stop = _tasks.StopAsync(Timeout.InfiniteTimeSpan);
        if (stop.IsCompleted) Release();
        else Drained = stop.ContinueWith(_ => Release(), CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
    }

    private void Release()
    {
        // Keep evidence for inspection. No recursive cleanup or attribute changes.
        lock (_release)
            while (_leases.TryPop(out var lease)) lease.Dispose();
    }
}
