using RadimHub.FileNaming;

namespace RadimHub.Modules.ImageConverter;

/// <summary>The state of one file of a rename plan or of its execution.</summary>
internal enum RenameState { Unchanged, Ready, Blocked, Renamed, Skipped, Failed }

/// <summary>Length and times of a file when it was planned; a different value means the file changed after the plan.</summary>
internal readonly record struct RenameIdentity(long Length, DateTime WriteUtc, DateTime CreationUtc)
{
    internal static RenameIdentity Of(FileInfo file) => new(file.Length, file.LastWriteTimeUtc, file.CreationTimeUtc);
}

/// <summary>One file of a rename: the original, the planned and (after the execution) the actual path.</summary>
internal sealed record RenameEntry(int Ordinal, string Source, string Target, RenameState State, string Message)
{
    internal RenameIdentity? Identity { get; init; }
    /// <summary>Where the file is after the execution (null when it was not touched: the source).</summary>
    internal string? Actual { get; init; }
    internal string Path => Actual ?? Source;
}

/// <summary>A complete rename plan: the rule, its date and an entry for every file in the order of the list.</summary>
internal sealed record RenamePlan(FileRenameRule Rule, DateOnly Date, IReadOnlyList<RenameEntry> Entries)
{
    internal int Ready => Entries.Count(e => e.State == RenameState.Ready);
    internal int Blocked => Entries.Count(e => e.State == RenameState.Blocked);
    internal int Unchanged => Entries.Count(e => e.State == RenameState.Unchanged);

    /// <summary>True when <paramref name="other"/> plans the same moves of the same unchanged files.</summary>
    internal bool SameAs(RenamePlan other) => Entries.Count == other.Entries.Count && Entries.Zip(other.Entries).All(pair =>
        pair.First.Source == pair.Second.Source && pair.First.Target == pair.Second.Target && pair.First.State == pair.Second.State &&
        pair.First.Identity == pair.Second.Identity);
}

/// <summary>
/// Rename without conversion (IC-E3, RH-025): the names come from <see cref="FileRenameRule"/> of FileNaming, the files stay
/// in their folders and their content and extension never change. The plan is complete before anything is written: a name
/// that two files would get, an existing file (never replaced), a missing source, a link and an invalid name block the
/// files concerned. The execution checks every file against its plan, moves without replacing, orders chains so that a
/// name is free before it is used and breaks cycles (A↔B) with a unique temporary name in the same folder, which it always
/// tries to undo. The operation is not atomic: every file has its own result and the actual path on the disk.
/// </summary>
internal static class PrismRenamer
{
    internal const string TempPrefix = "~prism-rename-";
    private static readonly StringComparer Key = StringComparer.OrdinalIgnoreCase;

    /// <summary>The plan of <paramref name="paths"/> in their order (the position is the sequence number of the rule).</summary>
    internal static RenamePlan Plan(IReadOnlyList<string> paths, FileRenameRule rule, DateOnly date)
    {
        ArgumentNullException.ThrowIfNull(paths); ArgumentNullException.ThrowIfNull(rule);
        var entries = new RenameEntry[paths.Count];
        string? problem = rule.Problem();
        for (int i = 0; i < paths.Count; i++) entries[i] = PlanOne(i, paths[i], rule, date, problem);
        // The same new name for several files: none of them is renamed, a guess would decide which keeps its content.
        foreach (var group in entries.Where(e => e.State is RenameState.Ready or RenameState.Unchanged).GroupBy(e => e.Target, Key).Where(g => g.Count() > 1))
            foreach (var entry in group.Where(e => e.State == RenameState.Ready))
                entries[entry.Ordinal] = entry with { State = RenameState.Blocked, Message = $"Stejný nový název by dostalo {group.Count()} souborů. Použijte {{Counter}} nebo {{Name}}." };
        // An existing target that does not leave: never replaced. A blocked file stays, so its name can block another file.
        bool changed = true;
        while (changed)
        {
            changed = false;
            var leaving = entries.Where(e => e.State == RenameState.Ready).Select(e => e.Source).ToHashSet(Key);
            foreach (var entry in entries.Where(e => e.State == RenameState.Ready))
            {
                if (Key.Equals(entry.Target, entry.Source) || leaving.Contains(entry.Target) || !Exists(entry.Target)) continue;
                entries[entry.Ordinal] = entry with { State = RenameState.Blocked, Message = "Soubor s novým názvem už existuje a nepřepíše se." };
                changed = true;
            }
        }
        return new(rule, date, entries);
    }

    private static RenameEntry PlanOne(int ordinal, string path, FileRenameRule rule, DateOnly date, string? problem)
    {
        RenameEntry Blocked(string message, string? target = null) => new(ordinal, path, target ?? path, RenameState.Blocked, message);
        if (problem is not null) return Blocked(problem);
        FileInfo file;
        try
        {
            file = new FileInfo(path);
            if (!file.Exists) return Blocked("Soubor neexistuje nebo není dostupný.");
            if (file.Attributes.HasFlag(FileAttributes.ReparsePoint) || file.LinkTarget is not null)
                return Blocked("Symbolický odkaz ani jiný bod znovuzpracování se nepřejmenovává.");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        { return Blocked("Soubor nelze ověřit: " + e.Message); }
        string target;
        try { target = System.IO.Path.Combine(file.DirectoryName!, rule.NewName(file.Name, ordinal, date)); }
        catch (FileNameTemplateException e) { return Blocked(e.Message); }
        var identity = RenameIdentity.Of(file);
        if (target == path) return new(ordinal, path, target, RenameState.Unchanged, "Název se nemění.") { Identity = identity };
        return new(ordinal, path, target, RenameState.Ready, Key.Equals(target, path) ? "Změní se jen velikost písmen." : "")
        { Identity = identity };
    }

    private static bool Exists(string path) => File.Exists(path) || Directory.Exists(path);

    /// <summary>
    /// Renames the ready files of <paramref name="plan"/>. A cancellation stops before the next file; a file under a
    /// temporary name is always finished or returned first. Returns every entry with its result and actual path.
    /// </summary>
    internal static IReadOnlyList<RenameEntry> Execute(RenamePlan plan, CancellationToken token = default, Action<int>? progress = null)
    {
        ArgumentNullException.ThrowIfNull(plan);
        var results = plan.Entries.ToArray();
        // The pending files by where they are now; an entry waits while its new name still belongs to another pending file.
        var pending = new Dictionary<string, RenameEntry>(Key);
        foreach (var entry in results.Where(e => e.State == RenameState.Ready)) pending[entry.Source] = entry;
        var parked = new Dictionary<int, string>();
        int done = 0;
        while (pending.Count > 0)
        {
            bool moved = false;
            foreach (var entry in pending.Values.OrderBy(e => e.Ordinal).ToArray())
            {
                // A cancellation first finishes the cycle of a parked file, so nothing is left under a temporary name.
                if (parked.Count == 0 && token.IsCancellationRequested) continue;
                string current = parked.GetValueOrDefault(entry.Ordinal) ?? entry.Source;
                if (pending.TryGetValue(entry.Target, out var holder) && holder.Ordinal != entry.Ordinal) continue;
                pending.Remove(current);
                results[entry.Ordinal] = Move(entry, current, parked.ContainsKey(entry.Ordinal));
                parked.Remove(entry.Ordinal);
                moved = true;
                progress?.Invoke(++done);
            }
            if (moved) continue;
            if (token.IsCancellationRequested && parked.Count == 0)
            {
                foreach (var entry in pending.Values) results[entry.Ordinal] = entry with { State = RenameState.Skipped, Message = "Zrušeno před přejmenováním." };
                break;
            }
            // Only cycles remain (or chains into them): one file of the first cycle steps aside under a temporary name.
            var first = pending.Values.Where(e => !parked.ContainsKey(e.Ordinal)).OrderBy(e => e.Ordinal).First();
            string temp = TempName(first.Source);
            if (Check(first, first.Source) is { } changed)
            {
                pending.Remove(first.Source); results[first.Ordinal] = changed; progress?.Invoke(++done); continue;
            }
            try { File.Move(first.Source, temp, overwrite: false); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                pending.Remove(first.Source);
                results[first.Ordinal] = first with { State = RenameState.Failed, Message = "Soubor nelze dočasně přejmenovat: " + e.Message };
                progress?.Invoke(++done);
                continue;
            }
            pending.Remove(first.Source);
            pending[temp] = first;
            parked[first.Ordinal] = temp;
        }
        return results;
    }

    /// <summary>A new unique name in the folder of <paramref name="path"/>, never an existing one.</summary>
    private static string TempName(string path)
    {
        string folder = System.IO.Path.GetDirectoryName(path)!;
        string candidate;
        do candidate = System.IO.Path.Combine(folder, TempPrefix + Guid.NewGuid().ToString("N")[..12] + System.IO.Path.GetExtension(path));
        while (Exists(candidate));
        return candidate;
    }

    /// <summary>The entry as skipped when the file is not the planned one any more; null when it is.</summary>
    private static RenameEntry? Check(RenameEntry entry, string current)
    {
        try
        {
            var file = new FileInfo(current);
            if (!file.Exists) return entry with { State = RenameState.Skipped, Message = "Soubor od plánu zmizel nebo byl přesunut." };
            if (file.Attributes.HasFlag(FileAttributes.ReparsePoint) || RenameIdentity.Of(file) != entry.Identity)
                return entry with { State = RenameState.Skipped, Message = "Soubor se od plánu změnil; nepřejmenoval se." };
            return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        { return entry with { State = RenameState.Skipped, Message = "Soubor nelze ověřit: " + e.Message }; }
    }

    private static RenameEntry Move(RenameEntry entry, string current, bool parked)
    {
        if (!parked && Check(entry, current) is { } changed) return changed;
        bool caseOnly = Key.Equals(entry.Target, entry.Source);
        string? failure = null;
        if (!caseOnly && Exists(entry.Target)) failure = "Soubor s novým názvem existuje (vznikl po plánu, nebo se soubor s tímto názvem nepřejmenoval) a nepřepíše se.";
        else
        {
            try
            {
                File.Move(current, entry.Target, overwrite: false);
                return entry with { State = RenameState.Renamed, Message = caseOnly ? "Změněna velikost písmen." : "Přejmenováno.", Actual = entry.Target };
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { failure = "Přejmenování selhalo: " + e.Message; }
        }
        if (!parked) return entry with { State = RenameState.Failed, Message = failure };
        // A parked file goes back to its original name when that is still free; otherwise it stays under the temporary one.
        if (!Exists(entry.Source))
        {
            try
            {
                File.Move(current, entry.Source, overwrite: false);
                return entry with { State = RenameState.Failed, Message = failure + " Soubor zůstal pod původním názvem." };
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { failure += " Návrat původního názvu selhal: " + e.Message; }
        }
        return entry with
        {
            State = RenameState.Failed, Actual = current,
            Message = failure + $" Soubor zůstal pod dočasným názvem {System.IO.Path.GetFileName(current)}; přejmenujte ho ručně."
        };
    }
}
