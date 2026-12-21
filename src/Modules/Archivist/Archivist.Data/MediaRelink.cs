namespace RadimHub.Archivist;

/// <summary>How a moved image was recognised.</summary>
public enum RelinkMatch { Content, Name }

/// <summary>One broken link and the only file under the media root that can be meant by it.</summary>
public sealed record RelinkFix(MediaSlot Slot, string OldPath, string NewPath, RelinkMatch Match);

/// <summary>
/// Heritage 1.2.0 RV-09: the unambiguous repairs of broken image links, planned from a <see cref="Concordance"/> over a complete
/// <see cref="DiskInventory"/> of the media root and its subfolders. It reads nothing itself and never touches a file: a repair
/// only stores the new relative path. A file with the same content wins; a file name alone is enough only when no other file
/// under the root has that name. Several candidates, a candidate that is already linked or one that two links would share are
/// never guessed and are left for the manual choice.
/// </summary>
public sealed class MediaRelinkPlan
{
    private MediaRelinkPlan(IReadOnlyList<RelinkFix> fixes, int notFound, int ambiguous, int taken) => (Fixes, NotFound, Ambiguous, Taken) = (fixes, notFound, ambiguous, taken);

    public IReadOnlyList<RelinkFix> Fixes { get; }
    /// <summary>Broken links without any candidate.</summary>
    public int NotFound { get; }
    /// <summary>Several candidates, or one candidate wanted by several broken links.</summary>
    public int Ambiguous { get; }
    /// <summary>The only candidate is already linked to another image or is no known image.</summary>
    public int Taken { get; }
    public int Broken => Fixes.Count + NotFound + Ambiguous + Taken;

    public static MediaRelinkPlan From(Concordance concordance)
    {
        var free = concordance.OrphanFiles.ToHashSet(StringComparer.Ordinal);
        var picks = new List<RelinkFix>();
        int notFound = 0, ambiguous = 0, taken = 0;
        // The page that mirrors the front of a document follows the front; it is no link of its own.
        foreach (var result in concordance.Slots.Where(s => s.Disk is "absent" or "invalid" && !s.Slot.IsMainDocumentMirror))
        {
            string[] content = Candidates(result, "sameContent:"), name = Candidates(result, "sameName:");
            var (pick, match) = content.Length > 0 ? (content.Length == 1 ? content[0] : null, RelinkMatch.Content) : (name.Length == 1 ? name[0] : null, RelinkMatch.Name);
            if (content.Length + name.Length == 0) notFound++;
            else if (pick == null) ambiguous++;
            else if (!free.Contains(pick)) taken++;
            else picks.Add(new(result.Slot, result.Slot.Path, pick, match));
        }
        var shared = picks.GroupBy(p => p.NewPath, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).SelectMany(g => g).ToHashSet();
        return new([.. picks.Where(p => !shared.Contains(p))], notFound, ambiguous + shared.Count, taken);

        static string[] Candidates(SlotResult result, string kind) =>
            [.. result.Hints.Where(h => h.StartsWith(kind, StringComparison.Ordinal)).Select(h => h[kind.Length..]).Distinct(StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>
    /// Stores the new paths in one change. A link that changed since the plan was made is left as it is.
    /// The original name stays; only the path and the file name follow the file.
    /// </summary>
    /// <returns>The number of links repaired.</returns>
    public int Apply(NativeCatalog catalog, DateTimeOffset now)
    {
        var current = MediaSlot.Declared(catalog).ToLookup(s => (s.RecordId, s.Role));
        int done = 0;
        foreach (var fix in Fixes)
        {
            if (current[(fix.Slot.RecordId, fix.Slot.Role)].FirstOrDefault(s => !s.IsMainDocumentMirror) is not { } slot || slot.Path != fix.OldPath) continue;
            string file = fix.NewPath[(fix.NewPath.LastIndexOf('/') + 1)..];
            catalog.SetSlotImage(fix.Slot.RecordId, fix.Slot.Role, fix.NewPath, file, slot.OriginalName.Length > 0 ? slot.OriginalName : file, now);
            done++;
        }
        return done;
    }
}
