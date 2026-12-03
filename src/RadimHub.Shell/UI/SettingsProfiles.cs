using RadimHub.Contracts;
using RadimHub.Profiles;

namespace RadimHub.Shell.UI;

internal sealed class SettingsProfiles : SettingsPage
{
    private readonly SettingsWork _work;
    private readonly FluentChoices _choices;
    private readonly RadimHub.Controls.FluentTextBox _name;
    private readonly RadimHub.Controls.FluentTextBox _editor;
    private readonly RadimHub.Controls.FluentTextBox _file;
    private readonly Label _state;
    private readonly List<Control> _mutations = [];
    private SettingsFamily? _family;
    private IProfileDraft? _draft;
    private Control? _save;
    private bool _sync;

    internal SettingsProfiles(IReadOnlyList<ModuleInfo> modules, IReadOnlyList<SettingsFamily> families, SettingsWork work) : base("Profily")
    {
        _work = work;
        var module = Choice("ProfileModule", "Modul");
        var family = Choice("ProfileFamily", "Rodina profilů");
        var profile = Choice("ProfileSelection", "Uložený profil");
        _choices = new(module, family, profile);
        Note("Modul"); Add(module);
        Note("Rodina profilů"); Add(family);
        Note("Uložený profil"); Add(profile);
        _name = Field("ProfileName", "Název profilu");
        _editor = Field("ProfileDraft", "Nastavení pracovního profilu");
        _editor.Multiline = true;
        _editor.ScrollBars = ScrollBars.Vertical;
        _editor.Height = 66;
        _state = Note("Vyberte rodinu profilů.", "ProfileState");
        Row(("ProfileCreate", "Vytvořit", () => Edit(library => library.Create(_name.Text, _editor.Text).Id)),
            ("ProfileRename", "Přejmenovat", () => WithSelected((store, id) => store.Rename(id, _name.Text).Id)),
            ("ProfileDuplicate", "Duplikovat", () => WithSelected((store, id) => store.Duplicate(id, _name.Text).Id)),
            ("ProfileDelete", "Odstranit", Delete));
        Row(("ProfileSave", "Uložit koncept", () => SaveDraft()), ("ProfileDefault", "Nastavit výchozí",
                () => WithSelected((store, id) => { store.SetDefault(id); return id; })),
            ("ProfileActive", "Nastavit poslední aktivní", () => WithSelected((store, id) => { store.SetLastActive(id); return id; })));
        _save = _mutations.Single(control => control.Name == "ProfileSave");
        _file = Field("ProfileFile", "Soubor profilu JSON");
        Row(("ProfileBrowse", "Vybrat soubor…", () => _file.Text = SettingsFiles.Choose(this, save: false) ?? _file.Text),
            ("ProfileExport", "Exportovat", () => Exchange(false)), ("ProfileImport", "Importovat", () => Exchange(true)));
        _mutations.AddRange([module, family, profile, _name, _editor, _file]);
        var supported = modules.Where(item => families.Any(f => f.ModuleId == item.Id)).Select(item => new ModuleChoice(item)).ToArray();
        module.Items.AddRange(supported);
        module.SelectionChangeCommitted += (_, _) =>
        {
            if (_sync) return;
            if (!ConfirmDraft()) { SelectPreviousModule(); return; }
            LoadFamilies();
        };
        family.SelectionChangeCommitted += (_, _) =>
        {
            if (_sync) return;
            if (!ConfirmDraft()) { family.SelectedItem = _family; return; }
            LoadFamily();
        };
        profile.SelectionChangeCommitted += (_, _) =>
        {
            if (_sync) return;
            if (!ConfirmDraft()) { SelectProfile(_draft?.Id); return; }
            SelectProfile((profile.SelectedItem as ProfileChoice)?.Id);
        };
        _editor.TextChanged += (_, _) =>
        {
            if (_sync || _draft is null || _family?.Library.CanEditContent != true) return;
            _draft.Content = _editor.Text;
            Status();
        };
        _work.Changed += UpdateEnabled;
        if (supported.Length > 0) { module.SelectedIndex = 0; LoadFamilies(); }
        // Modules change their profiles while the page is hidden; an unsaved central draft is kept as it is.
        VisibleChanged += (_, _) =>
        {
            if (Visible && _family is not null && _draft?.IsDirty != true) Reload(_draft?.Id, preferred: _draft is null);
        };

        void SelectPreviousModule()
        {
            module.SelectedItem = supported.FirstOrDefault(item => item.Info.Id == _family?.ModuleId);
        }

        void LoadFamilies()
        {
            family.Items.Clear();
            if (module.SelectedItem is ModuleChoice selected)
                family.Items.AddRange(families.Where(item => item.ModuleId == selected.Info.Id).ToArray());
            if (family.Items.Count > 0) family.SelectedIndex = 0;
            LoadFamily();
        }
    }

    private void LoadFamily()
    {
        _family = _choices.Family.SelectedItem as SettingsFamily;
        _editor.ReadOnly = _family?.Library.CanEditContent == false;
        UpdateEnabled();
        Reload(null, preferred: true);
    }

    private void Reload(Guid? id, bool preferred = false)
    {
        var library = _family?.Library;
        ProfileSelection? selection = null;
        string? problem = null;
        try
        {
            library?.Reload();
            selection = library?.Inspect();
        }
        catch (Exception error) when (SettingsFiles.IsExpected(error)) { problem = "Knihovnu profilů nelze načíst. " + error.Message; }
        _choices.Profile.Items.Clear();
        if (selection is not null)
            _choices.Profile.Items.AddRange(selection.Profiles.Select(item => new ProfileChoice(item.Id, item.Name +
                (selection.DefaultId == item.Id ? " · výchozí" : "") +
                (selection.LastActiveId == item.Id ? " · poslední aktivní" : ""))).ToArray());
        SelectProfile(selection is null ? null : id ?? (preferred ? selection.PreferredId : null));
        if (problem is not null) _state.Text = problem;
    }

    private void SelectProfile(Guid? id)
    {
        _sync = true;
        try
        {
            var library = _family?.Library;
            ProfileInfo? info = null;
            _draft = null;
            try
            {
                info = id is null ? null : library?.Inspect().Profiles.FirstOrDefault(item => item.Id == id);
                _draft = info is null ? null : library!.BeginDraft(info.Id);
            }
            catch (Exception error) when (SettingsFiles.IsExpected(error)) { info = null; }
            _choices.Profile.SelectedItem = _choices.Profile.Items.Cast<ProfileChoice>().FirstOrDefault(item => item.Id == info?.Id);
            _name.Text = info?.Name ?? "";
            _editor.Text = _draft?.Content ?? "";
            Status();
        }
        finally { _sync = false; }
    }

    private void Status() => _state.Text = _draft?.IsDirty == true ? "Neuložené změny konceptu." :
        _draft is null ? "Vyberte nebo vytvořte profil." :
        _family?.Library.CanEditContent == false ? "Obsah profilu upravíte v modulu. Zde profil spravujete." :
        "Koncept odpovídá uloženému profilu.";

    internal bool ConfirmDraft()
    {
        if (_draft?.IsDirty != true) return true;
        if (_work.Blocked) return SettingsFiles.Confirm(this, "Neuložený koncept", "Zápis je zablokovaný.",
            ("Zahodit", DialogResult.No), ("Zůstat", DialogResult.Cancel)) == DialogResult.No && Discard();
        return SettingsFiles.Confirm(this, "Neuložený koncept", "Chcete uložit změny pracovního profilu?",
            ("Uložit", DialogResult.Yes), ("Zahodit", DialogResult.No), ("Zůstat", DialogResult.Cancel)) switch
        {
            DialogResult.Yes => SaveDraft(),
            DialogResult.No => Discard(),
            _ => false
        };
    }

    private bool Discard()
    {
        _draft!.Discard();
        _editor.Text = _draft.Content;
        Status();
        return true;
    }

    private bool SaveDraft()
    {
        if (_draft is null || _work.Blocked || _work.Busy || _family?.Library.CanEditContent != true) return false;
        try { _draft.Save(); Status(); return true; }
        catch (Exception error) when (SettingsFiles.IsExpected(error)) { _state.Text = "Koncept nelze uložit. Zkontrolujte aktuální stav profilu."; return false; }
    }

    private void Edit(Func<IProfileLibrary, Guid?> edit)
    {
        if (_family is null || _work.Blocked || _work.Busy || !ConfirmDraft()) return;
        try { Reload(edit(_family.Library)); }
        catch (Exception error) when (SettingsFiles.IsExpected(error)) { _state.Text = "Změnu profilu nelze provést. Zkontrolujte název a stav knihovny."; }
    }

    private void WithSelected(Func<IProfileLibrary, Guid, Guid?> edit)
    {
        if (_draft is { } draft) Edit(store => edit(store, draft.Id));
    }

    private void Delete()
    {
        if (_draft is null || SettingsFiles.Confirm(this, "Odstranit profil", "Odstranit vybraný uložený profil?",
            ("Odstranit", DialogResult.Yes), ("Zůstat", DialogResult.Cancel)) != DialogResult.Yes) return;
        WithSelected((store, id) => { store.Remove(id); return null; });
    }

    private async void Exchange(bool import)
    {
        if (_family is null || _work.Blocked || _work.Busy || !ConfirmDraft()) return;
        var store = _family.Library;
        string path = _file.Text;
        string copyName = _name.Text;
        Guid? id = _draft?.Id;
        try
        {
            if (!import)
            {
                if (id is null) return;
                await _work.Run("Export profilu", _ =>
                {
                    using var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                    output.Write(store.Export(id.Value));
                    output.Flush(true);
                    return Task.FromResult(true);
                });
                _state.Text = "Profil byl exportován.";
                return;
            }
            byte[] bytes = await _work.Run("Načítání profilu", _ => Task.FromResult(SettingsFiles.ReadBounded(path, 1024 * 1024)));
            try { Reload(store.Import(bytes).Id); }
            catch (ProfileConflictException conflict)
            {
                var options = conflict.Conflict == ProfileConflict.Id
                    ? new[] { ("Nahradit stejné ID", DialogResult.Yes), ("Uložit kopii", DialogResult.No), ("Zůstat", DialogResult.Cancel) }
                    : [("Uložit kopii", DialogResult.No), ("Zůstat", DialogResult.Cancel)];
                var choice = SettingsFiles.Confirm(this, "Konflikt při importu", "ID nebo název už používá uložený profil. Kopie použije zadaný název.", options);
                if (choice == DialogResult.Yes) Reload(store.Import(bytes, ProfileImportMode.ReplaceById).Id);
                if (choice == DialogResult.No) Reload(store.Import(bytes, ProfileImportMode.Copy, copyName).Id);
            }
        }
        catch (Exception error) when (SettingsFiles.IsExpected(error)) { _state.Text = "Přenos profilu selhal. Ověřte formát, kolizi a umístění."; }
    }

    private void Row(params (string Name, string Label, Action Run)[] items)
    {
        var buttons = items.Select(item => Action(item.Name, item.Label, item.Run)).ToArray();
        _mutations.AddRange(buttons);
        Actions(buttons);
    }

    private void UpdateEnabled()
    {
        foreach (var control in _mutations) control.Enabled = !_work.Busy && !_work.Blocked;
        if (_save is not null) _save.Enabled &= _family?.Library.CanEditContent != false;
    }

    private sealed record FluentChoices(ComboBox Module, ComboBox Family, ComboBox Profile);
    private sealed record ModuleChoice(ModuleInfo Info) { public override string ToString() => Info.Name; }
    private sealed record ProfileChoice(Guid Id, string Title) { public override string ToString() => Title; }
}

internal static class SettingsFiles
{
    internal static bool IsExpected(Exception error) => error is IOException or InvalidDataException or UnauthorizedAccessException
        or ArgumentException or InvalidOperationException or KeyNotFoundException or System.Text.Json.JsonException;

    internal static byte[] ReadBounded(string path, int limit)
    {
        using var input = File.OpenRead(path);
        if (input.Length > limit) throw new InvalidDataException("Soubor překročil velikostní limit.");
        byte[] bytes = new byte[input.Length];
        input.ReadExactly(bytes);
        if (input.ReadByte() != -1) throw new IOException("Soubor se změnil během čtení.");
        return bytes;
    }

    internal static string? Choose(Control owner, bool save)
    {
        using FileDialog dialog = save ? new SaveFileDialog { OverwritePrompt = false } : new OpenFileDialog();
        dialog.Filter = "JSON (*.json)|*.json";
        dialog.DefaultExt = "json";
        return dialog.ShowDialog(owner) == DialogResult.OK ? dialog.FileName : null;
    }

    internal static DialogResult Confirm(Control owner, string title, string text, params (string Caption, DialogResult Result)[] actions)
    {
        using var dialog = new Form { Text = title, Name = "SettingsConfirmation", AutoScaleDimensions = new(96, 96),
            AutoScaleMode = AutoScaleMode.Dpi, StartPosition = FormStartPosition.CenterParent, FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false, MinimizeBox = false, ShowInTaskbar = false, Font = owner.Font, ClientSize = new(500, 140) };
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new(14), ColumnCount = 1, RowCount = 2 };
        layout.RowStyles.Add(new(SizeType.Percent, 100));
        layout.RowStyles.Add(new(SizeType.AutoSize));
        layout.Controls.Add(new Label { Text = text, Dock = DockStyle.Fill }, 0, 0);
        var row = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = false };
        foreach (var (caption, result) in actions)
        {
            var button = SettingsPage.Action("SettingsConfirm" + result, caption, () => dialog.DialogResult = result);
            button.DialogResult = result;
            row.Controls.Add(button);
            if (result == DialogResult.Cancel) dialog.CancelButton = button;
        }
        layout.Controls.Add(row, 0, 1);
        dialog.Controls.Add(layout);
        SettingsPage.PaintTree(dialog, ShellPalette.For(owner.BackColor.GetBrightness() < .5f ? HubTheme.Dark : HubTheme.Light));
        return dialog.ShowDialog(owner);
    }
}
