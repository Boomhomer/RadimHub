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

    /// <returns>True when the draft is on the disk.</returns>
    internal async Task<bool> SaveDraft()
    {
        if (!_editing || Blocked || _catalog is not { } open || !_editor.IsDirty || !_editor.Check()) return false;
        var draft = _editor.Draft!;
        if (!draft.IsDirty) { _editor.ShowStatus(null); return false; } // an added tag that was already there
        var query = _query;
        _editor.Lock(true);
        _editor.ShowStatus("Ukládám…");
        bool saved = await Run("Uložení záznamu", "Ukládám záznam", (token, _) =>
        {
            string id = draft.Id ?? "";
            var written = _store.Commit(open, c => { if (draft.IsNew) id = c.Add(draft, DateTimeOffset.UtcNow); else c.Edit(draft, DateTimeOffset.UtcNow); }, token);
            return (Loaded: PrepareWritten(written, query), Id: id);
        }, done =>
        {
            _last = (draft.IsNew ? "nový záznam uložen, ID " : "uloženo, ID ") + CatalogText.OneLine(done.Id, 60);
            _editor.Lock(false);
            CloseEditor();
            ShowCatalog(done.Loaded, done.Id);
            if (_selection.IndexOf(done.Id) < 0) ShowNotice("Záznam je uložený, ale neodpovídá hledání nebo filtrům. V galerii se ukáže po jejich zrušení.", error: false);
        });
        if (saved || IsDisposed) return saved;
        _editor.Lock(false);
        // The draft is on the disk and only its display failed. Kept open it would offer to be saved once more.
        if (_outcome == Outcome.Saved || _outcome == Outcome.SavedBefore && _unsure == (draft, draft.Revision)) { CloseEditor(); return true; }
        if (_outcome == Outcome.Uncertain) _unsure = (draft, draft.Revision);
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
