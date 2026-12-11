using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace BackupV2;

internal enum RecoveryPoint { BeforeIntent, IntentFlushed, IntentStored, BeforeOldMove, OldMoved, OldStored,
    BeforeNewMove, NewMoved, NewStored, LiveVerified, Confirmed, BeforeRollback }
internal enum RecoveryOutcome { NoIntent, Committed, RolledBack, Blocked }
internal enum JournalState { Intent, OldMoved, NewMoved, Complete, RolledBack }
internal sealed record CollectionRevision(FileIdentity Identity, string Digest);
internal sealed record CollectionJournal(int Version, Guid Operation, CollectionRevision Original,
    CollectionRevision Candidate, JournalState State);

internal sealed class CollectionRecovery(string root, Guid operation)
{
    internal const string Marker = "sandbox.marker";
    internal const string Live = "live", Stage = "candidate", Backup = "protection";
    internal const string Journal = "journal.json", Pending = "journal.pending", Plan = "plan.json", Lock = "restore.lock";
    private const int FileLimit = 4096;

    public RecoveryOutcome Apply(Action<RecoveryPoint> checkpoint)
    {
        using var rootLease = WindowsHandle.HoldDirectory(root);
        using var lease = Enter();
        if (Exists(PathOf(Journal)) || Exists(PathOf(Pending)))
            return RecoveryOutcome.Blocked;

        var plan = Read(Plan);
        var original = Revision(Live);
        var candidate = Revision(Stage);
        if (plan.State != JournalState.Intent || original != plan.Original || candidate != plan.Candidate || Revision(Backup) is not null)
            return RecoveryOutcome.Blocked;
        if (original!.Identity.Volume != candidate!.Identity.Volume || new DriveInfo(Path.GetPathRoot(root)!).AvailableFreeSpace < FileLimit)
            return RecoveryOutcome.Blocked;

        checkpoint(RecoveryPoint.BeforeIntent);
        Write(plan, () => checkpoint(RecoveryPoint.IntentFlushed));
        checkpoint(RecoveryPoint.IntentStored);
        checkpoint(RecoveryPoint.BeforeOldMove);
        Directory.Move(PathOf(Live), PathOf(Backup));
        checkpoint(RecoveryPoint.OldMoved);
        Container.Require(Revision(Backup) == plan.Original && Revision(Live) is null && Revision(Stage) == plan.Candidate,
            "The original rename or candidate could not be verified.");
        Write(plan with { State = JournalState.OldMoved });
        checkpoint(RecoveryPoint.OldStored);
        checkpoint(RecoveryPoint.BeforeNewMove);
        Directory.Move(PathOf(Stage), PathOf(Live));
        checkpoint(RecoveryPoint.NewMoved);
        Write(plan with { State = JournalState.NewMoved });
        checkpoint(RecoveryPoint.NewStored);
        Container.Require(Revision(Live) == plan.Candidate && Revision(Backup) == plan.Original && Revision(Stage) is null,
            "The new collection or its protection copy could not be verified.");
        checkpoint(RecoveryPoint.LiveVerified);
        Write(plan with { State = JournalState.Complete });
        checkpoint(RecoveryPoint.Confirmed);
        return RecoveryOutcome.Committed;
    }

    public RecoveryOutcome Recover(Action<RecoveryPoint> checkpoint)
    {
        using var rootLease = WindowsHandle.HoldDirectory(root);
        using var lease = Enter();
        // A staged journal that did not publish is evidence of an unresolved state.
        if (Exists(PathOf(Pending)))
            return RecoveryOutcome.Blocked;
        if (!Exists(PathOf(Journal)))
            return RecoveryOutcome.NoIntent;
        var journal = Read(Journal);
        var live = Revision(Live);
        var staged = Revision(Stage);
        var original = Revision(Backup);
        if (staged is not null && staged != journal.Candidate || original is not null && original != journal.Original)
            return RecoveryOutcome.Blocked;

        if (live == journal.Candidate && staged is null && original == journal.Original &&
            journal.State is JournalState.OldMoved or JournalState.NewMoved or JournalState.Complete)
        {
            if (journal.State != JournalState.Complete)
                Write(journal with { State = JournalState.Complete });
            return RecoveryOutcome.Committed;
        }

        if (journal.State is JournalState.Intent or JournalState.OldMoved or JournalState.RolledBack)
        {
            if (live is null && original == journal.Original && journal.State != JournalState.RolledBack)
            {
                checkpoint(RecoveryPoint.BeforeRollback);
                Directory.Move(PathOf(Backup), PathOf(Live));
                live = Revision(Live);
                original = Revision(Backup);
            }
            if (live == journal.Original && original is null)
            {
                if (journal.State != JournalState.RolledBack)
                    Write(journal with { State = JournalState.RolledBack });
                return RecoveryOutcome.RolledBack;
            }
        }
        return RecoveryOutcome.Blocked;
    }

    internal CollectionRevision? Revision(string name)
    {
        string path = PathOf(name);
        if (!Exists(path))
            return null;
        using var directory = WindowsHandle.HoldDirectory(path);
        string[] names = Directory.GetFileSystemEntries(path).Select(file => Path.GetFileName(file)!).Order().ToArray();
        Container.Require(names.SequenceEqual(new[] { "index.txt", "notes.txt" }), "Unexpected collection members.");
        string notes = Path.Combine(path, "notes.txt"), index = Path.Combine(path, "index.txt");
        string digest = Convert.ToHexStringLower(SHA256.HashData(ReadSmall(notes)));
        Container.Require(Encoding.ASCII.GetString(ReadSmall(index)) == digest, "Invalid synthetic collection index.");
        return new(WindowsHandle.Inspect(directory, path, directory: true), digest);
    }

    private CollectionJournal Read(string filename)
    {
        var record = JsonSerializer.Deserialize<CollectionJournal>(ReadSmall(PathOf(filename)), Manifest.Json);
        Container.Require(record is { Version: 1, Original: not null, Candidate: not null } && record.Operation == operation
            && Enum.IsDefined(record.State) && record.Original != record.Candidate
            && ValidDigest(record.Original.Digest) && ValidDigest(record.Candidate.Digest), "Invalid journal record.");
        return record!;
    }

    private static bool ValidDigest(string? hash) => hash is { Length: 64 } && hash.All(char.IsAsciiHexDigitLower);

    private FileStream Enter()
    {
        OwnedStage.RejectReparseAncestors(root);
        Container.Require(Encoding.ASCII.GetString(ReadSmall(PathOf(Marker))) == operation.ToString("N"),
            "Missing collection qualification marker.");
        string path = PathOf(Lock);
        if (Exists(path))
            OwnedStage.RejectReparseAncestors(path);
        return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
    }

    private void Write(CollectionJournal record, Action? staged = null)
    {
        string pending = PathOf(Pending);
        using (var file = new FileStream(pending, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
            JsonSerializer.Serialize(file, record, Manifest.Json);
            file.Flush(flushToDisk: true);
        }
        staged?.Invoke();
        File.Move(pending, PathOf(Journal), overwrite: true);
    }

    private static byte[] ReadSmall(string path)
    {
        OwnedStage.RejectReparseAncestors(path);
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        _ = WindowsHandle.Inspect(file.SafeFileHandle, path);
        Container.Require(file.Length is > 0 and <= FileLimit, "Invalid experiment document size.");
        byte[] bytes = new byte[(int)file.Length];
        file.ReadExactly(bytes);
        return bytes;
    }

    private static bool Exists(string path)
    {
        try { _ = File.GetAttributes(path); return true; }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException) { return false; }
    }

    private string PathOf(string name) => Path.Combine(root, name);
}
