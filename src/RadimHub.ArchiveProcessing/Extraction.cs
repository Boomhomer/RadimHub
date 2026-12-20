using System.Diagnostics;
namespace RadimHub.ArchiveProcessing;

public interface IArchiveJob
{
    string Target { get; }
    Result Run(Action<Update>? progress = null, CancellationToken token = default);
}

public sealed record Batch(Outcome Status, ImmutableArray<Result> Jobs)
{
    public static Batch Run(IEnumerable<IArchiveJob> plans, Action<int,Update>? progress = null,
        CancellationToken token = default)
    {
        var jobs = plans.ToImmutableArray();
        var results = ImmutableArray.CreateBuilder<Result>();
        for (int i = 0; i < jobs.Length; i++)
        {
            var job = jobs[i];
            results.Add(token.IsCancellationRequested
                ? new(Outcome.Cancelled,job.Target,0,0,0,TimeSpan.Zero,Problem.Cancelled)
                : job.Run(u => progress?.Invoke(i,u),token));
        }
        var states = results.Select(r => r.Status).Distinct().ToArray();
        return new(states.Length switch { 0 => Outcome.Skipped, 1 => states[0], _ => Outcome.Partial },
            results.ToImmutable());
    }
}

public sealed class Extraction : IArchiveJob
{
    private readonly ZipSession session;
    private readonly Native.Identity parent;
    public string Target { get; }
    public bool Skip { get; }
    public ImmutableArray<Member> Selection { get; }
    public long RequiredBytes { get; }
    public long OutputBytes { get; }
    public Guid Id { get; } = Guid.NewGuid();

    public static Extraction Plan(ZipSession session, string? target = null, IEnumerable<int>? ids = null,
        Conflict conflict = Conflict.Reject) =>
        new(session,target,ids,conflict,new(StringComparer.OrdinalIgnoreCase));

    public static Extraction Plan(ZipSession session, string? target, IEnumerable<int>? ids,
        Conflict conflict, HashSet<string> reserved) =>
        new(session,target,ids,conflict,reserved);

    public static ImmutableArray<Extraction> PlanMany(IEnumerable<ZipSession> sessions,
        string? parent = null, Conflict conflict = Conflict.Reject)
    {
        var reserved = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var all = sessions.ToArray();
        var plans = all.Select(s => new Extraction(s,parent == null ? null :
            Path.Combine(parent,Path.GetFileNameWithoutExtension(s.Path)),null,conflict,reserved)).ToImmutableArray();
        foreach (var p in plans)
            Require(!all.Any(s => Within(s.Path.Normalize(),p.Target.Normalize())),p.Target,Problem.Conflict);
        return plans;
    }

    private Extraction(ZipSession source, string? target, IEnumerable<int>? ids, Conflict conflict,
        HashSet<string> reserved)
    {
        session = source;
        var entries = source.Entries;
        if (ids == null) Selection = entries;
        else
        {
            var chosen = new HashSet<int>();
            var directories = new HashSet<string>(StringComparer.Ordinal);
            foreach (int i in ids)
            {
                Require((uint)i < entries.Length && chosen.Add(i),"Unknown or duplicate ID.",Problem.Conflict);
                if (entries[i].Directory) directories.Add(entries[i].Name);
            }
            Require(chosen.Count > 0,"Empty selection.",Problem.Conflict);
            bool Selected(Member entry)
            {
                if (chosen.Contains(entry.Id)) return true;
                for (int p = entry.Name.IndexOf('/'); p >= 0; p = entry.Name.IndexOf('/',p+1))
                    if (directories.Contains(entry.Name[..p])) return true;
                return false;
            }
            Selection = entries.Where(Selected).ToImmutableArray();
        }
        string full = Absolute(target ?? Path.Combine(Path.GetDirectoryName(source.Path)!,
            Path.GetFileNameWithoutExtension(source.Path)));
        Require(!Within(source.Path.Normalize(),full.Normalize()),full,Problem.Conflict);
        using var hold = Native.HoldParent(full);
        Native.RequireInsensitive(hold.Leaf);
        parent = hold.Id;
        Target = Targets.Choose(full,conflict,reserved,out bool skip);
        Skip = skip;
        var dirs = new HashSet<string>(StringComparer.Ordinal);
        long bytes = 0, required = 65536;
        foreach (var e in Selection)
        {
            Budget(Math.Max(Target.Length,Path.GetDirectoryName(Target)!.Length+60)+1+e.Name.Length < 32000);
            if (e.Directory) dirs.Add(e.Name);
            for (int p = e.Name.IndexOf('/'); p >= 0; p = e.Name.IndexOf('/',p+1))
                dirs.Add(e.Name[..p]);
            bytes = checked(bytes + e.Size);
            required = checked(required + e.Size + 65536);
        }
        OutputBytes = bytes;
        RequiredBytes = checked(required + 65536L*dirs.Count);
    }

    public Result Run(Action<Update>? progress = null, CancellationToken token = default) =>
        Execute(progress,token,null,null,null,null);

    public Result RunWithReceipts(Action<StageReceipt> record, Action<Update>? progress = null,
        CancellationToken token = default) => Execute(progress,token,record,null,null,null);

    public Result RunWithRecovery(RecoveryStore recovery, Action<Update>? progress = null,
        CancellationToken token = default) => Execute(progress,token,null,null,recovery,null);

    public static void CleanupAbandoned(IEnumerable<StageReceipt> trustedReceipts) => Stage.Recover(trustedReceipts);

    internal Result Execute(Action<Update>? progress, CancellationToken token, Action<StageReceipt>? record,
        long? available, RecoveryStore? recovery = null, Action<string>? phaseHook = null)
    {
        var watch = Stopwatch.StartNew();
        try
        {
            token.ThrowIfCancellationRequested();
            if (Skip) return new(Outcome.Skipped,Target,0,0,0,watch.Elapsed,Problem.Conflict);
            using var hold = Native.HoldParent(Target);
            Require(hold.Id == parent,Target,Problem.Conflict);
            Native.RequireInsensitive(hold.Leaf);
            Targets.CheckNew(Target);
            long free = available ?? new DriveInfo(Path.GetPathRoot(Target)!).AvailableFreeSpace;
            Require(free >= RequiredBytes,"Insufficient space.",Problem.Io);
            RecoveryStore.JournalWriter? writer = null;
            Stage? stage = null;
            stage = new Stage(
                Target,
                hold.Leaf,
                receipt =>
                {
                    writer?.RecordNode(receipt);
                    record?.Invoke(receipt);
                },
                beforeCreate: (rel, dir) => writer?.RecordIntent(rel, dir),
                nodeHook: phaseHook);
            bool journalCreated = false;
            try
            {
                if (recovery != null)
                {
                    writer = recovery.Begin(stage.Operation, session.Path, stage.Root, Target, hold.Id);
                    journalCreated = true;
                }
                stage.Start();
                writer?.RecordState("Staging");
                var result = session.Read(Selection,stage.Open,Phase.Extract,progress,token);
                Require(result.Bytes == OutputBytes && result.Entries == Selection.Length,"Selection incomplete.");
                token.ThrowIfCancellationRequested();
                try
                {
                    stage.Publish(token,
                        () => progress?.Invoke(new(Phase.Publish,result.Bytes,result.Entries)),
                        beforeRename: () =>
                        {
                            writer?.RecordState("Publishing");
                            phaseHook?.Invoke("beforeRename");
                        },
                        afterRename: () =>
                        {
                            writer?.RecordState("PublishedAclPending");
                            phaseHook?.Invoke("afterRename");
                        });
                }
                catch (Exception ex) when (stage.Published)
                {
                    return new(Outcome.Partial,Target,Selection.Sum(e => e.Packed),result.Bytes,
                        result.Entries,watch.Elapsed,Problem.Io,"Publikováno s nedokončeným zotavením přístupových práv: " + ex.Message);
                }

                writer?.Dispose();
                writer = null;
                if (recovery != null && journalCreated)
                {
                    try
                    {
                        phaseHook?.Invoke("beforeJournalRemove");
                        recovery.Remove(stage.Operation);
                        journalCreated = false;
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        // Never report an already-published output as failed or missing due to journal removal failure (AT-C-RV-04).
                        return new(Outcome.Partial,Target,Selection.Sum(e => e.Packed),result.Bytes,
                            result.Entries,watch.Elapsed,Problem.Io,"Publikováno, ale nepodařilo se odstranit záznam zotavení: " + ex.Message);
                    }
                }
                return new(Outcome.Completed,Target,Selection.Sum(e => e.Packed),result.Bytes,
                    result.Entries,watch.Elapsed);
            }
            finally
            {
                writer?.Dispose();
                bool cleanupOk = false;
                try { stage.Finish(); cleanupOk = true; }
                finally
                {
                    if (cleanupOk && !stage.Published && recovery != null && journalCreated)
                        try { recovery.Remove(stage.Operation); } catch { }
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or OperationCanceledException
            or ArgumentException or ObjectDisposedException or InvalidDataException)
        { return Failure(ex,Target,watch.Elapsed); }
    }
}
