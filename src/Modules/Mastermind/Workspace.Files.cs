namespace RadimHub.Mastermind;

internal sealed partial class Workspace
{
    internal const string Filter = "Mapy Mastermind (*.mmind)|*.mmind";
    private string notice = "";
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 5000 };

    private bool Save(bool saveAs)
    {
        CommitInspectorContent();
        if (!saveAs && source is { } current && current.Conflicts()) return ResolveConflict(current);
        try
        {
            string path;
            string? expected;
            if (source == null || saveAs)
            {
                try { using (enterWriter?.Invoke()) managed.EnsureStore(); }
                catch (Exception e) when (MapFile.Expected(e)) { notice = "Spravované úložiště je nedostupné"; }
                using var dialog = new SaveFileDialog { Filter = Filter, DefaultExt = "mmind",
                    InitialDirectory = managed.Folder,
                    Title = "Uložit mapu · Backup V2 zálohuje pouze složku maps",
                    OverwritePrompt = false, FileName = source == null ? "Mapa.mmind" : Path.GetFileName(source.Path) };
                if (dialog.ShowDialog(this) != DialogResult.OK) return false;
                path = Path.GetFullPath(dialog.FileName);
                if (RecoveryFiles.Is(directory, path))
                    throw new IOException("Zvolte jinou cestu než zotavovací kopii.");
                if (FindSession(path) is { } open && open != active)
                    throw new IOException("Tento soubor je otevřený v jiné záložce. Zvolte jiný název, nebo ji nejdřív zavřete.");
                if (library.At(managed.Reference(path)) is { State: not EntryState.Active } kept)
                    throw new IOException($"Tento soubor patří mapě „{kept.Name}“ {(kept.State == EntryState.Trashed ? "v koši" : "v archivu")}. Zvolte jiný název.");
                expected = MapFile.Revision(path);
                if (expected != null && Ask($"Přepsat existující soubor?\n{path}", MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return false;
            }
            else { path = source.Path; expected = source.Revision; }
            using (enterWriter?.Invoke())
            {
                managed.RequireSavePath(path);
                source = MapFile.Write(path, Document, expected, staging: managed.Contains(path) ? managed.Parent : null);
            }
            history.MarkSaved();
            ClearDraft(active);
            ChangeLibrary(l => l.Remember(managed.Reference(path)), notify: false);
            UpdateStatus();
            return true;
        }
        catch (Exception e) when (MapFile.Expected(e)) { Warn(e.Message); return false; }
    }

    /// <summary>Soubor se od otevření změnil nebo zmizel. Nic se nepřepíše bez rozhodnutí uživatele.</summary>
    private bool ResolveConflict(Source current)
    {
        if (!File.Exists(current.Path))
            return Ask($"Soubor není na původním místě nebo je nedostupný:\n{current.Path}\n\nUložit mapu jako nový soubor?",
                MessageBoxButtons.OKCancel, MessageBoxIcon.Warning) == DialogResult.OK && Save(true);
        switch (Ask($"Soubor mezitím změnil jiný program:\n{current.Path}\n\nAno: uložit vaši verzi jako nový soubor."
            + "\nNe: načíst verzi z disku a zahodit vaše změny.\nZrušit: zatím nic neměnit.",
            MessageBoxButtons.YesNoCancel, MessageBoxIcon.Warning))
        {
            case DialogResult.Yes: return Save(true);
            case DialogResult.No:
                try
                {
                    var map = MapFile.Read(current.Path, out var next).Map;
                    ClearDraft(active);
                    LoadMap(map, next, false);
                    return true;
                }
                catch (Exception e) when (MapFile.Expected(e)) { Warn(e.Message); return false; }
            default: return false;
        }
    }

    /// <summary>Vyřeší neuložené změny aktivní mapy. „Neukládat“ samo nic nezahodí, to dělá až volající.</summary>
    private bool Confirm()
    {
        Finish();
        CommitInspectorContent();
        if (!history.Dirty) return true;
        return Ask($"Uložit změny v mapě {DisplayName(active)}?", MessageBoxButtons.YesNoCancel) switch
        {
            DialogResult.Yes => Save(false),
            DialogResult.No => true,
            _ => false
        };
    }

    /// <summary>Non-destructive dirty check for two-phase application close (PLAT-F01).</summary>
    internal bool HasUnsavedChanges
    {
        get
        {
            Finish();
            CommitInspectorContent();
            return sessions.Any(s => s.History.Dirty);
        }
    }

    internal bool SaveForAppClose()
    {
        if (!HasUnsavedChanges) return true;
        var original = active;
        foreach (var session in sessions.Where(s => s.History.Dirty).ToArray())
        {
            Activate(session);
            if (!Save(false)) return false;
        }
        Activate(original);
        return true;
    }

    internal void DiscardForAppClose()
    {
        foreach (var session in sessions) Discard(session);
        UpdateStatus();
    }

    private void Discard(MapSession session)
    {
        ClearDraft(session);
        session.History.MarkSaved();
    }

    /// <summary>
    /// Projde všechny neuložené mapy. Zahození se provede až po rozhodnutí o poslední z nich, aby Zrušit nic neztratilo.
    /// </summary>
    internal bool PrepareClose()
    {
        if (!HasUnsavedChanges) return true;
        var original = active;
        var discarded = new List<MapSession>();
        foreach (var session in sessions.Where(s => s.History.Dirty).ToArray())
        {
            Activate(session);
            if (!Confirm()) return false;
            if (session.History.Dirty) discarded.Add(session);
        }
        foreach (var session in discarded) Discard(session);
        Activate(original);
        UpdateStatus();
        return true;
    }

    internal bool TryFreeze()
    {
        Finish();
        CommitInspectorContent();
        if (sessions.Any(s => s.History.Dirty)) return false;
        frozen = true;
        Enabled = false;
        timer.Stop();
        return true;
    }

    internal void Thaw()
    {
        frozen = false;
        Enabled = true;
        if (!recoveryInitialized) ShownRecovery();
    }

    private void Replace(bool open)
    {
        if (!open) { OpenSession(Map.New(), null, false, keepUntouched: true); return; }
        using var dialog = new OpenFileDialog { Filter = Filter, InitialDirectory = managed.Folder };
        if (dialog.ShowDialog(this) == DialogResult.OK) OpenMap(dialog.FileName);
    }

    private void NewTemplate(Func<Map> create) => OpenSession(create(), null, true);

    /// <summary>Otevře soubor nebo přejde na jeho záložku.</summary>
    internal bool OpenMap(string path)
    {
        if (RecoveryFiles.Is(directory, path))
        {
            Warn("Zotavovací kopii otevírá Mastermind při spuštění.");
            return false;
        }
        try
        {
            if (!LeavesTrash(path)) return false;
            if (FindSession(path) is { } open) Activate(open);
            else if (!OpenSession(MapFile.Read(path, out var next).Map, next, false)) return false;
            ChangeLibrary(l => l.Remember(managed.Reference(path)), notify: false);
            return true;
        }
        catch (Exception e) when (MapFile.Expected(e)) { Warn(e.Message); return false; }
    }

    /// <summary>Nahradí obsah aktivní záložky.</summary>
    internal void LoadMap(Map map, Source? origin, bool recovered)
    {
        Finish(cancel: true);
        map.Validate();
        source = origin;
        active.History = new(map, recovered);
        selectedRelation = null;
        selectedIncomingNode = null;
        selectedGraphic = null;
        selected.Clear();
        selected.Add(map.RootId);
        RefreshMap(true);
    }

    private void ShownRecovery()
    {
        recoveryInitialized = true;
        timer.Tick += (_,_) => WriteDraft();
        string[] copies = RecoveryFiles.Existing(directory);
        MapSession? first = null;
        for (int i = 0; i < copies.Length; i++)
        {
            if (sessions.Count >= MaxOpenMaps && !active.Untouched) break;
            if (Recover(copies[i], copies.Length > 1 ? $" ({i + 1} z {copies.Length})" : "")) first ??= active;
        }
        if (first != null) Activate(first);
    }

    /// <summary>Nabídne jednu zotavovací kopii. Originál se nemění; obnovená mapa zůstává neuložená.</summary>
    private bool Recover(string copy, string position)
    {
        try
        {
            var file = MapFile.Read(copy, out var draft, true);
            var origin = file.Original;
            bool conflict = origin?.Conflicts() == true || origin != null && FindSession(origin.Path) != null;
            string root = file.Map.Sheets.First().Nodes[0].Text.ReplaceLineEndings(" ");
            var answer = Ask($"Obnovit rozpracovanou mapu?{position}\n\n{origin?.Path ?? "Nová neuložená mapa"}"
                + $"\nTéma: {(root.Length > 80 ? root[..80] + "…" : root)}\nUloženo: {File.GetLastWriteTime(copy):g}"
                + (conflict ? "\n\nPůvodní soubor se mezitím změnil nebo chybí. Obnovenou mapu uložte jako nový soubor." : "")
                + "\n\nAno: obnovit. Ne: kopii trvale odstranit. Zrušit: zeptat se příště.", MessageBoxButtons.YesNoCancel);
            if (answer == DialogResult.No)
            {
                using var writes = enterWriter?.Invoke();
                if (!draft.Conflicts()) File.Delete(copy);
                return false;
            }
            if (answer != DialogResult.Yes || !OpenSession(file.Map, conflict ? null : origin, true)) return false;
            active.Recovery = copy;
            active.Draft = draft;
            active.Drafted = file.Map;
            return true;
        }
        catch (Exception e) when (MapFile.Expected(e))
        {
            notice = "Zotavení nedostupné";
            Warn($"Zotavovací kopii nelze načíst. Zůstane zachovaná.\n{copy}\n{e.Message}");
            return false;
        }
    }

    private void ScheduleRecovery()
    {
        if (frozen) return;
        if (history.Dirty) timer.Start();
        else if (active.Draft != null) ClearDraft(active);
    }

    /// <summary>Zapíše zotavovací kopie všech neuložených map, včetně rozepsaného textu v aktivní mapě.</summary>
    internal void WriteDraft()
    {
        timer.Stop();
        if (frozen) return;
        CommitInspectorContent(false);
        var snapshot = PendingGraphicInspector(Document);
        if (editing is { } graphicField && editingGraphic && Document.Graphics.FirstOrDefault(g => g.Id == editId) is { } graphic && graphicField.Text != graphic.Text)
            snapshot = Document with { Graphics = Document.Graphics.Select(g => g.Id == editId ? g with { Text = graphicField.Text } : g).ToArray() };
        else if (editing is { } field && !editingGraphic && scene.Boxes.TryGetValue(editId, out var editBox) && field.Text != editBox.Node.Text)
            snapshot = Document.Change([editId], n => n with { Text = field.Text });
        bool wrote = false, failed = false;
        foreach (var session in sessions)
        {
            var map = session == active ? snapshot : session.Document;
            if (!session.History.Dirty && ReferenceEquals(map, session.Document) || ReferenceEquals(map, session.Drafted)) continue;
            wrote = true;
            failed |= !WriteDraft(session, map);
        }
        if (!wrote) return;
        notice = failed ? "Zotavení selhalo – uložte mapu ručně" : "Zotavovací kopie uložena";
        if (failed) timer.Start();
        UpdateStatus();
    }

    private bool WriteDraft(MapSession session, Map map)
    {
        try
        {
            using var writes = enterWriter?.Invoke();
            Directory.CreateDirectory(directory);
            session.Draft = MapFile.Write(session.Recovery, map, session.Draft?.Revision, session.Source);
            session.Drafted = map;
            return true;
        }
        catch (Exception e) when (MapFile.Expected(e)) { return false; }
    }

    private void ClearDraft(MapSession session)
    {
        notice = "";
        session.Drafted = null;
        if (session.Draft == null) return;
        try
        {
            using var writes = enterWriter?.Invoke();
            if (session.Draft.Conflicts())
            {
                notice = "Kopie se změnila, ponechána na disku";
                session.Recovery = RecoveryFiles.Free(directory, sessions.Select(s => s.Recovery));
            }
            else File.Delete(session.Recovery);
            session.Draft = null;
        }
        catch (Exception e) when (MapFile.Expected(e)) { notice = "Kopii nelze odstranit"; }
    }
}
