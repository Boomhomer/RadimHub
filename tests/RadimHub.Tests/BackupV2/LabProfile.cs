using RadimHub.Backup;
using RadimHub.Core;
using RadimHub.Integration;
using RadimHub.Modules.Kalendar.Data;
using RadimHub.Restore;
using RadimHub.Shell;
using RadimHub.Shell.UI;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using RadimHub.XmlFeeds;

// Deliberately in the test executable. No caller-supplied path, registry, planner or factory.
internal sealed partial class LabProfile : IDisposable
{
    private readonly Stack<IDisposable> _leases = new();
    private readonly Dictionary<string, LocalBackupIdentity> _owned = new(StringComparer.Ordinal);
    private readonly TaskService _tasks = new();
    private bool _disposed;
    internal string Root { get; }
    internal string Source { get; }
    internal string Target { get; }
    internal string Archives { get; }
    internal string Recovery { get; }
    internal string Stage { get; }
    internal string Samples { get; }
    internal Guid SampleId { get; } = Guid.NewGuid();
    internal string Calendar => CalendarTransfer.FilePath(new HubPaths(Source).ModuleDirectory(BackupComponentIds.Kalendar));
    internal string Notes => CalendarTransfer.FilePath(new HubPaths(Target).ModuleDirectory(BackupComponentIds.Kalendar));
    internal string Layout => Path.Combine(Path.GetDirectoryName(Notes)!, "workspace.json");
    internal string Xml => new HubPaths(Source).ModuleDirectory(BackupComponentIds.XmlFeedExplorer);
    internal SettingsWork Work { get; }
    internal BackupEngine Engine { get; }
    internal RestorePlanner Planner { get; }
    internal RestoreCoordinator Coordinator { get; }
    internal string? Approval { get; set; }
    internal static string Output
    {
        get
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            foreach (var name in new[] { "release", "RadimHub.Tests", "bin", "build" })
            {
                if (dir.Name != name) throw new InvalidOperationException("Použijte sestavení laboratoře 07A.");
                dir = dir.Parent!;
            }
            if (dir.Name is not ("spb-v2-07a" or "spb-v2-07b-ro" or "spb-v2-07b-fix") || dir.Parent?.Name != "artifacts" ||
                !File.Exists(Path.Combine(dir.Parent.Parent!.FullName, "tests", "RadimHub.Tests", "RadimHub.Tests.csproj")))
                throw new InvalidOperationException("Neznámé umístění laboratoře.");
            return dir.FullName;
        }
    }

    internal LabProfile()
    {
        try
        {
            _leases.Push(new PrivateBackupDirectory(Output));
            Root = Create(Output, "lab-" + Guid.NewGuid().ToString("N"));
            Source = Create(Root, "source");
            Target = Create(Root, "target");
            Archives = Create(Root, "archives");
            Recovery = Create(Root, "recovery");
            Stage = Create(Root, "stage");
            Samples = Create(Root, "samples");
            Work = new(_tasks);
            var source = Register(Source);
            var target = Register(Target);
            new FeedCatalog(Xml).SaveGroup(new FeedGroup(Guid.NewGuid(), "Ukázka katalogu"));
            var day = new DateOnly(2026, 12, 12);
            Guid shared = Guid.NewGuid();
            File.WriteAllBytes(Calendar, CalendarDocument.Create(
                [new(shared, 1, "Zkouška", day, day, NoteKind.Jine, new TimeSlot(540, 30), "Ukázka")],
                2, CalendarDocument.CurrentSchema).ToJson());
            File.WriteAllBytes(Notes, CalendarDocument.Create(
                [new(shared, 1, "Místní úprava", day, day, NoteKind.Jine, null, null),
                 new(Guid.NewGuid(), 2, "Další poznámka", day, day, NoteKind.Jine, null, null)],
                3, CalendarDocument.CurrentSchema).ToJson());
            File.WriteAllBytes(Layout, CalendarLayoutStore.Encode(CalendarLayout.Default));
            var gate = new RestoreGate(Recovery);
            var lifecycle = new RecoveryLifecycle(gate, target, HubComponents.Required, _tasks);
            if (RecoveryStartup.Start(lifecycle, () => new object()).Result.Outcome != RestoreOutcome.Clean)
                throw new InvalidOperationException("Zotavení není ukončeno.");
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

    internal void Check(bool omitLayout = false)
    {
        if (Work.Blocked) throw new InvalidDataException("Nejprve je nutné zotavení.");
        InspectTree(omitLayout);
        RestoreGate.RequireNoPendingRecovery(Recovery);
    }

    private void InspectTree(bool omitLayout)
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
