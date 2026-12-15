using RadimHub.Profiles;

namespace RadimHub.Modules.ImageConverter;

internal enum ProfileImportChoice { Replace, Copy, Cancel }

// SET-04: the management of the profile library in the module itself (before only in Settings › Profily): rename,
// duplicate, default, remove, export and import over the same ProfileStore, its validation and its conflict rules.
// The working settings never change here unless the active profile is replaced by an import and the user discards.
internal sealed partial class ConverterWorkspace
{
    private readonly ToolStripMenuItem _renameProfile = MenuItem("RenameProfile", "Přejmenovat…");
    private readonly ToolStripMenuItem _duplicateProfile = MenuItem("DuplicateProfile", "Duplikovat…");
    private readonly ToolStripMenuItem _defaultProfile = MenuItem("DefaultProfile", "Výchozí profil");
    private readonly ToolStripMenuItem _removeProfile = MenuItem("RemoveProfile", "Odstranit…");
    private readonly ToolStripMenuItem _exportProfile = MenuItem("ExportProfile", "Exportovat…");
    private readonly ToolStripMenuItem _importProfile = MenuItem("ImportProfile", "Importovat…");
    private Guid? _defaultProfileId;

    /// <summary>Test hook: answers a confirmation (text) without a dialog.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Func<string, bool>? ProfileConfirmForTest { get; set; }
    /// <summary>Test hook: the file for export (true) or import (false); null cancels.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Func<bool, string?>? ProfileFileForTest { get; set; }
    /// <summary>Test hook: the answer to an import conflict (true = the same ID exists).</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Func<bool, ProfileImportChoice>? ProfileImportForTest { get; set; }

    internal Guid? DefaultProfileId => _defaultProfileId;

    private void InitializeLibraryActions()
    {
        _defaultProfile.CheckOnClick = false;
        _profileMenu.Items.AddRange([new ToolStripSeparator(), _renameProfile, _duplicateProfile, _defaultProfile, _removeProfile,
            new ToolStripSeparator(), _exportProfile, _importProfile]);
        _renameProfile.Click += (_, _) => RenameProfile();
        _duplicateProfile.Click += (_, _) => DuplicateProfile();
        _defaultProfile.Click += (_, _) => ToggleDefaultProfile();
        _removeProfile.Click += (_, _) => RemoveProfile();
        _exportProfile.Click += (_, _) => ExportProfile();
        _importProfile.Click += (_, _) => ImportProfile();
        _defaultProfile.ToolTipText = "Výchozí profil se použije, když pracovní nastavení nemá vlastní profil.";
    }

    private void UpdateLibraryActions(bool editable)
    {
        bool active = editable && _draft is not null;
        _renameProfile.Enabled = _duplicateProfile.Enabled = _defaultProfile.Enabled = _removeProfile.Enabled = _exportProfile.Enabled = active;
        _importProfile.Enabled = editable;
        try { _defaultProfileId = _store.Profiles?.Inspect().DefaultId; }
        catch (Exception error) when (error is InvalidDataException or IOException or UnauthorizedAccessException or InvalidOperationException)
        { _defaultProfileId = null; }
        _defaultProfile.Checked = _draft is { } draft && _defaultProfileId == draft.Id;
        _defaultProfile.Text = _defaultProfile.Checked ? "Zrušit výchozí profil" : "Nastavit jako výchozí";
        _defaultProfile.AccessibleName = _defaultProfile.Text;
    }

    private static bool Expected(Exception error) => error is InvalidDataException or IOException or UnauthorizedAccessException or
        InvalidOperationException or KeyNotFoundException or System.Text.Json.JsonException or ArgumentException;

    private string NameProblem(Exception error) => error switch
    {
        ProfileConflictException { Conflict: ProfileConflict.Name } => "Profil s tímto názvem už existuje. Zvolte jiný název.",
        InvalidDataException => error.Message,
        _ => "Změnu profilu se nepodařilo uložit. " + error.Message
    };

    /// <summary>Renames the active profile; the working settings stay as they are.</summary>
    internal bool RenameProfile()
    {
        if (!ProfilesEditable || _draft is not { } draft) return false;
        var profiles = _store.Profiles!;
        string? renamed = null;
        string? Try(string name)
        {
            try { profiles.Reload(); renamed = profiles.Rename(draft.Id, name).Name; return null; }
            catch (Exception error) when (Expected(error)) { return NameProblem(error); }
        }
        if (!(ProfileNameForTest ?? ((s, t) => AskProfileName(s, t, "Přejmenovat profil", "Nový název profilu", "Přejmenovat")))(ActiveProfileName ?? "", Try) || renamed is null)
        { UpdateProfileControls(); return false; }
        RefreshProfiles();
        SetStatus($"Profil přejmenován na „{renamed}“.");
        return true;
    }

    /// <summary>Stores a copy of the active profile (its saved version) under a new name; the active profile stays.</summary>
    internal bool DuplicateProfile()
    {
        if (!ProfilesEditable || _draft is not { } draft) return false;
        var profiles = _store.Profiles!;
        string? copy = null;
        string? Try(string name)
        {
            try { profiles.Reload(); copy = profiles.Duplicate(draft.Id, name).Name; return null; }
            catch (Exception error) when (Expected(error)) { return NameProblem(error); }
        }
        if (!(ProfileNameForTest ?? ((s, t) => AskProfileName(s, t, "Duplikovat profil", "Název kopie", "Duplikovat")))(SuggestProfileName(), Try) || copy is null)
        { UpdateProfileControls(); return false; }
        RefreshProfiles();
        SetStatus($"Uložená verze profilu zkopírována jako „{copy}“.");
        return true;
    }

    /// <summary>Makes the active profile the default, or clears the default when it already is.</summary>
    internal bool ToggleDefaultProfile()
    {
        if (!ProfilesEditable || _draft is not { } draft) return false;
        string name = ActiveProfileName ?? "profil";
        bool clear;
        try
        {
            var profiles = _store.Profiles!;
            profiles.Reload();
            clear = profiles.Inspect().DefaultId == draft.Id;
            profiles.SetDefault(clear ? null : draft.Id);
        }
        catch (Exception error) when (Expected(error)) { SetStatus("Výchozí profil se nepodařilo změnit. " + error.Message); return false; }
        RefreshProfiles();
        SetStatus(clear ? $"„{name}“ už není výchozí profil." : $"„{name}“ je výchozí profil.");
        return true;
    }

    /// <summary>Removes the active profile after a confirmation; the working settings stay without a profile.</summary>
    internal bool RemoveProfile()
    {
        if (!ProfilesEditable || _draft is not { } draft) return false;
        string name = ActiveProfileName ?? "profil";
        if (!(ProfileConfirmForTest ?? AskConfirm)($"Odstranit uložený profil „{name}“? Pracovní nastavení zůstane beze změny, jen nebude v profilu."))
            return false;
        try
        {
            _store.Profiles!.Reload();
            _store.Profiles.Remove(draft.Id);
        }
        catch (Exception error) when (Expected(error)) { SetStatus("Profil se nepodařilo odstranit. " + error.Message); RefreshProfiles(); return false; }
        _draft = null;
        _profileBaseline = null;
        RefreshProfiles();
        PersistDraft();
        SetStatus($"Profil „{name}“ byl odstraněn. Pracovní nastavení zůstalo.");
        return true;
    }

    /// <summary>Exports the saved version of the active profile into a new file; an existing file is never overwritten.</summary>
    internal bool ExportProfile()
    {
        if (!ProfilesEditable || _draft is not { } draft) return false;
        string? path = (ProfileFileForTest ?? AskProfileFile)(true);
        if (path is null) return false;
        try
        {
            byte[] bytes = _store.Profiles!.Export(draft.Id);
            using var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            output.Write(bytes);
            output.Flush(true);
        }
        catch (IOException) when (File.Exists(path)) { SetStatus("Soubor už existuje a nebyl přepsán. Zvolte jiný název."); return false; }
        catch (Exception error) when (Expected(error)) { SetStatus("Profil se nepodařilo exportovat. " + error.Message); return false; }
        SetStatus($"Uložená verze profilu „{ActiveProfileName}“ exportována." + (ProfileDirty ? " Neuložené změny export neobsahuje." : ""));
        return true;
    }

    /// <summary>Imports a profile file; a conflict asks to replace the same ID or to keep a copy under a new name.</summary>
    internal bool ImportProfile()
    {
        if (!ProfilesEditable) return false;
        string? path = (ProfileFileForTest ?? AskProfileFile)(false);
        if (path is null) return false;
        var profiles = _store.Profiles!;
        ProfileInfo? imported = null;
        try
        {
            byte[] bytes = ReadBounded(path, 1024 * 1024);
            profiles.Reload();
            try { imported = profiles.Import(bytes); }
            catch (ProfileConflictException conflict)
            {
                var choice = (ProfileImportForTest ?? AskImportConflict)(conflict.Conflict == ProfileConflict.Id);
                if (choice == ProfileImportChoice.Replace && conflict.Conflict == ProfileConflict.Id)
                    imported = profiles.Import(bytes, ProfileImportMode.ReplaceById);
                else if (choice == ProfileImportChoice.Copy)
                {
                    string? Try(string name)
                    {
                        try { profiles.Reload(); imported = profiles.Import(bytes, ProfileImportMode.Copy, name); return null; }
                        catch (Exception error) when (Expected(error)) { return NameProblem(error); }
                    }
                    (ProfileNameForTest ?? ((s, t) => AskProfileName(s, t, "Importovat jako kopii", "Název importovaného profilu", "Importovat")))(UniqueName("Importovaný profil"), Try);
                }
            }
        }
        catch (Exception error) when (Expected(error))
        {
            SetStatus("Profil se nepodařilo importovat. Soubor musí být export profilu Prism (JSON, nejvýše 1 MiB). " + error.Message);
            return false;
        }
        if (imported is null) { UpdateProfileControls(); return false; }
        if (_draft is { } draft && draft.Id == imported.Id)
        {
            // The active profile was replaced: the working settings stay; Zahodit změny loads the imported version.
            ReopenDraft(draft.Id);
            SetStatus($"Aktivní profil „{imported.Name}“ byl nahrazen importem. Pracovní nastavení zůstalo; Zahodit změny načte importovanou verzi.");
            return true;
        }
        RefreshProfiles();
        SetStatus($"Profil „{imported.Name}“ importován. Vyberte ho v seznamu profilů.");
        return true;
    }

    private string UniqueName(string stem)
    {
        string name = stem;
        for (int n = 2; _profileList.Any(p => p.Name.Equals(name, StringComparison.CurrentCultureIgnoreCase)); n++) name = stem + " " + n;
        return name;
    }

    private static byte[] ReadBounded(string path, int limit)
    {
        using var input = File.OpenRead(path);
        if (input.Length > limit) throw new InvalidDataException("Soubor překročil velikostní limit.");
        byte[] bytes = new byte[input.Length];
        input.ReadExactly(bytes);
        return bytes;
    }

    // ---- dialogs -----------------------------------------------------------------------------------------------------

    private string? AskProfileFile(bool save)
    {
        using FileDialog dialog = save
            ? new SaveFileDialog { OverwritePrompt = false, FileName = (ActiveProfileName ?? "profil") + ".json", Title = "Exportovat profil" }
            : new OpenFileDialog { Title = "Importovat profil" };
        dialog.Filter = "Profil Prism (*.json)|*.json";
        dialog.DefaultExt = "json";
        return dialog.ShowDialog(FindForm()) == DialogResult.OK ? dialog.FileName : null;
    }

    private bool AskConfirm(string text)
    {
        using var dialog = DialogShell("ProfileConfirmDialog", "Odstranit profil", new(480, 140));
        var layout = DialogLayout(dialog);
        layout.Controls.Add(new Label { Name = "ProfileConfirmText", Text = text, AutoSize = true, MaximumSize = new(448, 0), UseMnemonic = false }, 0, 0);
        var remove = DialogButton(dialog, "ConfirmRemoveProfile", "Odstranit", DialogResult.Yes, primary: true);
        var stay = DialogButton(dialog, "KeepProfile", "Zůstat", DialogResult.Cancel);
        layout.Controls.Add(DialogButtons(remove, stay), 0, 3);
        dialog.AcceptButton = stay; dialog.CancelButton = stay; dialog.ActiveControl = stay;
        return dialog.ShowDialog(FindForm()) == DialogResult.Yes;
    }

    private ProfileImportChoice AskImportConflict(bool sameId)
    {
        using var dialog = DialogShell("ProfileImportDialog", "Konflikt při importu", new(500, 150));
        var layout = DialogLayout(dialog);
        layout.Controls.Add(new Label
        {
            AutoSize = true, MaximumSize = new(468, 0), UseMnemonic = false,
            Text = sameId ? "Profil se stejným ID už v knihovně je. Nahradit ho importovanou verzí, nebo uložit kopii pod novým názvem?"
                : "Profil se stejným názvem už v knihovně je. Uložit kopii pod novým názvem?"
        }, 0, 0);
        var buttons = new List<Control>();
        if (sameId) buttons.Add(DialogButton(dialog, "ReplaceProfile", "Nahradit", DialogResult.Yes));
        var copy = DialogButton(dialog, "CopyProfile", "Uložit kopii", DialogResult.No, primary: true);
        var cancel = DialogButton(dialog, "CancelImport", "Zrušit", DialogResult.Cancel);
        buttons.Add(copy); buttons.Add(cancel);
        layout.Controls.Add(DialogButtons([.. buttons]), 0, 3);
        dialog.AcceptButton = copy; dialog.CancelButton = cancel;
        return dialog.ShowDialog(FindForm()) switch
        {
            DialogResult.Yes => ProfileImportChoice.Replace,
            DialogResult.No => ProfileImportChoice.Copy,
            _ => ProfileImportChoice.Cancel
        };
    }
}
