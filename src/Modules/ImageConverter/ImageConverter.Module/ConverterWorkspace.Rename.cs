namespace RadimHub.Modules.ImageConverter;

// IC-E3 (RH-025): rename without conversion, opened from the More menu. It is separate from the conversion: a batch never
// renames an original, and the rename never converts. After the run the list follows the files to their actual names.
internal sealed partial class ConverterWorkspace
{
    private readonly ToolStripMenuItem _rename = MenuItem("RenameFiles", "Přejmenovat soubory…");

    /// <summary>Test hook: called with the dialog when it is shown (instead of waiting for it in a timer).</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Action<PrismRenameDialog>? RenameDialogShownForTest { get; set; }

    private bool CanRename => CanEdit && _items.Count > 0;

    internal void OpenRename()
    {
        if (!CanRename) { SetStatus("Přejmenovat lze jen soubory v seznamu, když Prism nepracuje."); return; }
        // E7-R01: the selection to rename is the one of the rows the user sees.
        if (PendingViewChanged("přejmenování se neotevřelo")) return;
        SaveSelection();
        // The order of the list as sorted gives the sequence numbers. IC-E7: "all" is the whole list (a filter only hides
        // rows); the selection is the selected items that are shown, as for every selection action.
        var all = _sorted.Select(i => i.Path).ToArray();
        var selected = _visible.Select(i => i.Path).Where(_selectedPaths.Contains).ToArray();
        // IC-E6.1: files move while the dialog is open; no cleanup of the managed store meanwhile.
        using var hold = _worklist.Gate.Hold();
        using var dialog = new PrismRenameDialog(all, selected, _dark, Font, BackColor, ApplyRenames);
        if (RenameDialogShownForTest is { } test) dialog.Shown += (_, _) => test(dialog);
        dialog.ShowDialog((Control?)FindForm() ?? this);
    }

    /// <summary>The list, the selection and the results follow every file to the name it actually has now.</summary>
    internal void ApplyRenames(IReadOnlyList<RenameEntry> results)
    {
        var moved = results.Where(r => r.Actual is { } actual && actual != r.Source).ToDictionary(r => r.Source, r => r.Actual!, StringComparer.Ordinal);
        if (moved.Count == 0) return;
        // The displayed rows too: the rebuild reads the selection and the focus from them.
        foreach (var rows in new[] { _items, _sorted, _visible })
            for (int i = 0; i < rows.Count; i++)
                if (moved.TryGetValue(rows[i].Path, out string? path)) rows[i] = rows[i] with { Path = path };
        foreach (var (from, to) in moved)
        {
            if (_selectedPaths.Remove(from)) _selectedPaths.Add(to);
            if (_origins.Remove(from, out string? origin)) _origins[to] = origin;
            // IC-E6: the kept facts follow the file; a rename keeps its content and last write.
            if (_history.Remove(from, out var history)) _history[to] = history;
            if (_writes.Remove(from, out var written)) _writes[to] = written;
            if (_finished.Remove(from, out var finished)) _finished[to] = finished;
            if (_checks.Remove(from, out var check)) _checks[to] = check;
            // A renamed file of the managed store keeps its identity (volume and file ID) under its new name.
            if (_owned.Remove(from, out var owned)) _owned[to] = owned with { Path = Path.GetFullPath(to) };
            if (_arriving.Remove(from)) _arriving.Add(to);
            if (_outcomes.Remove(from, out var row))
                _outcomes[to] = row with { Source = row.Source with { Path = to }, Result = row.Result with { SourcePath = to } };
        }
        _pendingPreview = _previewPath = null;
        Rebuild();
        int renamed = results.Count(r => r.State == RenameState.Renamed), failed = results.Count(r => r.State is RenameState.Failed or RenameState.Skipped);
        SetStatus($"Přejmenováno {renamed:N0} souborů" + (failed > 0 ? $", {failed:N0} se nepřejmenovalo (podrobnosti v dialogu)." : "."));
    }
}
