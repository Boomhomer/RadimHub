using System.Globalization;
using RadimHub.Modules.Memoir.Data;

namespace RadimHub.Modules.Memoir.UI;

/// <summary>An editor of the shared Memoir state: the module workspace or the Home board.</summary>
internal interface IMemoirView
{
    /// <summary>Writes the text typed in the view's open notes into the shared notes.</summary>
    void CommitEdits();

    /// <summary>The structure, a pin, a colour or a note's content changed in another view.</summary>
    void RefreshNotes();

    /// <summary>The save state, the read-only state or the restore freeze changed.</summary>
    void StatusChanged();
}

/// <summary>
/// The one current state of Memoir (MEM-02A), owned by the module for the whole application run: one loaded document, one
/// store, one delayed save and one save state, shared by the workspace and the Home board. Every view commits its typed text
/// into the same <see cref="MemoirNote"/> objects; a save first collects the uncommitted text of every view, so switching
/// between the editors loses nothing, unsaved changes included. A blocked store (damaged or newer file, change by another
/// program) and a restore freeze make every view read-only. UI thread only.
/// </summary>
internal sealed class MemoirSession : IDisposable
{
    internal const int SaveDelay = 800;
    private readonly MemoirStore _store;
    private readonly MemoirLayoutStore _layout;
    private readonly HashSet<Guid> _doneLast = [];
    private readonly Dictionary<Guid, int> _zoom = [];
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = SaveDelay };
    private readonly List<IMemoirView> _views = [];
    private readonly HashSet<MemoirPage> _touched = [];
    private readonly Dictionary<MemoirPage, MemoirHistory> _histories = [];
    private readonly bool _blocked;
    private readonly Task _cleaning;
    private bool _dirty, _stopped, _notifying;

    internal MemoirSession(string dataDirectory, Func<IDisposable>? enterWriter)
    {
        _store = new MemoirStore(dataDirectory, enterWriter);
        _layout = new MemoirLayoutStore(dataDirectory, enterWriter);
        Media = new MemoirMediaStore(dataDirectory, enterWriter);
        Pictures = new PictureCache(Media.Read);
        View = _layout.Load();
        _doneLast.UnionWith(View.DoneLast ?? []);
        foreach ((Guid page, int percent) in View.Zoom ?? []) if (ZoomLevels.Contains(percent)) _zoom[page] = percent;
        MemoirLoad load = _store.Load();
        Document = load.Document;
        LoadError = load.Error;
        _blocked = !load.CanSave;
        _timer.Tick += (_, _) => Flush();
        // Only notes that were read whole say which contents are unused.
        HashSet<string>? used = _blocked || LoadError is not null ? null : Document.UsedContents();
        _cleaning = Task.Run(() =>
        {
            MediaCopies.Clean();
            if (used is not null) Media.Clean(used, DateTimeOffset.UtcNow);
        });
    }

    internal MemoirDocument Document { get; }
    internal MemoirStore Store => _store;
    /// <summary>The contents of the images and what of them is decoded, shared by the workspace and Home.</summary>
    internal MemoirMediaStore Media { get; }
    internal PictureCache Pictures { get; }
    /// <summary>How the notes are shown, stored apart from them; the workspace and Home share it.</summary>
    internal MemoirLayout View { get; private set; }
    /// <summary>Why the file could not be loaded for writing; shown by every view.</summary>
    internal string? LoadError { get; }
    /// <summary>Frozen by a restore: no change and no write until the restore releases it.</summary>
    internal bool Frozen { get; private set; }
    internal bool ReadOnly => _blocked || Frozen || _stopped;
    internal bool Dirty => _dirty;
    internal bool SaveFailed { get; private set; }
    internal string? LastError { get; private set; }
    internal string StatusText { get; private set; } = "Uloženo";
    internal bool Stopped => _stopped;

    /// <summary>The undo history of a page, kept while the application runs.</summary>
    internal MemoirHistory History(MemoirPage page)
    {
        if (!_histories.TryGetValue(page, out MemoirHistory? history)) _histories.Add(page, history = new(page, CommitAll));
        return history;
    }

    /// <summary>
    /// Stores how the notes are shown; never during or after a restore, nor over notes that could not be read. Rows and notes
    /// that no longer exist are left out of the file only, because a deleted note may still come back with an undo.
    /// </summary>
    internal bool SaveView(MemoirLayout view)
    {
        View = view;
        if (Frozen || LoadError is not null) return false;
        HashSet<Guid> rows = [.. Document.Notebooks.SelectMany(notebook => notebook.Pages.Select(page => page.Id).Prepend(notebook.Id))];
        Guid[] lists = [.. Document.Notebooks.SelectMany(notebook => notebook.Pages).SelectMany(page => page.Notes)
            .Where(note => note.Items is not null && _doneLast.Contains(note.Id)).Select(note => note.Id)];
        return _layout.Save(view with { Collapsed = [.. (view.Collapsed ?? []).Where(rows.Contains)], DoneLast = lists.Length == 0 ? null : lists,
            Zoom = _zoom.Where(entry => rows.Contains(entry.Key) && entry.Value != 100).ToDictionary() is { Count: > 0 } zoom ? zoom : null,
            RecentPages = view.RecentPages?.Where(rows.Contains).ToArray() is { Length: > 0 } recent ? recent : null });
    }

    /// <summary>The steps of the zoom of a board in percent.</summary>
    internal static readonly int[] ZoomLevels = [50, 75, 100, 125, 150];

    internal int Zoom(MemoirPage page) => _zoom.GetValueOrDefault(page.Id, 100);

    /// <summary>Remembers the zoom of a board; read-only notes can be zoomed too. The file gets it with the rest of the layout.</summary>
    internal void SetZoom(MemoirPage page, int percent) => _zoom[page.Id] = percent;

    /// <summary>The checklist shows its finished items below the others.</summary>
    internal bool DoneLast(MemoirNote note) => _doneLast.Contains(note.Id);

    /// <summary>Switches <see cref="DoneLast(MemoirNote)"/> in every view. The notes do not change, so nothing is undone or saved with them.</summary>
    internal void SetDoneLast(MemoirNote note, bool on)
    {
        if (ReadOnly || note.Items is null || !(on ? _doneLast.Add(note.Id) : _doneLast.Remove(note.Id))) return;
        CommitAll();
        SaveView(View);
        RefreshOthers(null);
    }

    /// <summary>A copy of a checklist is shown the same way; its views are created later.</summary>
    internal void CopyDoneLast(MemoirNote from, MemoirNote copy)
    {
        if (_doneLast.Contains(from.Id) && _doneLast.Add(copy.Id)) SaveView(View);
    }

    /// <summary>Everything written in the block goes to the history of its page, on Home as well.</summary>
    internal void Track(NoteBlock block)
    {
        MemoirHistory? Of(NoteBlock edited) => Document.Locate(edited.Note) is { } place ? History(place.Page) : null;
        if (block.List is { } list)
        {
            list.DoneLast = () => DoneLast(block.Note);
            list.Relayout();
        }
        if (block.Picture is { } picture) picture.Source = Pictures;
        if (block.Row is { } row)
        {
            row.Stored = Media.Has;
            row.ResolveInternal = target => MemoirKnowledge.ResolveInternalLink(Document, target);
        }
        block.TextEdited += edited => Of(edited)?.Typed(edited.Note);
        block.TitleEdited += edited => Of(edited)?.Titled(edited.Note);
        block.ItemsEdited += (edited, before, typed) => Of(edited)?.ItemsChanged(edited.Note, before, typed);
        block.TableEdited += (edited, before, typed, shape) => Of(edited)?.TableChanged(edited.Note, before, typed, shape);
    }

    internal void Attach(IMemoirView view) { if (!_views.Contains(view)) _views.Add(view); }
    internal void Detach(IMemoirView view) => _views.Remove(view);

    /// <summary>Commits the typed text of every view into the shared notes (before a switch, a save or a backup).</summary>
    internal void CommitAll()
    {
        foreach (IMemoirView view in _views.ToArray()) view.CommitEdits();
    }

    /// <summary>A change: marks the page touched, schedules the save and, when <paramref name="others"/>, refreshes the other views.</summary>
    internal void Changed(MemoirPage? page, IMemoirView? origin = null, bool others = false)
    {
        if (ReadOnly) return;
        _dirty = true;
        if (page is not null)
        {
            DateTimeOffset now = DateTimeOffset.Now;
            if (page.Notes.Count > 0 && page.Modified != default && now - page.Modified >= MemoirKnowledge.AutoSnapshotInterval)
                MemoirKnowledge.CaptureSnapshot(page, "Automatická verze", now, automatic: true);
            _touched.Add(page);
            page.Modified = now;
        }
        StatusText = SaveFailed ? "Neuloženo – " + LastError : "Neuloženo";
        _timer.Stop();
        _timer.Start();
        if (others) RefreshOthers(origin);
        NotifyStatus();
    }

    /// <summary>Tells the other views that the shared structure or content changed (after their text is committed).</summary>
    internal void RefreshOthers(IMemoirView? origin)
    {
        if (_notifying) return;
        _notifying = true;
        try { foreach (IMemoirView view in _views.ToArray()) if (view != origin) view.RefreshNotes(); }
        finally { _notifying = false; }
    }

    private void NotifyStatus()
    {
        foreach (IMemoirView view in _views.ToArray()) view.StatusChanged();
    }

    /// <summary>Pins or unpins a note; the note stays where it is.</summary>
    internal void SetPinned(MemoirNote note, bool pinned, IMemoirView? origin)
    {
        if (ReadOnly || note.Pinned == pinned || Document.Locate(note) is not { } place) return;
        CommitAll();
        note.Pinned = pinned;
        Changed(place.Page, origin, others: true);
    }

    /// <summary>Saves pending changes now. False when they could not be saved; they stay in memory and in every view.</summary>
    internal bool Flush()
    {
        _timer.Stop();
        CommitAll();
        if (_blocked || _stopped) return !_dirty;
        if (Frozen) return !_dirty;
        if (!_dirty) return true;
        if (_store.Save(Document, out string? error))
        {
            _dirty = false;
            SaveFailed = false;
            LastError = null;
            StatusText = "Uloženo " + DateTime.Now.ToString("H:mm", CultureInfo.InvariantCulture);
            NotifyStatus();
            return true;
        }
        SaveFailed = true;
        LastError = error ?? "Neznámá chyba.";
        StatusText = "Neuloženo – chyba zápisu";
        NotifyStatus();
        return false;
    }

    /// <summary>Before a backup or a restore: saves what was typed. Guidance when the changes stay unsaved.</summary>
    internal string? SaveForBackup()
    {
        if (Flush()) return null;
        return "Memoir má neuložené změny poznámek (" + (LastError ?? "zápis není možný") + "). Uložte je, nebo vyřešte chybu " +
            "zápisu, a akci opakujte.";
    }

    /// <summary>
    /// Restore freeze: saves first and refuses (null) while changes stay unsaved, so no restart can discard them. Frozen,
    /// every view is read-only and nothing is written; the release after a restore that did not run allows writing again.
    /// </summary>
    internal IDisposable? TryFreeze()
    {
        if (Frozen) throw new InvalidOperationException("Memoir je už zmrazený kvůli obnově.");
        if (!Flush() && _dirty) return null;
        Frozen = Media.Paused = true;
        NotifyStatus();
        return new Freeze(this);
    }

    /// <summary>Ends a restore freeze: editing and writing are allowed again.</summary>
    internal void ReleaseFreeze()
    {
        if (!Frozen) return;
        Frozen = Media.Paused = false;
        Pictures.ForgetMissing(); // images first shown during the freeze
        NotifyStatus();
    }

    private sealed class Freeze(MemoirSession owner) : IDisposable
    {
        private bool _released;
        public void Dispose()
        {
            if (_released) return;
            _released = true;
            owner.ReleaseFreeze();
        }
    }

    /// <summary>Tab close: a failed save keeps the tab open so the changes stay in front of the user.</summary>
    internal string? PrepareClose() => Flush() ? null
        : "Poznámky se nepodařilo uložit, záložka proto zůstává otevřená, aby se změny neztratily.\n\n" + LastError;

    /// <summary>Application exit: saves; on failure offers the text of the changed pages for the clipboard. Runs once.</summary>
    internal void Stop(Func<string, string, bool> offerCopy)
    {
        if (_stopped) return;
        bool saved = Flush();
        if (_doneLast.Count > 0) SaveView(View); // a list deleted and brought back by an undo keeps its way of showing
        _stopped = true;
        _timer.Stop();
        if (saved || _blocked || Frozen) return;
        string text = string.Join(Environment.NewLine + Environment.NewLine, Document.Notebooks.SelectMany(notebook =>
            notebook.Pages.Where(_touched.Contains).Select(page => notebook.Name + " › " + page.Title + Environment.NewLine +
                string.Join(Environment.NewLine + Environment.NewLine, page.Notes.Select(note => (note.Title is null ? "" : note.Title + Environment.NewLine) + note.Text)))));
        try { if (text.Length > 0 && offerCopy(text, LastError ?? "")) Clipboard.SetText(text); }
        catch (System.Runtime.InteropServices.ExternalException) { }
        catch (ThreadStateException) { }
    }

    /// <summary>Test seam: the store's simulated failure of the next write.</summary>
    internal Func<Exception?>? FailNextWrite { get => _store.FailNextWrite; set => _store.FailNextWrite = value; }

    public void Dispose()
    {
        _timer.Dispose();
        Pictures.Dispose();
        _cleaning.Wait(TimeSpan.FromSeconds(5)); // nothing touches the files after the session
    }
}
