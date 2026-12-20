using RadimHub.Controls;
using RadimHub.Profiles;

namespace RadimHub.Modules.ArchiveTool.UI;

/// <summary>Compact profile management bar bound to a typed <see cref="ProfileStore{T}"/> (AT-C-04).</summary>
internal sealed class ProfileBar<T> : FlowLayoutPanel where T : notnull
{
    private readonly ProfileStore<T> _store;
    private readonly Func<T> _readForm;
    private readonly Action<T> _applyToForm;
    private readonly Label _label = new() { Text = "Profil:", AutoSize = true, Margin = new Padding(0, 7, 4, 0) };
    private readonly FluentComboBox _combo = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 190, Margin = new Padding(0, 1, 6, 0) };
    private readonly Label _dirtyBadge = new() { Text = "", AutoSize = true, Margin = new Padding(0, 7, 6, 0) };
    private readonly FluentButton _save = new() { Text = "Uložit", Size = new(70, 30), Margin = new Padding(0, 1, 4, 0) };
    private readonly FluentButton _create = new() { Text = "Nový…", Size = new(68, 30), Margin = new Padding(0, 1, 4, 0) };
    private readonly FluentButton _duplicate = new() { Text = "Duplikovat", Size = new(86, 30), Margin = new Padding(0, 1, 4, 0) };
    private readonly FluentButton _rename = new() { Text = "Přejmenovat…", Size = new(106, 30), Margin = new Padding(0, 1, 4, 0) };
    private readonly FluentButton _delete = new() { Text = "Smazat", Size = new(70, 30), Margin = new Padding(0, 1, 4, 0) };

    private List<ProfileInfo> _profiles = [];
    private ProfileStore<T>.Draft? _draft;
    private bool _syncing;

    public ProfileBar(string namePrefix, ProfileStore<T> store, Func<T> readForm, Action<T> applyToForm)
    {
        _store = store;
        _readForm = readForm;
        _applyToForm = applyToForm;
        Name = namePrefix + "ProfileBar";
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        WrapContents = true;
        Dock = DockStyle.Fill;
        Margin = Padding.Empty;
        Padding = new Padding(0, 0, 0, 6);

        _combo.Name = namePrefix + "ProfileCombo";
        _save.Name = namePrefix + "ProfileSave";
        _create.Name = namePrefix + "ProfileNew";
        _duplicate.Name = namePrefix + "ProfileDup";
        _rename.Name = namePrefix + "ProfileRename";
        _delete.Name = namePrefix + "ProfileDelete";

        Controls.AddRange([_label, _combo, _dirtyBadge, _save, _create, _duplicate, _rename, _delete]);

        _combo.SelectedIndexChanged += (_, _) => { if (!_syncing) SelectCurrent(); };
        _save.Click += (_, _) => SaveCurrent();
        _create.Click += (_, _) => CreateNew();
        _duplicate.Click += (_, _) => DuplicateCurrent();
        _rename.Click += (_, _) => RenameCurrent();
        _delete.Click += (_, _) => DeleteCurrent();

        Reload();
    }

    public bool IsDirty => _draft is { IsDirty: true };

    public void NotifyFormChanged()
    {
        if (_syncing || _draft is null) return;
        _draft.Value = _readForm();
        UpdateButtons();
    }

    public void Reload()
    {
        _syncing = true;
        try
        {
            var sel = _store.Inspect();
            _profiles = [.. sel.Profiles];
            _combo.Items.Clear();
            int pick = 0;
            Guid? preferred = sel.PreferredId;
            for (int i = 0; i < _profiles.Count; i++)
            {
                string suffix = sel.DefaultId == _profiles[i].Id ? " (výchozí)" : "";
                _combo.Items.Add(_profiles[i].Name + suffix);
                if (preferred == _profiles[i].Id) pick = i;
            }
            if (_profiles.Count > 0)
            {
                _combo.SelectedIndex = pick;
                LoadDraft(_profiles[pick].Id);
            }
            else _draft = null;
        }
        finally { _syncing = false; }
        UpdateButtons();
    }

    private void SelectCurrent()
    {
        if (_combo.SelectedIndex < 0 || _combo.SelectedIndex >= _profiles.Count) return;
        var id = _profiles[_combo.SelectedIndex].Id;
        _store.SetLastActive(id);
        _syncing = true;
        try { LoadDraft(id); }
        finally { _syncing = false; }
        UpdateButtons();
    }

    private void LoadDraft(Guid id)
    {
        _draft = _store.BeginDraft(id);
        _applyToForm(_draft.Value);
    }

    private void SaveCurrent()
    {
        if (_draft is null) return;
        _draft.Value = _readForm();
        _draft.Save();
        UpdateButtons();
    }

    private void CreateNew()
    {
        string? name = PromptName("Nový profil", "Název nového profilu:", "Vlastní profil");
        if (string.IsNullOrWhiteSpace(name)) return;
        try
        {
            var created = _store.Create(name.Trim(), _readForm());
            _store.SetLastActive(created.Id);
            Reload();
        }
        catch (Exception ex) { MessageBox.Show(FindForm(), ex.Message, "Profil", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
    }

    private void DuplicateCurrent()
    {
        if (_draft is null) return;
        var cur = _profiles.FirstOrDefault(p => p.Id == _draft.Id);
        string? name = PromptName("Duplikovat profil", "Název kopie profilu:", (cur?.Name ?? "Profil") + " – kopie");
        if (string.IsNullOrWhiteSpace(name)) return;
        try
        {
            var dup = _store.Duplicate(_draft.Id, name.Trim());
            _store.SetLastActive(dup.Id);
            Reload();
        }
        catch (Exception ex) { MessageBox.Show(FindForm(), ex.Message, "Profil", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
    }

    private void RenameCurrent()
    {
        if (_draft is null) return;
        var cur = _profiles.FirstOrDefault(p => p.Id == _draft.Id);
        string? name = PromptName("Přejmenovat profil", "Nový název profilu:", cur?.Name ?? "");
        if (string.IsNullOrWhiteSpace(name)) return;
        try
        {
            _store.Rename(_draft.Id, name.Trim());
            Reload();
        }
        catch (Exception ex) { MessageBox.Show(FindForm(), ex.Message, "Profil", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
    }

    private void DeleteCurrent()
    {
        if (_draft is null || _profiles.Count <= 1) return;
        try
        {
            _store.Remove(_draft.Id);
            Reload();
        }
        catch (Exception ex) { MessageBox.Show(FindForm(), ex.Message, "Profil", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
    }

    private void UpdateButtons()
    {
        bool dirty = _draft is { IsDirty: true };
        _dirtyBadge.Text = dirty ? "• neuloženo" : "";
        _save.Enabled = dirty;
        _duplicate.Enabled = _rename.Enabled = _draft != null;
        _delete.Enabled = _draft != null && _profiles.Count > 1;
    }

    public void ApplyTheme(ControlTokens tokens, Color accent)
    {
        BackColor = tokens.Canvas;
        _label.ForeColor = tokens.Muted;
        _dirtyBadge.ForeColor = accent;
        _combo.BackColor = tokens.Raised;
        _combo.ForeColor = tokens.Text;
        _combo.Accent = accent;
        foreach (var b in (FluentButton[])[_save, _create, _duplicate, _rename, _delete])
            b.ApplyTheme(tokens, accent);
    }

    private string? PromptName(string title, string prompt, string initial)
    {
        using var f = new Form
        {
            Text = title, FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false,
            StartPosition = FormStartPosition.CenterParent, ClientSize = new Size(380, 130), Font = new Font("Segoe UI", 9.5f)
        };
        var lbl = new Label { Text = prompt, Left = 14, Top = 14, AutoSize = true };
        var box = new TextBox { Text = initial, Left = 14, Top = 38, Width = 350 };
        var ok = new Button { Text = "OK", Left = 200, Top = 82, Width = 78, DialogResult = DialogResult.OK };
        var cancel = new Button { Text = "Zrušit", Left = 286, Top = 82, Width = 78, DialogResult = DialogResult.Cancel };
        f.Controls.AddRange([lbl, box, ok, cancel]);
        f.AcceptButton = ok; f.CancelButton = cancel;
        return f.ShowDialog(FindForm()) == DialogResult.OK ? box.Text : null;
    }
}
