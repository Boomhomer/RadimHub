using System.Collections.Immutable;

namespace RadimHub.ImageProcessing;

/// <summary>
/// Process-wide reservations of planned output names. A reservation only tells other operations of this process that a
/// name is promised to a running batch; publication still uses no-replace renames and identity checks, so a reservation
/// never replaces the check on disk. Keys are full paths compared case-insensitively, as on the supported NTFS targets.
/// </summary>
internal static class OutputReservations
{
    private static readonly object Gate = new();
    private static readonly Dictionary<string, object> Owners = new(StringComparer.OrdinalIgnoreCase);

    internal static bool TryReserve(string path, object owner)
    {
        lock (Gate)
        {
            if (Owners.TryGetValue(path, out var current)) return ReferenceEquals(current, owner);
            Owners.Add(path, owner);
            return true;
        }
    }

    internal static bool ReservedByOther(string path, object owner)
    {
        lock (Gate) return Owners.TryGetValue(path, out var current) && !ReferenceEquals(current, owner);
    }

    internal static void Release(object owner)
    {
        lock (Gate)
            foreach (string key in Owners.Where(pair => ReferenceEquals(pair.Value, owner)).Select(pair => pair.Key).ToArray())
                Owners.Remove(key);
    }

    internal static int CountForTest { get { lock (Gate) return Owners.Count; } }
}

/// <summary>Publication rule of one planned output after the collision decisions.</summary>
internal sealed class OutputDecision
{
    /// <summary>Skip, Number or Overwrite; Ask is resolved before publication or asks again for a late conflict.</summary>
    internal BatchCollisionPolicy Policy;
    /// <summary>Identity of the existing file the user approved to replace; a different file at publication is not replaced.</summary>
    internal StorageIdentity? ApprovedIdentity;
    /// <summary>Result decided while planning; the input is neither converted nor published.</summary>
    internal ImageBatchItemResult? Settled;
}

/// <summary>
/// Deterministic output planning before any conversion (IC-B F-01). Every input gets its own planned name in batch order;
/// conflicts with earlier inputs, existing files, sources and protected originals, and reservations of other operations
/// are found here. The result never depends on the order in which workers finish.
/// </summary>
internal static class OutputPlanner
{
    private const int MaxNumber = 100_000;

    internal sealed record Candidate(PlannedSource Source, BatchConflictKind Kind, StorageIdentity? Existing, int? OtherIndex);

    /// <summary>First pass: the conflicts of the requested names, in batch order. Nothing is reserved yet.</summary>
    internal static List<Candidate> FindConflicts(BatchPlan plan, CancellationToken token)
    {
        var conflicts = new List<Candidate>();
        var first = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var source in plan.Sources)
        {
            token.ThrowIfCancellationRequested();
            if (first.TryGetValue(source.OutputPath, out int earlier))
            {
                conflicts.Add(new(source, BatchConflictKind.BatchDuplicate, null, earlier));
                continue;
            }
            first.Add(source.OutputPath, source.Index);
            if (Occupied(plan, source.OutputPath) is { } found) conflicts.Add(new(source, found.Kind, found.Identity, null));
        }
        return conflicts;
    }

    internal static ImmutableArray<BatchConflictChoice> Allowed(BatchConflictKind kind) => kind == BatchConflictKind.ExistingTarget
        ? [BatchConflictChoice.Overwrite, BatchConflictChoice.Skip, BatchConflictChoice.Number]
        : [BatchConflictChoice.Number, BatchConflictChoice.Skip];

    /// <summary>
    /// Second pass: assigns and reserves the final names in batch order. <paramref name="choices"/> holds the user's
    /// decisions of the first pass by input index. A conflict that appears only now (for example a renumbered name of an
    /// earlier input) is numbered for Ask, so a decision can never be widened silently.
    /// </summary>
    internal static void Assign(BatchPlan plan, BatchCollisionPolicy policy, IReadOnlyDictionary<int, (BatchConflictChoice Choice, StorageIdentity? Identity)> choices,
        CancellationToken token, bool reserve = true, IDictionary<int, BatchConflictKind>? observed = null, Action<string>? beforeReserve = null)
    {
        // IC-E4: a preview (reserve: false) takes the same decisions without reserving any name, so it promises nothing to
        // the batch and blocks no other operation; the observed conflicts are reported by input index.
        var planned = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var owners = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var source in plan.Sources)
        {
            token.ThrowIfCancellationRequested();
            var decision = source.Decision;
            decision.Policy = policy == BatchCollisionPolicy.Ask ? BatchCollisionPolicy.Ask : policy;
            string target = source.OutputPath;
            BatchConflictKind? kind = null; StorageIdentity? existing = null; int? other = null;
            if (owners.TryGetValue(target, out int earlier)) { kind = BatchConflictKind.BatchDuplicate; other = earlier; }
            else if (Occupied(plan, target) is { } found) { kind = found.Kind; existing = found.Identity; }
            if (kind is { } seen) observed?.TryAdd(source.Index, seen);

            if (kind == BatchConflictKind.ExistingTarget && choices.TryGetValue(source.Index, out var approved) &&
                approved.Choice == BatchConflictChoice.Overwrite && approved.Identity != existing)
            {
                // The file shown in the question was replaced or changed before planning finished; it is not replaced.
                decision.Settled = new(source.Index, source.Path, source.OutputPath, BatchItemState.Skipped, null,
                    new(ImageErrorCode.Collision, "Cílový soubor se po zobrazení dotazu změnil; nebyl přepsán."));
                continue;
            }
            BatchConflictChoice? choice = kind switch
            {
                null => null,
                _ when choices.TryGetValue(source.Index, out var made) && Matches(made, kind.Value, existing) => made.Choice,
                _ => Default(policy, kind.Value)
            };
            switch (choice)
            {
                case null:
                    break;
                case BatchConflictChoice.Number:
                    target = NextFree(plan, target, planned, reserve);
                    decision.Policy = BatchCollisionPolicy.Number;
                    break;
                case BatchConflictChoice.Skip:
                    decision.Settled = Settle(source, kind!.Value, other);
                    break;
                case BatchConflictChoice.Overwrite when kind == BatchConflictKind.SourceTarget:
                    decision.Settled = new(source.Index, source.Path, source.OutputPath, BatchItemState.Failed, null,
                        new(ImageErrorCode.SourceDestinationConflict, "Cíl je zdrojem nebo chráněným originálem dávky; nebyl přepsán."));
                    break;
                case BatchConflictChoice.Overwrite:
                    decision.Policy = BatchCollisionPolicy.Overwrite;
                    // A replacement approved for one observed file never applies to a different file later.
                    decision.ApprovedIdentity = policy == BatchCollisionPolicy.Ask ? existing : null;
                    break;
            }
            if (decision.Settled is not null) continue;
            source.OutputPath = target;
            planned.Add(target);
            owners.TryAdd(target, source.Index);
            // A name another operation reserved meanwhile is never taken, not even by an authorized overwrite (IC-B5 P2-01):
            // the input is numbered and an approval given for the requested name does not apply to the new one.
            if (reserve) beforeReserve?.Invoke(target);
            if (reserve && !OutputReservations.TryReserve(target, plan.Owner))
            {
                // IC-F: Skip skips a name reserved meanwhile, exactly as when the reservation is seen before (never numbered).
                if (decision.Policy == BatchCollisionPolicy.Skip)
                {
                    planned.Remove(target);
                    if (owners.TryGetValue(target, out int owner) && owner == source.Index) owners.Remove(target);
                    decision.Settled = Settle(source, BatchConflictKind.ReservedByOtherOperation, null);
                    continue;
                }
                if (decision.Policy == BatchCollisionPolicy.Overwrite) { decision.Policy = BatchCollisionPolicy.Number; decision.ApprovedIdentity = null; }
                planned.Remove(target);
                target = NextFree(plan, target, planned);
                source.OutputPath = target; planned.Add(target); owners.TryAdd(target, source.Index);
                OutputReservations.TryReserve(target, plan.Owner);
            }
            plan.Planned.Add(target);
        }
    }

    private static bool Matches((BatchConflictChoice Choice, StorageIdentity? Identity) made, BatchConflictKind kind, StorageIdentity? existing) =>
        Allowed(kind).Contains(made.Choice) && (made.Choice != BatchConflictChoice.Overwrite || made.Identity == existing);

    /// <summary>Non-interactive rule of a policy; Ask falls back to numbering for conflicts nobody was asked about.</summary>
    private static BatchConflictChoice Default(BatchCollisionPolicy policy, BatchConflictKind kind) => policy switch
    {
        BatchCollisionPolicy.Skip => kind == BatchConflictKind.SourceTarget ? BatchConflictChoice.Overwrite : BatchConflictChoice.Skip,
        BatchCollisionPolicy.Overwrite => kind switch
        {
            BatchConflictKind.BatchDuplicate or BatchConflictKind.ReservedByOtherOperation => BatchConflictChoice.Number,
            BatchConflictKind.SpecialTarget => BatchConflictChoice.Skip,
            _ => BatchConflictChoice.Overwrite // A source target settles as a refused conflict, as before IC-B.
        },
        _ => BatchConflictChoice.Number
    };

    private static ImageBatchItemResult Settle(PlannedSource source, BatchConflictKind kind, int? other) =>
        new(source.Index, source.Path, source.OutputPath, BatchItemState.Skipped, null, new(
            kind == BatchConflictKind.SourceTarget ? ImageErrorCode.SourceDestinationConflict : ImageErrorCode.Collision, kind switch
        {
            BatchConflictKind.BatchDuplicate => $"Stejný výstup jako položka č. {other + 1} této dávky; výsledkem je jen její soubor.",
            BatchConflictKind.SpecialTarget => "Cíl je adresář nebo reparse odkaz; nebyl přepsán.",
            BatchConflictKind.ReservedByOtherOperation => "Cíl je rezervován jinou běžící operací; nebyl přepsán.",
            BatchConflictKind.SourceTarget => "Cíl je zdrojem nebo chráněným originálem dávky; nebyl přepsán.",
            _ => "Cíl již existuje; nebyl přepsán."
        }));

    internal readonly record struct Found(BatchConflictKind Kind, StorageIdentity? Identity);

    /// <summary>
    /// What occupies a planned name: a source or protected original first (it is refused, never numbered silently), then a
    /// reservation of another running operation, which wins over a file on disk so that no overwrite can take it, then the
    /// file system entry.
    /// </summary>
    private static Found? Occupied(BatchPlan plan, string path)
    {
        var found = Probe(plan, path);
        if (found?.Kind == BatchConflictKind.SourceTarget) return found;
        return OutputReservations.ReservedByOther(path, plan.Owner) ? new(BatchConflictKind.ReservedByOtherOperation, null) : found;
    }

    /// <summary>What occupies a name on disk or in the batch's source set. Directories are not created.</summary>
    internal static Found? Probe(BatchPlan plan, string path)
    {
        if (plan.Paths.Contains(path)) return new(BatchConflictKind.SourceTarget, null);
        if (!BatchPublication.EntryExists(path)) return null;
        try
        {
            using var target = WindowsFileSafety.Open(path, WindowsFileSafety.Read, 7, 3, WindowsFileSafety.Backup | WindowsFileSafety.Reparse);
            var facts = WindowsFileSafety.Describe(target);
            var identity = facts.Identity(target);
            if (plan.Identities.Contains(identity)) return new(BatchConflictKind.SourceTarget, identity);
            if ((WindowsFileSafety.Attributes(target) & (FileAttributes.ReparsePoint | FileAttributes.Directory)) != 0)
                return new(BatchConflictKind.SpecialTarget, identity);
            return new(BatchConflictKind.ExistingTarget, identity);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Unreadable entries are treated as occupied and never replaced.
            return new(BatchConflictKind.SpecialTarget, null);
        }
    }

    /// <summary>Next "name (n).ext" that is free on disk, in the batch and in other operations' reservations.</summary>
    internal static string NextFree(BatchPlan plan, string requested, IReadOnlySet<string> planned, bool reserve = true)
    {
        string directory = Path.GetDirectoryName(requested)!;
        string stem = Path.GetFileNameWithoutExtension(requested), extension = Path.GetExtension(requested);
        for (int number = 1; number <= MaxNumber; number++)
        {
            string candidate = Path.Combine(directory, stem + " (" + number + ")" + extension);
            if (planned.Contains(candidate) || OutputReservations.ReservedByOther(candidate, plan.Owner) || Probe(plan, candidate) is not null) continue;
            if (!reserve || OutputReservations.TryReserve(candidate, plan.Owner)) return candidate;
        }
        throw new ProcessingFailure(ImageErrorCode.ResourceLimit, "Vyčerpáno bezpečné číslování názvů.");
    }
}
