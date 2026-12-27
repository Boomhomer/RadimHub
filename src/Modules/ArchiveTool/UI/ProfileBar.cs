using System.ComponentModel;
using RadimHub.Controls;
using RadimHub.Profiles;

namespace RadimHub.Modules.ArchiveTool.UI;

/// <summary>Choice of a profile and the menu that manages it, bound to a typed <see cref="ProfileStore{T}"/> (AT-C-04).</summary>
internal sealed class ProfileBar<T> : Control where T : notnull
{
    private readonly ProfileStore<T> _store;
    private readonly Func<T> _readForm;
    private readonly Action<T> _applyToForm;
    private readonly FluentComboBox _combo = new() { DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "Profil", TabIndex = 0 };
    private readonly IconButton _more;
    private readonly ToolTip _tips = new();
    private readonly ToolStripItem _save, _duplicate, _rename, _delete;
    private ArchiveLook _look = new(true);

    private List<ProfileInfo> _profiles = [];
    private ProfileStore<T>.Draft? _draft;
    private bool _syncing;

    /// <summary>Test seams for the two dialogs: (offered name) to the name or null, and (question) to the answer.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)] internal Func<string, string?>? AskNameOverride { get; set; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)] internal Func<string, bool>? ConfirmDeleteOverride { get; set; }
    internal ContextMenuStrip Menu { get; } = new() { ShowImageMargin = false };

    public ProfileBar(string namePrefix, ProfileStore<T> store, Func<T> readForm, Action<T> applyToForm)
    {
        _store = store;
        _readForm = readForm;
        _applyToForm = applyToForm;
        Name = namePrefix + "ProfileBar";
        Height = 21 + ControlTokens.Height;
        DoubleBuffered = true;
        ResizeRedraw = true;
        SetStyle(ControlStyles.Selectable, false);

        _combo.Name = namePrefix + "ProfileCombo";
        _more = new(namePrefix + "ProfileMenu", "Správa profilu", ArchiveIcons.More, iconOnly: true) { TabIndex = 1 };
        _tips.SetToolTip(_more, _more.Caption);
        Controls.AddRange([_combo, _more]);
        _save = Item("Save", "Uložit změny", SaveCurrent);
        Item("New", "Nový…", CreateNew);
        _duplicate = Item("Dup", "Duplikovat…", DuplicateCurrent);
        _rename = Item("Rename", "Přejmenovat…", RenameCurrent);
        _delete = Item("Delete", "Smazat…", DeleteCurrent);

        ToolStripItem Item(string name, string text, Action action)
        {
            var item = Menu.Items.Add(text, null, (_, _) => action());
            item.Name = namePrefix + "Profile" + name;
            return item;
        }

        // The native list paints a new choice over the drawn field, so the field is painted again.
        _combo.SelectedIndexChanged += (_, _) => { _combo.Invalidate(); if (!_syncing) SelectCurrent(); };
        _more.Click += (_, _) => Menu.Show(_more, new Point(_more.Width, _more.Height), ToolStripDropDownDirection.BelowLeft);
        Reload();
    }

    public bool IsDirty => _draft is { IsDirty: true };
    internal string CurrentName => _draft is null ? "" : _profiles.FirstOrDefault(p => p.Id == _draft.Id)?.Name ?? "";

    public void NotifyFormChanged()
    {
        if (_syncing || _draft is null) return;
        _draft.Value = _readForm();
        UpdateState();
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
                // The factory name „Výchozí rozbalení“ already says it.
                string suffix = sel.DefaultId == _profiles[i].Id && !_profiles[i].Name.Contains("výchozí", StringComparison.CurrentCultureIgnoreCase) ? " (výchozí)" : "";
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
        UpdateState();
    }

    private void SelectCurrent()
    {
        if (_combo.SelectedIndex < 0 || _combo.SelectedIndex >= _profiles.Count) return;
        var id = _profiles[_combo.SelectedIndex].Id;
        _store.SetLastActive(id);
        _syncing = true;
        try { LoadDraft(id); }
        finally { _syncing = false; }
        UpdateState();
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
        UpdateState();
    }

    private void CreateNew() => WithName("Nový profil", "Název nového profilu:", "Vlastní profil", "Vytvořit", name =>
    {
        var created = _store.Create(name, _readForm());
        _store.SetLastActive(created.Id);
    });

    private void DuplicateCurrent()
    {
        if (_draft is not { } draft) return;
        WithName("Duplikovat profil", "Název kopie profilu:", CurrentName + " – kopie", "Duplikovat", name =>
        {
            var dup = _store.Duplicate(draft.Id, name);
            _store.SetLastActive(dup.Id);
        });
    }

    private void RenameCurrent()
    {
        if (_draft is not { } draft) return;
        WithName("Přejmenovat profil", "Nový název profilu:", CurrentName, "Přejmenovat", name => _store.Rename(draft.Id, name));
    }

    /// <summary>Asks for a name and does the work; a refused name keeps the dialog open with the reason.</summary>
    private void WithName(string title, string prompt, string initial, string confirm, Action<string> work)
    {
        string? Try(string name)
        {
            try { work(name); return null; }
            catch (Exception ex) { return ex.Message; }
        }

        if (AskNameOverride is not null)
        {
            if (AskNameOverride(initial) is { } name && Try(name) is { } problem) throw new InvalidOperationException(problem);
        }
        else
        {
            using var dialog = new AskDialog(_look, Name + "Name", title, prompt, initial, confirm, "Zrušit", Try);
            if (dialog.ShowDialog(FindForm()) != DialogResult.OK) return;
        }
        Reload();
    }

    private void DeleteCurrent()
    {
        if (_draft is not { } draft || _profiles.Count <= 1) return;
        string question = $"Opravdu smazat profil „{CurrentName}“? Smazání nejde vrátit zpět.";
        string? Remove(string _)
        {
            try { _store.Remove(draft.Id); return null; }
            catch (Exception ex) { return ex.Message; }
        }

        if (ConfirmDeleteOverride is not null)
        {
            if (!ConfirmDeleteOverride(question)) return;
            if (Remove("") is { } problem) throw new InvalidOperationException(problem);
        }
        else
        {
            using var dialog = new AskDialog(_look, Name + "Delete", "Smazat profil", question, null, "Smazat profil", "Nemazat", Remove);
            if (dialog.ShowDialog(FindForm()) != DialogResult.OK) return;
        }
        Reload();
    }

    private void UpdateState()
    {
        _save.Enabled = IsDirty;
        _duplicate.Enabled = _rename.Enabled = _draft != null;
        _delete.Enabled = _draft != null && _profiles.Count > 1;
        _combo.AccessibleDescription = IsDirty ? "Upraveno" : "";
        Invalidate();
    }

    public void ApplyTheme(ArchiveLook look)
    {
        _look = look;
        BackColor = look.Tokens.Panel;
        ForeColor = look.Tokens.Text;
        look.Apply(_combo);
        look.Apply(_more);
        look.Apply(Menu);
        Invalidate(true);
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        if (_more is null) return;
        // The native combo box is higher than the other controls and sets its own height, so the bar follows it.
        int height = _combo.Height, top = LogicalToDeviceUnits(21), gap = LogicalToDeviceUnits(8);
        _more.SetBounds(Width - height, top, height, height);
        _combo.SetBounds(0, top, Math.Max(1, Width - height - gap), height);
        Height = top + _combo.Height;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var caption = new Rectangle(0, 0, Width, LogicalToDeviceUnits(19));
        const TextFormatFlags flags = TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;
        TextRenderer.DrawText(e.Graphics, "Profil", Font, caption, _look.Tokens.Muted, flags);
        if (IsDirty) TextRenderer.DrawText(e.Graphics, "● Upraveno", Font, caption, _look.Of(Tone.Warning), flags | TextFormatFlags.Right);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { Menu.Dispose(); _tips.Dispose(); }
        base.Dispose(disposing);
    }
}
