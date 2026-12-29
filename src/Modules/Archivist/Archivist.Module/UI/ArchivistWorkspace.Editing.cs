using RadimHub.Archivist;
using RadimHub.Controls;

namespace RadimHub.Modules.Archivist.UI;

/// <summary>
/// Editing: one draft at a time next to the gallery. The shown catalogue changes only after the changed one is written and
/// read back; a failure, a conflict or a cancellation leaves the screen and the draft as they were.
/// </summary>
internal sealed partial class ArchivistWorkspace
{
    private readonly Panel _paneHost = new() { Dock = DockStyle.Fill, Margin = Padding.Empty };
    private readonly RecordEditor _editor = new() { Dock = DockStyle.Fill };
    private readonly FluentButton _edit = new() { Name = "ArchivistEditRecord", Text = "Upravit", Size = new(90, 34) };
    private readonly FluentButton _delete = new() { Name = "ArchivistDeleteRecordButton", Text = "Smazat…", Size = new(90, 34) };
    private bool _editing;
    /// <summary>What the last save did, shown in the line under the name of the catalogue.</summary>
    private string _last = "";
    /// <summary>The draft whose last save has no certain result, and what exactly was sent.</summary>
    private (RecordDraft Draft, int Revision)? _unsure;

    internal RecordEditor Editor => _editor;
    internal bool Editing => _editing;
    private bool DraftDirty => _editing && _editor.IsDirty || _printPage?.SettingsDirty == true;

    private void BuildEditing()
    {
        _tips.SetToolTip(_create, "Nový záznam (Ctrl+N)"); _tips.SetToolTip(_edit, "Upravit záznam (Ctrl+E)"); _tips.SetToolTip(_delete, "Smazat záznam po potvrzení (Delete v galerii)");
        _create.Click += (_, _) => _ = StartNew();
        _edit.Click += (_, _) => StartEdit();
        _delete.Click += (_, _) => _ = DeleteShown();
        _editor.SaveAsked += () => _ = SaveDraft();
        _editor.CancelAsked += () => _ = CancelEdit();
        _editor.ConfirmOverwrite = (heading, detail, _) => Confirm(heading, heading, [detail], "Původní hodnotu lze po přepsání upravit ručně nebo vrátit zrušením úpravy.", "Přepsat", destructive: false);
        _gallery.KeyDown += (_, e) => { if (e.KeyData == Keys.Delete && !_editing) { e.Handled = e.SuppressKeyPress = true; _ = DeleteShown(); } };
        // RV-11: the sides of the edited record.
        _editor.ImageRefusal = () => _catalog is { } open && !string.IsNullOrWhiteSpace(_store.MediaFolder(open.Name)) ? null : "Nejprve nastavte složku médií katalogu v nabídce Katalog → Složka médií…";
        _editor.PickImage = () =>
        {
            _dialog = true;
            try { return (PickImageFiles ?? AskImages)(this, false)?.FirstOrDefault(); }
            finally { _dialog = false; }
        };
        _editor.LoadPreview = LoadPictureAsync;
        // 1.7.0: the pages of a document.
        _editor.PickImages = () => PickFiles();
        _editor.ConfirmPage = (heading, detail, answer) => Confirm(answer + " stranu", heading, [detail], "Změna se zapíše až s uložením záznamu.", answer, destructive: false);
        _editor.ArrangePages = (files, kind, more) =>
        {
            using var dialog = new NewPagesDialog(_look, files, LoadPictureAsync, kind, more);
            return Ask(dialog) == DialogResult.OK ? dialog.Plan : null;
        };
        _editor.Stage.Thumbnail = (path, embedded) =>
        {
            if (_thumbs == null || _catalog is not { } open) return (null, false);
            var (picture, _, loading) = _thumbs.GetOrRequest(open.Name, _galleryFolder ??= _store.MediaFolder(open.Name), path, embedded, ThumbnailCache.GalleryEdge);
            return (picture, loading);
        };
    }

    private string[]? PickFiles()
    {
        _dialog = true;
        try { return (PickImageFiles ?? AskImages)(this, true); }
        finally { _dialog = false; }
    }

    private async Task<Bitmap?> LoadPictureAsync(string path, bool relative, int edge, CancellationToken token)
    {
        string? folder = relative ? _catalog is { } open ? _store.MediaFolder(open.Name) : null : Path.GetDirectoryName(path);
        string file = relative ? path : Path.GetFileName(path);
        if (_imageService is not { } images) return null;
        var decoded = await images.DecodeFileAsync(folder, file, edge, true, token);
        if (!decoded.Succeeded) return null;
        using var stream = new MemoryStream(decoded.Bytes!);
        using var image = Image.FromStream(stream);
        return new Bitmap(image);
    }

    private bool EditingKey(Keys key)
    {
        if (_catalog == null || _place != Place.Catalog) return false;
        switch (key)
        {
            case Keys.Control | Keys.N: _ = StartNew(); return true;
            case Keys.Control | Keys.E when !_editing: StartEdit(); return true;
            case Keys.Control | Keys.S or Keys.Control | Keys.Enter when _editing: _ = SaveDraft(); return true;
            case Keys.Escape when _editing && _editor.ContainsFocus && !_editor.ListOpen: _ = CancelEdit(); return true;
            default: return false;
        }
    }

    internal void StartEdit()
    {
        if (_editing || Blocked || ShownEntry is not { } entry) return;
        ShowEditor(RecordDraft.Edit(entry.Item), entry.Item);
    }

    /// <summary>A new draft. Nothing of it exists in the catalogue until it is saved, so leaving it uses up no ID.</summary>
    internal async Task StartNew()
    {
        if (_index == null || Blocked || !await LeaveDraft()) return;
        if (_place != Place.Catalog) Navigate(Place.Catalog);
        ShowEditor(RecordDraft.New(), null);
    }

    internal string LastEditorTiming { get; private set; } = "";
    private string? _savedId;

    /// <summary>
    /// RV-11: stores the sides chosen in the editor after the record is saved, by the same path as the detail (R3: a file
    /// outside the media folder is copied under a stable name, nothing is overwritten), in one change. A copy that could not
    /// be linked is named, so nothing stays behind unseen.
    /// </summary>
    private async Task<bool> AttachSidesAsync(string recordId, IReadOnlyList<(string Role, string File)> files)
    {
        if (await Ready() is not { } open) { ShowNotice("Záznam je uložený, obrázky se ale teď připojit nepodařilo. Připojte je v detailu záznamu.", error: true); return false; }
        string? mediaFolder = _store.MediaFolder(open.Name);
        if (string.IsNullOrWhiteSpace(mediaFolder)) { ShowNotice("Záznam je uložený. Obrázky připojíte po nastavení složky médií (Katalog → Složka médií…).", error: true); return false; }
        var attached = new List<(string Role, MediaFileAttachment.AttachedFile File)>();
        try
        {
            foreach (var (role, file) in files)
                attached.Add((role, MediaFileAttachment.ResolveOrCopy(mediaFolder, file, FreeName(mediaFolder, StableImageNaming.ForNewFile(recordId, role, null, null, Path.GetFileName(file))))));
        }
        catch (Exception error)
        {
            ShowNotice($"Záznam je uložený, obrázek se ale nepodařilo připojit: {error.Message}{Copies()}", error: true);
            return false;
        }
        var now = DateTimeOffset.UtcNow;
        bool ok = await Change(open, "Připojení obrázků", "Ukládám vazby obrázků", files.Count == 1 ? "obrázek připojen" : "obrázky připojeny",
            c => { foreach (var (role, file) in attached) c.SetSlotImage(recordId, role, file.RelativePath, file.FileName, file.OriginalName, now); });
        if (ok)
        {
            _thumbs?.ClearMemory();
            _gallery.Invalidate();
            RefreshRecordImages();
            var copied = attached.Where(a => a.File.CopiedIntoMediaFolder).Select(a => $"„{a.File.FileName}“").ToArray();
            ShowNotice($"Záznam {recordId}: {(files.Count == 1 ? "obrázek připojen" : "líc i rub připojeny")}." + (copied.Length > 0 ? $" Do složky médií zkopírováno pod stabilním názvem: {string.Join(", ", copied)}." : ""), error: false);
        }
        else ShowNotice($"Záznam je uložený, vazby obrázků ne.{Copies()}", error: true);
        return ok;

        string Copies() => attached.Where(a => a.File.CopiedIntoMediaFolder).Select(a => a.File.RelativePath).ToArray() is { Length: > 0 } copies
            ? $" Kopie ve složce médií bez vazby: {string.Join(", ", copies)}." : "";
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
    private const int WmSetRedraw = 0x000B;

    private void ShowEditor(RecordDraft draft, CatalogItem? item)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        _editing = true;
        if (_notice.Visible && _noticeText.Tag is false) ShowNotice(null);
        // RV-06: Suppress intermediate Win32 repaints and layout passes so editor opens in a single pass.
        bool redrawOff = IsHandleCreated;
        if (redrawOff) SendMessage(Handle, WmSetRedraw, IntPtr.Zero, IntPtr.Zero);
        SuspendLayout();
        _main.SuspendLayout();
        _paneHost.SuspendLayout();
        _editor.SuppressArrange = true;
        double tBegin, tVis, tState, tResume;
        try
        {
            _editor.Begin(draft, item, _index!.Search.AllTags, _index.Places, _index.Search.Cities);
            tBegin = sw.Elapsed.TotalMilliseconds;
            _pane.Visible = false;
            _editor.Visible = true;
            tVis = sw.Elapsed.TotalMilliseconds;
            ShowState();
            tState = sw.Elapsed.TotalMilliseconds;
        }
        finally
        {
            _paneHost.ResumeLayout(true);
            _main.ResumeLayout(true);
            ResumeLayout(true);
            _editor.SuppressArrange = false;
            if (redrawOff)
            {
                SendMessage(Handle, WmSetRedraw, new IntPtr(1), IntPtr.Zero);
                Invalidate(true);
            }
        }
        tResume = sw.Elapsed.TotalMilliseconds;
        _editor.FocusFirst();
        double tFocus = sw.Elapsed.TotalMilliseconds;
        LastEditorTiming = $"begin={tBegin:F1} vis={tVis - tBegin:F1} state={tState - tVis:F1} resume={tResume - tState:F1} focus={tFocus - tResume:F1}";
    }

    private void CloseEditor()
    {
        if (!_editing) return;
        bool focused = _editor.ContainsFocus;
        string? id = _editor.Draft?.Id;
        _editing = false;
        _pane.Visible = true;
        _editor.Visible = false;
        _editor.End();
        // Back to the detail of what was edited, even if the filters have hidden it meanwhile.
        if (_paneOpen)
        {
            if (id != null && _index?.Search.Find(id) != null) _aside = id;
            else if (_aside != null && _index?.Search.Find(_aside) == null) _aside = null;
        }
        else if (id != null && _index?.Search.Find(id) != null) { _selection.Go(id); _aside = _selection.IndexOf(id) < 0 ? id : null; _gallery.SelectionMoved(); }
        ShowDetail();
        ShowState();
        if (focused) { if (_split.Panels == RatioSplitPanels.Second) _back.Focus(); else _gallery.Focus(); }
    }

    private async Task CancelEdit() { if (!Blocked) await LeaveDraft(); }

    /// <summary>Ends the edit. With unsaved changes the user decides; false means that the draft stays and nothing else may happen.</summary>
    internal async Task<bool> LeaveDraft()
    {
        if (!_editing) return true;
        if (Blocked) return false;
        if (_editor.IsDirty)
        {
            string name = CatalogText.OneLine(_editor.Draft!.Text("title"), 80);
            using var dialog = new UnsavedDialog(_look, _editor.Draft.IsNew ? name.Length > 0 ? $"Nový záznam „{name}“" : "Nový záznam" : $"Záznam „{(name.Length > 0 ? name : CatalogText.NoTitle)}“");
            switch (Ask(dialog))
            {
                case DialogResult.Yes: return await SaveDraft();
                case DialogResult.No: break;
                default: return false;
            }
        }
        CloseEditor();
        return true;
    }

    private async Task PickAfterDraft(string id) { if (!_work.Busy && await LeaveDraft()) Pick(id); }

    private async Task<bool> ClearSidesAsync(string recordId, IReadOnlyList<string> roles)
    {
        if (roles.Count == 0) return true;
        if (await Ready() is not { } open) { ShowNotice("Záznam je uložený, vazbu obrázku se ale teď odpojit nepodařilo.", error: true); return false; }
        var now = DateTimeOffset.UtcNow;
        bool ok = await Change(open, "Odpojení obrázku", "Odpojuji obrazovou vazbu", roles.Count == 1 ? "obrázek odpojen" : "obrázky odpojeny",
            c => { foreach (string role in roles) c.ClearSlotImage(recordId, role, now); });
        if (ok)
        {
            _thumbs?.ClearMemory();
            _gallery.Invalidate();
            RefreshRecordImages();
            ShowNotice($"Záznam {recordId}: {(roles.Count == 1 ? "obrazová vazba odpojena" : "obrazové vazby odpojeny")} (soubory na disku zůstaly beze změny).", error: false);
        }
        return ok;
    }

    /// <returns>True when the draft is on the disk.</returns>
    internal async Task<bool> SaveDraft()
    {
        if (!_editing || Blocked || _catalog is not { } open || !_editor.IsDirty || !_editor.Check()) return false;
        var draft = _editor.Draft!;
        var images = _editor.PendingImages;
        var removals = _editor.PendingRemovals;
        var pages = _editor.PagesToSave;
        if (!_editor.IsDirty) { _editor.ShowStatus(null); return false; } // an added tag that was already there
        if (pages is { Files.Count: > 0 } && _editor.ImageRefusal?.Invoke() is { } refusal) { _editor.ShowStatus(refusal, error: true); return false; }
        if (!draft.IsDirty && !draft.IsNew && pages == null)
        {
            // RV-11 / HER-13-01B: only the images change; the record stays as it is.
            string kept = draft.Id!;
            CloseEditor();
            bool cleared = removals.Count == 0 || await ClearSidesAsync(kept, removals);
            bool attached = images.Count == 0 || await AttachSidesAsync(kept, images);
            return cleared && attached;
        }
        var query = _query;
        _savedId = null;
        _editor.Lock(true);
        _editor.ShowStatus("Ukládám…");
        string? mediaFolder = draft.IsNew || pages != null ? _store.MediaFolder(open.Name) : null;
        int revision = _editor.Revision;
        var copies = new ImageCopies(mediaFolder);
        bool saved = await Run("Uložení záznamu", "Ukládám záznam", (token, _) =>
        {
            string id = draft.Id ?? "";
            var written = _store.Commit(open, c =>
            {
                var now = DateTimeOffset.UtcNow;
                if (draft.IsNew) id = c.Add(draft, now, mediaFolder); else if (draft.IsDirty) c.Edit(draft, now);
                // The pages and their scans belong to the same save, so the record is never stored with a half of them.
                if (pages != null) c.WritePages(id, pages, copies.Attach, now);
            }, token);
            return (Loaded: PrepareWritten(written, query), Id: id);
        }, done =>
        {
            _last = (draft.IsNew ? "nový záznam uložen, ID " : "uloženo, ID ") + CatalogText.OneLine(done.Id, 60);
            _savedId = done.Id;
            _editor.Lock(false);
            CloseEditor();
            ShowCatalog(done.Loaded, done.Id);
            if (_selection.IndexOf(done.Id) < 0) ShowNotice("Záznam je uložený, ale neodpovídá hledání nebo filtrům. V galerii se ukáže po jejich zrušení.", error: false);
        });
        if (saved && (removals.Count > 0 || images.Count > 0) && !IsDisposed && _savedId is { } savedId)
        {
            bool cleared = removals.Count == 0 || await ClearSidesAsync(savedId, removals);
            bool attached = images.Count == 0 || await AttachSidesAsync(savedId, images);
            return cleared && attached;
        }
        if (saved && pages is { Files.Count: > 0 }) _thumbs?.ClearMemory();
        if (!saved && _outcome == Outcome.NotSaved) copies.Undo();
        if (saved || IsDisposed) return saved;
        _editor.Lock(false);
        // The draft is on the disk and only its display failed. Kept open it would offer to be saved once more.
        if (_outcome == Outcome.Saved || _outcome == Outcome.SavedBefore && _unsure == (draft, revision)) { CloseEditor(); return true; }
        if (_outcome == Outcome.Uncertain) _unsure = (draft, revision);
        _editor.ShowStatus(_outcome switch
        {
            Outcome.Uncertain => "Není jisté, zda se uložilo. Koncept zůstává.",
            Outcome.SavedBefore => "Uložené je předchozí znění, poslední změny ne.",
            _ => "Neuloženo, koncept zůstává."
        }, error: true);
        return false;
    }

    /// <summary>Deletes the shown record after a question that names it and everything that changes with it.</summary>
    internal async Task DeleteShown()
    {
        if (_editing || Blocked || _catalog is not { } open || ShownEntry is not { } entry) return;
        using (var dialog = new DeleteDialog(_look, CatalogText.Title(entry.Item), entry.Id, open.Catalog.Impact(entry.Id)))
            if (Ask(dialog) != DialogResult.OK) return;
        var query = _query;
        string id = entry.Id;
        bool focused = _gallery.Focused;
        if (await Run("Smazání záznamu", "Mažu záznam", (token, _) => PrepareWritten(_store.Commit(open, c => c.Delete(id, DateTimeOffset.UtcNow), token), query), done =>
        {
            _last = "smazán záznam " + CatalogText.OneLine(id, 60);
            _aside = null;
            ShowCatalog(done);
        }) && focused) _gallery.Focus();
    }

    internal bool HasUnsavedChanges => DraftDirty;

    /// <summary>Saves unsaved record draft and print settings without interactive prompt (unified app close, PLAT-F01).</summary>
    internal async Task<bool> SaveForAppCloseAsync()
    {
        if (CloseRefusal is not null) return false;
        if (_editing && _editor.IsDirty && !await SaveDraft()) return false;
        if (_printPage?.SettingsDirty == true && !await SavePrintSettings()) return false;
        return !DraftDirty;
    }

    /// <summary>Discards unsaved draft and print settings after explicit user confirmation (PLAT-F01).</summary>
    internal void DiscardForAppClose()
    {
        if (_editing) CloseEditor();
        _printPage?.RevertSettings();
    }

    /// <summary>Before the tab or the application closes. Returns why it has to wait, or null.</summary>
    internal async Task<string?> PrepareCloseAsync()
    {
        if (CloseRefusal is { } refusal) return refusal;
        if (!DraftDirty) return null;
        if (!await LeaveDraft()) return "Heritage má rozepsaný záznam.";
        return await LeavePrintSettings() ? null : "Heritage má neuložené nastavení tisku.";
    }

    private void UpdateRecordCommands()
    {
        bool possible = !_work.Busy && ShownEntry != null;
        FluentButton[] commands = [_edit, _delete, _editGeo, _printRecord];
        if (commands.All(b => b.Enabled == possible)) return;
        foreach (var button in commands) { button.Enabled = possible; _look.Apply(button, _look.Tokens.Canvas); }
    }
}
