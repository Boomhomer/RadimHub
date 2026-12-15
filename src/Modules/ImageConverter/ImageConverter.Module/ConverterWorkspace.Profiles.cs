using RadimHub.Contracts;
using RadimHub.Controls;
using RadimHub.Profiles;
using RadimHub.Storage;
using RadimHub.VisualIdentity;

namespace RadimHub.Modules.ImageConverter;

internal enum ProfileSwitch { Save, Discard, Stay }

// Working profile in the sidebar. The working draft (workspace.json) is autosaved as before; the selected profile changes
// only by an explicit Uložit, Uložit jako nový or by switching with a confirmed save. Profile controls live in the basic
// settings stack, so a running batch disables them together with the settings it snapshotted.
internal sealed partial class ConverterWorkspace
{
    private const string NoProfile = "(bez profilu)";
    private readonly ConverterLabel _profileCaption = new() { Name = "ProfileCaption", Text = "Pracovní profil", AutoSize = true, Margin = new(0, 4, 0, 6), UseMnemonic = false };
    private readonly FluentComboBox _profileChoice = new()
    {
        Name = "ProfileChoice", AccessibleName = "Pracovní profil", DropDownStyle = ComboBoxStyle.DropDownList,
        IntegralHeight = true, Margin = new(0, 0, 0, 4)
    };
    private readonly ConverterLabel _profileState = new() { Name = "ProfileState", AutoSize = false, Height = 22, Margin = new(0, 0, 0, 6), UseMnemonic = false, AccessibleName = "Stav profilu" };
    private readonly FluentSplitButton _profileActions = new("Uložit do profilu", "Další akce profilu") { Name = "ProfileActions", Margin = new(0, 0, 0, 16) };
    private readonly ContextMenuStrip _profileMenu = new() { Name = "ProfileActionsMenu", ShowImageMargin = false };
    private readonly ToolStripMenuItem _saveProfileAs = MenuItem("SaveProfileAs", "Uložit jako nový…");
    private readonly ToolStripMenuItem _discardProfile = MenuItem("DiscardProfileChanges", "Zahodit změny");
    private readonly Font _profileDirtyFont = new("Segoe UI", 9, FontStyle.Bold);
    private ProfileStore<ConverterProfile>.Draft? _draft;
    private ConverterProfile? _profileBaseline;
    private IReadOnlyList<ProfileInfo> _profileList = [];
    private string? _profileProblem;
    private bool _fillingProfiles;
    private string? _profileNote;

    /// <summary>Answers the unsaved-changes question (current profile name, target name) without a dialog.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Func<string, string, ProfileSwitch>? ProfileSwitchForTest { get; set; }
    /// <summary>Replaces the name dialog: receives the suggested name and the create callback (null = created, else the error).</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Func<string, Func<string, string?>, bool>? ProfileNameForTest { get; set; }

    internal Guid? ActiveProfileId => _draft?.Id;
    internal string? ActiveProfileName => _draft is { } draft ? _profileList.FirstOrDefault(p => p.Id == draft.Id)?.Name : null;
    internal bool ProfileDirty => _draft is not null && _profileBaseline is not null && CurrentProfile != _profileBaseline;
    internal string ProfileStateText => _profileState.Text;
    private ConverterProfile CurrentProfile => ConverterProfile.From(_settings.ForStorage(Settings));
    private bool ProfilesEditable => _settings.Enabled && _store.Profiles is not null;

    /// <summary>
    /// The active profile comes from the workspace document, written together with the draft. Only a missing or unreadable
    /// document (new installation, interrupted initialization) falls back to the library's preferred profile.
    /// </summary>
    private void InitializeProfiles(ConverterLoad load)
    {
        Control[] controls = [_profileCaption, _profileChoice, _profileState, _profileActions];
        for (int i = 0; i < controls.Length; i++)
        {
            _settings.Basic.Controls.Add(controls[i]);
            _settings.Basic.Controls.SetChildIndex(controls[i], i);
        }
        _profileActions.ActionButton.Name = "SaveProfile";
        _profileActions.MenuButton.Name = "ProfileMenu";
        _profileMenu.Items.AddRange([_saveProfileAs, _discardProfile]);
        InitializeLibraryActions();
        InitializePresets();
        _profileActions.ActionButton.Click += (_, _) => { if (_draft is null) SaveProfileAs(); else SaveProfile(); };
        _profileActions.MenuButton.Click += (_, _) =>
        {
            UpdateProfileControls();
            _profileMenu.Show(_profileActions, new Point(0, _profileActions.Height));
        };
        _saveProfileAs.Click += (_, _) => SaveProfileAs();
        _discardProfile.Click += (_, _) => DiscardProfileChanges();
        _profileChoice.DropDown += (_, _) => RefreshProfiles();
        _profileChoice.SelectionChangeCommitted += (_, _) =>
        {
            if (_fillingProfiles) return;
            int index = _profileChoice.SelectedIndex - (_draft is null ? 1 : 0);
            if (index >= 0 && index < _profileList.Count) SelectProfile(_profileList[index].Id);
            else UpdateProfileControls();
        };
        _settings.SettingsChanged += (_, _) => UpdateProfileControls();
        _tips.SetToolTip(_profileActions.ActionButton, "Uloží aktuální nastavení do vybraného profilu. Běžné změny se do profilu samy neukládají.");
        bool stored = load.Kind is ConverterLoadKind.Current or ConverterLoadKind.Migrated;
        RefreshProfiles(adoptPreferred: !stored, attach: stored ? load.State.ProfileId : null);
        if (stored && load.State.ProfileId is not null && _draft is null && _profileProblem is null)
            _profileNote = "Profil, ke kterému patřilo pracovní nastavení, už neexistuje. Nastavení zůstalo; můžete ho uložit jako nový profil.";
        RememberActiveProfile();
    }

    /// <summary>Best effort: the library's last active choice follows the profile attached to the draft.</summary>
    private void RememberActiveProfile()
    {
        if (_draft is not { } draft || _store.Profiles is not { } profiles) return;
        try
        {
            if (profiles.Inspect().LastActiveId != draft.Id) profiles.SetLastActive(draft.Id);
        }
        catch (Exception error) when (error is InvalidDataException or IOException or UnauthorizedAccessException or
            InvalidOperationException or KeyNotFoundException) { }
    }

    /// <summary>
    /// Reads the library again; keeps the active profile while it exists. Without an active profile it attaches
    /// <paramref name="attach"/> when that profile exists, or the preferred profile on request.
    /// </summary>
    private void RefreshProfiles(bool adoptPreferred = false, Guid? attach = null)
    {
        var profiles = _store.Profiles;
        _profileProblem = null;
        if (profiles is null)
        {
            _draft = null; _profileBaseline = null; _profileList = [];
            _profileProblem = _store.ProfilesError ?? "Profily nejsou dostupné.";
            UpdateProfileControls();
            return;
        }
        try
        {
            profiles.Reload();
            var selection = profiles.Inspect();
            _profileList = selection.Profiles.OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase).ToArray();
            if (_draft is { } draft && _profileList.All(p => p.Id != draft.Id))
            {
                _draft = null; _profileBaseline = null;
                SetStatus("Aktivní profil byl mezitím odstraněn. Aktuální nastavení zůstalo; můžete ho uložit jako nový profil.");
            }
            if (_draft is null && attach is Guid attached && _profileList.Any(p => p.Id == attached)) Adopt(profiles.BeginDraft(attached));
            if (_draft is null && adoptPreferred && selection.PreferredId is Guid preferred) Adopt(profiles.BeginDraft(preferred));
        }
        catch (Exception error) when (error is InvalidDataException or IOException or UnauthorizedAccessException or InvalidOperationException or KeyNotFoundException)
        {
            _draft = null; _profileBaseline = null; _profileList = [];
            _profileProblem = "Knihovnu profilů nelze načíst. " + error.Message;
        }
        UpdateProfileControls();
    }

    private void Adopt(ProfileStore<ConverterProfile>.Draft draft)
    {
        _draft = draft;
        _profileBaseline = ConverterRules.Effective(draft.Value.ToSettings(_batch));
    }

    /// <summary>Switches to another profile; unsaved changes of the active one are saved, discarded or kept on request.</summary>
    internal bool SelectProfile(Guid id)
    {
        if (!ProfilesEditable || id == _draft?.Id) { UpdateProfileControls(); return false; }
        var profiles = _store.Profiles!;
        string target = _profileList.FirstOrDefault(p => p.Id == id)?.Name ?? "vybraný profil";
        if (ProfileDirty)
        {
            var answer = (ProfileSwitchForTest ?? AskProfileSwitch)(ActiveProfileName ?? "", target);
            if (answer == ProfileSwitch.Stay || (answer == ProfileSwitch.Save && !SaveProfile()))
            {
                UpdateProfileControls();
                return false;
            }
        }
        if (!LoadProfile(profiles, id, out bool persisted)) return false;
        if (!persisted)
        {
            SetStatus($"Profil „{target}“ je načtený, ale pracovní nastavení se nepodařilo uložit. Po restartu platí předchozí profil.");
            return true;
        }
        try { profiles.SetLastActive(id); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException or KeyNotFoundException)
        {
            SetStatus($"Profil „{target}“ je načtený, ale jeho výběr se nepodařilo zapamatovat. " + error.Message);
            return true;
        }
        SetStatus($"Načten profil „{target}“.");
        return true;
    }

    /// <param name="persisted">The draft and its profile were written together; only then may the switch be remembered.</param>
    private bool LoadProfile(ProfileStore<ConverterProfile> profiles, Guid id, out bool persisted)
    {
        persisted = false;
        ProfileStore<ConverterProfile>.Draft draft;
        try
        {
            profiles.Reload();
            draft = profiles.BeginDraft(id);
        }
        catch (Exception error) when (error is InvalidDataException or IOException or UnauthorizedAccessException or InvalidOperationException or KeyNotFoundException)
        {
            SetStatus(error is KeyNotFoundException ? "Profil už neexistuje." : "Profil nelze načíst. " + error.Message);
            RefreshProfiles();
            return false;
        }
        _settings.Restore(draft.Value.ToSettings(_batch));
        Adopt(draft);
        RefreshProfiles();
        persisted = PersistDraft();
        UpdateSummary(); UpdateActions(); UpdateOutputLocation();
        return true;
    }

    /// <summary>Explicitly stores the current settings in the active profile.</summary>
    internal bool SaveProfile()
    {
        if (!ProfilesEditable || _draft is not { } draft) return false;
        var value = CurrentProfile;
        string name = ActiveProfileName ?? "profil";
        try { ConverterRules.ValidateProfile(value); }
        catch (InvalidDataException error) { SetStatus("Profil nelze uložit: " + error.Message); return false; }
        try
        {
            draft.Value = value;
            draft.Save();
        }
        catch (Exception error) when (error is ProfileConflictException or DocumentChangedException)
        {
            // The stored profile changed elsewhere. Keep the working settings, take the new state as the baseline:
            // a second Uložit then overwrites knowingly, Zahodit loads the stored version.
            ReopenDraft(draft.Id);
            SetStatus($"Profil „{name}“ byl mezitím změněn nebo odstraněn jinde. Vaše nastavení zůstalo; zkontrolujte ho a uložte znovu.");
            return false;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException or InvalidDataException)
        {
            SetStatus($"Profil „{name}“ se nepodařilo uložit. " + error.Message);
            return false;
        }
        _profileBaseline = ConverterRules.Effective(draft.Value.ToSettings(_batch));
        PersistDraft();
        SetStatus($"Nastavení uloženo do profilu „{name}“.");
        UpdateProfileControls();
        return true;
    }

    private void ReopenDraft(Guid id)
    {
        try
        {
            _store.Profiles!.Reload();
            Adopt(_store.Profiles.BeginDraft(id));
        }
        catch (Exception error) when (error is InvalidDataException or IOException or UnauthorizedAccessException or InvalidOperationException or KeyNotFoundException)
        {
            _draft = null; _profileBaseline = null;
        }
        RefreshProfiles();
    }

    /// <summary>Stores the current settings as a new profile and makes it active. The previous profile stays unchanged.</summary>
    internal bool SaveProfileAs()
    {
        if (!ProfilesEditable) return false;
        var profiles = _store.Profiles!;
        var value = CurrentProfile;
        try { ConverterRules.ValidateProfile(value); }
        catch (InvalidDataException error) { SetStatus("Profil nelze uložit: " + error.Message); return false; }
        ProfileInfo? created = null;
        string? TryCreate(string name)
        {
            try
            {
                profiles.Reload();
                created = profiles.Create(name, value);
                return null;
            }
            catch (ProfileConflictException error) when (error.Conflict == ProfileConflict.Name)
            { return "Profil s tímto názvem už existuje. Zvolte jiný název."; }
            catch (InvalidDataException error) { return error.Message; }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException)
            { return "Profil se nepodařilo uložit. " + error.Message; }
        }
        if (!(ProfileNameForTest ?? AskProfileName)(SuggestProfileName(), TryCreate) || created is null)
        {
            UpdateProfileControls();
            return false;
        }
        try { Adopt(profiles.BeginDraft(created.Id)); }
        catch (Exception error) when (error is InvalidDataException or IOException or UnauthorizedAccessException or
            InvalidOperationException or KeyNotFoundException)
        {
            SetStatus($"Profil „{created.Name}“ je uložený, ale nelze ho načíst. " + error.Message);
            RefreshProfiles();
            return true;
        }
        RefreshProfiles();
        if (!PersistDraft())
        {
            SetStatus($"Profil „{created.Name}“ je uložený, ale pracovní nastavení se nepodařilo uložit. Po restartu platí předchozí profil.");
            return true;
        }
        try
        {
            profiles.SetLastActive(created.Id);
            SetStatus($"Nastavení uloženo jako nový profil „{created.Name}“.");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException or KeyNotFoundException)
        {
            SetStatus($"Profil „{created.Name}“ je uložený, ale jeho výběr se nepodařilo zapamatovat. " + error.Message);
        }
        return true;
    }

    /// <summary>Returns the settings to the stored version of the active profile.</summary>
    internal bool DiscardProfileChanges()
    {
        if (!ProfilesEditable || _draft is not { } draft || !ProfileDirty) return false;
        string name = ActiveProfileName ?? "profil";
        if (!LoadProfile(_store.Profiles!, draft.Id, out _)) return false;
        SetStatus($"Změny zahozeny, platí uložený profil „{name}“.");
        return true;
    }

    private string SuggestProfileName()
    {
        string stem = ActiveProfileName is { } active ? active + " (kopie)" : "Nový profil";
        if (stem.Length > 90) stem = stem[..90];
        string name = stem;
        for (int n = 2; _profileList.Any(p => p.Name.Equals(name, StringComparison.CurrentCultureIgnoreCase)); n++) name = stem + " " + n;
        return name;
    }

    /// <summary>Autosaves the working draft with its profile after a profile changed it; a failure only reports.</summary>
    private bool PersistDraft()
    {
        try { return SaveSettings(Settings); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { SetStatus(error.Message); return false; }
    }

    private void UpdateProfileControls()
    {
        if (_stopping) return;
        bool available = _store.Profiles is not null && _profileProblem is null;
        string[] items = [.. _draft is null ? new[] { NoProfile } : [], .. _profileList.Select(p => p.Name)];
        int selected = _draft is { } draft ? Math.Max(0, _profileList.ToList().FindIndex(p => p.Id == draft.Id)) : 0;
        _fillingProfiles = true;
        try
        {
            if (!_profileChoice.Items.Cast<string>().SequenceEqual(items))
            {
                _profileChoice.BeginUpdate();
                _profileChoice.Items.Clear();
                _profileChoice.Items.AddRange(items);
                _profileChoice.EndUpdate();
            }
            if (_profileChoice.SelectedIndex != selected) _profileChoice.SelectedIndex = selected;
        }
        finally { _fillingProfiles = false; }
        bool editable = available && !_restoreFrozen && !_advancedOpen; // IC-C C3: not next to an open draft
        bool dirty = ProfileDirty;
        _profileChoice.Enabled = editable && _profileList.Count > 0;
        _profileActions.ActionButton.Text = _draft is null ? "Uložit jako nový…" : "Uložit do profilu";
        _profileActions.ActionButton.AccessibleName = _draft is null ? "Uložit jako nový profil" : "Uložit do profilu";
        _profileActions.ActionButton.Enabled = editable && (_draft is null || dirty);
        _profileActions.MenuButton.Enabled = editable;
        _saveProfileAs.Enabled = editable;
        _discardProfile.Enabled = editable && dirty;
        UpdateLibraryActions(editable);
        foreach (var item in _presetItems) item.Enabled = editable && _settings.Enabled;
        string? preset = AppliedPreset;
        _profileState.Text = !available ? "Profily nejsou dostupné."
            : _draft is null ? preset is not null ? "Tovární předvolba, mimo profil"
                : _profileList.Count == 0 ? "Nastavení zatím není v profilu." : "Vyberte nebo uložte profil."
            : dirty ? "●  Neuložené změny" : "Uloženo v profilu";
        _profileState.AccessibleDescription = !available ? _profileProblem ?? _store.ProfilesError
            : dirty ? $"Nastavení se liší od uloženého profilu „{ActiveProfileName}“." + (preset is null ? "" : $" Odpovídá tovární předvolbě „{preset}“.")
            : preset is not null ? $"Nastavení odpovídá tovární předvolbě „{preset}“ a není uložené v profilu." : _profileState.Text;
        _tips.SetToolTip(_profileState, _profileState.AccessibleDescription);
        ThemeProfileState();
    }

    private void ThemeProfileState()
    {
        var tokens = ControlTokens.For(_dark);
        bool dirty = ProfileDirty;
        _profileState.Font = dirty ? _profileDirtyFont : _bodyFont;
        _profileState.ForeColor = dirty ? ModuleIdentity.For("ImageConverter").AccentFor(_dark) : tokens.Muted;
        _profileState.Invalidate();
        // The theme pass inks disabled controls as muted; the split segments paint their own disabled state.
        foreach (var segment in new[] { _profileActions.ActionButton, _profileActions.MenuButton })
        {
            segment.ForeColor = tokens.Text;
            segment.Invalidate();
        }
    }

    private void ThemeProfiles(Color accent, ThemeColors colors, Color surface)
    {
        _profileMenu.BackColor = surface; _profileMenu.ForeColor = colors.Text;
        _profileMenu.Renderer = new ToolStripProfessionalRenderer(new ConverterMenuColors(surface, accent));
        foreach (ToolStripItem item in _profileMenu.Items) { item.BackColor = surface; item.ForeColor = colors.Text; }
        ThemeProfileState();
    }

    private void DisposeProfiles() { _profileMenu.Dispose(); _profileDirtyFont.Dispose(); }

    // ---- dialogs -----------------------------------------------------------------------------------------------------

    private ProfileSwitch AskProfileSwitch(string current, string target)
    {
        using var dialog = CreateProfileSwitchDialog(current, target);
        return dialog.ShowDialog(FindForm()) switch
        {
            DialogResult.Yes => ProfileSwitch.Save,
            DialogResult.No => ProfileSwitch.Discard,
            _ => ProfileSwitch.Stay
        };
    }

    internal Form CreateProfileSwitchDialog(string current, string target)
    {
        var dialog = DialogShell("ProfileSwitchDialog", "Neuložené změny profilu", new(520, 156));
        var layout = DialogLayout(dialog);
        layout.Controls.Add(new Label
        {
            Name = "ProfileSwitchQuestion", AutoSize = true, MaximumSize = new(488, 0), UseMnemonic = false, Margin = new(0, 0, 0, 8),
            Text = $"Profil „{current}“ má neuložené změny. Chcete je před přepnutím na profil „{target}“ uložit do profilu?"
        }, 0, 0);
        layout.Controls.Add(new Label
        {
            AutoSize = true, MaximumSize = new(488, 0), UseMnemonic = false, ForeColor = ControlTokens.For(_dark).Muted,
            Text = "Zahozené změny se ztratí. Zůstat ponechá aktuální profil i nastavení beze změny."
        }, 0, 1);
        var save = DialogButton(dialog, "SaveAndSwitchProfile", "Uložit a přepnout", DialogResult.Yes, primary: true);
        var discard = DialogButton(dialog, "DiscardAndSwitchProfile", "Zahodit a přepnout", DialogResult.No);
        var stay = DialogButton(dialog, "StayOnProfile", "Zůstat", DialogResult.Cancel);
        layout.Controls.Add(DialogButtons(save, discard, stay), 0, 3);
        dialog.AcceptButton = save; dialog.CancelButton = stay; dialog.ActiveControl = save;
        return dialog;
    }

    private bool AskProfileName(string suggested, Func<string, string?> tryCreate) =>
        AskProfileName(suggested, tryCreate, "Uložit jako nový profil", "Název nového profilu", "Uložit");

    private bool AskProfileName(string suggested, Func<string, string?> tryCreate, string title, string caption, string action)
    {
        using var dialog = CreateProfileNameDialog(suggested, tryCreate, title, caption, action);
        return dialog.ShowDialog(FindForm()) == DialogResult.OK;
    }

    internal Form CreateProfileNameDialog(string suggested, Func<string, string?> tryCreate) =>
        CreateProfileNameDialog(suggested, tryCreate, "Uložit jako nový profil", "Název nového profilu", "Uložit");

    internal Form CreateProfileNameDialog(string suggested, Func<string, string?> tryCreate, string title, string caption, string action)
    {
        var dialog = DialogShell("ProfileNameDialog", title, new(460, 196));
        var layout = DialogLayout(dialog);
        var tokens = ControlTokens.For(_dark);
        layout.Controls.Add(new Label { Text = caption, AutoSize = true, UseMnemonic = false, Margin = new(0, 0, 0, 6) }, 0, 0);
        var name = new FluentTextBox
        {
            Name = "ProfileName", AccessibleName = caption, Text = suggested, Dock = DockStyle.Top, MaxLength = 100,
            Margin = new(0, 0, 0, 6), BackColor = tokens.Panel, ForeColor = tokens.Text,
            Accent = ModuleIdentity.For("ImageConverter").AccentFor(_dark)
        };
        layout.Controls.Add(name, 0, 1);
        var error = new Label
        {
            Name = "ProfileNameError", AutoSize = true, MaximumSize = new(428, 0), UseMnemonic = false, ForeColor = tokens.Error,
            AccessibleName = "Chyba názvu profilu", Visible = false
        };
        layout.Controls.Add(error, 0, 2);
        var save = DialogButton(dialog, "CreateProfile", action, DialogResult.None, primary: true);
        var cancel = DialogButton(dialog, "CancelCreateProfile", "Zrušit", DialogResult.Cancel);
        layout.Controls.Add(DialogButtons(save, cancel), 0, 3);
        name.TextChanged += (_, _) => { error.Visible = false; name.InvalidInput = false; save.Enabled = name.Text.Trim().Length > 0; };
        save.Click += (_, _) =>
        {
            if (tryCreate(name.Text) is { } message)
            {
                error.Text = message; error.Visible = true; name.InvalidInput = true;
                name.Focus(); name.SelectAll();
                return;
            }
            dialog.DialogResult = DialogResult.OK;
        };
        dialog.AcceptButton = save; dialog.CancelButton = cancel;
        dialog.Shown += (_, _) => { name.Focus(); name.SelectAll(); };
        return dialog;
    }

    private Form DialogShell(string name, string title, Size size) => new()
    {
        Name = name, Text = title, ShowInTaskbar = false, StartPosition = FormStartPosition.CenterParent,
        MinimizeBox = false, MaximizeBox = false, FormBorderStyle = FormBorderStyle.FixedDialog,
        AutoScaleDimensions = new(96, 96), AutoScaleMode = AutoScaleMode.Dpi, ClientSize = size, Padding = new(16),
        Font = Font, BackColor = ControlTokens.For(_dark).Canvas, ForeColor = ControlTokens.For(_dark).Text
    };

    private static TableLayoutPanel DialogLayout(Form dialog)
    {
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4 };
        layout.RowStyles.Add(new(SizeType.AutoSize));
        layout.RowStyles.Add(new(SizeType.AutoSize));
        layout.RowStyles.Add(new(SizeType.Percent, 100));
        layout.RowStyles.Add(new(SizeType.AutoSize));
        dialog.Controls.Add(layout);
        return layout;
    }

    private FluentButton DialogButton(Form dialog, string name, string text, DialogResult result, bool primary = false)
    {
        var button = MakeButton(name, text, primary);
        button.DialogResult = result;
        button.Margin = new(8, 0, 0, 0);
        button.Accent = ModuleIdentity.For("ImageConverter").AccentFor(_dark);
        button.BackColor = ControlTokens.For(_dark).Panel;
        button.ForeColor = primary
            ? SystemInformation.HighContrast ? SystemColors.ControlText : _dark ? Color.Black : Color.White
            : ControlTokens.For(_dark).Text;
        button.FlatStyle = FlatStyle.Flat;
        button.FlatAppearance.BorderColor = button.Accent;
        return button;
    }

    private static FlowLayoutPanel DialogButtons(params Control[] buttons)
    {
        var flow = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, WrapContents = false, Margin = new(0, 8, 0, 0) };
        flow.Controls.AddRange(buttons.Reverse().ToArray());
        return flow;
    }
}
