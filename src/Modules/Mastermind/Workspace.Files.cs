namespace RadimHub.Mastermind;

internal sealed partial class Workspace
{
    private const string Filter = "Mapy Mastermind (*.mmind)|*.mmind";
    private readonly string recovery;
    private Source? source, draft;
    private string notice = "";
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 5000 };

    private void Warn(string message) => MessageBox.Show(this, message, "Mastermind",
        MessageBoxButtons.OK, MessageBoxIcon.Warning);

    private bool Save(bool saveAs)
    {
        CommitInspectorContent();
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
                if (path.Equals(recovery, StringComparison.OrdinalIgnoreCase))
                    throw new IOException("Zvolte jinou cestu než zotavovací kopii.");
                expected = MapFile.Revision(path);
                if (expected != null && MessageBox.Show(this, $"Přepsat existující soubor?\n{path}",
                    "Uložit jako", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2)
                    != DialogResult.Yes) return false;
            }
            else { path = source.Path; expected = source.Revision; }
            using (enterWriter?.Invoke())
            {
                managed.RequireSavePath(path);
                source = MapFile.Write(path, Document, expected, staging: managed.Contains(path) ? managed.Parent : null);
            }
            history.MarkSaved();
            ClearDraft();
            ChangeLibrary(l => l.Remember(managed.Reference(path)), notify: false);
            UpdateStatus();
            return true;
        }
        catch (Exception e) when (MapFile.Expected(e)) { Warn(e.Message); return false; }
    }

    private bool Confirm()
    {
        Finish();
        CommitInspectorContent();
        if (!history.Dirty) return true;
        return MessageBox.Show(this, $"Uložit změny v mapě {title.Text}?", "Mastermind",
            MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question) switch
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
            return history.Dirty;
        }
    }

    internal bool SaveForAppClose()
    {
        if (!HasUnsavedChanges) return true;
        if (!Save(false)) return false;
        ClearDraft();
        history.MarkSaved();
        return true;
    }

    internal void DiscardForAppClose()
    {
        ClearDraft();
        history.MarkSaved();
    }

    internal bool PrepareClose()
    {
        if (!Confirm()) return false;
        ClearDraft();
        history.MarkSaved();
        return true;
    }

    internal bool TryFreeze()
    {
        Finish();
        CommitInspectorContent();
        if (history.Dirty) return false;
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
        if (!open) { NewTemplate(Map.New, false); return; }
        using var dialog = new OpenFileDialog { Filter = Filter, InitialDirectory = managed.Folder };
        if (dialog.ShowDialog(this) == DialogResult.OK) OpenMap(dialog.FileName);
    }

    private void NewTemplate(Func<Map> create, bool dirty = true)
    {
        if (!Confirm()) return;
        ClearDraft();
        LoadMap(create(), null, dirty);
    }

    private void OpenMap(string path)
    {
        if (path.Equals(recovery, StringComparison.OrdinalIgnoreCase))
        {
            Warn("Zotavovací kopii otevírá Mastermind při spuštění.");
            return;
        }
        if (!Confirm()) return;
        try
        {
            var map = MapFile.Read(path, out var next).Map;
            ClearDraft();
            LoadMap(map, next, false);
            ChangeLibrary(l => l.Remember(managed.Reference(path)), notify: false);
        }
        catch (Exception e) when (MapFile.Expected(e)) { Warn(e.Message); }
    }

    internal void LoadMap(Map map, Source? origin, bool recovered)
    {
        map.Validate();
        source = origin;
        history = new(map, recovered);
        selectedRelation = null;
        selectedGraphic = null;
        selected.Clear();
        selected.Add(map.RootId);
        RefreshMap(true);
    }

    private void ShownRecovery()
    {
        recoveryInitialized = true;
        timer.Tick += (_,_) => WriteDraft();
        if (!File.Exists(recovery)) return;
        try
        {
            var file = MapFile.Read(recovery, out draft, true);
            bool conflict = file.Original?.Conflicts() == true;
            var note = conflict ? "Originál se změnil nebo chybí. Obnovenou mapu uložte jako nový soubor."
                : file.Original?.Path ?? "Nová mapa";
            if (MessageBox.Show("Obnovit rozpracovanou mapu?\n" + note + "\nVolba Ne kopii odstraní.",
                "Mastermind", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                LoadMap(file.Map, conflict ? null : file.Original, true);
            else ClearDraft();
        }
        catch (Exception e) when (MapFile.Expected(e))
        {
            draft = null;
            notice = "Zotavení nedostupné";
            Warn($"Zotavovací kopii nelze načíst. Zůstane zachovaná.\n{e.Message}");
        }
    }

    private void ScheduleRecovery()
    {
        if (frozen) return;
        if (history.Dirty) timer.Start();
        else if (draft != null) ClearDraft();
    }

    internal void WriteDraft()
    {
        timer.Stop();
        if (frozen) return;
        CommitInspectorContent(false);
        var snapshot = PendingGraphicInspector(Document);
        if (editing is { } graphicField && editingGraphic && Document.Graphics.FirstOrDefault(g => g.Id == editId) is { } graphic && graphicField.Text != graphic.Text)
            snapshot = Document with { Graphics = Document.Graphics.Select(g => g.Id == editId ? g with { Text = graphicField.Text } : g).ToArray() };
        else if (editing is { } field && !editingGraphic && field.Text != scene.Boxes[editId].Node.Text)
            snapshot = Document.Change([editId], n => n with { Text = field.Text });
        else if (!history.Dirty && ReferenceEquals(snapshot, Document)) return;
        try
        {
            using var writes = enterWriter?.Invoke();
            Directory.CreateDirectory(Path.GetDirectoryName(recovery)!);
            draft = MapFile.Write(recovery, snapshot, draft?.Revision, source);
            notice = "Zotavovací kopie uložena";
        }
        catch (Exception e) when (MapFile.Expected(e)) {
            notice = "Zotavení selhalo – uložte mapu ručně";
            timer.Start();
        }
        UpdateStatus();
    }

    private void ClearDraft()
    {
        timer.Stop();
        notice = "";
        if (draft == null) return;
        try
        {
            using var writes = enterWriter?.Invoke();
            if (draft.Conflicts()) notice = "Kopie se změnila, ponechána na disku";
            else File.Delete(recovery);
            draft = null;
        }
        catch (Exception e) when (MapFile.Expected(e)) { notice = "Kopii nelze odstranit"; }
    }
}
