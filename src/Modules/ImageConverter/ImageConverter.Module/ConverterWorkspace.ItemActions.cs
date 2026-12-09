using RadimHub.Controls;
using RadimHub.ImageProcessing;

namespace RadimHub.Modules.ImageConverter;

// IC-E7 (RH-076, K-07): actions of a list item from its context menu. They act on the item the user points at (the focused
// selected row) and never start a conversion or a download or change a source: the original or the actual result is
// opened with the application of its image type, or shown selected in Explorer, through the shared controlled shell
// actions of RadimHub.Controls (no command line, no Pathfinder dependency). The location is checked in the background;
// a missing, moved or unavailable file, an unpublished or uncertain result is reported in the status line.
internal sealed partial class ConverterWorkspace
{
    private readonly ContextMenuStrip _itemMenu = new() { Name = "ImageItemActions", ShowImageMargin = false, ShowItemToolTips = true };
    private readonly ToolStripMenuItem _openOriginal = MenuItem("OpenOriginal", "Otevřít originál");
    private readonly ToolStripMenuItem _showOriginal = MenuItem("ShowOriginal", "Zobrazit originál v Průzkumníku");
    private readonly ToolStripMenuItem _openResult = MenuItem("OpenResult", "Otevřít výsledek");
    private readonly ToolStripMenuItem _showResult = MenuItem("ShowResult", "Zobrazit výsledek v Průzkumníku");
    private readonly ToolStripMenuItem _copyPath = MenuItem("CopyPath", "Kopírovat cestu");
    private readonly ToolStripMenuItem _copyName = MenuItem("CopyName", "Kopírovat název");
    private readonly ToolStripMenuItem _copyUrl = MenuItem("CopyUrl", "Kopírovat adresu URL");
    private readonly ToolStripMenuItem _itemDetails = MenuItem("ItemDetails", "Úplný detail…");
    private readonly ToolStripMenuItem _itemRemove = MenuItem("ItemRemove", "Odebrat ze seznamu");
    private readonly ToolStripLabel _menuHeader = new() { Name = "ItemMenuTarget", AutoToolTip = false };
    private WorkspaceJobs.Job<string?>? _shellJob;
    /// <summary>E7-R02: the item the open menu belongs to, fixed when it opened (null: no single item, e.g. blank space).</summary>
    private string? _menuTarget;
    internal string? MenuTargetForTest => _menuTarget;

    /// <summary>Test hook: receives the action ("open", "select" or "folder") and its path instead of the shell.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Action<string, string>? ShellActionForTest { get; set; }
    internal ContextMenuStrip ItemMenu => _itemMenu;
    internal Task? ShellActionCompletion => _shellJob?.Finished;

    private void InitializeItemActions()
    {
        _itemMenu.Items.AddRange([_menuHeader, new ToolStripSeparator(), _openOriginal, _showOriginal, new ToolStripSeparator(), _openResult, _showResult, new ToolStripSeparator(),
            _copyPath, _copyName, _copyUrl, new ToolStripSeparator(), _itemDetails, _itemRemove]);
        _openOriginal.ShortcutKeyDisplayString = "Enter";
        _copyPath.ShortcutKeyDisplayString = "Ctrl+Shift+C";
        _itemRemove.ShortcutKeyDisplayString = "Del";
        _openOriginal.Click += (_, _) => OpenOriginal(MenuItemTarget());
        _showOriginal.Click += (_, _) => ShowOriginal(MenuItemTarget());
        _openResult.Click += (_, _) => OpenResult(MenuItemTarget());
        _showResult.Click += (_, _) => ShowResult(MenuItemTarget());
        _copyPath.Click += (_, _) => CopyPaths();
        _copyName.Click += (_, _) => CopyNames();
        _copyUrl.Click += (_, _) => CopyUrls();
        _itemDetails.Click += (_, _) => ShowFullDetails(MenuItemTarget());
        _itemRemove.Click += (_, _) => RemoveSelected();
        _itemMenu.Opening += (_, e) => e.Cancel = !OpenItemMenu();
        _list.ContextMenuStrip = _itemMenu;
        _list.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter && !e.Control && !e.Alt && !e.Shift) { OpenOriginal(); e.Handled = e.SuppressKeyPress = true; }
            else if (e.KeyCode == Keys.C && e.Control && e.Shift) { CopyPaths(); e.Handled = e.SuppressKeyPress = true; }
        };
    }

    /// <summary>
    /// E7-R02: fixes the item of the menu as it opens. Opened by the mouse, it is the row under the pointer (made the only
    /// selected row when it was not selected, as in Explorer); in blank space there is no single item and the actions over
    /// one file stay off. Opened by the keyboard, it is the focused selected row. A search still waiting for its pause is
    /// applied first; when it changed the shown rows, the menu does not open (the user has not seen them yet).
    /// </summary>
    private bool OpenItemMenu()
    {
        var point = _list.TakeContextPoint();
        if (PendingViewChanged("nabídka položky se neotevřela")) return false;
        SaveSelection();
        if (point is { } at)
        {
            int row = _list.HitTest(at).Item?.Index ?? -1;
            if (row >= 0 && row < _visible.Count)
            {
                if (!_selectedPaths.Contains(_visible[row].Path))
                {
                    _list.SelectedIndices.Clear(); _list.SelectedIndices.Add(row); SaveSelection();
                    SelectPreview(); UpdateSummary(); MarkWorklist();
                }
                _list.Items[row].Focused = true;
                _menuTarget = _visible[row].Path;
            }
            else _menuTarget = null;
        }
        else _menuTarget = TargetItem()?.Path;
        UpdateItemActions(MenuItemTarget());
        return true;
    }

    /// <summary>The item fixed when the menu opened, if it is still in the list.</summary>
    private ImageSourceItem? MenuItemTarget() => _menuTarget is { } path ? _items.FirstOrDefault(i => i.Path == path) : null;

    /// <summary>The item the actions act on: the focused row when it is selected, else the first selected shown row.</summary>
    private ImageSourceItem? TargetItem()
    {
        int focused = _list.IsHandleCreated ? _list.FocusedItem?.Index ?? -1 : -1;
        if (focused >= 0 && focused < _visible.Count && _selectedPaths.Contains(_visible[focused].Path)) return _visible[focused];
        return _visible.FirstOrDefault(i => _selectedPaths.Contains(i.Path));
    }

    /// <summary>
    /// The actual published result of an item (the first file of a multi-page result), or why there is none. A result of
    /// earlier work counts only as it was known; whether its file still exists is checked when the action runs.
    /// </summary>
    private (string? Path, string? Problem) ResultFile(ImageSourceItem item)
    {
        if (_batchWork is not null && _runningPaths.Contains(item.Path) || _startingPaths.Contains(item.Path))
            return (null, "Položka je v běžící dávce; výsledek bude k dispozici po jejím dokončení.");
        if (_outcomes.TryGetValue(item.Path, out var row))
        {
            if (row.Result.Error?.Code == ImageErrorCode.PublicationUncertain)
                return (null, "Publikace výsledku je neurčitá; Prism výstup nepovažuje za potvrzený. Ověřte ručně výstupní složku.");
            string? output = row.Result.PageOutputs.IsDefaultOrEmpty ? row.Result.Image?.OutputPath : row.Result.PageOutputs[0];
            return row.Result.State == BatchItemState.Completed && !string.IsNullOrEmpty(output) ? (output, null)
                : (null, "Výsledek nebyl publikován (" + StateText(item) + ").");
        }
        if (_history.TryGetValue(item.Path, out var earlier))
        {
            if (earlier.Interrupted) return (null, "Dávka byla přerušena; zda vznikl výstup, není známo. Zkontrolujte výstupní složku ručně.");
            if (earlier.Uncertain) return (null, "Publikace dřívějšího výsledku je neurčitá. Ověřte ručně výstupní složku.");
            return earlier.State == BatchItemState.Completed && earlier.Outputs.Count > 0 ? (earlier.Outputs[0], null)
                : (null, "Dřívější výsledek nebyl publikován.");
        }
        return (null, "Položka zatím nemá výsledek konverze.");
    }

    /// <summary>While the menu is open its fixed item counts; otherwise the focused selected row.</summary>
    private void UpdateItemActions() => UpdateItemActions(_itemMenu.Visible ? MenuItemTarget() : TargetItem());

    private void UpdateItemActions(ImageSourceItem? item)
    {
        int count = _visible.Count(i => _selectedPaths.Contains(i.Path));
        _menuHeader.Text = item is not null ? Path.GetFileName(item.Path) : count > 0 ? "Žádná položka pod ukazatelem" : "Žádná položka";
        _menuHeader.ToolTipText = item?.Path;
        bool idle = !_stopping && _shellJob is null;
        _openOriginal.Enabled = _showOriginal.Enabled = idle && item is not null;
        var (result, problem) = item is null ? (null, "Vyberte položku.") : ResultFile(item);
        _openResult.Enabled = _showResult.Enabled = idle && result is not null;
        _openResult.ToolTipText = _showResult.ToolTipText = result ?? problem;
        _openOriginal.ToolTipText = _showOriginal.ToolTipText = item?.Path;
        _copyPath.Text = count > 1 ? $"Kopírovat cesty ({count:N0})" : "Kopírovat cestu";
        _copyName.Text = count > 1 ? $"Kopírovat názvy ({count:N0})" : "Kopírovat název";
        _copyPath.Enabled = _copyName.Enabled = !_stopping && count > 0;
        _copyUrl.Enabled = !_stopping && _visible.Any(i => _selectedPaths.Contains(i.Path) && Origin(i.Path) is not null);
        _copyUrl.ToolTipText = _copyUrl.Enabled ? "Původní zobrazitelná adresa staženého obrázku (bez přihlašovacích údajů)." : "Vybraná položka nebyla stažena z adresy URL.";
        _itemDetails.Enabled = !_stopping && item is not null;
        _itemRemove.Enabled = CanEdit && count > 0;
    }

    /// <summary>
    /// The item of a keyboard command or a direct call: a pending search is applied first (E7-R01); false when that changed
    /// the shown rows, so the command stops.
    /// </summary>
    private bool TryCurrentTarget(out ImageSourceItem? item)
    {
        item = null;
        if (PendingViewChanged("akce položky se neprovedla")) return false;
        SaveSelection(); item = TargetItem();
        return true;
    }

    internal void OpenOriginal() { if (TryCurrentTarget(out var item)) OpenOriginal(item); }
    internal void ShowOriginal() { if (TryCurrentTarget(out var item)) ShowOriginal(item); }
    internal void OpenResult() { if (TryCurrentTarget(out var item)) OpenResult(item); }
    internal void ShowResult() { if (TryCurrentTarget(out var item)) ShowResult(item); }

    private void OpenOriginal(ImageSourceItem? item)
    {
        if (item is null) { SetStatus("Vyberte položku, jejíž originál chcete otevřít."); return; }
        RunShell("open", item.Path, "Originál");
    }

    private void ShowOriginal(ImageSourceItem? item)
    {
        if (item is null) { SetStatus("Vyberte položku, jejíž originál chcete zobrazit."); return; }
        RunShell("select", item.Path, "Originál");
    }

    private void OpenResult(ImageSourceItem? item)
    {
        if (item is null) { SetStatus("Vyberte položku s výsledkem."); return; }
        var (path, problem) = ResultFile(item);
        if (path is null) { SetStatus(problem!); return; }
        RunShell("open", path, "Výsledek");
    }

    private void ShowResult(ImageSourceItem? item)
    {
        if (item is null) { SetStatus("Vyberte položku s výsledkem."); return; }
        var (path, problem) = ResultFile(item);
        if (path is null) { SetStatus(problem!); return; }
        RunShell("select", path, "Výsledek");
    }

    /// <summary>
    /// Checks the location and performs the shell action in the background (a network location may not answer at once). A
    /// file that is gone shows its folder when that still exists; nothing else is opened in its place.
    /// </summary>
    private void RunShell(string action, string path, string what)
    {
        if (_stopping || _shellJob is not null) return;
        var test = ShellActionForTest;
        try
        {
            _shellJob = _jobs.StartInternal(token =>
            {
                token.ThrowIfCancellationRequested();
                var check = ShellLocations.Check(path);
                if (!check.Ready)
                {
                    if (action == "select" && check.State == ShellLocationState.Missing && check.Folder is { } folder)
                    {
                        if (test is not null) test("folder", folder);
                        else if (ShellLocations.OpenFolder(folder) is { } failed) return Task.FromResult<string?>(what + ": " + failed);
                        return Task.FromResult<string?>(what + ": " + check.Problem + " Otevřena je jeho původní složka " + folder + ".");
                    }
                    return Task.FromResult<string?>(what + ": " + check.Problem + " " + path);
                }
                if (action == "open" && !ImageFormats.IsImagePath(path))
                    return Task.FromResult<string?>(what + ": soubor nemá příponu podporovaného obrázku, Prism ho neotevírá. " + path);
                if (test is not null) { test(action, Path.GetFullPath(path)); return Task.FromResult<string?>(null); }
                string? problem = action == "open" ? ShellLocations.OpenFile(path, ImageFormats.IsImagePath) : ShellLocations.ShowInFolder(path);
                return Task.FromResult(problem is null ? null : what + ": " + problem);
            });
            SetStatus(action == "open" ? $"{what}: otevírám {Path.GetFileName(path)}…" : $"{what}: zobrazuji {Path.GetFileName(path)} v Průzkumníku…");
            UpdateItemActions(); Kick();
        }
        catch (InvalidOperationException e) { SetStatus(e.Message); }
    }

    private void PollShell()
    {
        if (_shellJob is not { Finished.IsCompleted: true } job) return;
        string? problem = job.HasValue ? job.Take() : job.Error is OperationCanceledException ? null : "Akci nelze provést: " + job.Error?.Message;
        _jobs.Release(job); _shellJob = null;
        SetStatus(problem ?? "Hotovo. Soubor se otevřel v jeho aplikaci, nebo v Průzkumníku.");
        UpdateItemActions();
    }

    internal void CopyPaths() => Copy(i => i.Path, "cesty", "cestu");
    internal void CopyNames() => Copy(i => Path.GetFileName(i.Path), "názvy", "název");
    internal void CopyUrls() => Copy(i => Origin(i.Path), "adresy URL", "adresu URL");

    /// <summary>Copies a value of every selected shown item, one per line, in the order of the list.</summary>
    private void Copy(Func<ImageSourceItem, string?> value, string many, string one)
    {
        if (!_itemMenu.Visible && PendingViewChanged("nic se nezkopírovalo")) return;
        SaveSelection();
        var values = _visible.Where(i => _selectedPaths.Contains(i.Path)).Select(value).OfType<string>().ToArray();
        if (values.Length == 0) { SetStatus("Vybrané zobrazené položky nemají co zkopírovat."); return; }
        try
        {
            Clipboard.SetDataObject(string.Join("\r\n", values), true, 5, 100);
            SetStatus(values.Length == 1 ? $"Zkopírováno: {one} {values[0]}" : $"Zkopírovány {many} {values.Length:N0} položek.");
        }
        catch (System.Runtime.InteropServices.ExternalException e) { SetStatus("Schránka není dostupná: " + e.Message); }
    }

    private void DisposeItemActions() => _itemMenu.Dispose();
}
