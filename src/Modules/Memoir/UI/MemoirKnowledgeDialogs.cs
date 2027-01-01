using System.ComponentModel;
using System.Globalization;
using RadimHub.Controls;
using RadimHub.Modules.Memoir.Data;

namespace RadimHub.Modules.Memoir.UI;

/// <summary>Picks a target page (and optionally a specific note block on it) for an internal memoir:// link.</summary>
internal sealed class InternalLinkDialog : Form
{
    private readonly List<(MemoirNotebook Notebook, MemoirPage Page)> _allPages;
    private readonly FluentTextBox _filter;
    private readonly ListBox _pageList;
    private readonly ListBox _noteList;
    private readonly Label _hint;
    private List<(MemoirNotebook Notebook, MemoirPage Page)> _shownPages = [];
    private List<MemoirNote?> _shownNotes = [];

    public InternalLinkDialog(string title, MemoirDocument doc, ControlTokens tokens, Color accent, Guid? excludePageId = null)
    {
        Text = title;
        Name = "MemoirInternalLinkDialog";
        AutoScaleDimensions = new(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = ShowInTaskbar = false;
        Font = new Font("Segoe UI", 9.5f);
        ClientSize = new(620, 440);
        BackColor = tokens.Panel;
        ForeColor = tokens.Text;

        _allPages = doc.Notebooks
            .SelectMany(nb => nb.Pages.Where(p => p.State == PageState.Active).Select(p => (nb, p)))
            .ToList();

        var lblFilter = new Label { Text = "Hledat stránku:", AutoSize = true, Location = new(16, 14), ForeColor = tokens.Text };
        _filter = new FluentTextBox { Location = new(16, 36), Width = 588, Accent = accent, BackColor = tokens.Raised, ForeColor = tokens.Text, PlaceholderText = "Zadejte část názvu stránky nebo bloku…" };

        var lblPages = new Label { Text = "Cílová stránka", AutoSize = true, Location = new(16, 74), ForeColor = tokens.Muted };
        _pageList = new ListBox
        {
            Location = new(16, 96), Size = new(290, 260), BorderStyle = BorderStyle.FixedSingle,
            BackColor = tokens.Raised, ForeColor = tokens.Text, IntegralHeight = false
        };

        var lblNotes = new Label { Text = "Konkrétní blok (volitelné)", AutoSize = true, Location = new(318, 74), ForeColor = tokens.Muted };
        _noteList = new ListBox
        {
            Location = new(318, 96), Size = new(286, 260), BorderStyle = BorderStyle.FixedSingle,
            BackColor = tokens.Raised, ForeColor = tokens.Text, IntegralHeight = false
        };

        _hint = new Label { Text = "Odkaz používá stabilní ID — přejmenování ani přesun stránky ho nerozbije.", AutoSize = false, Location = new(16, 364), Size = new(588, 22), ForeColor = tokens.Muted, Font = new Font("Segoe UI", 8.8f) };
        Color primaryFore = tokens.Panel.GetBrightness() < 0.5f ? Color.FromArgb(0x0F, 0x17, 0x2A) : Color.White;
        var ok = new FluentButton { Text = "Vložit odkaz", Primary = true, Accent = accent, ForeColor = primaryFore, Size = new(124, 34), Location = new(374, 392) };
        var cancel = new FluentButton { Text = "Zrušit", DialogResult = DialogResult.Cancel, Accent = accent, BackColor = tokens.Panel, ForeColor = tokens.Text, Size = new(96, 34), Location = new(508, 392) };
        AcceptButton = ok;
        CancelButton = cancel;

        Controls.AddRange([lblFilter, _filter, lblPages, _pageList, lblNotes, _noteList, _hint, ok, cancel]);

        _filter.TextChanged += (_, _) => RebuildPages();
        _pageList.SelectedIndexChanged += (_, _) => RebuildNotes();
        _pageList.DoubleClick += (_, _) => ConfirmSelection();
        _noteList.DoubleClick += (_, _) => ConfirmSelection();
        ok.Click += (_, _) => ConfirmSelection();

        RebuildPages(excludePageId);
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public (MemoirPage Page, MemoirNote? Note)? SelectedTarget { get; private set; }

    private void RebuildPages(Guid? preferNot = null)
    {
        string q = _filter.Text.Trim();
        CompareInfo cmp = CultureInfo.InvariantCulture.CompareInfo;
        _shownPages = _allPages
            .Where(e => q.Length == 0
                || cmp.IndexOf(e.Page.Title, q, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0
                || cmp.IndexOf(e.Notebook.Name, q, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0)
            .ToList();
        _pageList.BeginUpdate();
        _pageList.Items.Clear();
        foreach (var (nb, page) in _shownPages)
            _pageList.Items.Add(MemoirKnowledge.FormatLocation(nb, page));
        _pageList.EndUpdate();
        if (_shownPages.Count > 0)
        {
            int idx = preferNot is { } ex ? _shownPages.FindIndex(e => e.Page.Id != ex) : 0;
            _pageList.SelectedIndex = idx >= 0 ? idx : 0;
        }
        else RebuildNotes();
    }

    private void RebuildNotes()
    {
        _noteList.BeginUpdate();
        _noteList.Items.Clear();
        _shownNotes.Clear();
        if (_pageList.SelectedIndex >= 0 && _pageList.SelectedIndex < _shownPages.Count)
        {
            MemoirPage page = _shownPages[_pageList.SelectedIndex].Page;
            _shownNotes.Add(null);
            _noteList.Items.Add("(celá stránka)");
            foreach (MemoirNote note in page.Notes)
            {
                _shownNotes.Add(note);
                string title = !string.IsNullOrWhiteSpace(note.Title) ? note.Title! : note.Text.ReplaceLineEndings(" ").Trim();
                if (title.Length == 0) title = $"[{note.Kind}]";
                if (title.Length > 48) title = title[..47] + "…";
                _noteList.Items.Add(title);
            }
            _noteList.SelectedIndex = 0;
        }
        _noteList.EndUpdate();
    }

    private void ConfirmSelection()
    {
        if (_pageList.SelectedIndex < 0 || _pageList.SelectedIndex >= _shownPages.Count) return;
        MemoirPage page = _shownPages[_pageList.SelectedIndex].Page;
        MemoirNote? note = _noteList.SelectedIndex >= 0 && _noteList.SelectedIndex < _shownNotes.Count ? _shownNotes[_noteList.SelectedIndex] : null;
        SelectedTarget = (page, note);
        DialogResult = DialogResult.OK;
    }

    protected override void Dispose(bool disposing)
    {
        Font f = Font, hf = _hint.Font;
        base.Dispose(disposing);
        if (disposing) { f.Dispose(); hf.Dispose(); }
    }
}

/// <summary>Manages tags on a page and creates/deletes document-level tags.</summary>
internal sealed class PageTagsDialog : Form
{
    private readonly MemoirDocument _doc;
    private readonly MemoirPage _page;
    private readonly CheckedListBox _list;
    private readonly FluentTextBox _newName;
    private readonly ComboBox _newColor;
    private readonly Label _error;
    private List<MemoirTag> _tags = [];

    public bool Changed { get; private set; }

    public PageTagsDialog(MemoirDocument doc, MemoirPage page, ControlTokens tokens, Color accent)
    {
        _doc = doc;
        _page = page;
        Text = $"Štítky — {page.Title}";
        Name = "MemoirPageTagsDialog";
        AutoScaleDimensions = new(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = ShowInTaskbar = false;
        Font = new Font("Segoe UI", 9.5f);
        ClientSize = new(440, 390);
        BackColor = tokens.Panel;
        ForeColor = tokens.Text;

        _error = new Label { Location = new(16, 306), Size = new(408, 28), ForeColor = tokens.Error, Font = new Font("Segoe UI", 8.8f) };
        var lbl = new Label { Text = "Přiřazené štítky stránky:", AutoSize = true, Location = new(16, 14) };
        _list = new CheckedListBox
        {
            Location = new(16, 38), Size = new(408, 195), CheckOnClick = true,
            BorderStyle = BorderStyle.FixedSingle, BackColor = tokens.Raised, ForeColor = tokens.Text
        };
        _list.ItemCheck += (_, e) =>
        {
            if (e.Index < 0 || e.Index >= _tags.Count) return;
            Guid tagId = _tags[e.Index].Id;
            bool want = e.NewValue == CheckState.Checked;
            bool has = _page.TagIds?.Contains(tagId) == true;
            if (want != has)
            {
                try { MemoirKnowledge.TogglePageTag(_doc, _page, tagId); Changed = true; _error.Text = ""; }
                catch (InvalidDataException ex) { _error.Text = ex.Message; e.NewValue = e.CurrentValue; }
            }
        };

        var lblNew = new Label { Text = "Nový štítek:", AutoSize = true, Location = new(16, 244), ForeColor = tokens.Muted };
        _newName = new FluentTextBox { Location = new(16, 266), Width = 200, MaxLength = MemoirTag.MaxName, Accent = accent, BackColor = tokens.Raised, ForeColor = tokens.Text, PlaceholderText = "Název štítku…" };
        _newColor = new ComboBox { Location = new(224, 267), Width = 104, DropDownStyle = ComboBoxStyle.DropDownList, BackColor = tokens.Raised, ForeColor = tokens.Text };
        _newColor.Items.AddRange(["Modrá", "Zelená", "Žlutá", "Oranžová", "Růžová", "Fialová", "Tyrkysová", "Šedá"]);
        _newColor.SelectedIndex = 0;
        Color primaryFore = tokens.Panel.GetBrightness() < 0.5f ? Color.FromArgb(0x0F, 0x17, 0x2A) : Color.White;
        var addBtn = new FluentButton { Text = "Přidat", Primary = true, Accent = accent, ForeColor = primaryFore, Location = new(336, 264), Size = new(88, 30) };
        var delBtn = new FluentButton { Text = "Smazat vybraný štítek", Accent = accent, BackColor = tokens.Panel, ForeColor = tokens.Text, Location = new(16, 342), Size = new(180, 32) };
        var closeBtn = new FluentButton { Text = "Hotovo", Primary = true, DialogResult = DialogResult.OK, Accent = accent, ForeColor = primaryFore, Location = new(328, 342), Size = new(96, 32) };

        addBtn.Click += (_, _) =>
        {
            try
            {
                string col = MemoirTag.Colors[Math.Clamp(_newColor.SelectedIndex, 0, MemoirTag.Colors.Length - 1)];
                MemoirTag created = MemoirKnowledge.AddTag(_doc, _newName.Text, col);
                MemoirKnowledge.TogglePageTag(_doc, _page, created.Id);
                _newName.Clear();
                _error.Text = "";
                Changed = true;
                Reload();
            }
            catch (InvalidDataException ex) { _error.Text = ex.Message; }
        };
        delBtn.Click += (_, _) =>
        {
            if (_list.SelectedIndex < 0 || _list.SelectedIndex >= _tags.Count) return;
            MemoirTag selected = _tags[_list.SelectedIndex];
            if (MemoirKnowledge.DeleteTag(_doc, selected.Id)) { Changed = true; Reload(); }
        };

        Controls.AddRange([lbl, _list, lblNew, _newName, _newColor, addBtn, _error, delBtn, closeBtn]);
        CancelButton = closeBtn;
        Reload();
    }

    private void Reload()
    {
        _tags = [.. (_doc.Tags ?? []).OrderBy(t => t.Name, StringComparer.CurrentCultureIgnoreCase)];
        _list.BeginUpdate();
        _list.Items.Clear();
        foreach (MemoirTag t in _tags)
            _list.Items.Add($"#{t.Name}", _page.TagIds?.Contains(t.Id) == true);
        _list.EndUpdate();
    }

    protected override void Dispose(bool disposing)
    {
        Font f = Font, ef = _error.Font;
        base.Dispose(disposing);
        if (disposing) { f.Dispose(); ef.Dispose(); }
    }
}

/// <summary>Gallery of the 8 built-in and custom page templates.</summary>
internal sealed class TemplateGalleryDialog : Form
{
    private readonly MemoirDocument _doc;
    private readonly ListBox _list;
    private readonly Label _desc;
    private readonly FluentTextBox _titleBox;
    private readonly FluentButton _deleteBtn;
    private List<(MemoirTemplate Template, bool IsCustom)> _items = [];

    public bool TemplatesChanged { get; private set; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public (MemoirTemplate Template, string PageTitle)? Chosen { get; private set; }

    public TemplateGalleryDialog(MemoirDocument doc, ControlTokens tokens, Color accent)
    {
        _doc = doc;
        Text = "Nová stránka ze šablony";
        Name = "MemoirTemplateGalleryDialog";
        AutoScaleDimensions = new(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = ShowInTaskbar = false;
        Font = new Font("Segoe UI", 9.5f);
        ClientSize = new(560, 420);
        BackColor = tokens.Panel;
        ForeColor = tokens.Text;

        var lbl = new Label { Text = "Šablony (tovární i vlastní):", AutoSize = true, Location = new(16, 14) };
        _list = new ListBox
        {
            Location = new(16, 38), Size = new(248, 250), BorderStyle = BorderStyle.FixedSingle,
            BackColor = tokens.Raised, ForeColor = tokens.Text, IntegralHeight = false
        };
        _desc = new Label
        {
            Location = new(278, 38), Size = new(266, 250), AutoSize = false,
            BackColor = tokens.Raised, ForeColor = tokens.Text, Padding = new(10), BorderStyle = BorderStyle.FixedSingle
        };
        var lblTitle = new Label { Text = "Název nové stránky:", AutoSize = true, Location = new(16, 300), ForeColor = tokens.Muted };
        _titleBox = new FluentTextBox { Location = new(16, 322), Width = 528, MaxLength = MemoirDocument.MaxName, Accent = accent, BackColor = tokens.Raised, ForeColor = tokens.Text };

        Color primaryFore = tokens.Panel.GetBrightness() < 0.5f ? Color.FromArgb(0x0F, 0x17, 0x2A) : Color.White;
        _deleteBtn = new FluentButton { Text = "Smazat vlastní", Accent = accent, BackColor = tokens.Panel, ForeColor = tokens.Text, Location = new(16, 370), Size = new(132, 34), Enabled = false };
        var ok = new FluentButton { Text = "Vytvořit stránku", Primary = true, Accent = accent, ForeColor = primaryFore, Location = new(304, 370), Size = new(136, 34) };
        var cancel = new FluentButton { Text = "Zrušit", DialogResult = DialogResult.Cancel, Accent = accent, BackColor = tokens.Panel, ForeColor = tokens.Text, Location = new(448, 370), Size = new(96, 34) };
        AcceptButton = ok;
        CancelButton = cancel;

        _list.SelectedIndexChanged += (_, _) => UpdatePreview();
        _list.DoubleClick += (_, _) => ConfirmChoice();
        ok.Click += (_, _) => ConfirmChoice();
        _deleteBtn.Click += (_, _) =>
        {
            if (_list.SelectedIndex < 0 || _list.SelectedIndex >= _items.Count) return;
            var (tpl, isCustom) = _items[_list.SelectedIndex];
            if (isCustom && MemoirTemplates.DeleteCustomTemplate(_doc, tpl.Id))
            {
                TemplatesChanged = true;
                Reload();
            }
        };

        Controls.AddRange([lbl, _list, _desc, lblTitle, _titleBox, _deleteBtn, ok, cancel]);
        Reload();
    }

    private void Reload()
    {
        _items =
        [
            .. MemoirTemplates.BuiltIn.Select(b => (b.Build(), false)),
            .. (_doc.Templates ?? []).Select(t => (t, true))
        ];
        _list.BeginUpdate();
        _list.Items.Clear();
        foreach (var (tpl, custom) in _items)
            _list.Items.Add(custom ? $"★ {tpl.Name} (vlastní)" : tpl.Name);
        _list.EndUpdate();
        if (_items.Count > 0) _list.SelectedIndex = 0;
        UpdatePreview();
    }

    private void UpdatePreview()
    {
        if (_list.SelectedIndex < 0 || _list.SelectedIndex >= _items.Count)
        {
            _desc.Text = "";
            _deleteBtn.Enabled = false;
            return;
        }
        var (tpl, custom) = _items[_list.SelectedIndex];
        _deleteBtn.Enabled = custom;
        string mode = tpl.Mode == PageMode.Board ? "Nástěnka" : "Stránka";
        string blocks = string.Join("\n", tpl.Notes.Take(8).Select(n => $"• {(!string.IsNullOrWhiteSpace(n.Title) ? n.Title : n.Kind.ToString())}"));
        _desc.Text = $"{tpl.Name}\nRežim: {mode} · Bloků: {tpl.Notes.Count}\n\n{tpl.Description}\n\nObsahuje:\n{blocks}";
        _titleBox.Text = tpl.Name;
    }

    private void ConfirmChoice()
    {
        if (_list.SelectedIndex < 0 || _list.SelectedIndex >= _items.Count) return;
        var (tpl, _) = _items[_list.SelectedIndex];
        Chosen = (tpl, _titleBox.Text.Trim());
        DialogResult = DialogResult.OK;
    }

    protected override void Dispose(bool disposing)
    {
        Font f = Font;
        base.Dispose(disposing);
        if (disposing) f.Dispose();
    }
}

/// <summary>Local version history viewer and restorer for one page.</summary>
internal sealed class VersionHistoryDialog : Form
{
    private readonly MemoirPage _page;
    private readonly ListBox _list;
    private readonly TextBox _preview;
    private readonly FluentButton _restoreBtn, _deleteBtn;

    public bool PageModified { get; private set; }

    public VersionHistoryDialog(MemoirPage page, bool readOnly, ControlTokens tokens, Color accent)
    {
        _page = page;
        Text = $"Historie verzí — {page.Title}";
        Name = "MemoirVersionHistoryDialog";
        AutoScaleDimensions = new(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = ShowInTaskbar = false;
        Font = new Font("Segoe UI", 9.5f);
        ClientSize = new(660, 440);
        BackColor = tokens.Panel;
        ForeColor = tokens.Text;

        var lbl = new Label { Text = "Uložené verze stránky (max. 10):", AutoSize = true, Location = new(16, 14) };
        _list = new ListBox
        {
            Location = new(16, 38), Size = new(244, 336), BorderStyle = BorderStyle.FixedSingle,
            BackColor = tokens.Raised, ForeColor = tokens.Text, IntegralHeight = false
        };
        _preview = new TextBox
        {
            Location = new(272, 38), Size = new(372, 336), Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical,
            BorderStyle = BorderStyle.FixedSingle, BackColor = tokens.Raised, ForeColor = tokens.Text
        };

        Color primaryFore = tokens.Panel.GetBrightness() < 0.5f ? Color.FromArgb(0x0F, 0x17, 0x2A) : Color.White;
        var saveNowBtn = new FluentButton { Text = "Uložit verzi teď", Primary = true, Accent = accent, ForeColor = primaryFore, Location = new(16, 388), Size = new(144, 34), Enabled = !readOnly };
        _restoreBtn = new FluentButton { Text = "Obnovit jako novou verzi", Accent = accent, BackColor = tokens.Panel, ForeColor = tokens.Text, Location = new(170, 388), Size = new(184, 34), Enabled = false };
        _deleteBtn = new FluentButton { Text = "Smazat verzi", Accent = accent, BackColor = tokens.Panel, ForeColor = tokens.Text, Location = new(364, 388), Size = new(116, 34), Enabled = false };
        var closeBtn = new FluentButton { Text = "Zavřít", DialogResult = DialogResult.OK, Accent = accent, BackColor = tokens.Panel, ForeColor = tokens.Text, Location = new(548, 388), Size = new(96, 34) };

        saveNowBtn.Click += (_, _) =>
        {
            MemoirKnowledge.CaptureSnapshot(_page, "Ruční verze", DateTimeOffset.Now, automatic: false);
            PageModified = true;
            Reload();
        };
        _restoreBtn.Click += (_, _) =>
        {
            MemoirSnapshot? snap = SelectedSnapshot();
            if (snap is null || readOnly) return;
            if (MessageBox.Show(this, $"Obnovit verzi „{snap.Label}“ z {snap.Created.LocalDateTime:g}?\n\nSoučasný obsah stránky se předtím uloží jako nová verze v historii.",
                "Obnovit verzi", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            if (MemoirKnowledge.RestoreSnapshot(_page, snap.Id, DateTimeOffset.Now))
            {
                PageModified = true;
                Reload();
            }
        };
        _deleteBtn.Click += (_, _) =>
        {
            MemoirSnapshot? snap = SelectedSnapshot();
            if (snap is null || readOnly) return;
            if (MemoirKnowledge.DeleteSnapshot(_page, snap.Id))
            {
                PageModified = true;
                Reload();
            }
        };
        _list.SelectedIndexChanged += (_, _) => UpdatePreview(readOnly);

        Controls.AddRange([lbl, _list, _preview, saveNowBtn, _restoreBtn, _deleteBtn, closeBtn]);
        CancelButton = closeBtn;
        Reload(readOnly);
    }

    private MemoirSnapshot? SelectedSnapshot() =>
        _page.Snapshots is { } snaps && _list.SelectedIndex >= 0 && _list.SelectedIndex < snaps.Count ? snaps[_list.SelectedIndex] : null;

    private void Reload(bool readOnly = false)
    {
        _list.BeginUpdate();
        _list.Items.Clear();
        foreach (MemoirSnapshot s in _page.Snapshots ?? [])
            _list.Items.Add($"{s.Created.LocalDateTime:d. M. H:mm} · {s.Label} ({s.Notes.Count})");
        _list.EndUpdate();
        if (_list.Items.Count > 0) _list.SelectedIndex = 0;
        UpdatePreview(readOnly);
    }

    private void UpdatePreview(bool readOnly)
    {
        MemoirSnapshot? snap = SelectedSnapshot();
        _restoreBtn.Enabled = _deleteBtn.Enabled = !readOnly && snap is not null;
        if (snap is null)
        {
            _preview.Text = "Zatím nejsou uloženy žádné verze této stránky.\r\n\r\nKlepnutím na „Uložit verzi teď“ vytvoříte bezpečný bod pro návrat.";
            return;
        }
        var lines = new List<string>
        {
            $"Název: {snap.Title}",
            $"Datum: {snap.Created.LocalDateTime:d. M. yyyy H:mm:ss}",
            $"Režim: {(snap.Mode == PageMode.Board ? "Nástěnka" : "Stránka")} · Poznámek: {snap.Notes.Count}",
            new string('─', 42)
        };
        foreach (MemoirNote n in snap.Notes)
        {
            if (!string.IsNullOrWhiteSpace(n.Title)) lines.Add($"[{n.Kind}] {n.Title}");
            else lines.Add($"[{n.Kind}]");
            if (!string.IsNullOrWhiteSpace(n.Text)) lines.Add(n.Text.ReplaceLineEndings("\r\n"));
            lines.Add("");
        }
        _preview.Text = string.Join("\r\n", lines);
    }

    protected override void Dispose(bool disposing)
    {
        Font f = Font;
        base.Dispose(disposing);
        if (disposing) f.Dispose();
    }
}

/// <summary>Archive and Trash manager dialog: inspect, open read-only, restore or permanently delete trashed items.</summary>
internal sealed class ArchiveTrashDialog : Form
{
    private readonly MemoirDocument _doc;
    private readonly bool _readOnly;
    private readonly ListBox _list;
    private readonly FluentButton _tabArchive, _tabTrash, _openBtn, _restoreBtn, _permDeleteBtn;
    private bool _showTrash;
    private List<(MemoirNotebook Notebook, MemoirPage Page, int SubpageCount)> _entries = [];

    public bool Changed { get; private set; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public MemoirPage? OpenRequested { get; private set; }

    public ArchiveTrashDialog(MemoirDocument doc, bool readOnly, bool startOnTrash, ControlTokens tokens, Color accent)
    {
        _doc = doc;
        _readOnly = readOnly;
        _showTrash = startOnTrash;
        Text = "Archiv a koš";
        Name = "MemoirArchiveTrashDialog";
        AutoScaleDimensions = new(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = ShowInTaskbar = false;
        Font = new Font("Segoe UI", 9.5f);
        ClientSize = new(580, 410);
        BackColor = tokens.Panel;
        ForeColor = tokens.Text;

        _tabArchive = new FluentButton { Text = "Archiv", Accent = accent, BackColor = tokens.Panel, ForeColor = tokens.Text, Location = new(16, 14), Size = new(116, 32) };
        _tabTrash = new FluentButton { Text = "Koš", Accent = accent, BackColor = tokens.Panel, ForeColor = tokens.Text, Location = new(140, 14), Size = new(116, 32) };
        _list = new ListBox
        {
            Location = new(16, 56), Size = new(548, 286), BorderStyle = BorderStyle.FixedSingle,
            BackColor = tokens.Raised, ForeColor = tokens.Text, IntegralHeight = false
        };

        Color primaryFore = tokens.Panel.GetBrightness() < 0.5f ? Color.FromArgb(0x0F, 0x17, 0x2A) : Color.White;
        _openBtn = new FluentButton { Text = "Otevřít", Accent = accent, BackColor = tokens.Panel, ForeColor = tokens.Text, Location = new(16, 358), Size = new(96, 34), Enabled = false };
        _restoreBtn = new FluentButton { Text = "Obnovit", Primary = true, Accent = accent, ForeColor = primaryFore, Location = new(120, 358), Size = new(104, 34), Enabled = false };
        _permDeleteBtn = new FluentButton { Text = "Trvale smazat…", Accent = accent, BackColor = tokens.Panel, ForeColor = tokens.Error, Location = new(232, 358), Size = new(140, 34), Enabled = false };
        var closeBtn = new FluentButton { Text = "Zavřít", DialogResult = DialogResult.OK, Accent = accent, BackColor = tokens.Panel, ForeColor = tokens.Text, Location = new(468, 358), Size = new(96, 34) };

        _tabArchive.Click += (_, _) => { _showTrash = false; Reload(); };
        _tabTrash.Click += (_, _) => { _showTrash = true; Reload(); };
        _list.SelectedIndexChanged += (_, _) => UpdateButtons();
        _list.DoubleClick += (_, _) => OpenSelected();
        _openBtn.Click += (_, _) => OpenSelected();
        _restoreBtn.Click += (_, _) =>
        {
            if (Selected() is not { } entry || _readOnly) return;
            RestorePageResult res = MemoirKnowledge.RestorePage(_doc, entry.Page);
            Changed = true;
            MessageBox.Show(this, res.Message, "Memoir", MessageBoxButtons.OK, MessageBoxIcon.Information);
            Reload();
        };
        _permDeleteBtn.Click += (_, _) =>
        {
            if (Selected() is not { } entry || !_showTrash || _readOnly) return;
            string q = $"Trvale odstranit „{entry.Page.Title}“ z koše" + (entry.SubpageCount > 0 ? $" včetně {entry.SubpageCount} podstránek" : "") + "?\n\nTuto akci nelze vrátit.";
            if (MessageBox.Show(this, q, "Trvale odstranit", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            MemoirKnowledge.PermanentlyDeleteTrashed(_doc, entry.Page);
            Changed = true;
            Reload();
        };

        Controls.AddRange([_tabArchive, _tabTrash, _list, _openBtn, _restoreBtn, _permDeleteBtn, closeBtn]);
        CancelButton = closeBtn;
        Reload();
    }

    private (MemoirNotebook Notebook, MemoirPage Page, int SubpageCount)? Selected() =>
        _list.SelectedIndex >= 0 && _list.SelectedIndex < _entries.Count ? _entries[_list.SelectedIndex] : null;

    private void OpenSelected()
    {
        if (Selected() is not { } entry) return;
        OpenRequested = entry.Page;
        DialogResult = DialogResult.OK;
    }

    private void Reload()
    {
        int archCount = MemoirKnowledge.PagesInState(_doc, PageState.Archived).Count;
        int trashCount = MemoirKnowledge.PagesInState(_doc, PageState.Trashed).Count;
        _tabArchive.Text = $"Archiv ({archCount})";
        _tabTrash.Text = $"Koš ({trashCount})";
        _tabArchive.Primary = !_showTrash;
        _tabTrash.Primary = _showTrash;
        Color primaryFore = BackColor.GetBrightness() < 0.5f ? Color.FromArgb(0x0F, 0x17, 0x2A) : Color.White;
        _tabArchive.ForeColor = _tabArchive.Primary ? primaryFore : ForeColor;
        _tabTrash.ForeColor = _tabTrash.Primary ? primaryFore : ForeColor;

        _entries = [.. MemoirKnowledge.PagesInState(_doc, _showTrash ? PageState.Trashed : PageState.Archived)];
        _list.BeginUpdate();
        _list.Items.Clear();
        foreach (var (nb, page, subs) in _entries)
        {
            string when = (page.StateChanged ?? page.Modified).LocalDateTime.ToString("d. M. yyyy H:mm", CultureInfo.GetCultureInfo("cs-CZ"));
            string subTxt = subs > 0 ? $" (+{subs} podstr.)" : "";
            _list.Items.Add($"{page.Title}{subTxt}  —  {nb.Name}  ·  {when}");
        }
        _list.EndUpdate();
        if (_entries.Count > 0) _list.SelectedIndex = 0;
        UpdateButtons();
    }

    private void UpdateButtons()
    {
        bool has = Selected() is not null;
        _openBtn.Enabled = has;
        _restoreBtn.Enabled = has && !_readOnly;
        _permDeleteBtn.Visible = _showTrash;
        _permDeleteBtn.Enabled = has && _showTrash && !_readOnly;
    }

    protected override void Dispose(bool disposing)
    {
        Font f = Font;
        base.Dispose(disposing);
        if (disposing) f.Dispose();
    }
}

/// <summary>Preview dialog shown before importing a Markdown file as a new page.</summary>
internal sealed class MarkdownImportPreviewDialog : Form
{
    public MarkdownImportPreviewDialog(MarkdownImportResult preview, ControlTokens tokens, Color accent)
    {
        Text = "Náhled importu z Markdownu";
        Name = "MemoirMarkdownImportDialog";
        AutoScaleDimensions = new(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = ShowInTaskbar = false;
        Font = new Font("Segoe UI", 9.5f);
        ClientSize = new(540, 380);
        BackColor = tokens.Panel;
        ForeColor = tokens.Text;

        var summary = new Label
        {
            Location = new(16, 14), Size = new(508, 42), AutoSize = false,
            Text = $"Nová stránka: {preview.Title}\nRozpoznaných bloků: {preview.Notes.Count} (původní stránky zůstanou beze změny)"
        };
        var box = new TextBox
        {
            Location = new(16, 62), Size = new(508, 254), Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical,
            BorderStyle = BorderStyle.FixedSingle, BackColor = tokens.Raised, ForeColor = tokens.Text
        };
        var lines = new List<string>();
        if (preview.Warnings.Length > 0)
        {
            lines.Add("Upozornění:");
            foreach (string w in preview.Warnings) lines.Add("  • " + w);
            lines.Add("");
        }
        lines.Add("Bloky k vytvoření:");
        foreach (MemoirNote n in preview.Notes)
        {
            string head = !string.IsNullOrWhiteSpace(n.Title) ? n.Title! : n.Text.ReplaceLineEndings(" ").Trim();
            if (head.Length > 72) head = head[..71] + "…";
            lines.Add($"  • [{n.Kind}] {head}");
        }
        box.Text = string.Join("\r\n", lines);

        Color primaryFore = tokens.Panel.GetBrightness() < 0.5f ? Color.FromArgb(0x0F, 0x17, 0x2A) : Color.White;
        var ok = new FluentButton { Text = "Vytvořit stránku", Primary = true, DialogResult = DialogResult.OK, Accent = accent, ForeColor = primaryFore, Location = new(296, 330), Size = new(130, 34) };
        var cancel = new FluentButton { Text = "Zrušit", DialogResult = DialogResult.Cancel, Accent = accent, BackColor = tokens.Panel, ForeColor = tokens.Text, Location = new(432, 330), Size = new(92, 34) };
        AcceptButton = ok;
        CancelButton = cancel;
        Controls.AddRange([summary, box, ok, cancel]);
    }

    protected override void Dispose(bool disposing)
    {
        Font f = Font;
        base.Dispose(disposing);
        if (disposing) f.Dispose();
    }
}
