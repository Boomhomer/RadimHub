using System.Globalization;

namespace RadimHub.Modules.Memoir.Data;

/// <summary>Resolved target of an internal memoir:// link.</summary>
public sealed record ResolvedLink(
    bool Found,
    bool IsNote,
    Guid TargetId,
    MemoirNotebook? Notebook,
    MemoirPage? Page,
    MemoirNote? Note,
    PageState? State,
    string DisplayTitle,
    string Location);

/// <summary>Derived backlink pointing to a page (or to a note inside that page).</summary>
public sealed record BacklinkEntry(
    MemoirNotebook Notebook,
    MemoirPage SourcePage,
    MemoirNote LinkNote,
    Guid? TargetNoteId,
    string Context);

/// <summary>Result of restoring a page from Archive or Trash.</summary>
public sealed record RestorePageResult(
    MemoirNotebook TargetNotebook,
    MemoirPage RestoredPage,
    bool Relocated,
    bool Renamed,
    string Message);

/// <summary>
/// Knowledge management operations for Memoir 0.5.0 (MEM-KM): tags, internal &amp; backlinks, page duplication with ID
/// remapping, reversible archive/trash lifecycle and local page version snapshots.
/// </summary>
public static class MemoirKnowledge
{
    public static readonly TimeSpan AutoSnapshotInterval = TimeSpan.FromMinutes(10);

    // ---- Tags ------------------------------------------------------------------------------------------------------

    public static MemoirTag AddTag(MemoirDocument doc, string name, string color = "blue")
    {
        name = (name ?? "").Trim();
        if (name.Length == 0 || name.Length > MemoirTag.MaxName || name.Any(char.IsControl))
            throw new InvalidDataException("Název štítku musí mít 1 až 40 znaků.");
        if (!MemoirTag.Colors.Contains(color)) color = "blue";
        doc.Tags ??= [];
        if (doc.Tags.Count >= MemoirDocument.MaxTags)
            throw new InvalidDataException("Dosáhli jste maximálního počtu štítků.");
        if (doc.Tags.Any(t => string.Equals(t.Name.Trim(), name, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException($"Štítek „{name}“ už existuje.");
        var tag = new MemoirTag { Name = name, Color = color };
        doc.Tags.Add(tag);
        return tag;
    }

    public static bool RenameTag(MemoirDocument doc, Guid tagId, string newName, string? newColor = null)
    {
        MemoirTag? tag = doc.Tags?.FirstOrDefault(t => t.Id == tagId);
        if (tag is null) return false;
        newName = (newName ?? "").Trim();
        if (newName.Length == 0 || newName.Length > MemoirTag.MaxName || newName.Any(char.IsControl))
            throw new InvalidDataException("Název štítku musí mít 1 až 40 znaků.");
        if (doc.Tags!.Any(t => t.Id != tagId && string.Equals(t.Name.Trim(), newName, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException($"Štítek „{newName}“ už existuje.");
        tag.Name = newName;
        if (newColor is not null && MemoirTag.Colors.Contains(newColor)) tag.Color = newColor;
        return true;
    }

    public static bool DeleteTag(MemoirDocument doc, Guid tagId)
    {
        if (doc.Tags is null) return false;
        int removed = doc.Tags.RemoveAll(t => t.Id == tagId);
        if (removed == 0) return false;
        if (doc.Tags.Count == 0) doc.Tags = null;
        foreach (MemoirPage page in doc.Notebooks.SelectMany(n => n.Pages))
        {
            if (page.TagIds is null) continue;
            page.TagIds.RemoveAll(id => id == tagId);
            if (page.TagIds.Count == 0) page.TagIds = null;
        }
        return true;
    }

    public static bool TogglePageTag(MemoirDocument doc, MemoirPage page, Guid tagId)
    {
        if (doc.Tags is null || doc.Tags.All(t => t.Id != tagId)) return false;
        page.TagIds ??= [];
        if (page.TagIds.Remove(tagId))
        {
            if (page.TagIds.Count == 0) page.TagIds = null;
            return false;
        }
        if (page.TagIds.Count >= MemoirPage.MaxTags)
            throw new InvalidDataException("Stránka může mít nejvýše 20 štítků.");
        page.TagIds.Add(tagId);
        return true;
    }

    public static IReadOnlyList<MemoirTag> TagsOf(MemoirDocument doc, MemoirPage page)
    {
        if (doc.Tags is not { Count: > 0 } || page.TagIds is not { Count: > 0 }) return [];
        var byId = doc.Tags.ToDictionary(t => t.Id);
        var list = new List<MemoirTag>(page.TagIds.Count);
        foreach (Guid id in page.TagIds)
            if (byId.TryGetValue(id, out MemoirTag? tag)) list.Add(tag);
        return list;
    }

    // ---- Internal Links & Derived Backlinks ------------------------------------------------------------------------

    public static MemoirNote CreateInternalLinkNote(MemoirDocument doc, MemoirPage targetPage, MemoirNote? targetNote = null, int x = 24, int y = 24)
    {
        string target = targetNote is not null ? MemoirTarget.ForNote(targetNote.Id) : MemoirTarget.ForPage(targetPage.Id);
        string title = targetNote is not null
            ? (!string.IsNullOrWhiteSpace(targetNote.Title) ? $"{targetPage.Title} › {targetNote.Title}"
                : $"{targetPage.Title} › {ShortPreview(targetNote.Text, 36)}")
            : targetPage.Title;
        if (title.Length > MemoirDocument.MaxName) title = title[..MemoirDocument.MaxName];
        return new MemoirNote
        {
            Kind = NoteKind.Link,
            Title = title,
            Target = target,
            Text = target,
            X = x,
            Y = y,
            Width = 340,
            Height = MemoirDocument.RowHeight
        };
    }

    public static ResolvedLink ResolveInternalLink(MemoirDocument doc, string target)
    {
        if (!MemoirTarget.TryParseInternal(target, out bool isNote, out Guid id))
            return new(false, false, Guid.Empty, null, null, null, null, "Neplatný interní odkaz", "");

        if (isNote)
        {
            if (doc.FindNote(id) is { } found)
            {
                string label = !string.IsNullOrWhiteSpace(found.Note.Title) ? found.Note.Title! : ShortPreview(found.Note.Text, 48);
                string loc = FormatLocation(found.Notebook, found.Page);
                return new(true, true, id, found.Notebook, found.Page, found.Note, found.Page.State,
                    string.IsNullOrWhiteSpace(label) ? found.Page.Title : $"{found.Page.Title} › {label}", loc);
            }
            return new(false, true, id, null, null, null, null, "Chybějící cílový blok", "Cíl byl odstraněn nebo není dostupný");
        }
        else
        {
            if (doc.FindPage(id) is { } found)
            {
                string loc = FormatLocation(found.Notebook, found.Page);
                return new(true, false, id, found.Notebook, found.Page, null, found.Page.State, found.Page.Title, loc);
            }
            return new(false, false, id, null, null, null, null, "Chybějící cílová stránka", "Stránka byla odstraněna nebo není dostupná");
        }
    }

    /// <summary>Computes backlinks pointing to <paramref name="targetPage"/> (or to any note on it) directly from existing link notes.</summary>
    public static IReadOnlyList<BacklinkEntry> BacklinksOf(MemoirDocument doc, MemoirPage targetPage, bool includeArchived = false)
    {
        HashSet<Guid> targetNoteIds = [.. targetPage.Notes.Select(n => n.Id)];
        var results = new List<BacklinkEntry>();
        foreach (MemoirNotebook nb in doc.Notebooks)
        {
            foreach (MemoirPage source in nb.Pages)
            {
                if (source.State == PageState.Trashed) continue;
                if (source.State == PageState.Archived && !includeArchived) continue;
                foreach (MemoirNote note in source.Notes)
                {
                    if (note.Kind != NoteKind.Link || !MemoirTarget.TryParseInternal(note.Target, out bool isNote, out Guid refId)) continue;
                    bool matches = isNote ? targetNoteIds.Contains(refId) : refId == targetPage.Id;
                    if (!matches) continue;
                    string ctx = !string.IsNullOrWhiteSpace(note.Title) ? note.Title! : source.Title;
                    results.Add(new(nb, source, note, isNote ? refId : null, ctx));
                }
            }
        }
        return results;
    }

    /// <summary>Duplicates a page with fresh IDs and remaps internal links pointing to notes within the same page.</summary>
    public static MemoirPage DuplicatePage(MemoirDocument doc, MemoirNotebook targetNotebook, MemoirPage source, string? newTitle = null)
    {
        string title = string.IsNullOrWhiteSpace(newTitle)
            ? UniquePageTitle(targetNotebook, source.Title, " (kopie)")
            : newTitle.Trim();
        var noteIdMap = new Dictionary<Guid, Guid>();
        var copiedNotes = new List<MemoirNote>(source.Notes.Count);
        foreach (MemoirNote original in source.Notes)
        {
            MemoirNote copy = original.Copy();
            noteIdMap[original.Id] = copy.Id;
            copiedNotes.Add(copy);
        }
        var page = new MemoirPage
        {
            Title = title,
            Modified = DateTimeOffset.Now,
            Mode = source.Mode,
            ParentId = source.ParentId is { } pid && targetNotebook.Pages.Any(p => p.Id == pid && p.ParentId is null && p.State == PageState.Active) ? pid : null,
            TagIds = source.TagIds is { Count: > 0 } ? [.. source.TagIds] : null,
            Notes = copiedNotes
        };
        // Remap internal links pointing to the source page itself or notes inside it
        foreach (MemoirNote copy in page.Notes)
        {
            if (copy.Kind != NoteKind.Link || !MemoirTarget.TryParseInternal(copy.Target, out bool isNote, out Guid oldId)) continue;
            if (!isNote && oldId == source.Id)
            {
                copy.Target = MemoirTarget.ForPage(page.Id);
                copy.Text = copy.Target;
            }
            else if (isNote && noteIdMap.TryGetValue(oldId, out Guid mappedNoteId))
            {
                copy.Target = MemoirTarget.ForNote(mappedNoteId);
                copy.Text = copy.Target;
            }
        }
        targetNotebook.Pages.Add(page);
        return page;
    }

    // ---- Reversible Archive & Trash --------------------------------------------------------------------------------

    public static void ArchivePage(MemoirDocument doc, MemoirNotebook notebook, MemoirPage page, DateTimeOffset now) =>
        MoveToState(notebook, page, PageState.Archived, now);

    public static void TrashPage(MemoirDocument doc, MemoirNotebook notebook, MemoirPage page, DateTimeOffset now) =>
        MoveToState(notebook, page, PageState.Trashed, now);

    private static void MoveToState(MemoirNotebook notebook, MemoirPage page, PageState targetState, DateTimeOffset now)
    {
        if (page.State == targetState) return;
        MemoirPage[] group = page.ParentId is null
            ? [page, .. notebook.AllSubpages(page).Where(sub => sub.State != PageState.Trashed || targetState == PageState.Trashed)]
            : [page];
        foreach (MemoirPage item in group)
        {
            if (item.State == PageState.Active)
            {
                item.OriginalNotebookId = notebook.Id;
                item.OriginalParentId = item.ParentId;
            }
            item.State = targetState;
            item.StateChanged = now;
        }
    }

    /// <summary>Restores a page (and any subpages in the same state) from Archive or Trash back to Active, resolving parent and name conflicts safely.</summary>
    public static RestorePageResult RestorePage(MemoirDocument doc, MemoirPage page, MemoirNotebook? preferredNotebook = null)
    {
        if (doc.FindPage(page.Id) is not { } loc)
            throw new InvalidDataException("Stránka k obnovení nebyla nalezena.");
        MemoirNotebook currentNotebook = loc.Notebook;
        PageState previousState = page.State;
        if (previousState == PageState.Active)
            return new(currentNotebook, page, false, false, "Stránka je už aktivní.");

        // Determine target notebook (prefer original if still present)
        MemoirNotebook targetNotebook = preferredNotebook
            ?? (page.OriginalNotebookId is { } origNbId ? doc.Notebooks.FirstOrDefault(n => n.Id == origNbId) : null)
            ?? currentNotebook;
        bool relocated = false;
        bool renamed = false;

        // Collect topic + subpages that share the same archived/trashed state
        MemoirPage[] group = page.ParentId is null
            ? [page, .. currentNotebook.AllSubpages(page).Where(s => s.State == previousState)]
            : [page];

        // Resolve parent for a subpage: if original topic is missing or not active in target notebook, promote to topic
        Guid? wantedParent = page.OriginalParentId ?? page.ParentId;
        if (wantedParent is { } parentId)
        {
            bool parentAvailable = targetNotebook.Pages.Any(p => p.Id == parentId && p.ParentId is null && p.State == PageState.Active);
            if (!parentAvailable)
            {
                page.ParentId = null;
                relocated = true;
            }
            else
            {
                page.ParentId = parentId;
            }
        }

        // Move between notebooks if needed
        if (targetNotebook != currentNotebook)
        {
            // Subpages in another state go along: a subpage must not stay without its topic.
            MemoirPage[] moved = [page, .. currentNotebook.AllSubpages(page)];
            currentNotebook.Pages.RemoveAll(moved.Contains);
            targetNotebook.Pages.AddRange(moved);
            relocated = true;
        }

        // Resolve title collision among active pages in target notebook
        string? conflicting = targetNotebook.Pages
            .Where(p => p.State == PageState.Active && !group.Contains(p))
            .Select(p => p.Title)
            .FirstOrDefault(t => string.Equals(t, page.Title, StringComparison.OrdinalIgnoreCase));
        if (conflicting is not null)
        {
            page.Title = UniquePageTitle(targetNotebook, page.Title, " (obnoveno)");
            renamed = true;
        }

        foreach (MemoirPage item in group)
        {
            item.State = PageState.Active;
            item.StateChanged = null;
            item.OriginalNotebookId = null;
            item.OriginalParentId = null;
        }

        string msg = renamed && relocated ? $"Stránka obnovena jako téma „{page.Title}“ v bloku „{targetNotebook.Name}“."
            : renamed ? $"Stránka obnovena s novým názvem „{page.Title}“."
            : relocated ? $"Stránka „{page.Title}“ obnovena jako téma v bloku „{targetNotebook.Name}“."
            : $"Stránka „{page.Title}“ byla obnovena.";
        return new(targetNotebook, page, relocated, renamed, msg);
    }

    /// <summary>Permanently removes a page that is already in Trash (and its trashed subpages). Refuses active or archived pages.</summary>
    public static int PermanentlyDeleteTrashed(MemoirDocument doc, MemoirPage page)
    {
        if (page.State != PageState.Trashed)
            throw new InvalidDataException("Trvale lze odstranit pouze stránku v koši.");
        if (doc.FindPage(page.Id) is not { } loc) return 0;
        MemoirNotebook nb = loc.Notebook;
        MemoirPage[] toRemove = page.ParentId is null
            ? [page, .. nb.AllSubpages(page).Where(s => s.State == PageState.Trashed)]
            : [page];
        // Any non-trashed subpage under a trashed topic (defensive) becomes a topic first
        foreach (MemoirPage surviving in nb.AllSubpages(page).Where(s => s.State != PageState.Trashed))
            surviving.ParentId = null;
        return nb.Pages.RemoveAll(toRemove.Contains);
    }

    public static IReadOnlyList<(MemoirNotebook Notebook, MemoirPage Page, int SubpageCount)> PagesInState(MemoirDocument doc, PageState state)
    {
        var list = new List<(MemoirNotebook, MemoirPage, int)>();
        foreach (MemoirNotebook nb in doc.Notebooks)
        {
            foreach (MemoirPage p in nb.Pages.Where(p => p.State == state))
            {
                // Skip subpages whose parent topic is also in the same state (shown grouped with topic)
                if (p.ParentId is { } pid && nb.Pages.Any(parent => parent.Id == pid && parent.State == state))
                    continue;
                int subs = p.ParentId is null ? nb.AllSubpages(p).Count(s => s.State == state) : 0;
                list.Add((nb, p, subs));
            }
        }
        return list.OrderByDescending(e => e.Item2.StateChanged ?? e.Item2.Modified).ToList();
    }

    // ---- Local Page Version History (Snapshots) --------------------------------------------------------------------

    public static MemoirSnapshot? CaptureSnapshot(MemoirPage page, string label, DateTimeOffset now, bool automatic = false)
    {
        page.Snapshots ??= [];
        if (automatic && page.Snapshots.Count > 0)
        {
            MemoirSnapshot latest = page.Snapshots[0];
            if (now - latest.Created < AutoSnapshotInterval) return null;
            if (SameSnapshotContent(page, latest)) return null;
        }

        // Clone notes without pins, enforcing per-snapshot RTF ceiling
        var clonedNotes = new List<MemoirNote>(page.Notes.Count);
        long rtfBytes = 0;
        foreach (MemoirNote n in page.Notes)
        {
            MemoirNote copy = n.Copy();
            if (rtfBytes + copy.Rtf.Length > MemoirSnapshot.MaxTotalRtf)
            {
                // Fall back to plain text if RTF alone exceeds snapshot ceiling
                copy.Rtf = "";
            }
            rtfBytes += copy.Rtf.Length;
            clonedNotes.Add(copy);
        }

        string safeLabel = string.IsNullOrWhiteSpace(label) ? (automatic ? "Automatická verze" : "Ruční verze") : label.Trim();
        if (safeLabel.Length > MemoirSnapshot.MaxLabel) safeLabel = safeLabel[..MemoirSnapshot.MaxLabel];

        var snap = new MemoirSnapshot
        {
            Created = now,
            Label = safeLabel,
            Title = page.Title,
            Mode = page.Mode,
            Notes = clonedNotes
        };
        page.Snapshots.Insert(0, snap);
        while (page.Snapshots.Count > MemoirSnapshot.MaxPerPage)
            page.Snapshots.RemoveAt(page.Snapshots.Count - 1);
        return snap;
    }

    /// <summary>Restores a snapshot non-destructively: first captures the current state as a safety version, then applies the snapshot with fresh note IDs.</summary>
    public static bool RestoreSnapshot(MemoirPage page, Guid snapshotId, DateTimeOffset now)
    {
        MemoirSnapshot? snap = page.Snapshots?.FirstOrDefault(s => s.Id == snapshotId);
        if (snap is null) return false;

        // Preserve pinned flags for notes whose plain text matches or keep safety backup of current state first
        CaptureSnapshot(page, "Před obnovením", now, automatic: false);
        // Re-fetch snapshot in case trim pushed it out? Keep reference `snap` directly!
        var restoredNotes = snap.Notes.Select(n => n.Copy()).ToList();
        page.Title = snap.Title;
        page.Mode = snap.Mode;
        page.Notes = restoredNotes;
        page.Modified = now;
        return true;
    }

    public static bool DeleteSnapshot(MemoirPage page, Guid snapshotId)
    {
        if (page.Snapshots is null) return false;
        int removed = page.Snapshots.RemoveAll(s => s.Id == snapshotId);
        if (page.Snapshots.Count == 0) page.Snapshots = null;
        return removed > 0;
    }

    private static bool SameSnapshotContent(MemoirPage page, MemoirSnapshot snap)
    {
        if (page.Title != snap.Title || page.Mode != snap.Mode || page.Notes.Count != snap.Notes.Count) return false;
        for (int i = 0; i < page.Notes.Count; i++)
        {
            MemoirNote a = page.Notes[i], b = snap.Notes[i];
            if (a.Kind != b.Kind || a.Title != b.Title || a.Text != b.Text || a.Rtf != b.Rtf || a.Target != b.Target || a.Media != b.Media)
                return false;
        }
        return true;
    }

    // ---- Helpers ---------------------------------------------------------------------------------------------------

    public static string FormatLocation(MemoirNotebook nb, MemoirPage page)
    {
        string stateSuffix = page.State switch
        {
            PageState.Archived => " (Archiv)",
            PageState.Trashed => " (Koš)",
            _ => ""
        };
        if (page.ParentId is { } pid && nb.Pages.FirstOrDefault(p => p.Id == pid) is { } parent)
            return $"{nb.Name} › {parent.Title} › {page.Title}{stateSuffix}";
        return $"{nb.Name} › {page.Title}{stateSuffix}";
    }

    /// <summary>A title no active page of the notebook has. A long one is shortened, so that it keeps the suffix and the number and stays valid.</summary>
    internal static string UniquePageTitle(MemoirNotebook notebook, string title, string suffix = "")
    {
        HashSet<string> existing = new(notebook.Pages.Where(p => p.State == PageState.Active).Select(p => p.Title), StringComparer.OrdinalIgnoreCase);
        string first = Fit(title, suffix);
        if (!existing.Contains(first)) return first;
        for (int n = 2; n < 1000; n++)
        {
            string candidate = Fit(title, $"{suffix} {n}");
            if (!existing.Contains(candidate)) return candidate;
        }
        return Fit(title, suffix + " " + DateTime.Now.ToString("HHmmss", CultureInfo.InvariantCulture));

        static string Fit(string title, string suffix)
        {
            int room = MemoirDocument.MaxName - suffix.Length;
            if (title.Length <= room) return title + suffix;
            if (char.IsHighSurrogate(title[room - 1])) room--; // never half of a character
            return title[..room].TrimEnd() + suffix;
        }
    }

    private static string ShortPreview(string text, int max)
    {
        string clean = (text ?? "").ReplaceLineEndings(" ").Trim();
        return clean.Length <= max ? clean : clean[..(max - 1)].TrimEnd() + "…";
    }
}
