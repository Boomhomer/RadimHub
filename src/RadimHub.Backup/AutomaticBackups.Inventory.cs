using System.Runtime.Versioning;
using RadimHub.Backup.V2;
using static RadimHub.Backup.AutomaticEvidence;

namespace RadimHub.Backup;

internal sealed record PhysicalEntry(string Area, string Role, Guid? Operation, LocalBackupIdentity? Identity,
    long? Bytes, bool Proven);

internal sealed record PhysicalInventory(Guid Profile, long Revision, PhysicalEntry[] Entries, long Free, long Reserved)
{
    internal long Measured => Entries.Sum(e => e.Bytes ?? 0);
    internal bool Complete => Entries.All(e => e.Bytes != null);
    // No terminal proof in the current protocol authorizes deleting a sidecar by identity.
    internal int Candidates => 0;

    // The volume's free bytes already exclude the measured archive, recovery and staging trees.
    // Charge future index replacements and the publication records plus filesystem overhead.
    internal bool FitsCapture(long limit) => limit > 0 && Fits(checked(limit + 3L * MaximumBytes + 65536));

    internal bool Fits(long additional) => Complete && additional >= 0 && Free >= 2L * Budgets.GiB &&
        additional <= Free - 2L * Budgets.GiB;
}

public sealed partial class AutomaticBackups
{
    [SupportedOSPlatform("windows")]
    internal PhysicalInventory InventoryManaged(Guid profile, long revision, params string[] work)
    {
        using var root = new PrivateBackupDirectory(_directory);
        var state = LoadIndex(profile);
        Require(state.Revision == revision);
        var rows = new List<PhysicalEntry>();
        var archive = state.Backups.ToDictionary(a => a.Name, StringComparer.Ordinal);
        var observed = new HashSet<string>(StringComparer.Ordinal);
        var operations = state.Backups.Where(b => b.Receipt != null).ToDictionary(b => b.Receipt!.Operation);
        var roots = new HashSet<LocalBackupIdentity> { state.Root };
        Scan(_directory, "managed", 0);
        foreach (var b in state.Backups)
        {
            if (!observed.Contains(b.Name)) rows.Add(new("managed", "missing", b.Receipt?.Operation, null, null, false));
            if (b.Receipt is not { } receipt) continue;
            try { CheckReceipt(b); }
            catch (Exception ex) when (Operational(ex))
            {
                rows.Add(new("managed", "missing-proof", receipt.Operation, null, null, false));
            }
        }
        foreach (string directory in work)
        {
            Require(string.Equals(Path.GetDirectoryName(directory), Path.GetDirectoryName(_directory), StringComparison.OrdinalIgnoreCase));
            using var storage = new PrivateBackupDirectory(directory);
            Require(DirectoryIdentity(directory).Volume == state.Root.Volume && roots.Add(DirectoryIdentity(directory)));
            Scan(storage.Path, Path.GetFileName(storage.Path) switch
            {
                "recovery" => "recovery", "stage" => "staging", "archives" => "manual", _ => "external"
            }, 0);
        }
        var free = new DriveInfo(Path.GetPathRoot(_directory)!).AvailableFreeSpace;
        if (Available != null) free = Math.Min(free, Available(_directory));
        Require(LoadIndex(profile).Self == state.Self);
        var inventory = new PhysicalInventory(profile, revision, [.. rows], free,
            checked(state.Open.Sum(u => u.Reserved) + (state.Capture?.Limit ?? 0)));
        _ = inventory.Measured;
        return inventory;

        void Scan(string directory, string area, int depth)
        {
            Require(depth < 24);
            using var held = LocalBackupFile.HoldQualificationDirectory(directory);
            foreach (var entry in new DirectoryInfo(directory).EnumerateFileSystemInfos())
            {
                Require(rows.Count < 65536);
                string name = entry.Name;
                string role = "unknown";
                Guid? operation = null;
                try
                {
                    Require((entry.Attributes & (FileAttributes.Offline | FileAttributes.ReparsePoint)) == 0);
                    if (entry is DirectoryInfo)
                    {
                        if (area == "managed") throw new InvalidDataException();
                        Scan(entry.FullName, area, depth + 1);
                        continue;
                    }
                    using var file = BackupContentReader.OpenStableFile(entry.FullName);
                    var id = LocalBackupFile.Identify(file.SafeFileHandle, entry.FullName);
                    bool proven = false;
                    if (area == "managed")
                    {
                        observed.Add(name);
                        if (archive.TryGetValue(name, out var item))
                        {
                            role = "archive";
                            operation = item.Receipt?.Operation;
                            Require(item.Identity == id && item.Size == file.Length);
                        }
                        else if (entry.FullName == StatePath)
                        {
                            role = "index";
                            Require(id == state.Self);
                            proven = true;
                        }
                        else if (entry.FullName == Intent || entry.FullName == Confirmation || entry.FullName == Original)
                        {
                            role = "migration";
                            operation = state.Migration;
                        }
                        else if (name.EndsWith(".lock", StringComparison.Ordinal)) role = "lock";
                        else if (name.EndsWith(".next", StringComparison.Ordinal)) role = "temporary";
                        else if (name.EndsWith(".removed", StringComparison.Ordinal))
                        {
                            role = "removal";
                            if (name.StartsWith(".managed-", StringComparison.Ordinal) &&
                                Guid.TryParseExact(Path.GetFileNameWithoutExtension(name)[9..], "N", out var removed))
                                operation = removed;
                        }
                        if (name.StartsWith(".radimhub-v2-", StringComparison.Ordinal) &&
                            name.Length > 46 && name[45] == '.' && Guid.TryParseExact(name.AsSpan(13, 32), "N", out var op))
                        {
                            operation = op;
                            var phase = Path.GetExtension(name);
                            role = state.Capture?.Operation == op ? "active" : state.Open.Any(u => u.Operation == op) ? "held" :
                                phase == ".archive" ? "unreferenced-staging" : "unclassified";
                            if (operations.TryGetValue(op, out var published))
                            {
                                role = "publication";
                                if (phase is ".intent" or ".complete")
                                {
                                    Require(BackupFiles.ReadReceipt(directory, op, phase == ".complete") ==
                                        published.Receipt! with { Completed = phase == ".complete" });
                                    proven = true;
                                }
                            }
                        }
                    }
                    else if (area == "external")
                    {
                        var mirror = state.Backups.SingleOrDefault(b => b.Name == name &&
                            b.External?.Destination == DirectoryIdentity(directory))?.External;
                        if (mirror != null)
                        {
                            operation = mirror.Operation;
                            role = "mirror";
                            if (mirror.Receipt != null) Require(mirror.Receipt.Identity == id && mirror.Receipt.Length == file.Length);
                        }
                    }
                    rows.Add(new(area, role, operation, id, file.Length, proven));
                }
                catch (Exception ex) when (Operational(ex))
                {
                    rows.Add(new(area, role, operation, null, null, false));
                }
            }
        }
    }
}
